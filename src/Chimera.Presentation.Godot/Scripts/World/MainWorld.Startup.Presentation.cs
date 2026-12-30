using Godot;
using Chimera.Core.Ecology.Agents;
using Chimera.Core.Macro.Atmosphere;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Physics;
using Chimera.Core.Presentation;
using Chimera.Core.Voxels;
using Chimera.Presentation.Godot.Camera;
using Chimera.Presentation.Godot.Game;
using Chimera.Presentation.Godot.Voxel;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Game start: the hero kinematics, the first render snapshot, the voxel presentation and the camera.
/// </summary>
public partial class MainWorld
{
    /// <summary>Makes the hero kinematic body and the first render snapshot.</summary>
    private void InitializeHeroKinematicsAndSnapshot(Vector3 spawnPos, List<ChunkMeshData> initialMeshes)
    {
        // 3. Initialize Authoritative Hero Kinematics & DoubleBufferedSnapshot
        _heroKinematicBody = new KinematicBodyState(
            feetPosition: new SVector3(spawnPos.X, spawnPos.Y, spawnPos.Z),
            halfExtents: new SVector3(CameraController.PlayerWidth * 0.5f, CameraController.PlayerHeight * 0.5f, CameraController.PlayerWidth * 0.5f)
        );

        var initialEnv = CreatureRenderProjector.ProjectEnvironment(_hazardCycle, _weatherEngine, 8, 8, _diluvianHazardEngine);
        var initialPawns = new PawnRenderState[_creatureAgents.Length + _activeBeastCount + _activeThrallCount];
        CreatureRenderProjector.Project(_creatureAgents, initialPawns, out int written);
        CreatureRenderProjector.ProjectBeasts(_forgottenBeasts.AsSpan(0, _activeBeastCount), initialPawns, written, out int bw);
        CreatureRenderProjector.ProjectThralls(_necromanticThralls.AsSpan(0, _activeThrallCount), initialPawns, written + bw, out _);

        var initialSnapshot = new WorldRenderSnapshot(
            microTickIndex: 0,
            simulationTickIndex: 0,
            dirtyMeshes: initialMeshes,
            pawns: initialPawns,
            environment: initialEnv,
            heroKinematicState: _heroKinematicBody,
            heroSubmersionState: _heroSubmersion);

        _snapshotBuffer = new DoubleBufferedSnapshot<WorldRenderSnapshot>(initialSnapshot);
    }

    /// <summary>Adds the voxel world presentation and applies the first chunk meshes.</summary>
    private void InitializeVoxelPresentation(List<ChunkMeshData> initialMeshes)
    {
        // 4. Initialize VoxelWorldPresentation
        _voxelPresentation = new VoxelWorldPresentation
        {
            Name = "VoxelWorldPresentation",
            SnapshotBuffer = _snapshotBuffer,
            AugmentedPawnEntityId = _creatureAgents[4].EntityId, // the colonist; the builder crew has no graft showcase
            GroundHeightAt = GroundHeightBelow // severed body parts fall to the real ground voxels
        };
        AddChild(_voxelPresentation);
        // Snow thresholds of the Core surface climate: the same values go to the near and the far terrain material.
        var surfaceClimate = AlpineClimateSettings.Default;
        _voxelPresentation.SetSurfaceClimate(in surfaceClimate);
        _horizonSkirtRenderer?.SetSurfaceClimate(in surfaceClimate);
        // Rock, exposed ore, grass detail and water reflection (sliders 680 - 694); the water reflects the environment sky.
        var surfaceLook = SurfaceLookSettings.Default;
        var skyMaterial = _worldEnvironment?.Environment?.Sky?.SkyMaterial as ProceduralSkyMaterial;
        _voxelPresentation.SetSurfaceLook(in surfaceLook,
            skyMaterial?.SkyTopColor ?? new Color(0.20f, 0.42f, 0.80f),
            skyMaterial?.SkyHorizonColor ?? new Color(0.58f, 0.73f, 0.92f));
        _horizonSkirtRenderer?.SetSurfaceLook(
            in surfaceLook,
            skyMaterial?.SkyHorizonColor ?? new Color(0.58f, 0.73f, 0.92f),
            skyMaterial?.SkyTopColor ?? new Color(0.20f, 0.42f, 0.80f));
        // Block face looks: leaves, bark, built blocks (sliders 1110 - 1116, command line overrides apply).
        _voxelPresentation.SetBlockLook(Chimera.Core.Voxels.VoxelBlockLookSettings.FromBank(_commandLineSliderBank));
        AddChild(new FluidImmersionPresenter
        {
            SnapshotBuffer = _snapshotBuffer,
            ExtinctionK = _commandLineSliderBank.GetSliderValue(Chimera.Core.MathEngine.SliderId.AbyssalLightExtinctionK)
        });

        // Pre-apply initial chunk meshes so all terrain quads are attached and visible on frame 0
        for (int i = 0; i < initialMeshes.Count; i++)
        {
            _voxelPresentation.ApplyChunkMesh(initialMeshes[i]);
        }

        _microVoxelForestPresenter = new MicroVoxelForestPresenter { Name = "MicroVoxelForestPresenter" };
        AddChild(_microVoxelForestPresenter);
        _microVoxelForestPresenter.Initialize(_stratigraphy, _voxelWorld, new SVector3(_shelterCenterPos.X, _shelterCenterPos.Y, _shelterCenterPos.Z), IsNearMerchantStore);
        var seenColumns = new HashSet<(int Cx, int Cz)>();
        for (int i = 0; i < initialMeshes.Count; i++)
        {
            var c = initialMeshes[i].Coord;
            int surfY = _stratigraphy.GetSurfaceElevation((c.X * VoxelChunk.SizeX) + 8, (c.Z * VoxelChunk.SizeZ) + 8);
            if (c.Y == (surfY >> 4) && seenColumns.Add((c.X, c.Z)))
            {
                _microVoxelForestPresenter.QueueChunkPopulate(c.X, c.Z);
            }
        }

        if (!_isRadialHollowEarthMode)
        {
            InitializeOverworldAaaGrass();
        }
        InitializeCoastalBeachLife();
    }

    /// <summary>Adds the camera, the hero arm, the mining and selection overlays, and sets the first Z-slice.</summary>
    private void InitializeCameraAndOverlays(Vector3 spawnPos)
    {
        // 5. Initialize CameraController with pure C# swept AABB kinematics
        _cameraController = new CameraController
        {
            Name = "CameraController",
            VoxelWorld = _voxelWorld,
            Mode = GameManager.InitialCameraMode
        };
        AddChild(_cameraController);
        _cameraController.SetHeroPosition(spawnPos);
        if (GameManager.FollowBotIndexOnStart >= 0)
        {
            SetThirdPersonSimBotFollow(true);
        }

        // Law IX & Law X: First-Person Embodied Arm & Voxel Tool Rig
        _heroArm = new HeroFirstPersonArmNode3D { Name = "HeroFirstPersonArm" };
        _cameraController.Camera.AddChild(_heroArm);
        _heroArm.Visible = (_cameraController.Mode == CameraMode.HeroFirstPerson);

        _cameraController.ModeChanged += (mode) =>
        {
            if (_heroArm != null)
            {
                bool isArcane = _arcaneHotbarController?.IsArcaneModeActive ?? false;
                _heroArm.Visible = !isArcane && (mode == CameraMode.HeroFirstPerson) && !_thirdPersonSimBotFollow && !_possessionFollowOn;
            }

            if (mode == CameraMode.HeroFirstPerson)
            {
                _currentSliceY = VoxelSliceCapRenderer.SliceDisabledSentinel;
                _voxelPresentation?.SetSliceY(_currentSliceY);
                _miningOverlay?.SetSliceY(_currentSliceY);
                _voxelPresentation?.UpdateSliceCap(_currentSliceY, _cameraController.HeroPosition);
            }
        };

        _cameraController.ThirdPersonSimBotFollowChanged += (active) =>
        {
            if (!active && _thirdPersonSimBotFollow)
            {
                SetThirdPersonSimBotFollow(false);
            }
        };

        // Mining & Progressive Crack Overlay with Anti-Bleed & Wireframe Outline
        _miningOverlay = new MiningOverlayNode3D { Name = "MiningOverlay" };
        AddChild(_miningOverlay);

        // 3D Volume Marquee & Colony Designation Overlays
        _selectionMarquee = new VolumeSelectionMarqueeNode3D { Name = "VolumeSelectionMarquee" };
        AddChild(_selectionMarquee);

        _designationOverlay = new DesignationOverlayRenderer
        {
            Name = "DesignationOverlay",
            Registry = _colonyRegistry
        };
        AddChild(_designationOverlay);

        // Initialize Z-slice to SliceDisabledSentinel so 100% of surface hills, grass, and mountains are solid on boot;
        // pressing Q / PageDown in Commander Mode automatically snaps to local CommanderTarget.Y + 2 and slices into terrain
        _voxelPresentation.VoxelWorldVolume = _voxelWorld;
        _voxelPresentation.FogOfWarEngine = _fogOfWar;
        _currentSliceY = VoxelSliceCapRenderer.SliceDisabledSentinel;
        _voxelPresentation.SetSliceY(_currentSliceY);
        _miningOverlay.SetSliceY(_currentSliceY);
        SyncHeroArmEquippedTool();
    }

    /// <summary>Measures the SIMD greedy mesher reduction stats on a test slice.</summary>
    private void InitializeSimdMesherStats()
    {
        Span<ushort> testBitmasks = stackalloc ushort[16];
        testBitmasks.Fill(0x3FFC);
        Span<GreedyVoxelQuad> testQuads = stackalloc GreedyVoxelQuad[64];
        int simdQuadCount = SimdGreedyVoxelMesher.MeshBinaryFaceSlice(testBitmasks, 0, 2, (ushort)MaterialId.RockGranite, testQuads);
        SimdGreedyVoxelMesher.ComputeReductionStats(testQuads, simdQuadCount, out _simdMesherStats);
    }
}
