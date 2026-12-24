using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.CompilerServices;
using Godot;
using Chimera.Core.Ecology.Anatomy;
using Chimera.Core.Macro.Anatomy;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Physics;
using Chimera.Core.Physics.Hydrology;
using Chimera.Core.Presentation;
using Chimera.Core.Presentation.AssetStudio;
using Chimera.Core.Voxels;
using Chimera.Presentation.Godot.Voxel;
using CoreVoxel = Chimera.Core.Voxels.Voxel;
using SVector3 = System.Numerics.Vector3;
using GVector3 = Godot.Vector3;
using GColor = Godot.Color;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Phase B Cluster 5 Graduation:
/// Wires HumanoidAnatomy (wearable pockets, dental arcade, craniofacial morphs, 5-finger hand rig,
/// analytical 2-bone IK, severed gibs &amp; tissue caps), SplattingAvatar (6 Dwarven micro-voxel sculptors,
/// Blockbench .bbmodel exporter, 3D Gaussian Splat hybrid turntable), and ContinuousVoxelSliders
/// (continuous 12-byte moisture/flora/gravel terrain + 0..255 hydrology scour) into MainWorld.
/// </summary>
public partial class MainWorld
{
    public enum GraduatedSplatViewMode
    {
        MicroVoxelMesh = 1,
        GaussianSplatCloud = 2,
        HybridSplatOnVoxel = 3
    }

    public enum GraduatedStudioCatalogKind
    {
        DwarvenRelics = 0,
        P1AndCdModels = 1,
        Stage5Creatures = 2
    }

    private const int GraduatedVolumeDimX = 16;
    private const int GraduatedVolumeDimY = 6;
    private const int GraduatedVolumeDimZ = 16;
    private const int GraduatedMaxSeveredGibs = 16;

    // Thread-safe worker/presentation lock for graduated asset studio state
    private readonly object _graduatedStudioLock = new();
    private bool _graduatedStudioInitialized;

    // 1. HumanoidAnatomy Core State (0-byte steady-state GC)
    private readonly WearablePocketContainer[] _graduatedPockets = new WearablePocketContainer[(int)ApparelContainerType.Count];
    private readonly UnmanagedTooth[] _graduatedDentalArcade = new UnmanagedTooth[4 * (int)ToothType.Count];
    private FacialMorphSliders _graduatedFacialSliders = FacialMorphSliders.DwarfPreset;
    private HumanoidHandRig _graduatedLeftHandRig = new(isRight: false);
    private HumanoidHandRig _graduatedRightHandRig = new(isRight: true);
    private readonly SeveredGibEntity[] _graduatedSeveredGibs = new SeveredGibEntity[GraduatedMaxSeveredGibs];
    private int _graduatedActiveGibCount;
    private uint _graduatedNextGibId = 1;

    // 2. ContinuousVoxelSliders & Smooth 0..255 Hydrology Core State
    private ContinuousVoxelVolume? _graduatedContinuousVolume;
    private ContinuousHydrologyEngine? _graduatedMicroHydrology;
    private SVector3 _graduatedPatrolPos = new(2.0f, 1.0f, 10.0f);
    private float _graduatedPatrolDir = 1.0f;
    private bool _graduatedTerrainDirty;

    // 3. SplattingAvatar, Dwarven Sculptors, P1/CD Models (25) & Stage 5 Creature Rigs (16)
    private GraduatedSplatViewMode _graduatedSplatMode = GraduatedSplatViewMode.HybridSplatOnVoxel;
    private GraduatedStudioCatalogKind _graduatedActiveCatalog = GraduatedStudioCatalogKind.DwarvenRelics;
    private int _graduatedActiveAssetIndex;
    private int _graduatedActiveP1CdIndex;
    private int _graduatedActiveStage5Index;
    private bool _graduatedAssetRebuildPending;
    private bool _graduatedP1CdRebuildPending;
    private bool _graduatedStage5RebuildPending;
    private float _graduatedTurntableYawRad;
    private float _graduatedStage5GaitBobY;
    private LocomotionGaitMetrics _graduatedStage5ActiveGait;
    private GraduatedAssetStudioState _graduatedStudioSnapshot;

    private P1AndCdAssetSculptor.AssetSpec[]? _graduatedP1CdSpecs;
    private ToolMicroVoxel[][]? _graduatedP1CdVoxelCache;
    private ArrayMesh?[]? _graduatedP1CdMeshCache;
    private CreaturePipelineSpecimen[]? _graduatedStage5Specimens;
    private ToolMicroVoxel[][]? _graduatedStage5VoxelCache;
    private ArrayMesh?[]? _graduatedStage5MeshCache;

    // Godot Presentation Nodes (main thread only)
    private Node3D? _graduatedStudioRoot;
    private Node3D? _graduatedTurntablePivot;
    private MeshInstance3D? _graduatedAssetMeshInstance;
    private MultiMeshInstance3D? _graduatedAssetSplatMultiMesh;
    private ShaderMaterial? _graduatedAssetSplatMaterial;
    private Node3D? _graduatedSocketMarkersRoot;
    private Node3D? _graduatedP1CdPivot;
    private MeshInstance3D? _graduatedP1CdMeshInstance;
    private MultiMeshInstance3D? _graduatedP1CdSplatMultiMesh;
    private Node3D? _graduatedP1CdSocketMarkersRoot;
    private Node3D? _graduatedStage5CreaturePivot;
    private MeshInstance3D? _graduatedStage5MeshInstance;
    private MultiMeshInstance3D? _graduatedStage5SplatMultiMesh;
    private Node3D? _graduatedStage5RigMarkersRoot;
    private Node3D? _graduatedGalleryRoot;
    private GaussianSplatAnchorTable? _graduatedSplatTable;
    private MeshInstance3D? _graduatedContinuousTerrainMesh;
    private MeshInstance3D? _graduatedContinuousFluidMesh;
    private StandardMaterial3D? _graduatedTerrainMaterial;
    private StandardMaterial3D? _graduatedFluidMaterial;

    /// <summary>Latest blittable telemetry snapshot from the graduated AssetStudio simulation.</summary>
    public GraduatedAssetStudioState GraduatedAssetStudioSnapshot => _graduatedStudioSnapshot;

    /// <summary>Number of graduated P1-A..P1-H and CD-5..CD-10 micro-voxel models (25).</summary>
    public int GraduatedP1CdAssetCount => P1AndCdAssetSculptor.AllAssets.Length;

    /// <summary>Number of graduated Stage 5 Iterative Refinement Queue creature rigs (16).</summary>
    public int GraduatedStage5CreatureCount => FiveStageCreaturePipeline.AllTemplates.Length;

    /// <summary>All 25 graduated P1/CD micro-voxel asset specifications.</summary>
    public IReadOnlyList<P1AndCdAssetSculptor.AssetSpec> GraduatedP1CdAssets => P1AndCdAssetSculptor.AllAssets;

    /// <summary>All 16 graduated Stage 5 creature templates.</summary>
    public IReadOnlyList<FiveStageCreaturePipeline.SpeciesTemplate> GraduatedStage5Templates => FiveStageCreaturePipeline.AllTemplates;

    /// <summary>Latest 0-alloc locomotion gait metrics for the active Stage 5 creature rig.</summary>
    public LocomotionGaitMetrics GraduatedStage5ActiveGait => _graduatedStage5ActiveGait;

    /// <summary>
    /// Initializes graduated HumanoidAnatomy, ContinuousVoxelSliders, Dwarven SplattingAvatar,
    /// all 25 P1/CD micro-voxel models, and all 16 Stage 5 creature rigs.
    /// Anchors presentation nodes procedurally near the shelter surface elevation (zero hardcoded coordinates, zero BoxMesh mockups).
    /// </summary>
    public void InitGraduatedAssetStudio()
    {
        lock (_graduatedStudioLock)
        {
            InitializeGraduatedAnatomyState();
            InitializeGraduatedContinuousSliders();
            InitializeGraduatedCatalogCaches();
            _graduatedActiveAssetIndex = 0;
            _graduatedActiveP1CdIndex = 0;
            _graduatedActiveStage5Index = 0;
            _graduatedActiveCatalog = GraduatedStudioCatalogKind.DwarvenRelics;
            _graduatedAssetRebuildPending = true;
            _graduatedP1CdRebuildPending = true;
            _graduatedStage5RebuildPending = true;
            _graduatedTerrainDirty = true;
            _graduatedStudioInitialized = true;
        }

        if (System.Environment.CurrentManagedThreadId == _mainThreadId)
        {
            EnsureGraduatedPresentationNodes();
            RebuildGraduatedActiveAssetPresentation();
            RebuildGraduatedP1CdShowcasePresentation();
            RebuildGraduatedStage5CreaturePresentation();
            RebuildGraduatedContinuousSliderMeshes();
        }
        else
        {
            Callable.From(() =>
            {
                EnsureGraduatedPresentationNodes();
                RebuildGraduatedActiveAssetPresentation();
                RebuildGraduatedP1CdShowcasePresentation();
                RebuildGraduatedStage5CreaturePresentation();
                RebuildGraduatedContinuousSliderMeshes();
            }).CallDeferred();
        }
    }

    /// <summary>
    /// 60Hz pure C# simulation step for ContinuousVoxelSliders hydrology/footstep wear,
    /// HumanoidAnatomy pockets/hand-grip/IK/facial morphs/severed gib ballistics, and turntable phase.
    /// Strictly zero steady-state heap allocations.
    /// </summary>
    public void StepGraduatedAssetStudio(ulong microTick)
    {
        if (!_graduatedStudioInitialized) return;

        const float dt = 1.0f / 60.0f;

        lock (_graduatedStudioLock)
        {
            // 1. Step Continuous 0..255 Hydrology & Footstep Turf Wear/Regen
            if (_graduatedContinuousVolume != null && _graduatedMicroHydrology != null)
            {
                _graduatedMicroHydrology.StepSimulationTick(_graduatedContinuousVolume);

                _graduatedPatrolPos.X += _graduatedPatrolDir * 0.08f;
                if (_graduatedPatrolPos.X > GraduatedVolumeDimX - 2.0f) _graduatedPatrolDir = -1.0f;
                else if (_graduatedPatrolPos.X < 2.0f) _graduatedPatrolDir = 1.0f;

                int px = Math.Clamp((int)MathF.Round(_graduatedPatrolPos.X), 1, GraduatedVolumeDimX - 2);
                int pz = Math.Clamp((int)MathF.Round(_graduatedPatrolPos.Z), 9, 12);
                if (_graduatedContinuousVolume.InBounds(px, 1, pz))
                {
                    CoreVoxel cur = _graduatedContinuousVolume.GetVoxel(px, 1, pz);
                    _graduatedContinuousVolume.SetVoxel(px, 1, pz, ContinuousKinematicsModifier.ApplyFootstepWear(cur, wearIntensity: 0.45f));
                }

                // Periodic sunlight turf regeneration on undisturbed turf
                if (microTick % 12 == 0)
                {
                    int rx = (int)(microTick / 12 % (ulong)(GraduatedVolumeDimX - 2)) + 1;
                    for (int rz = 9; rz <= 12; rz++)
                    {
                        if (_graduatedContinuousVolume.InBounds(rx, 1, rz))
                        {
                            CoreVoxel v = _graduatedContinuousVolume.GetVoxel(rx, 1, rz);
                            bool openAirAbove = !_graduatedContinuousVolume.GetVoxel(rx, 2, rz).IsSolid;
                            _graduatedContinuousVolume.SetVoxel(rx, 1, rz, ContinuousKinematicsModifier.StepTurfRegeneration(in v, openAirAbove));
                        }
                    }
                }

                if (microTick % 6 == 0)
                {
                    _graduatedTerrainDirty = true;
                }
            }

            // 2. Step HumanoidAnatomy: Pocket Flaps, Hand Grip, Analytical Two-Bone IK, Facial Blink/Jaw, Severed Gibs
            bool openBeltPouch = (_activeHotbarSlot >= 6 && _activeHotbarSlot <= 9);
            for (int i = 0; i < _graduatedPockets.Length; i++)
            {
                bool desireOpen = (i == (int)ApparelContainerType.BeltPouch) && openBeltPouch;
                _graduatedPockets[i].UpdateFlapAnimation(desireOpen, dt);
            }

            bool holdingTool = _activeHotbarSlot >= 1 && _activeHotbarSlot <= 4;
            _graduatedRightHandRig.ApplyGrip(holdingTool ? 0.88f : 0.25f);
            _graduatedLeftHandRig.ApplyGrip(0.30f);

            // Blink every ~4 seconds (240 ticks) + subtle breathing jaw motion
            ulong blinkPhase = microTick % 240;
            _graduatedFacialSliders.EyeBlink01 = blinkPhase < 6 ? MathF.Sin(blinkPhase / 6.0f * MathF.PI) : 0.0f;
            _graduatedFacialSliders.JawOpen01 = 0.02f + 0.02f * MathF.Sin(microTick * 0.04f);

            // Deform sample ear/jaw vertices purely on stack to keep morph kinematics active
            _ = FacialMorphEngine.DeformEarVertex(new SVector3(0.11f, 1.56f, 0.0f), true, in _graduatedFacialSliders);
            _ = FacialMorphEngine.DeformJawVertex(new SVector3(0.0f, 1.42f, 0.09f), in _graduatedFacialSliders);

            SVector3 shoulder = new(0.22f, 1.38f, 0.0f);
            SVector3 handTarget = new(0.20f, 1.12f + 0.04f * MathF.Sin(microTick * 0.08f), -0.34f);
            TwoBoneAnalyticalIk.SolveTwoBoneIk(
                in shoulder,
                in handTarget,
                new SVector3(0.3f, -0.5f, 0.6f),
                upperLength: 0.28f,
                lowerLength: 0.26f,
                out SVector3 elbowPos,
                out _,
                out _);

            // Step active severed gib ballistics & arterial coagulation
            float groundFloorY = _shelterCenterPos.Y;
            for (int g = 0; g < _graduatedActiveGibCount; g++)
            {
                _graduatedSeveredGibs[g].StepSimulationTick(gravityMs2: 9.81f, groundY: groundFloorY);
            }

            // 3. Couple Real VoxelWorld Ground Sliders & Striker Wear Telemetry
            float underfootMoist = 0f;
            float underfootTurf = 0f;
            float underfootGravel = 0f;
            float sinkage = 0f;
            float dullingMult = 1.0f;

            if (_voxelWorld != null)
            {
                int gx = (int)MathF.Floor(_heroKinematicBody.Position.X);
                int gy = (int)MathF.Floor(_heroKinematicBody.Position.Y - 0.1f);
                int gz = (int)MathF.Floor(_heroKinematicBody.Position.Z);
                CoreVoxel groundV = _voxelWorld.GetVoxel(gx, gy, gz);
                if (groundV.IsSolid)
                {
                    underfootMoist = groundV.Sliders.MoistureSlider;
                    underfootTurf = groundV.Sliders.FloraTurfGrowthSlider;
                    underfootGravel = groundV.Sliders.AggregateGravelSlider;
                    sinkage = ContinuousKinematicsModifier.EvaluateFootstepSinkageMeters(in groundV);
                    dullingMult = ContinuousStrikerWearModifier.GetAbrasiveDullingMultiplier(underfootGravel);
                }
            }

            // 4. Turntable rotation, 0-alloc Stage 5 creature locomotion gait & telemetry snapshot
            _graduatedTurntableYawRad = (_graduatedTurntableYawRad + dt * 0.65f) % (MathF.PI * 2.0f);

            if (_graduatedStage5Specimens != null && (uint)_graduatedActiveStage5Index < (uint)_graduatedStage5Specimens.Length)
            {
                var activeSpecimen = _graduatedStage5Specimens[_graduatedActiveStage5Index];
                var template = FiveStageCreaturePipeline.GetTemplate(activeSpecimen.Species);
                _graduatedStage5ActiveGait = FiveStageCreaturePipeline.EvaluateLocomotionStep0Alloc(
                    template.Locomotion,
                    template.StatureMeters,
                    template.BaseMassKg,
                    activeSpecimen.Tendons,
                    microTick * dt);
                _graduatedStage5GaitBobY = MathF.Min(0.25f, _graduatedStage5ActiveGait.GroundOrWingClearanceMeters * 0.18f);
            }

            int fracturedTeeth = 0;
            for (int t = 0; t < _graduatedDentalArcade.Length; t++)
            {
                if (_graduatedDentalArcade[t].IsFractured || _graduatedDentalArcade[t].IsDetached)
                    fracturedTeeth++;
            }

            var activeAsset = DwarvenAssetCatalogRegistry.Entries[_graduatedActiveAssetIndex];
            _graduatedStudioSnapshot = new GraduatedAssetStudioState
            {
                MicroTick = microTick,
                ActiveAssetIndex = _graduatedActiveAssetIndex,
                ActiveAssetVoxelCount = _graduatedStudioSnapshot.ActiveAssetVoxelCount,
                ActiveAssetMassKg = activeAsset.MassKg,
                ActiveAssetSharpness = activeAsset.Sharpness,
                ActiveTurntableYawRad = _graduatedTurntableYawRad,
                UnderfootMoisture01 = underfootMoist,
                UnderfootTurf01 = underfootTurf,
                UnderfootGravel01 = underfootGravel,
                UnderfootSinkageMeters = sinkage,
                StrikerDullingMultiplier = dullingMult,
                HydrologyFluidDepth01 = _graduatedMicroHydrology != null ? _graduatedMicroHydrology.GetCell(GraduatedVolumeDimX - 3, 1, 4).FluidSlider : 0f,
                HydrologyScourEvents = _graduatedMicroHydrology?.TotalScourEvents ?? 0,
                PocketStoredItems = _graduatedPockets[(int)ApparelContainerType.BeltPouch].StoredItemCount,
                PocketFlapRatio01 = _graduatedPockets[(int)ApparelContainerType.BeltPouch].FlapOpenRatio01,
                ActiveSeveredGibCount = _graduatedActiveGibCount,
                FracturedTeethCount = fracturedTeeth,
                IkMidJointX = elbowPos.X,
                IkMidJointY = elbowPos.Y,
                IkMidJointZ = elbowPos.Z
            };
        }
    }

    /// <summary>
    /// Presentation-thread render update: applies turntable rotation, updates hybrid Gaussian splats /
    /// micro-voxel asset meshes when switched, and rebuilds continuous slider terrain &amp; 0..255 fluid meshes.
    /// </summary>
    public void RenderGraduatedAssetStudio()
    {
        if (!_graduatedStudioInitialized) return;

        EnsureGraduatedPresentationNodes();

        bool rebuildAsset;
        bool rebuildP1Cd;
        bool rebuildStage5;
        bool rebuildTerrain;
        float yaw;
        float creatureBobY;
        lock (_graduatedStudioLock)
        {
            rebuildAsset = _graduatedAssetRebuildPending;
            _graduatedAssetRebuildPending = false;
            rebuildP1Cd = _graduatedP1CdRebuildPending;
            _graduatedP1CdRebuildPending = false;
            rebuildStage5 = _graduatedStage5RebuildPending;
            _graduatedStage5RebuildPending = false;
            rebuildTerrain = _graduatedTerrainDirty;
            _graduatedTerrainDirty = false;
            yaw = _graduatedTurntableYawRad;
            creatureBobY = _graduatedStage5GaitBobY;
        }

        if (_graduatedTurntablePivot != null)
        {
            _graduatedTurntablePivot.Rotation = new GVector3(0f, yaw, 0f);
        }

        if (_graduatedP1CdPivot != null)
        {
            _graduatedP1CdPivot.Rotation = new GVector3(0f, -yaw * 0.5f, 0f);
        }

        if (_graduatedStage5CreaturePivot != null)
        {
            _graduatedStage5CreaturePivot.Position = new GVector3(6.2f, 0.85f + creatureBobY, -1.5f);
            _graduatedStage5CreaturePivot.Rotation = new GVector3(0f, yaw * 0.4f, 0f);
        }

        if (rebuildAsset)
        {
            RebuildGraduatedActiveAssetPresentation();
        }
        if (rebuildP1Cd)
        {
            RebuildGraduatedP1CdShowcasePresentation();
        }
        if (rebuildStage5)
        {
            RebuildGraduatedStage5CreaturePresentation();
        }

        if (rebuildTerrain)
        {
            RebuildGraduatedContinuousSliderMeshes();
        }
    }

    /// <summary>Switches the graduated SplattingAvatar display mode (Voxel / Splat Cloud / Hybrid).</summary>
    public void SetGraduatedSplatViewMode(GraduatedSplatViewMode mode)
    {
        lock (_graduatedStudioLock)
        {
            _graduatedSplatMode = mode;
        }
        ApplyGraduatedSplatVisibility();
    }

    /// <summary>Cycles the sculpted Dwarven weapon/relic displayed on the forge turntable.</summary>
    public void CycleGraduatedDwarvenAsset(int delta)
    {
        int count = DwarvenAssetCatalogRegistry.Entries.Length;
        lock (_graduatedStudioLock)
        {
            _graduatedActiveCatalog = GraduatedStudioCatalogKind.DwarvenRelics;
            _graduatedActiveAssetIndex = ((_graduatedActiveAssetIndex + delta) % count + count) % count;
            _graduatedAssetRebuildPending = true;
        }
    }

    /// <summary>Attempts to stow a physical item volume (cm^3) into one of the Hero's unmanaged wearable pockets.</summary>
    public bool TryStowAssetInWearablePocket(ApparelContainerType containerType, float itemVolumeCm3)
    {
        int idx = (int)containerType;
        if ((uint)idx >= (uint)_graduatedPockets.Length) return false;

        lock (_graduatedStudioLock)
        {
            return _graduatedPockets[idx].TryInsertItem(itemVolumeCm3);
        }
    }

    /// <summary>Applies kinetic shear stress to an individual tooth in the unmanaged dental arcade.</summary>
    public bool ApplyGraduatedDentalShearImpact(byte arcadeSide, ToothType toothType, float shearKPa)
    {
        if (arcadeSide >= 4 || (byte)toothType >= (byte)ToothType.Count) return false;
        int idx = arcadeSide * (int)ToothType.Count + (int)toothType;

        lock (_graduatedStudioLock)
        {
            ref var tooth = ref _graduatedDentalArcade[idx];
            if (tooth.IsDetached) return false;
            if (shearKPa >= tooth.ShearFractureKPa)
            {
                tooth.IsDetached = true;
                tooth.IsFractured = true;
                tooth.EnamelIntegrityPercent = 0;
                return true;
            }
            if (shearKPa >= tooth.ShearFractureKPa * 0.5f)
            {
                tooth.IsFractured = true;
                tooth.EnamelIntegrityPercent = (byte)Math.Max(0, tooth.EnamelIntegrityPercent - 45);
                return true;
            }
            return false;
        }
    }

    /// <summary>Spawns an unmanaged severed gib entity tracked in the fixed ring buffer (zero heap alloc).</summary>
    public void SpawnGraduatedSeveredGib(
        byte partId,
        byte pawnId,
        SVector3 origin,
        SVector3 velocity,
        float massGrams,
        float volumeCm3,
        float bleedMlPerTick = 0.25f)
    {
        lock (_graduatedStudioLock)
        {
            int slot = _graduatedActiveGibCount < GraduatedMaxSeveredGibs
                ? _graduatedActiveGibCount++
                : (int)(_graduatedNextGibId % GraduatedMaxSeveredGibs);

            _graduatedSeveredGibs[slot] = new SeveredGibEntity(
                _graduatedNextGibId++,
                partId,
                pawnId,
                in origin,
                in velocity,
                massGrams,
                volumeCm3,
                bleedMlPerTick);
        }
    }

    private void InitializeGraduatedAnatomyState()
    {
        _graduatedPockets[(int)ApparelContainerType.TrouserPocketLeft] = new WearablePocketContainer(ApparelContainerType.TrouserPocketLeft, 420f, 4);
        _graduatedPockets[(int)ApparelContainerType.TrouserPocketRight] = new WearablePocketContainer(ApparelContainerType.TrouserPocketRight, 420f, 4);
        _graduatedPockets[(int)ApparelContainerType.BeltPouch] = new WearablePocketContainer(ApparelContainerType.BeltPouch, 850f, 6);
        _graduatedPockets[(int)ApparelContainerType.ScabbardSheath] = new WearablePocketContainer(ApparelContainerType.ScabbardSheath, 1200f, 2);

        for (byte side = 0; side < 4; side++)
        {
            for (byte t = 0; t < (byte)ToothType.Count; t++)
            {
                int idx = side * (int)ToothType.Count + t;
                float xSign = (side == 0 || side == 2) ? -1f : 1f;
                float yOffset = (side < 2) ? 0.012f : -0.012f;
                var localOffset = new SVector3(xSign * (0.004f + t * 0.0045f), yOffset, 0.075f - t * 0.004f);
                _graduatedDentalArcade[idx] = new UnmanagedTooth((ToothType)t, side, localOffset);
            }
        }

        // Seed deterministic craniofacial variation from world seed
        ulong seedMix = (ulong)_config.Seed ^ 0x9E3779B97F4A7C15UL;
        _graduatedFacialSliders = FacialMorphSliders.DwarfPreset;
        _graduatedFacialSliders.NoseBridgeHeight01 = 0.45f + ((seedMix & 0xFF) / 255.0f) * 0.35f;
        _graduatedFacialSliders.JawWidth01 = 0.75f + (((seedMix >> 8) & 0xFF) / 255.0f) * 0.25f;

        _graduatedLeftHandRig = new HumanoidHandRig(isRight: false);
        _graduatedRightHandRig = new HumanoidHandRig(isRight: true);
        _graduatedActiveGibCount = 0;
    }

    private void InitializeGraduatedContinuousSliders()
    {
        var vol = new ContinuousVoxelVolume(GraduatedVolumeDimX, GraduatedVolumeDimY, GraduatedVolumeDimZ);
        var hydro = new ContinuousHydrologyEngine(GraduatedVolumeDimX, GraduatedVolumeDimY, GraduatedVolumeDimZ);

        // Bedrock base (Y = 0)
        for (int z = 0; z < GraduatedVolumeDimZ; z++)
        {
            for (int x = 0; x < GraduatedVolumeDimX; x++)
            {
                vol.SetVoxel(x, 0, z, CoreVoxel.CreateSolid(MaterialId.RockGranite, sliders: new VoxelSliderVector(0.0f, 0.0f, 1.0f)));
                hydro.SetSolid(x, 0, z, (ushort)MaterialId.RockGranite);
            }
        }

        // Zone 1 (X: 1..5, Z: 1..7): Smooth moisture gradient + shallow puddles
        for (int z = 1; z <= 7; z++)
        {
            float moist = z / 7.0f;
            for (int x = 1; x <= 5; x++)
            {
                vol.SetVoxel(x, 1, z, CoreVoxel.CreateSolid(MaterialId.SoilLoam, sliders: new VoxelSliderVector(moist, 0.0f, 0.1f)));
                hydro.SetSolid(x, 1, z, (ushort)MaterialId.SoilLoam);
                if (moist > 0.75f)
                {
                    hydro.SetFluid(x, 2, z, (byte)((moist - 0.70f) * 80.0f));
                }
            }
        }

        // Zone 2 (X: 1..14, Z: 9..12): Continuous flora turf & emergent footpath wear
        for (int z = 9; z <= 12; z++)
        {
            for (int x = 1; x < GraduatedVolumeDimX - 1; x++)
            {
                float initialFlora = (z == 10 && x >= 3 && x <= 11) ? 0.05f : 1.0f;
                vol.SetVoxel(x, 1, z, CoreVoxel.CreateSolid(MaterialId.SoilLoam, sliders: new VoxelSliderVector(0.45f, initialFlora, 0.05f)));
                hydro.SetSolid(x, 1, z, (ushort)MaterialId.SoilLoam);
            }
        }

        // Zone 3 (X: 6..10, Z: 1..7): Fluvial silt scour -> coarse aggregate gravel
        for (int z = 1; z <= 7; z++)
        {
            float gravel = (z - 1) / 6.0f;
            for (int x = 6; x <= 10; x++)
            {
                vol.SetVoxel(x, 1, z, CoreVoxel.CreateSolid(MaterialId.SoilLoam, sliders: new VoxelSliderVector(0.80f, 0.0f, gravel)));
                hydro.SetSolid(x, 1, z, (ushort)MaterialId.SoilLoam);
            }
        }

        // Zone 4 (X: 11..14, Z: 1..7): 0..255 Continuous Hydrology Basin
        for (int z = 1; z <= 7; z++)
        {
            for (int x = 11; x <= 14; x++)
            {
                bool isWall = (x == 11 || x == 14 || z == 1 || z == 7);
                if (isWall)
                {
                    vol.SetVoxel(x, 1, z, CoreVoxel.CreateSolid(MaterialId.RockBasalt));
                    vol.SetVoxel(x, 2, z, CoreVoxel.CreateSolid(MaterialId.RockBasalt));
                    hydro.SetSolid(x, 1, z, (ushort)MaterialId.RockBasalt);
                    hydro.SetSolid(x, 2, z, (ushort)MaterialId.RockBasalt);
                }
                else
                {
                    vol.SetVoxel(x, 1, z, CoreVoxel.CreateFluid(MaterialId.LiquidWater, fluidVolume: 195));
                    hydro.SetFluid(x, 1, z, 195);
                }
            }
        }

        _graduatedContinuousVolume = vol;
        _graduatedMicroHydrology = hydro;
    }

    private void EnsureGraduatedPresentationNodes()
    {
        if (_graduatedStudioRoot != null) return;

        int anchorX = (int)MathF.Floor(_shelterCenterPos.X) + 8;
        int anchorZ = (int)MathF.Floor(_shelterCenterPos.Z) + 4;
        float groundY = _stratigraphy != null
            ? _stratigraphy.GetSurfaceElevation(anchorX, anchorZ) + 1.0f
            : _shelterCenterPos.Y + 1.0f;

        _graduatedStudioRoot = new Node3D
        {
            Name = "GraduatedAssetStudioRoot",
            Position = new GVector3(anchorX, groundY, anchorZ)
        };
        AddChild(_graduatedStudioRoot);

        // Turntable anchored at forge display height (micro-voxel sculpted relic/weapon, zero BoxMesh/CylinderMesh mockups)
        _graduatedTurntablePivot = new Node3D
        {
            Name = "DwarvenSculptorTurntable",
            Position = new GVector3(-1.5f, 1.35f, -1.5f),
            Scale = new GVector3(2.2f, 2.2f, 2.2f)
        };
        _graduatedStudioRoot.AddChild(_graduatedTurntablePivot);

        _graduatedAssetMeshInstance = new MeshInstance3D { Name = "GraduatedMicroVoxelAsset" };
        _graduatedTurntablePivot.AddChild(_graduatedAssetMeshInstance);

        _graduatedAssetSplatMaterial = new ShaderMaterial();
        var splatShader = GD.Load<Shader>("res://Shaders/gaussian_splat.gdshader");
        if (splatShader != null)
        {
            _graduatedAssetSplatMaterial.Shader = splatShader;
        }
        _graduatedAssetSplatMaterial.SetShaderParameter("u_billboard", false);
        _graduatedAssetSplatMaterial.SetShaderParameter("u_splat_size_mult", 1.35f);
        _graduatedAssetSplatMaterial.SetShaderParameter("u_falloff_sharpness", 1.75f);

        _graduatedAssetSplatMultiMesh = new MultiMeshInstance3D
        {
            Name = "GraduatedAssetSplatCloud",
            MaterialOverride = _graduatedAssetSplatMaterial
        };
        _graduatedTurntablePivot.AddChild(_graduatedAssetSplatMultiMesh);

        _graduatedSocketMarkersRoot = new Node3D { Name = "GraduatedSocketMarkers" };
        _graduatedTurntablePivot.AddChild(_graduatedSocketMarkersRoot);

        // Live P1/CD Showcase Pivot (all 25 P1-A..P1-H and CD-5..CD-10 micro-voxel models)
        _graduatedP1CdPivot = new Node3D
        {
            Name = "GraduatedP1CdShowcasePivot",
            Position = new GVector3(2.4f, 0.85f, -1.5f)
        };
        _graduatedStudioRoot.AddChild(_graduatedP1CdPivot);

        _graduatedP1CdMeshInstance = new MeshInstance3D { Name = "GraduatedP1CdMicroVoxelAsset" };
        _graduatedP1CdPivot.AddChild(_graduatedP1CdMeshInstance);

        _graduatedP1CdSplatMultiMesh = new MultiMeshInstance3D
        {
            Name = "GraduatedP1CdSplatCloud",
            MaterialOverride = _graduatedAssetSplatMaterial
        };
        _graduatedP1CdPivot.AddChild(_graduatedP1CdSplatMultiMesh);

        _graduatedP1CdSocketMarkersRoot = new Node3D { Name = "GraduatedP1CdSocketMarkers" };
        _graduatedP1CdPivot.AddChild(_graduatedP1CdSocketMarkersRoot);

        // Live Stage 5 Creature Rig Showcase Pivot (all 16 Stage 5 Queue species with distal bones & RigSockets)
        _graduatedStage5CreaturePivot = new Node3D
        {
            Name = "GraduatedStage5CreaturePivot",
            Position = new GVector3(6.2f, 0.85f, -1.5f)
        };
        _graduatedStudioRoot.AddChild(_graduatedStage5CreaturePivot);

        _graduatedStage5MeshInstance = new MeshInstance3D { Name = "GraduatedStage5CreatureMesh" };
        _graduatedStage5CreaturePivot.AddChild(_graduatedStage5MeshInstance);

        _graduatedStage5SplatMultiMesh = new MultiMeshInstance3D
        {
            Name = "GraduatedStage5CreatureSplatCloud",
            MaterialOverride = _graduatedAssetSplatMaterial
        };
        _graduatedStage5CreaturePivot.AddChild(_graduatedStage5SplatMultiMesh);

        _graduatedStage5RigMarkersRoot = new Node3D { Name = "GraduatedStage5RigMarkers" };
        _graduatedStage5CreaturePivot.AddChild(_graduatedStage5RigMarkersRoot);

        _graduatedGalleryRoot = new Node3D
        {
            Name = "GraduatedFullCatalogGallery",
            Visible = false
        };
        _graduatedStudioRoot.AddChild(_graduatedGalleryRoot);

        _graduatedSplatTable = new GaussianSplatAnchorTable(8192);

        // Continuous Voxel Sliders & Smooth 0..255 Hydrology Proving Strip
        _graduatedTerrainMaterial = new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true,
            Roughness = 0.88f,
            Metallic = 0.04f,
            CullMode = BaseMaterial3D.CullModeEnum.Back,
            DepthDrawMode = BaseMaterial3D.DepthDrawModeEnum.OpaqueOnly
        };
        _graduatedContinuousTerrainMesh = new MeshInstance3D
        {
            Name = "GraduatedContinuousTerrainMesh",
            MaterialOverride = _graduatedTerrainMaterial
        };
        _graduatedStudioRoot.AddChild(_graduatedContinuousTerrainMesh);

        _graduatedFluidMaterial = new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            Roughness = 0.12f,
            Metallic = 0.08f,
            CullMode = BaseMaterial3D.CullModeEnum.Back
        };
        _graduatedContinuousFluidMesh = new MeshInstance3D
        {
            Name = "GraduatedContinuousFluidMesh",
            MaterialOverride = _graduatedFluidMaterial
        };
        _graduatedStudioRoot.AddChild(_graduatedContinuousFluidMesh);

        ApplyGraduatedSplatVisibility();
    }

    private void ApplyGraduatedSplatVisibility()
    {
        if (_graduatedAssetMeshInstance == null || _graduatedAssetSplatMultiMesh == null || _graduatedAssetSplatMaterial == null)
            return;

        bool showMesh = _graduatedSplatMode != GraduatedSplatViewMode.GaussianSplatCloud;
        bool showSplat = _graduatedSplatMode != GraduatedSplatViewMode.MicroVoxelMesh;

        _graduatedAssetMeshInstance.Visible = showMesh;
        _graduatedAssetSplatMultiMesh.Visible = showSplat;
        if (_graduatedP1CdMeshInstance != null) _graduatedP1CdMeshInstance.Visible = showMesh;
        if (_graduatedP1CdSplatMultiMesh != null) _graduatedP1CdSplatMultiMesh.Visible = showSplat;
        if (_graduatedStage5MeshInstance != null) _graduatedStage5MeshInstance.Visible = showMesh;
        if (_graduatedStage5SplatMultiMesh != null) _graduatedStage5SplatMultiMesh.Visible = showSplat;

        switch (_graduatedSplatMode)
        {
            case GraduatedSplatViewMode.GaussianSplatCloud:
                _graduatedAssetSplatMaterial.SetShaderParameter("u_billboard", true);
                _graduatedAssetSplatMaterial.SetShaderParameter("u_splat_size_mult", 1.45f);
                _graduatedAssetSplatMaterial.SetShaderParameter("u_falloff_sharpness", 1.65f);
                break;
            case GraduatedSplatViewMode.HybridSplatOnVoxel:
                _graduatedAssetSplatMaterial.SetShaderParameter("u_billboard", false);
                _graduatedAssetSplatMaterial.SetShaderParameter("u_splat_size_mult", 1.35f);
                _graduatedAssetSplatMaterial.SetShaderParameter("u_falloff_sharpness", 1.75f);
                break;
        }
    }

    private void RebuildGraduatedContinuousSliderMeshes()
    {
        if (_graduatedContinuousVolume == null || _graduatedMicroHydrology == null ||
            _graduatedContinuousTerrainMesh == null || _graduatedContinuousFluidMesh == null)
            return;

        var solidSt = new SurfaceTool();
        solidSt.Begin(Mesh.PrimitiveType.Triangles);
        bool hasSolidQuads = false;

        var fluidSt = new SurfaceTool();
        fluidSt.Begin(Mesh.PrimitiveType.Triangles);
        bool hasFluidQuads = false;

        lock (_graduatedStudioLock)
        {
            for (int y = 0; y < _graduatedContinuousVolume.DimY; y++)
            {
                for (int z = 0; z < _graduatedContinuousVolume.DimZ; z++)
                {
                    for (int x = 0; x < _graduatedContinuousVolume.DimX; x++)
                    {
                        CoreVoxel v = _graduatedContinuousVolume.GetVoxel(x, y, z);
                        ContinuousFluidCell fluidCell = _graduatedMicroHydrology.GetCell(x, y, z);

                        if (v.IsSolid)
                        {
                            GColor col = EvaluateContinuousSliderColor(in v);
                            EmitSolidVoxelFaces(solidSt, _graduatedContinuousVolume, x, y, z, col);
                            hasSolidQuads = true;
                        }
                        else if (fluidCell.FluidVolume > 0)
                        {
                            float topY = _graduatedContinuousVolume.GetFluidCornerElevation(x, y, z);
                            float h = Math.Clamp(topY - y, 0.05f, 1.0f);
                            GColor fluidCol = new(0.14f, 0.48f, 0.85f, Math.Clamp(fluidCell.FluidSlider * 0.82f + 0.15f, 0.18f, 0.90f));
                            EmitContinuousQuadCw(fluidSt, x, y, z, GVector3.Up, fluidCol, h);
                            hasFluidQuads = true;
                        }
                    }
                }
            }
        }

        if (hasSolidQuads)
        {
            solidSt.Index();
            _graduatedContinuousTerrainMesh.Mesh = solidSt.Commit();
        }
        if (hasFluidQuads)
        {
            fluidSt.Index();
            _graduatedContinuousFluidMesh.Mesh = fluidSt.Commit();
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static GColor EvaluateContinuousSliderColor(in CoreVoxel v)
    {
        if (v.Material == MaterialId.RockGranite || v.Material == MaterialId.RockBasalt)
            return new GColor(0.36f, 0.38f, 0.42f, 1.0f);

        SVector3 dryLoam = new(0.46f, 0.33f, 0.21f);
        SVector3 wetMud = new(0.20f, 0.13f, 0.08f);
        SVector3 coarseGravel = new(0.55f, 0.53f, 0.50f);
        SVector3 lushTurf = new(0.18f, 0.56f, 0.22f);

        SVector3 soilCol = ContinuousMaterialBlendEngine.EvaluateNonOverlappingColor(
            dryLoam, wetMud, 0.45f, 0.55f, v.Sliders.MoistureSlider);
        SVector3 scouredCol = ContinuousMaterialBlendEngine.EvaluateNonOverlappingColor(
            soilCol, coarseGravel, 0.35f, 0.72f, v.Sliders.AggregateGravelSlider);
        SVector3 finalCol = ContinuousMaterialBlendEngine.EvaluateNonOverlappingColor(
            scouredCol, lushTurf, 0.40f, 0.68f, v.Sliders.FloraTurfGrowthSlider);

        return new GColor(finalCol.X, finalCol.Y, finalCol.Z, 1.0f);
    }

    private static void EmitSolidVoxelFaces(SurfaceTool st, ContinuousVoxelVolume vol, int x, int y, int z, GColor baseCol)
    {
        ReadOnlySpan<(int dx, int dy, int dz, GVector3 normal, float shade)> faces = stackalloc (int, int, int, GVector3, float)[6]
        {
            (0,  1,  0, GVector3.Up,      1.10f),
            (0, -1,  0, GVector3.Down,    0.65f),
            (1,  0,  0, GVector3.Right,   0.92f),
            (-1, 0,  0, GVector3.Left,    0.88f),
            (0,  0,  1, GVector3.Back,    1.00f),
            (0,  0, -1, GVector3.Forward, 0.85f)
        };

        for (int f = 0; f < 6; f++)
        {
            int nx = x + faces[f].dx;
            int ny = y + faces[f].dy;
            int nz = z + faces[f].dz;
            if (vol.InBounds(nx, ny, nz) && vol.GetVoxel(nx, ny, nz).IsSolid)
                continue;

            float s = faces[f].shade;
            GColor shaded = new(
                Math.Clamp(baseCol.R * s, 0f, 1f),
                Math.Clamp(baseCol.G * s, 0f, 1f),
                Math.Clamp(baseCol.B * s, 0f, 1f),
                1.0f);
            EmitContinuousQuadCw(st, x, y, z, faces[f].normal, shaded, 1.0f);
        }
    }

    private static void EmitContinuousQuadCw(SurfaceTool st, int x, int y, int z, GVector3 normal, GColor color, float height)
    {
        st.SetNormal(normal);
        st.SetColor(color);

        GVector3 p = new(x, y, z);
        float h = Math.Clamp(height, 0.05f, 1.0f);

        if (normal == GVector3.Up)
        {
            st.AddVertex(p + new GVector3(0, h, 0));
            st.AddVertex(p + new GVector3(1, h, 0));
            st.AddVertex(p + new GVector3(1, h, 1));

            st.AddVertex(p + new GVector3(0, h, 0));
            st.AddVertex(p + new GVector3(1, h, 1));
            st.AddVertex(p + new GVector3(0, h, 1));
        }
        else if (normal == GVector3.Down)
        {
            st.AddVertex(p + new GVector3(0, 0, 1));
            st.AddVertex(p + new GVector3(1, 0, 1));
            st.AddVertex(p + new GVector3(1, 0, 0));

            st.AddVertex(p + new GVector3(0, 0, 1));
            st.AddVertex(p + new GVector3(1, 0, 0));
            st.AddVertex(p + new GVector3(0, 0, 0));
        }
        else if (normal == GVector3.Right)
        {
            st.AddVertex(p + new GVector3(1, 0, 0));
            st.AddVertex(p + new GVector3(1, h, 0));
            st.AddVertex(p + new GVector3(1, h, 1));

            st.AddVertex(p + new GVector3(1, 0, 0));
            st.AddVertex(p + new GVector3(1, h, 1));
            st.AddVertex(p + new GVector3(1, 0, 1));
        }
        else if (normal == GVector3.Left)
        {
            st.AddVertex(p + new GVector3(0, 0, 1));
            st.AddVertex(p + new GVector3(0, h, 1));
            st.AddVertex(p + new GVector3(0, h, 0));

            st.AddVertex(p + new GVector3(0, 0, 1));
            st.AddVertex(p + new GVector3(0, h, 0));
            st.AddVertex(p + new GVector3(0, 0, 0));
        }
        else if (normal == GVector3.Back)
        {
            st.AddVertex(p + new GVector3(0, 0, 1));
            st.AddVertex(p + new GVector3(1, 0, 1));
            st.AddVertex(p + new GVector3(1, h, 1));

            st.AddVertex(p + new GVector3(0, 0, 1));
            st.AddVertex(p + new GVector3(1, h, 1));
            st.AddVertex(p + new GVector3(0, h, 1));
        }
        else if (normal == GVector3.Forward)
        {
            st.AddVertex(p + new GVector3(1, 0, 0));
            st.AddVertex(p + new GVector3(0, 0, 0));
            st.AddVertex(p + new GVector3(0, h, 0));

            st.AddVertex(p + new GVector3(1, 0, 0));
            st.AddVertex(p + new GVector3(0, h, 0));
            st.AddVertex(p + new GVector3(1, h, 0));
        }
    }
}
