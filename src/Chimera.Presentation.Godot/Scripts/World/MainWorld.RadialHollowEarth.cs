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

    private const int RadialInitialStreamChunkRadius = 4;
    private const int RadialActiveStreamChunkRadius = 5;
    private const int RadialMaxStreamCarvesPerTick = 24;
    private const int RadialUnloadChunkDistance = 9;
    private const int RadialMaxChunkCountBeforePrune = 1400;
    private const float RadialFarShellHoleRadiusMeters = 44.0f;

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
    private readonly List<RadialFluidRenderCell> _radialFluidCellsScratch = new(256);
    private readonly List<RadialFluidRenderCell> _radialFluidSnapshot = new(256);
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
    private StandardMaterial3D? _radialTerrainMaterial;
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

    // Automated proof capture state (--capture-radial-hollow-earth-proof)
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
            _radialHollowConfig = HollowSphereConfig.CreateFullScale(
                seed: seed,
                sphereCenter: SVector3.Zero);
            _radialPlanetoidField = FloatingPlanetoidField.CreateDefaultHollowEarthCluster(seed);

            int pSpawnIdx = (_radialSpawnPlanetoidIndex >= 0 && _radialSpawnPlanetoidIndex < _radialPlanetoidField.Count)
                ? _radialSpawnPlanetoidIndex
                : -1;
            _radialHollowLoop = HollowEarthSimulationLoop.CreateWithPlanetoidsAndSpawn(
                seed: seed,
                spawnPlanetoidIndex: pSpawnIdx,
                maxEntities: 32);
            _radialHollowLoop.UseSmoothSdf = _initialMesherSmooth;
            _radialHollowLoop.SpawnDefaultEcology(grazersPerHemisphere: 2, predatorsPerHemisphere: 1);

            _radialLoadedChunks.Clear();
            _radialUnloadedForRender.Clear();
            _radialLastStreamCenterChunk = new ChunkCoord(int.MaxValue, int.MaxValue, int.MaxValue);
            _radialStreamRingComplete = false;

            StreamRadialChunksAroundUnsafe(_radialHollowLoop.PlayerBody.Position, RadialInitialStreamChunkRadius, maxCarves: int.MaxValue);

            SeedRadialHollowEarthSprings(in _radialHollowConfig, _radialHollowLoop.FluidSimulator);
            EnsureRadialInitialMeshesUnsafe();

            _radialHollowInitialized = true;
            CopyRadialSnapshotUnsafe(0UL);
        }

        ApplyRadialHollowEarthOverworldIsolation();

        if (_cameraController != null)
        {
            _cameraController.Mode = CameraMode.HeroFirstPerson;
            _cameraController.SetRadialFrameActive(true);
            _cameraController.ApplyAuthoritativeRadialBody(in _radialHollowSnapshot.PlayerBody, 0UL);
            _cameraController.SetHeroOrientation(yawRad: 0.0f, pitchRad: 0.48f);
            if (_cameraController.Camera != null)
            {
                _cameraController.Camera.Fov = 86.0f;
                _cameraController.Camera.Far = MathF.Max(_cameraController.Camera.Far, 1200.0f);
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
        HideOverworldNode(_cavernSporeParticles); HideOverworldNode(_apexEcologyPresenter); HideOverworldNode(_heroCavernLanternLight); HideOverworldNode(_graduatedProvingRoot);
        if (_beaconManager != null) _beaconManager.BeaconsVisible = false;
        if (_weatherParticles != null) _weatherParticles.Emitting = false;
        if (_isRadialHollowEarthMode) HideOverworldNode(_overworldHollowPortalRoot);
        HideOverworldNode(_graduatedStudioRoot); HideOverworldNode(_graduatedUnifiedRoot); HideOverworldNode(_graduatedThermalNecroRoot);
        HideOverworldNode(_manaBossWorldRoot); HideOverworldNode(_spiritBeastManaConduitMesh); HideOverworldNode(_spiritBeastManaLight);
        HideOverworldNode(_abyssStrataRoot); HideOverworldNode(_campfireHearthMesh); HideOverworldNode(_campfireFlameMesh); HideOverworldNode(_campfireLight);
        HideOverworldNode(_hollowDimRoot); HideOverworldNode(_cd5To10Root); HideOverworldNode(_coopAirshipRoot); HideOverworldNode(_orbitalBeaconRoot);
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
        if (_abyssalSonarRoot != null && IsInstanceValid(_abyssalSonarRoot))
        {
            // RenderAbyssalSonar() runs later in _Process and flips Visible back on when Y < SeaLevelY.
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
        ApplyRadialHollowEarthAtmosphere();
    }

    private void ApplyRadialHollowEarthAtmosphere()
    {
        if (_worldEnvironment?.Environment == null) return;
        var env = _worldEnvironment.Environment;
        env.BackgroundMode = global::Godot.Environment.BGMode.Color;
        env.BackgroundColor = new GColor(0.05f, 0.14f, 0.22f, 1.0f);
        env.AmbientLightSource = global::Godot.Environment.AmbientSource.Color;
        env.AmbientLightColor = new GColor(0.24f, 0.44f, 0.50f, 1.0f);
        env.AmbientLightEnergy = 0.34f;
        env.AmbientLightSkyContribution = 0.0f;
        env.FogEnabled = true;
        env.FogLightColor = new GColor(0.09f, 0.24f, 0.36f, 1.0f);
        env.FogDensity = _radialHollowConfig.InnerRadius > 160.0f ? 0.0052f : 0.0080f;
        env.FogSkyAffect = 0.50f;
        env.GlowEnabled = true;
        env.GlowIntensity = 0.35f;
        env.GlowBloom = 0.14f;
        env.GlowHdrThreshold = 1.15f;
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
                PruneFarRadialChunksUnsafe(_radialHollowLoop.PlayerBody.Position, maxPrune: int.MaxValue);
                StreamRadialChunksAroundUnsafe(_radialHollowLoop.PlayerBody.Position, RadialInitialStreamChunkRadius, maxCarves: int.MaxValue);
                _radialHollowMeshDirty = true;
            }
            else if (pendingSpawn.HasValue)
            {
                SVector3 dir = pendingSpawn.Value.LengthSquared() > 1e-6f ? SVector3.Normalize(pendingSpawn.Value) : -SVector3.UnitY;
                float innerR = HollowSphereGenerator.EvaluateLocalInnerRadius(in _radialHollowConfig, dir);
                SVector3 shellPos = _radialHollowConfig.SphereCenter + (dir * MathF.Max(2.0f, innerR));
                var hBody = new RadialBodyState(shellPos, _radialHollowConfig.SphereCenter, gravitySign: 1.0f);
                hBody.Flags |= RadialCollisionFlags.Grounded;
                _radialHollowLoop.SetPlayerBody(in hBody);
                _radialStreamRingComplete = false;
                PruneFarRadialChunksUnsafe(_radialHollowLoop.PlayerBody.Position, maxPrune: int.MaxValue);
                StreamRadialChunksAroundUnsafe(_radialHollowLoop.PlayerBody.Position, RadialInitialStreamChunkRadius, maxCarves: int.MaxValue);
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

            int newlyCarved = StreamRadialChunksAroundUnsafe(
                _radialHollowLoop.PlayerBody.Position,
                RadialActiveStreamChunkRadius,
                maxCarves: RadialMaxStreamCarvesPerTick);

            if (_radialHollowLoop.World.ChunkCount > RadialMaxChunkCountBeforePrune ||
                _radialLoadedChunks.Count > 512)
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
        _radialFluidSnapshot.Clear();
        if (_radialHollowLoop == null) return;
        var sim = _radialHollowLoop.FluidSimulator;
        int minX = sim.OriginX;
        int minY = sim.OriginY;
        int minZ = sim.OriginZ;
        for (int z = 0; z < sim.SizeZ; z++)
        {
            int wz = minZ + z;
            for (int y = 0; y < sim.SizeY; y++)
            {
                int wy = minY + y;
                for (int x = 0; x < sim.SizeX; x++)
                {
                    int wx = minX + x;
                    var cell = sim.GetCell(wx, wy, wz);
                    if (!cell.IsSolid && cell.WaterDepth > 0)
                    {
                        _radialFluidSnapshot.Add(new RadialFluidRenderCell(wx, wy, wz, cell.WaterDepth));
                        if (_radialFluidSnapshot.Count >= 512) return;
                    }
                }
            }
        }

        if (_radialHollowLoop.World.StreamsChunks && _radialFluidSnapshot.Count < 512)
        {
            SVector3 playerPos = _radialHollowLoop.PlayerBody.Position;
            int px = (int)MathF.Floor(playerPos.X);
            int py = (int)MathF.Floor(playerPos.Y);
            int pz = (int)MathF.Floor(playerPos.Z);
            const int fluidSampleRadius = 10;

            for (int dz = -fluidSampleRadius; dz <= fluidSampleRadius; dz++)
            {
                int wz = pz + dz;
                for (int dy = -fluidSampleRadius; dy <= fluidSampleRadius; dy++)
                {
                    int wy = py + dy;
                    for (int dx = -fluidSampleRadius; dx <= fluidSampleRadius; dx++)
                    {
                        int wx = px + dx;
                        if (sim.InBounds(wx, wy, wz)) continue;
                        Chimera.Core.Voxels.Voxel v = _radialHollowLoop.World.GetVoxel(wx, wy, wz);
                        if (v.IsFluid && v.FluidVolume > 0)
                        {
                            _radialFluidSnapshot.Add(new RadialFluidRenderCell(wx, wy, wz, v.FluidDepth1To7));
                            if (_radialFluidSnapshot.Count >= 512) return;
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
            float baseEnergy = _radialHollowConfig.InnerRadius > 160.0f ? 3.4f : 2.6f;
            _radialDragonSunLight.LightEnergy = baseEnergy + (pulse * 0.45f);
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
                    _radialCavernBounceLight.LightEnergy = 0.48f + (pulse * 0.06f);
                }
            }
            _radialSolarFillLight.LightEnergy = (_radialHollowConfig.InnerRadius > 160.0f ? 0.62f : 0.48f) + (pulse * 0.10f);
        }

        if (_radialFarShellMaterial != null)
        {
            _radialFarShellMaterial.SetShaderParameter(
                "u_player_pos",
                new GVector3(snap.PlayerBody.Position.X, snap.PlayerBody.Position.Y, snap.PlayerBody.Position.Z));
        }

        if (_radialDragonSunCoreMesh != null && IsInstanceValid(_radialDragonSunCoreMesh))
        {
            float s = 1.0f + (snap.PlayerSun.SolarPulse01 * 0.12f);
            _radialDragonSunCoreMesh.Scale = new GVector3(s, s, s);
        }
        if (_radialDragonSunCoronaMesh != null && IsInstanceValid(_radialDragonSunCoronaMesh))
        {
            float cs = 1.0f + (snap.PlayerSun.SolarPulse01 * 0.08f);
            _radialDragonSunCoronaMesh.Scale = new GVector3(cs, cs, cs);
        }

        if (snap.LastTick != _radialLastRenderedTick)
        {
            _radialLastRenderedTick = snap.LastTick;
            UpdateRadialEcologyMultiMeshes(snap.EntityCount);
            UpdateRadialFluidMultiMesh();
        }

        RenderRadialPlanetoidsAndMount();
        UpdateRadialHollowHudTelemetry(in snap);
    }

    private void UpdateRadialHollowHudTelemetry(in RadialHollowSnapshotState snap)
    {
        if (_landmarkCompassLabel != null && IsInstanceValid(_landmarkCompassLabel))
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
            _landmarkCompassLabel.Text =
                $"🌍 Hollow Earth | Pos ({snap.PlayerBody.Position.X:F0},{snap.PlayerBody.Position.Y:F0},{snap.PlayerBody.Position.Z:F0}) | " +
                $"Sun={snap.PlayerSun.SunDot:F2} ({sunClass}) | 🦎 {snap.Summary.AliveGrazers}G/{snap.Summary.AlivePredators}P | 💧 {snap.Summary.TotalWaterVolume}L{planetInfo}{mountInfo} | [F4] Scenarios | [R] Mount | [F] Ride";
        }
    }

    private void UpdateRadialEcologyMultiMeshes(int entityCount)
    {
        if (_radialGrazerMultiMesh == null || _radialPredatorMultiMesh == null) return;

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

            float roleScale = e.Role switch
            {
                HollowEarthEntityRole.ManaTitanGrazer => 1.45f,
                HollowEarthEntityRole.AbyssalManaWyrm => 1.65f,
                HollowEarthEntityRole.LuminousStalker => 1.15f,
                _ => 0.80f
            };
            Basis basis = new Basis(right, up, -fwd) * Basis.FromScale(new GVector3(roleScale, roleScale, roleScale));
            GVector3 pos = new(e.Body.Position.X, e.Body.Position.Y, e.Body.Position.Z);
            var xf = new Transform3D(basis, pos);

            if (e.Role == HollowEarthEntityRole.ManaGrazer && grazerVis < _radialGrazerMultiMesh.InstanceCount) { _radialGrazerMultiMesh.SetInstanceTransform(grazerVis, xf); _radialGrazerMultiMesh.SetInstanceColor(grazerVis++, e.IsGrazing != 0 ? new GColor(0.32f, 0.96f, 0.72f) : new GColor(0.24f, 0.80f, 0.94f)); }
            else if (e.Role == HollowEarthEntityRole.ManaTitanGrazer && _radialTitanGrazerMultiMesh != null && titanVis < _radialTitanGrazerMultiMesh.InstanceCount) { _radialTitanGrazerMultiMesh.SetInstanceTransform(titanVis, xf); _radialTitanGrazerMultiMesh.SetInstanceColor(titanVis++, new GColor(0.18f, 1.0f, 0.85f)); }
            else if (e.Role == HollowEarthEntityRole.Predator && predatorVis < _radialPredatorMultiMesh.InstanceCount) { _radialPredatorMultiMesh.SetInstanceTransform(predatorVis, xf); _radialPredatorMultiMesh.SetInstanceColor(predatorVis++, new GColor(0.95f, 0.30f, 0.25f)); }
            else if (e.Role == HollowEarthEntityRole.AbyssalManaWyrm && _radialWyrmMultiMesh != null && wyrmVis < _radialWyrmMultiMesh.InstanceCount) { _radialWyrmMultiMesh.SetInstanceTransform(wyrmVis, xf); _radialWyrmMultiMesh.SetInstanceColor(wyrmVis++, new GColor(0.78f, 0.22f, 0.98f)); }
            else if (e.Role == HollowEarthEntityRole.LuminousStalker && _radialStalkerMultiMesh != null && stalkerVis < _radialStalkerMultiMesh.InstanceCount) { _radialStalkerMultiMesh.SetInstanceTransform(stalkerVis, xf); _radialStalkerMultiMesh.SetInstanceColor(stalkerVis++, new GColor(1.0f, 0.55f, 0.18f)); }
        }

        _radialGrazerMultiMesh.VisibleInstanceCount = grazerVis;
        if (_radialTitanGrazerMultiMesh != null) _radialTitanGrazerMultiMesh.VisibleInstanceCount = titanVis;
        _radialPredatorMultiMesh.VisibleInstanceCount = predatorVis;
        if (_radialWyrmMultiMesh != null) _radialWyrmMultiMesh.VisibleInstanceCount = wyrmVis;
        if (_radialStalkerMultiMesh != null) _radialStalkerMultiMesh.VisibleInstanceCount = stalkerVis;
    }

    private void UpdateRadialFluidMultiMesh()
    {
        if (_radialFluidMultiMesh == null) return;
        int vis = Math.Min(_radialFluidCellsScratch.Count, _radialFluidMultiMesh.InstanceCount);
        SVector3 center = _radialHollowConfig.SphereCenter;
        for (int i = 0; i < vis; i++)
        {
            RadialFluidRenderCell c = _radialFluidCellsScratch[i];
            float fill = Math.Clamp(c.Depth / 7.0f, 0.2f, 1.0f);
            GVector3 pos = new(c.X + 0.5f, c.Y + 0.5f, c.Z + 0.5f);

            // Orient water meniscus tangent to local radial gravity (up = -gDir toward Dragon Sun)
            GVector3 gDir = new(pos.X - center.X, pos.Y - center.Y, pos.Z - center.Z);
            GVector3 up = gDir.LengthSquared() > 1e-6f ? (-gDir).Normalized() : GVector3.Up;
            GVector3 refFwd = MathF.Abs(up.Y) < 0.9f ? GVector3.Forward : GVector3.Right;
            GVector3 right = refFwd.Cross(up).Normalized();
            GVector3 fwd = up.Cross(right).Normalized();
            Basis basis = new Basis(right, up, fwd) * Basis.FromScale(new GVector3(1.05f, 0.95f * fill, 1.05f));
            _radialFluidMultiMesh.SetInstanceTransform(i, new Transform3D(basis, pos));
        }
        _radialFluidMultiMesh.VisibleInstanceCount = vis;
    }

    private void EnsureRadialHollowVisualNodes()
    {
        if (_radialHollowRoot == null || !IsInstanceValid(_radialHollowRoot))
        {
            _radialHollowRoot = new Node3D { Name = "RadialHollowEarthRoot" };
            AddChild(_radialHollowRoot);
        }

        if (_radialTerrainMaterial == null)
        {
            _radialTerrainMaterial = new StandardMaterial3D
            {
                VertexColorUseAsAlbedo = true,
                AlbedoColor = new GColor(0.68f, 0.84f, 0.72f, 1.0f),
                Roughness = 0.86f,
                Metallic = 0.0f,
                DiffuseMode = BaseMaterial3D.DiffuseModeEnum.Burley,
                SpecularMode = BaseMaterial3D.SpecularModeEnum.SchlickGgx,
                MetallicSpecular = 0.22f,
                CullMode = BaseMaterial3D.CullModeEnum.Back,
                DepthDrawMode = BaseMaterial3D.DepthDrawModeEnum.OpaqueOnly
            };
        }

        if (_radialDragonSunLight == null || !IsInstanceValid(_radialDragonSunLight))
        {
            SVector3 c = _radialHollowConfig.SphereCenter;
            _radialDragonSunLight = new OmniLight3D
            {
                Name = "RadialDragonSunLight",
                Position = new GVector3(c.X, c.Y, c.Z),
                OmniRange = MathF.Max(140.0f, _radialHollowConfig.InnerRadius * 2.2f),
                OmniAttenuation = _radialHollowConfig.InnerRadius > 160.0f ? 0.16f : 0.45f,
                LightColor = new GColor(1.0f, 0.90f, 0.68f),
                LightEnergy = _radialHollowConfig.InnerRadius > 160.0f ? 3.4f : 2.6f,
                ShadowEnabled = false
            };
            _radialHollowRoot.AddChild(_radialDragonSunLight);
        }

        if (_radialSolarFillLight == null || !IsInstanceValid(_radialSolarFillLight))
        {
            SVector3 c = _radialHollowConfig.SphereCenter;
            _radialSolarFillLight = new DirectionalLight3D { Name = "RadialDragonSolarFillLight", Position = new GVector3(c.X, c.Y, c.Z), LightColor = new GColor(1.0f, 0.90f, 0.72f), LightEnergy = _radialHollowConfig.InnerRadius > 160.0f ? 0.62f : 0.48f, ShadowEnabled = false };
            _radialHollowRoot.AddChild(_radialSolarFillLight);
        }

        if (_radialCavernBounceLight == null || !IsInstanceValid(_radialCavernBounceLight))
        {
            SVector3 c = _radialHollowConfig.SphereCenter;
            _radialCavernBounceLight = new DirectionalLight3D { Name = "RadialCavernBounceLight", Position = new GVector3(c.X, c.Y, c.Z), LightColor = new GColor(0.24f, 0.62f, 0.66f), LightEnergy = 0.48f, ShadowEnabled = false };
            _radialHollowRoot.AddChild(_radialCavernBounceLight);
        }

        if (_radialFarShellMesh == null || !IsInstanceValid(_radialFarShellMesh))
        {
            SVector3 c = _radialHollowConfig.SphereCenter;
            var farShader = new Shader
            {
                Code = """
                    shader_type spatial;
                    render_mode blend_mix, depth_draw_opaque, cull_back, diffuse_burley, specular_schlick_ggx;
                    uniform vec3 u_player_pos = vec3(0.0);
                    uniform float u_inner_hole_radius = 44.0;
                    varying vec3 v_world_pos;
                    varying vec3 v_local_pos;
                    varying vec3 v_world_normal;
                    float h3(vec3 p) { p = fract(p * vec3(0.1031, 0.1030, 0.0973)); p += dot(p, p.yxz + 33.33); return fract((p.x + p.y) * p.z); }
                    float n3(vec3 p) {
                        vec3 i = floor(p); vec3 f = fract(p); f = f * f * (3.0 - 2.0 * f);
                        return mix(
                            mix(mix(h3(i), h3(i + vec3(1,0,0)), f.x), mix(h3(i + vec3(0,1,0)), h3(i + vec3(1,1,0)), f.x), f.y),
                            mix(mix(h3(i + vec3(0,0,1)), h3(i + vec3(1,0,1)), f.x), mix(h3(i + vec3(0,1,1)), h3(i + vec3(1,1,1)), f.x), f.y), f.z);
                    }
                    void vertex() {
                        v_local_pos = VERTEX;
                        v_world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
                        v_world_normal = normalize((MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz);
                    }
                    void fragment() {
                        if (distance(v_world_pos, u_player_pos) < u_inner_hole_radius) discard;
                        vec3 radial_up = normalize(-v_local_pos);
                        float up_dot = clamp(dot(normalize(v_world_normal), radial_up), 0.0, 1.0);
                        float moss_mask = smoothstep(0.42, 0.78, up_dot);
                        float macro = n3(v_world_pos * 0.022);
                        float detail = n3(v_world_pos * 0.14);
                        vec3 moss = mix(vec3(0.03, 0.16, 0.14), vec3(0.08, 0.30, 0.20), smoothstep(0.25, 0.80, macro * 0.7 + detail * 0.3));
                        float strata = sin(length(v_local_pos) * 0.75 + macro * 5.0) * 0.5 + 0.5;
                        vec3 cliff = mix(vec3(0.05, 0.06, 0.09), vec3(0.14, 0.17, 0.21), strata * 0.65 + detail * 0.35);
                        vec3 terrain = mix(cliff, moss, moss_mask);
                        float crevice_mask = (1.0 - moss_mask) * smoothstep(0.55, 0.88, 1.0 - strata);
                        float vein_band = 1.0 - abs(n3(v_world_pos * 0.055 + vec3(macro * 1.2)) * 2.0 - 1.0);
                        float crevice_vein = pow(clamp(vein_band, 0.0, 1.0), 14.0) * crevice_mask;
                        float pulse = 0.80 + 0.20 * sin(TIME * 1.4 + macro * 6.2831);
                        vec3 bio_col = mix(vec3(0.05, 0.42, 0.52), vec3(0.10, 0.62, 0.48), detail);
                        ALBEDO = terrain * (0.84 + detail * 0.24);
                        EMISSION = clamp(bio_col * crevice_vein * pulse * 0.45, vec3(0.0), vec3(0.30));
                        ROUGHNESS = mix(0.90, 0.76, moss_mask);
                        METALLIC = 0.0;
                        SPECULAR = 0.22;
                    }
                    """
            };
            _radialFarShellMaterial = new ShaderMaterial { Shader = farShader };
            _radialFarShellMaterial.SetShaderParameter("u_inner_hole_radius", RadialFarShellHoleRadiusMeters);
            _radialFarShellMesh = new MeshInstance3D
            {
                Name = "RadialHollowInnerCavernShell",
                Position = new GVector3(c.X, c.Y, c.Z),
                Mesh = BuildProceduralRadialInnerCavernShellCwMesh(in _radialHollowConfig, faceSegs: 28),
                MaterialOverride = _radialFarShellMaterial,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            };
            _radialHollowRoot.AddChild(_radialFarShellMesh);
        }

        float sunMeshScale = _radialHollowConfig.InnerRadius > 160.0f
            ? Math.Clamp(_radialHollowConfig.InnerRadius / 42.0f, 1.0f, 12.0f)
            : 1.0f;

        if (_radialDragonSunCoreMesh == null || !IsInstanceValid(_radialDragonSunCoreMesh))
        {
            SVector3 c = _radialHollowConfig.SphereCenter;
            var sunMat = new ShaderMaterial
            {
                Shader = new Shader
                {
                    Code = """
                        shader_type spatial;
                        render_mode unshaded, depth_draw_opaque, cull_back, fog_disabled;
                        void fragment() {
                            float limb = pow(1.0 - clamp(dot(normalize(NORMAL), normalize(VIEW)), 0.0, 1.0), 2.2);
                            ALBEDO = mix(vec3(1.0, 0.96, 0.80) * 2.2, vec3(1.0, 0.62, 0.18) * 1.6, limb);
                        }
                        """
                }
            };
            _radialDragonSunCoreMesh = new MeshInstance3D
            {
                Name = "RadialDragonSunCore",
                Position = new GVector3(c.X, c.Y, c.Z),
                Mesh = BuildProceduralDragonEggCwMesh(1.65f * sunMeshScale, 1.65f * sunMeshScale, 24, 16),
                MaterialOverride = sunMat,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            };
            _radialHollowRoot.AddChild(_radialDragonSunCoreMesh);
        }

        if (_radialDragonSunCoronaMesh == null || !IsInstanceValid(_radialDragonSunCoronaMesh))
        {
            SVector3 c = _radialHollowConfig.SphereCenter;
            var coronaMat = new ShaderMaterial
            {
                Shader = new Shader
                {
                    Code = """
                        shader_type spatial;
                        render_mode blend_add, depth_draw_never, cull_back, unshaded, fog_disabled;
                        varying vec3 v_local_pos;
                        void vertex() { v_local_pos = VERTEX; }
                        void fragment() {
                            float ndv = clamp(dot(normalize(NORMAL), normalize(VIEW)), 0.0, 1.0);
                            vec3 d = normalize(v_local_pos);
                            float az = atan(d.z, d.x);
                            float el = asin(clamp(d.y, -1.0, 1.0));
                            float r1 = 0.5 + 0.5 * sin(az * 11.0 + TIME * 0.55 + sin(el * 5.0 - TIME * 0.35));
                            float r2 = 0.5 + 0.5 * cos(el * 13.0 - TIME * 0.42 + az * 3.0);
                            float rays = mix(0.55, 1.45, pow(r1 * 0.6 + r2 * 0.4, 1.6));
                            float halo = pow(ndv, 1.8) * 0.42 + pow(ndv, 4.2) * 0.90;
                            vec3 col = mix(vec3(1.0, 0.52, 0.12), vec3(1.0, 0.86, 0.42), pow(ndv, 2.0));
                            ALBEDO = col * halo * rays * 1.15;
                            ALPHA = clamp(halo * rays * 0.85, 0.0, 1.0);
                        }
                        """
                }
            };
            _radialDragonSunCoronaMesh = new MeshInstance3D
            {
                Name = "RadialDragonSunCorona",
                Position = new GVector3(c.X, c.Y, c.Z),
                Mesh = BuildProceduralDragonEggCwMesh(3.45f * sunMeshScale, 3.45f * sunMeshScale, 32, 20),
                MaterialOverride = coronaMat,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            };
            _radialHollowRoot.AddChild(_radialDragonSunCoronaMesh);
        }

        if (_radialGrazerMultiMeshInst == null || !IsInstanceValid(_radialGrazerMultiMeshInst)) (_radialGrazerMultiMesh, _radialGrazerMultiMeshInst) = CreateRadialCreatureMultiMesh("RadialHollowGrazers", CreatureSpeciesId.CyanLizard);
        if (_radialTitanGrazerMultiMeshInst == null || !IsInstanceValid(_radialTitanGrazerMultiMeshInst)) (_radialTitanGrazerMultiMesh, _radialTitanGrazerMultiMeshInst) = CreateRadialCreatureMultiMesh("RadialHollowTitanGrazers", CreatureSpeciesId.ForgottenBeastQuadruped);
        if (_radialPredatorMultiMeshInst == null || !IsInstanceValid(_radialPredatorMultiMeshInst)) (_radialPredatorMultiMesh, _radialPredatorMultiMeshInst) = CreateRadialCreatureMultiMesh("RadialHollowPredators", CreatureSpeciesId.RedLizardApex);
        if (_radialWyrmMultiMeshInst == null || !IsInstanceValid(_radialWyrmMultiMeshInst)) (_radialWyrmMultiMesh, _radialWyrmMultiMeshInst) = CreateRadialCreatureMultiMesh("RadialHollowAbyssalWyrms", CreatureSpeciesId.ForgottenBeastSerpent);
        if (_radialStalkerMultiMeshInst == null || !IsInstanceValid(_radialStalkerMultiMeshInst)) (_radialStalkerMultiMesh, _radialStalkerMultiMeshInst) = CreateRadialCreatureMultiMesh("RadialHollowLuminousStalkers", CreatureSpeciesId.SubterraneanTroglodyte);

        if (_radialFluidMultiMeshInst == null || !IsInstanceValid(_radialFluidMultiMeshInst))
        {
            ArrayMesh fluidMeniscus = BuildProceduralRadialFluidMeniscusCwMesh();
            var fluidMat = new StandardMaterial3D { Transparency = BaseMaterial3D.TransparencyEnum.Alpha, AlbedoColor = new GColor(0.18f, 0.62f, 0.96f, 0.72f), Roughness = 0.12f, CullMode = BaseMaterial3D.CullModeEnum.Back };
            _radialFluidMultiMesh = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, InstanceCount = 512, VisibleInstanceCount = 0, Mesh = fluidMeniscus };
            _radialFluidMultiMeshInst = new MultiMeshInstance3D { Name = "RadialHollowFluids", Multimesh = _radialFluidMultiMesh, MaterialOverride = fluidMat };
            _radialHollowRoot.AddChild(_radialFluidMultiMeshInst);
        }

        EnsureRadialTreesInitializedUnsafe();
        EnsureRadialWaterfallsInitializedUnsafe();
    }

    private (MultiMesh Mesh, MultiMeshInstance3D Instance) CreateRadialCreatureMultiMesh(string nodeName, CreatureSpeciesId species)
    {
        ArrayMesh mesh = VoxelToolMeshBuilder.BuildMesh(CreatureMicroVoxelSculptor.BuildCreatureModel(species));
        var mat = VoxelToolMeshBuilder.CreateMaterial();
        mat.CullMode = BaseMaterial3D.CullModeEnum.Back;
        var mm = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseColors = true,
            InstanceCount = 32,
            VisibleInstanceCount = 0,
            Mesh = mesh
        };
        var inst = new MultiMeshInstance3D
        {
            Name = nodeName,
            Multimesh = mm,
            MaterialOverride = mat
        };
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
                    coord.Z * VoxelChunk.SizeZ)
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

    private static ArrayMesh BuildProceduralRadialFluidMeniscusCwMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        const int latSegs = 6;
        const int lonSegs = 12;
        const float rx = 0.62f, ry = 0.34f, rz = 0.62f;

        for (int lat = 0; lat < latSegs; lat++)
        {
            float t0 = MathF.PI * lat / latSegs;
            float t1 = MathF.PI * (lat + 1) / latSegs;
            for (int lon = 0; lon < lonSegs; lon++)
            {
                float p0 = 2f * MathF.PI * lon / lonSegs;
                float p1 = 2f * MathF.PI * (lon + 1) / lonSegs;

                GVector3 a = new(MathF.Sin(t0) * MathF.Cos(p0) * rx, MathF.Cos(t0) * ry, MathF.Sin(t0) * MathF.Sin(p0) * rz);
                GVector3 b = new(MathF.Sin(t1) * MathF.Cos(p0) * rx, MathF.Cos(t1) * ry, MathF.Sin(t1) * MathF.Sin(p0) * rz);
                GVector3 c = new(MathF.Sin(t1) * MathF.Cos(p1) * rx, MathF.Cos(t1) * ry, MathF.Sin(t1) * MathF.Sin(p1) * rz);
                GVector3 d = new(MathF.Sin(t0) * MathF.Cos(p1) * rx, MathF.Cos(t0) * ry, MathF.Sin(t0) * MathF.Sin(p1) * rz);

                EmitHollowCwTri(st, a, d, c, GVector3.Zero);
                EmitHollowCwTri(st, a, c, b, GVector3.Zero);
            }
        }

        return st.Commit();
    }

    private static ArrayMesh BuildProceduralRadialInnerCavernShellCwMesh(in HollowSphereConfig config, int faceSegs)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        // Cube-sphere topology (6 uniform faces, zero polar pinching/pinwheels)
        const float shellBiasMeters = 0.75f;
        int stride = faceSegs + 1;
        var pts = new GVector3[stride * stride];
        var norms = new GVector3[stride * stride];
        var cols = new GColor[stride * stride];

        ReadOnlySpan<SVector3> faceNormals = [SVector3.UnitX, -SVector3.UnitX, SVector3.UnitY, -SVector3.UnitY, SVector3.UnitZ, -SVector3.UnitZ];
        ReadOnlySpan<SVector3> faceAxisU = [SVector3.UnitZ, -SVector3.UnitZ, SVector3.UnitX, SVector3.UnitX, -SVector3.UnitX, SVector3.UnitX];
        ReadOnlySpan<SVector3> faceAxisV = [SVector3.UnitY, SVector3.UnitY, -SVector3.UnitZ, SVector3.UnitZ, SVector3.UnitY, SVector3.UnitY];

        SVector3 cliffCol = new(0.10f, 0.14f, 0.19f);
        SVector3 mossCol = new(0.10f, 0.36f, 0.24f);
        float invAmp = config.ReliefAmplitude > 1e-4f ? 1.0f / config.ReliefAmplitude : 0.0f;

        for (int f = 0; f < 6; f++)
        {
            SVector3 fn = faceNormals[f], fu = faceAxisU[f], fv = faceAxisV[f];
            for (int iy = 0; iy <= faceSegs; iy++)
            {
                float tv = ((2.0f * iy) / faceSegs) - 1.0f;
                for (int ix = 0; ix <= faceSegs; ix++)
                {
                    float tu = ((2.0f * ix) / faceSegs) - 1.0f;
                    SVector3 dir = SVector3.Normalize(fn + (fu * tu) + (fv * tv));
                    float localR = HollowSphereGenerator.EvaluateLocalInnerRadius(in config, dir);
                    float shellR = localR + shellBiasMeters;
                    int idx = (iy * stride) + ix;
                    pts[idx] = new GVector3(dir.X * shellR, dir.Y * shellR, dir.Z * shellR);

                    SVector3 epsU = SVector3.Normalize(dir + (fu * 0.02f)), epsV = SVector3.Normalize(dir + (fv * 0.02f));
                    SVector3 p0 = dir * localR;
                    SVector3 pU = epsU * HollowSphereGenerator.EvaluateLocalInnerRadius(in config, epsU);
                    SVector3 pV = epsV * HollowSphereGenerator.EvaluateLocalInnerRadius(in config, epsV);
                    SVector3 geomN = SVector3.Cross(pU - p0, pV - p0);
                    if (SVector3.Dot(geomN, -dir) < 0.0f) geomN = -geomN;
                    SVector3 nInward = geomN.LengthSquared() > 1e-8f ? SVector3.Normalize(geomN) : -dir;
                    norms[idx] = new GVector3(nInward.X, nInward.Y, nInward.Z);

                    float reliefT = Math.Clamp(((localR - config.InnerRadius) * invAmp * 0.5f) + 0.5f, 0.0f, 1.0f);
                    SVector3 rgb = SVector3.Lerp(cliffCol, mossCol, reliefT);
                    cols[idx] = new GColor(rgb.X, rgb.Y, rgb.Z, 1.0f);
                }
            }

            for (int iy = 0; iy < faceSegs; iy++)
            {
                for (int ix = 0; ix < faceSegs; ix++)
                {
                    int i00 = (iy * stride) + ix, i10 = i00 + 1, i01 = ((iy + 1) * stride) + ix, i11 = i01 + 1;
                    EmitHollowInwardCwTri(st, pts[i00], pts[i01], pts[i11], norms[i00], norms[i01], norms[i11], cols[i00], cols[i01], cols[i11]);
                    EmitHollowInwardCwTri(st, pts[i00], pts[i11], pts[i10], norms[i00], norms[i11], norms[i10], cols[i00], cols[i11], cols[i10]);
                }
            }
        }
        return st.Commit();
    }

    private static void EmitHollowInwardCwTri(
        SurfaceTool st,
        GVector3 a, GVector3 b, GVector3 c,
        GVector3 nA, GVector3 nB, GVector3 nC,
        GColor colA, GColor colB, GColor colC)
    {
        GVector3 cross = (b - a).Cross(c - a);
        if (cross.LengthSquared() < 1e-10f) return;

        // Visible front normal points inward (-outwardDir); Godot CW winding requires cross . outwardDir > 0.
        GVector3 outwardDir = (a + b + c) / 3.0f;
        if (cross.Dot(outwardDir) < 0.0f)
        {
            (b, c) = (c, b);
            (nB, nC) = (nC, nB);
            (colB, colC) = (colC, colB);
        }

        st.SetNormal(nA); st.SetColor(colA); st.AddVertex(a);
        st.SetNormal(nB); st.SetColor(colB); st.AddVertex(b);
        st.SetNormal(nC); st.SetColor(colC); st.AddVertex(c);
    }
}
