using System;
using System.Globalization;
using System.Runtime.InteropServices;
using Godot;
using Chimera.Core.Common;
using Chimera.Core.Gameplay;
using Chimera.Core.Macro.Biomes;
using Chimera.Core.Macro.Geology;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Physics.Perspective;
using Chimera.Core.Presentation;
using SMatrix4x4 = System.Numerics.Matrix4x4;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Presentation and 60Hz simulation worker bridge for Fez / Monument Valley Dynamic Perspectives
/// (<see cref="DynamicPerspectivePlaneEngine"/>) and the Anti-Fast-Travel / Anti-Guide Grounded Living World
/// (<see cref="GroundedLivingWorldEngine"/>).
/// </summary>
public partial class MainWorld
{
    private const ulong CampNightCycleTicks = SimulationConstants.MicroTicksPerSecond * 180UL; // 3-min full dusk/night cycle

    [StructLayout(LayoutKind.Sequential)]
    public struct PerspectiveGroundedSnapshot
    {
        public DynamicPerspectiveSnapshot Perspective;
        public GroundedWorldSnapshot Grounded;
        public bool IsInitialized;
    }

    public sealed class PerspectiveGroundedSnapshotFrame
    {
        public PerspectiveGroundedSnapshot Data;
    }

    private readonly object _perspectiveGroundedSync = new();
    private readonly DynamicPerspectivePlaneEngine _perspectiveEngine = new();
    private readonly GroundedLivingWorldEngine _groundedWorldEngine = new();
    private readonly MonumentValleyBridgeLink[] _mvBridgeScratch =
        new MonumentValleyBridgeLink[DynamicPerspectivePlaneEngine.MaxPivotCranks];

    private readonly PerspectiveGroundedSnapshotFrame[] _perspectiveGroundedSnapshots =
    {
        new PerspectiveGroundedSnapshotFrame(),
        new PerspectiveGroundedSnapshotFrame()
    };
    private DoubleBufferedSnapshot<PerspectiveGroundedSnapshotFrame>? _perspectiveGroundedBuffer;
    private int _perspectiveGroundedBufIdx;
    private bool _perspectiveGroundedInitialized;

    private SVector3 _prevGroundedHeroPos;
    private bool _hasPrevGroundedHeroPos;
    private ulong _lastObservedNightBucket;
    private float _cachedPerspectiveFovRad = 70.0f * (MathF.PI / 180.0f);
    private float _cachedPerspectiveAspect = 16.0f / 9.0f;

    /// <summary>Latest lock-free snapshot of dynamic perspectives and grounded living world state.</summary>
    public PerspectiveGroundedSnapshot LatestPerspectiveGroundedSnapshot =>
        _perspectiveGroundedBuffer != null ? _perspectiveGroundedBuffer.Current.Data : default;

    private void InitializeDynamicPerspectiveAndGroundedWorld()
    {
        lock (_perspectiveGroundedSync)
        {
            if (_perspectiveGroundedInitialized) return;

            ulong seed = _config.Seed != 0 ? _config.Seed : 0x3249654F4F44954UL;
            _perspectiveEngine.Reset(PerspectiveMode.Off, CardinalViewAxis.North);

            // Seed default rotatable architectural pivot cranks anchored near the shelter plaza
            SVector3 anchor = _shelterCenterPos != default
                ? new SVector3(_shelterCenterPos.X, _shelterCenterPos.Y, _shelterCenterPos.Z)
                : new SVector3(0.0f, 64.0f, 0.0f);

            _perspectiveEngine.RegisterPivotCrank(PerspectivePivotCrank.Create(
                crankId: 1,
                pivotOrigin: anchor + new SVector3(6.0f, 2.0f, 0.0f),
                localArmOffsetA: new SVector3(-3.0f, 0.0f, 0.0f),
                localArmOffsetB: new SVector3(3.0f, 0.0f, 0.0f),
                axis: PivotRotationAxis.Y,
                initialStep: 0));

            _perspectiveEngine.RegisterPivotCrank(PerspectivePivotCrank.Create(
                crankId: 2,
                pivotOrigin: anchor + new SVector3(12.0f, 2.0f, 8.0f),
                localArmOffsetA: new SVector3(0.0f, 0.0f, -3.0f),
                localArmOffsetB: new SVector3(0.0f, 0.0f, 3.0f),
                axis: PivotRotationAxis.Y,
                initialStep: 1));

            _groundedWorldEngine.Reset(seed);
            _hasPrevGroundedHeroPos = false;
            _lastObservedNightBucket = 0;

            _perspectiveGroundedBuffer ??=
                new DoubleBufferedSnapshot<PerspectiveGroundedSnapshotFrame>(_perspectiveGroundedSnapshots[0]);
            PublishPerspectiveGroundedSnapshotLocked(0UL);
            _perspectiveGroundedInitialized = true;
        }
    }

    private void StepDynamicPerspectiveAndGroundedWorld(ulong microTickIndex)
    {
        if (!_perspectiveGroundedInitialized)
        {
            InitializeDynamicPerspectiveAndGroundedWorld();
        }

        SVector3 heroPos;
        bool heroGrounded;
        lock (_heroInputLock)
        {
            heroPos = _heroKinematicBody.Position;
            heroGrounded = _heroKinematicBody.IsGrounded;
        }

        float camYaw = _cameraController != null ? _cameraController.HeroYaw : 0.0f;
        float camPitch = _cameraController != null ? _cameraController.HeroPitch : 0.0f;
        ulong seed = _config.Seed != 0 ? _config.Seed : 0x3249654F4F44954UL;

        int hx = (int)MathF.Floor(heroPos.X);
        int hy = (int)MathF.Floor(heroPos.Y - 0.1f);
        int hz = (int)MathF.Floor(heroPos.Z);

        // Sample local biome & stratigraphic geology once per second (60 micro-ticks) for 0B steady-state overhead
        bool sampleContext = (microTickIndex % SimulationConstants.MicroTicksPerSimulationTick) == 0;
        BiomeId localBiome = BiomeId.Plains;
        StratigraphicLayerType localGeo = StratigraphicLayerType.Sedimentary;
        MaterialId keystoneMat = MaterialId.None;
        if (sampleContext)
        {
            localBiome = ContinuousBiomeBlender.GetBiomeAt(seed, hx, hz);
            if (_stratigraphy != null)
            {
                StratumSample stratum = _stratigraphy.SampleVoxel(hx, hy, hz);
                localGeo = stratum.LayerType;
                keystoneMat = stratum.EffectiveMaterial;
            }
        }

        // Check campfire night survival transitions
        var campfireSnap = LatestCampfireAndAbyssSnapshot.Campfire;
        ulong nightBucket = microTickIndex / CampNightCycleTicks;

        lock (_perspectiveGroundedSync)
        {
            if (_hasPrevGroundedHeroPos)
            {
                _groundedWorldEngine.RecordGroundedStep(in _prevGroundedHeroPos, in heroPos, heroGrounded);
            }
            _prevGroundedHeroPos = heroPos;
            _hasPrevGroundedHeroPos = true;

            if (nightBucket > _lastObservedNightBucket)
            {
                _lastObservedNightBucket = nightBucket;
                if (campfireSnap.PrimaryIsLit || campfireSnap.HeroCountsAsSleep)
                {
                    _groundedWorldEngine.RecordCampNightSurvived(
                        campfireSnap.PrimaryIsLit,
                        campfireSnap.HeroIsRestingAtFire || campfireSnap.HeroCountsAsSleep);
                }
            }

            if (sampleContext)
            {
                _groundedWorldEngine.UpdateContextualMystery(seed, localBiome, localGeo, hx, hz, keystoneMat);
            }

            // Evaluate active perspective mode
            if (_perspectiveEngine.Mode == PerspectiveMode.Fez && _voxelWorld != null)
            {
                _perspectiveEngine.TryResolveProjectedStepFromAnchor(
                    _voxelWorld,
                    in heroPos,
                    deltaU: 1,
                    deltaY: 0,
                    maxHalfDepth: DynamicPerspectivePlaneEngine.DefaultHalfDepthScan,
                    out _);
            }
            else if (_perspectiveEngine.Mode == PerspectiveMode.MonumentValley)
            {
                SVector3 eyePos = heroPos + new SVector3(0.0f, 1.65f, 0.0f);
                SMatrix4x4 viewProj = BuildWorkerViewProjection(
                    in eyePos,
                    camYaw,
                    camPitch,
                    _cachedPerspectiveFovRad,
                    _cachedPerspectiveAspect);

                _perspectiveEngine.EvaluateMonumentValleyBridges(
                    in viewProj,
                    DynamicPerspectivePlaneEngine.DefaultScreenTolerancePx,
                    _mvBridgeScratch);
            }

            PublishPerspectiveGroundedSnapshotLocked(microTickIndex);
        }
    }

    private bool TryHandlePerspectiveGroundedCommand(string cmd)
    {
        if (string.IsNullOrWhiteSpace(cmd)) return false;
        string[] parts = cmd.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0) return false;

        string verb = parts[0].ToLowerInvariant();
        if (verb is not ("/perspective" or "/rotateview" or "/grounded" or "/mystery"))
        {
            return false;
        }

        if (!_perspectiveGroundedInitialized)
        {
            InitializeDynamicPerspectiveAndGroundedWorld();
        }

        switch (verb)
        {
            case "/perspective":
                HandlePerspectiveCommand(parts);
                return true;
            case "/rotateview":
                HandleRotateViewCommand(parts);
                return true;
            case "/grounded":
                HandleGroundedCommand(parts);
                return true;
            case "/mystery":
                HandleMysteryCommand(parts);
                return true;
            default:
                return false;
        }
    }

    private void HandlePerspectiveCommand(string[] parts)
    {
        string arg = parts.Length >= 2 ? parts[1].ToLowerInvariant() : "status";
        PerspectiveMode mode;
        CardinalViewAxis axis;
        int bridgedCount;
        ProjectedSurfaceHit fezHit;

        lock (_perspectiveGroundedSync)
        {
            switch (arg)
            {
                case "fez":
                    _perspectiveEngine.SetMode(PerspectiveMode.Fez);
                    break;
                case "mv":
                case "monument":
                case "monumentvalley":
                    _perspectiveEngine.SetMode(PerspectiveMode.MonumentValley);
                    break;
                case "off":
                    _perspectiveEngine.SetMode(PerspectiveMode.Off);
                    break;
                case "status":
                    break;
                default:
                    _commandChat?.AddLogMessage("[color=#ffab40]Usage:[/color] /perspective [fez|mv|off|status]");
                    return;
            }

            mode = _perspectiveEngine.Mode;
            axis = _perspectiveEngine.ActiveAxis;
            var snap = _perspectiveEngine.BuildSnapshot((ulong)_currentSimMicroTick);
            bridgedCount = snap.BridgedPairCount;
            fezHit = snap.LatestFezSurface;
            PublishPerspectiveGroundedSnapshotLocked((ulong)_currentSimMicroTick);
        }

        if (mode == PerspectiveMode.Fez)
        {
            AlignCameraToCardinalAxis(axis);
        }

        string detail = mode switch
        {
            PerspectiveMode.Fez => $"Axis={axis} (collapsed 2.5D ledges={(fezHit.Found ? $"({fezHit.WorldX},{fezHit.WorldY},{fezHit.WorldZ})" : "scanning")})",
            PerspectiveMode.MonumentValley => $"Cranks={_perspectiveEngine.ActiveCrankCount}, VisualBridges={bridgedCount}",
            _ => "Standard 3D perspective"
        };

        _commandChat?.AddLogMessage($"[color=#64ffda]🧭 Perspective Mode:[/color] {mode} · {detail}");
        TriggerAlertBanner($"🧭 Perspective: {mode} ({detail})", 3.0f, new Color(0.4f, 0.95f, 0.85f));
    }

    private void HandleRotateViewCommand(string[] parts)
    {
        if (parts.Length < 2)
        {
            _commandChat?.AddLogMessage("[color=#ffab40]Usage:[/color] /rotateview <left|right>");
            return;
        }

        string dir = parts[1].ToLowerInvariant();
        if (dir is not ("left" or "right"))
        {
            _commandChat?.AddLogMessage("[color=#ffab40]Usage:[/color] /rotateview <left|right>");
            return;
        }

        bool rotateLeft = dir == "left";
        PerspectiveMode mode;
        CardinalViewAxis newAxis;
        int crankStep = 0;

        lock (_perspectiveGroundedSync)
        {
            if (_perspectiveEngine.Mode == PerspectiveMode.Off)
            {
                _perspectiveEngine.SetMode(PerspectiveMode.Fez);
            }

            mode = _perspectiveEngine.Mode;
            newAxis = rotateLeft ? _perspectiveEngine.RotateViewLeft() : _perspectiveEngine.RotateViewRight();

            if (mode == PerspectiveMode.MonumentValley)
            {
                _perspectiveEngine.RotateSelectedCrank(rotateLeft ? -1 : 1);
                if (_perspectiveEngine.TryGetCrank(_perspectiveEngine.SelectedCrankIndex, out var crank))
                {
                    crankStep = crank.StepIndex;
                }
            }

            PublishPerspectiveGroundedSnapshotLocked((ulong)_currentSimMicroTick);
        }

        AlignCameraToCardinalAxis(newAxis);

        string msg = mode == PerspectiveMode.MonumentValley
            ? $"Rotated view -> {newAxis} & Crank #{_perspectiveEngine.SelectedCrankIndex + 1} step {crankStep}."
            : $"Rotated Fez cardinal plane -> {newAxis}.";

        _commandChat?.AddLogMessage($"[color=#80d8ff]🔄 /rotateview {dir}:[/color] {msg}");
        TriggerAlertBanner($"🔄 View: {newAxis}", 2.2f, new Color(0.5f, 0.85f, 1.0f));
    }

    private void HandleGroundedCommand(string[] parts)
    {
        bool checkTravel = parts.Length >= 2 && parts[1].Equals("travel", StringComparison.OrdinalIgnoreCase);

        GroundedWorldSnapshot snap;
        string blockReason;
        GroundedMilestoneRequirements reqs;
        bool travelOk = false;
        FastTravelBlockCode travelCode = FastTravelBlockCode.None;

        lock (_perspectiveGroundedSync)
        {
            _groundedWorldEngine.EvaluateLicenseAndBlockState();
            snap = _groundedWorldEngine.BuildSnapshot((ulong)_currentSimMicroTick);
            blockReason = _groundedWorldEngine.FastTravelBlockedReason;
            reqs = _groundedWorldEngine.Requirements;

            if (checkTravel)
            {
                bool clearSky = IsHeroUnderOpenSky();
                travelOk = _groundedWorldEngine.TryAuthorizeAirshipDeparture(
                    atAirshipDock: false,
                    inCombatOrHazard: false,
                    hasClearSkyAbove: clearSky,
                    out travelCode);
                if (!travelOk)
                {
                    blockReason = GroundedLivingWorldEngine.GetBlockReasonText(travelCode);
                }
            }
        }

        string statusLine = string.Format(
            CultureInfo.InvariantCulture,
            "Footsteps: {0:F1}/{1:F0} m | Camp Nights: {2}/{3} | Tribe Standing: {4:P0}/{5:P0} | Airship License: {6}",
            snap.FootstepsMeters,
            reqs.RequiredFootstepsMeters,
            snap.CampNightsSurvived,
            reqs.RequiredCampNights,
            snap.LocalTribeStanding01,
            reqs.RequiredTribeStanding01,
            snap.AirshipLicenseEarned ? "EARNED" : "LOCKED");

        _commandChat?.AddLogMessage($"[color=#ffd180]🥾 Grounded Living World:[/color] {statusLine}");
        _commandChat?.AddLogMessage($"[color=#ff8a65]⚓ Fast-Travel Gate:[/color] {blockReason}");
        TriggerAlertBanner(
            snap.AirshipLicenseEarned ? "⚓ Airship License Earned (Dock Required)" : $"🥾 Grounded: {snap.FootstepsMeters:F0}m · {snap.CampNightsSurvived} Nights",
            3.2f,
            new Color(1.0f, 0.82f, 0.5f));
    }

    private void HandleMysteryCommand(string[] parts)
    {
        SVector3 heroPos;
        lock (_heroInputLock)
        {
            heroPos = _heroKinematicBody.Position;
        }

        ulong seed = _config.Seed != 0 ? _config.Seed : 0x3249654F4F44954UL;
        int hx = (int)MathF.Floor(heroPos.X);
        int hy = (int)MathF.Floor(heroPos.Y - 0.1f);
        int hz = (int)MathF.Floor(heroPos.Z);

        BiomeId biome = ContinuousBiomeBlender.GetBiomeAt(seed, hx, hz);
        StratigraphicLayerType geo = StratigraphicLayerType.Sedimentary;
        MaterialId mat = MaterialId.None;
        if (_stratigraphy != null)
        {
            StratumSample sample = _stratigraphy.SampleVoxel(hx, hy, hz);
            geo = sample.LayerType;
            mat = sample.EffectiveMaterial;
        }

        SeedContextualMystery mystery;
        int solvedCount;
        lock (_perspectiveGroundedSync)
        {
            mystery = _groundedWorldEngine.UpdateContextualMystery(seed, biome, geo, hx, hz, mat);
            solvedCount = _groundedWorldEngine.MysteriesSolvedCount;
            PublishPerspectiveGroundedSnapshotLocked((ulong)_currentSimMicroTick);
        }

        _commandChat?.AddLogMessage(
            $"[color=#ea80fc]🔮 Seed-Contextual Mystery (Seed 0x{seed:X}):[/color] " +
            $"Biome={mystery.Biome}, Geology={mystery.GeologyLayer} ({mystery.KeystoneMaterial}), Cell=({mystery.RegionCellX},{mystery.RegionCellZ}) | " +
            $"Glyphs=[{mystery.Glyph0}-{mystery.Glyph1}-{mystery.Glyph2}-{mystery.Glyph3}], " +
            $"Ritual=[{mystery.Ritual0} -> {mystery.Ritual1} -> {mystery.Ritual2}], " +
            $"Recipe=(Catalyst #{mystery.CatalystSlot}, Vessel #{mystery.VesselSlot}, Heat T{mystery.ThermalTier}) | Solved={solvedCount}");
    }

    private void AlignCameraToCardinalAxis(CardinalViewAxis axis)
    {
        float targetYaw = DynamicPerspectivePlaneEngine.GetCameraYawRadians(axis);
        if (System.Environment.CurrentManagedThreadId == _mainThreadId)
        {
            _cameraController?.SetHeroOrientation(targetYaw, -0.18f);
        }
        else
        {
            Callable.From(() => _cameraController?.SetHeroOrientation(targetYaw, -0.18f)).CallDeferred();
        }
    }

    private bool IsHeroUnderOpenSky()
    {
        if (_voxelWorld == null) return true;
        SVector3 heroPos;
        lock (_heroInputLock)
        {
            heroPos = _heroKinematicBody.Position;
        }

        int hx = (int)MathF.Floor(heroPos.X);
        int hy = (int)MathF.Floor(heroPos.Y + 2.0f);
        int hz = (int)MathF.Floor(heroPos.Z);
        for (int dy = 0; dy < 32; dy++)
        {
            if (_voxelWorld.GetVoxel(hx, hy + dy, hz).IsSolid) return false;
        }
        return true;
    }

    private static SMatrix4x4 BuildWorkerViewProjection(
        in SVector3 eyePos,
        float yawRad,
        float pitchRad,
        float fovRad,
        float aspect)
    {
        float cosPitch = MathF.Cos(pitchRad);
        SVector3 forward = new(
            -MathF.Sin(yawRad) * cosPitch,
            MathF.Sin(pitchRad),
            -MathF.Cos(yawRad) * cosPitch);
        SVector3 target = eyePos + forward;
        SMatrix4x4 view = SMatrix4x4.CreateLookAt(eyePos, target, SVector3.UnitY);
        SMatrix4x4 proj = SMatrix4x4.CreatePerspectiveFieldOfView(fovRad, aspect, 0.1f, 512.0f);
        return view * proj;
    }

    private void PublishPerspectiveGroundedSnapshotLocked(ulong microTickIndex)
    {
        if (_perspectiveGroundedBuffer == null) return;
        _perspectiveGroundedBufIdx = (_perspectiveGroundedBufIdx + 1) & 1;
        var frame = _perspectiveGroundedSnapshots[_perspectiveGroundedBufIdx];
        frame.Data = new PerspectiveGroundedSnapshot
        {
            Perspective = _perspectiveEngine.BuildSnapshot(microTickIndex),
            Grounded = _groundedWorldEngine.BuildSnapshot(microTickIndex),
            IsInitialized = true
        };
        _perspectiveGroundedBuffer.Publish(frame);
    }
}
