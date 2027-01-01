using System;
using System.Collections.Concurrent;
using System.Globalization;
using Godot;
using Chimera.Core.Common;
using Chimera.Core.Macro.Acoustics;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Physics;
using Chimera.Core.Presentation;
using CoreVoxel = Chimera.Core.Voxels.Voxel;
using GColor = Godot.Color;
using GVector3 = Godot.Vector3;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Presentation and 60 Hz simulation bridge for <see cref="RunestoneResonanceBellEngine"/>.
/// Consumes lock-free <see cref="DoubleBufferedSnapshot{T}"/> telemetry, stamps real basalt plinth voxels into
/// <see cref="VoxelWorld"/>, resolves Hero physical plinth/bell collisions, renders CW-wound procedural bronze
/// bells, pendulum strikers and expanding acoustic wave shells (procedural bump shaders, cull_back,
/// CastShadow on), and handles the <c>/runebell</c> and <c>/wardchime</c> Command Chat verbs.
/// </summary>
public partial class MainWorld
{
    private enum RuneBellCommandKind : byte
    {
        Spawn = 0,
        Pull = 1,
        Drive = 2,
        Tune = 3,
        Muffle = 4,
        Recast = 5,
        SetKind = 6
    }

    private readonly record struct RuneBellCommandRequest(
        RuneBellCommandKind Kind,
        uint BellId,
        SVector3 Position,
        RunestoneBellKind BellKind,
        float FloatA,
        bool FlagA);

    private readonly object _runeBellLock = new();
    private RunestoneResonanceBellEngine? _runestoneBellEngine;
    private readonly RunestoneResonanceBellSnapshot _runeBellFallbackSnapshot = new();
    private readonly ConcurrentQueue<RuneBellCommandRequest> _pendingRuneBellRequests = new();
    private bool _runestoneBellsInitialized;
    private uint _inspectedRuneBellId = 1u;
    private ulong _lastRuneBellHeroCollisionTick = ulong.MaxValue;
    private ulong _lastRuneBellLabelRefreshTick = ulong.MaxValue;

    private const float RuneBellLabelDistSq = 32.0f * 32.0f;
    private const float RuneBellNearDistSq = 48.0f * 48.0f;
    private const float RuneBellFarDistSq = 96.0f * 96.0f;

    private struct RuneBellLabelKey : IEquatable<RuneBellLabelKey>
    {
        public uint BellId;
        public int Kind;
        public int State;
        public int FundamentalHz;
        public int SplDb;
        public int CrackPct;
        public int WardPct;
        public int WardRadiusM;

        public readonly bool Equals(RuneBellLabelKey o) =>
            BellId == o.BellId && Kind == o.Kind && State == o.State &&
            FundamentalHz == o.FundamentalHz && SplDb == o.SplDb &&
            CrackPct == o.CrackPct && WardPct == o.WardPct && WardRadiusM == o.WardRadiusM;
    }

    private struct RuneBellRenderCache
    {
        public bool HasRendered;
        public byte LastLodTier;
        public GVector3 RootPos;
        public float RootYaw;
        public float BodyPosY;
        public GVector3 BodyScale;
        public float BodySwayZ;
        public float GantryScaleX;
        public float ClapperPosY;
        public float ClapperAngleZ;
        public float ClapperScaleY;
        public float FundamentalHz;
        public float CrackLevel01;
        public float LightPosY;
        public float LabelPosY;
        public bool HasLabelKey;
        public RuneBellLabelKey LabelKey;
    }

    private struct RuneBellWaveRenderCache
    {
        public bool HasRendered;
        public GVector3 Origin;
        public float Radius;
        public float Gen;
    }

    private readonly RuneBellRenderCache[] _runeBellRenderCaches = new RuneBellRenderCache[RunestoneResonanceBellEngine.MaxBells];
    private readonly RuneBellWaveRenderCache[] _runeBellWaveCaches = new RuneBellWaveRenderCache[RunestoneResonanceBellEngine.MaxWaves];

    private static bool RuneBellVecNear(in GVector3 a, in GVector3 b, float eps = 1e-4f) =>
        MathF.Abs(a.X - b.X) <= eps && MathF.Abs(a.Y - b.Y) <= eps && MathF.Abs(a.Z - b.Z) <= eps;

    private Node3D? _runeBellRoot;
    private ArrayMesh? _runeBellBodyMesh;
    private ArrayMesh? _runeBellPlinthMesh;
    private ArrayMesh? _runeBellGantryMesh;
    private ArrayMesh? _runeBellClapperMesh;
    private ArrayMesh? _runeBellWaveMesh;

    private readonly ShaderMaterial?[] _runeBellBronzeMaterials = new ShaderMaterial?[RunestoneResonanceBellEngine.MaxBells];
    private readonly ShaderMaterial?[] _runeBellMasonryMaterials = new ShaderMaterial?[RunestoneResonanceBellEngine.MaxBells];
    private readonly ShaderMaterial?[] _runeBellWaveMaterials = new ShaderMaterial?[RunestoneResonanceBellEngine.MaxWaves];
    private readonly Node3D?[] _runeBellNodeRoots = new Node3D?[RunestoneResonanceBellEngine.MaxBells];
    private readonly Node3D?[] _runeBellBodyPivots = new Node3D?[RunestoneResonanceBellEngine.MaxBells];
    private readonly MeshInstance3D?[] _runeBellBodyMeshes = new MeshInstance3D?[RunestoneResonanceBellEngine.MaxBells];
    private readonly MeshInstance3D?[] _runeBellGantryMeshes = new MeshInstance3D?[RunestoneResonanceBellEngine.MaxBells];
    private readonly Node3D?[] _runeBellClapperPivots = new Node3D?[RunestoneResonanceBellEngine.MaxBells];
    private readonly OmniLight3D?[] _runeBellLights = new OmniLight3D?[RunestoneResonanceBellEngine.MaxBells];
    private readonly Label3D?[] _runeBellLabels = new Label3D?[RunestoneResonanceBellEngine.MaxBells];
    private readonly MeshInstance3D?[] _runeBellWaveMeshes = new MeshInstance3D?[RunestoneResonanceBellEngine.MaxWaves];

    public DoubleBufferedSnapshot<RunestoneResonanceBellSnapshot>? RunestoneResonanceBellSnapshotBuffer =>
        _runestoneBellEngine?.SnapshotBuffer;

    public RunestoneResonanceBellSnapshot LatestRunestoneResonanceBellSnapshot =>
        _runestoneBellEngine?.SnapshotBuffer.Current ?? _runeBellFallbackSnapshot;

    /// <summary>Morale aura 0..1 at a world position from all ringing ward chimes (for AI / hero buffs).</summary>
    public float SampleRunestoneBellMorale(SVector3 worldPos)
    {
        lock (_runeBellLock)
        {
            return _runestoneBellEngine?.SampleMoraleAura(worldPos) ?? 0.0f;
        }
    }

    public void InitRunestoneResonanceBells()
    {
        SVector3 great = ResolveProceduralRuneBellAnchor(_shelterCenterPos.X - 11.5f, _shelterCenterPos.Z + 9.5f);
        SVector3 ward = ResolveProceduralRuneBellAnchor(_shelterCenterPos.X - 15.5f, _shelterCenterPos.Z + 11.5f);
        SVector3 echo = ResolveProceduralRuneBellAnchor(_shelterCenterPos.X - 8.0f, _shelterCenterPos.Z + 13.0f);

        lock (_runeBellLock)
        {
            _runestoneBellEngine ??= new RunestoneResonanceBellEngine();
            _runestoneBellEngine.Reset();
            _runestoneBellEngine.AttachFluxBus(_causalFluxBus);
            _runestoneBellEngine.AttachAcoustics(
                _volumetricAcoustics,
                new SVector3(_shelterCenterPos.X, _shelterCenterPos.Y, _shelterCenterPos.Z));

            StampRuneBellPlinthVoxels(great);
            StampRuneBellPlinthVoxels(ward);
            StampRuneBellPlinthVoxels(echo);

            uint idGreat = _runestoneBellEngine.RegisterBell(great, 0.2f, RunestoneBellKind.GreatBeaconBell, 260.0f, 0.46f, 16.0f, 0.90f);
            uint idWard = _runestoneBellEngine.RegisterBell(ward, -0.5f, RunestoneBellKind.WardChime, 70.0f, 0.24f, 5.0f, 0.55f);
            uint idEcho = _runestoneBellEngine.RegisterBell(echo, 0.9f, RunestoneBellKind.EchoWardChime, 95.0f, 0.29f, 6.5f, 0.62f);

            // Tune the ward chimes to near-unison so they sympathetically excite each other.
            if (idWard != 0u) _runestoneBellEngine.TuneBell(idWard, 392.0f);
            if (idEcho != 0u) _runestoneBellEngine.TuneBell(idEcho, 398.0f);
            if (idGreat != 0u) _inspectedRuneBellId = idGreat;

            _runestoneBellEngine.Step(0UL, _voxelWorld, _causalFluxBus);
            _runestoneBellsInitialized = true;
        }
    }

    public void StepRunestoneResonanceBells(ulong microTick)
    {
        if (!_runestoneBellsInitialized)
        {
            InitRunestoneResonanceBells();
        }

        lock (_runeBellLock)
        {
            if (_runestoneBellEngine == null) return;

            while (_pendingRuneBellRequests.TryDequeue(out RuneBellCommandRequest req))
            {
                ApplyRuneBellCommandLocked(req);
            }

            _runestoneBellEngine.Step(microTick, _voxelWorld, _causalFluxBus);

            if (_lastRuneBellHeroCollisionTick != microTick)
            {
                _lastRuneBellHeroCollisionTick = microTick;
                lock (_heroInputLock)
                {
                    bool grounded = _heroKinematicBody.IsGrounded;
                    if (_runestoneBellEngine.ResolveHeroCollision(
                            ref _heroKinematicBody.Position,
                            ref _heroKinematicBody.Velocity,
                            ref grounded,
                            heroRadius: _heroKinematicBody.HalfExtents.X,
                            heroHeight: _heroKinematicBody.HalfExtents.Y * 2.0f,
                            microTickIndex: microTick))
                    {
                        if (grounded) _heroKinematicBody.Flags |= KinematicCollisionFlags.Grounded;
                        else _heroKinematicBody.Flags &= ~KinematicCollisionFlags.Grounded;
                    }
                }
            }
        }
    }

    /// <summary>Optional direct Hero physics hook (AabbVoxelCollider step on the presentation thread).</summary>
    public bool ResolveRunestoneBellHeroCollision(ref KinematicBodyState heroBody, ulong microTick = 0UL)
    {
        lock (_runeBellLock)
        {
            if (_runestoneBellEngine == null) return false;
            _lastRuneBellHeroCollisionTick = microTick;
            bool grounded = heroBody.IsGrounded;
            bool changed = _runestoneBellEngine.ResolveHeroCollision(
                ref heroBody.Position,
                ref heroBody.Velocity,
                ref grounded,
                heroRadius: heroBody.HalfExtents.X,
                heroHeight: heroBody.HalfExtents.Y * 2.0f,
                microTickIndex: microTick);
            if (changed)
            {
                if (grounded) heroBody.Flags |= KinematicCollisionFlags.Grounded;
                else heroBody.Flags &= ~KinematicCollisionFlags.Grounded;
            }
            return changed;
        }
    }

    public void RenderRunestoneResonanceBells()
    {
        RunestoneResonanceBellSnapshot snap = LatestRunestoneResonanceBellSnapshot;
        if (!snap.Initialized) return;

        EnsureRuneBellVisualRoot();
        if (_runeBellRoot == null) return;

        bool wantRootVisible = !_isPaused && snap.BellCount > 0;
        if (_runeBellRoot.Visible != wantRootVisible)
        {
            _runeBellRoot.Visible = wantRootVisible;
        }
        if (!wantRootVisible) return;

        ulong tick = snap.Frame.MicroTickIndex;
        float simTimeSec = tick * RunestoneResonanceBellEngine.FixedDeltaTime;
        bool refreshLabels = _lastRuneBellLabelRefreshTick == ulong.MaxValue || tick - _lastRuneBellLabelRefreshTick >= 15UL;
        if (refreshLabels) _lastRuneBellLabelRefreshTick = tick;

        GVector3 camPos = (_cameraController?.Camera is { } cam && GodotObject.IsInstanceValid(cam) && cam.IsInsideTree())
            ? cam.GlobalPosition
            : (_cameraController?.HeroPosition ?? GVector3.Zero);

        for (int i = 0; i < RunestoneResonanceBellEngine.MaxBells; i++)
        {
            bool active = i < snap.BellCount && snap.Bells[i].IsActive != 0;
            if (!active)
            {
                if (_runeBellNodeRoots[i] != null && _runeBellNodeRoots[i]!.Visible)
                {
                    _runeBellNodeRoots[i]!.Visible = false;
                }
                _runeBellRenderCaches[i].HasRendered = false;
                _runeBellRenderCaches[i].HasLabelKey = false;
                continue;
            }

            ref readonly RunestoneBellNode b = ref snap.Bells[i];
            ref RuneBellRenderCache cache = ref _runeBellRenderCaches[i];

            GVector3 worldPos = new GVector3(b.Position.X, b.Position.Y, b.Position.Z);
            float distSq = worldPos.DistanceSquaredTo(camPos);
            byte lodTier = distSq <= RuneBellNearDistSq ? (byte)0 : (distSq <= RuneBellFarDistSq ? (byte)1 : (byte)2);

            bool shouldUpdateVisuals = !cache.HasRendered ||
                                       lodTier != cache.LastLodTier ||
                                       b.StrikePulse != 0 ||
                                       lodTier == 0 ||
                                       (lodTier == 1 && ((tick + (ulong)i) & 7UL) == 0UL) ||
                                       (lodTier == 2 && ((tick + (ulong)i) % 12UL) == 0UL);
            if (!shouldUpdateVisuals)
            {
                continue;
            }

            EnsureRuneBellVisual(i);

            Node3D root = _runeBellNodeRoots[i]!;
            if (!root.Visible) root.Visible = true;
            if (!cache.HasRendered || !RuneBellVecNear(cache.RootPos, worldPos))
            {
                root.Position = worldPos;
                cache.RootPos = worldPos;
            }
            if (!cache.HasRendered || MathF.Abs(cache.RootYaw - b.FacingYawRad) > 1e-4f)
            {
                root.Rotation = new GVector3(0.0f, b.FacingYawRad, 0.0f);
                cache.RootYaw = b.FacingYawRad;
            }

            float rs = b.BellRadiusMeters / RuneBellUnitRadius;
            float hs = b.BellHeightMeters / RuneBellUnitHeight;
            float hangY = RunestoneResonanceBellEngine.BellHangBottomMeters;
            bool notShattered = b.IsShattered == 0;

            Node3D bodyPivot = _runeBellBodyPivots[i]!;
            if (bodyPivot.Visible != notShattered) bodyPivot.Visible = notShattered;
            if (!cache.HasRendered || MathF.Abs(cache.BodyPosY - hangY) > 1e-4f)
            {
                bodyPivot.Position = new GVector3(0.0f, hangY, 0.0f);
                cache.BodyPosY = hangY;
            }
            GVector3 bodyScale = new GVector3(rs, hs, rs);
            if (!cache.HasRendered || !RuneBellVecNear(cache.BodyScale, bodyScale))
            {
                bodyPivot.Scale = bodyScale;
                cache.BodyScale = bodyScale;
            }
            // Bell sways a few milliradians in reaction to every toll.
            float bodySwayZ = -b.PendulumAngleRad * 0.04f;
            if (!cache.HasRendered || MathF.Abs(cache.BodySwayZ - bodySwayZ) > 1e-4f)
            {
                bodyPivot.Rotation = new GVector3(0.0f, 0.0f, bodySwayZ);
                cache.BodySwayZ = bodySwayZ;
            }

            float gantryScaleX = MathF.Max(1.0f, (b.BellRadiusMeters + 0.40f) / 0.90f);
            if (!cache.HasRendered || MathF.Abs(cache.GantryScaleX - gantryScaleX) > 1e-4f)
            {
                _runeBellGantryMeshes[i]!.Scale = new GVector3(gantryScaleX, 1.0f, 1.0f);
                cache.GantryScaleX = gantryScaleX;
            }

            Node3D clap = _runeBellClapperPivots[i]!;
            if (clap.Visible != notShattered) clap.Visible = notShattered;
            float clapPosY = hangY + (RuneBellUnitHeight * hs) - 0.04f;
            if (!cache.HasRendered || MathF.Abs(cache.ClapperPosY - clapPosY) > 1e-4f)
            {
                clap.Position = new GVector3(0.0f, clapPosY, 0.0f);
                cache.ClapperPosY = clapPosY;
            }
            if (!cache.HasRendered || MathF.Abs(cache.ClapperAngleZ - b.PendulumAngleRad) > 1e-4f)
            {
                clap.Rotation = new GVector3(0.0f, 0.0f, b.PendulumAngleRad);
                cache.ClapperAngleZ = b.PendulumAngleRad;
            }
            if (!cache.HasRendered || MathF.Abs(cache.ClapperScaleY - hs) > 1e-4f)
            {
                clap.Scale = new GVector3(1.0f, hs, 1.0f);
                cache.ClapperScaleY = hs;
            }

            float ring01 = Math.Clamp(b.SplAt1mDb / 110.0f, 0.0f, 1.0f);
            ShaderMaterial bronze = _runeBellBronzeMaterials[i]!;
            bronze.SetShaderParameter(ApparatusUniforms.Get("u_ring01"), ring01);
            if (!cache.HasRendered || MathF.Abs(cache.CrackLevel01 - b.CrackLevel01) > 1e-4f)
            {
                bronze.SetShaderParameter(ApparatusUniforms.Get("u_crack01"), b.CrackLevel01);
                cache.CrackLevel01 = b.CrackLevel01;
            }
            bronze.SetShaderParameter(ApparatusUniforms.Get("u_sim_time"), simTimeSec);
            if (!cache.HasRendered || MathF.Abs(cache.FundamentalHz - b.FundamentalHz) > 1e-4f)
            {
                bronze.SetShaderParameter(ApparatusUniforms.Get("u_hz"), b.FundamentalHz);
                cache.FundamentalHz = b.FundamentalHz;
            }
            _runeBellMasonryMaterials[i]!.SetShaderParameter(ApparatusUniforms.Get("u_sim_time"), simTimeSec);

            float sinceStrike = b.LastStrikeTick == 0UL ? 9999.0f : (tick >= b.LastStrikeTick ? tick - b.LastStrikeTick : 9999.0f);
            float flash = MathF.Exp(-sinceStrike / 18.0f) * (b.TollCount > 0 ? 1.0f : 0.0f);
            float energy = (0.15f * ring01) + (1.6f * flash);
            OmniLight3D light = _runeBellLights[i]!;
            bool wantLight = lodTier < 2 && energy > 0.02f;
            if (light.Visible != wantLight) light.Visible = wantLight;
            if (wantLight)
            {
                float lightPosY = hangY + (b.BellHeightMeters * 0.5f);
                if (!cache.HasRendered || MathF.Abs(cache.LightPosY - lightPosY) > 1e-4f)
                {
                    light.Position = new GVector3(0.0f, lightPosY, 0.0f);
                    cache.LightPosY = lightPosY;
                }
                light.LightEnergy = energy;
            }

            Label3D label = _runeBellLabels[i]!;
            bool nearForLabel = distSq <= RuneBellLabelDistSq;
            if (label.Visible != nearForLabel)
            {
                label.Visible = nearForLabel;
            }
            if (nearForLabel && (refreshLabels || b.StrikePulse != 0 || !cache.HasLabelKey))
            {
                float labelPosY = hangY + b.BellHeightMeters + 1.0f;
                if (!cache.HasRendered || MathF.Abs(cache.LabelPosY - labelPosY) > 1e-4f)
                {
                    label.Position = new GVector3(0.0f, labelPosY, 0.0f);
                    cache.LabelPosY = labelPosY;
                }
                RuneBellLabelKey nextKey = new()
                {
                    BellId = b.BellId,
                    Kind = (int)b.Kind,
                    State = (int)b.State,
                    FundamentalHz = (int)MathF.Round(b.FundamentalHz),
                    SplDb = (int)MathF.Round(b.SplAt1mDb),
                    CrackPct = (int)MathF.Round(b.CrackLevel01 * 100.0f),
                    WardPct = (int)MathF.Round(b.WardMorale01 * 100.0f),
                    WardRadiusM = (int)MathF.Round(b.WardRadiusMeters)
                };
                if (!cache.HasLabelKey || !cache.LabelKey.Equals(nextKey))
                {
                    cache.LabelKey = nextKey;
                    cache.HasLabelKey = true;
                    label.Text = BuildRuneBellLabel(in b);
                }
            }

            cache.HasRendered = true;
            cache.LastLodTier = lodTier;
        }

        for (int w = 0; w < RunestoneResonanceBellEngine.MaxWaves; w++)
        {
            bool live = w < snap.WaveCount && snap.Waves[w].IsActive != 0 && snap.Waves[w].RadiusMeters > 0.05f;
            if (!live)
            {
                if (_runeBellWaveMeshes[w] != null && _runeBellWaveMeshes[w]!.Visible)
                {
                    _runeBellWaveMeshes[w]!.Visible = false;
                }
                _runeBellWaveCaches[w].HasRendered = false;
                continue;
            }

            ref readonly RunestoneBellWaveNode wave = ref snap.Waves[w];
            GVector3 origin = new GVector3(wave.Origin.X, wave.Origin.Y, wave.Origin.Z);
            float distSq = origin.DistanceSquaredTo(camPos);
            float maxVisDist = 96.0f + wave.RadiusMeters;
            if (distSq > maxVisDist * maxVisDist)
            {
                if (_runeBellWaveMeshes[w] != null && _runeBellWaveMeshes[w]!.Visible)
                {
                    _runeBellWaveMeshes[w]!.Visible = false;
                }
                _runeBellWaveCaches[w].HasRendered = false;
                continue;
            }

            ref RuneBellWaveRenderCache wCache = ref _runeBellWaveCaches[w];
            float nearWaveDist = 48.0f + wave.RadiusMeters;
            if (distSq > nearWaveDist * nearWaveDist && wCache.HasRendered && ((tick + (ulong)w) & 7UL) != 0UL)
            {
                continue;
            }

            EnsureRuneBellWaveVisual(w);
            MeshInstance3D mi = _runeBellWaveMeshes[w]!;
            if (!mi.Visible) mi.Visible = true;
            if (!wCache.HasRendered || !RuneBellVecNear(wCache.Origin, origin))
            {
                mi.Position = origin;
                wCache.Origin = origin;
            }
            float r = wave.RadiusMeters;
            if (!wCache.HasRendered || MathF.Abs(wCache.Radius - r) > 1e-4f)
            {
                mi.Scale = new GVector3(r, r, r);
                wCache.Radius = r;
            }
            ShaderMaterial wm = _runeBellWaveMaterials[w]!;
            float gen = wave.Generation > 0 ? 1.0f : 0.0f;
            wm.SetShaderParameter(ApparatusUniforms.Get("u_alpha"), Math.Clamp(wave.FrontPressurePa / 6.0f, 0.02f, 0.45f));
            if (!wCache.HasRendered || MathF.Abs(wCache.Gen - gen) > 1e-4f)
            {
                wm.SetShaderParameter(ApparatusUniforms.Get("u_gen"), gen);
                wCache.Gen = gen;
            }
            wm.SetShaderParameter(ApparatusUniforms.Get("u_sim_time"), simTimeSec);
            wCache.HasRendered = true;
        }
    }

    public string BuildRunestoneResonanceBellsDebugLine()
    {
        RunestoneResonanceBellSnapshot s = LatestRunestoneResonanceBellSnapshot;
        ref readonly RunestoneResonanceBellSnapshotFrame f = ref s.Frame;
        return string.Create(CultureInfo.InvariantCulture,
            $"Runestone Bells: {f.ActiveBellCount} hung | ringing={f.RingingBellCount} | shattered={f.ShatteredBellCount} | " +
            $"waves={f.ActiveWaveCount} | peak={f.PeakSplDb:F0}dB | ringE={f.TotalRingEnergyJ:F1}J | ward={f.PeakWardMorale01:P0} | tolls={f.TotalTolls}");
    }

    /// <summary>Entry point for <c>/runebell</c> and <c>/wardchime</c> Command Chat verbs.</summary>
    public bool TryHandleRunestoneResonanceBellCommand(string cmd)
    {
        if (string.IsNullOrWhiteSpace(cmd)) return false;

        string[] parts = cmd.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0) return false;

        string verb = parts[0].ToLowerInvariant();
        bool isBell = verb == "/runebell" || verb == "runebell";
        bool isWard = verb == "/wardchime" || verb == "wardchime";
        if (!isBell && !isWard) return false;

        return HandleRunestoneResonanceBellCommand(parts, isWard);
    }

    private bool HandleRunestoneResonanceBellCommand(string[] args, bool wardVerb)
    {
        if (!_runestoneBellsInitialized) InitRunestoneResonanceBells();

        string sub = args.Length > 1 ? args[1].ToLowerInvariant() : "status";
        uint id = args.Length > 2 && uint.TryParse(args[2], out uint parsed) ? parsed : _inspectedRuneBellId;
        float Num(int idx, float fallback) =>
            args.Length > idx && float.TryParse(args[idx], NumberStyles.Float, CultureInfo.InvariantCulture, out float v) ? v : fallback;
        const string col = "#e8c46a";

        switch (sub)
        {
            case "status":
                _commandChat?.AddLogMessage($"[color={col}]{BuildRunestoneResonanceBellsDebugLine()}[/color]");
                return true;

            case "spawn":
            {
                SVector3 p = _cameraController != null
                    ? ResolveProceduralRuneBellAnchor(_cameraController.HeroPosition.X + 3.5f, _cameraController.HeroPosition.Z + 3.5f)
                    : ResolveProceduralRuneBellAnchor(_shelterCenterPos.X - 11.5f, _shelterCenterPos.Z + 9.5f);
                RunestoneBellKind kind = wardVerb ? RunestoneBellKind.WardChime : ParseRuneBellKind(args.Length > 2 ? args[2] : "great");
                _pendingRuneBellRequests.Enqueue(new RuneBellCommandRequest(RuneBellCommandKind.Spawn, 0u, p, kind, 0.0f, false));
                _commandChat?.AddLogMessage($"[color={col}]Queued {kind} casting at the hero's side.[/color]");
                return true;
            }

            case "toll":
            case "pull":
            case "ring":
            {
                float impulse = Num(3, 18.0f);
                _pendingRuneBellRequests.Enqueue(new RuneBellCommandRequest(RuneBellCommandKind.Pull, id, SVector3.Zero, RunestoneBellKind.GreatBeaconBell, impulse, false));
                _inspectedRuneBellId = id;
                _commandChat?.AddLogMessage($"[color={col}]Rope pulled on bell #{id} (impulse {impulse:F1}).[/color]");
                return true;
            }

            case "overdrive":
            case "drive":
            {
                float torque = Num(3, 120.0f);
                _pendingRuneBellRequests.Enqueue(new RuneBellCommandRequest(RuneBellCommandKind.Drive, id, SVector3.Zero, RunestoneBellKind.GreatBeaconBell, torque, false));
                _commandChat?.AddLogMessage($"[color={col}]Resonant rope drive {torque:F0} N·m on bell #{id}. Beware the harmonic shatter threshold.[/color]");
                return true;
            }

            case "tune":
            {
                float hz = Num(3, 392.0f);
                _pendingRuneBellRequests.Enqueue(new RuneBellCommandRequest(RuneBellCommandKind.Tune, id, SVector3.Zero, RunestoneBellKind.GreatBeaconBell, hz, false));
                _commandChat?.AddLogMessage($"[color={col}]Re-casting bell #{id} to {hz:F0} Hz.[/color]");
                return true;
            }

            case "muffle":
            case "unmuffle":
            {
                bool on = sub == "muffle";
                _pendingRuneBellRequests.Enqueue(new RuneBellCommandRequest(RuneBellCommandKind.Muffle, id, SVector3.Zero, RunestoneBellKind.GreatBeaconBell, 0.0f, on));
                _commandChat?.AddLogMessage($"[color={col}]Bell #{id} {(on ? "wrapped in felt (muffled)" : "unwrapped")}.[/color]");
                return true;
            }

            case "recast":
            case "repair":
                _pendingRuneBellRequests.Enqueue(new RuneBellCommandRequest(RuneBellCommandKind.Recast, id, SVector3.Zero, RunestoneBellKind.GreatBeaconBell, 0.0f, false));
                _commandChat?.AddLogMessage($"[color={col}]Bell #{id} sent back to the foundry for recasting.[/color]");
                return true;

            case "ward":
            case "kind":
            {
                RunestoneBellKind kind = ParseRuneBellKind(args.Length > 3 ? args[3] : "ward");
                _pendingRuneBellRequests.Enqueue(new RuneBellCommandRequest(RuneBellCommandKind.SetKind, id, SVector3.Zero, kind, 0.0f, false));
                _commandChat?.AddLogMessage($"[color={col}]Bell #{id} attuned as {kind}.[/color]");
                return true;
            }

            case "morale":
            {
                float m = _cameraController != null
                    ? SampleRunestoneBellMorale(new SVector3(_cameraController.HeroPosition.X, _cameraController.HeroPosition.Y, _cameraController.HeroPosition.Z))
                    : 0.0f;
                _commandChat?.AddLogMessage($"[color={col}]Ward-chime morale at your feet: {m:P0}.[/color]");
                return true;
            }

            default:
                _commandChat?.AddLogMessage($"[color={col}]/runebell|/wardchime status | spawn [great|ward|echo] | toll [id] [impulse] | drive [id] [torque] | tune [id] [hz] | muffle|unmuffle [id] | recast [id] | ward [id] [kind] | morale[/color]");
                return true;
        }
    }

    private void ApplyRuneBellCommandLocked(RuneBellCommandRequest req)
    {
        if (_runestoneBellEngine == null) return;
        switch (req.Kind)
        {
            case RuneBellCommandKind.Spawn:
            {
                StampRuneBellPlinthVoxels(req.Position);
                uint id = _runestoneBellEngine.RegisterBell(req.Position, 0.0f, req.BellKind);
                if (id != 0u) _inspectedRuneBellId = id;
                break;
            }
            case RuneBellCommandKind.Pull: _runestoneBellEngine.PullRope(req.BellId, req.FloatA); break;
            case RuneBellCommandKind.Drive: _runestoneBellEngine.SetRopeDrive(req.BellId, req.FloatA); break;
            case RuneBellCommandKind.Tune: _runestoneBellEngine.TuneBell(req.BellId, req.FloatA); break;
            case RuneBellCommandKind.Muffle: _runestoneBellEngine.SetMuffled(req.BellId, req.FlagA); break;
            case RuneBellCommandKind.Recast:
                _runestoneBellEngine.SetRopeDrive(req.BellId, 0.0f);
                _runestoneBellEngine.RecastBell(req.BellId);
                break;
            case RuneBellCommandKind.SetKind: _runestoneBellEngine.SetKind(req.BellId, req.BellKind); break;
        }
    }

    private void StampRuneBellPlinthVoxels(SVector3 anchor)
    {
        if (_voxelWorld == null) return;

        int bx = (int)MathF.Floor(anchor.X);
        int by = (int)MathF.Floor(anchor.Y);
        int bz = (int)MathF.Floor(anchor.Z);

        // Basalt foundation collar under the plinth.
        for (int dx = -1; dx <= 1; dx++)
        {
            for (int dz = -1; dz <= 1; dz++)
            {
                _voxelWorld.SetVoxel(bx + dx, by - 1, bz + dz, CoreVoxel.CreateArchitectural(MaterialId.RockBasalt));
            }
        }
        RequestRemesh(RemeshWriter.Construction);
    }

    private SVector3 ResolveProceduralRuneBellAnchor(float targetX, float targetZ)
    {
        int vx = (int)MathF.Floor(targetX);
        int vz = (int)MathF.Floor(targetZ);
        float surfaceY = _stratigraphy != null
            ? _stratigraphy.GetSurfaceElevation(vx, vz) + 1.0f
            : _shelterCenterPos.Y;

        if (_voxelWorld != null)
        {
            int scanStartY = (int)MathF.Floor(surfaceY) + 4;
            int scanEndY = Math.Max(4, scanStartY - 24);
            for (int y = scanStartY; y >= scanEndY; y--)
            {
                if (_voxelWorld.GetVoxel(vx, y, vz).IsSolid &&
                    _voxelWorld.GetVoxel(vx, y + 1, vz).IsAir &&
                    _voxelWorld.GetVoxel(vx, y + 2, vz).IsAir &&
                    _voxelWorld.GetVoxel(vx, y + 3, vz).IsAir)
                {
                    return new SVector3(vx + 0.5f, y + 1.0f, vz + 0.5f);
                }
            }
        }

        return new SVector3(vx + 0.5f, surfaceY, vz + 0.5f);
    }

    private static string BuildRuneBellLabel(in RunestoneBellNode b)
    {
        string state = b.State switch
        {
            RunestoneBellState.Shattered => "SHATTERED",
            RunestoneBellState.Resonating => "RESONATING",
            RunestoneBellState.Tolling => "Tolling",
            RunestoneBellState.Swinging => "Swinging",
            RunestoneBellState.Muffled => "Muffled",
            _ => "Still"
        };
        return string.Create(CultureInfo.InvariantCulture,
            $"{b.Kind} #{b.BellId} | {b.FundamentalHz:F0}Hz | {state}\n{b.SplAt1mDb:F0}dB  crack {b.CrackLevel01:P0}  ward {b.WardMorale01:P0} r={b.WardRadiusMeters:F0}m");
    }

    private static RunestoneBellKind ParseRuneBellKind(string token) => token.ToLowerInvariant() switch
    {
        "ward" or "wardchime" or "chime" => RunestoneBellKind.WardChime,
        "echo" or "echoward" => RunestoneBellKind.EchoWardChime,
        _ => RunestoneBellKind.GreatBeaconBell
    };
}
