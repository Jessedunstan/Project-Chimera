using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Godot;
using Chimera.Core.Ecology;
using Chimera.Core.HollowEarthRadial;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Physics;
using Chimera.Core.Presentation;
using Chimera.Core.Presentation.AssetStudio;
using Chimera.Core.Voxels;
using Chimera.Presentation.Godot.Camera;
using Chimera.Presentation.Godot.Voxel;
using GColor = Godot.Color;
using GVector2 = Godot.Vector2;
using GVector3 = Godot.Vector3;
using SVector2 = System.Numerics.Vector2;
using SVector3 = System.Numerics.Vector3;
using SVector4 = System.Numerics.Vector4;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Playable Radial Hollow Earth mode (<c>--radial-hollow-earth</c>):
/// Wires <see cref="HollowEarthSimulationLoop"/> and <see cref="RadialGravityCollider"/> into
/// <see cref="MainWorld"/> on <c>TEST SEED 3249654f4f44954</c> (preserving standard overworld
/// behavior when <c>--radial-hollow-earth</c> is not passed).
/// Includes 2-block radial inward clearance spawn (<c>-gDir</c> toward Dragon Sun),
/// parallel-transport camera &amp; viewmodel orientation <c>(up = -gDir, forward, right)</c>,
/// interactive radial mining/placement/combat, and automated headless proof captures
/// (<c>--capture-radial-hollow-earth-proof</c>) on floor (<c>-Y</c>), wall (<c>+X</c>), and ceiling (<c>+Y</c>).
/// </summary>
public partial class MainWorld
{
    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    public struct RadialHollowSnapshotState
    {
        public ulong LastTick;
        public RadialBodyState PlayerBody;
        public DragonSunSample PlayerSun;
        public HollowEarthTickSummary Summary;
        public int EntityCount;
    }

    private const int RadialInitialStreamChunkRadius = 2;
    private const int RadialTeleportStreamChunkRadius = 4;
    private const int RadialActiveStreamChunkRadius = 4;
    private const int RadialMaxStreamCarvesPerTick = 2;
    private const int RadialUnloadChunkDistance = 8;
    private const int RadialMaxChunkCountBeforePrune = 900;
    private const int RadialMaxFluidRenderInstances = 512;
    private const float RadialFarShellHoleRadiusMeters = 58.0f;

    private static readonly StringName UniformPlayerPos = new("u_player_pos");
    private static readonly ChunkCoord[] s_radialStreamOffsets = BuildSortedRadialStreamOffsets(RadialActiveStreamChunkRadius);

    private bool _isRadialHollowEarthMode;
    private bool _autoCaptureRadialHollowEarthProof;
    private bool _radialHollowInitialized;

    private readonly object _radialHollowLock = new();
    private readonly object _radialInputLock = new();

    private HollowSphereConfig _radialHollowConfig;
    private HollowEarthSimulationLoop? _radialHollowLoop;
    private RadialInput _radialPendingMoveInput = RadialInput.Idle;
    private bool _radialQueuedMine;
    private bool _radialQueuedPlace;
    private bool _radialQueuedStrike;
    private bool _radialQueuedWater;
    private SVector3 _radialQueuedAimDir = SVector3.UnitZ;
    private SVector3? _radialPendingHemisphereSpawn;
    private bool _radialHollowMeshDirty;

    // Pre-allocated snapshot & chunk handoff buffers (0-byte steady-state GC)
    private RadialHollowSnapshotState _radialHollowSnapshot;
    private readonly HollowEarthEntityState[] _radialEntitiesSnapshot = new HollowEarthEntityState[HollowEarthSimulationLoop.DefaultMaxEntities];
    private readonly List<RadialFluidRenderCell> _radialFluidCellsScratch = new(2048);
    private readonly List<RadialFluidRenderCell> _radialFluidSnapshot = new(2048);
    private readonly List<ChunkMeshData> _radialPendingMeshesScratch = new(64);
    private readonly Dictionary<ChunkCoord, ChunkMeshData> _radialPendingByCoord = new(64);
    private readonly List<ChunkCoord> _radialLoadedChunks = new(1024);
    private readonly List<ChunkCoord> _radialPruneAllScratch = new(1024);
    private readonly List<ChunkCoord> _radialUnloadedForRender = new(128);
    private readonly List<ChunkCoord> _radialUnloadedRenderScratch = new(128);
    private ChunkCoord _radialLastStreamCenterChunk = new(int.MaxValue, int.MaxValue, int.MaxValue);
    private bool _radialStreamRingComplete;

    // Main-thread Godot nodes & RenderingServer RIDs
    private Node3D? _radialHollowRoot;
    private OmniLight3D? _radialDragonSunLight;
    private DirectionalLight3D? _radialSolarFillLight;
    private DirectionalLight3D? _radialCavernBounceLight;
    private MeshInstance3D? _radialDragonSunCoreMesh;
    private MeshInstance3D? _radialDragonSunCoronaMesh;
    private MeshInstance3D? _radialFarShellMesh;
    private ShaderMaterial? _radialFarShellMaterial;
    private const string RadialGlslNoise = """
        float h3(vec3 p) { p = fract(p * vec3(0.1031, 0.1030, 0.0973)); p += dot(p, p.yxz + 33.33); return fract((p.x + p.y) * p.z); }
        float n3(vec3 p) {
            vec3 i = floor(p); vec3 f = fract(p); f = f * f * (3.0 - 2.0 * f);
            return mix(mix(mix(h3(i), h3(i + vec3(1,0,0)), f.x), mix(h3(i + vec3(0,1,0)), h3(i + vec3(1,1,0)), f.x), f.y),
                       mix(mix(h3(i + vec3(0,0,1)), h3(i + vec3(1,0,1)), f.x), mix(h3(i + vec3(0,1,1)), h3(i + vec3(1,1,1)), f.x), f.y), f.z);
        }
        float fbm3(vec3 p) { float v = 0.0; float a = 0.5; for (int i = 0; i < 3; i++) { v += a * n3(p); p = p * 2.03 + vec3(13.7, 7.1, 19.3); a *= 0.5; } return v; }
        """;

    private ShaderMaterial? _radialTerrainMaterial;
    private readonly Dictionary<ChunkCoord, (MeshInstance3D Instance, Rid MeshRid)> _radialChunkRids = new(64);
    private readonly global::Godot.Collections.Array _radialMeshArrays = CreateRadialMeshArrayBuffer();
    private MultiMeshInstance3D? _radialGrazerMultiMeshInst;
    private MultiMesh? _radialGrazerMultiMesh;
    private MultiMeshInstance3D? _radialTitanGrazerMultiMeshInst;
    private MultiMesh? _radialTitanGrazerMultiMesh;
    private MultiMeshInstance3D? _radialPredatorMultiMeshInst;
    private MultiMesh? _radialPredatorMultiMesh;
    private MultiMeshInstance3D? _radialWyrmMultiMeshInst;
    private MultiMesh? _radialWyrmMultiMesh;
    private MultiMeshInstance3D? _radialStalkerMultiMeshInst;
    private MultiMesh? _radialStalkerMultiMesh;
    private MultiMeshInstance3D? _radialFluidMultiMeshInst;
    private MultiMesh? _radialFluidMultiMesh;
    private MultiMeshInstance3D? _radialWaterfallMultiMeshInst;
    private MultiMesh? _radialWaterfallMultiMesh;
    private MultiMeshInstance3D? _radialWaterfallMistMultiMeshInst;
    private MultiMesh? _radialWaterfallMistMultiMesh;
    private ulong _radialLastRenderedTick = ulong.MaxValue;
    private int _radialFluidUpdateDivider;
    private SVector3 _radialLastFluidSamplePos = new(float.NaN, float.NaN, float.NaN);
    private readonly int[] _radialFluidSelectedIndices = new int[RadialMaxFluidRenderInstances];
    private int _radialLastFluidRenderCount = -1;
    private ulong _radialLastFluidRenderHash;
    private bool _radialUnderwaterFogActive;
    private float _radialSavedDryFogDensity = 0.0052f;
    private GColor _radialSavedDryFogColor = new(0.14f, 0.28f, 0.34f, 1.0f);

    // Automated proof capture state (--capture-radial-hollow-earth-proof / --capture-radial-biome-proof)
    private bool _isRadial20KmScale;
    private bool _autoCaptureRadialBiomeProof;
    private int _radialProofStep = -1;
    private int _radialProofSettleFrames;
    private ulong _radialProofWaitStartMs;
    private int _radialProofPassed;
    private int _radialProofFailed;

    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    private readonly struct RadialFluidRenderCell
    {
        public readonly int X;
        public readonly int Y;
        public readonly int Z;
        public readonly byte Depth;

        public RadialFluidRenderCell(int x, int y, int z, byte depth)
        {
            X = x;
            Y = y;
            Z = z;
            Depth = depth;
        }
    }

    private static global::Godot.Collections.Array CreateRadialMeshArrayBuffer()
    {
        var arr = new global::Godot.Collections.Array();
        arr.Resize((int)Mesh.ArrayType.Max);
        return arr;
    }

    private static ChunkCoord[] BuildSortedRadialStreamOffsets(int radius)
    {
        int side = (radius * 2) + 1;
        var offsets = new ChunkCoord[side * side * side];
        int idx = 0;
        for (int dz = -radius; dz <= radius; dz++)
        {
            for (int dy = -radius; dy <= radius; dy++)
            {
                for (int dx = -radius; dx <= radius; dx++)
                {
                    offsets[idx++] = new ChunkCoord(dx, dy, dz);
                }
            }
        }

        Array.Sort(offsets, static (a, b) =>
        {
            int da = (a.X * a.X) + (a.Y * a.Y) + (a.Z * a.Z);
            int db = (b.X * b.X) + (b.Y * b.Y) + (b.Z * b.Z);
            int cmp = da.CompareTo(db);
            if (cmp != 0) return cmp;
            cmp = a.Y.CompareTo(b.Y);
            if (cmp != 0) return cmp;
            cmp = a.Z.CompareTo(b.Z);
            if (cmp != 0) return cmp;
            return a.X.CompareTo(b.X);
        });

        return offsets;
    }

    /// <summary>
    /// Startup hook: creates the full-scale (+/-500m) streaming 360-degree <see cref="HollowEarthSimulationLoop"/>
    /// centered at <c>(0, 0, 0)</c> using the active seed, lazily carves chunks around spawn with >= 2-block
    /// radial inward clearance (<c>-gDir</c> toward Dragon Sun), hides overworld surface presenters, and aligns the Godot camera.
    /// </summary>
    public void InitRadialHollowEarth()
    {
        if (!_isRadialHollowEarthMode) return;

        lock (_radialHollowLock)
        {
            ulong seed = _config.Seed != 0 ? _config.Seed : HollowEarthSeedMirror.CanonicalTestSeed;
            _radialHollowConfig = _isRadial20KmScale
                ? HollowSphereConfig.CreateTwentyKmScale(seed: seed, sphereCenter: SVector3.Zero)
                : HollowSphereConfig.CreateTenKmScale(seed: seed, sphereCenter: SVector3.Zero);

            int pSpawnIdx = (_radialSpawnPlanetoidIndex >= 0 && _radialSpawnPlanetoidIndex < FloatingPlanetoidField.MaxPlanetoids)
                ? _radialSpawnPlanetoidIndex
                : -1;

            if (_radialHollowConfig.InnerRadius >= 1500.0f)
            {
                _radialPlanetoidField = FloatingPlanetoidField.CreateLargeScaleHollowEarthCluster(
                    seed, _radialHollowConfig.InnerRadius, _radialHollowConfig.SphereCenter);
                DragonSunConfig sunConfig = DragonSunConfig.CreateForHollowScale(
                    _radialHollowConfig.InnerRadius, seed, _radialHollowConfig.SphereCenter);
                HollowSphereWorld baseHollow = HollowSphereGenerator.CreateStreamingWorld(in _radialHollowConfig);
                var scaledHollow = new HollowSphereWorld(
                    baseHollow.Config, baseHollow.CarveReceipt, baseHollow.World, baseHollow.Mesher, baseHollow.MeshPool,
                    new DragonSunLighting(in sunConfig));

                if (pSpawnIdx >= 0 && pSpawnIdx < _radialPlanetoidField.Count)
                {
                    _radialPlanetoidField.CarvePlanetoidChunks(scaledHollow.World, in _radialHollowConfig, pSpawnIdx);
                    _radialPlanetoidField.ComputePlanetoidSpawnPoint(
                        scaledHollow.World, pSpawnIdx,
                        SVector3.Normalize(_radialHollowConfig.SphereCenter - _radialPlanetoidField.GetEntry(pSpawnIdx).Center),
                        out _, out _, out RadialBodyState pBody);
                    RadialGravityCollider.StepSmooth(scaledHollow.World, in _radialHollowConfig, in _radialPlanetoidField, ref pBody, RadialInput.Idle);
                    pBody.Flags |= RadialCollisionFlags.Grounded;
                    _radialHollowLoop = new HollowEarthSimulationLoop(scaledHollow, in _radialPlanetoidField, maxEntities: 32);
                    _radialHollowLoop.SetPlayerBody(in pBody);
                }
                else
                {
                    SVector3 spawnDir = -SVector3.UnitY;
                    float innerR = HollowSphereGenerator.EvaluateLocalInnerRadius(in _radialHollowConfig, spawnDir);
                    SVector3 shellSpawn = _radialHollowConfig.SphereCenter + (spawnDir * MathF.Max(2.0f, innerR));
                    var shellBody = new RadialBodyState(shellSpawn, _radialHollowConfig.SphereCenter, gravitySign: 1.0f);
                    _radialHollowLoop = new HollowEarthSimulationLoop(scaledHollow, in _radialPlanetoidField, initialPlayerHemisphere: spawnDir, maxEntities: 32);
                    StreamRadialChunksAroundUnsafe(shellSpawn, 1, maxCarves: int.MaxValue);
                    RadialGravityCollider.StepSmooth(scaledHollow.World, in _radialHollowConfig, in _radialPlanetoidField, ref shellBody, RadialInput.Idle);
                    shellBody.Flags |= RadialCollisionFlags.Grounded;
                    _radialHollowLoop.SetPlayerBody(in shellBody);
                }
                _radialHollowLoop.InitializeSprint4And5WorldState();
            }
            else
            {
                _radialPlanetoidField = FloatingPlanetoidField.CreateDefaultHollowEarthCluster(seed, _radialHollowConfig.SphereCenter);
                pSpawnIdx = (pSpawnIdx >= 0 && pSpawnIdx < _radialPlanetoidField.Count) ? pSpawnIdx : -1;
                _radialHollowLoop = HollowEarthSimulationLoop.CreateWithPlanetoidsAndSpawn(
                    seed: seed, spawnPlanetoidIndex: pSpawnIdx, maxEntities: 32, customHollowConfig: _radialHollowConfig);
            }
            _radialHollowLoop.UseSmoothSdf = _initialMesherSmooth;
            _radialHollowLoop.SpawnDefaultEcology(grazersPerHemisphere: 2, predatorsPerHemisphere: 1);

            _radialLoadedChunks.Clear();
            _radialUnloadedForRender.Clear();
            _radialLastStreamCenterChunk = new ChunkCoord(int.MaxValue, int.MaxValue, int.MaxValue);
            _radialStreamRingComplete = false;
            _radialLastFluidSamplePos = new SVector3(float.NaN, float.NaN, float.NaN);

            StreamRadialChunksAroundUnsafe(_radialHollowLoop.PlayerBody.Position, RadialInitialStreamChunkRadius, maxCarves: int.MaxValue);
            _radialHollowLoop.FluidSimulator.SyncFromVoxelWorld(_radialHollowLoop.World);

            SeedRadialHollowEarthSprings(in _radialHollowConfig, _radialHollowLoop.FluidSimulator);
            EnsureRadialInitialMeshesUnsafe();

            _radialHollowInitialized = true;
            CopyRadialSnapshotUnsafe(0UL);
        }

        ApplyRadialHollowEarthOverworldIsolation();

        if (_cameraController != null)
        {
            if (_cameraController.Mode != CameraMode.HeroFirstPerson)
            {
                _cameraController.CycleMode();
            }
            _cameraController.SetBotRideAlong(false);
            if (!_isPaused && !(_commandChat?.IsOpen ?? false) && !(_scenarioNavigator?.IsOpen ?? false))
            {
                _cameraController.IsUiModalOpen = false;
                Input.MouseMode = Input.MouseModeEnum.Captured;
            }
            _cameraController.SetRadialFrameActive(true);
            _cameraController.ApplyAuthoritativeRadialBody(in _radialHollowSnapshot.PlayerBody, 0UL);
            _cameraController.SetHeroOrientation(yawRad: 0.0f, pitchRad: 0.48f);
            if (_cameraController.Camera != null)
            {
                _cameraController.Camera.Fov = 86.0f;
                _cameraController.Camera.Near = 0.05f;
                _cameraController.Camera.Far = MathF.Max(_cameraController.Camera.Far, MathF.Max(1200.0f, _radialHollowConfig.InnerRadius * 2.5f));
            }
        }

        _heroKinematicBody = new KinematicBodyState(
            feetPosition: _radialHollowSnapshot.PlayerBody.Position,
            halfExtents: new SVector3(CameraController.PlayerWidth * 0.5f, CameraController.PlayerHeight * 0.5f, CameraController.PlayerWidth * 0.5f))
        {
            Velocity = _radialHollowSnapshot.PlayerBody.Velocity,
            Flags = _radialHollowSnapshot.PlayerBody.IsGrounded ? KinematicCollisionFlags.Grounded : KinematicCollisionFlags.None
        };

        GD.Print($"[RadialHollowEarth] Initialized full-scale streaming 360-degree Hollow Earth (Seed: 0x{_radialHollowConfig.Seed:X16}, InnerR={_radialHollowConfig.InnerRadius:F1}m, OuterR={_radialHollowConfig.OuterRadius:F1}m, ManaSeaR={_radialHollowConfig.ManaSeaOuterRadius:F1}m, StreamedChunks={_radialHollowLoop.World.ChunkCount}, Player={_radialHollowSnapshot.PlayerBody.Position}, Up={_radialHollowSnapshot.PlayerBody.Up}).");
    }

    private static void HideOverworldNode(Node3D? node) { if (node != null && IsInstanceValid(node)) node.Visible = false; }

    private void ApplyRadialHollowEarthOverworldIsolation()
    {
        HideOverworldNode(_voxelPresentation); HideOverworldNode(_horizonSkirtRenderer); HideOverworldNode(_microVoxelForestPresenter); HideOverworldNode(_cloudRenderer); HideOverworldNode(_sunLight);
        HideOverworldNode(_cavernSporeParticles); HideOverworldNode(_apexEcologyPresenter); HideOverworldNode(_graduatedProvingRoot);
        if (_beaconManager != null) _beaconManager.BeaconsVisible = false;
        if (_weatherParticles != null) _weatherParticles.Emitting = false;
        if (_isRadialHollowEarthMode) HideOverworldNode(_overworldHollowPortalRoot);
        HideOverworldNode(_graduatedStudioRoot); HideOverworldNode(_graduatedUnifiedRoot); HideOverworldNode(_graduatedThermalNecroRoot);
        HideOverworldNode(_manaBossWorldRoot); HideOverworldNode(_spiritBeastManaConduitMesh); HideOverworldNode(_spiritBeastManaLight);
        HideOverworldNode(_abyssStrataRoot); HideOverworldNode(_campfireHearthMesh); HideOverworldNode(_campfireFlameMesh); HideOverworldNode(_campfireLight);
        HideOverworldNode(_hollowDimRoot); HideOverworldNode(_cd5To10Root); HideOverworldNode(_coopAirshipRoot); HideOverworldNode(_skyMirrorBeaconRoot);
        HideOverworldNode(_collisionSkyAnchorRoot); HideOverworldNode(_seismicBeaconRoot); HideOverworldNode(_phaseEMountsRoot); HideOverworldNode(_phaseEOverlayMeshInstance);
        HideOverworldNode(_orbBondHaloMeshInstance); HideOverworldNode(_cliffDumpPortalMeshInstance); HideOverworldNode(_cliffDumpEjectaInstance);
        HideOverworldNode(_orbRescueNode); HideOverworldNode(_orbRescueTetherMesh); HideOverworldNode(_collectorOrbMeshInstance);
        HideOverworldNode(_originPortalRingMesh); HideOverworldNode(_originRelativeBeaconMesh); HideOverworldNode(_alienPortalsMultiMeshInstance);
        HideOverworldNode(_bookshelfHubMultiMeshInstance); HideOverworldNode(_farmPestsMultiMeshInstance); HideOverworldNode(_conspiracySigilMesh);
        HideOverworldNode(_fateGroundAmulet); HideOverworldNode(_fateSpiritGlow); HideOverworldNode(_fateCorpseRig);
        HideOverworldNode(_globalSpellOrbsInstance); HideOverworldNode(_entitySoulOrbsInstance); HideOverworldNode(_soulTrailInstance);
        HideOverworldNode(_clusterCollapseMultiMesh); HideOverworldNode(_debrisParticleMultiMesh); HideOverworldNode(_autoRigAnchorMultiMesh);
        HideOverworldNode(_flightWingRoot); HideOverworldNode(_sporeBioluminescentLight); HideOverworldNode(_arcaneParticleEmitter);
        HideOverworldNode(_skyIslandPresenter); HideOverworldNode(_castlePresenter); HideOverworldNode(_elvenPresenter); HideOverworldNode(_crabPresenter);
        HideOverworldNode(_marineCreaturePresenter); HideOverworldNode(_oceanVesselPresenter); HideOverworldNode(_mechanicalPresenter);
        HideOverworldNode(_skyCreaturePresenter); HideOverworldNode(_colonistLogisticsPresenter); HideOverworldNode(_simBotRig);
        HideOverworldNode(_treeFallPresenter); HideOverworldNode(_grappleRopePresenter); HideOverworldNode(_colonistCarryPresenter);
        HideOverworldNode(_builderCrewPresenter); HideOverworldNode(_blueprintProjector); HideOverworldNode(_fluidVfxSite); HideOverworldNode(_detonatePresenter);
        HideOverworldNode(_abyssalSonarRoot); HideOverworldNode(_sonarTelemetryLabel);
        if (_campfireAbyssPanel != null && IsInstanceValid(_campfireAbyssPanel)) { _campfireAbyssPanel.Visible = false; _campfireAbyssPanel.Position = new GVector2(-10000f, -10000f); }
        if (_manaBossPanel != null && IsInstanceValid(_manaBossPanel)) { _manaBossPanel.Visible = false; _manaBossPanel.Position = new GVector2(-10000f, -10000f); }
        if (_abyssalSonarRoot != null && IsInstanceValid(_abyssalSonarRoot))
        {
            // RenderAbyssalSoundingHorn() runs later in _Process and flips Visible back on when Y < SeaLevelY.
            _abyssalSonarRoot.Position = new GVector3(0.0f, -1_000_000.0f, 0.0f);
        }
        if (_sonarTelemetryLabel != null && IsInstanceValid(_sonarTelemetryLabel))
        {
            _sonarTelemetryLabel.Modulate = new GColor(0.0f, 0.0f, 0.0f, 0.0f);
            _sonarTelemetryLabel.OutlineModulate = new GColor(0.0f, 0.0f, 0.0f, 0.0f);
        }
        for (int i = 0; i < _sonarContactLabels.Length; i++)
        {
            Label3D? lbl = _sonarContactLabels[i];
            if (lbl != null && IsInstanceValid(lbl))
            {
                lbl.Visible = false;
                lbl.Modulate = new GColor(0.0f, 0.0f, 0.0f, 0.0f);
            }
        }
    }

    private static void SeedRadialHollowEarthSprings(in HollowSphereConfig config, RadialFluidSimulator fluidSim)
    {
        ReadOnlySpan<SVector3> springDirs =
        [
            SVector3.Normalize(new SVector3(0.02f, -1.0f, 0.015f)),
            SVector3.Normalize(new SVector3(1.0f, 0.02f, -0.02f)),
            SVector3.Normalize(new SVector3(-0.02f, 1.0f, 0.02f))
        ];

        for (int s = 0; s < springDirs.Length; s++)
        {
            SVector3 dir = springDirs[s];
            float innerR = HollowSphereGenerator.EvaluateLocalInnerRadius(in config, dir);
            SVector3 pos = config.SphereCenter + (dir * MathF.Max(2.0f, innerR - 1.5f));
            int cx = (int)MathF.Floor(pos.X);
            int cy = (int)MathF.Floor(pos.Y);
            int cz = (int)MathF.Floor(pos.Z);
            for (int dx = -1; dx <= 1; dx++)
            {
                for (int dz = -1; dz <= 1; dz++)
                {
                    fluidSim.AddWater(cx + dx, cy, cz + dz, depth: 6);
                }
            }
        }
    }

    private int StreamRadialChunksAroundUnsafe(SVector3 centerPos, int chunkRadius, int maxCarves)
    {
        if (_radialHollowLoop == null || !_radialHollowLoop.World.StreamsChunks) return 0;

        VoxelWorld world = _radialHollowLoop.World;
        ChunkCoord centerChunk = VoxelWorld.WorldToChunk(
            (int)MathF.Floor(centerPos.X),
            (int)MathF.Floor(centerPos.Y),
            (int)MathF.Floor(centerPos.Z),
            out _, out _, out _);

        if (maxCarves < int.MaxValue && _radialStreamRingComplete && centerChunk.Equals(_radialLastStreamCenterChunk))
        {
            return 0;
        }

        if (!centerChunk.Equals(_radialLastStreamCenterChunk))
        {
            _radialLastStreamCenterChunk = centerChunk;
            _radialStreamRingComplete = false;
        }

        int carved = 0;
        for (int i = 0; i < s_radialStreamOffsets.Length; i++)
        {
            ChunkCoord offset = s_radialStreamOffsets[i];
            if (Math.Abs(offset.X) > chunkRadius ||
                Math.Abs(offset.Y) > chunkRadius ||
                Math.Abs(offset.Z) > chunkRadius)
            {
                continue;
            }

            ChunkCoord target = centerChunk.Step(offset.X, offset.Y, offset.Z);
            if (world.TryGetChunk(target, out _))
            {
                continue;
            }

            _radialPlanetoidField.CarveChunkWithPlanetoids(world, in _radialHollowConfig, target);
            _radialLoadedChunks.Add(target);

            for (int nz = -1; nz <= 1; nz++)
            {
                for (int ny = -1; ny <= 1; ny++)
                {
                    for (int nx = -1; nx <= 1; nx++)
                    {
                        if (nx == 0 && ny == 0 && nz == 0) continue;
                        ChunkCoord neighbor = target.Step(nx, ny, nz);
                        if (world.TryGetChunk(neighbor, out _))
                        {
                            world.MarkChunkDirty(neighbor);
                        }
                    }
                }
            }

            carved++;
            if (carved >= maxCarves)
            {
                return carved;
            }
        }

        if (chunkRadius >= RadialActiveStreamChunkRadius)
        {
            _radialStreamRingComplete = true;
        }

        return carved;
    }

    private void PruneFarRadialChunksUnsafe(SVector3 centerPos, int maxPrune = 32)
    {
        if (_radialHollowLoop == null || !_radialHollowLoop.World.StreamsChunks) return;

        VoxelWorld world = _radialHollowLoop.World;
        ChunkCoord centerChunk = VoxelWorld.WorldToChunk(
            (int)MathF.Floor(centerPos.X),
            (int)MathF.Floor(centerPos.Y),
            (int)MathF.Floor(centerPos.Z),
            out _, out _, out _);

        int maxDistSq = RadialUnloadChunkDistance * RadialUnloadChunkDistance;
        int pruned = 0;

        if (maxPrune == int.MaxValue)
        {
            _radialPruneAllScratch.Clear();
            foreach (ChunkCoord coord in world.Chunks.Keys)
            {
                int dx = coord.X - centerChunk.X;
                int dy = coord.Y - centerChunk.Y;
                int dz = coord.Z - centerChunk.Z;
                if ((dx * dx) + (dy * dy) + (dz * dz) > maxDistSq)
                {
                    _radialPruneAllScratch.Add(coord);
                }
            }

            for (int i = 0; i < _radialPruneAllScratch.Count; i++)
            {
                ChunkCoord coord = _radialPruneAllScratch[i];
                if (world.UnloadChunk(coord))
                {
                    if (_radialPendingByCoord.TryGetValue(coord, out ChunkMeshData? pending))
                    {
                        pending.ReturnToPool();
                        _radialPendingByCoord.Remove(coord);
                    }
                    _radialUnloadedForRender.Add(coord);
                }
            }
            _radialPruneAllScratch.Clear();

            for (int i = _radialLoadedChunks.Count - 1; i >= 0; i--)
            {
                ChunkCoord coord = _radialLoadedChunks[i];
                int dx = coord.X - centerChunk.X;
                int dy = coord.Y - centerChunk.Y;
                int dz = coord.Z - centerChunk.Z;
                if ((dx * dx) + (dy * dy) + (dz * dz) > maxDistSq)
                {
                    int last = _radialLoadedChunks.Count - 1;
                    _radialLoadedChunks[i] = _radialLoadedChunks[last];
                    _radialLoadedChunks.RemoveAt(last);
                }
            }
            return;
        }

        for (int i = _radialLoadedChunks.Count - 1; i >= 0 && pruned < maxPrune; i--)
        {
            ChunkCoord coord = _radialLoadedChunks[i];
            int dx = coord.X - centerChunk.X;
            int dy = coord.Y - centerChunk.Y;
            int dz = coord.Z - centerChunk.Z;
            if ((dx * dx) + (dy * dy) + (dz * dz) <= maxDistSq)
            {
                continue;
            }

            if (world.UnloadChunk(coord))
            {
                if (_radialPendingByCoord.TryGetValue(coord, out ChunkMeshData? pending))
                {
                    pending.ReturnToPool();
                    _radialPendingByCoord.Remove(coord);
                }
                _radialUnloadedForRender.Add(coord);
                pruned++;
            }

            int last = _radialLoadedChunks.Count - 1;
            _radialLoadedChunks[i] = _radialLoadedChunks[last];
            _radialLoadedChunks.RemoveAt(last);
        }
    }

    private void EnsureRadialInitialMeshesUnsafe()
    {
        if (_radialHollowLoop == null) return;
        _radialPendingMeshesScratch.Clear();
        _radialHollowLoop.HollowWorld.World.RemeshDirty(
            _radialHollowLoop.HollowWorld.Mesher,
            _radialPendingMeshesScratch,
            fogOfWar: null,
            streamer: null,
            meshPool: _radialHollowLoop.HollowWorld.MeshPool);

        for (int i = 0; i < _radialPendingMeshesScratch.Count; i++)
        {
            ChunkMeshData mesh = _radialPendingMeshesScratch[i];
            if (_radialPendingByCoord.TryGetValue(mesh.Coord, out ChunkMeshData? existing))
            {
                existing.ReturnToPool();
            }
            _radialPendingByCoord[mesh.Coord] = mesh;
        }
        _radialPendingMeshesScratch.Clear();
        _radialHollowMeshDirty = false;
    }

    /// <summary>
    /// 60Hz simulation worker hook for <c>--radial-hollow-earth</c>. Allocates 0 bytes in steady state.
    /// </summary>
    public void StepRadialHollowEarth(ulong microTick)
    {
        if (!IsRadialHollowEarthActive) return;
        if (!_radialHollowInitialized)
        {
            InitRadialHollowEarth();
        }

        RadialInput moveInput;
        bool mineReq;
        bool placeReq;
        bool strikeReq;
        bool waterReq;
        bool summonMountReq;
        bool toggleMountReq;
        int pendingPlanetoid;
        SVector3 aimDir;
        SVector3? pendingSpawn;

        lock (_radialInputLock)
        {
            moveInput = _radialPendingMoveInput;
            mineReq = _radialQueuedMine;
            placeReq = _radialQueuedPlace;
            strikeReq = _radialQueuedStrike;
            waterReq = _radialQueuedWater;
            summonMountReq = _radialQueuedSummonMount;
            toggleMountReq = _radialQueuedToggleMount;
            pendingPlanetoid = _radialPendingPlanetoidIndex;
            aimDir = _radialQueuedAimDir;
            pendingSpawn = _radialPendingHemisphereSpawn;

            _radialQueuedMine = false;
            _radialQueuedPlace = false;
            _radialQueuedStrike = false;
            _radialQueuedWater = false;
            _radialQueuedSummonMount = false;
            _radialQueuedToggleMount = false;
            _radialPendingPlanetoidIndex = -1;
            _radialPendingHemisphereSpawn = null;
        }

        lock (_radialHollowLock)
        {
            if (_radialHollowLoop == null) return;

            if (pendingPlanetoid >= 0 && pendingPlanetoid < _radialPlanetoidField.Count)
            {
                _radialPlanetoidField.CarvePlanetoidChunks(_radialHollowLoop.World, in _radialHollowConfig, pendingPlanetoid);
                _radialPlanetoidField.ComputePlanetoidSpawnPoint(
                    _radialHollowLoop.World,
                    pendingPlanetoid,
                    SVector3.Zero,
                    out _,
                    out _,
                    out RadialBodyState pBody);
                _radialHollowLoop.SetPlayerBody(in pBody);
                _radialStreamRingComplete = false;
                _radialLastFluidSamplePos = new SVector3(float.NaN, float.NaN, float.NaN);
                PruneFarRadialChunksUnsafe(_radialHollowLoop.PlayerBody.Position, maxPrune: int.MaxValue);
                StreamRadialChunksAroundUnsafe(_radialHollowLoop.PlayerBody.Position, RadialTeleportStreamChunkRadius, maxCarves: int.MaxValue);
                _radialHollowMeshDirty = true;
            }
            else if (pendingSpawn.HasValue)
            {
                SVector3 spawnPos = ComputeRadialShellSpawnPosition(in _radialHollowConfig, pendingSpawn.Value);
                var hBody = new RadialBodyState(spawnPos, _radialHollowConfig.SphereCenter, gravitySign: 1.0f)
                {
                    Velocity = SVector3.Zero
                };
                hBody.Flags |= RadialCollisionFlags.Grounded;
                _radialHollowLoop.SetPlayerBody(in hBody);
                _radialStreamRingComplete = false;
                _radialLastFluidSamplePos = new SVector3(float.NaN, float.NaN, float.NaN);
                PruneFarRadialChunksUnsafe(spawnPos, maxPrune: int.MaxValue);
                StreamRadialChunksAroundUnsafe(spawnPos, RadialTeleportStreamChunkRadius, maxCarves: int.MaxValue);
                _radialHollowMeshDirty = true;
            }

            if (summonMountReq)
            {
                _radialHollowLoop.TryCastSummonFlyingMountSpell(aimDir);
            }
            if (toggleMountReq)
            {
                _radialHollowLoop.TryMountOrDismount();
            }

            if (mineReq || strikeReq)
            {
                int slotIdx = Math.Clamp(_activeHotbarSlot - 1, 0, Math.Max(0, _hotbarSlots.Length - 1));
                lock (_hotbarLock)
                {
                    if (slotIdx < _hotbarSlots.Length)
                    {
                        _radialHollowLoop.SetPlayerStriker(in _hotbarSlots[slotIdx].CurrentGeometry);
                    }
                }

                if (TryProcessRadialFloraStrikeOnWorker(microTick, aimDir, out bool blockVoxelAndEntityStrike) && blockVoxelAndEntityStrike)
                {
                    mineReq = false;
                    strikeReq = false;
                }
            }

            MaterialId placeMat = ResolveRadialPlacementMaterial();
            var loopInput = new HollowEarthPlayerInput(
                moveDirection: moveInput.MoveDirection,
                jump: moveInput.Jump,
                mineRequested: mineReq,
                placeRequested: placeReq,
                strikeRequested: strikeReq,
                injectWaterRequested: waterReq,
                forceStructuralScan: false,
                useExplicitTarget: false,
                placeMaterial: placeMat,
                aimDirection: aimDir,
                moveSpeed: moveInput.MoveSpeed,
                jumpSpeed: moveInput.JumpSpeed,
                crouch: _cameraController?.IsCrouching ?? false);

            HollowEarthTickSummary summary = _radialHollowLoop.Tick(microTick, in loopInput);
            _radialFlyingMountSnapshot = _radialHollowLoop.FlyingMount;

            if (summary.CaveInTriggered != 0)
            {
                _causalFluxBus.Emit(Chimera.Core.Simulation.CausalFluxQuantum.Create(
                    _radialHollowLoop.PlayerBody.Position, 1.8f, 36.0f, microTick,
                    Chimera.Core.Simulation.CausalFluxKind.StructuralCaveIn, sourcePillarId: 1));
            }
            if (summary.MinedSuccess != 0 || summary.StrikeSuccess != 0)
            {
                _causalFluxBus.Emit(Chimera.Core.Simulation.CausalFluxQuantum.Create(
                    _radialHollowLoop.PlayerBody.Position, 1.1f, 28.0f, microTick,
                    Chimera.Core.Simulation.CausalFluxKind.KineticShockwave, sourcePillarId: 2));
            }
            if (waterReq)
            {
                _causalFluxBus.Emit(Chimera.Core.Simulation.CausalFluxQuantum.Create(
                    _radialHollowLoop.PlayerBody.Position, 1.0f, 24.0f, microTick,
                    Chimera.Core.Simulation.CausalFluxKind.HydrologyPressure, sourcePillarId: 3));
            }

            int newlyCarved = StreamRadialChunksAroundUnsafe(
                _radialHollowLoop.PlayerBody.Position,
                RadialActiveStreamChunkRadius,
                maxCarves: RadialMaxStreamCarvesPerTick);

            if (_radialHollowLoop.World.ChunkCount > RadialMaxChunkCountBeforePrune ||
                _radialLoadedChunks.Count > 800)
            {
                PruneFarRadialChunksUnsafe(_radialHollowLoop.PlayerBody.Position, maxPrune: 32);
            }

            if (newlyCarved > 0 || mineReq || placeReq || summary.CaveInTriggered != 0)
            {
                _radialHollowMeshDirty = true;
            }

            if (_radialHollowMeshDirty)
            {
                EnsureRadialInitialMeshesUnsafe();
            }

            if (waterReq)
            {
                _radialFluidUpdateDivider = 0;
            }
            CopyRadialSnapshotUnsafe(microTick);
        }
    }

    private void CopyRadialSnapshotUnsafe(ulong microTick)
    {
        if (_radialHollowLoop == null) return;

        RadialBodyState playerBody = _radialHollowLoop.PlayerBody;
        DragonSunSample sunSample = _radialHollowLoop.DragonSun.EvaluateSurface(playerBody.Position, playerBody.Up, microTick);
        var entities = _radialHollowLoop.Entities;
        int count = Math.Min(entities.Length, _radialEntitiesSnapshot.Length);
        for (int i = 0; i < count; i++)
        {
            _radialEntitiesSnapshot[i] = entities[i];
        }

        _radialHollowSnapshot = new RadialHollowSnapshotState
        {
            LastTick = microTick,
            PlayerBody = playerBody,
            PlayerSun = sunSample,
            Summary = new HollowEarthTickSummary(
                microTickIndex: microTick,
                stateHash: 0UL,
                minedSuccess: 0,
                placedSuccess: 0,
                strikeSuccess: 0,
                caveInTriggered: 0,
                caveInCount: _radialHollowLoop.TotalCaveInsTriggered,
                aliveGrazers: CountAliveByRole(entities, HollowEarthEntityRole.ManaGrazer) +
                              CountAliveByRole(entities, HollowEarthEntityRole.ManaTitanGrazer),
                alivePredators: CountAliveByRole(entities, HollowEarthEntityRole.Predator) +
                                CountAliveByRole(entities, HollowEarthEntityRole.AbyssalManaWyrm) +
                                CountAliveByRole(entities, HollowEarthEntityRole.LuminousStalker),
                totalWaterVolume: _radialHollowLoop.FluidSimulator.TotalWaterVolume,
                maxFluidPressureKPa: _radialHollowLoop.FluidSimulator.MaxPressureHeadObserved,
                playerSunDot: sunSample.SunDot,
                playerSunClassification: sunSample.Classification),
            EntityCount = count
        };

        // Refresh visible fluid sample every 12 ticks (5 Hz) with preallocated scratch list
        if ((_radialFluidUpdateDivider++ % 12) == 0)
        {
            SampleRadialFluidCellsUnsafe();
        }
    }

    private static int CountAliveByRole(ReadOnlySpan<HollowEarthEntityState> entities, HollowEarthEntityRole role)
    {
        int total = 0;
        for (int i = 0; i < entities.Length; i++)
        {
            if (entities[i].Alive != 0 && entities[i].Role == role) total++;
        }
        return total;
    }

    private void SampleRadialFluidCellsUnsafe()
    {
        if (_radialHollowLoop == null) return;
        var sim = _radialHollowLoop.FluidSimulator;
        SVector3 playerPos = _radialHollowLoop.PlayerBody.Position;
        bool playerMovedEnough = float.IsNaN(_radialLastFluidSamplePos.X) ||
            SVector3.DistanceSquared(playerPos, _radialLastFluidSamplePos) >= 36.0f;
        if (sim.ActiveCellCount <= 0 && !playerMovedEnough)
        {
            return;
        }

        _radialLastFluidSamplePos = playerPos;
        _radialFluidSnapshot.Clear();

        bool streamsChunks = _radialHollowLoop.World.StreamsChunks;
        int px = (int)MathF.Floor(playerPos.X);
        int py = (int)MathF.Floor(playerPos.Y);
        int pz = (int)MathF.Floor(playerPos.Z);
        const int fluidSampleRadius = 14;

        for (int dz = -fluidSampleRadius; dz <= fluidSampleRadius; dz++)
        {
            int wz = pz + dz;
            for (int dy = -fluidSampleRadius; dy <= fluidSampleRadius; dy++)
            {
                int wy = py + dy;
                for (int dx = -fluidSampleRadius; dx <= fluidSampleRadius; dx++)
                {
                    int wx = px + dx;
                    if (sim.TryGetCellSample(wx, wy, wz, out var cell))
                    {
                        if (!cell.IsSolid && cell.WaterDepth > 0)
                        {
                            _radialFluidSnapshot.Add(new RadialFluidRenderCell(wx, wy, wz, cell.WaterDepth));
                            if (_radialFluidSnapshot.Count >= 2048) return;
                        }
                    }
                    else if (streamsChunks)
                    {
                        Chimera.Core.Voxels.Voxel v = _radialHollowLoop.World.GetVoxel(wx, wy, wz);
                        if (v.IsFluid && v.FluidVolume > 0)
                        {
                            _radialFluidSnapshot.Add(new RadialFluidRenderCell(wx, wy, wz, v.FluidDepth1To7));
                            if (_radialFluidSnapshot.Count >= 2048) return;
                        }
                    }
                }
            }
        }
    }

    /// <summary>
    /// Physics-process hook for <c>--radial-hollow-earth</c>: captures radial WASD+Space intent and
    /// syncs the authoritative <see cref="RadialBodyState"/> to <see cref="CameraController"/>.
    /// </summary>
    private void StepRadialHollowEarthHeroPhysics()
    {
        if (!IsRadialHollowEarthActive || _cameraController == null) return;

        RadialHollowSnapshotState snap;
        lock (_radialHollowLock)
        {
            snap = _radialHollowSnapshot;
        }

        if (!_isPaused && !_autoCaptureRadialHollowEarthProof)
        {
            RadialInput input = _cameraController.GetRadialInputIntent(in snap.PlayerBody);
            lock (_radialInputLock)
            {
                _radialPendingMoveInput = input;
            }
        }
        else
        {
            lock (_radialInputLock)
            {
                _radialPendingMoveInput = RadialInput.Idle;
            }
        }

        _cameraController.ApplyAuthoritativeRadialBody(in snap.PlayerBody, snap.LastTick);
        _heroKinematicBody = new KinematicBodyState(
            feetPosition: snap.PlayerBody.Position,
            halfExtents: new SVector3(CameraController.PlayerWidth * 0.5f, CameraController.PlayerHeight * 0.5f, CameraController.PlayerWidth * 0.5f))
        {
            Velocity = snap.PlayerBody.Velocity,
            Flags = snap.PlayerBody.IsGrounded ? KinematicCollisionFlags.Grounded : KinematicCollisionFlags.None
        };
    }

    private bool TryHandleRadialHollowEarthMouseInput(InputEventMouseButton mb, Camera3D cam)
    {
        if (!IsRadialHollowEarthActive || !mb.Pressed) return false;
        if (_cameraController == null || _cameraController.Mode != CameraMode.HeroFirstPerson) return false;

        GVector3 fwd = -cam.GlobalTransform.Basis.Z;
        SVector3 aim = new(fwd.X, fwd.Y, fwd.Z);

        if (mb.ButtonIndex == MouseButton.Left)
        {
            _cameraController.TriggerHeroActionSwing();
            _heroArm?.TriggerSwing(0.18f);
            lock (_radialInputLock)
            {
                _radialQueuedMine = true;
                _radialQueuedStrike = true;
                _radialQueuedAimDir = aim;
            }
            return true;
        }

        if (mb.ButtonIndex == MouseButton.Right)
        {
            _cameraController.TriggerHeroActionSwing();
            _heroArm?.TriggerSwing(0.16f);
            lock (_radialInputLock)
            {
                if (_activeHotbarSlot == 6)
                {
                    _radialQueuedWater = true;
                }
                else
                {
                    _radialQueuedPlace = true;
                }
                _radialQueuedAimDir = aim;
            }
            return true;
        }

        return false;
    }

    /// <summary>
    /// Main-thread frame render hook for <c>--radial-hollow-earth</c>.
    /// </summary>
    public void RenderRadialHollowEarth()
    {
        if (!IsRadialHollowEarthActive) return;
        if (!_radialHollowInitialized)
        {
            InitRadialHollowEarth();
        }

        EnsureRadialHollowVisualNodes();
        ApplyRadialHollowEarthOverworldIsolation();

        RadialHollowSnapshotState snap;
        _radialUnloadedRenderScratch.Clear();
        lock (_radialHollowLock)
        {
            snap = _radialHollowSnapshot;

            if (_radialUnloadedForRender.Count > 0)
            {
                for (int i = 0; i < _radialUnloadedForRender.Count; i++)
                {
                    ChunkCoord uc = _radialUnloadedForRender[i];
                    if (!_radialPendingByCoord.ContainsKey(uc))
                    {
                        _radialUnloadedRenderScratch.Add(uc);
                    }
                }
                _radialUnloadedForRender.Clear();
            }

            if (_radialPendingByCoord.Count > 0)
            {
                foreach (var kvp in _radialPendingByCoord)
                {
                    UploadRadialChunkMesh(kvp.Key, kvp.Value);
                    kvp.Value.ReturnToPool();
                }
                _radialPendingByCoord.Clear();
            }

            _radialFluidCellsScratch.Clear();
            for (int i = 0; i < _radialFluidSnapshot.Count; i++)
            {
                _radialFluidCellsScratch.Add(_radialFluidSnapshot[i]);
            }
        }

        if (_radialUnloadedRenderScratch.Count > 0)
        {
            for (int i = 0; i < _radialUnloadedRenderScratch.Count; i++)
            {
                ChunkCoord unloadedCoord = _radialUnloadedRenderScratch[i];
                if (_radialChunkRids.Remove(unloadedCoord, out var entry))
                {
                    if (entry.MeshRid.IsValid) RenderingServer.FreeRid(entry.MeshRid);
                    if (IsInstanceValid(entry.Instance)) entry.Instance.QueueFree();
                }
            }
            _radialUnloadedRenderScratch.Clear();
        }

        if (_radialDragonSunLight != null && IsInstanceValid(_radialDragonSunLight))
        {
            float pulse = snap.PlayerSun.SolarPulse01;
            _radialDragonSunLight.LightEnergy = 0.82f + (pulse * 0.08f);
            _radialDragonSunLight.LightColor = new GColor(
                1.0f,
                0.88f + (pulse * 0.08f),
                0.64f + (pulse * 0.16f));
        }

        if (_radialSolarFillLight != null && IsInstanceValid(_radialSolarFillLight))
        {
            SVector3 outward = snap.PlayerBody.Position - _radialHollowConfig.SphereCenter;
            float lenSq = outward.LengthSquared();
            float pulse = snap.PlayerSun.SolarPulse01;
            if (lenSq > 1e-6f)
            {
                SVector3 dir = outward / MathF.Sqrt(lenSq);
                GVector3 targetDir = new(dir.X, dir.Y, dir.Z);
                GVector3 upHint = MathF.Abs(targetDir.Y) > 0.95f ? GVector3.Forward : GVector3.Up;
                // DirectionalLight3D shines along -Z; orient it from Dragon Sun toward active hemisphere
                _radialSolarFillLight.LookAt(_radialSolarFillLight.GlobalPosition + targetDir, upHint);
                if (_radialCavernBounceLight != null && IsInstanceValid(_radialCavernBounceLight))
                {
                    _radialCavernBounceLight.LookAt(_radialCavernBounceLight.GlobalPosition - targetDir, upHint);
                    _radialCavernBounceLight.LightEnergy = 0.16f + (pulse * 0.02f);
                }
            }
            _radialSolarFillLight.LightEnergy = 0.14f + (pulse * 0.02f);
        }

        var gPlayerPos = new GVector3(snap.PlayerBody.Position.X, snap.PlayerBody.Position.Y, snap.PlayerBody.Position.Z);
        _radialFarShellMaterial?.SetShaderParameter(UniformPlayerPos, gPlayerPos);
        _radialHorizonSilhouetteMaterial?.SetShaderParameter(UniformPlayerPos, gPlayerPos);

        float sunPulseAmp = _radialHollowConfig.InnerRadius >= 1500.0f ? 0.025f : 0.12f;
        float haloPulseAmp = _radialHollowConfig.InnerRadius >= 1500.0f ? 0.020f : 0.08f;
        if (_radialDragonSunCoreMesh != null && IsInstanceValid(_radialDragonSunCoreMesh))
        {
            float s = 1.0f + (snap.PlayerSun.SolarPulse01 * sunPulseAmp);
            _radialDragonSunCoreMesh.Scale = new GVector3(s, s, s);
        }
        if (_radialDragonSunCoronaMesh != null && IsInstanceValid(_radialDragonSunCoronaMesh))
        {
            float cs = 1.0f + (snap.PlayerSun.SolarPulse01 * haloPulseAmp);
            _radialDragonSunCoronaMesh.Scale = new GVector3(cs, cs, cs);
        }

        UpdateRadialEcologyMultiMeshes(snap.EntityCount);
        RefreshRadialTreesIfRecentered(snap.PlayerBody.Position);
        UpdateRadialFloraHarvestVisuals();

        if (_campfireAbyssPanel != null && IsInstanceValid(_campfireAbyssPanel)) { _campfireAbyssPanel.Visible = false; _campfireAbyssPanel.Position = new GVector2(-10000f, -10000f); }
        if (_manaBossPanel != null && IsInstanceValid(_manaBossPanel)) { _manaBossPanel.Visible = false; _manaBossPanel.Position = new GVector2(-10000f, -10000f); }

        if (_worldEnvironment?.Environment is { } env)
        {
            env.TonemapMode = global::Godot.Environment.ToneMapper.Aces;
            env.TonemapExposure = 0.92f;
            env.GlowHdrThreshold = 1.25f;
            float dryDensity = MathF.Min(0.0052f, 0.42f / MathF.Max(420.0f, _radialHollowConfig.InnerRadius));
            if (snap.PlayerBody.IsInWater)
            {
                if (!_radialUnderwaterFogActive || MathF.Abs(env.FogDensity - 0.022f) > 1e-4f)
                {
                    _radialSavedDryFogDensity = dryDensity;
                    _radialSavedDryFogColor = env.FogLightColor;
                }
                _radialUnderwaterFogActive = true;
                env.FogDensity = 0.022f;
                env.FogLightColor = new GColor(0.06f, 0.26f, 0.38f);
            }
            else
            {
                if (_radialUnderwaterFogActive)
                {
                    env.FogLightColor = _radialSavedDryFogColor;
                    _radialUnderwaterFogActive = false;
                }
                env.FogDensity = dryDensity;
            }
        }

        if (snap.LastTick != _radialLastRenderedTick)
        {
            _radialLastRenderedTick = snap.LastTick;
            UpdateRadialFluidMultiMesh(snap.PlayerBody.Position);
        }

        RenderRadialPlanetoidsAndMount();
    }

    private string FormatRadialHollowCompassText(in RadialHollowSnapshotState snap)
    {
        var sunClass = (RadialSurfaceClassification)snap.Summary.PlayerSunClassification;
        float nearestPlanetDist = float.MaxValue;
        int nearestPlanetIdx = -1;
        for (int i = 0; i < _radialPlanetoidField.Count; i++)
        {
            float d = SVector3.Distance(snap.PlayerBody.Position, _radialPlanetoidField.GetEntry(i).Center);
            if (d < nearestPlanetDist)
            {
                nearestPlanetDist = d;
                nearestPlanetIdx = i;
            }
        }

        string planetInfo = nearestPlanetIdx >= 0 ? $" | 🪐 P{nearestPlanetIdx}: {nearestPlanetDist:F0}m" : "";
        string mountInfo = _radialFlyingMountSnapshot.IsRidden ? " | 🐉 Flying" : "";
        string swimInfo = snap.PlayerBody.IsInWater ? " | 🏊 Swimming" : "";
        SVector3 p = snap.PlayerBody.Position;
        float px = MathF.Abs(p.X) < 0.5f ? 0f : p.X;
        float py = MathF.Abs(p.Y) < 0.5f ? 0f : p.Y;
        float pz = MathF.Abs(p.Z) < 0.5f ? 0f : p.Z;
        return
            $"🌍 Hollow Earth | Pos ({px:F0},{py:F0},{pz:F0}) | " +
            $"Sun={snap.PlayerSun.SunDot:F2} ({sunClass}) | 🦎 {snap.Summary.AliveGrazers}G/{snap.Summary.AlivePredators}P | 💧 {snap.Summary.TotalWaterVolume}L{planetInfo}{mountInfo}{swimInfo} | [F4] Scenarios | [R] Mount | [F] Ride";
    }

    private void UpdateRadialEcologyMultiMeshes(int entityCount)
    {
        if (_radialGrazerMultiMesh == null || _radialPredatorMultiMesh == null) return;

        float timeSec = (float)(Time.GetTicksMsec() % 1_000_000UL) * 0.001f;
        int grazerVis = 0;
        int titanVis = 0;
        int predatorVis = 0;
        int wyrmVis = 0;
        int stalkerVis = 0;

        for (int i = 0; i < entityCount; i++)
        {
            ref readonly HollowEarthEntityState e = ref _radialEntitiesSnapshot[i];
            if (e.Alive == 0) continue;

            GVector3 up = new(e.Body.Up.X, e.Body.Up.Y, e.Body.Up.Z);
            GVector3 fwd = new(e.Body.Forward.X, e.Body.Forward.Y, e.Body.Forward.Z);
            if (up.LengthSquared() < 1e-6f) up = GVector3.Up;
            up = up.Normalized();
            fwd = (fwd - up * fwd.Dot(up));
            if (fwd.LengthSquared() < 1e-6f) fwd = GVector3.Forward;
            fwd = fwd.Normalized();
            GVector3 right = fwd.Cross(up).Normalized();
            fwd = up.Cross(right).Normalized();

            SVector3 tangVel = e.Body.Velocity - (e.Body.Up * SVector3.Dot(e.Body.Velocity, e.Body.Up));
            float speedNorm = Math.Clamp(tangVel.Length() / 6.0f, 0.0f, 1.0f);
            float phaseOffset = e.Id * 1.618034f;
            float cadence = 3.2f + (speedNorm * 7.5f);
            float gaitPhase = (timeSec * cadence) + phaseOffset;

            bool isSerpent = e.Role == HollowEarthEntityRole.AbyssalManaWyrm;
            float bob = isSerpent
                ? MathF.Sin(gaitPhase) * (0.04f + 0.05f * speedNorm)
                : MathF.Abs(MathF.Sin(gaitPhase)) * (0.02f + 0.065f * speedNorm);
            float roll = MathF.Sin(gaitPhase) * (0.02f + 0.065f * speedNorm);
            float pitch = (e.IsGrazing != 0 ? -0.15f : (0.06f * speedNorm)) + (MathF.Cos(gaitPhase * 2.0f) * 0.03f * speedNorm);

            float roleScale = e.Role switch
            {
                HollowEarthEntityRole.ManaTitanGrazer => 1.45f,
                HollowEarthEntityRole.AbyssalManaWyrm => 1.65f,
                HollowEarthEntityRole.LuminousStalker => 1.15f,
                _ => 0.80f
            };
            Basis gaitRot = new Basis(GVector3.Right, pitch) * new Basis(GVector3.Forward, roll);
            Basis basis = new Basis(right, up, -fwd) * gaitRot * Basis.FromScale(new GVector3(roleScale, roleScale, roleScale));
            GVector3 pos = new GVector3(e.Body.Position.X, e.Body.Position.Y, e.Body.Position.Z) + (up * (bob * roleScale));
            var xf = new Transform3D(basis, pos);
            var custom = new GColor(gaitPhase, speedNorm, e.IsGrazing != 0 ? 1.0f : 0.0f, isSerpent ? 1.0f : 0.0f);

            if (e.Role == HollowEarthEntityRole.ManaGrazer && grazerVis < _radialGrazerMultiMesh.InstanceCount) { _radialGrazerMultiMesh.SetInstanceTransform(grazerVis, xf); _radialGrazerMultiMesh.SetInstanceCustomData(grazerVis, custom); _radialGrazerMultiMesh.SetInstanceColor(grazerVis++, e.IsGrazing != 0 ? new GColor(0.32f, 0.96f, 0.72f) : new GColor(0.24f, 0.80f, 0.94f)); }
            else if (e.Role == HollowEarthEntityRole.ManaTitanGrazer && _radialTitanGrazerMultiMesh != null && titanVis < _radialTitanGrazerMultiMesh.InstanceCount) { _radialTitanGrazerMultiMesh.SetInstanceTransform(titanVis, xf); _radialTitanGrazerMultiMesh.SetInstanceCustomData(titanVis, custom); _radialTitanGrazerMultiMesh.SetInstanceColor(titanVis++, new GColor(0.18f, 1.0f, 0.85f)); }
            else if (e.Role == HollowEarthEntityRole.Predator && predatorVis < _radialPredatorMultiMesh.InstanceCount) { _radialPredatorMultiMesh.SetInstanceTransform(predatorVis, xf); _radialPredatorMultiMesh.SetInstanceCustomData(predatorVis, custom); _radialPredatorMultiMesh.SetInstanceColor(predatorVis++, new GColor(0.95f, 0.30f, 0.25f)); }
            else if (e.Role == HollowEarthEntityRole.AbyssalManaWyrm && _radialWyrmMultiMesh != null && wyrmVis < _radialWyrmMultiMesh.InstanceCount) { _radialWyrmMultiMesh.SetInstanceTransform(wyrmVis, xf); _radialWyrmMultiMesh.SetInstanceCustomData(wyrmVis, custom); _radialWyrmMultiMesh.SetInstanceColor(wyrmVis++, new GColor(0.78f, 0.22f, 0.98f)); }
            else if (e.Role == HollowEarthEntityRole.LuminousStalker && _radialStalkerMultiMesh != null && stalkerVis < _radialStalkerMultiMesh.InstanceCount) { _radialStalkerMultiMesh.SetInstanceTransform(stalkerVis, xf); _radialStalkerMultiMesh.SetInstanceCustomData(stalkerVis, custom); _radialStalkerMultiMesh.SetInstanceColor(stalkerVis++, new GColor(1.0f, 0.55f, 0.18f)); }
        }

        _radialGrazerMultiMesh.VisibleInstanceCount = grazerVis;
        if (_radialTitanGrazerMultiMesh != null) _radialTitanGrazerMultiMesh.VisibleInstanceCount = titanVis;
        _radialPredatorMultiMesh.VisibleInstanceCount = predatorVis;
        if (_radialWyrmMultiMesh != null) _radialWyrmMultiMesh.VisibleInstanceCount = wyrmVis;
        if (_radialStalkerMultiMesh != null) _radialStalkerMultiMesh.VisibleInstanceCount = stalkerVis;
    }

    private void UpdateRadialFluidMultiMesh(SVector3 playerPos)
    {
        if (_radialFluidMultiMesh == null) return;

        int cap = Math.Min(RadialMaxFluidRenderInstances, _radialFluidMultiMesh.InstanceCount);
        int totalCells = _radialFluidCellsScratch.Count;
        int selCount = 0;
        const float nearDistSq = 24.0f * 24.0f;
        const float maxDistSq = 56.0f * 56.0f;

        for (int i = 0; i < totalCells && selCount < cap; i++)
        {
            RadialFluidRenderCell c = _radialFluidCellsScratch[i];
            float dx = (c.X + 0.5f) - playerPos.X;
            float dy = (c.Y + 0.5f) - playerPos.Y;
            float dz = (c.Z + 0.5f) - playerPos.Z;
            if ((dx * dx) + (dy * dy) + (dz * dz) <= nearDistSq)
            {
                _radialFluidSelectedIndices[selCount++] = i;
            }
        }
        for (int i = 0; i < totalCells && selCount < cap; i++)
        {
            RadialFluidRenderCell c = _radialFluidCellsScratch[i];
            float dx = (c.X + 0.5f) - playerPos.X;
            float dy = (c.Y + 0.5f) - playerPos.Y;
            float dz = (c.Z + 0.5f) - playerPos.Z;
            float d2 = (dx * dx) + (dy * dy) + (dz * dz);
            if (d2 > nearDistSq && d2 <= maxDistSq)
            {
                _radialFluidSelectedIndices[selCount++] = i;
            }
        }

        ulong hash = 14695981039346656037UL;
        for (int i = 0; i < selCount; i++)
        {
            RadialFluidRenderCell c = _radialFluidCellsScratch[_radialFluidSelectedIndices[i]];
            hash = (hash ^ (uint)c.X) * 1099511628211UL;
            hash = (hash ^ (uint)c.Y) * 1099511628211UL;
            hash = (hash ^ (uint)c.Z) * 1099511628211UL;
            hash = (hash ^ c.Depth) * 1099511628211UL;
        }

        if (selCount == _radialLastFluidRenderCount && hash == _radialLastFluidRenderHash)
        {
            return;
        }
        _radialLastFluidRenderCount = selCount;
        _radialLastFluidRenderHash = hash;

        SVector3 center = _radialHollowConfig.SphereCenter;
        for (int i = 0; i < selCount; i++)
        {
            RadialFluidRenderCell c = _radialFluidCellsScratch[_radialFluidSelectedIndices[i]];
            float fill = Math.Clamp(c.Depth / 7.0f, 0.2f, 1.0f);
            GVector3 pos = new(c.X + 0.5f, c.Y + 0.5f, c.Z + 0.5f);

            // Orient water meniscus tangent to local radial gravity (up = -gDir toward Dragon Sun)
            GVector3 gDir = new(pos.X - center.X, pos.Y - center.Y, pos.Z - center.Z);
            GVector3 up = gDir.LengthSquared() > 1e-6f ? (-gDir).Normalized() : GVector3.Up;
            GVector3 refFwd = MathF.Abs(up.Y) < 0.9f ? GVector3.Forward : GVector3.Right;
            GVector3 right = refFwd.Cross(up).Normalized();
            GVector3 fwd = right.Cross(up).Normalized();
            Basis basis = new Basis(right, up, fwd) * Basis.FromScale(new GVector3(1.05f, 0.95f * fill, 1.05f));
            _radialFluidMultiMesh.SetInstanceTransform(i, new Transform3D(basis, pos));
        }
        _radialFluidMultiMesh.VisibleInstanceCount = selCount;
    }

    private void EnsureRadialHollowVisualNodes()
    {
        if (_radialHollowRoot == null || !IsInstanceValid(_radialHollowRoot))
        {
            _radialHollowRoot = new Node3D { Name = "RadialHollowEarthRoot" };
            AddChild(_radialHollowRoot);
        }

        _radialTerrainMaterial ??= CreateRadialTerrainShaderMaterial(in _radialHollowConfig);
        _radialTerrainMaterial.SetShaderParameter("u_snow_start_h", MathF.Max(48.0f, _radialHollowConfig.ReliefAmplitude * 0.88f));

        if (_radialDragonSunLight == null || !IsInstanceValid(_radialDragonSunLight))
        {
            SVector3 c = _radialHollowConfig.SphereCenter;
            _radialDragonSunLight = new OmniLight3D { Name = "RadialDragonSunLight", Position = new GVector3(c.X, c.Y, c.Z), OmniRange = MathF.Max(140.0f, _radialHollowConfig.InnerRadius * 2.2f), OmniAttenuation = _radialHollowConfig.InnerRadius > 160.0f ? 0.16f : 0.45f, LightColor = new GColor(1.0f, 0.90f, 0.68f), LightEnergy = 0.82f, ShadowEnabled = false };
            _radialHollowRoot.AddChild(_radialDragonSunLight);
        }

        if (_radialSolarFillLight == null || !IsInstanceValid(_radialSolarFillLight))
        {
            SVector3 c = _radialHollowConfig.SphereCenter;
            _radialSolarFillLight = new DirectionalLight3D { Name = "RadialDragonSolarFillLight", Position = new GVector3(c.X, c.Y, c.Z), LightColor = new GColor(1.0f, 0.90f, 0.72f), LightEnergy = 0.14f, ShadowEnabled = false };
            _radialHollowRoot.AddChild(_radialSolarFillLight);
        }

        if (_radialCavernBounceLight == null || !IsInstanceValid(_radialCavernBounceLight))
        {
            SVector3 c = _radialHollowConfig.SphereCenter;
            _radialCavernBounceLight = new DirectionalLight3D { Name = "RadialCavernBounceLight", Position = new GVector3(c.X, c.Y, c.Z), LightColor = new GColor(0.26f, 0.58f, 0.52f), LightEnergy = 0.16f, ShadowEnabled = false };
            _radialHollowRoot.AddChild(_radialCavernBounceLight);
        }

        if (_radialFarShellMesh == null || !IsInstanceValid(_radialFarShellMesh))
        {
            SVector3 c = _radialHollowConfig.SphereCenter;
            _radialFarShellMaterial = CreateRadialFarShellShaderMaterial(in _radialHollowConfig);
            int farFaceSegs = _isRadial20KmScale ? 144 : 128;
            _radialFarShellMesh = new MeshInstance3D
            {
                Name = "RadialHollowInnerCavernShell",
                Position = new GVector3(c.X, c.Y, c.Z),
                Mesh = BuildProceduralRadialInnerCavernShellCwMesh(in _radialHollowConfig, faceSegs: farFaceSegs),
                MaterialOverride = _radialFarShellMaterial,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            };
            _radialHollowRoot.AddChild(_radialFarShellMesh);
        }

        EnsureRadialDragonSunNodes();

        if (_radialGrazerMultiMeshInst == null || !IsInstanceValid(_radialGrazerMultiMeshInst)) (_radialGrazerMultiMesh, _radialGrazerMultiMeshInst) = CreateRadialCreatureMultiMesh("RadialHollowGrazers", CreatureSpeciesId.CyanLizard);
        if (_radialTitanGrazerMultiMeshInst == null || !IsInstanceValid(_radialTitanGrazerMultiMeshInst)) (_radialTitanGrazerMultiMesh, _radialTitanGrazerMultiMeshInst) = CreateRadialCreatureMultiMesh("RadialHollowTitanGrazers", CreatureSpeciesId.ForgottenBeastQuadruped);
        if (_radialPredatorMultiMeshInst == null || !IsInstanceValid(_radialPredatorMultiMeshInst)) (_radialPredatorMultiMesh, _radialPredatorMultiMeshInst) = CreateRadialCreatureMultiMesh("RadialHollowPredators", CreatureSpeciesId.RedLizardApex);
        if (_radialWyrmMultiMeshInst == null || !IsInstanceValid(_radialWyrmMultiMeshInst)) (_radialWyrmMultiMesh, _radialWyrmMultiMeshInst) = CreateRadialCreatureMultiMesh("RadialHollowAbyssalWyrms", CreatureSpeciesId.ForgottenBeastSerpent);
        if (_radialStalkerMultiMeshInst == null || !IsInstanceValid(_radialStalkerMultiMeshInst)) (_radialStalkerMultiMesh, _radialStalkerMultiMeshInst) = CreateRadialCreatureMultiMesh("RadialHollowLuminousStalkers", CreatureSpeciesId.SubterraneanTroglodyte);

        if (_radialFluidMultiMeshInst == null || !IsInstanceValid(_radialFluidMultiMeshInst))
        {
            ArrayMesh fluidMeniscus = BuildProceduralRadialFluidMeniscusCwMesh();
            ShaderMaterial fluidMat = CreateRadialFluidShaderMaterial(in _radialHollowConfig);
            _radialFluidMultiMesh = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, InstanceCount = RadialMaxFluidRenderInstances, VisibleInstanceCount = 0, Mesh = fluidMeniscus };
            _radialFluidMultiMeshInst = new MultiMeshInstance3D { Name = "RadialHollowFluids", Multimesh = _radialFluidMultiMesh, MaterialOverride = fluidMat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
            _radialHollowRoot.AddChild(_radialFluidMultiMeshInst);
        }

        EnsureRadialTreesInitializedUnsafe();
        EnsureRadialWaterfallsInitializedUnsafe();
    }

    private static SVector3 ComputeRadialShellSpawnPosition(in HollowSphereConfig config, SVector3 rawDir)
    {
        SVector3 dir = rawDir.LengthSquared() > 1e-6f ? SVector3.Normalize(rawDir) : -SVector3.UnitY;
        float innerR = HollowSphereGenerator.EvaluateLocalInnerRadius(in config, dir);
        SVector3 up = -dir;
        SVector3 spawnPos = config.SphereCenter + (dir * MathF.Max(2.0f, innerR));
        for (int step = 0; step < 16; step++)
        {
            if (HollowSphereGenerator.EvaluateSdf(spawnPos, in config) >= 0.0f &&
                HollowSphereGenerator.EvaluateSdf(spawnPos + (up * 2.0f), in config) >= 0.35f)
            {
                break;
            }
            spawnPos += up * 0.5f;
        }
        for (int snapIter = 0; snapIter < 8; snapIter++)
        {
            float sdf = HollowSphereGenerator.EvaluateSdf(spawnPos, in config);
            float delta = Math.Clamp(0.05f - sdf, -2.0f, 2.0f);
            if (MathF.Abs(delta) < 1e-4f) break;
            spawnPos += up * delta;
        }
        return spawnPos;
    }

    private (MultiMesh Mesh, MultiMeshInstance3D Instance) CreateRadialCreatureMultiMesh(string nodeName, CreatureSpeciesId species)
    {
        ArrayMesh mesh = VoxelToolMeshBuilder.BuildMesh(CreatureMicroVoxelSculptor.BuildCreatureModel(species));
        var mat = new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = """
                    shader_type spatial;
                    render_mode blend_mix, depth_draw_opaque, cull_back, diffuse_burley, specular_schlick_ggx;
                    void vertex() {
                        float phase = INSTANCE_CUSTOM.r, move_amp = INSTANCE_CUSTOM.g, grazing = INSTANCE_CUSTOM.b, is_serpent = INSTANCE_CUSTOM.a;
                        if (is_serpent > 0.5) {
                            VERTEX.x += sin(phase * 1.4 - VERTEX.z * 3.4) * 0.22 * (0.35 + move_amp);
                            VERTEX.y += cos(phase * 1.4 - VERTEX.z * 2.6) * 0.06 * (0.35 + move_amp);
                        } else {
                            float limb_w = (1.0 - smoothstep(0.08, 0.22, VERTEX.y)) * smoothstep(0.06, 0.14, abs(VERTEX.x));
                            float diag = (VERTEX.x >= 0.0 ? 1.0 : -1.0) * (VERTEX.z >= 0.0 ? 1.0 : -1.0);
                            VERTEX.z += sin(phase + diag * 1.5707963) * 0.085 * (0.15 + move_amp) * limb_w;
                            VERTEX.y += max(0.0, cos(phase + diag * 1.5707963)) * 0.055 * (0.15 + move_amp) * limb_w;
                            VERTEX.x += sin(phase * 1.2 + VERTEX.z * 3.2) * 0.075 * (0.25 + move_amp) * smoothstep(-0.15, -0.55, VERTEX.z);
                            VERTEX.y -= grazing * 0.08 * smoothstep(0.15, 0.40, VERTEX.z);
                            VERTEX.y += sin(TIME * 2.6 + phase * 0.25) * 0.012 * (1.0 - limb_w);
                        }
                    }
                    void fragment() { ALBEDO = COLOR.rgb; ROUGHNESS = 0.52; METALLIC = 0.12; SPECULAR = 0.45; }
                    """
            }
        };
        var mm = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = true, UseCustomData = true, InstanceCount = 32, VisibleInstanceCount = 0, Mesh = mesh };
        var inst = new MultiMeshInstance3D { Name = nodeName, Multimesh = mm, MaterialOverride = mat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
        _radialHollowRoot!.AddChild(inst);
        return (mm, inst);
    }

    private void UploadRadialChunkMesh(ChunkCoord coord, ChunkMeshData chunkMesh)
    {
        if (_radialHollowRoot == null || !IsInstanceValid(_radialHollowRoot)) return;

        bool isEmpty = chunkMesh.VertexCount <= 0 || chunkMesh.IndexCount <= 0;
        if (!_radialChunkRids.TryGetValue(coord, out var entry) || !IsInstanceValid(entry.Instance))
        {
            if (isEmpty) return;

            var inst = new MeshInstance3D
            {
                Name = $"RadialHollowChunk_{coord.X}_{coord.Y}_{coord.Z}",
                Position = new GVector3(
                    coord.X * VoxelChunk.SizeX,
                    coord.Y * VoxelChunk.SizeY,
                    coord.Z * VoxelChunk.SizeZ),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            };
            _radialHollowRoot.AddChild(inst);
            entry = (inst, RenderingServer.MeshCreate());
            _radialChunkRids[coord] = entry;
        }

        if (isEmpty)
        {
            if (entry.MeshRid.IsValid) RenderingServer.MeshClear(entry.MeshRid);
            RenderingServer.InstanceSetBase(entry.Instance.GetInstance(), default);
            return;
        }

        RenderingServer.MeshClear(entry.MeshRid);
        _radialMeshArrays[(int)Mesh.ArrayType.Vertex] = Variant.CreateFrom(CastSpan<SVector3, GVector3>(chunkMesh.VerticesSpan));
        _radialMeshArrays[(int)Mesh.ArrayType.Normal] = Variant.CreateFrom(CastSpan<SVector3, GVector3>(chunkMesh.NormalsSpan));
        _radialMeshArrays[(int)Mesh.ArrayType.Color] = Variant.CreateFrom(CastSpan<SVector4, GColor>(chunkMesh.ColorsSpan));
        _radialMeshArrays[(int)Mesh.ArrayType.TexUV] = Variant.CreateFrom(CastSpan<SVector2, GVector2>(chunkMesh.UVsSpan));
        _radialMeshArrays[(int)Mesh.ArrayType.TexUV2] = Variant.CreateFrom(CastSpan<SVector2, GVector2>(chunkMesh.UV2sSpan));
        _radialMeshArrays[(int)Mesh.ArrayType.Index] = Variant.CreateFrom(CastSpan<int, int>(chunkMesh.IndicesSpan));

        RenderingServer.MeshAddSurfaceFromArrays(entry.MeshRid, RenderingServer.PrimitiveType.Triangles, _radialMeshArrays);
        ClearProvingArraySlots(_radialMeshArrays);

        RenderingServer.InstanceSetBase(entry.Instance.GetInstance(), entry.MeshRid);
        entry.Instance.MaterialOverride = _radialTerrainMaterial;
    }
}
