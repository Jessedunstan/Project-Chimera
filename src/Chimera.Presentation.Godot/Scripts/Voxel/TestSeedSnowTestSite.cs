using System;
using System.Collections.Generic;
using System.Numerics;
using Chimera.Core.Ecology.Neuro;
using Chimera.Core.Macro.Geology;
using Chimera.Core.Macro.Granular;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Voxels;
using Chimera.Presentation.Godot.World;
using Godot;
using GVector3 = Godot.Vector3;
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
    private GeologicalStratigraphyGenerator? _stratigraphy;
    private GranularManipulatorState _snowBotManipulator;
    private bool _siteBuilt;
    private ulong _tickCounter;
    private SVector3 _buildTarget;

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
            destination[count++] = (ag.Position, 0.36f, 1.65f);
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

        if (_stratigraphy != null)
        {
            for (int i = 0; i < _engine.AgentCount; i++)
            {
                var ag = _engine.GetAgent(i);
                float gy = _stratigraphy.GetSurfaceElevation((int)MathF.Floor(ag.Position.X), (int)MathF.Floor(ag.Position.Z)) + 1.0f;
                ag.Position = new SVector3(ag.Position.X, gy, ag.Position.Z);
            }
        }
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
