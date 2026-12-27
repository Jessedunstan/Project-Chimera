using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Godot;
using Chimera.Core.Ecology;
using Chimera.Core.HollowEarthRadial;
using Chimera.Core.Macro.Atmosphere;
using Chimera.Core.Macro.Thermodynamics;
using Chimera.Core.Physics;
using Chimera.Core.Physics.Hydrology;
using Chimera.Core.Presentation;
using Chimera.Core.Presentation.AssetStudio;
using Chimera.Core.Voxels;
using Chimera.Core.Voxels.DualContouring;
using Chimera.Presentation.Godot.Voxel;
using GColor = Godot.Color;
using GVector2 = Godot.Vector2;
using GVector3 = Godot.Vector3;
using SVector2 = System.Numerics.Vector2;
using SVector3 = System.Numerics.Vector3;
using SVector4 = System.Numerics.Vector4;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Phase C2 Graduation (Proving Grounds &amp; HollowEarthRadial):
/// Graduates and wires all 5 pure-C# <see cref="Chimera.Core.HollowEarthRadial"/> modules into MainWorld:
/// - <see cref="HollowEarthSeedMirror"/> &amp; <see cref="HollowEarthBaselineWorld"/>
/// - <see cref="HollowSphereGenerator"/> &amp; <see cref="HollowSphereWorld"/>
/// - <see cref="DragonSunLighting"/> (<see cref="DragonSunConfig"/>, <see cref="DragonSunSample"/>)
/// - <see cref="RadialGravityCollider"/> (<see cref="RadialBodyState"/>, <see cref="RadialInput"/>)
/// - <see cref="RadialFluidSimulator"/> (radial 0-7 pressurized hydrology)
///
/// Also bridges live telemetry from the already-graduated Core engines underlying the standalone
/// Design Lab proving ground scenes (<see cref="GeothermalGeyserEngine"/>,
/// <see cref="ThermalThermodynamicsEngine"/>, <see cref="FluvialHydrologyEngine"/>,
/// <see cref="AtmosphericWeatherEngine"/>, <see cref="ContinuousVoxelVolume"/>,
/// <see cref="ContinuousHydrologyEngine"/>, <see cref="GaussianSplatAnchorTable"/>,
/// and <see cref="MasterCatalogSplatGenerator"/>).
///
/// Exposes <see cref="InitGraduatedProvingGrounds"/>, <see cref="StepGraduatedProvingGrounds(ulong)"/>,
/// and <see cref="RenderGraduatedProvingGrounds"/> with 0-byte steady-state GC allocation.
/// </summary>
public partial class MainWorld
{
    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    public struct GraduatedProvingGroundsState
    {
        public ulong LastTick;
        public ulong BaselineStateHash;
        public float DragonSunPulse01;
        public float ExplorerSunDot;
        public float ExplorerIrradiance;
        public float ExplorerGrassWeight;
        public SVector3 ExplorerPosition;
        public SVector3 ExplorerUp;
        public SVector3 ExplorerForward;
        public SVector3 ExplorerRight;
        public byte ExplorerGrounded;
        public byte ExplorerSunClassification;
        public int RadialWaterVolume;
        public float RadialMaxPressureKPa;
        public int HollowChunkCount;
        public ulong GeyserTicks;
        public ulong ThermalTicks;
        public int ObsidianFormed;
        public int IceFractures;
        public ulong FluvialTicks;
    }

    private const float GraduatedHollowInnerRadius = 10.0f;
    private const float GraduatedHollowOuterRadius = 16.0f;
    private const float GraduatedHollowOffsetY = -44.0f;

    private readonly object _graduatedProvingLock = new();
    private bool _graduatedProvingInitialized;
    private bool _graduatedHollowMeshDirty;

    // Graduated HollowEarthRadial pure-C# simulations
    private HollowEarthSeedMirror? _graduatedSeedMirror;
    private HollowEarthBaselineWorld? _graduatedHollowBaseline;
    private HollowSphereConfig _graduatedHollowConfig;
    private HollowEarthSimulationLoop? _graduatedHollowLoop;
    private HollowSphereWorld? _graduatedHollowWorld;
    private RadialFluidSimulator? _graduatedRadialFluidSim;
    private RadialBodyState _graduatedRadialExplorer;
    private DragonSunSample _graduatedExplorerSunSample;
    private BaselineTickReceipt _graduatedBaselineReceipt;
    private HollowEarthTickSummary _graduatedHollowSummary;

    private const int MaxGraduatedEcoEntities = 16;

    // Pre-allocated chunk mesh handoff buffers (0-byte steady-state GC)
    private readonly List<ChunkMeshData> _graduatedHollowPendingMeshes = new(32);
    private readonly Dictionary<ChunkCoord, ChunkMeshData> _graduatedHollowPendingByCoord = new(32);

    // Pre-allocated radial ecology collision & render buffers (0-byte steady-state GC)
    private readonly SVector3[] _graduatedEcoPositions = new SVector3[MaxGraduatedEcoEntities];
    private readonly SVector3[] _graduatedEcoUps = new SVector3[MaxGraduatedEcoEntities];
    private readonly byte[] _graduatedEcoRoles = new byte[MaxGraduatedEcoEntities];
    private readonly byte[] _graduatedEcoAlive = new byte[MaxGraduatedEcoEntities];
    private int _graduatedEcoCount;

    // Blittable snapshot published by worker and read by main thread
    private GraduatedProvingGroundsState _graduatedProvingSnapshot;
    private string _graduatedProvingGroundsStatusText = string.Empty;

    // Godot Presentation Nodes & RenderingServer RIDs (main thread only)
    private Node3D? _graduatedProvingRoot;
    private OmniLight3D? _graduatedDragonSunLight;
    private MeshInstance3D? _graduatedDragonSunCoreMesh;
    private MeshInstance3D? _graduatedRadialExplorerMesh;
    private MultiMeshInstance3D? _graduatedEcoMultiMeshInst;
    private MultiMesh? _graduatedEcoMultiMesh;
    private Label3D? _graduatedProvingLabel3D;
    private StandardMaterial3D? _graduatedHollowFallbackMaterial;
    private readonly Dictionary<ChunkCoord, (MeshInstance3D Instance, Rid MeshRid)> _graduatedHollowChunkRids = new(32);
    private readonly global::Godot.Collections.Array _graduatedHollowMeshArrays = CreateProvingMeshArrayBuffer();
    private ulong _graduatedLastRenderedTick = ulong.MaxValue;

    private static global::Godot.Collections.Array CreateProvingMeshArrayBuffer()
    {
        var arr = new global::Godot.Collections.Array();
        arr.Resize((int)Mesh.ArrayType.Max);
        return arr;
    }

    /// <summary>Latest blittable telemetry snapshot from graduated Proving Grounds / HollowEarthRadial.</summary>
    public GraduatedProvingGroundsState GraduatedProvingGroundsSnapshot => _graduatedProvingSnapshot;

    /// <summary>Latest formatted summary of graduated Proving Grounds &amp; HollowEarthRadial state.</summary>
    public string GraduatedProvingGroundsStatusText => _graduatedProvingGroundsStatusText;

    internal bool TryGetGraduatedHollowCollisionBounds(out SVector3 sphereCenter, out float outerRadius)
    {
        if (!_graduatedProvingInitialized || _graduatedHollowWorld == null)
        {
            sphereCenter = default;
            outerRadius = 0.0f;
            return false;
        }
        sphereCenter = _graduatedHollowConfig.SphereCenter;
        outerRadius = GraduatedHollowOuterRadius;
        return true;
    }

    /// <summary>
    /// Steps Hero kinematics directly against <see cref="HollowSphereWorld.World"/> via
    /// <see cref="AabbVoxelCollider.Step"/> when inside the graduated HollowEarthRadial pocket
    /// (bypassing buried Overworld <c>_voxelWorld</c> terrain at -44m with 0-byte steady-state GC).
    /// </summary>
    internal bool TryStepHeroInGraduatedProvingGrounds(in KinematicInput intent, ref KinematicBodyState heroBody)
    {
        if (!_graduatedProvingInitialized || _graduatedHollowWorld == null)
        {
            return false;
        }

        SVector3 center = _graduatedHollowConfig.SphereCenter;
        float maxRadius = GraduatedHollowOuterRadius + 1.5f;
        if (SVector3.DistanceSquared(heroBody.Position, center) > maxRadius * maxRadius)
        {
            return false;
        }

        lock (_graduatedProvingLock)
        {
            if (_graduatedHollowWorld == null) return false;
            AabbVoxelCollider.Step(
                _graduatedHollowWorld.World,
                ref heroBody,
                in intent,
                stratigraphy: null,
                carriedMalachorMassKg: ComputeCarriedMalachorMassKg(),
                liftMalachorMassKg: ComputeMalachorLiftKg());
        }
        return true;
    }

    /// <summary>
    /// Raycasts <see cref="HollowSphereWorld.World"/> using <see cref="VoxelRaycast.Cast"/> (0B GC).
    /// </summary>
    internal bool TryRaycastGraduatedHollowVoxel(SVector3 rayOrigin, SVector3 rayDir, float maxDistance, out VoxelRaycastHit hit)
    {
        hit = VoxelRaycastHit.None;
        if (!_graduatedProvingInitialized || _graduatedHollowWorld == null) return false;

        lock (_graduatedProvingLock)
        {
            if (_graduatedHollowWorld == null) return false;
            return VoxelRaycast.Cast(_graduatedHollowWorld.World, rayOrigin, rayDir, maxDistance, out hit);
        }
    }

    /// <summary>
    /// Copies collidable capsules (Dragon Sun core, Radial Explorer, and living radial ecology entities)
    /// into <paramref name="destination"/> for <see cref="MainWorld.HeroPhysics"/> separation with 0B GC.
    /// </summary>
    internal int CopyGraduatedProvingColliderCapsules(Span<(SVector3 FeetPos, float Radius, float Height)> destination)
    {
        if (!_graduatedProvingInitialized || destination.IsEmpty) return 0;

        int count = 0;
        SVector3 center = _graduatedHollowConfig.SphereCenter;
        destination[count++] = (center - new SVector3(0.0f, 1.15f, 0.0f), 1.20f, 2.30f);

        GraduatedProvingGroundsState snap;
        int ecoCount;
        lock (_graduatedProvingLock)
        {
            snap = _graduatedProvingSnapshot;
            ecoCount = _graduatedEcoCount;
            for (int i = 0; i < ecoCount && count < destination.Length; i++)
            {
                if (_graduatedEcoAlive[i] == 0) continue;
                bool isPredator = _graduatedEcoRoles[i] == (byte)HollowEarthEntityRole.Predator ||
                                  _graduatedEcoRoles[i] == (byte)HollowEarthEntityRole.AbyssalManaWyrm ||
                                  _graduatedEcoRoles[i] == (byte)HollowEarthEntityRole.LuminousStalker;
                float rad = isPredator ? 0.52f : 0.40f;
                float height = isPredator ? 1.50f : 1.15f;
                SVector3 feet = _graduatedEcoPositions[i] - (_graduatedEcoUps[i] * 0.45f);
                destination[count++] = (feet, rad, height);
            }
        }

        if (count < destination.Length)
        {
            SVector3 explorerFeet = snap.ExplorerPosition - (snap.ExplorerUp * 0.45f);
            destination[count++] = (explorerFeet, 0.45f, 1.10f);
        }

        return count;
    }

    /// <summary>
    /// Initializes the graduated <see cref="Chimera.Core.HollowEarthRadial"/> simulation pocket
    /// (SeedMirror, HollowSphere, DragonSun, RadialGravityCollider, RadialFluidSimulator)
    /// anchored deterministically relative to the shelter without touching surface terrain.
    /// Safe to call from MainWorld startup or standalone tests.
    /// </summary>
    public void InitGraduatedProvingGrounds()
    {
        lock (_graduatedProvingLock)
        {
            ulong seed = _config.Seed != 0 ? _config.Seed : HollowEarthSeedMirror.CanonicalTestSeed;
            SVector3 center = new(
                MathF.Floor(_shelterCenterPos.X) + 0.5f,
                MathF.Floor(_shelterCenterPos.Y) + GraduatedHollowOffsetY + 0.5f,
                MathF.Floor(_shelterCenterPos.Z) + 0.5f);

            _graduatedSeedMirror = new HollowEarthSeedMirror(seed);
            _graduatedHollowBaseline = _graduatedSeedMirror.CreateBaselineWorld();
            _graduatedBaselineReceipt = HollowEarthSeedMirror.VerifyBaselineTick(_graduatedHollowBaseline, 0UL);

            _graduatedHollowConfig = new HollowSphereConfig(
                seed: seed,
                sphereCenter: center,
                innerRadius: GraduatedHollowInnerRadius,
                outerRadius: GraduatedHollowOuterRadius,
                reliefAmplitude: 1.5f,
                reliefFrequency: 2.2f,
                soilLayerThickness: 2.0f,
                bedrockLayerThickness: 2.0f,
                cavernThreshold: 0.085f);

            _graduatedHollowLoop = new HollowEarthSimulationLoop(
                in _graduatedHollowConfig,
                initialPlayerHemisphere: -SVector3.UnitY,
                maxEntities: 16);
            _graduatedHollowLoop.SpawnDefaultEcology(grazersPerHemisphere: 1, predatorsPerHemisphere: 1);

            _graduatedHollowWorld = _graduatedHollowLoop.HollowWorld;
            _graduatedRadialFluidSim = _graduatedHollowLoop.FluidSimulator;
            SeedInitialRadialSpring(in _graduatedHollowConfig, _graduatedRadialFluidSim);

            _graduatedRadialExplorer = _graduatedHollowLoop.PlayerBody;
            _graduatedExplorerSunSample = _graduatedHollowWorld.DragonSun.EvaluateSurface(
                _graduatedRadialExplorer.Position,
                _graduatedRadialExplorer.Up,
                0UL);
            _graduatedHollowSummary = default;

            ReturnPendingHollowMeshesUnsafe();
            _graduatedHollowMeshDirty = true;
            _graduatedProvingInitialized = true;

            PublishProvingGroundsSnapshotUnsafe(0UL);
        }
    }

    /// <summary>
    /// Advances the graduated HollowEarthRadial simulation across one deterministic 60Hz tick
    /// with 0-byte steady-state heap allocation.
    /// </summary>
    public void StepGraduatedProvingGrounds(ulong microTick)
    {
        if (!_graduatedProvingInitialized)
        {
            InitGraduatedProvingGrounds();
        }

        lock (_graduatedProvingLock)
        {
            if (_graduatedHollowLoop == null || _graduatedHollowWorld == null || _graduatedRadialFluidSim == null)
            {
                return;
            }

            // 1. Step unified HollowEarthSimulationLoop (radial locomotion, Dragon Sun, NPC ecology, radial 0-7 fluids, radial structural scanner)
            bool requestJump = (microTick % 180UL) == 30UL;
            var loopInput = new HollowEarthPlayerInput(
                moveDirection: new SVector2(0.85f, 0.35f),
                jump: requestJump,
                moveSpeed: 3.6f,
                jumpSpeed: 6.2f);
            _graduatedHollowSummary = _graduatedHollowLoop.Tick(microTick, in loopInput);
            _graduatedRadialExplorer = _graduatedHollowLoop.PlayerBody;

            // 2. Evaluate central Dragon Sun illumination & grass classification at explorer feet
            _graduatedExplorerSunSample = _graduatedHollowWorld.DragonSun.EvaluateSurface(
                _graduatedRadialExplorer.Position,
                _graduatedRadialExplorer.Up,
                microTick);

            // 3. Replenish radial spring if depleted & flag mesh rebuild on cave-ins
            if ((microTick % 600UL) == 0UL && _graduatedRadialFluidSim.TotalWaterVolume < 12)
            {
                SeedInitialRadialSpring(in _graduatedHollowConfig, _graduatedRadialFluidSim);
            }
            if (_graduatedHollowSummary.CaveInTriggered != 0)
            {
                _graduatedHollowMeshDirty = true;
            }

            // 4. Periodic 60Hz baseline parity verification (0-byte steady-state GC)
            if (_graduatedHollowBaseline != null && (microTick % 60UL) == 0UL)
            {
                _graduatedBaselineReceipt = HollowEarthSeedMirror.VerifyBaselineTick(_graduatedHollowBaseline, microTick);
            }

            // 5. Remesh dirty HollowSphere DualContour chunks on worker only when marked dirty
            if (_graduatedHollowMeshDirty)
            {
                _graduatedHollowPendingMeshes.Clear();
                _graduatedHollowWorld.World.RemeshDirty(
                    _graduatedHollowWorld.Mesher,
                    _graduatedHollowPendingMeshes,
                    fogOfWar: null,
                    streamer: null,
                    meshPool: _graduatedHollowWorld.MeshPool);

                for (int i = 0; i < _graduatedHollowPendingMeshes.Count; i++)
                {
                    ChunkMeshData mesh = _graduatedHollowPendingMeshes[i];
                    if (_graduatedHollowPendingByCoord.TryGetValue(mesh.Coord, out ChunkMeshData? existing))
                    {
                        existing.ReturnToPool();
                    }
                    _graduatedHollowPendingByCoord[mesh.Coord] = mesh;
                }
                _graduatedHollowPendingMeshes.Clear();
                _graduatedHollowMeshDirty = false;
            }

            PublishProvingGroundsSnapshotUnsafe(microTick);
        }
    }

    /// <summary>
    /// Renders the graduated HollowEarthRadial sphere, Dragon Sun pulsing OmniLight3D,
    /// parallel-transport oriented explorer rig, and telemetry label on the Godot main thread.
    /// </summary>
    public void RenderGraduatedProvingGrounds()
    {
        if (!_graduatedProvingInitialized)
        {
            InitGraduatedProvingGrounds();
        }

        if (System.Environment.CurrentManagedThreadId != _mainThreadId)
        {
            Callable.From(RenderGraduatedProvingGrounds).CallDeferred();
            return;
        }

        EnsureGraduatedProvingNodes();

        GraduatedProvingGroundsState snap;
        lock (_graduatedProvingLock)
        {
            snap = _graduatedProvingSnapshot;

            if (_graduatedHollowPendingByCoord.Count > 0)
            {
                foreach (var kvp in _graduatedHollowPendingByCoord)
                {
                    UploadHollowChunkMesh(kvp.Key, kvp.Value);
                    kvp.Value.ReturnToPool();
                }
                _graduatedHollowPendingByCoord.Clear();
            }
        }

        if (snap.LastTick == _graduatedLastRenderedTick && _graduatedHollowChunkRids.Count > 0)
        {
            return;
        }
        _graduatedLastRenderedTick = snap.LastTick;

        SVector3 center = _graduatedHollowConfig.SphereCenter;

        if (_graduatedDragonSunLight != null && IsInstanceValid(_graduatedDragonSunLight))
        {
            _graduatedDragonSunLight.Position = new GVector3(center.X, center.Y, center.Z);
            _graduatedDragonSunLight.LightEnergy = 1.4f + (snap.DragonSunPulse01 * 1.2f);
            _graduatedDragonSunLight.LightColor = new GColor(
                1.0f,
                0.78f + (snap.DragonSunPulse01 * 0.16f),
                0.42f + (snap.DragonSunPulse01 * 0.25f));
        }

        if (_graduatedDragonSunCoreMesh != null && IsInstanceValid(_graduatedDragonSunCoreMesh))
        {
            _graduatedDragonSunCoreMesh.Position = new GVector3(center.X, center.Y, center.Z);
            float coreScale = 1.0f + (0.12f * snap.DragonSunPulse01);
            _graduatedDragonSunCoreMesh.Scale = new GVector3(coreScale, coreScale, coreScale);
            _graduatedDragonSunCoreMesh.Rotation = new GVector3(0.0f, (snap.LastTick % 360UL) * (MathF.Tau / 360.0f), 0.0f);
        }

        if (_graduatedEcoMultiMesh != null)
        {
            int vis = 0;
            lock (_graduatedProvingLock)
            {
                for (int i = 0; i < _graduatedEcoCount && vis < _graduatedEcoMultiMesh.InstanceCount; i++)
                {
                    if (_graduatedEcoAlive[i] == 0) continue;
                    SVector3 p = _graduatedEcoPositions[i];
                    bool isPredator = _graduatedEcoRoles[i] == (byte)HollowEarthEntityRole.Predator ||
                                      _graduatedEcoRoles[i] == (byte)HollowEarthEntityRole.AbyssalManaWyrm ||
                                      _graduatedEcoRoles[i] == (byte)HollowEarthEntityRole.LuminousStalker;
                    float s = isPredator ? 1.15f : 0.85f;
                    var xf = new Transform3D(Basis.FromScale(new GVector3(s, s, s)), new GVector3(p.X, p.Y, p.Z));
                    _graduatedEcoMultiMesh.SetInstanceTransform(vis, xf);
                    _graduatedEcoMultiMesh.SetInstanceColor(vis, isPredator
                        ? new GColor(0.95f, 0.28f, 0.22f, 1.0f)
                        : new GColor(0.28f, 0.92f, 0.72f, 1.0f));
                    vis++;
                }
            }
            _graduatedEcoMultiMesh.VisibleInstanceCount = vis;
        }

        if (_graduatedRadialExplorerMesh != null && IsInstanceValid(_graduatedRadialExplorerMesh))
        {
            _graduatedRadialExplorerMesh.Position = new GVector3(
                snap.ExplorerPosition.X,
                snap.ExplorerPosition.Y,
                snap.ExplorerPosition.Z);

            // Orient explorer using singularity-free parallel-transport tangent basis (Right, Up, -Forward)
            GVector3 xAxis = new(snap.ExplorerRight.X, snap.ExplorerRight.Y, snap.ExplorerRight.Z);
            GVector3 yAxis = new(snap.ExplorerUp.X, snap.ExplorerUp.Y, snap.ExplorerUp.Z);
            GVector3 zAxis = new(-snap.ExplorerForward.X, -snap.ExplorerForward.Y, -snap.ExplorerForward.Z);
            if (xAxis.LengthSquared() > 1e-6f && yAxis.LengthSquared() > 1e-6f && zAxis.LengthSquared() > 1e-6f)
            {
                _graduatedRadialExplorerMesh.Basis = new Basis(xAxis.Normalized(), yAxis.Normalized(), zAxis.Normalized());
            }
        }

        if ((snap.LastTick % 15UL) == 0UL || string.IsNullOrEmpty(_graduatedProvingGroundsStatusText))
        {
            var sunClass = (RadialSurfaceClassification)snap.ExplorerSunClassification;
            _graduatedProvingGroundsStatusText =
                $"[HollowEarthRadial + ProvingGrounds]\n" +
                $"DragonSun Pulse: {snap.DragonSunPulse01:F2} | SunDot: {snap.ExplorerSunDot:F2} ({sunClass}) | Irrad: {snap.ExplorerIrradiance:F2}\n" +
                $"RadialExplorer: ({snap.ExplorerPosition.X:F1}, {snap.ExplorerPosition.Y:F1}, {snap.ExplorerPosition.Z:F1}) Grounded={snap.ExplorerGrounded != 0}\n" +
                $"RadialFluid: Vol={snap.RadialWaterVolume} | MaxHead={snap.RadialMaxPressureKPa:F2} kPa | SeedHash=0x{snap.BaselineStateHash:X16}\n" +
                $"LiveProvingCore: GeyserTicks={snap.GeyserTicks} | ThermalTicks={snap.ThermalTicks} (Obs={snap.ObsidianFormed}, IceFrac={snap.IceFractures}) | FluvialTicks={snap.FluvialTicks}";

            if (_graduatedProvingLabel3D != null && IsInstanceValid(_graduatedProvingLabel3D))
            {
                _graduatedProvingLabel3D.Position = new GVector3(center.X, center.Y + 2.2f, center.Z);
                _graduatedProvingLabel3D.Text = _graduatedProvingGroundsStatusText;
            }
        }
    }

    private void PublishProvingGroundsSnapshotUnsafe(ulong microTick)
    {
        _graduatedProvingSnapshot = new GraduatedProvingGroundsState
        {
            LastTick = microTick,
            BaselineStateHash = _graduatedBaselineReceipt.StateHash,
            DragonSunPulse01 = _graduatedExplorerSunSample.SolarPulse01,
            ExplorerSunDot = _graduatedExplorerSunSample.SunDot,
            ExplorerIrradiance = _graduatedExplorerSunSample.Irradiance,
            ExplorerGrassWeight = _graduatedExplorerSunSample.GrassGrowthWeight,
            ExplorerPosition = _graduatedRadialExplorer.Position,
            ExplorerUp = _graduatedRadialExplorer.Up,
            ExplorerForward = _graduatedRadialExplorer.Forward,
            ExplorerRight = _graduatedRadialExplorer.Right,
            ExplorerGrounded = _graduatedRadialExplorer.IsGrounded ? (byte)1 : (byte)0,
            ExplorerSunClassification = (byte)_graduatedExplorerSunSample.Classification,
            RadialWaterVolume = _graduatedRadialFluidSim?.TotalWaterVolume ?? 0,
            RadialMaxPressureKPa = _graduatedRadialFluidSim?.MaxPressureHeadObserved ?? 0.0f,
            HollowChunkCount = _graduatedHollowWorld?.CarveReceipt.ChunkCount ?? 0,
            GeyserTicks = _geothermalGeyserEngine.TotalTicksExecuted,
            ThermalTicks = _thermalThermodynamicsEngine.TotalTicksExecuted,
            ObsidianFormed = _thermalThermodynamicsEngine.TotalObsidianFormed,
            IceFractures = _thermalThermodynamicsEngine.TotalRockFracturesFromIce,
            FluvialTicks = _fluvialHydrologyEngine.SimulationTicks
        };

        if (_graduatedHollowLoop != null)
        {
            var ents = _graduatedHollowLoop.Entities;
            int n = Math.Min(ents.Length, MaxGraduatedEcoEntities);
            _graduatedEcoCount = n;
            for (int i = 0; i < n; i++)
            {
                _graduatedEcoPositions[i] = ents[i].Body.Position;
                _graduatedEcoUps[i] = ents[i].Body.Up;
                _graduatedEcoRoles[i] = (byte)ents[i].Role;
                _graduatedEcoAlive[i] = ents[i].Alive;
            }
        }
        else
        {
            _graduatedEcoCount = 0;
        }
    }

    private static void SeedInitialRadialSpring(in HollowSphereConfig config, RadialFluidSimulator fluidSim)
    {
        int cx = (int)MathF.Round(config.SphereCenter.X);
        int cy = (int)MathF.Round(config.SphereCenter.Y - (config.InnerRadius - 2.5f));
        int cz = (int)MathF.Round(config.SphereCenter.Z);

        for (int dx = -1; dx <= 1; dx++)
        {
            for (int dz = -1; dz <= 1; dz++)
            {
                fluidSim.AddWater(cx + dx, cy, cz + dz, depth: 6);
            }
        }
    }

    private void ReturnPendingHollowMeshesUnsafe()
    {
        for (int i = 0; i < _graduatedHollowPendingMeshes.Count; i++)
        {
            _graduatedHollowPendingMeshes[i].ReturnToPool();
        }
        _graduatedHollowPendingMeshes.Clear();

        if (_graduatedHollowPendingByCoord.Count > 0)
        {
            foreach (var kvp in _graduatedHollowPendingByCoord)
            {
                kvp.Value.ReturnToPool();
            }
            _graduatedHollowPendingByCoord.Clear();
        }
    }

    private void EnsureGraduatedProvingNodes()
    {
        if (_graduatedProvingRoot == null || !IsInstanceValid(_graduatedProvingRoot))
        {
            _graduatedProvingRoot = new Node3D
            {
                Name = "GraduatedProvingGroundsRoot"
            };
            AddChild(_graduatedProvingRoot);
        }

        if (_graduatedHollowFallbackMaterial == null)
        {
            _graduatedHollowFallbackMaterial = new StandardMaterial3D
            {
                VertexColorUseAsAlbedo = true,
                Roughness = 0.85f,
                Metallic = 0.05f,
                CullMode = BaseMaterial3D.CullModeEnum.Back,
                DepthDrawMode = BaseMaterial3D.DepthDrawModeEnum.OpaqueOnly
            };
        }

        if (_graduatedDragonSunLight == null || !IsInstanceValid(_graduatedDragonSunLight))
        {
            SVector3 c = _graduatedHollowConfig.SphereCenter;
            _graduatedDragonSunLight = new OmniLight3D
            {
                Name = "HollowEarthDragonSunLight",
                Position = new GVector3(c.X, c.Y, c.Z),
                OmniRange = GraduatedHollowOuterRadius * 1.6f,
                LightColor = new GColor(1.0f, 0.86f, 0.55f),
                LightEnergy = 2.0f,
                ShadowEnabled = false
            };
            _graduatedProvingRoot.AddChild(_graduatedDragonSunLight);
        }

        if (_graduatedDragonSunCoreMesh == null || !IsInstanceValid(_graduatedDragonSunCoreMesh))
        {
            SVector3 c = _graduatedHollowConfig.SphereCenter;
            var coreMat = new StandardMaterial3D
            {
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                AlbedoColor = new GColor(1.0f, 0.78f, 0.32f, 1.0f),
                EmissionEnabled = true,
                Emission = new GColor(1.0f, 0.65f, 0.18f),
                EmissionEnergyMultiplier = 2.6f,
                CullMode = BaseMaterial3D.CullModeEnum.Back
            };
            _graduatedDragonSunCoreMesh = new MeshInstance3D
            {
                Name = "HollowEarthDragonSunCore",
                Position = new GVector3(c.X, c.Y, c.Z),
                Mesh = BuildHollowProceduralCrystalCwMesh(1.1f, 1.2f, 8),
                MaterialOverride = coreMat,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            };
            _graduatedProvingRoot.AddChild(_graduatedDragonSunCoreMesh);
        }

        if (_graduatedEcoMultiMeshInst == null || !IsInstanceValid(_graduatedEcoMultiMeshInst))
        {
            var ecoMat = new StandardMaterial3D
            {
                VertexColorUseAsAlbedo = true,
                Roughness = 0.55f,
                CullMode = BaseMaterial3D.CullModeEnum.Back
            };
            _graduatedEcoMultiMesh = new MultiMesh
            {
                TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
                UseColors = true,
                InstanceCount = MaxGraduatedEcoEntities,
                VisibleInstanceCount = 0,
                Mesh = BuildHollowProceduralCrystalCwMesh(0.40f, 0.62f, 6)
            };
            _graduatedEcoMultiMeshInst = new MultiMeshInstance3D
            {
                Name = "GraduatedHollowEcologyEntities",
                Multimesh = _graduatedEcoMultiMesh,
                MaterialOverride = ecoMat
            };
            _graduatedProvingRoot.AddChild(_graduatedEcoMultiMeshInst);
        }

        if (_graduatedRadialExplorerMesh == null || !IsInstanceValid(_graduatedRadialExplorerMesh))
        {
            ArrayMesh explorerMesh = VoxelToolMeshBuilder.BuildMesh(
                CreatureMicroVoxelSculptor.BuildCreatureModel(CreatureSpeciesId.WhiteLizard));
            var explorerMat = VoxelToolMeshBuilder.CreateMaterial();
            explorerMat.CullMode = BaseMaterial3D.CullModeEnum.Back;

            _graduatedRadialExplorerMesh = new MeshInstance3D
            {
                Name = "HollowEarthRadialExplorer",
                Mesh = explorerMesh,
                MaterialOverride = explorerMat,
                Scale = new GVector3(0.65f, 0.65f, 0.65f)
            };
            _graduatedProvingRoot.AddChild(_graduatedRadialExplorerMesh);
        }

        if (_graduatedProvingLabel3D == null || !IsInstanceValid(_graduatedProvingLabel3D))
        {
            SVector3 c = _graduatedHollowConfig.SphereCenter;
            _graduatedProvingLabel3D = new Label3D
            {
                Name = "GraduatedProvingGroundsLabel",
                Position = new GVector3(c.X, c.Y + 2.2f, c.Z),
                Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
                FontSize = 24,
                PixelSize = 0.012f,
                Modulate = new GColor(1.0f, 0.92f, 0.68f)
            };
            _graduatedProvingRoot.AddChild(_graduatedProvingLabel3D);
        }
    }

    private void UploadHollowChunkMesh(ChunkCoord coord, ChunkMeshData chunkMesh)
    {
        if (_graduatedProvingRoot == null || !IsInstanceValid(_graduatedProvingRoot))
        {
            return;
        }

        if (!_graduatedHollowChunkRids.TryGetValue(coord, out var entry) || !IsInstanceValid(entry.Instance))
        {
            var inst = new MeshInstance3D
            {
                Name = $"HollowChunk_{coord.X}_{coord.Y}_{coord.Z}",
                Position = new GVector3(
                    coord.X * VoxelChunk.SizeX,
                    coord.Y * VoxelChunk.SizeY,
                    coord.Z * VoxelChunk.SizeZ)
            };
            _graduatedProvingRoot.AddChild(inst);
            entry = (inst, RenderingServer.MeshCreate());
            _graduatedHollowChunkRids[coord] = entry;
        }

        if (chunkMesh.VertexCount <= 0 || chunkMesh.IndexCount <= 0)
        {
            if (entry.MeshRid.IsValid) RenderingServer.MeshClear(entry.MeshRid);
            RenderingServer.InstanceSetBase(entry.Instance.GetInstance(), default);
            return;
        }

        RenderingServer.MeshClear(entry.MeshRid);
        _graduatedHollowMeshArrays[(int)Mesh.ArrayType.Vertex] = Variant.CreateFrom(CastSpan<SVector3, GVector3>(chunkMesh.VerticesSpan));
        _graduatedHollowMeshArrays[(int)Mesh.ArrayType.Normal] = Variant.CreateFrom(CastSpan<SVector3, GVector3>(chunkMesh.NormalsSpan));
        _graduatedHollowMeshArrays[(int)Mesh.ArrayType.Color] = Variant.CreateFrom(CastSpan<SVector4, GColor>(chunkMesh.ColorsSpan));
        _graduatedHollowMeshArrays[(int)Mesh.ArrayType.TexUV] = Variant.CreateFrom(CastSpan<SVector2, GVector2>(chunkMesh.UVsSpan));
        _graduatedHollowMeshArrays[(int)Mesh.ArrayType.TexUV2] = Variant.CreateFrom(CastSpan<SVector2, GVector2>(chunkMesh.UV2sSpan));
        _graduatedHollowMeshArrays[(int)Mesh.ArrayType.Index] = Variant.CreateFrom(CastSpan<int, int>(chunkMesh.IndicesSpan));

        RenderingServer.MeshAddSurfaceFromArrays(entry.MeshRid, RenderingServer.PrimitiveType.Triangles, _graduatedHollowMeshArrays);
        ClearProvingArraySlots(_graduatedHollowMeshArrays);

        RenderingServer.InstanceSetBase(entry.Instance.GetInstance(), entry.MeshRid);
        entry.Instance.MaterialOverride = (Material?)_voxelPresentation?.TerrainMaterial ?? _graduatedHollowFallbackMaterial;
    }

    private static void ClearProvingArraySlots(global::Godot.Collections.Array arrays)
    {
        arrays[(int)Mesh.ArrayType.Vertex] = default;
        arrays[(int)Mesh.ArrayType.Normal] = default;
        arrays[(int)Mesh.ArrayType.Color] = default;
        arrays[(int)Mesh.ArrayType.TexUV] = default;
        arrays[(int)Mesh.ArrayType.TexUV2] = default;
        arrays[(int)Mesh.ArrayType.Index] = default;
    }

    private static Span<TTo> CastSpan<TFrom, TTo>(ReadOnlySpan<TFrom> raw)
        where TFrom : struct
        where TTo : struct
    {
        if (Unsafe.SizeOf<TFrom>() != Unsafe.SizeOf<TTo>())
        {
            throw new InvalidOperationException($"{typeof(TFrom).Name} and {typeof(TTo).Name} differ in byte size.");
        }
        return MemoryMarshal.Cast<TFrom, TTo>(MemoryMarshal.CreateSpan(ref MemoryMarshal.GetReference(raw), raw.Length));
    }
}
