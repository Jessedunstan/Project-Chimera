using System;
using System.Runtime.CompilerServices;
using System.Threading;
using Chimera.Core.Common;
using Chimera.Core.Macro.Atmosphere;
using Chimera.Core.Macro.Biomes;
using Chimera.Core.Macro.Geology;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Micro.Society;
using Chimera.Core.Voxels;
using Chimera.Core.WorldGen.CavernBiomes;
using Chimera.Presentation.Godot.Voxel;
using Godot;
using GColor = Godot.Color;
using GVector2 = Godot.Vector2;
using GVector3 = Godot.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Overworld AAA Grass Breakthrough renderer (Ghost of Tsushima + Horizon Forbidden West hybrid):
/// drives 3 world-snapped LOD rings (LOD0 0..36m / 6,144 clumps, LOD1 31..92m / 6,144 clumps, LOD2 83..185m / 6,144 clumps)
/// directly on grass-eligible Overworld soil (<see cref="MaterialId.SoilLoam"/>, <see cref="MaterialId.SoilHumus"/>,
/// <see cref="MaterialId.SoilPeat"/>), excluding sand, water, alpine tarns, spillway lakes, steep cliffs,
/// snow-buried peaks, Z-sliced levels, and subterranean interiors. Zero steady-state GC.
/// </summary>
public partial class MainWorld
{
    private Node3D? _overworldGrassRoot;
    private MultiMesh? _overworldGrassLod0Mm;
    private MultiMeshInstance3D? _overworldGrassLod0Inst;
    private ShaderMaterial? _overworldGrassLod0Mat;
    private MultiMesh? _overworldGrassLod1Mm;
    private MultiMeshInstance3D? _overworldGrassLod1Inst;
    private ShaderMaterial? _overworldGrassLod1Mat;
    private MultiMesh? _overworldGrassLod2Mm;
    private MultiMeshInstance3D? _overworldGrassLod2Inst;
    private ShaderMaterial? _overworldGrassLod2Mat;

    private int _owGrassLastBaseX0 = int.MinValue;
    private int _owGrassLastBaseZ0 = int.MinValue;
    private bool _owGrassRing0Dirty = true;
    private readonly float[] _owGrassBuf0 = new float[AaaGrassSystem.Lod0InstanceCapacity * AaaGrassSystem.MultiMeshFloatsPerInstance];

    private int _owGrassLastBaseX1 = int.MinValue;
    private int _owGrassLastBaseZ1 = int.MinValue;
    private bool _owGrassRing1Dirty = true;
    private readonly float[] _owGrassBuf1 = new float[AaaGrassSystem.Lod1InstanceCapacity * AaaGrassSystem.MultiMeshFloatsPerInstance];

    private int _owGrassLastBaseX2 = int.MinValue;
    private int _owGrassLastBaseZ2 = int.MinValue;
    private bool _owGrassRing2Dirty = true;
    private readonly float[] _owGrassBuf2 = new float[AaaGrassSystem.Lod2InstanceCapacity * AaaGrassSystem.MultiMeshFloatsPerInstance];

    private struct OwGrassCachedCell
    {
        public int CellX;
        public int CellZ;
        public int VoxX;
        public int VoxY;
        public int VoxZ;
        public float RootX;
        public float RootY;
        public float RootZ;
        public float ContY;
        public byte State;        // 0 = Empty/Uncached, 1 = StaticRejected, 2 = VoxelRejected, 3 = HasGrass
        public byte GroundMat;    // (byte)MaterialId
        public byte UsedFallback; // 1 if evaluated while chunk was unloaded
    }

    private sealed class OwGrassRingSliceState
    {
        public bool InProgress;
        public bool HasWindow;
        public int NextDx;
        public int BaseX;
        public int BaseZ;
        public int HalfCells;
        public int GridDim;
        public int ElevStride;
        public float CellMeters;
        public float MinDist;
        public float MaxDist;
        public int MaxCapacity;
        public ulong SeedSalt;
        public GVector3 CamPos;
        public int GrassIdx;
        public GVector3 MinBounds;
        public GVector3 MaxBounds;
        public readonly float[] StagingBuffer;

        // Toroidal elevation & cell caches (preallocated once per LOD ring, 0-byte steady-state GC)
        public readonly OwGrassCachedCell[] Cells;
        public readonly float[] CellData;
        public readonly int[] ElevGx;
        public readonly int[] ElevGz;
        public readonly float[] ElevVal;

        public OwGrassRingSliceState(int capacity, int halfCells)
        {
            HalfCells = halfCells;
            GridDim = (2 * halfCells) + 1;
            ElevStride = GridDim + 1;
            StagingBuffer = new float[capacity * AaaGrassSystem.MultiMeshFloatsPerInstance];
            Cells = new OwGrassCachedCell[GridDim * GridDim];
            CellData = new float[GridDim * GridDim * AaaGrassSystem.MultiMeshFloatsPerInstance];
            ElevGx = new int[ElevStride * ElevStride];
            ElevGz = new int[ElevStride * ElevStride];
            ElevVal = new float[ElevStride * ElevStride];
            InvalidateCache();
        }

        public void InvalidateCache()
        {
            HasWindow = false;
            InProgress = false;
            for (int i = 0; i < Cells.Length; i++)
            {
                Cells[i].CellX = int.MinValue;
                Cells[i].State = 0;
            }
            Array.Fill(ElevGx, int.MinValue);
        }
    }

    private readonly OwGrassRingSliceState _owRingSlice0 = new(AaaGrassSystem.Lod0InstanceCapacity, AaaGrassSystem.Lod0HalfCells);
    private readonly OwGrassRingSliceState _owRingSlice1 = new(AaaGrassSystem.Lod1InstanceCapacity, AaaGrassSystem.Lod1HalfCells);
    private readonly OwGrassRingSliceState _owRingSlice2 = new(AaaGrassSystem.Lod2InstanceCapacity, AaaGrassSystem.Lod2HalfCells);
    private int _owGrassRemeshCheckCooldown;

    private float _overworldGrassLastSliceY = VoxelSliceCapRenderer.SliceDisabledSentinel;
    private int _owGrassLastRemeshCount = -1;
    private int _owGrassLastLoadedChunks = -1;
    private bool _owGrassLastMesherSmooth = true;
    private ulong _owGrassLastSeedSalt;
    private volatile bool _overworldGrassDirty = true;

    private void InitializeOverworldAaaGrass()
    {
        if (_overworldGrassRoot != null && IsInstanceValid(_overworldGrassRoot)) return;

        _overworldGrassRoot = new Node3D { Name = "OverworldAaaGrassRoot" };
        AddChild(_overworldGrassRoot);

        _overworldGrassLod0Mat = AaaGrassSystem.CreateAaaGrassShaderMaterial(
            isRadial: false,
            GVector3.Zero,
            AaaGrassSystem.Lod0MinDistMeters,
            AaaGrassSystem.Lod0MaxDistMeters,
            AaaGrassSystem.Lod0FadeInMeters,
            AaaGrassSystem.Lod0FadeOutMeters);
        _overworldGrassLod1Mat = AaaGrassSystem.CreateAaaGrassShaderMaterial(
            isRadial: false,
            GVector3.Zero,
            AaaGrassSystem.Lod1MinDistMeters,
            AaaGrassSystem.Lod1MaxDistMeters,
            AaaGrassSystem.Lod1FadeInMeters,
            AaaGrassSystem.Lod1FadeOutMeters);
        _overworldGrassLod2Mat = AaaGrassSystem.CreateAaaGrassShaderMaterial(
            isRadial: false,
            GVector3.Zero,
            AaaGrassSystem.Lod2MinDistMeters,
            AaaGrassSystem.Lod2MaxDistMeters,
            AaaGrassSystem.Lod2FadeInMeters,
            AaaGrassSystem.Lod2FadeOutMeters);

        (_overworldGrassLod0Mm, _overworldGrassLod0Inst) = CreateOverworldGrassLayer(
            "OverworldAaaGrassLod0",
            AaaGrassSystem.Lod0InstanceCapacity,
            AaaGrassSystem.BuildGrassLod0ClumpMesh(),
            _overworldGrassLod0Mat);
        (_overworldGrassLod1Mm, _overworldGrassLod1Inst) = CreateOverworldGrassLayer(
            "OverworldAaaGrassLod1",
            AaaGrassSystem.Lod1InstanceCapacity,
            AaaGrassSystem.BuildGrassLod1ClumpMesh(),
            _overworldGrassLod1Mat);
        (_overworldGrassLod2Mm, _overworldGrassLod2Inst) = CreateOverworldGrassLayer(
            "OverworldAaaGrassLod2",
            AaaGrassSystem.Lod2InstanceCapacity,
            AaaGrassSystem.BuildGrassLod2ClumpMesh(),
            _overworldGrassLod2Mat);

        _overworldGrassDirty = true;
    }

    private (MultiMesh, MultiMeshInstance3D) CreateOverworldGrassLayer(
        string name,
        int capacity,
        ArrayMesh mesh,
        ShaderMaterial mat)
    {
        var mm = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseColors = true,
            UseCustomData = true,
            InstanceCount = capacity,
            VisibleInstanceCount = 0,
            Mesh = mesh
        };
        var inst = new MultiMeshInstance3D
        {
            Name = name,
            Multimesh = mm,
            MaterialOverride = mat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            ExtraCullMargin = 24.0f
        };
        _overworldGrassRoot!.AddChild(inst);
        return (mm, inst);
    }

    private void SetOverworldAaaGrassVisible(bool visible)
    {
        if (_overworldGrassRoot != null && IsInstanceValid(_overworldGrassRoot) && _overworldGrassRoot.Visible != visible)
        {
            _overworldGrassRoot.Visible = visible;
        }
    }

    private void UpdateOverworldAaaGrass()
    {
        if (IsRadialHollowEarthActive)
        {
            SetOverworldAaaGrassVisible(false);
            return;
        }

        if (_cameraController == null || _voxelWorld == null || _stratigraphy == null) return;

        if (_overworldGrassRoot == null || !IsInstanceValid(_overworldGrassRoot))
        {
            InitializeOverworldAaaGrass();
        }
        if (_overworldGrassLod0Mm == null || _overworldGrassLod1Mm == null || _overworldGrassLod2Mm == null) return;

        GVector3 heroPos = _cameraController.HeroPosition;
        GVector3 heroVel = _cameraController.HeroVelocity;
        GVector3 camPos = (_cameraController.Camera != null && IsInstanceValid(_cameraController.Camera))
            ? _cameraController.Camera.GlobalPosition
            : heroPos;

        ulong microTick = _snapshotBuffer?.Current?.MicroTickIndex ?? (ulong)_currentSimMicroTick;
        float camSurfY = _stratigraphy.GetContinuousSurfaceElevation(camPos.X, camPos.Z);
        var camCavAtmo = CavernAtmosphereBlender.Evaluate(camPos.Y, camSurfY, in _currentCavernBiomeBlend, microTick);
        bool camDeepUnderground = camPos.Y < (camSurfY - 3.5f);

        if (camCavAtmo.IsSubterraneanDominant || camDeepUnderground)
        {
            SetOverworldAaaGrassVisible(false);
            return;
        }

        SetOverworldAaaGrassVisible(true);

        if (MathF.Abs(_currentSliceY - _overworldGrassLastSliceY) > 0.1f)
        {
            _overworldGrassLastSliceY = _currentSliceY;
            // Slice height changes only re-filter cached cells against _currentSliceY; keep toroidal cache intact.
            _owRingSlice0.InProgress = false;
            _owRingSlice1.InProgress = false;
            _owRingSlice2.InProgress = false;
            _owGrassRing0Dirty = true;
            _owGrassRing1Dirty = true;
            _owGrassRing2Dirty = true;
        }

        int remeshSeq = Volatile.Read(ref _remeshChunkMeshCount);
        bool remeshChanged = remeshSeq != _owGrassLastRemeshCount;
        if (remeshChanged)
        {
            _owGrassLastRemeshCount = remeshSeq;
            _owGrassLastLoadedChunks = _loadedChunkCount;
            RevalidateAllOverworldGrassLods(checkAllChunks: true);
        }
        else if (_owGrassRemeshCheckCooldown-- <= 0)
        {
            _owGrassRemeshCheckCooldown = 90;
            if (_loadedChunkCount != _owGrassLastLoadedChunks)
            {
                _owGrassLastLoadedChunks = _loadedChunkCount;
                RevalidateAllOverworldGrassLods(checkAllChunks: false);
            }
        }

        // Update per-frame wind, sim time, sun direction, player velocity wake, mount/crab & actor2 touch-bending uniforms
        float simTime = microTick * SimulationConstants.FixedMicroDeltaTime;
        GVector2 windDir = new(0.85f, 0.52f);
        float windStrength = 0.90f;
        if (_snapshotBuffer != null)
        {
            var env = _snapshotBuffer.Current.Environment;
            GVector2 w = new(env.WindVelocityX, env.WindVelocityZ);
            float wLenSq = w.LengthSquared();
            if (wLenSq > 1e-4f)
            {
                float wLen = MathF.Sqrt(wLenSq);
                windDir = w / wLen;
                windStrength = Math.Clamp(0.45f + wLen * 0.10f, 0.55f, 1.85f);
            }
        }

        GVector3 sunDir = (_sunLight != null && IsInstanceValid(_sunLight) && DisplayServer.GetName() != "headless")
            ? _sunLight.GlobalTransform.Basis.Z
            : new GVector3(0.40f, 0.84f, 0.36f);
        GVector3 mountPos = ResolveNearestOverworldMountPos(heroPos, out float mountRadius);
        GVector3 actorPos2 = ResolveNearestOverworldActor2Pos(heroPos);

        UpdateOverworldGrassUniforms(_overworldGrassLod0Mat, simTime, windDir, windStrength, heroPos, heroVel, mountPos, mountRadius, actorPos2, sunDir);
        UpdateOverworldGrassUniforms(_overworldGrassLod1Mat, simTime, windDir, windStrength, heroPos, heroVel, mountPos, mountRadius, actorPos2, sunDir);
        UpdateOverworldGrassUniforms(_overworldGrassLod2Mat, simTime, windDir, windStrength, heroPos, heroVel, mountPos, mountRadius, actorPos2, sunDir);

        ulong seedSalt = _config.Seed ^ 0xA3C59AC3B72D1E07UL;
        if (_owGrassLastMesherSmooth != _initialMesherSmooth || _owGrassLastSeedSalt != seedSalt)
        {
            _owGrassLastMesherSmooth = _initialMesherSmooth;
            _owGrassLastSeedSalt = seedSalt;
            InvalidateOverworldGrassCaches();
            _owGrassRing0Dirty = true;
            _owGrassRing1Dirty = true;
            _owGrassRing2Dirty = true;
            _overworldGrassDirty = false;
        }
        else if (_overworldGrassDirty)
        {
            _overworldGrassDirty = false;
            RevalidateAllOverworldGrassLods(checkAllChunks: true);
        }

        CheckOwRingMoved(camPos, AaaGrassSystem.Lod0CellMeters, ref _owGrassLastBaseX0, ref _owGrassLastBaseZ0, ref _owGrassRing0Dirty);
        CheckOwRingMoved(camPos, AaaGrassSystem.Lod1CellMeters, ref _owGrassLastBaseX1, ref _owGrassLastBaseZ1, ref _owGrassRing1Dirty);
        CheckOwRingMoved(camPos, AaaGrassSystem.Lod2CellMeters, ref _owGrassLastBaseX2, ref _owGrassLastBaseZ2, ref _owGrassRing2Dirty);

        var climate = AlpineClimateSettings.Default;

        // Time-budgeted toroidal ring updates (<= 0.8ms/frame steady state, LOD0 priority)
        if (_owGrassRing0Dirty && !_owRingSlice0.InProgress)
        {
            _owGrassRing0Dirty = false;
            BeginOverworldGrassRingSlice(
                _owRingSlice0, camPos,
                AaaGrassSystem.Lod0CellMeters,
                AaaGrassSystem.Lod0MinDistMeters, AaaGrassSystem.Lod0MaxDistMeters,
                AaaGrassSystem.Lod0InstanceCapacity,
                seedSalt ^ 0x1122334455667788UL);
        }
        else if (_owGrassRing1Dirty && !_owRingSlice1.InProgress)
        {
            _owGrassRing1Dirty = false;
            BeginOverworldGrassRingSlice(
                _owRingSlice1, camPos,
                AaaGrassSystem.Lod1CellMeters,
                AaaGrassSystem.Lod1MinDistMeters, AaaGrassSystem.Lod1MaxDistMeters,
                AaaGrassSystem.Lod1InstanceCapacity,
                seedSalt ^ 0x2233445566778899UL);
        }
        else if (_owGrassRing2Dirty && !_owRingSlice2.InProgress)
        {
            _owGrassRing2Dirty = false;
            BeginOverworldGrassRingSlice(
                _owRingSlice2, camPos,
                AaaGrassSystem.Lod2CellMeters,
                AaaGrassSystem.Lod2MinDistMeters, AaaGrassSystem.Lod2MaxDistMeters,
                AaaGrassSystem.Lod2InstanceCapacity,
                seedSalt ^ 0x33445566778899AAUL);
        }

        if (_owRingSlice0.InProgress)
        {
            StepOverworldGrassRingSlice(_overworldGrassLod0Mm, _owGrassBuf0, _owRingSlice0, in climate);
        }
        else if (_owRingSlice1.InProgress)
        {
            StepOverworldGrassRingSlice(_overworldGrassLod1Mm, _owGrassBuf1, _owRingSlice1, in climate);
        }
        else if (_owRingSlice2.InProgress)
        {
            StepOverworldGrassRingSlice(_overworldGrassLod2Mm, _owGrassBuf2, _owRingSlice2, in climate);
        }
    }

    private void RevalidateAllOverworldGrassLods(bool checkAllChunks)
    {
        RevalidateOverworldGrassRing(_owRingSlice0, ref _owGrassRing0Dirty, checkAllChunks);
        RevalidateOverworldGrassRing(_owRingSlice1, ref _owGrassRing1Dirty, checkAllChunks);
        RevalidateOverworldGrassRing(_owRingSlice2, ref _owGrassRing2Dirty, checkAllChunks);
    }

    private void RevalidateOverworldGrassRing(OwGrassRingSliceState ring, ref bool ringDirty, bool checkAllChunks)
    {
        if (ring.InProgress)
        {
            ring.InProgress = false;
        }
        if (ring.HasWindow)
        {
            if (RevalidateRingVoxelGround(ring, checkAllChunks: checkAllChunks))
            {
                ringDirty = true;
            }
        }
        else
        {
            ringDirty = true;
        }
    }

    private static void CheckOwRingMoved(
        GVector3 camPos,
        float cellMeters,
        ref int lastBaseX,
        ref int lastBaseZ,
        ref bool ringDirty)
    {
        int bx = (int)MathF.Floor(camPos.X / cellMeters);
        int bz = (int)MathF.Floor(camPos.Z / cellMeters);
        if (bx != lastBaseX || bz != lastBaseZ)
        {
            lastBaseX = bx;
            lastBaseZ = bz;
            ringDirty = true;
        }
    }

    private GVector3 ResolveNearestOverworldMountPos(GVector3 heroPos, out float mountRadius)
    {
        GVector3 bestPos = new(0.0f, -100000.0f, 0.0f);
        float bestDistSq = 40.0f * 40.0f;
        mountRadius = 1.65f;

        if (_mountedSkyCreatureId >= 0 && _mountedSkyCreatureId < _skyCreatureEngine.CreatureCount)
        {
            var anchor = _skyCreatureEngine.Creatures[_mountedSkyCreatureId].DorsalDeckAnchor;
            mountRadius = 2.40f;
            return new GVector3(anchor.X, anchor.Y - 1.1f, anchor.Z);
        }

        if (_phaseEMountsSnapshotBuffer != null)
        {
            var packet = _phaseEMountsSnapshotBuffer.Current;
            if (packet.Active)
            {
                var c = packet.Crab.BodyCenterWorld;
                GVector3 crabPos = new(c.X, c.Y, c.Z);
                float dSq = crabPos.DistanceSquaredTo(heroPos);
                if (dSq < bestDistSq)
                {
                    bestDistSq = dSq;
                    bestPos = crabPos;
                    mountRadius = 4.20f;
                }

                for (int i = 0; i < packet.MountCount; i++)
                {
                    var mp = packet.Mounts[i].Position;
                    GVector3 gmp = new(mp.X, mp.Y, mp.Z);
                    float mdSq = gmp.DistanceSquaredTo(heroPos);
                    if (mdSq < bestDistSq)
                    {
                        bestDistSq = mdSq;
                        bestPos = gmp;
                        mountRadius = 1.85f;
                    }
                }
            }
        }

        if (_phaseECrabEngine != null && TryGetPhaseECrabCarapaceBounds(out var pCrabCenter, out _, out var pCrabHalf, out _))
        {
            GVector3 gCrab = new(pCrabCenter.X, pCrabCenter.Y, pCrabCenter.Z);
            float dSq = gCrab.DistanceSquaredTo(heroPos);
            if (dSq < bestDistSq)
            {
                bestDistSq = dSq;
                bestPos = gCrab;
                mountRadius = Math.Clamp(MathF.Max(pCrabHalf.X, pCrabHalf.Z) + 0.85f, 3.0f, 6.5f);
            }
        }

        if (_crabLatestPose.Tick != 0)
        {
            var bc = _crabLatestPose.BodyCenter;
            GVector3 crabBody = new(bc.X, bc.Y, bc.Z);
            float dSq = crabBody.DistanceSquaredTo(heroPos);
            if (dSq < bestDistSq)
            {
                bestPos = crabBody;
                mountRadius = Math.Clamp(_crabLatestPose.LegLength * 0.90f, 3.0f, 6.5f);
            }
        }

        return bestPos;
    }

    private GVector3 ResolveNearestOverworldActor2Pos(GVector3 heroPos)
    {
        GVector3 bestPos = new(0.0f, -100000.0f, 0.0f);
        float bestDistSq = 40.0f * 40.0f;

        for (int i = 0; i < PledgedCompanionRoster.MaxCompanions; i++)
        {
            if (!_companionStatus[i].TryRead(out var cs)) continue;
            GVector3 cp = new(cs.Position.X, cs.Position.Y, cs.Position.Z);
            float dSq = cp.DistanceSquaredTo(heroPos);
            if (dSq < bestDistSq)
            {
                bestDistSq = dSq;
                bestPos = cp;
            }
        }

        if (_creatureAgents != null)
        {
            for (int i = 0; i < _creatureAgents.Length; i++)
            {
                ref readonly var agent = ref _creatureAgents[i];
                if (!agent.IsAlive) continue;
                GVector3 ap = new(agent.Position.X, agent.Position.Y, agent.Position.Z);
                float dSq = ap.DistanceSquaredTo(heroPos);
                if (dSq < bestDistSq)
                {
                    bestDistSq = dSq;
                    bestPos = ap;
                }
            }
        }

        return bestPos;
    }

    private static void UpdateOverworldGrassUniforms(
        ShaderMaterial? mat,
        float simTime,
        GVector2 windDir,
        float windStrength,
        GVector3 playerPos,
        GVector3 playerVel,
        GVector3 mountPos,
        float mountRadius,
        GVector3 actorPos2,
        GVector3 sunDir)
    {
        if (mat == null) return;
        mat.SetShaderParameter(AaaGrassSystem.UniformSimTime, simTime);
        mat.SetShaderParameter(AaaGrassSystem.UniformWindDir, windDir);
        mat.SetShaderParameter(AaaGrassSystem.UniformWindStrength, windStrength);
        mat.SetShaderParameter(AaaGrassSystem.UniformPlayerPos, playerPos);
        mat.SetShaderParameter(AaaGrassSystem.UniformPlayerVel, playerVel);
        mat.SetShaderParameter(AaaGrassSystem.UniformMountPos, mountPos);
        mat.SetShaderParameter(AaaGrassSystem.UniformMountRadius, mountRadius);
        mat.SetShaderParameter(AaaGrassSystem.UniformActorPos2, actorPos2);
        mat.SetShaderParameter(AaaGrassSystem.UniformSunDir, sunDir);
    }

    private void InvalidateOverworldGrassCaches()
    {
        _owRingSlice0.InvalidateCache();
        _owRingSlice1.InvalidateCache();
        _owRingSlice2.InvalidateCache();
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int WrapToroidal(int coord, int dim)
    {
        int m = coord % dim;
        return m < 0 ? m + dim : m;
    }

    private float GetToroidalOverworldElevation(OwGrassRingSliceState state, int gx, int gz, float cellMeters)
    {
        int stride = state.ElevStride;
        int sx = WrapToroidal(gx, stride);
        int sz = WrapToroidal(gz, stride);
        int idx = sx * stride + sz;
        if (state.ElevGx[idx] == gx && state.ElevGz[idx] == gz)
        {
            return state.ElevVal[idx];
        }

        float val = _stratigraphy!.GetContinuousSurfaceElevation(gx * cellMeters, gz * cellMeters);
        state.ElevGx[idx] = gx;
        state.ElevGz[idx] = gz;
        state.ElevVal[idx] = val;
        return val;
    }

    private void BeginOverworldGrassRingSlice(
        OwGrassRingSliceState state,
        GVector3 camPos,
        float cellMeters,
        float minDist,
        float maxDist,
        int maxCapacity,
        ulong seedSalt)
    {
        state.InProgress = true;
        state.NextDx = -state.HalfCells;
        state.BaseX = (int)MathF.Floor(camPos.X / cellMeters);
        state.BaseZ = (int)MathF.Floor(camPos.Z / cellMeters);
        state.CellMeters = cellMeters;
        state.MinDist = minDist;
        state.MaxDist = maxDist;
        state.MaxCapacity = maxCapacity;
        state.SeedSalt = seedSalt;
        state.CamPos = camPos;
        state.GrassIdx = 0;
        state.MinBounds = new GVector3(float.PositiveInfinity, float.PositiveInfinity, float.PositiveInfinity);
        state.MaxBounds = new GVector3(float.NegativeInfinity, float.NegativeInfinity, float.NegativeInfinity);
    }

    private void StepOverworldGrassRingSlice(
        MultiMesh mm,
        float[] liveBuffer,
        OwGrassRingSliceState state,
        in AlpineClimateSettings climate)
    {
        long startTicks = System.Diagnostics.Stopwatch.GetTimestamp();
        double budgetMs = mm.VisibleInstanceCount == 0 ? 1.5 : 0.8;
        long budgetTicks = (long)(budgetMs * System.Diagnostics.Stopwatch.Frequency / 1000.0);

        int baseX = state.BaseX;
        int baseZ = state.BaseZ;
        int halfCells = state.HalfCells;
        int gridDim = state.GridDim;
        float cellMeters = state.CellMeters;
        GVector3 camPos = state.CamPos;
        int maxCapacity = state.MaxCapacity;
        ulong seedSalt = state.SeedSalt;

        float paddedMin = MathF.Max(0.0f, state.MinDist - cellMeters * 1.5f);
        float paddedMax = state.MaxDist + cellMeters * 1.5f;
        float paddedMinSq = paddedMin * paddedMin;
        float paddedMaxSq = paddedMax * paddedMax;

        bool sliceActive = _currentSliceY < VoxelSliceCapRenderer.SliceDisabledSentinel;
        float sliceLimitY = _currentSliceY + 0.02f;
        float seaWaterFloor = _config.WaterSeaLevelY + 0.55f;
        bool refineCloseSmooth = _initialMesherSmooth && cellMeters <= 1.0f;

        GVector3 minBounds = state.MinBounds;
        GVector3 maxBounds = state.MaxBounds;
        int grassIdx = state.GrassIdx;
        float[] bulkBuffer = state.StagingBuffer;
        OwGrassCachedCell[] cells = state.Cells;
        float[] cellData = state.CellData;

        ChunkCoord cachedCoord = new(int.MinValue, int.MinValue, int.MinValue);
        VoxelChunk? cachedChunk = null;

        int sx = WrapToroidal(baseX + state.NextDx, gridDim);
        int startSz = WrapToroidal(baseZ - halfCells, gridDim);

        for (; state.NextDx <= halfCells && grassIdx < maxCapacity; state.NextDx++)
        {
            int dX = state.NextDx;
            int iX = baseX + dX;
            int rowOffset = sx * gridDim;
            int sz = startSz;

            for (int dZ = -halfCells; dZ <= halfCells && grassIdx < maxCapacity; dZ++)
            {
                int iZ = baseZ + dZ;
                int slot = rowOffset + sz;
                if (++sz == gridDim) sz = 0;

                ref OwGrassCachedCell cell = ref cells[slot];
                if (cell.CellX != iX || cell.CellZ != iZ)
                {
                    EvaluateAndCacheOverworldGrassCell(
                        state,
                        ref cell,
                        slot,
                        iX,
                        iZ,
                        cellMeters,
                        seedSalt,
                        seaWaterFloor,
                        refineCloseSmooth,
                        in climate,
                        ref cachedCoord,
                        ref cachedChunk);
                }

                if (cell.State != 3) continue;
                if (sliceActive && cell.RootY > sliceLimitY) continue;

                float hDx = cell.RootX - camPos.X;
                float hDz = cell.RootZ - camPos.Z;
                float hDistSq = (hDx * hDx) + (hDz * hDz);
                if (hDistSq > paddedMaxSq) continue;

                float dyCam = cell.ContY - camPos.Y;
                float distSq = hDistSq + (dyCam * dyCam);
                if (distSq > paddedMaxSq || distSq < paddedMinSq) continue;

                int srcOff = slot * AaaGrassSystem.MultiMeshFloatsPerInstance;
                int dstOff = grassIdx * AaaGrassSystem.MultiMeshFloatsPerInstance;
                cellData.AsSpan(srcOff, AaaGrassSystem.MultiMeshFloatsPerInstance)
                    .CopyTo(bulkBuffer.AsSpan(dstOff, AaaGrassSystem.MultiMeshFloatsPerInstance));
                grassIdx++;

                if (cell.RootX < minBounds.X) minBounds.X = cell.RootX;
                if (cell.RootY < minBounds.Y) minBounds.Y = cell.RootY;
                if (cell.RootZ < minBounds.Z) minBounds.Z = cell.RootZ;
                if (cell.RootX > maxBounds.X) maxBounds.X = cell.RootX;
                if (cell.RootY > maxBounds.Y) maxBounds.Y = cell.RootY;
                if (cell.RootZ > maxBounds.Z) maxBounds.Z = cell.RootZ;
            }

            if (++sx == gridDim) sx = 0;

            if ((System.Diagnostics.Stopwatch.GetTimestamp() - startTicks) >= budgetTicks)
            {
                state.NextDx++;
                state.GrassIdx = grassIdx;
                state.MinBounds = minBounds;
                state.MaxBounds = maxBounds;
                return;
            }
        }

        state.InProgress = false;
        state.HasWindow = true;
        state.GrassIdx = grassIdx;

        if (grassIdx > 0)
        {
            int activeFloats = grassIdx * AaaGrassSystem.MultiMeshFloatsPerInstance;
            bool unchanged = mm.VisibleInstanceCount == grassIdx
                && bulkBuffer.AsSpan(0, activeFloats).SequenceEqual(liveBuffer.AsSpan(0, activeFloats));
            if (!unchanged)
            {
                bulkBuffer.AsSpan(0, activeFloats).CopyTo(liveBuffer.AsSpan(0, activeFloats));
                mm.VisibleInstanceCount = grassIdx;
                GVector3 pad = new(1.5f, 1.5f, 1.5f);
                mm.CustomAabb = new Aabb(minBounds - pad, (maxBounds - minBounds) + pad * 2.0f);
                RenderingServer.MultimeshSetBuffer(mm.GetRid(), liveBuffer);
            }
        }
        else if (mm.VisibleInstanceCount != 0)
        {
            mm.VisibleInstanceCount = 0;
            mm.CustomAabb = new Aabb(camPos, GVector3.One);
        }
    }

    private void EvaluateAndCacheOverworldGrassCell(
        OwGrassRingSliceState state,
        ref OwGrassCachedCell cell,
        int slot,
        int iX,
        int iZ,
        float cellMeters,
        ulong seedSalt,
        float seaWaterFloor,
        bool refineCloseSmooth,
        in AlpineClimateSettings climate,
        ref ChunkCoord cachedCoord,
        ref VoxelChunk? cachedChunk)
    {
        cell.CellX = iX;
        cell.CellZ = iZ;

        ulong h = HashOverworldGrassCell(seedSalt, iX, iZ);
        float u3 = ((h >> 48) & 0xFFFFUL) / 65535.0f;
        if (u3 <= 0.14f)
        {
            cell.State = 1;
            return;
        }

        float u0 = (h & 0xFFFFUL) / 65535.0f;
        float u1 = ((h >> 16) & 0xFFFFUL) / 65535.0f;
        float u2 = ((h >> 32) & 0xFFFFUL) / 65535.0f;

        float fx = 0.12f + 0.76f * u0;
        float fz = 0.12f + 0.76f * u1;
        float wx = (iX + fx) * cellMeters;
        float wz = (iZ + fz) * cellMeters;

        float h00 = GetToroidalOverworldElevation(state, iX, iZ, cellMeters);
        float h10 = GetToroidalOverworldElevation(state, iX + 1, iZ, cellMeters);
        float h01 = GetToroidalOverworldElevation(state, iX, iZ + 1, cellMeters);
        float h11 = GetToroidalOverworldElevation(state, iX + 1, iZ + 1, cellMeters);

        float approxY = (h00 * (1.0f - fx) + h10 * fx) * (1.0f - fz)
                      + (h01 * (1.0f - fx) + h11 * fx) * fz;
        if (approxY <= seaWaterFloor - 0.5f)
        {
            cell.State = 1;
            return;
        }

        float sdx = ((h10 - h00) * (1.0f - fz) + (h11 - h01) * fz) / cellMeters;
        float sdz = ((h01 - h00) * (1.0f - fx) + (h11 - h10) * fx) / cellMeters;
        float slopeSq = (sdx * sdx) + (sdz * sdz);
        if (slopeSq > 0.48f)
        {
            cell.State = 1;
            return;
        }

        float contY = refineCloseSmooth
            ? _stratigraphy!.GetContinuousSurfaceElevation(wx, wz)
            : approxY;
        if (contY <= seaWaterFloor)
        {
            cell.State = 1;
            return;
        }

        // Alpine snow line exclusion
        float tempK = AlpineSurfaceClimate.SurfaceTemperatureK(_config.Seed, wx, contY, wz, _config.WaterSeaLevelY, in climate);
        float frost = AlpineSurfaceClimate.FrostIndex01(tempK, in climate);
        if (frost > 0.52f)
        {
            cell.State = 1;
            return;
        }

        int voxX = (int)MathF.Floor(wx);
        int voxZ = (int)MathF.Floor(wz);
        int voxY = (int)MathF.Floor(contY);
        float rootY = _initialMesherSmooth ? (contY - 0.04f) : (voxY + 0.97f);

        cell.VoxX = voxX;
        cell.VoxY = voxY;
        cell.VoxZ = voxZ;
        cell.RootX = wx;
        cell.RootY = rootY;
        cell.RootZ = wz;
        cell.ContY = contY;

        if (!TryResolveOverworldGrassGroundMaterial(
                wx, wz, voxX, voxY, voxZ,
                ref cachedCoord, ref cachedChunk,
                out MaterialId groundMat, out byte usedFallback))
        {
            cell.State = 2;
            cell.GroundMat = 0;
            cell.UsedFallback = usedFallback;
            return;
        }

        cell.State = 3;
        cell.GroundMat = (byte)groundMat;
        cell.UsedFallback = usedFallback;

        float aridity = AlpineSurfaceClimate.SteppeAridity01(_config.Seed, wx, wz);
        float dryness01 = Math.Clamp(MathF.Max(aridity, frost * 1.35f) + (slopeSq * 0.25f) + ((u2 - 0.5f) * 0.16f), 0.0f, 1.0f);

        GVector3 surfNormal = new GVector3(-sdx, 1.0f, -sdz).Normalized();
        GVector3 up = GVector3.Up.Lerp(surfNormal, 0.70f).Normalized();
        GVector3 refAx = MathF.Abs(up.Y) < 0.9f ? GVector3.Up : GVector3.Right;
        GVector3 right = refAx.Cross(up).Normalized();
        float yaw = u2 * TwoPiTrees;
        GVector3 rotRight = (right * MathF.Cos(yaw) + up.Cross(right) * MathF.Sin(yaw)).Normalized();
        GVector3 rotFwd = rotRight.Cross(up).Normalized();
        Basis basis = new(rotRight, up, rotFwd);

        float gWidth = 0.72f + u0 * 0.44f;
        float gHeight = (0.58f + u1 * 0.56f) * (groundMat == MaterialId.SoilHumus ? 0.92f : 1.06f);
        Basis scaledBasis = basis.ScaledLocal(new GVector3(gWidth, gHeight, gWidth));
        float slopeTan = MathF.Sqrt(MathF.Max(0.0f, slopeSq));
        float clumpRadius = 0.24f * gWidth;
        float sinkY = clumpRadius * slopeTan + 0.05f;
        float seatedY = (_initialMesherSmooth ? contY : (voxY + 1.0f)) - sinkY;
        cell.RootY = seatedY;
        GVector3 rootPos = new(wx, seatedY, wz);

        GColor gCol = groundMat switch
        {
            MaterialId.SoilHumus => new GColor(0.13f + u2 * 0.08f, 0.40f + u1 * 0.12f, 0.14f + u3 * 0.06f),
            MaterialId.SoilPeat => new GColor(0.20f + u2 * 0.09f, 0.37f + u1 * 0.11f, 0.16f + u3 * 0.05f),
            _ => new GColor(0.18f + u2 * 0.10f, 0.48f + u1 * 0.14f, 0.16f + u3 * 0.06f)
        };
        GColor customData = new(dryness01, u2, u3, gHeight);

        AaaGrassSystem.WriteMultiMeshInstance(state.CellData, slot, in scaledBasis, in rootPos, in gCol, in customData);
    }

    private bool TryResolveOverworldGrassGroundMaterial(
        float wx,
        float wz,
        int voxX,
        int voxY,
        int voxZ,
        ref ChunkCoord cachedCoord,
        ref VoxelChunk? cachedChunk,
        out MaterialId groundMat,
        out byte usedFallback)
    {
        ChunkCoord coord = VoxelWorld.WorldToChunk(voxX, voxY, voxZ, out int lx, out int ly, out int lz);
        if (coord != cachedCoord)
        {
            cachedCoord = coord;
            _voxelWorld!.TryGetChunk(coord, out cachedChunk);
        }

        if (cachedChunk != null)
        {
            usedFallback = 0;
            var groundV = cachedChunk.GetVoxel(lx, ly, lz);
            if (!groundV.IsSolid || groundV.IsFluid)
            {
                groundMat = MaterialId.None;
                return false;
            }

            var aboveV = (ly + 1 < VoxelChunk.SizeY)
                ? cachedChunk.GetVoxel(lx, ly + 1, lz)
                : _voxelWorld!.GetVoxel(voxX, voxY + 1, voxZ);
            if (aboveV.IsSolid || aboveV.IsFluid)
            {
                groundMat = MaterialId.None;
                return false;
            }

            groundMat = groundV.Material;
        }
        else
        {
            usedFallback = 1;
            var col = _stratigraphy!.PrepareColumnContext(voxX, voxZ, voxY, 1);
            if (col.SoilThickness <= 0)
            {
                groundMat = MaterialId.None;
                return false;
            }

            MacroGeomorphologyTileCache.Sample(_config.Seed, voxX, voxZ, out _, out _, out _, out float spillwayLakeY);
            if (spillwayLakeY >= _config.WaterSeaLevelY + 3.0f && voxY <= spillwayLakeY)
            {
                groundMat = MaterialId.None;
                return false;
            }

            float tarnBasin = ContinuousBiomeBlender.SampleAlpineTarnBasin(_config.Seed, wx, wz, out int tarnWaterY);
            if (tarnBasin > 0.35f && voxY <= tarnWaterY)
            {
                groundMat = MaterialId.None;
                return false;
            }

            groundMat = col.SoilMaterial;
        }

        // Grass-eligible soil only (excludes SoilSand, rock, water, built stone/wood, etc.)
        return groundMat == MaterialId.SoilLoam ||
               groundMat == MaterialId.SoilHumus ||
               groundMat == MaterialId.SoilPeat;
    }

    private bool RevalidateRingVoxelGround(OwGrassRingSliceState state, bool checkAllChunks)
    {
        if (!state.HasWindow) return true;

        int baseX = state.BaseX;
        int baseZ = state.BaseZ;
        int halfCells = state.HalfCells;
        int gridDim = state.GridDim;
        OwGrassCachedCell[] cells = state.Cells;

        ChunkCoord cachedCoord = new(int.MinValue, int.MinValue, int.MinValue);
        VoxelChunk? cachedChunk = null;
        bool anyChanged = false;

        int sx = WrapToroidal(baseX - halfCells, gridDim);
        int startSz = WrapToroidal(baseZ - halfCells, gridDim);

        for (int dX = -halfCells; dX <= halfCells; dX++)
        {
            int iX = baseX + dX;
            int rowOffset = sx * gridDim;
            int sz = startSz;

            for (int dZ = -halfCells; dZ <= halfCells; dZ++)
            {
                int iZ = baseZ + dZ;
                ref OwGrassCachedCell cell = ref cells[rowOffset + sz];
                if (++sz == gridDim) sz = 0;

                if (cell.CellX != iX || cell.CellZ != iZ)
                {
                    anyChanged = true;
                    continue;
                }

                if (cell.State <= 1) continue;
                if (!checkAllChunks && cell.UsedFallback == 0) continue;

                if (!checkAllChunks && cell.UsedFallback == 1)
                {
                    ChunkCoord coord = VoxelWorld.WorldToChunk(cell.VoxX, cell.VoxY, cell.VoxZ, out _, out _, out _);
                    if (coord != cachedCoord)
                    {
                        cachedCoord = coord;
                        _voxelWorld!.TryGetChunk(coord, out cachedChunk);
                    }
                    if (cachedChunk == null) continue;
                }

                bool wasEligible = cell.State == 3;
                bool isEligible = TryResolveOverworldGrassGroundMaterial(
                    cell.RootX, cell.RootZ,
                    cell.VoxX, cell.VoxY, cell.VoxZ,
                    ref cachedCoord, ref cachedChunk,
                    out MaterialId groundMat, out byte usedFallback);

                if (isEligible != wasEligible || (isEligible && (byte)groundMat != cell.GroundMat))
                {
                    cell.CellX = int.MinValue;
                    cell.State = 0;
                    anyChanged = true;
                }
                else
                {
                    cell.UsedFallback = usedFallback;
                }
            }

            if (++sx == gridDim) sx = 0;
        }

        return anyChanged;
    }

    private static ulong HashOverworldGrassCell(ulong seedSalt, int iX, int iZ)
    {
        ulong x = SplitMixMist64(seedSalt ^ ((ulong)(uint)iX * 0xBF58476D1CE4E5B9UL));
        return SplitMixMist64(x ^ ((ulong)(uint)iZ * 0x94D049BB133111EBUL));
    }
}
