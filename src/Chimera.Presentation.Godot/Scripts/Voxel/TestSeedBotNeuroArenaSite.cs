using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using Chimera.Core.Ecology.Neuro;
using Chimera.Core.Macro.Geology;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Physics;
using Chimera.Core.Presentation;
using Chimera.Core.Voxels;
using Chimera.Presentation.Godot.World;
using Godot;
using GVector3 = Godot.Vector3;
using SVector2 = System.Numerics.Vector2;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.Voxel;

/// <summary>
/// Enclosed TEST SEED 3249654f4f44954 neuro-training &amp; biological imperatives arena (`bot_neuro_arena`).
/// Runs BiologicalImperativeNeuroEngine + DistilledPolicyWeights at 60Hz with discrete CW 3D micro-voxel rigs
/// (zero BoxMesh/CylinderMesh mockups, Law I/IV/V compliant).
/// </summary>
public partial class TestSeedBotNeuroArenaSite : Node3D
{
    public const int ArenaHalfExtent = 24;
    public const int ArenaWallHeight = 14;

    private BiologicalImperativeNeuroEngine? _engine;
    private IVoxelVolume? _voxelWorld;
    private GeologicalStratigraphyGenerator? _stratigraphy;
    private DistilledPolicyWeights _distilledPolicy = DistilledPolicyWeights.CreateDefault();
    private string _activeModelLabel = "Distilled-60Hz-Core";
    private bool _recordingDemo;
    private bool _siteBuilt;
    private readonly HashSet<string> _builtSiteIds = new(StringComparer.OrdinalIgnoreCase);
    private GVector3 _arenaCenter;
    private SVector3 _firePos;
    private SVector3 _foodPos;
    private ulong _tickCounter;

    private readonly KinematicBodyState[] _agentBodies = new KinematicBodyState[48];
    private readonly bool[] _agentBodyInitialized = new bool[48];
    private readonly KinematicBodyState[] _objectBodies = new KinematicBodyState[16];
    private readonly bool[] _objectBodyInitialized = new bool[16];

    private readonly List<Node3D> _agentNodes = new();
    private readonly List<Node3D> _objectNodes = new();
    private ArrayMesh? _humanoidMesh;
    private ArrayMesh? _bearMesh;
    private ArrayMesh? _wolfMesh;
    private ArrayMesh? _boulderMesh;
    private StandardMaterial3D? _voxelMat;

    public string TelemetrySummary { get; private set; } = "NeuroArena: Idle";

    public override void _Ready()
    {
        _voxelMat = new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true,
            Roughness = 0.78f,
            CullMode = BaseMaterial3D.CullModeEnum.Back
        };
        _humanoidMesh = BuildHumanoid3DVoxelMesh(new Color(0.24f, 0.70f, 0.88f), new Color(0.95f, 0.80f, 0.65f));
        _bearMesh = BuildQuadruped3DVoxelMesh(new Color(0.48f, 0.28f, 0.16f), new Color(0.32f, 0.18f, 0.10f), scaleX: 1.35f, scaleY: 1.20f, scaleZ: 1.45f);
        _wolfMesh = BuildQuadruped3DVoxelMesh(new Color(0.68f, 0.72f, 0.78f), new Color(0.45f, 0.48f, 0.54f), scaleX: 0.85f, scaleY: 0.85f, scaleZ: 1.05f);
        _boulderMesh = BuildBoulderVoxelMesh();

        // Reload previously distilled 60Hz Core policy if present on disk
        string policyFile = Path.GetFullPath(Path.Combine(ProjectSettings.GlobalizePath("res://"), "../../TESTS/distilled_policies/distilled_policy.json"));
        if (File.Exists(policyFile) && DistilledPolicyWeights.TryFromJson(File.ReadAllText(policyFile), out var loaded))
        {
            _distilledPolicy = loaded;
        }
    }

    public bool EnsureSiteBuilt(TestSiteDescriptor site, VoxelWorld world, GeologicalStratigraphyGenerator stratigraphy)
    {
        if (!_builtSiteIds.Add(site.Id)) return false;
        _siteBuilt = true;
        _voxelWorld = world;
        _stratigraphy = stratigraphy;

        var opts = TestSeedSiteRegistry.GetOptions(site.Id);
        int cx = site.WorldX;
        int cz = site.WorldZ;
        int surfY = stratigraphy.GetSurfaceElevation(cx, cz);
        int floorY = surfY - 5; // Partially sink the arena 5m into real TEST SEED terrain
        int wallTopY = surfY + 6;
        const int wallThickness = 3;

        // Open-top sunk 49x49 obsidian arena with 3m-thick walls embedded in real TEST SEED terrain
        for (int dx = -ArenaHalfExtent; dx <= ArenaHalfExtent; dx++)
        {
            for (int dz = -ArenaHalfExtent; dz <= ArenaHalfExtent; dz++)
            {
                int wx = cx + dx;
                int wz = cz + dz;
                bool isWall = Math.Abs(dx) >= ArenaHalfExtent - (wallThickness - 1) || Math.Abs(dz) >= ArenaHalfExtent - (wallThickness - 1);

                world.SetVoxel(wx, floorY, wz, Chimera.Core.Voxels.Voxel.CreateSolid(MaterialId.RockObsidian));
                for (int wy = floorY + 1; wy <= wallTopY + 8; wy++)
                {
                    if (isWall && wy <= wallTopY)
                    {
                        world.SetVoxel(wx, wy, wz, Chimera.Core.Voxels.Voxel.CreateSolid(MaterialId.RockObsidian));
                    }
                    else
                    {
                        world.SetVoxel(wx, wy, wz, Chimera.Core.Voxels.Voxel.Air);
                    }
                }
            }
        }

        // Interior lighting inside the sealed obsidian cube
        for (int lx = -12; lx <= 12; lx += 24)
        {
            for (int lz = -12; lz <= 12; lz += 24)
            {
                var light = new OmniLight3D
                {
                    LightEnergy = 2.6f,
                    OmniRange = 42.0f,
                    LightColor = new Color(1.0f, 0.94f, 0.86f),
                    Position = new GVector3(cx + lx + 0.5f, floorY + 22.0f, cz + lz + 0.5f)
                };
                AddChild(light);
            }
        }

        // Blazing thermal fire/magma hazard hearth inside the cube at (cx - 8, cz - 12)
        int fx = cx - 8;
        int fz = cz - 12;
        if (opts.EnableMagmaHazard)
        {
            world.SetVoxel(fx, floorY + 1, fz, Chimera.Core.Voxels.Voxel.CreateSolid(MaterialId.LiquidMagma));
        }

        // Forage stockpile inside the cube at (cx + 10, cz - 10)
        int px = cx + 10;
        int pz = cz - 10;
        world.SetVoxel(px, floorY + 1, pz, Chimera.Core.Voxels.Voxel.CreateSolid(MaterialId.WoodOak));
        world.SetVoxel(px + 1, floorY + 1, pz, Chimera.Core.Voxels.Voxel.CreateSolid(MaterialId.FloraPlumpHelmet));

        _arenaCenter = new GVector3(cx + 0.5f, floorY + 1.0f, cz + 0.5f);
        _firePos = new SVector3(fx + 0.5f, floorY + 1.0f, fz + 0.5f);
        _foodPos = new SVector3(px + 0.5f, floorY + 1.0f, pz + 0.5f);

        _engine ??= new BiologicalImperativeNeuroEngine(maxAgents: 48, maxObjects: 16);
        _engine.SetArenaBounds(
            cx - (ArenaHalfExtent - 4.0f),
            cx + (ArenaHalfExtent - 4.0f),
            cz - (ArenaHalfExtent - 4.0f),
            cz + (ArenaHalfExtent - 4.0f));
        ulong s = TestSeedSiteRegistry.CanonicalTestSeedHash ^ (ulong)site.Id.GetHashCode();

        float gyFallback = floorY + 1.0f;

        // Spawn configured Dwarves & Elves + LLM Bots loaded with distilled knowledge of all passed tests
        for (int d = 0; d < opts.DwarfNpcCount; d++)
        {
            float sx = cx - 5f + d * 1.8f, sz = cz - 3f;
            float sy = TryProbeGroundSurfaceY(_voxelWorld, sx, gyFallback, sz, 2, out float probeY) ? probeY : gyFallback;
            int idx = _engine.SpawnAgent(SpeciesArchetype.Humanoid, (d & 1) == 0 ? BiologicalSex.Male : BiologicalSex.Female, 32f + d * 4f, new SVector3(sx, sy, sz), s + (ulong)(10 + d), familyId: 1);
            if (idx >= 0 && opts.LoadDistilledKnowledge) _engine.GetAgent(idx).Genome.NeuralPolicy = _distilledPolicy;
            if (idx >= 0 && d == 0) BiologicalImperativeNeuroEngine.RecordImpactMemory(_engine.GetAgent(idx), MemoryStimulusKind.FireHazard, _firePos, -0.78f, 6.5f, 0, isLesson: true);
        }
        for (int e = 0; e < opts.ElfNpcCount; e++)
        {
            float sx = cx + 3f + e * 1.8f, sz = cz - 3f;
            float sy = TryProbeGroundSurfaceY(_voxelWorld, sx, gyFallback, sz, 2, out float probeY) ? probeY : gyFallback;
            int idx = _engine.SpawnAgent(SpeciesArchetype.Humanoid, (e & 1) == 0 ? BiologicalSex.Female : BiologicalSex.Male, 28f + e * 3f, new SVector3(sx, sy, sz), s + (ulong)(30 + e), familyId: 2);
            if (idx >= 0 && opts.LoadDistilledKnowledge) _engine.GetAgent(idx).Genome.NeuralPolicy = _distilledPolicy;
        }
        for (int b = 0; b < opts.LlmBotCount; b++)
        {
            float sx = cx - 1f + b * 2.0f, sz = cz + 1f;
            float sy = TryProbeGroundSurfaceY(_voxelWorld, sx, gyFallback, sz, 2, out float probeY) ? probeY : gyFallback;
            int idx = _engine.SpawnAgent(SpeciesArchetype.Humanoid, BiologicalSex.Female, 21f, new SVector3(sx, sy, sz), s + (ulong)(60 + b), familyId: 3);
            if (idx >= 0 && opts.LoadDistilledKnowledge) _engine.GetAgent(idx).Genome.NeuralPolicy = _distilledPolicy;
        }

        // Pushable boulders inside the cube
        float o1X = cx + 1.5f, o1Z = cz + 3.0f;
        float o2X = cx - 4.5f, o2Z = cz + 1.5f;
        float o3X = cx + 7.2f, o3Z = cz + 2.2f;
        float o1Y = TryProbeGroundSurfaceY(_voxelWorld, o1X, gyFallback, o1Z, 1, out float p1Y) ? p1Y : gyFallback;
        float o2Y = TryProbeGroundSurfaceY(_voxelWorld, o2X, gyFallback, o2Z, 1, out float p2Y) ? p2Y : gyFallback;
        float o3Y = TryProbeGroundSurfaceY(_voxelWorld, o3X, gyFallback, o3Z, 1, out float p3Y) ? p3Y : gyFallback;
        _engine.SpawnManipulableObject(new SVector3(o1X, o1Y, o1Z), massKg: 42f, radiusM: 0.65f);
        _engine.SpawnManipulableObject(new SVector3(o2X, o2Y, o2Z), massKg: 50f, radiusM: 0.65f);
        _engine.SpawnManipulableObject(new SVector3(o3X, o3Y, o3Z), massKg: 36f, radiusM: 0.65f);

        for (int k = 0; k < 20; k++)
        {
            StepArenaTick(GVector3.Zero);
        }

        return true;
    }

    public void UpdateFrame(float delta, GVector3 heroPos, GVector3 heroVel)
    {
        if (!_siteBuilt || _engine == null) return;

        StepArenaTick(heroVel);
        SyncVisualMeshes();

        if (_engine.AgentCount > 0)
        {
            var a0 = _engine.GetAgent(0);
            TelemetrySummary =
                $"Arena Agents: {_engine.AgentCount} (Model: {_activeModelLabel}) | " +
                $"Teacher Pain={a0.Somatic.PainSlider:F2}, Lessons={a0.LessonsTaughtCount} | " +
                $"DistilledSamples={_distilledPolicy.ObservedSamples}";
        }
    }

    private void StepArenaTick(GVector3 heroVel)
    {
        if (_engine == null) return;
        _tickCounter++;
        _engine.StepMicroTick(_tickCounter, _firePos, 1100.0f, _foodPos, TestSeedSiteRegistry.CanonicalTestSeedHash);

        // Follow real VoxelWorld terrain via AabbVoxelCollider + ground-surface probing and obstacle push-out around hearth
        for (int i = 0; i < _engine.AgentCount; i++)
        {
            var ag = _engine.GetAgent(i);
            float dxF = ag.Position.X - _firePos.X;
            float dzF = ag.Position.Z - _firePos.Z;
            float distSqF = dxF * dxF + dzF * dzF;
            float ax = ag.Position.X;
            float az = ag.Position.Z;
            if (distSqF < 1.6f && distSqF > 0.001f)
            {
                float inv = 1.3f / MathF.Sqrt(distSqF);
                ax = _firePos.X + dxF * inv;
                az = _firePos.Z + dzF * inv;
            }

            if (_voxelWorld != null && i < _agentBodies.Length)
            {
                if (!_agentBodyInitialized[i])
                {
                    float initY = TryProbeGroundSurfaceY(_voxelWorld, ax, ag.Position.Y, az, 2, out float groundY) ? groundY : ag.Position.Y;
                    _agentBodies[i] = new KinematicBodyState(
                        feetPosition: new SVector3(ax, initY, az),
                        halfExtents: new SVector3(0.32f, 0.85f, 0.32f));
                    _agentBodyInitialized[i] = true;
                }
                else
                {
                    StepBodyAgainstVoxelWorld(_voxelWorld, _stratigraphy, ref _agentBodies[i], ax, az, headroomVoxels: 2);
                }

                ag.Position = _agentBodies[i].Position;
                ag.Velocity = new SVector3(_agentBodies[i].Velocity.X, _agentBodies[i].Velocity.Y, _agentBodies[i].Velocity.Z);
            }
            else
            {
                ag.Position = new SVector3(ax, ag.Position.Y, az);
            }
        }

        // Step manipulable boulders against real VoxelWorld terrain
        var objs = _engine.Objects;
        for (int o = 0; o < objs.Length && o < _objectBodies.Length; o++)
        {
            ref readonly var obj = ref objs[o];
            if (_voxelWorld != null)
            {
                if (!_objectBodyInitialized[o])
                {
                    float initObjY = TryProbeGroundSurfaceY(_voxelWorld, obj.Position.X, obj.Position.Y, obj.Position.Z, 1, out float groundY) ? groundY : obj.Position.Y;
                    _objectBodies[o] = new KinematicBodyState(
                        feetPosition: new SVector3(obj.Position.X, initObjY, obj.Position.Z),
                        halfExtents: new SVector3(0.34f, 0.34f, 0.34f));
                    _objectBodyInitialized[o] = true;
                }
                else
                {
                    StepBodyAgainstVoxelWorld(_voxelWorld, _stratigraphy, ref _objectBodies[o], obj.Position.X, obj.Position.Z, headroomVoxels: 1);
                }
            }
        }

        // Player control policy distillation using real proximity sensors (0-byte steady-state GC)
        if (_recordingDemo && _engine.AgentCount > 0)
        {
            var refAgent = _engine.GetAgent(0);
            float distFire = SVector3.Distance(refAgent.Position, _firePos);
            float distFood = SVector3.Distance(refAgent.Position, _foodPos);
            float traumaProx = Math.Clamp(1.0f - distFire / 10.0f, 0f, 1f);
            float joyProx = Math.Clamp(1.0f - distFood / 10.0f, 0f, 1f);
            var obs = BiologicalImperativeNeuroEngine.BuildObservation(refAgent, traumaProx, joyProx, 0f, 0f);

            float len = MathF.Sqrt(heroVel.X * heroVel.X + heroVel.Z * heroVel.Z);
            var act = new NeuroActionIntent
            {
                MoveX = len > 0.1f ? heroVel.X / len : 0f,
                MoveZ = len > 0.1f ? heroVel.Z / len : 0f,
                SeekFoodWeight = Math.Clamp(joyProx + (1f - refAgent.Psych.FoodSaturation) * 0.5f, 0f, 1f),
                FleeHazardWeight = Math.Clamp(traumaProx + refAgent.Somatic.HeatDamageSlider, 0f, 1f),
                ManipulateObjectWeight = refAgent.Somatic.HandGripPressureN > 0f ? 0.8f : 0.1f,
                SocializeOrTeachWeight = refAgent.Genome.Socialization * refAgent.Genome.Empathy
            };
            _distilledPolicy.ObserveDemonstration(in obs, in act);
        }
    }

    public string ExecuteCommand(string cmd, GVector3 heroPos)
    {
        if (_engine == null) return "Bot Neuro Arena not initialized yet — teleport via /test bot_neuro_arena first.";

        if (cmd.StartsWith("/spawn_bot", StringComparison.OrdinalIgnoreCase))
        {
            string arg = cmd.Length > 10 ? cmd[10..].Trim() : "qwen2.5-coder:7b";
            if (string.IsNullOrWhiteSpace(arg)) arg = "qwen2.5-coder:7b";
            SpeciesArchetype sp = arg.Contains("bear", StringComparison.OrdinalIgnoreCase)
                ? SpeciesArchetype.Bear
                : (arg.Contains("wolf", StringComparison.OrdinalIgnoreCase) ? SpeciesArchetype.Wolf : SpeciesArchetype.Humanoid);
            _activeModelLabel = arg;
            float spawnBotY = TryProbeGroundSurfaceY(_voxelWorld, _arenaCenter.X, _arenaCenter.Y, _arenaCenter.Z + 2f, 2, out float botGroundY) ? botGroundY : _arenaCenter.Y;
            int idx = _engine.SpawnAgent(sp, BiologicalSex.Female, 19f, new SVector3(_arenaCenter.X, spawnBotY, _arenaCenter.Z + 2f), TestSeedSiteRegistry.CanonicalTestSeedHash ^ _tickCounter);
            if (idx >= 0) _engine.GetAgent(idx).Genome.NeuralPolicy = _distilledPolicy;
            return idx >= 0
                ? $"Spawned {sp} Bot #{idx + 1} tagged for [{arg}] distillation + 60Hz Core policy inference."
                : "Arena capacity full.";
        }

        if (cmd.Equals("/record_demo", StringComparison.OrdinalIgnoreCase))
        {
            _recordingDemo = !_recordingDemo;
            return $"Player Control Policy Distillation Recording: {(_recordingDemo ? "ACTIVE" : "PAUSED")} (Samples: {_distilledPolicy.ObservedSamples}).";
        }

        if (cmd.Equals("/distill_policy", StringComparison.OrdinalIgnoreCase))
        {
            for (int i = 0; i < _engine.AgentCount; i++)
            {
                _engine.GetAgent(i).Genome.NeuralPolicy = _distilledPolicy;
            }
            string dir = Path.GetFullPath(Path.Combine(ProjectSettings.GlobalizePath("res://"), "../../TESTS/distilled_policies"));
            Directory.CreateDirectory(dir);
            string file = Path.Combine(dir, "distilled_policy.json");
            File.WriteAllText(file, _distilledPolicy.ToJson(_activeModelLabel));
            return $"Distilled 60Hz Core Policy applied to {_engine.AgentCount} agents & saved ({_distilledPolicy.ObservedSamples} samples) -> {file}";
        }

        if (cmd.Equals("/neuro_stats", StringComparison.OrdinalIgnoreCase))
        {
            return TelemetrySummary;
        }

        return string.Empty;
    }

    private void SyncVisualMeshes()
    {
        if (_engine == null || _humanoidMesh == null || _bearMesh == null || _wolfMesh == null || _boulderMesh == null || _voxelMat == null) return;

        while (_agentNodes.Count < _engine.AgentCount)
        {
            int idx = _agentNodes.Count;
            var ag = _engine.GetAgent(idx);
            if (ag.Genome.Species == SpeciesArchetype.Humanoid)
            {
                var rig = new HumanoidVoxelRigNode { Name = $"NeuroHumanoidRig_{idx}" };
                AddChild(rig);
                _agentNodes.Add(rig);
            }
            else
            {
                var mesh = ag.Genome.Species == SpeciesArchetype.Bear ? _bearMesh : _wolfMesh;
                var root = new Node3D { Name = $"NeuroAgent_{idx}" };
                root.AddChild(new MeshInstance3D { Mesh = mesh, MaterialOverride = _voxelMat });
                AddChild(root);
                _agentNodes.Add(root);
            }
        }

        for (int i = 0; i < _engine.AgentCount; i++)
        {
            var ag = _engine.GetAgent(i);
            var n = _agentNodes[i];
            if (n is HumanoidVoxelRigNode rig)
            {
                float speed = MathF.Sqrt(ag.Velocity.X * ag.Velocity.X + ag.Velocity.Z * ag.Velocity.Z);
                float phase = (_tickCounter * 0.14f) + (i * 1.1f);
                float swing = speed > 0.12f ? MathF.Sin(phase) * Math.Clamp(speed * 0.35f, 0.15f, 0.75f) : 0f;
                float yaw = speed > 0.12f ? MathF.Atan2(ag.Velocity.X, ag.Velocity.Z) : 0f;
                var tunicCol = (i % 3) switch
                {
                    0 => new System.Numerics.Vector4(0.78f, 0.44f, 0.18f, 1.0f), // Dwarf amber/copper
                    1 => new System.Numerics.Vector4(0.18f, 0.68f, 0.34f, 1.0f), // Elf emerald
                    _ => new System.Numerics.Vector4(0.15f, 0.68f, 0.88f, 1.0f)  // LLM Bot cyan
                };
                var scale = (i % 3) == 0 ? new System.Numerics.Vector3(1.05f, 0.84f, 1.05f) : new System.Numerics.Vector3(0.92f, 1.0f, 0.92f);
                var renderState = new PawnRenderState(
                    EntityId: (ulong)(i + 1),
                    Position: new SVector3(ag.Position.X, ag.Position.Y, ag.Position.Z),
                    RotationEuler: new SVector3(0f, yaw, 0f),
                    Scale: scale,
                    BaseColor: tunicCol,
                    BioluminescenceIntensity: 0f,
                    StressLevel: ag.Somatic.PainSlider,
                    IsInMentalBreak: false,
                    LegSwingAngleRad: swing,
                    ArmSwingAngleRad: swing * 0.85f,
                    IsHumanoid: true);
                rig.UpdateFromRenderState(in renderState);
            }
            else
            {
                n.Position = new GVector3(ag.Position.X, ag.Position.Y, ag.Position.Z);
                if (ag.Velocity.LengthSquared() > 0.02f)
                {
                    n.Rotation = new GVector3(0f, MathF.Atan2(ag.Velocity.X, ag.Velocity.Z), 0f);
                }
            }
        }

        var objs = _engine.Objects;
        while (_objectNodes.Count < objs.Length)
        {
            var root = new Node3D { Name = $"ManipulableBoulder_{_objectNodes.Count}" };
            root.AddChild(new MeshInstance3D { Mesh = _boulderMesh, MaterialOverride = _voxelMat });
            AddChild(root);
            _objectNodes.Add(root);
        }
        for (int o = 0; o < objs.Length; o++)
        {
            if (o < _objectBodies.Length && _objectBodyInitialized[o])
            {
                var bp = _objectBodies[o].Position;
                _objectNodes[o].Position = new GVector3(bp.X, bp.Y, bp.Z);
            }
            else
            {
                float objY = TryProbeGroundSurfaceY(_voxelWorld, objs[o].Position.X, objs[o].Position.Y, objs[o].Position.Z, 1, out float groundY)
                    ? groundY
                    : objs[o].Position.Y;
                _objectNodes[o].Position = new GVector3(objs[o].Position.X, objY, objs[o].Position.Z);
            }
        }
    }

    private static void StepBodyAgainstVoxelWorld(
        IVoxelVolume world,
        GeologicalStratigraphyGenerator? stratigraphy,
        ref KinematicBodyState body,
        float targetX,
        float targetZ,
        int headroomVoxels)
    {
        float dx = targetX - body.Position.X;
        float dz = targetZ - body.Position.Z;
        float horizDistSq = dx * dx + dz * dz;

        if (horizDistSq > 16.0f)
        {
            float snapY = TryProbeGroundSurfaceY(world, targetX, body.Position.Y, targetZ, headroomVoxels, out float probeY) ? probeY : body.Position.Y;
            body.Position = new SVector3(targetX, snapY, targetZ);
            body.Velocity = SVector3.Zero;
            return;
        }

        float horizDist = MathF.Sqrt(horizDistSq);
        var moveDir = horizDist > 1e-5f ? new SVector2(dx / horizDist, dz / horizDist) : SVector2.Zero;
        float moveSpeed = MathF.Min(12.0f, horizDist / AabbVoxelCollider.Dt);
        var input = new KinematicInput(
            moveDirection: moveDir,
            jump: false,
            dive: false,
            moveSpeed: moveSpeed,
            jumpVelocity: 0.0f,
            gravity: 9.81f);
        AabbVoxelCollider.Step(world, ref body, in input, stratigraphy);

        int bx = (int)MathF.Floor(body.Position.X);
        int by = (int)MathF.Floor(body.Position.Y + 0.1f);
        int bz = (int)MathF.Floor(body.Position.Z);
        if (world.GetVoxel(bx, by, bz).IsSolid &&
            TryProbeGroundSurfaceY(world, body.Position.X, body.Position.Y, body.Position.Z, headroomVoxels, out float rescueY))
        {
            body.Position = new SVector3(body.Position.X, rescueY, body.Position.Z);
            body.Velocity = new SVector3(body.Velocity.X, 0.0f, body.Velocity.Z);
        }
    }

    private static bool TryProbeGroundSurfaceY(
        IVoxelVolume? volume,
        float x,
        float hintY,
        float z,
        int headroomVoxels,
        out float surfaceY,
        int searchUp = 8,
        int searchDown = 16)
    {
        surfaceY = hintY;
        if (volume == null) return false;

        int vx = (int)MathF.Floor(x);
        int vz = (int)MathF.Floor(z);
        int baseY = (int)MathF.Floor(hintY);
        int maxY = baseY + searchUp;
        int minY = baseY - searchDown;

        bool found = false;
        float bestDist = float.MaxValue;
        for (int y = maxY; y >= minY; y--)
        {
            if (!volume.GetVoxel(vx, y, vz).IsSolid)
                continue;

            bool hasHeadroom = true;
            for (int h = 1; h <= headroomVoxels; h++)
            {
                if (volume.GetVoxel(vx, y + h, vz).IsSolid)
                {
                    hasHeadroom = false;
                    break;
                }
            }
            if (!hasHeadroom) continue;

            float candidateY = y + 1.0f;
            float dist = MathF.Abs(candidateY - hintY);
            if (!found || dist < bestDist)
            {
                found = true;
                bestDist = dist;
                surfaceY = candidateY;
            }
        }
        return found;
    }

    private static ArrayMesh BuildHumanoid3DVoxelMesh(Color torsoCol, Color headCol)
    {
        var verts = new List<GVector3>(768);
        var norms = new List<GVector3>(768);
        var cols = new List<Color>(768);
        const float v = 0.24f;
        Color legCol = torsoCol * 0.72f;
        for (int y = 0; y <= 1; y++)
        {
            AddCubeCW(verts, norms, cols, new GVector3(-v * 0.6f, (y + 0.5f) * v, 0f), v, legCol);
            AddCubeCW(verts, norms, cols, new GVector3(v * 0.6f, (y + 0.5f) * v, 0f), v, legCol);
        }
        for (int y = 2; y <= 4; y++)
            for (int x = -1; x <= 1; x++)
                for (int z = 0; z <= 1; z++)
                    AddCubeCW(verts, norms, cols, new GVector3(x * v, (y + 0.5f) * v, (z - 0.5f) * v), v, torsoCol);
        for (int y = 5; y <= 6; y++)
            for (int x = -1; x <= 0; x++)
                for (int z = 0; z <= 1; z++)
                    AddCubeCW(verts, norms, cols, new GVector3((x + 0.5f) * v, (y + 0.5f) * v, (z - 0.5f) * v), v, headCol);
        return BuildArrayMesh(verts, norms, cols);
    }

    private static ArrayMesh BuildQuadruped3DVoxelMesh(Color coatCol, Color snoutCol, float scaleX, float scaleY, float scaleZ)
    {
        var verts = new List<GVector3>(768);
        var norms = new List<GVector3>(768);
        var cols = new List<Color>(768);
        const float v = 0.26f;
        AddCubeCW(verts, norms, cols, new GVector3(-v * scaleX, 0.5f * v, -v * scaleZ), v, snoutCol);
        AddCubeCW(verts, norms, cols, new GVector3(v * scaleX, 0.5f * v, -v * scaleZ), v, snoutCol);
        AddCubeCW(verts, norms, cols, new GVector3(-v * scaleX, 0.5f * v, v * scaleZ), v, snoutCol);
        AddCubeCW(verts, norms, cols, new GVector3(v * scaleX, 0.5f * v, v * scaleZ), v, snoutCol);

        for (int y = 1; y <= 2; y++)
            for (int x = -1; x <= 1; x++)
                for (int z = -2; z <= 1; z++)
                    AddCubeCW(verts, norms, cols, new GVector3(x * v * scaleX * 0.65f, (y + 0.5f) * v * scaleY, z * v * scaleZ * 0.65f), v, coatCol);

        for (int z = 2; z <= 3; z++)
            AddCubeCW(verts, norms, cols, new GVector3(0f, 2.4f * v * scaleY, z * v * scaleZ * 0.65f), v, z == 3 ? snoutCol : coatCol);
        return BuildArrayMesh(verts, norms, cols);
    }

    private static ArrayMesh BuildBoulderVoxelMesh()
    {
        var verts = new List<GVector3>(256);
        var norms = new List<GVector3>(256);
        var cols = new List<Color>(256);
        const float v = 0.34f;
        var stone = new Color(0.54f, 0.56f, 0.60f);
        for (int y = 0; y < 2; y++)
            for (int x = -1; x <= 0; x++)
                for (int z = -1; z <= 0; z++)
                    AddCubeCW(verts, norms, cols, new GVector3((x + 0.5f) * v, (y + 0.5f) * v, (z + 0.5f) * v), v, stone);
        return BuildArrayMesh(verts, norms, cols);
    }

    private static ArrayMesh BuildArrayMesh(List<GVector3> verts, List<GVector3> norms, List<Color> cols)
    {
        var m = new ArrayMesh();
        var arr = new global::Godot.Collections.Array();
        arr.Resize((int)Mesh.ArrayType.Max);
        arr[(int)Mesh.ArrayType.Vertex] = verts.ToArray();
        arr[(int)Mesh.ArrayType.Normal] = norms.ToArray();
        arr[(int)Mesh.ArrayType.Color] = cols.ToArray();
        m.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arr);
        return m;
    }

    private static void AddCubeCW(List<GVector3> verts, List<GVector3> norms, List<Color> cols, GVector3 c, float s, Color col)
    {
        float h = s * 0.5f;
        GVector3 p000 = c + new GVector3(-h, -h, -h), p100 = c + new GVector3(h, -h, -h), p110 = c + new GVector3(h, h, -h), p010 = c + new GVector3(-h, h, -h);
        GVector3 p001 = c + new GVector3(-h, -h, h), p101 = c + new GVector3(h, -h, h), p111 = c + new GVector3(h, h, h), p011 = c + new GVector3(-h, h, h);
        AddQuadCW(verts, norms, cols, p011, p111, p101, p001, GVector3.Back, col);
        AddQuadCW(verts, norms, cols, p110, p010, p000, p100, GVector3.Forward, col * 0.9f);
        AddQuadCW(verts, norms, cols, p111, p110, p100, p101, GVector3.Right, col * 0.95f);
        AddQuadCW(verts, norms, cols, p010, p011, p001, p000, GVector3.Left, col * 0.85f);
        AddQuadCW(verts, norms, cols, p010, p110, p111, p011, GVector3.Up, col * 1.05f);
        AddQuadCW(verts, norms, cols, p001, p101, p100, p000, GVector3.Down, col * 0.7f);
    }

    private static void AddQuadCW(List<GVector3> verts, List<GVector3> norms, List<Color> cols, GVector3 a, GVector3 b, GVector3 c, GVector3 d, GVector3 n, Color col)
    {
        verts.Add(a); verts.Add(b); verts.Add(c);
        verts.Add(a); verts.Add(c); verts.Add(d);
        for (int i = 0; i < 6; i++) { norms.Add(n); cols.Add(col); }
    }
}
