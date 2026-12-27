using System;
using System.Collections.Generic;
using System.Numerics;
using Chimera.Core.Ecology.Neuro;
using Chimera.Core.Macro.Geology;
using Chimera.Core.Macro.Granular;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Physics;
using Chimera.Core.Voxels;
using Chimera.Presentation.Godot.World;
using Godot;
using GVector3 = Godot.Vector3;
using SVector2 = System.Numerics.Vector2;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.Voxel;

/// <summary>
/// Dedicated TEST SEED 3249654f4f44954 snowy biome &amp; continuous snowfall site (`snow_test`).
/// Blankets natural terrain geometry with MaterialId.SolidSnow (zero flat slabs)
/// and runs GranularCohesionAndCompactionEngine + autonomous snow-builder bots.
/// </summary>
public partial class TestSeedSnowTestSite : Node3D
{
    public const int SnowRadiusMeters = 32;

    private BiologicalImperativeNeuroEngine? _engine;
    private GranularCohesionAndCompactionEngine? _snowEngine;
    private IVoxelVolume? _voxelWorld;
    private GeologicalStratigraphyGenerator? _stratigraphy;
    private GranularManipulatorState _snowBotManipulator;
    private bool _siteBuilt;
    private ulong _tickCounter;
    private SVector3 _buildTarget;

    private static readonly SVector3 AgentHalfExtents = new(0.36f, 0.825f, 0.36f);
    private readonly KinematicBodyState[] _agentBodies = new KinematicBodyState[8];
    private readonly bool[] _agentBodyInitialized = new bool[8];

    private readonly List<Node3D> _agentNodes = new();
    private readonly List<Node3D> _snowClumpNodes = new();
    private ArrayMesh? _builderMesh;
    private ArrayMesh? _snowClumpMesh;
    private StandardMaterial3D? _voxelMat;

    public string TelemetrySummary { get; private set; } = "Snow Test: Idle";

    public int CopyColliderCapsules(Span<(SVector3 FeetPos, float Radius, float Height)> destination)
    {
        if (!_siteBuilt || _engine == null) return 0;
        int count = 0;

        for (int i = 0; i < _engine.AgentCount && count < destination.Length; i++)
        {
            var ag = _engine.GetAgent(i);
            SVector3 feet = (i < _agentBodies.Length && _agentBodyInitialized[i])
                ? _agentBodies[i].Position
                : ag.Position;
            destination[count++] = (feet, 0.36f, 1.65f);
        }

        if (_snowEngine != null)
        {
            var clumps = _snowEngine.Clumps;
            for (int c = 0; c < clumps.Length && count < destination.Length; c++)
            {
                float rad = Math.Clamp(clumps[c].ClumpRadiusM, 0.28f, 0.72f);
                float gy = _stratigraphy != null
                    ? _stratigraphy.GetSurfaceElevation((int)MathF.Floor(clumps[c].WorldPosition.X), (int)MathF.Floor(clumps[c].WorldPosition.Z)) + 1.0f
                    : clumps[c].WorldPosition.Y;
                float feetY = MathF.Max(gy, clumps[c].WorldPosition.Y - rad * 0.5f);
                destination[count++] = (new SVector3(clumps[c].WorldPosition.X, feetY, clumps[c].WorldPosition.Z), rad, rad * 2.0f);
            }
        }

        return count;
    }

    public override void _Ready()
    {
        _voxelMat = new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true,
            Roughness = 0.80f,
            CullMode = BaseMaterial3D.CullModeEnum.Back
        };
        _builderMesh = BuildHumanoid3DVoxelMesh(new Color(0.22f, 0.56f, 0.86f), new Color(0.95f, 0.80f, 0.65f));
        _snowClumpMesh = BuildSnowClumpVoxelMesh();
    }

    public bool EnsureSiteBuilt(TestSiteDescriptor site, VoxelWorld world, GeologicalStratigraphyGenerator stratigraphy)
    {
        if (_siteBuilt) return false;
        _siteBuilt = true;
        _voxelWorld = world;
        _stratigraphy = stratigraphy;

        int cx = site.WorldX;
        int cz = site.WorldZ;

        // Blanket natural terrain contours with real MaterialId.SolidSnow (zero flat floors)
        for (int dx = -SnowRadiusMeters; dx <= SnowRadiusMeters; dx++)
        {
            for (int dz = -SnowRadiusMeters; dz <= SnowRadiusMeters; dz++)
            {
                int distSq = dx * dx + dz * dz;
                if (distSq > SnowRadiusMeters * SnowRadiusMeters) continue;

                int wx = cx + dx;
                int wz = cz + dz;
                int surfY = stratigraphy.GetSurfaceElevation(wx, wz);

                bool isCenterPad = distSq <= 9;
                world.SetVoxel(wx, surfY, wz, Chimera.Core.Voxels.Voxel.CreateSolid(MaterialId.SolidSnow));

                // Natural snowdrift accumulation on gentler/lower pockets
                if (!isCenterPad && ((wx * 13 + wz * 7) & 7) == 0 && distSq < 26 * 26)
                {
                    world.SetVoxel(wx, surfY + 1, wz, Chimera.Core.Voxels.Voxel.CreateSolid(MaterialId.SolidSnow));
                }
            }
        }

        float GroundY(float wx, float wz) =>
            stratigraphy.GetSurfaceElevation((int)MathF.Floor(wx), (int)MathF.Floor(wz)) + 1.0f;

        _buildTarget = new SVector3(cx + 0.5f, GroundY(cx, cz), cz - 3.5f);
        _engine = new BiologicalImperativeNeuroEngine(maxAgents: 8, maxObjects: 0);
        _engine.SetArenaBounds(cx - 18f, cx + 18f, cz - 18f, cz + 18f);

        ulong s = TestSeedSiteRegistry.CanonicalTestSeedHash ^ 0x5A07UL;
        _engine.SpawnAgent(SpeciesArchetype.Humanoid, BiologicalSex.Female, 24f, new SVector3(cx - 2.5f, GroundY(cx - 2.5f, cz - 2.0f), cz - 2.0f), s + 1, familyId: 11);
        _engine.SpawnAgent(SpeciesArchetype.Humanoid, BiologicalSex.Male, 26f, new SVector3(cx + 3.0f, GroundY(cx + 3.0f, cz - 2.5f), cz - 2.5f), s + 2, familyId: 11);

        if (_engine.AgentCount > 0)
        {
            var lead = _engine.GetAgent(0);
            _snowBotManipulator = new GranularManipulatorState
            {
                Position = lead.Position,
                BodyMassKg = lead.BodyMassKg,
                HandGripPressureN = lead.Somatic.HandGripPressureN,
                JoyLevel = lead.Psych.JoyLevel
            };
        }

        _snowEngine = new GranularCohesionAndCompactionEngine(_buildTarget, maxClumps: 6);
        _snowEngine.SpawnLooseClump(MaterialId.SolidSnow, new SVector3(cx - 3.5f, GroundY(cx - 3.5f, cz - 5.0f) + 0.2f, cz - 5.0f), moisture: 0.28f, tempK: 268.5f);
        _snowEngine.SpawnLooseClump(MaterialId.SolidSnow, new SVector3(cx + 4.0f, GroundY(cx + 4.0f, cz - 4.5f) + 0.2f, cz - 4.5f), moisture: 0.30f, tempK: 268.5f);
        _snowEngine.SpawnLooseClump(MaterialId.SolidSnow, new SVector3(cx - 1.2f, GroundY(cx - 1.2f, cz - 1.0f) + 0.2f, cz - 1.0f), moisture: 0.29f, tempK: 268.5f);

        for (int k = 0; k < 20; k++)
        {
            StepSnowTick();
        }

        return true;
    }

    public void UpdateFrame(float delta)
    {
        if (!_siteBuilt || _engine == null) return;

        StepSnowTick();
        SyncVisualMeshes();

        TelemetrySummary =
            $"Snow Test (Always Snowing, 268.2 K) | Clumps={_snowEngine?.Clumps.Length ?? 0} | " +
            $"Snowman={_snowEngine?.StackedSnowmanStages ?? 0}/3 ({(_snowEngine?.IsSnowmanComplete == true ? "BUILT" : "COMPACTING")})";
    }

    private void StepSnowTick()
    {
        if (_engine == null) return;
        _tickCounter++;
        _engine.StepMicroTick(_tickCounter, new SVector3(_buildTarget.X, _buildTarget.Y - 10f, _buildTarget.Z), 268.2f, _buildTarget, TestSeedSiteRegistry.CanonicalTestSeedHash);

        if (_snowEngine != null && _engine.AgentCount > 0)
        {
            var lead = _engine.GetAgent(0);
            _snowBotManipulator.Position = lead.Position;
            _snowBotManipulator.BodyMassKg = lead.BodyMassKg;
            _snowEngine.StepBotSnowmanConstruction(ref _snowBotManipulator, BiologicalImperativeNeuroEngine.FixedDt);
            lead.Position = _snowBotManipulator.Position;
            lead.Somatic.HandGripPressureN = _snowBotManipulator.HandGripPressureN;
            lead.Psych.JoyLevel = _snowBotManipulator.JoyLevel;
            lead.ObjectsManipulatedCount = _snowBotManipulator.ObjectsManipulatedCount;
        }

        if (_voxelWorld != null)
        {
            for (int i = 0; i < _engine.AgentCount && i < _agentBodies.Length; i++)
            {
                var ag = _engine.GetAgent(i);
                if (!_agentBodyInitialized[i])
                {
                    float initY = TryProbeGroundSurfaceY(_voxelWorld, ag.Position.X, ag.Position.Y, ag.Position.Z, headroomVoxels: 2, out float groundY)
                        ? groundY
                        : ag.Position.Y;
                    _agentBodies[i] = new KinematicBodyState(
                        feetPosition: new SVector3(ag.Position.X, initY, ag.Position.Z),
                        halfExtents: AgentHalfExtents);
                    _agentBodyInitialized[i] = true;
                }
                else
                {
                    StepBodyAgainstVoxelWorld(_voxelWorld, _stratigraphy, ref _agentBodies[i], ag.Position.X, ag.Position.Z, headroomVoxels: 2);
                }
            }

            ResolveAgentPairwiseSeparations(_voxelWorld, _engine.AgentCount);

            for (int i = 0; i < _engine.AgentCount && i < _agentBodies.Length; i++)
            {
                if (!_agentBodyInitialized[i]) continue;
                var ag = _engine.GetAgent(i);
                ag.Position = _agentBodies[i].Position;
                ag.Velocity = new SVector3(_agentBodies[i].Velocity.X, _agentBodies[i].Velocity.Y, _agentBodies[i].Velocity.Z);
            }
        }
    }

    private void ResolveAgentPairwiseSeparations(IVoxelVolume world, int count)
    {
        int n = Math.Min(count, _agentBodies.Length);
        for (int i = 0; i < n; i++)
        {
            if (!_agentBodyInitialized[i]) continue;
            for (int j = i + 1; j < n; j++)
            {
                if (!_agentBodyInitialized[j]) continue;

                float aBottom = _agentBodies[i].Position.Y;
                float aTop = aBottom + (_agentBodies[i].HalfExtents.Y * 2.0f);
                float bBottom = _agentBodies[j].Position.Y;
                float bTop = bBottom + (_agentBodies[j].HalfExtents.Y * 2.0f);
                if (aTop <= bBottom + 0.05f || aBottom >= bTop - 0.05f) continue;

                float dx = _agentBodies[j].Position.X - _agentBodies[i].Position.X;
                float dz = _agentBodies[j].Position.Z - _agentBodies[i].Position.Z;
                float minDist = _agentBodies[i].HalfExtents.X + _agentBodies[j].HalfExtents.X;
                float distSq = dx * dx + dz * dz;
                if (distSq >= minDist * minDist) continue;

                float nx, nz, overlap;
                if (distSq > 1e-6f)
                {
                    float dist = MathF.Sqrt(distSq);
                    nx = dx / dist;
                    nz = dz / dist;
                    overlap = (minDist - dist) * 0.5f;
                }
                else
                {
                    nx = 1.0f;
                    nz = 0.0f;
                    overlap = minDist * 0.5f;
                }

                SVector3 nextI = new(_agentBodies[i].Position.X - nx * overlap, _agentBodies[i].Position.Y, _agentBodies[i].Position.Z - nz * overlap);
                SVector3 nextJ = new(_agentBodies[j].Position.X + nx * overlap, _agentBodies[j].Position.Y, _agentBodies[j].Position.Z + nz * overlap);
                if (!AabbVoxelCollider.Overlaps(world, Chimera.Core.Physics.Aabb.FromFeetCenter(nextI, _agentBodies[i].HalfExtents)))
                {
                    _agentBodies[i].Position = nextI;
                }
                if (!AabbVoxelCollider.Overlaps(world, Chimera.Core.Physics.Aabb.FromFeetCenter(nextJ, _agentBodies[j].HalfExtents)))
                {
                    _agentBodies[j].Position = nextJ;
                }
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
        if (found) return true;

        if (VoxelRaycast.Cast(volume, new SVector3(x, hintY + 24.0f, z), -SVector3.UnitY, 64.0f, out var hit))
        {
            int hy = hit.VoxelY;
            bool hasHeadroom = true;
            for (int h = 1; h <= headroomVoxels; h++)
            {
                if (volume.GetVoxel(hit.VoxelX, hy + h, hit.VoxelZ).IsSolid)
                {
                    hasHeadroom = false;
                    break;
                }
            }
            if (hasHeadroom)
            {
                surfaceY = hy + 1.0f;
                return true;
            }
        }
        return false;
    }

    public string ExecuteCommand(string cmd)
    {
        if (_engine == null || _snowEngine == null)
        {
            return "Snow Test not initialized yet — teleport via /test snow_test first.";
        }

        if (cmd.Equals("/snowman_test", StringComparison.OrdinalIgnoreCase))
        {
            if (_engine.AgentCount > 0)
            {
                var lead = _engine.GetAgent(0);
                _snowBotManipulator.Position = lead.Position;
                _snowBotManipulator.BodyMassKg = lead.BodyMassKg;
                for (int s = 0; s < 180; s++)
                {
                    _snowEngine.StepBotSnowmanConstruction(ref _snowBotManipulator, BiologicalImperativeNeuroEngine.FixedDt);
                }
                lead.Position = _snowBotManipulator.Position;
                lead.Somatic.HandGripPressureN = _snowBotManipulator.HandGripPressureN;
                lead.Psych.JoyLevel = _snowBotManipulator.JoyLevel;
                lead.ObjectsManipulatedCount = _snowBotManipulator.ObjectsManipulatedCount;
            }
            return $"Snow Test (Always Snowing): {_snowEngine.StackedSnowmanStages}/3 stacked SolidSnow clumps (Complete={_snowEngine.IsSnowmanComplete}).";
        }

        return string.Empty;
    }

    private void SyncVisualMeshes()
    {
        if (_engine == null || _builderMesh == null || _snowClumpMesh == null || _voxelMat == null) return;

        while (_agentNodes.Count < _engine.AgentCount)
        {
            int idx = _agentNodes.Count;
            var root = new Node3D { Name = $"SnowBuilder_{idx}" };
            root.AddChild(new MeshInstance3D { Mesh = _builderMesh, MaterialOverride = _voxelMat });
            AddChild(root);
            _agentNodes.Add(root);
        }

        for (int i = 0; i < _engine.AgentCount; i++)
        {
            var ag = _engine.GetAgent(i);
            var n = _agentNodes[i];
            n.Position = new GVector3(ag.Position.X, ag.Position.Y, ag.Position.Z);
            if (ag.Velocity.LengthSquared() > 0.02f)
            {
                n.Rotation = new GVector3(0f, MathF.Atan2(ag.Velocity.X, ag.Velocity.Z), 0f);
            }
        }

        if (_snowEngine != null)
        {
            var clumps = _snowEngine.Clumps;
            while (_snowClumpNodes.Count < clumps.Length)
            {
                var root = new Node3D { Name = $"SnowTestClump_{_snowClumpNodes.Count}" };
                root.AddChild(new MeshInstance3D { Mesh = _snowClumpMesh, MaterialOverride = _voxelMat });
                AddChild(root);
                _snowClumpNodes.Add(root);
            }
            for (int c = 0; c < clumps.Length; c++)
            {
                var node = _snowClumpNodes[c];
                float gy = _stratigraphy != null
                    ? _stratigraphy.GetSurfaceElevation((int)MathF.Floor(clumps[c].WorldPosition.X), (int)MathF.Floor(clumps[c].WorldPosition.Z)) + 1.0f
                    : clumps[c].WorldPosition.Y;
                float yPos = MathF.Max(gy + 0.18f, clumps[c].WorldPosition.Y);
                node.Position = new GVector3(clumps[c].WorldPosition.X, yPos, clumps[c].WorldPosition.Z);
                float sc = Math.Clamp(clumps[c].ClumpRadiusM / 0.34f, 0.65f, 1.95f);
                node.Scale = new GVector3(sc, sc, sc);
            }
        }
    }

    private static ArrayMesh BuildSnowClumpVoxelMesh()
    {
        var verts = new List<GVector3>(512);
        var norms = new List<GVector3>(512);
        var cols = new List<Color>(512);
        const float v = 0.22f;
        var snowWhite = new Color(0.93f, 0.97f, 1.00f);
        for (int x = -1; x <= 1; x++)
            for (int y = -1; y <= 1; y++)
                for (int z = -1; z <= 1; z++)
                    if (Math.Abs(x) + Math.Abs(y) + Math.Abs(z) <= 2)
                        AddCubeCW(verts, norms, cols, new GVector3(x * v, y * v, z * v), v, snowWhite);
        return BuildArrayMesh(verts, norms, cols);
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
