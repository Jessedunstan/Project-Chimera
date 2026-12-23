using System;
using System.Runtime.InteropServices;
using Godot;
using Chimera.Core.Ecology;
using Chimera.Core.Macro.Anatomy;
using Chimera.Core.Macro.Atmosphere;
using Chimera.Core.Macro.History;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Macro.Thermodynamics;
using Chimera.Core.Presentation;
using Chimera.Core.Presentation.AssetStudio;
using Chimera.Core.Voxels;
using Chimera.Core.Voxels.DualContouring;
using Chimera.Presentation.Godot.Voxel;
using CoreVoxel = Chimera.Core.Voxels.Voxel;
using GColor = Godot.Color;
using GVector2 = Godot.Vector2;
using GVector3 = Godot.Vector3;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Phase C1 Graduation (Thermal, Necromancy, Airway &amp; DualContouring):
/// Consumes all 7 graduated pure-C# Core systems in live <see cref="MainWorld"/>:
/// 1. <see cref="GeothermalThermodynamicsEngine"/>
/// 2. <see cref="VoxelThermalState"/>
/// 3. <see cref="PhaseChangeRule"/>
/// 4. <see cref="SteamExplosionEvent"/>
/// 5. <see cref="ThermalStackAirwaySolver"/> (<see cref="SafetyTorchState"/>, <see cref="CagedCanaryState"/>)
/// 6. <see cref="DfNecromancyCoreEngine"/> (superseding Staging's DfNecromancyEngine)
/// 7. <see cref="DualContourMesh"/>
/// </summary>
public partial class MainWorld
{
    private const int GraduatedThermalDimX = 12;
    private const int GraduatedThermalDimY = 10;
    private const int GraduatedThermalDimZ = 12;
    private const int GraduatedThermalThrallCount = 2;

    private readonly object _graduatedThermalNecroLock = new();
    private bool _graduatedThermalNecroInitialized;
    private bool _graduatedThermalMeshDirty;

    // 1-4. Geothermal Thermodynamics, VoxelThermalState, PhaseChangeRule & SteamExplosionEvent
    private GeothermalThermodynamicsEngine? _graduatedGeothermalEngine;
    private SteamExplosionEvent _graduatedLastSteamExplosion;
    private float _graduatedSteamFlashIntensity;
    private float _graduatedPeakChamberTempK;
    private PhaseTransitionResult _graduatedLatestPhaseTransition;

    // 5. ThermalStackAirwaySolver (Safety Torch + Caged Canary)
    private ThermalStackAirwaySolver? _graduatedAirwaySolver;
    private SafetyTorchState _graduatedTorchState = SafetyTorchState.BurningBright;
    private CagedCanaryState _graduatedCanaryState = CagedCanaryState.Calm;

    // 6. DfNecromancyCoreEngine (superseding DfNecromancyEngine)
    private readonly DfReanimatedThrall[] _graduatedThermalThralls = new DfReanimatedThrall[GraduatedThermalThrallCount];
    private DfBodyPartAnatomy _graduatedThrallTargetDummy;
    private DfWoundOutcome _graduatedLastThrallWoundOutcome;

    // 7. DualContourMesh + VoxelChunk projection (0-byte steady-state GC)
    private VoxelChunk? _graduatedThermalChamberChunk;
    private DualContourMesher? _graduatedThermalDcMesher;
    private ChunkMeshData? _graduatedThermalChunkMesh;
    private DualContourMesh? _graduatedThermalDualContourMesh;
    private int _graduatedLastObservedObsidianCount;
    private int _graduatedLastObservedExplosionCount;

    // Pre-allocated Godot upload buffers (0-byte steady-state GC)
    private GVector3[] _graduatedThermalVerts = Array.Empty<GVector3>();
    private GVector3[] _graduatedThermalNorms = Array.Empty<GVector3>();
    private GColor[] _graduatedThermalColors = Array.Empty<GColor>();
    private GVector2[] _graduatedThermalUvs = Array.Empty<GVector2>();
    private int[] _graduatedThermalIndices = Array.Empty<int>();
    private readonly global::Godot.Collections.Array _graduatedThermalMeshArrays = CreateGraduatedThermalArrayBuffer();

    // Anchor & render snapshot state
    private SVector3 _graduatedThermalAnchor;
    private SVector3[] _graduatedThermalThrallPositions = new SVector3[GraduatedThermalThrallCount];
    private float[] _graduatedThermalThrallYaws = new float[GraduatedThermalThrallCount];
    private float[] _graduatedThermalThrallIntegrities = new float[GraduatedThermalThrallCount];
    private bool[] _graduatedThermalThrallDestroyed = new bool[GraduatedThermalThrallCount];

    // Godot Presentation Nodes (main thread only — zero BoxMesh/SphereMesh/CylinderMesh mockups)
    private Node3D? _graduatedThermalNecroRoot;
    private MeshInstance3D? _graduatedThermalDcMeshInstance;
    private Rid _graduatedThermalDcMeshRid;
    private StandardMaterial3D? _graduatedThermalDcMaterial;
    private readonly MeshInstance3D?[] _graduatedThermalThrallNodes = new MeshInstance3D?[GraduatedThermalThrallCount];
    private MeshInstance3D? _graduatedSafetyTorchNode;
    private MeshInstance3D? _graduatedCagedCanaryNode;
    private OmniLight3D? _graduatedThermalGlowLight;
    private OmniLight3D? _graduatedSafetyTorchLight;
    private Label3D? _graduatedThermalNecroLabel;

    private static ArrayMesh? _graduatedThrallHeadMesh;
    private static ArrayMesh? _graduatedThrallHandMesh;
    private static ArrayMesh? _graduatedSafetyTorchMesh;
    private static ArrayMesh? _graduatedCagedCanaryMesh;

    private static global::Godot.Collections.Array CreateGraduatedThermalArrayBuffer()
    {
        var arr = new global::Godot.Collections.Array();
        arr.Resize((int)Mesh.ArrayType.Max);
        return arr;
    }

    /// <summary>Latest <see cref="SafetyTorchState"/> evaluated by the graduated <see cref="ThermalStackAirwaySolver"/>.</summary>
    public SafetyTorchState GraduatedSafetyTorchState => _graduatedTorchState;

    /// <summary>Latest <see cref="CagedCanaryState"/> evaluated by the graduated <see cref="ThermalStackAirwaySolver"/>.</summary>
    public CagedCanaryState GraduatedCagedCanaryState => _graduatedCanaryState;

    /// <summary>
    /// Initializes all 7 graduated Phase C1 systems (GeothermalThermodynamicsEngine, VoxelThermalState,
    /// PhaseChangeRule, SteamExplosionEvent, ThermalStackAirwaySolver, DfNecromancyCoreEngine, DualContourMesh)
    /// anchored procedurally near the world shelter.
    /// </summary>
    public void InitGraduatedThermalNecro()
    {
        lock (_graduatedThermalNecroLock)
        {
            int anchorX = (int)MathF.Floor(_shelterCenterPos.X) - 24;
            int anchorZ = (int)MathF.Floor(_shelterCenterPos.Z) + 18;
            int anchorY = _stratigraphy != null
                ? _stratigraphy.GetSurfaceElevation(anchorX, anchorZ) + 1
                : (int)MathF.Floor(_shelterCenterPos.Y);

            _graduatedThermalAnchor = new SVector3(anchorX, anchorY, anchorZ);

            // 1-4. Seed 3D Geothermal chamber (Basalt floor, Magma core, Water seepage, Granite overhang)
            _graduatedGeothermalEngine = new GeothermalThermodynamicsEngine(
                GraduatedThermalDimX,
                GraduatedThermalDimY,
                GraduatedThermalDimZ);

            SeedGeothermalChamber(_graduatedGeothermalEngine);
            _graduatedLastSteamExplosion = default;
            _graduatedSteamFlashIntensity = 0.0f;
            _graduatedPeakChamberTempK = 1380.0f;
            _graduatedLatestPhaseTransition = default;

            // 5. Initialize ThermalStackAirwaySolver (10Hz stack pressure & choke-damp solver)
            _graduatedAirwaySolver = new ThermalStackAirwaySolver(
                hearthTempK: 820.0f,
                ambientTempK: 293.15f,
                chimneyHeightM: 55.0f);
            _graduatedAirwaySolver.SetBreachCount(0);
            _graduatedTorchState = _graduatedAirwaySolver.EvaluateTorchState(
                anchorX, anchorY - 22.0f, anchorZ,
                anchorX, anchorY, anchorZ);
            _graduatedCanaryState = _graduatedAirwaySolver.EvaluateCanaryState(
                anchorX + 2.0f, anchorY, anchorZ + 2.0f,
                anchorX, anchorY, anchorZ);

            // 6. Initialize DfNecromancyCoreEngine thralls (Severed Head + Severed Hand)
            var headPart = DfBodyPartAnatomy.CreateStandardHumanoidLimb(partId: 1, parentPartId: 0);
            var handPart = DfBodyPartAnatomy.CreateStandardHumanoidLimb(partId: 4, parentPartId: 3);
            _graduatedThrallTargetDummy = DfBodyPartAnatomy.CreateStandardHumanoidLimb(partId: 4, parentPartId: 2);
            _graduatedLastThrallWoundOutcome = default;

            if (DfNecromancyCoreEngine.CanReanimateLimb(in headPart, 0.0030f))
            {
                _graduatedThermalThralls[0] = DfNecromancyCoreEngine.ReanimateLimb(
                    thrallId: 9101u,
                    sourcePawnId: 7001u,
                    in headPart,
                    position: new SVector3(anchorX + 2.0f, anchorY + 1.0f, anchorZ - 2.0f),
                    massKg: 4.2f,
                    volumeM3: 0.0030f,
                    speedMultiplier: 1.0f,
                    durabilityMultiplier: 1.25f);
            }

            if (DfNecromancyCoreEngine.CanReanimateLimb(in handPart, 0.0012f))
            {
                _graduatedThermalThralls[1] = DfNecromancyCoreEngine.ReanimateLimb(
                    thrallId: 9102u,
                    sourcePawnId: 7002u,
                    in handPart,
                    position: new SVector3(anchorX + 9.0f, anchorY + 1.0f, anchorZ + 10.0f),
                    massKg: 1.1f,
                    volumeM3: 0.0012f,
                    speedMultiplier: 1.15f,
                    durabilityMultiplier: 1.10f);
            }

            SyncThrallRenderStateLocked();

            // 7. Initialize DualContourMesh + VoxelChunk projection
            _graduatedThermalChamberChunk = new VoxelChunk(new ChunkCoord(anchorX >> 4, anchorY >> 4, anchorZ >> 4));
            _graduatedThermalDcMesher = new DualContourMesher(stratigraphy: null)
            {
                EnableAdaptiveOctreeCollapse = false,
                EnableMicroVoxelDetail = false
            };
            _graduatedThermalChunkMesh = new ChunkMeshData(initialVertexCapacity: 2048, initialIndexCapacity: 4096);
            _graduatedThermalDualContourMesh = new DualContourMesh();
            _graduatedLastObservedObsidianCount = -1;
            _graduatedLastObservedExplosionCount = -1;

            RebuildThermalDualContourMeshLocked();
            _graduatedThermalMeshDirty = true;
            _graduatedThermalNecroInitialized = true;
        }
    }

    /// <summary>
    /// Advances all 7 graduated Phase C1 systems on the 60Hz simulation loop
    /// with 0-byte steady-state GC allocations.
    /// </summary>
    public void StepGraduatedThermalNecro(ulong microTick)
    {
        if (!_graduatedThermalNecroInitialized)
        {
            InitGraduatedThermalNecro();
        }

        lock (_graduatedThermalNecroLock)
        {
            if (_graduatedGeothermalEngine == null ||
                _graduatedAirwaySolver == null ||
                _graduatedThermalDualContourMesh == null)
            {
                return;
            }

            // 1. Step 3D Fourier Geothermal Thermodynamics, Buoyant Magma Convection & PhaseChangeRule
            _graduatedGeothermalEngine.Step(microTick);

            // Periodic deterministic water seepage droplet onto magma rim so hydrothermal reactions continue naturally
            if (microTick > 0 && (microTick % 360UL) == 0UL && _graduatedGeothermalEngine.ActiveWaterCells == 0)
            {
                int wx = 4 + (int)((microTick / 360UL) % 4UL);
                int wz = 5 + (int)((microTick / 720UL) % 3UL);
                _graduatedGeothermalEngine.SetCell(wx, 3, wz, MaterialId.LiquidWater, 293.15f);
            }

            // Inspect focal thermal cell via VoxelThermalState + PhaseChangeRule
            ref readonly VoxelThermalState focalCell = ref _graduatedGeothermalEngine.GetCell(5, 2, 5);
            _graduatedPeakChamberTempK = MathF.Max(focalCell.TemperatureKelvin, 350.0f);
            if (PhaseChangeRule.EvaluatePhaseChange(in focalCell, out var transition))
            {
                _graduatedLatestPhaseTransition = transition;
            }

            // 2. Consume SteamExplosionEvent span (0-byte GC)
            ReadOnlySpan<SteamExplosionEvent> explosions = _graduatedGeothermalEngine.GetRecentExplosions();
            _graduatedSteamFlashIntensity = MathF.Max(0.0f, _graduatedSteamFlashIntensity - 0.045f);
            if (explosions.Length > 0)
            {
                _graduatedLastSteamExplosion = explosions[explosions.Length - 1];
                _graduatedSteamFlashIntensity = Math.Clamp(_graduatedLastSteamExplosion.PressureKPa / 1500.0f, 0.5f, 2.5f);

                // Kinetic blast shockwave can strike nearby necromantic thralls
                SVector3 worldBlastPos = _graduatedThermalAnchor + _graduatedLastSteamExplosion.Position;
                for (int i = 0; i < _graduatedThermalThralls.Length; i++)
                {
                    ref var thrall = ref _graduatedThermalThralls[i];
                    if (!thrall.IsActive || thrall.IsDestroyed) continue;
                    float distSq = SVector3.DistanceSquared(thrall.Position, worldBlastPos);
                    if (distSq < 36.0f)
                    {
                        float shockForceN = _graduatedLastSteamExplosion.PressureKPa * 4.5f;
                        DfNecromancyCoreEngine.ApplyKineticStrikeToThrall(
                            ref thrall,
                            strikeForceN: shockForceN,
                            contactAreaMm2: 180.0f,
                            sharpness: 0.35f,
                            out _);
                    }
                }
            }

            // 3. Step ThermalStackAirwaySolver (10Hz tier inside 60Hz loop), coupled to geothermal hearth heat
            _graduatedAirwaySolver.HearthTemperatureKelvin = Math.Clamp(
                _graduatedPeakChamberTempK + (_graduatedSteamFlashIntensity * 120.0f),
                450.0f,
                1600.0f);

            if ((microTick % 60UL) == 0UL && _voxelWorld != null)
            {
                _graduatedAirwaySolver.ScanVoxelChimneyBreaches(
                    _voxelWorld,
                    (int)_graduatedThermalAnchor.X,
                    (int)_graduatedThermalAnchor.Y,
                    (int)_graduatedThermalAnchor.Z);
            }

            _graduatedAirwaySolver.StepMicroTick(microTick);

            _graduatedTorchState = _graduatedAirwaySolver.EvaluateTorchState(
                _graduatedThermalAnchor.X + 2.0f,
                _graduatedThermalAnchor.Y - 22.0f,
                _graduatedThermalAnchor.Z + 1.0f,
                _graduatedThermalAnchor.X,
                _graduatedThermalAnchor.Y,
                _graduatedThermalAnchor.Z);
            _graduatedCanaryState = _graduatedAirwaySolver.EvaluateCanaryState(
                _graduatedThermalAnchor.X + 3.0f,
                _graduatedThermalAnchor.Y,
                _graduatedThermalAnchor.Z + 2.0f,
                _graduatedThermalAnchor.X,
                _graduatedThermalAnchor.Y,
                _graduatedThermalAnchor.Z);

            // 4. Step DfNecromancyCoreEngine thralls around the geothermal rim & evaluate anatomical strike
            SVector3 patrolTarget = _graduatedThermalAnchor + new SVector3(
                6.0f + MathF.Sin(microTick * 0.03f) * 3.5f,
                1.0f,
                6.0f + MathF.Cos(microTick * 0.03f) * 3.5f);

            for (int i = 0; i < _graduatedThermalThralls.Length; i++)
            {
                ref var thrall = ref _graduatedThermalThralls[i];
                if (!thrall.IsActive || thrall.IsDestroyed) continue;

                // Use hero position if close, otherwise patrol the obsidian quench basin
                SVector3 target = (_heroKinematicBody.Position != SVector3.Zero &&
                                   SVector3.DistanceSquared(_heroKinematicBody.Position, thrall.Position) < 256.0f)
                    ? _heroKinematicBody.Position
                    : patrolTarget;

                if (_voxelWorld != null)
                {
                    DfNecromancyCoreEngine.StepThrallMicroTick(ref thrall, _voxelWorld, in target, microTick, out bool meleeStrike);
                    if (meleeStrike)
                    {
                        _graduatedLastThrallWoundOutcome = DfNecromancyCoreEngine.ExecuteThrallStrike(in thrall, ref _graduatedThrallTargetDummy);
                    }
                }
                else
                {
                    DfNecromancyCoreEngine.StepThrall(ref thrall, target);
                }
            }

            SyncThrallRenderStateLocked();

            // 5. Rebuild DualContourMesh when geothermal phase transitions alter solid geometry (or at 2Hz for thermal colors)
            bool phaseChanged = _graduatedGeothermalEngine.TotalQuenchedObsidian != _graduatedLastObservedObsidianCount ||
                                _graduatedGeothermalEngine.TotalSteamExplosions != _graduatedLastObservedExplosionCount;
            if (phaseChanged || (microTick % 30UL) == 0UL)
            {
                RebuildThermalDualContourMeshLocked();
                _graduatedThermalMeshDirty = true;
            }
        }
    }

    /// <summary>
    /// Renders the graduated geothermal DualContourMesh, Safety Torch, Caged Canary,
    /// and Necromantic Thralls on the Godot main thread using authentic voxel meshes and RenderingServer RIDs
    /// (zero BoxMesh/SphereMesh/CylinderMesh mockups).
    /// </summary>
    public void RenderGraduatedThermalNecro()
    {
        if (!_graduatedThermalNecroInitialized || !IsInsideTree())
        {
            return;
        }

        if (System.Environment.CurrentManagedThreadId != _mainThreadId)
        {
            Callable.From(RenderGraduatedThermalNecro).CallDeferred();
            return;
        }

        EnsureGraduatedThermalNecroNodes();

        lock (_graduatedThermalNecroLock)
        {
            if (_graduatedThermalNecroRoot != null)
            {
                _graduatedThermalNecroRoot.Position = new GVector3(
                    _graduatedThermalAnchor.X,
                    _graduatedThermalAnchor.Y,
                    _graduatedThermalAnchor.Z);
            }

            if (_graduatedThermalMeshDirty &&
                _graduatedThermalDualContourMesh != null &&
                _graduatedThermalDcMeshInstance != null &&
                IsInstanceValid(_graduatedThermalDcMeshInstance))
            {
                UploadThermalDualContourMesh(_graduatedThermalDualContourMesh);
                _graduatedThermalMeshDirty = false;
            }

            for (int i = 0; i < GraduatedThermalThrallCount; i++)
            {
                var node = _graduatedThermalThrallNodes[i];
                if (node == null || !IsInstanceValid(node)) continue;

                bool destroyed = _graduatedThermalThrallDestroyed[i];
                node.Visible = !destroyed;
                if (!destroyed)
                {
                    SVector3 pos = _graduatedThermalThrallPositions[i];
                    node.Position = new GVector3(pos.X, pos.Y, pos.Z);
                    node.Rotation = new GVector3(0.0f, _graduatedThermalThrallYaws[i], 0.0f);
                    float integrityScale = 0.7f + (0.3f * _graduatedThermalThrallIntegrities[i]);
                    node.Scale = new GVector3(integrityScale, integrityScale, integrityScale);
                }
            }

            // Modulate Safety Torch tilt & flame light from ThermalStackAirwaySolver
            if (_graduatedSafetyTorchNode != null && IsInstanceValid(_graduatedSafetyTorchNode))
            {
                float tiltAngle = _graduatedTorchState == SafetyTorchState.TiltingWithDraft ? 0.35f : 0.0f;
                _graduatedSafetyTorchNode.Rotation = new GVector3(0.0f, 0.0f, tiltAngle);
            }

            if (_graduatedSafetyTorchLight != null && IsInstanceValid(_graduatedSafetyTorchLight))
            {
                _graduatedSafetyTorchLight.LightEnergy = _graduatedTorchState switch
                {
                    SafetyTorchState.BurningBright => 2.2f,
                    SafetyTorchState.TiltingWithDraft => 1.6f,
                    _ => 0.0f
                };
                _graduatedSafetyTorchLight.LightColor = _graduatedTorchState == SafetyTorchState.TiltingWithDraft
                    ? new GColor(1.0f, 0.68f, 0.28f)
                    : new GColor(1.0f, 0.82f, 0.42f);
            }

            // Modulate Caged Canary posture from CagedCanaryState
            if (_graduatedCagedCanaryNode != null && IsInstanceValid(_graduatedCagedCanaryNode))
            {
                float wobble = _graduatedCanaryState switch
                {
                    CagedCanaryState.Distressed => 0.45f,
                    CagedCanaryState.Wobbling => 0.22f,
                    CagedCanaryState.Singing => 0.06f,
                    _ => 0.0f
                };
                _graduatedCagedCanaryNode.Rotation = new GVector3(wobble, 0.0f, wobble * 0.5f);
            }

            // Modulate geothermal glow light on SteamExplosionEvent bursts
            if (_graduatedThermalGlowLight != null && IsInstanceValid(_graduatedThermalGlowLight))
            {
                _graduatedThermalGlowLight.LightEnergy = 1.4f + (_graduatedSteamFlashIntensity * 3.0f);
                _graduatedThermalGlowLight.LightColor = _graduatedSteamFlashIntensity > 0.25f
                    ? new GColor(0.95f, 0.88f, 0.72f)
                    : new GColor(1.0f, 0.38f, 0.08f);
            }

            if (_graduatedThermalNecroLabel != null &&
                IsInstanceValid(_graduatedThermalNecroLabel) &&
                _graduatedGeothermalEngine != null &&
                _graduatedAirwaySolver != null)
            {
                _graduatedThermalNecroLabel.Text =
                    $"Geothermal Obsidian:{_graduatedGeothermalEngine.TotalQuenchedObsidian} Steam:{_graduatedGeothermalEngine.TotalSteamExplosions} ({_graduatedGeothermalEngine.PeakSteamPressureKPa:F0}kPa)\n" +
                    $"Airway dP:{_graduatedAirwaySolver.StackPressurePa:F1}Pa v:{_graduatedAirwaySolver.DraftVelocityMs:F2}m/s CO2:{_graduatedAirwaySolver.SumpChokeDampConcentration:P0} Torch:{_graduatedTorchState} Canary:{_graduatedCanaryState}\n" +
                    $"Thralls:{(_graduatedThermalThrallDestroyed[0] ? 0 : 1) + (_graduatedThermalThrallDestroyed[1] ? 0 : 1)}/2 LastWoundLayer:{_graduatedLastThrallWoundOutcome.PenetratedLayerIndex} DCVerts:{_graduatedThermalDualContourMesh?.VertexCount ?? 0}";
            }
        }
    }

    private static void SeedGeothermalChamber(GeothermalThermodynamicsEngine engine)
    {
        for (int z = 2; z < 10; z++)
        {
            for (int x = 2; x < 10; x++)
            {
                engine.SetCell(x, 0, z, MaterialId.RockBasalt, 620.0f);
                engine.SetCell(x, 1, z, MaterialId.RockBasalt, 780.0f);
            }
        }

        // Molten magma core
        for (int z = 4; z < 8; z++)
        {
            for (int x = 4; x < 8; x++)
            {
                engine.SetCell(x, 1, z, MaterialId.LiquidMagma, 1420.0f);
                engine.SetCell(x, 2, z, MaterialId.LiquidMagma, 1360.0f);
            }
        }

        // Seeping water pocket contacting magma + brittle granite overhang above
        for (int z = 4; z < 7; z++)
        {
            engine.SetCell(3, 2, z, MaterialId.LiquidWater, 293.15f);
            engine.SetCell(3, 3, z, MaterialId.RockGranite, 320.0f);
            engine.SetCell(4, 4, z, MaterialId.RockGranite, 340.0f);
        }
    }

    private void SyncThrallRenderStateLocked()
    {
        for (int i = 0; i < GraduatedThermalThrallCount; i++)
        {
            ref readonly var thrall = ref _graduatedThermalThralls[i];
            _graduatedThermalThrallPositions[i] = thrall.Position;
            _graduatedThermalThrallYaws[i] = thrall.HeadingRadians;
            _graduatedThermalThrallIntegrities[i] = thrall.StructuralIntegrity;
            _graduatedThermalThrallDestroyed[i] = thrall.IsDestroyed || !thrall.IsActive;
        }
    }

    private void RebuildThermalDualContourMeshLocked()
    {
        if (_graduatedGeothermalEngine == null ||
            _graduatedThermalChamberChunk == null ||
            _graduatedThermalDcMesher == null ||
            _graduatedThermalChunkMesh == null ||
            _graduatedThermalDualContourMesh == null)
        {
            return;
        }

        for (int y = 0; y < GraduatedThermalDimY; y++)
        {
            for (int z = 0; z < GraduatedThermalDimZ; z++)
            {
                for (int x = 0; x < GraduatedThermalDimX; x++)
                {
                    ref readonly VoxelThermalState cell = ref _graduatedGeothermalEngine.GetCell(x, y, z);
                    if (cell.Material == MaterialId.None)
                    {
                        _graduatedThermalChamberChunk.SetVoxel(x, y, z, CoreVoxel.Air);
                    }
                    else
                    {
                        VoxelFlags flags = cell.IsLiquid ? VoxelFlags.Fluid : VoxelFlags.Solid;
                        if (cell.Material == MaterialId.LiquidMagma) flags |= VoxelFlags.Emissive;
                        ushort tempK = (ushort)Math.Clamp((int)MathF.Round(cell.TemperatureKelvin), 0, 65000);
                        byte bio = cell.Material == MaterialId.LiquidMagma ? (byte)200 : (byte)0;
                        byte fluidVol = cell.IsLiquid ? (byte)220 : (byte)0;
                        _graduatedThermalChamberChunk.SetVoxel(
                            x, y, z,
                            new CoreVoxel(cell.Material, tempK, bio, flags, 0, fluidVol));
                    }
                }
            }
        }

        _graduatedThermalDcMesher.GenerateMesh(_graduatedThermalChamberChunk, _graduatedThermalChunkMesh);
        _graduatedThermalDualContourMesh.PopulateFromChunkMesh(_graduatedThermalChunkMesh, MaterialId.RockObsidian);

        // Stamp live VoxelThermalState temperature & material onto DualContourVertex entries
        int vCount = _graduatedThermalDualContourMesh.VertexCount;
        var verts = _graduatedThermalDualContourMesh.Vertices;
        for (int i = 0; i < vCount; i++)
        {
            ref DualContourVertex v = ref verts[i];
            int cx = Math.Clamp((int)MathF.Floor(v.Position.X), 0, GraduatedThermalDimX - 1);
            int cy = Math.Clamp((int)MathF.Floor(v.Position.Y), 0, GraduatedThermalDimY - 1);
            int cz = Math.Clamp((int)MathF.Floor(v.Position.Z), 0, GraduatedThermalDimZ - 1);
            ref readonly VoxelThermalState thermal = ref _graduatedGeothermalEngine.GetCell(cx, cy, cz);
            v.TemperatureK = (ushort)Math.Clamp((int)MathF.Round(thermal.TemperatureKelvin), 0, 65000);
            if (thermal.Material != MaterialId.None)
            {
                v.MaterialId = (ushort)thermal.Material;
            }
        }

        _graduatedLastObservedObsidianCount = _graduatedGeothermalEngine.TotalQuenchedObsidian;
        _graduatedLastObservedExplosionCount = _graduatedGeothermalEngine.TotalSteamExplosions;
    }

    private void EnsureGraduatedThermalNecroNodes()
    {
        if (_graduatedThermalNecroRoot == null || !IsInstanceValid(_graduatedThermalNecroRoot))
        {
            _graduatedThermalNecroRoot = new Node3D
            {
                Name = "GraduatedThermalNecroRoot",
                Position = new GVector3(_graduatedThermalAnchor.X, _graduatedThermalAnchor.Y, _graduatedThermalAnchor.Z)
            };
            AddChild(_graduatedThermalNecroRoot);
        }

        if (_graduatedThermalDcMaterial == null)
        {
            _graduatedThermalDcMaterial = new StandardMaterial3D
            {
                VertexColorUseAsAlbedo = true,
                Roughness = 0.68f,
                CullMode = BaseMaterial3D.CullModeEnum.Back
            };
        }

        if (_graduatedThermalDcMeshInstance == null || !IsInstanceValid(_graduatedThermalDcMeshInstance))
        {
            _graduatedThermalDcMeshInstance = new MeshInstance3D
            {
                Name = "GraduatedThermalDualContourMesh",
                Position = GVector3.Zero
            };
            _graduatedThermalNecroRoot.AddChild(_graduatedThermalDcMeshInstance);
        }

        // Authentic micro-voxel thrall meshes from CreatureMicroVoxelSculptor
        for (int i = 0; i < GraduatedThermalThrallCount; i++)
        {
            if (_graduatedThermalThrallNodes[i] != null && IsInstanceValid(_graduatedThermalThrallNodes[i])) continue;

            ArrayMesh thrallMesh = i == 0
                ? (_graduatedThrallHeadMesh ??= VoxelToolMeshBuilder.BuildMesh(
                    CreatureMicroVoxelSculptor.BuildCreatureModel(CreatureSpeciesId.ThrallSeveredHead)))
                : (_graduatedThrallHandMesh ??= VoxelToolMeshBuilder.BuildMesh(
                    CreatureMicroVoxelSculptor.BuildCreatureModel(CreatureSpeciesId.ThrallSeveredHand)));

            var mat = VoxelToolMeshBuilder.CreateMaterial();
            mat.CullMode = BaseMaterial3D.CullModeEnum.Back;

            var node = new MeshInstance3D
            {
                Name = $"GraduatedThermalThrall_{i}",
                Mesh = thrallMesh,
                MaterialOverride = mat
            };
            AddChild(node);
            _graduatedThermalThrallNodes[i] = node;
        }

        if (_graduatedSafetyTorchNode == null || !IsInstanceValid(_graduatedSafetyTorchNode))
        {
            _graduatedSafetyTorchMesh ??= VoxelToolMeshBuilder.BuildMesh(BuildSafetyTorchMicroVoxels());
            var torchMat = VoxelToolMeshBuilder.CreateMaterial();
            torchMat.CullMode = BaseMaterial3D.CullModeEnum.Back;

            _graduatedSafetyTorchNode = new MeshInstance3D
            {
                Name = "GraduatedSafetyTorch",
                Mesh = _graduatedSafetyTorchMesh,
                MaterialOverride = torchMat,
                Position = new GVector3(1.5f, 1.5f, 1.5f)
            };
            _graduatedThermalNecroRoot.AddChild(_graduatedSafetyTorchNode);

            _graduatedSafetyTorchLight = new OmniLight3D
            {
                Name = "GraduatedSafetyTorchLight",
                Position = new GVector3(0.0f, 0.52f, 0.0f),
                OmniRange = 7.0f,
                LightEnergy = 2.0f,
                LightColor = new GColor(1.0f, 0.82f, 0.42f)
            };
            _graduatedSafetyTorchNode.AddChild(_graduatedSafetyTorchLight);
        }

        if (_graduatedCagedCanaryNode == null || !IsInstanceValid(_graduatedCagedCanaryNode))
        {
            _graduatedCagedCanaryMesh ??= VoxelToolMeshBuilder.BuildMesh(BuildCagedCanaryMicroVoxels());
            var canaryMat = VoxelToolMeshBuilder.CreateMaterial();
            canaryMat.CullMode = BaseMaterial3D.CullModeEnum.Back;

            _graduatedCagedCanaryNode = new MeshInstance3D
            {
                Name = "GraduatedCagedCanary",
                Mesh = _graduatedCagedCanaryMesh,
                MaterialOverride = canaryMat,
                Position = new GVector3(2.5f, 1.6f, 1.5f)
            };
            _graduatedThermalNecroRoot.AddChild(_graduatedCagedCanaryNode);
        }

        if (_graduatedThermalGlowLight == null || !IsInstanceValid(_graduatedThermalGlowLight))
        {
            _graduatedThermalGlowLight = new OmniLight3D
            {
                Name = "GraduatedGeothermalGlowLight",
                Position = new GVector3(6.0f, 4.5f, 6.0f),
                OmniRange = 14.0f,
                LightEnergy = 1.6f,
                LightColor = new GColor(1.0f, 0.38f, 0.08f)
            };
            _graduatedThermalNecroRoot.AddChild(_graduatedThermalGlowLight);
        }

        if (_graduatedThermalNecroLabel == null || !IsInstanceValid(_graduatedThermalNecroLabel))
        {
            _graduatedThermalNecroLabel = new Label3D
            {
                Name = "GraduatedThermalNecroTelemetry",
                Position = new GVector3(6.0f, 6.5f, 6.0f),
                Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
                PixelSize = 0.015f,
                Modulate = new GColor(0.95f, 0.90f, 0.78f)
            };
            _graduatedThermalNecroRoot.AddChild(_graduatedThermalNecroLabel);
        }
    }

    private void UploadThermalDualContourMesh(DualContourMesh dcMesh)
    {
        int vCount = dcMesh.VertexCount;
        int iCount = dcMesh.IndexCount;
        if (vCount <= 0 || iCount <= 0)
        {
            if (_graduatedThermalDcMeshRid.IsValid) RenderingServer.MeshClear(_graduatedThermalDcMeshRid);
            RenderingServer.InstanceSetBase(_graduatedThermalDcMeshInstance!.GetInstance(), default);
            return;
        }

        if (_graduatedThermalVerts.Length < vCount)
        {
            int cap = Math.Max(vCount, Math.Max(256, _graduatedThermalVerts.Length * 2));
            _graduatedThermalVerts = new GVector3[cap];
            _graduatedThermalNorms = new GVector3[cap];
            _graduatedThermalColors = new GColor[cap];
            _graduatedThermalUvs = new GVector2[cap];
        }

        if (_graduatedThermalIndices.Length < iCount)
        {
            int cap = Math.Max(iCount, Math.Max(512, _graduatedThermalIndices.Length * 2));
            _graduatedThermalIndices = new int[cap];
        }

        ReadOnlySpan<DualContourVertex> verts = dcMesh.VertexSpan;
        for (int i = 0; i < vCount; i++)
        {
            ref readonly DualContourVertex v = ref verts[i];
            _graduatedThermalVerts[i] = new GVector3(v.Position.X, v.Position.Y, v.Position.Z);
            _graduatedThermalNorms[i] = new GVector3(v.Normal.X, v.Normal.Y, v.Normal.Z);
            _graduatedThermalUvs[i] = new GVector2(v.UV.X, v.UV.Y);
            _graduatedThermalColors[i] = ComputeThermalVertexColor((MaterialId)v.MaterialId, v.TemperatureK);
        }

        dcMesh.IndexSpan.CopyTo(_graduatedThermalIndices.AsSpan(0, iCount));

        if (!_graduatedThermalDcMeshRid.IsValid) _graduatedThermalDcMeshRid = RenderingServer.MeshCreate();
        else RenderingServer.MeshClear(_graduatedThermalDcMeshRid);

        _graduatedThermalMeshArrays[(int)Mesh.ArrayType.Vertex] = Variant.CreateFrom(_graduatedThermalVerts.AsSpan(0, vCount));
        _graduatedThermalMeshArrays[(int)Mesh.ArrayType.Normal] = Variant.CreateFrom(_graduatedThermalNorms.AsSpan(0, vCount));
        _graduatedThermalMeshArrays[(int)Mesh.ArrayType.Color] = Variant.CreateFrom(_graduatedThermalColors.AsSpan(0, vCount));
        _graduatedThermalMeshArrays[(int)Mesh.ArrayType.TexUV] = Variant.CreateFrom(_graduatedThermalUvs.AsSpan(0, vCount));
        _graduatedThermalMeshArrays[(int)Mesh.ArrayType.Index] = Variant.CreateFrom(_graduatedThermalIndices.AsSpan(0, iCount));

        RenderingServer.MeshAddSurfaceFromArrays(_graduatedThermalDcMeshRid, RenderingServer.PrimitiveType.Triangles, _graduatedThermalMeshArrays);
        ClearGraduatedThermalArraySlots(_graduatedThermalMeshArrays);

        RenderingServer.InstanceSetBase(_graduatedThermalDcMeshInstance!.GetInstance(), _graduatedThermalDcMeshRid);
        _graduatedThermalDcMeshInstance.MaterialOverride = _graduatedThermalDcMaterial;
    }

    private static GColor ComputeThermalVertexColor(MaterialId material, ushort tempK)
    {
        float heat01 = Math.Clamp((tempK - 400.0f) / 1000.0f, 0.0f, 1.0f);
        return material switch
        {
            MaterialId.LiquidMagma => new GColor(1.0f, 0.35f + 0.45f * heat01, 0.06f),
            MaterialId.RockObsidian => new GColor(0.14f + 0.25f * heat01, 0.11f + 0.08f * heat01, 0.22f),
            MaterialId.LiquidWater => new GColor(0.16f, 0.55f, 0.88f),
            MaterialId.RockGranite => new GColor(0.48f + 0.28f * heat01, 0.44f + 0.10f * heat01, 0.42f),
            _ => new GColor(0.26f + 0.35f * heat01, 0.25f + 0.12f * heat01, 0.28f)
        };
    }

    private static void ClearGraduatedThermalArraySlots(global::Godot.Collections.Array arrays)
    {
        arrays[(int)Mesh.ArrayType.Vertex] = default;
        arrays[(int)Mesh.ArrayType.Normal] = default;
        arrays[(int)Mesh.ArrayType.Color] = default;
        arrays[(int)Mesh.ArrayType.TexUV] = default;
        arrays[(int)Mesh.ArrayType.Index] = default;
    }

    private static ToolMicroVoxel[] BuildSafetyTorchMicroVoxels() =>
    [
        new ToolMicroVoxel(new SVector3(0f, 0.18f, 0f), new SVector3(0.08f, 0.36f, 0.08f), 0xFF6B4226u, MaterialId.WoodOak, 0x04),
        new ToolMicroVoxel(new SVector3(0f, 0.39f, 0f), new SVector3(0.11f, 0.08f, 0.11f), 0xFF3A3E45u, MaterialId.MetalIron),
        new ToolMicroVoxel(new SVector3(0f, 0.48f, 0f), new SVector3(0.09f, 0.12f, 0.09f), 0xFFFFB030u, MaterialId.RockBituminousCoal)
    ];

    private static ToolMicroVoxel[] BuildCagedCanaryMicroVoxels() =>
    [
        new ToolMicroVoxel(new SVector3(0f, 0.02f, 0f), new SVector3(0.22f, 0.04f, 0.22f), 0xFF7D6334u, MaterialId.MetalBronze),
        new ToolMicroVoxel(new SVector3(0f, 0.24f, 0f), new SVector3(0.20f, 0.04f, 0.20f), 0xFF7D6334u, MaterialId.MetalBronze),
        new ToolMicroVoxel(new SVector3(0f, 0.12f, 0f), new SVector3(0.09f, 0.10f, 0.11f), 0xFFF2D230u, MaterialId.Bone),
        new ToolMicroVoxel(new SVector3(0f, 0.14f, 0.07f), new SVector3(0.03f, 0.03f, 0.04f), 0xFFE88420u, MaterialId.Bone)
    ];
}
