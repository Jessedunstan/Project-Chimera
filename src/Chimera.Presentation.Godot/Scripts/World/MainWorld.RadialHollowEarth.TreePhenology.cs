using System;
using Chimera.Core.Ecology;
using Chimera.Core.HollowEarthRadial;
using Chimera.Core.Macro.Materials;
using Godot;
using GColor = Godot.Color;
using GVector3 = Godot.Vector3;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Wires <see cref="TreeGrowthAndPhenologyEngine"/>, pre-seeded + live <see cref="FallenFrondDropEvent"/>
/// ground litter via <see cref="BuildFallenPalmFrondMesh"/>, seasonal leaf shedding (<c>u_season_shed</c>),
/// and per-tree trunk/frond senescence (<c>INSTANCE_CUSTOM.b</c>) into Presentation with 0B steady-state GC.
/// </summary>
public partial class MainWorld
{
    private const int MaxFallenPalmFronds = 2048;
    private const int MaxPhenologyQueuedDropEvents = 2048;
    private const int PhenologyWarmupTicks = 100;
    private const float PhenologyNearSeedRadiusSq = 320.0f * 320.0f;

    private readonly object _treePhenologyLock = new();
    private TreeGrowthAndPhenologyEngine? _treePhenologyEngine;
    private MultiMesh? _fallenPalmFrondsMultiMesh;
    private MultiMeshInstance3D? _fallenPalmFrondsMultiMeshInst;
    private ShaderMaterial? _radialBarkMaterial;
    private StandardMaterial3D? _fallenPalmFrondMaterial;

    private RadialFloraField? _treePhenologySeededField;
    private RadialFloraHarvestSlot[]? _treePhenologySeededSlots;
    private int _treePhenologySeededCount = -1;

    private readonly int[] _phenologyTreeToSlotIdx = new int[TreeGrowthAndPhenologyEngine.MaxTrees];
    private readonly byte[] _phenologyTreeIsHollowEarth = new byte[TreeGrowthAndPhenologyEngine.MaxTrees];
    private readonly float[] _phenologyTreeBarkStyle = new float[TreeGrowthAndPhenologyEngine.MaxTrees];
    private readonly float[] _phenologyTreeSeedN = new float[TreeGrowthAndPhenologyEngine.MaxTrees];
    private readonly float[] _phenologyTreeLastBrown01 = new float[TreeGrowthAndPhenologyEngine.MaxTrees];

    private readonly int[] _phenologyStagingTreeToSlotIdx = new int[TreeGrowthAndPhenologyEngine.MaxTrees];
    private readonly byte[] _phenologyStagingTreeIsHollowEarth = new byte[TreeGrowthAndPhenologyEngine.MaxTrees];
    private readonly float[] _phenologyStagingTreeBarkStyle = new float[TreeGrowthAndPhenologyEngine.MaxTrees];
    private readonly float[] _phenologyStagingTreeSeedN = new float[TreeGrowthAndPhenologyEngine.MaxTrees];

    private readonly byte[] _phenologySlotSelectedScratch = new byte[20480];
    private readonly FallenFrondDropEvent[] _workerDropDrainScratch = new FallenFrondDropEvent[TreeGrowthAndPhenologyEngine.MaxDropEvents];
    private readonly TreeTensileSnapEvent[] _workerSnapDrainScratch = new TreeTensileSnapEvent[TreeGrowthAndPhenologyEngine.MaxSnapEvents];
    private readonly FallenFrondDropEvent[] _seedWarmupDropBuffer = new FallenFrondDropEvent[MaxPhenologyQueuedDropEvents];
    private readonly FallenFrondDropEvent[] _mainDropDrainScratch = new FallenFrondDropEvent[MaxPhenologyQueuedDropEvents];
    private readonly FallenFrondDropEvent[] _queuedFallenFrondEvents = new FallenFrondDropEvent[MaxPhenologyQueuedDropEvents];
    private int _queuedFallenFrondHead;
    private int _queuedFallenFrondCount;

    private int _fallenPalmFrondCursor;
    private int _fallenPalmFrondVisibleCount;
    private bool _fallenFrondsNeedReset;
    private GVector3 _fallenFrondsMinBounds = new(float.MaxValue, float.MaxValue, float.MaxValue);
    private GVector3 _fallenFrondsMaxBounds = new(float.MinValue, float.MinValue, float.MinValue);

    private float _lastAppliedSeasonShed = float.NaN;
    private ulong _lastSyncedPhenologyCustomTick = ulong.MaxValue;

    private void EnsureFallenPalmFrondsLayerInitialized()
    {
        if (_radialHollowRoot == null || !IsInstanceValid(_radialHollowRoot)) return;
        if (_fallenPalmFrondsMultiMeshInst != null && IsInstanceValid(_fallenPalmFrondsMultiMeshInst)) return;

        _fallenPalmFrondMaterial ??= new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
            Roughness = 0.86f,
            MetallicSpecular = 0.12f
        };

        _fallenPalmFrondsMultiMesh = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseColors = true,
            UseCustomData = false,
            InstanceCount = MaxFallenPalmFronds,
            VisibleInstanceCount = 0,
            Mesh = BuildFallenPalmFrondMesh()
        };

        _fallenPalmFrondsMultiMeshInst = new MultiMeshInstance3D
        {
            Name = "RadialFallenPalmFronds",
            Multimesh = _fallenPalmFrondsMultiMesh,
            MaterialOverride = _fallenPalmFrondMaterial,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
        _radialHollowRoot.AddChild(_fallenPalmFrondsMultiMeshInst);
    }

    private void SeedTreePhenologyFromSlots()
    {
        if (_radialFloraSlots == null || _radialActiveFloraCount <= 0) return;
        EnsureFallenPalmFrondsLayerInitialized();

        int slotCount = _radialActiveFloraCount;
        int selCap = Math.Min(slotCount, _phenologySlotSelectedScratch.Length);
        Array.Clear(_phenologySlotSelectedScratch, 0, selCap);

        SVector3 focusPos = _radialHollowSnapshot.PlayerBody.Position;
        if (focusPos.LengthSquared() < 1e-6f && _radialHollowLoop != null)
        {
            focusPos = _radialHollowLoop.PlayerBody.Position;
        }
        if (focusPos.LengthSquared() < 1e-6f)
        {
            focusPos = _radialHollowConfig.SphereCenter;
        }

        var engine = new TreeGrowthAndPhenologyEngine(
            ticksPerYear: TreeGrowthAndPhenologyEngine.DefaultTicksPerYear,
            startSeason01: 0.25f);

        int seedWarmupDropCount = 0;

        void TryRegisterSlot(int slotIdx, bool onlyPalms, bool requireNear)
        {
            if (engine.TreeCount >= TreeGrowthAndPhenologyEngine.MaxTrees) return;
            if ((uint)slotIdx >= (uint)selCap || _phenologySlotSelectedScratch[slotIdx] != 0) return;

            ref readonly RadialFloraHarvestSlot slot = ref _radialFloraSlots[slotIdx];
            if (slot.State != RadialFloraHarvestState.Intact) return;

            bool isPalm = slot.Archetype == RadialFloraArchetype.SpiralJunglePalm;
            bool isNormalTree = slot.Archetype is RadialFloraArchetype.MegafaunaHomeTree
                or RadialFloraArchetype.AlpineConiferPine
                or RadialFloraArchetype.GiantRedwoodSpire;
            if (onlyPalms ? !isPalm : !isNormalTree) return;

            if (requireNear && SVector3.DistanceSquared(slot.RootPos, focusPos) > PhenologyNearSeedRadiusSq) return;

            TreePhenologyKind kind = slot.Archetype switch
            {
                RadialFloraArchetype.SpiralJunglePalm => TreePhenologyKind.NzPalm,
                RadialFloraArchetype.AlpineConiferPine or RadialFloraArchetype.GiantRedwoodSpire => TreePhenologyKind.Conifer,
                _ => TreePhenologyKind.Deciduous
            };

            ulong h = HollowEarthSeedMirror.SplitMix64((ulong)(slot.TreeIndex + 1) * 0x9E3779B97F4A7C15UL);
            float hFrac = (h & 0xFFFFUL) / 65535.0f;
            float warmupRate = isPalm ? (12.0f + hFrac * 10.0f) : 0.0f;

            MaterialId woodMat = slot.Archetype switch
            {
                RadialFloraArchetype.AlpineConiferPine => MaterialId.WoodPine,
                RadialFloraArchetype.GiantRedwoodSpire => MaterialId.WoodRedwood,
                _ => MaterialId.WoodOak
            };

            int treeIdx = engine.RegisterTree(
                rootPosition: slot.RootPos,
                kind: kind,
                initialHeightMeters: MathF.Max(1.5f, slot.TrunkHeight),
                initialTrunkRadiusMeters: MathF.Max(0.10f, slot.TrunkRadius),
                growthRateMultiplier: warmupRate,
                woodMaterial: woodMat);
            if (treeIdx < 0 || treeIdx >= TreeGrowthAndPhenologyEngine.MaxTrees) return;

            _phenologySlotSelectedScratch[slotIdx] = 1;
            _phenologyStagingTreeToSlotIdx[treeIdx] = slotIdx;

            byte isHollowEarth = 1;
            if (_radialFloraField != null && (uint)slot.TreeIndex < (uint)_radialFloraField.Count)
            {
                isHollowEarth = _radialFloraField.AllTrees[slot.TreeIndex].IsOnHollowEarth ? (byte)1 : (byte)0;
            }
            _phenologyStagingTreeIsHollowEarth[treeIdx] = isHollowEarth;

            GVector3 gRootPos = new(slot.RootPos.X, slot.RootPos.Y, slot.RootPos.Z);
            SampleFloraVariation(gRootPos, out _, out _, out float nHue, out float nCluster);
            bool isPaleSilverBirch = slot.Archetype == RadialFloraArchetype.MegafaunaHomeTree && (nHue > 0.68f || slot.ColorHue01 > 0.68f);
            float barkStyle = slot.Archetype switch
            {
                RadialFloraArchetype.AlpineConiferPine => 0.67f,
                RadialFloraArchetype.SpiralJunglePalm => 1.00f,
                _ => isPaleSilverBirch ? 0.33f : 0.00f
            };
            _phenologyStagingTreeBarkStyle[treeIdx] = barkStyle;
            _phenologyStagingTreeSeedN[treeIdx] = nCluster;
        }

        // Pass 1: nearby palms (cap 256 so nearby broadleaf/conifer trees also fit in the 512-tree budget)
        for (int i = 0; i < selCap && engine.TreeCount < 256; i++)
        {
            TryRegisterSlot(i, onlyPalms: true, requireNear: true);
        }
        // Pass 2: nearby normal trees
        for (int i = 0; i < selCap && engine.TreeCount < TreeGrowthAndPhenologyEngine.MaxTrees; i++)
        {
            TryRegisterSlot(i, onlyPalms: false, requireNear: true);
        }
        // Pass 3: remaining palms
        for (int i = 0; i < selCap && engine.TreeCount < TreeGrowthAndPhenologyEngine.MaxTrees; i++)
        {
            TryRegisterSlot(i, onlyPalms: true, requireNear: false);
        }
        // Pass 4: remaining normal trees
        for (int i = 0; i < selCap && engine.TreeCount < TreeGrowthAndPhenologyEngine.MaxTrees; i++)
        {
            TryRegisterSlot(i, onlyPalms: false, requireNear: false);
        }

        // Warm up palms so each palm starts with mature rings + 2-4 FallenFrondDropEvents
        for (int w = 0; w < PhenologyWarmupTicks; w++)
        {
            engine.Tick((ulong)w);
            int drained = engine.DrainDropEvents(_workerDropDrainScratch);
            for (int d = 0; d < drained; d++)
            {
                if (seedWarmupDropCount < _seedWarmupDropBuffer.Length)
                {
                    _seedWarmupDropBuffer[seedWarmupDropCount++] = _workerDropDrainScratch[d];
                }
            }
        }

        // Restore natural steady-state growth rates for all registered palms & trees
        int registeredCount = engine.TreeCount;
        for (int tIdx = 0; tIdx < registeredCount; tIdx++)
        {
            int slotIdx = _phenologyStagingTreeToSlotIdx[tIdx];
            int rawTreeIndex = (uint)slotIdx < (uint)slotCount ? _radialFloraSlots[slotIdx].TreeIndex : tIdx;
            ulong h = HollowEarthSeedMirror.SplitMix64((ulong)(rawTreeIndex + 1) * 0x9E3779B97F4A7C15UL);
            float rFrac = ((h >> 16) & 0xFFFFUL) / 65535.0f;
            engine.SetGrowthRateMultiplier(tIdx, 0.85f + rFrac * 0.40f);
        }

        lock (_treePhenologyLock)
        {
            Array.Copy(_phenologyStagingTreeToSlotIdx, _phenologyTreeToSlotIdx, registeredCount);
            Array.Copy(_phenologyStagingTreeIsHollowEarth, _phenologyTreeIsHollowEarth, registeredCount);
            Array.Copy(_phenologyStagingTreeBarkStyle, _phenologyTreeBarkStyle, registeredCount);
            Array.Copy(_phenologyStagingTreeSeedN, _phenologyTreeSeedN, registeredCount);
            Array.Fill(_phenologyTreeLastBrown01, -1.0f);

            _treePhenologyEngine = engine;
            _queuedFallenFrondHead = 0;
            _queuedFallenFrondCount = 0;
            for (int i = 0; i < seedWarmupDropCount; i++)
            {
                EnqueueFallenFrondDropOnWorkerUnsafe(in _seedWarmupDropBuffer[i]);
            }
            _fallenFrondsNeedReset = true;
        }

        _treePhenologySeededField = _radialFloraField;
        _treePhenologySeededSlots = _radialFloraSlots;
        _treePhenologySeededCount = _radialActiveFloraCount;
        _lastSyncedPhenologyCustomTick = ulong.MaxValue;
    }

    private void EnqueueFallenFrondDropOnWorkerUnsafe(in FallenFrondDropEvent dropEvent)
    {
        if (_queuedFallenFrondCount == MaxPhenologyQueuedDropEvents)
        {
            _queuedFallenFrondEvents[_queuedFallenFrondHead] = dropEvent;
            _queuedFallenFrondHead = (_queuedFallenFrondHead + 1) % MaxPhenologyQueuedDropEvents;
        }
        else
        {
            int tail = (_queuedFallenFrondHead + _queuedFallenFrondCount) % MaxPhenologyQueuedDropEvents;
            _queuedFallenFrondEvents[tail] = dropEvent;
            _queuedFallenFrondCount++;
        }
    }

    /// <summary>
    /// 60Hz worker hook stepped inside <c>StepRadialHollowEarth</c>. Passes player observer position + forward
    /// (<see cref="TreeGrowthAndPhenologyEngine.SetPlayerObserver"/>) and wind (<see cref="TreeGrowthAndPhenologyEngine.SetWindVector"/>),
    /// then drains frond drops and wood-fiber tensile snap events with 0-byte steady-state GC.
    /// </summary>
    private void StepTreePhenologyOnWorker(ulong microTick)
    {
        SVector3 observerPos = _radialHollowLoop != null
            ? _radialHollowLoop.PlayerBody.Position
            : _radialHollowSnapshot.PlayerBody.Position;
        SVector3 observerFwd;
        lock (_radialInputLock)
        {
            observerFwd = _radialQueuedAimDir;
        }
        if (observerFwd.LengthSquared() < 1e-6f && _radialHollowLoop != null)
        {
            observerFwd = _radialHollowLoop.PlayerBody.Forward;
        }
        if (observerFwd.LengthSquared() < 1e-6f)
        {
            observerFwd = SVector3.UnitZ;
        }

        SVector3 windVec = new(1.8f, 0.0f, 0.6f);
        if (_snapshotBuffer != null)
        {
            windVec = _snapshotBuffer.Current.Environment.WindVelocity;
        }
        else if (_weatherEngine != null)
        {
            ref readonly var cell = ref _weatherEngine.GetCell(8, 8);
            windVec = new SVector3(cell.WindSpeedX, 0.0f, cell.WindSpeedZ);
        }

        lock (_treePhenologyLock)
        {
            TreeGrowthAndPhenologyEngine? engine = _treePhenologyEngine;
            if (engine == null) return;

            engine.SetPlayerObserver(observerPos, observerFwd);
            engine.SetWindVector(windVec);
            engine.Tick(microTick);

            int drained = engine.DrainDropEvents(_workerDropDrainScratch);
            for (int i = 0; i < drained; i++)
            {
                EnqueueFallenFrondDropOnWorkerUnsafe(in _workerDropDrainScratch[i]);
            }

            int snapped = engine.DrainSnapEvents(_workerSnapDrainScratch);
            for (int i = 0; i < snapped; i++)
            {
                ref readonly TreeTensileSnapEvent snapEvt = ref _workerSnapDrainScratch[i];
                if ((uint)snapEvt.TreeIndex < (uint)TreeGrowthAndPhenologyEngine.MaxTrees)
                {
                    int slotIdx = _phenologyTreeToSlotIdx[snapEvt.TreeIndex];
                    FellRadialTreeAtSnapHeightOnWorkerUnsafe(slotIdx, snapEvt.SnapHeightMeters, windVec);
                }
            }
        }
    }

    /// <summary>
    /// Thread-safe, 0-byte steady-state GC worker hook invoked when a kinetic strike carves a radial tree trunk
    /// at normalized height <paramref name="heightNorm"/>. Calls <see cref="TreeGrowthAndPhenologyEngine.CarveTreeVoxelsAtHeight"/>
    /// and drains <see cref="TreeGrowthAndPhenologyEngine.DrainSnapEvents"/> so the tree snaps and collapses at
    /// <see cref="TreeTensileSnapEvent.SnapHeightMeters"/> when wood-fiber tensile capacity fails.
    /// </summary>
    private bool CarveAndSnapRadialTreeOnWorker(
        int slotIdx,
        float heightNorm,
        float damageFraction01,
        MaterialId woodMat,
        SVector3 strikeDir,
        out float remainingSegmentFraction01,
        out bool snappedTargetTree,
        out float snapHeightMeters)
    {
        remainingSegmentFraction01 = 1.0f;
        snappedTargetTree = false;
        snapHeightMeters = 0.0f;
        if (slotIdx < 0) return false;

        lock (_treePhenologyLock)
        {
            TreeGrowthAndPhenologyEngine? engine = _treePhenologyEngine;
            if (engine == null) return false;

            int count = Math.Min(engine.TreeCount, TreeGrowthAndPhenologyEngine.MaxTrees);
            int targetTreeIdx = -1;
            for (int t = 0; t < count; t++)
            {
                if (_phenologyTreeToSlotIdx[t] == slotIdx)
                {
                    targetTreeIdx = t;
                    break;
                }
            }

            if (targetTreeIdx < 0 || !engine.TryGetTree(targetTreeIdx, out TreePhenologyState treeState))
            {
                return false;
            }

            float clampedH = Math.Clamp(heightNorm, 0.0f, 1.0f);
            int segIdx = Math.Clamp((int)MathF.Floor(clampedH * treeState.SegmentCount), 0, Math.Max(0, treeState.SegmentCount - 1));
            int voxelsRemoved = 1;
            if (engine.TryGetSegment(targetTreeIdx, segIdx, out TreeTrunkSegmentState segBefore))
            {
                voxelsRemoved = Math.Max(1, (int)MathF.Ceiling(segBefore.InitialMicroVoxels * Math.Clamp(damageFraction01, 0.05f, 1.0f)));
            }

            engine.CarveTreeVoxelsAtHeight(targetTreeIdx, clampedH, voxelsRemoved, woodMat);

            if (engine.TryGetSegment(targetTreeIdx, segIdx, out TreeTrunkSegmentState segAfter) &&
                segAfter.InitialMicroVoxels > 0)
            {
                remainingSegmentFraction01 = Math.Clamp(segAfter.RemainingMicroVoxels / (float)segAfter.InitialMicroVoxels, 0.0f, 1.0f);
            }
            else
            {
                remainingSegmentFraction01 = 0.0f;
            }

            int snapped = engine.DrainSnapEvents(_workerSnapDrainScratch);
            for (int i = 0; i < snapped; i++)
            {
                ref readonly TreeTensileSnapEvent snapEvt = ref _workerSnapDrainScratch[i];
                if (snapEvt.TreeIndex == targetTreeIdx)
                {
                    snappedTargetTree = true;
                    snapHeightMeters = snapEvt.SnapHeightMeters;
                }
                else if ((uint)snapEvt.TreeIndex < (uint)TreeGrowthAndPhenologyEngine.MaxTrees)
                {
                    int otherSlotIdx = _phenologyTreeToSlotIdx[snapEvt.TreeIndex];
                    FellRadialTreeAtSnapHeightOnWorkerUnsafe(otherSlotIdx, snapEvt.SnapHeightMeters, strikeDir);
                }
            }

            if (!snappedTargetTree && engine.TryGetTree(targetTreeIdx, out TreePhenologyState postState) && postState.HasSnapped != 0)
            {
                snappedTargetTree = true;
                snapHeightMeters = postState.SnapHeightMeters;
            }

            return true;
        }
    }

    /// <summary>
    /// Thread-safe, 0-byte steady-state GC worker hook invoked when a kinetic strike damages or fells a radial tree.
    /// Resolves <paramref name="slotIdx"/> to its registered <see cref="TreeGrowthAndPhenologyEngine"/> tree index
    /// and invokes <see cref="TreeGrowthAndPhenologyEngine.BreakBranches"/>.
    /// </summary>
    private bool NotifyRadialTreeBranchStrikeOnWorker(int slotIdx, int brokenBranches)
    {
        if (slotIdx < 0 || brokenBranches <= 0) return false;

        lock (_treePhenologyLock)
        {
            TreeGrowthAndPhenologyEngine? engine = _treePhenologyEngine;
            if (engine == null) return false;

            int count = Math.Min(engine.TreeCount, TreeGrowthAndPhenologyEngine.MaxTrees);
            for (int treeIdx = 0; treeIdx < count; treeIdx++)
            {
                if (_phenologyTreeToSlotIdx[treeIdx] == slotIdx)
                {
                    return engine.BreakBranches(treeIdx, brokenBranches);
                }
            }
        }

        return false;
    }

    /// <summary>
    /// Main-thread presentation sync: consumes <see cref="TreeGrowthAndPhenologyEngine"/> snapshots lock-free,
    /// places <see cref="FallenFrondDropEvent"/>s flush on terrain via <c>EvaluateLocalInnerRadius</c>,
    /// updates <c>u_season_shed</c> on radial &amp; micro-voxel forest materials, and drives trunk browning via <c>INSTANCE_CUSTOM.b</c>.
    /// Allocates 0 bytes in steady state.
    /// </summary>
    private void SyncTreePhenologyPresentationUnsafe()
    {
        if (_radialFloraTrackingReady && _radialActiveFloraCount > 0 &&
            (!ReferenceEquals(_treePhenologySeededField, _radialFloraField) ||
             !ReferenceEquals(_treePhenologySeededSlots, _radialFloraSlots) ||
             _treePhenologySeededCount != _radialActiveFloraCount))
        {
            SeedTreePhenologyFromSlots();
        }

        TreeGrowthAndPhenologyEngine? engine = _treePhenologyEngine;
        if (engine == null) return;

        TreePhenologySnapshotBuffer snap = engine.SnapshotBuffer.Current;
        float season01 = snap.Initialized ? snap.Summary.Season01 : engine.CurrentSeason01;
        float seasonShed01 = 1.0f - TreeGrowthAndPhenologyEngine.ComputeTargetLeafDensity(season01, evergreenRetention01: 0.0f);

        if (float.IsNaN(_lastAppliedSeasonShed) || MathF.Abs(seasonShed01 - _lastAppliedSeasonShed) >= 0.002f)
        {
            _lastAppliedSeasonShed = seasonShed01;
            _radialBarkMaterial?.SetShaderParameter(UniformSeasonShed, seasonShed01);
            _radialCanopyMaterial?.SetShaderParameter(UniformSeasonShed, seasonShed01);
            _radialLeafCardMaterial?.SetShaderParameter(UniformSeasonShed, seasonShed01);
            _microVoxelForestPresenter?.SetSeasonShed(seasonShed01);
        }

        int drainedCount = 0;
        bool resetFronds = false;
        lock (_treePhenologyLock)
        {
            if (_fallenFrondsNeedReset)
            {
                resetFronds = true;
                _fallenFrondsNeedReset = false;
            }
            drainedCount = Math.Min(_mainDropDrainScratch.Length, _queuedFallenFrondCount);
            for (int i = 0; i < drainedCount; i++)
            {
                int idx = (_queuedFallenFrondHead + i) % MaxPhenologyQueuedDropEvents;
                _mainDropDrainScratch[i] = _queuedFallenFrondEvents[idx];
            }
            _queuedFallenFrondHead = (_queuedFallenFrondHead + drainedCount) % MaxPhenologyQueuedDropEvents;
            _queuedFallenFrondCount -= drainedCount;
        }

        if (resetFronds || drainedCount > 0)
        {
            EnsureFallenPalmFrondsLayerInitialized();
            if (_fallenPalmFrondsMultiMesh != null)
            {
                if (resetFronds)
                {
                    _fallenPalmFrondCursor = 0;
                    _fallenPalmFrondVisibleCount = 0;
                    _fallenFrondsMinBounds = new GVector3(float.MaxValue, float.MaxValue, float.MaxValue);
                    _fallenFrondsMaxBounds = new GVector3(float.MinValue, float.MinValue, float.MinValue);
                }

                for (int i = 0; i < drainedCount; i++)
                {
                    WriteFallenPalmFrondInstanceUnsafe(in _mainDropDrainScratch[i]);
                }

                _fallenPalmFrondsMultiMesh.VisibleInstanceCount = _fallenPalmFrondVisibleCount;
                if (_fallenPalmFrondVisibleCount > 0)
                {
                    GVector3 pad = new(4.0f, 4.0f, 4.0f);
                    _fallenPalmFrondsMultiMesh.CustomAabb = new Aabb(
                        _fallenFrondsMinBounds - pad,
                        (_fallenFrondsMaxBounds - _fallenFrondsMinBounds) + (pad * 2.0f));
                }
            }
        }

        if (snap.Initialized && snap.TreeCount > 0 &&
            (_lastSyncedPhenologyCustomTick == ulong.MaxValue ||
             snap.Summary.MicroTickIndex >= _lastSyncedPhenologyCustomTick + 12UL ||
             snap.Summary.MicroTickIndex < _lastSyncedPhenologyCustomTick))
        {
            _lastSyncedPhenologyCustomTick = snap.Summary.MicroTickIndex;
            int count = Math.Min(snap.TreeCount, TreeGrowthAndPhenologyEngine.MaxTrees);
            for (int i = 0; i < count; i++)
            {
                ref readonly TreePhenologyState state = ref snap.Trees[i];
                if (state.IsActive == 0) continue;

                int slotIdx = _phenologyTreeToSlotIdx[i];
                if ((uint)slotIdx >= (uint)_radialActiveFloraCount) continue;

                ref readonly RadialFloraHarvestSlot slot = ref _radialFloraSlots[slotIdx];
                if (slot.State != RadialFloraHarvestState.Intact || slot.TrunkSlot < 0) continue;

                float brown01 = state.Kind == TreePhenologyKind.NzPalm
                    ? Math.Clamp(MathF.Max(state.BottomFrondBrown01, state.BrowningFrondCount > 0 ? 0.30f : 0.0f), 0.0f, 1.0f)
                    : Math.Clamp(1.0f - state.LeafDensity01, 0.0f, 1.0f);

                if (_phenologyTreeLastBrown01[i] < 0.0f || MathF.Abs(brown01 - _phenologyTreeLastBrown01[i]) >= 0.02f)
                {
                    int layerIdx = slot.Archetype == RadialFloraArchetype.SpiralJunglePalm
                        ? FloraLayerPalmTrunk
                        : FloraLayerTreeTrunk;
                    MultiMesh? mm = GetRadialClusterMultiMesh(layerIdx, slot.ClusterIdx);
                    if (mm != null && slot.TrunkSlot < mm.InstanceCount)
                    {
                        mm.SetInstanceCustomData(
                            slot.TrunkSlot,
                            new GColor(_phenologyTreeBarkStyle[i], _phenologyTreeSeedN[i], brown01, 0.0f));
                        _phenologyTreeLastBrown01[i] = brown01;
                    }
                }
            }
        }
    }

    private void WriteFallenPalmFrondInstanceUnsafe(in FallenFrondDropEvent evt)
    {
        if (_fallenPalmFrondsMultiMesh == null) return;
        if ((uint)evt.TreeIndex >= (uint)TreeGrowthAndPhenologyEngine.MaxTrees) return;

        int slotIdx = _phenologyTreeToSlotIdx[evt.TreeIndex];
        if ((uint)slotIdx >= (uint)_radialActiveFloraCount) return;

        ref readonly RadialFloraHarvestSlot slot = ref _radialFloraSlots[slotIdx];
        if (slot.State != RadialFloraHarvestState.Intact) return;

        SVector3 palmUp = slot.UpDir.LengthSquared() > 1e-6f
            ? SVector3.Normalize(slot.UpDir)
            : SVector3.Normalize(_radialHollowConfig.SphereCenter - slot.RootPos);

        SVector3 refAx = MathF.Abs(palmUp.Y) < 0.9f ? SVector3.UnitY : SVector3.UnitX;
        SVector3 tang1 = SVector3.Normalize(SVector3.Cross(refAx, palmUp));
        SVector3 tang2 = SVector3.Cross(palmUp, tang1);

        SVector3 dropWorldApprox = slot.RootPos + (tang1 * evt.PositionOffset.X) + (tang2 * evt.PositionOffset.Z);
        SVector3 groundPosS = dropWorldApprox;
        SVector3 frondUpS = palmUp;

        if (_phenologyTreeIsHollowEarth[evt.TreeIndex] != 0)
        {
            SVector3 radialOffset = dropWorldApprox - _radialHollowConfig.SphereCenter;
            float offsetLenSq = radialOffset.LengthSquared();
            if (offsetLenSq > 1e-6f)
            {
                SVector3 dir = radialOffset / MathF.Sqrt(offsetLenSq);
                float localInnerR = HollowSphereGenerator.EvaluateLocalInnerRadius(in _radialHollowConfig, dir);
                groundPosS = _radialHollowConfig.SphereCenter + (dir * localInnerR);
                SVector3 radialUp = -dir;
                SVector3 sdfN = HollowSphereGenerator.EvaluateSdfNormal(groundPosS, in _radialHollowConfig);
                frondUpS = SVector3.Normalize((sdfN * 0.65f) + (radialUp * 0.35f));
            }
        }

        GVector3 frondUp = new GVector3(frondUpS.X, frondUpS.Y, frondUpS.Z).Normalized();
        GVector3 gRef = MathF.Abs(frondUp.Y) < 0.9f ? GVector3.Up : GVector3.Right;
        GVector3 bT1 = gRef.Cross(frondUp).Normalized();
        GVector3 bT2 = frondUp.Cross(bT1).Normalized();
        GVector3 frondFwd = (bT1 * MathF.Cos(evt.YawRadians) + bT2 * MathF.Sin(evt.YawRadians)).Normalized();
        GVector3 frondRight = frondFwd.Cross(frondUp).Normalized();
        GVector3 orthoFwd = frondRight.Cross(frondUp).Normalized();

        float frondScale = Math.Clamp(evt.LengthMeters / 1.62f, 0.70f, 2.20f);
        Basis basis = new Basis(frondRight, frondUp, orthoFwd)
            .ScaledLocal(new GVector3(frondScale, frondScale * 0.90f, frondScale));
        GVector3 pos = new GVector3(groundPosS.X, groundPosS.Y, groundPosS.Z) + (frondUp * 0.025f);

        ulong toneHash = HollowEarthSeedMirror.SplitMix64(evt.TreeId ^ ((ulong)(evt.RingIndex + 1) * 0xBF58476D1CE4E5B9UL));
        float tone01 = (toneHash & 0xFFUL) / 255.0f;
        GColor tint = new(
            0.82f + (tone01 * 0.24f),
            0.76f + (tone01 * 0.22f),
            0.68f + (tone01 * 0.18f),
            1.0f);

        int writeIdx = _fallenPalmFrondCursor;
        _fallenPalmFrondCursor = (_fallenPalmFrondCursor + 1) % MaxFallenPalmFronds;
        if (_fallenPalmFrondVisibleCount < MaxFallenPalmFronds)
        {
            _fallenPalmFrondVisibleCount++;
        }

        _fallenPalmFrondsMultiMesh.SetInstanceTransform(writeIdx, new Transform3D(basis, pos));
        _fallenPalmFrondsMultiMesh.SetInstanceColor(writeIdx, tint);

        if (pos.X < _fallenFrondsMinBounds.X) _fallenFrondsMinBounds.X = pos.X;
        if (pos.Y < _fallenFrondsMinBounds.Y) _fallenFrondsMinBounds.Y = pos.Y;
        if (pos.Z < _fallenFrondsMinBounds.Z) _fallenFrondsMinBounds.Z = pos.Z;
        if (pos.X > _fallenFrondsMaxBounds.X) _fallenFrondsMaxBounds.X = pos.X;
        if (pos.Y > _fallenFrondsMaxBounds.Y) _fallenFrondsMaxBounds.Y = pos.Y;
        if (pos.Z > _fallenFrondsMaxBounds.Z) _fallenFrondsMaxBounds.Z = pos.Z;
    }
}
