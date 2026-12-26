using System;
using System.Collections.Generic;
using Chimera.Core.Ecology;
using Chimera.Core.Voxels;
using Chimera.Presentation.Godot.World;
using Godot;

namespace Chimera.Presentation.Godot.Scripts.Voxel;

/// <summary>
/// Unmanaged world-space OBB dorsal deck bounds for a <see cref="SkyCreatureKind.SkyLeviathan"/>,
/// consumed by pure-C# Hero physics (0-byte steady-state GC).
/// </summary>
public readonly struct SkyLeviathanDeckBounds
{
    public readonly System.Numerics.Vector3 CenterWorld;
    public readonly System.Numerics.Quaternion Orientation;
    public readonly System.Numerics.Vector3 HalfExtents;
    public readonly System.Numerics.Vector3 Velocity;
    public readonly byte IsRiderMounted;

    public SkyLeviathanDeckBounds(
        System.Numerics.Vector3 centerWorld,
        System.Numerics.Quaternion orientation,
        System.Numerics.Vector3 halfExtents,
        System.Numerics.Vector3 velocity,
        byte isRiderMounted)
    {
        CenterWorld = centerWorld;
        Orientation = orientation;
        HalfExtents = halfExtents;
        Velocity = velocity;
        IsRiderMounted = isRiderMounted;
    }
}

/// <summary>
/// Law IV / Law X compliant discrete micro-voxel ArrayMesh presenter for rideable SoarMantas
/// and buildable SkyLeviathan nomad sky-bases. Zero primitive BoxMesh/CylinderMesh mockups;
/// all faces use strict Godot clockwise (CW) outward winding and backface culling.
/// Reflects somatic/ecological states (soaring/foraging, diving/hunting, roosting/resting),
/// deterministic genetic size &amp; tint, and VoxelWorld solid-terrain collision avoidance.
/// </summary>
public partial class SkyCreaturePresenter : Node3D
{
    private sealed class SkyCreatureVisual
    {
        public Node3D Root = null!;
        public MeshInstance3D BodyMesh = null!;
        public StandardMaterial3D Material = null!;
        public MeshInstance3D[]? DeckPlanks;
        public Color BaseGeneticTint;
        public float GeneticScale;
    }

    private readonly List<SkyCreatureVisual> _visuals = new();
    private readonly List<SkyLeviathanDeckBounds> _leviathanDecks = new(4);
    private ArrayMesh? _mantaMesh;
    private ArrayMesh? _leviathanMesh;
    private ArrayMesh? _singleDeckPlankMesh;

    public VoxelWorld? VoxelWorld { get; set; }
    public int LeviathanDeckCount => _leviathanDecks.Count;

    public bool TryGetLeviathanDeckBounds(int index, out SkyLeviathanDeckBounds bounds)
    {
        if ((uint)index >= (uint)_leviathanDecks.Count)
        {
            bounds = default;
            return false;
        }

        bounds = _leviathanDecks[index];
        return true;
    }

    public override void _Ready()
    {
        _mantaMesh = BuildSoarMantaVoxelMesh();
        _leviathanMesh = BuildSkyLeviathanVoxelMesh();
        _singleDeckPlankMesh = BuildSingleDeckPlankMesh();
    }

    public void UpdateFromSnapshot(IReadOnlyList<SkyCreatureState> creatures, ulong microTick)
    {
        if (_mantaMesh == null || _leviathanMesh == null) return;
        var world = VoxelWorld ??= (GetParent() as MainWorld)?.WorldVoxels;

        int count = creatures.Count;
        while (_visuals.Count < count)
        {
            int idx = _visuals.Count;
            var cInit = creatures[idx];
            uint h = cInit.EntityId ^ 0x9E3779B9u;
            h ^= h >> 16;
            h *= 0x85EBCA6Bu;

            var baseTint = new Color(
                0.90f + ((h & 0xFF) / 255.0f) * 0.20f,
                0.90f + (((h >> 8) & 0xFF) / 255.0f) * 0.20f,
                0.90f + (((h >> 16) & 0xFF) / 255.0f) * 0.20f);
            float genScale = cInit.Kind == SkyCreatureKind.SkyLeviathan
                ? 1.0f // Preserve exact dorsal deck OBB collision dimensions for SkyLeviathan
                : 0.90f + (((h >> 24) & 0xFF) / 255.0f) * 0.24f;

            var mat = new StandardMaterial3D
            {
                VertexColorUseAsAlbedo = true,
                AlbedoColor = baseTint,
                Roughness = 0.72f,
                Metallic = 0.08f,
                EmissionEnabled = true,
                Emission = new Color(0.75f, 0.92f, 1.0f),
                EmissionEnergyMultiplier = 0.15f,
                CullMode = BaseMaterial3D.CullModeEnum.Back
            };

            var root = new Node3D { Name = $"SkyCreature_{idx}" };
            bool isLeviathan = cInit.Kind == SkyCreatureKind.SkyLeviathan;
            var meshInst = new MeshInstance3D
            {
                Mesh = isLeviathan ? _leviathanMesh : _mantaMesh,
                MaterialOverride = mat,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.On
            };
            root.AddChild(meshInst);

            MeshInstance3D[]? planks = null;
            if (isLeviathan)
            {
                planks = new MeshInstance3D[24];
                var plankMesh = _singleDeckPlankMesh ??= BuildSingleDeckPlankMesh();
                const float v = 0.65f;
                for (int b = 0; b < 24; b++)
                {
                    int side = (b % 2 == 0) ? -1 : 1;
                    int zIdx = -5 + (b / 2);
                    var plank = new MeshInstance3D
                    {
                        Name = $"NomadDeckPlank_{b}",
                        Mesh = plankMesh,
                        MaterialOverride = mat,
                        Position = new Vector3(side * 5f * v, 2.3f * v, zIdx * v),
                        Visible = false
                    };
                    root.AddChild(plank);
                    planks[b] = plank;
                }
            }

            AddChild(root);
            _visuals.Add(new SkyCreatureVisual
            {
                Root = root,
                BodyMesh = meshInst,
                Material = mat,
                DeckPlanks = planks,
                BaseGeneticTint = baseTint,
                GeneticScale = genScale
            });
        }

        _leviathanDecks.Clear();
        for (int i = 0; i < count; i++)
        {
            var c = creatures[i];
            var vis = _visuals[i];
            var node = vis.Root;
            node.Visible = true;

            // VoxelWorld solid-terrain collision avoidance (check hull + wingtip clearance against floating islands/peaks)
            System.Numerics.Vector3 resolvedPos = world != null
                ? ResolveSkyTerrainClearance(world, c.Position, c.Kind == SkyCreatureKind.SkyLeviathan ? 3.5f : 1.5f)
                : c.Position;

            float horizSpeed = MathF.Sqrt(c.Velocity.X * c.Velocity.X + c.Velocity.Z * c.Velocity.Z);
            bool nearPerch = world != null && IsNearSolidPerch(world, resolvedPos, 3.0f);
            bool isRoosting = c.IsRiderMounted == 0 && (horizSpeed < 2.2f || (nearPerch && MathF.Abs(c.Velocity.Y) < 0.8f));
            bool isDivingHunt = !isRoosting && (c.Velocity.Y < -1.4f || horizSpeed > 13.0f);

            // Somatic/ecological posture: pitch along climb/dive, bank amplitude & roosting settle
            float bankScale = isRoosting ? 0.25f : (isDivingHunt ? 1.45f : 1.0f);
            float bankAngle = MathF.Sin(c.WingPhaseRad) * (c.Kind == SkyCreatureKind.SoarManta ? 0.14f : 0.04f) * bankScale;
            float pitchRad = isRoosting ? 0.0f : Math.Clamp(MathF.Atan2(c.Velocity.Y, MathF.Max(1.0f, horizSpeed)) * 0.65f, -0.45f, 0.45f);
            float yaw = -c.HeadingRad + MathF.PI * 0.5f;

            node.Position = new Vector3(resolvedPos.X, resolvedPos.Y, resolvedPos.Z);
            node.Rotation = new Vector3(pitchRad, yaw, bankAngle);
            node.Scale = new Vector3(vis.GeneticScale, vis.GeneticScale, vis.GeneticScale);

            // Somatic & Malachor gland bioluminescence expression
            float glandRatio = Math.Clamp(c.MalachorGlandMassKg / MathF.Max(1.0f, c.DryMassKg), 0.1f, 0.5f);
            float stateTintMul = isDivingHunt ? 1.12f : (isRoosting ? 0.86f : 1.0f);
            vis.Material.AlbedoColor = new Color(
                Math.Clamp(vis.BaseGeneticTint.R * stateTintMul, 0.1f, 1.25f),
                Math.Clamp(vis.BaseGeneticTint.G * stateTintMul, 0.1f, 1.25f),
                Math.Clamp(vis.BaseGeneticTint.B * (isDivingHunt ? 1.18f : stateTintMul), 0.1f, 1.25f));
            vis.Material.EmissionEnergyMultiplier = isRoosting ? 0.08f : (isDivingHunt ? 0.55f : 0.15f + glandRatio * 0.45f);

            if (c.Kind == SkyCreatureKind.SkyLeviathan)
            {
                var q = System.Numerics.Quaternion.CreateFromYawPitchRoll(yaw, pitchRad, bankAngle);
                var deckCenter = resolvedPos + System.Numerics.Vector3.Transform(new System.Numerics.Vector3(0f, 1.30f, 0f), q);
                float halfW = c.AddedDeckBlockCount > 0 ? 3.55f : 2.9f;
                _leviathanDecks.Add(new SkyLeviathanDeckBounds(
                    deckCenter,
                    q,
                    new System.Numerics.Vector3(halfW, 0.35f, 3.6f),
                    c.Velocity,
                    c.IsRiderMounted));
            }

            MeshInstance3D[]? planks = vis.DeckPlanks;
            if (c.Kind == SkyCreatureKind.SkyLeviathan && planks != null)
            {
                for (int b = 0; b < planks.Length; b++)
                {
                    planks[b].Visible = b < c.AddedDeckBlockCount;
                }
            }
        }

        for (int i = count; i < _visuals.Count; i++)
        {
            _visuals[i].Root.Visible = false;
        }
    }

    private static System.Numerics.Vector3 ResolveSkyTerrainClearance(VoxelWorld world, System.Numerics.Vector3 pos, float halfSpan)
    {
        int bx = (int)MathF.Floor(pos.X);
        int by = (int)MathF.Floor(pos.Y);
        int bz = (int)MathF.Floor(pos.Z);
        int span = (int)MathF.Ceiling(halfSpan);

        bool blocked = world.GetVoxel(bx, by, bz).IsSolid
                    || world.GetVoxel(bx + span, by, bz).IsSolid
                    || world.GetVoxel(bx - span, by, bz).IsSolid
                    || world.GetVoxel(bx, by, bz + span).IsSolid
                    || world.GetVoxel(bx, by, bz - span).IsSolid;
        if (!blocked) return pos;

        for (int dy = 1; dy <= 8; dy++)
        {
            if (!world.GetVoxel(bx, by + dy, bz).IsSolid)
            {
                return new System.Numerics.Vector3(pos.X, by + dy + 1.0f, pos.Z);
            }
        }
        return pos;
    }

    private static bool IsNearSolidPerch(VoxelWorld world, System.Numerics.Vector3 pos, float scanDepth)
    {
        int bx = (int)MathF.Floor(pos.X);
        int by = (int)MathF.Floor(pos.Y);
        int bz = (int)MathF.Floor(pos.Z);
        int steps = Math.Max(1, (int)MathF.Ceiling(scanDepth));
        for (int dy = 1; dy <= steps; dy++)
        {
            if (world.GetVoxel(bx, by - dy, bz).IsSolid) return true;
        }
        return false;
    }

    private static ArrayMesh BuildSingleDeckPlankMesh()
    {
        var verts = new List<Vector3>(72);
        var norms = new List<Vector3>(72);
        var colors = new List<Color>(72);
        const float v = 0.65f;
        AddVoxelCubeCW(verts, norms, colors, Vector3.Zero, v, new Color(0.62f, 0.44f, 0.27f));
        AddVoxelCubeCW(verts, norms, colors, new Vector3(0f, 0.9f * v, 0f), v * 0.55f, new Color(0.84f, 0.34f, 0.24f));
        return FinalizeMesh(verts, norms, colors);
    }

    private static ArrayMesh BuildSoarMantaVoxelMesh()
    {
        var verts = new List<Vector3>(1024);
        var norms = new List<Vector3>(1024);
        var colors = new List<Color>(1024);

        // Discrete 0.35m micro-voxel glider manta body + swept wings + pale Malachor belly gland
        const float v = 0.35f;
        var bodyTop = new Color(0.22f, 0.44f, 0.52f);
        var wingTip = new Color(0.78f, 0.86f, 0.90f);
        var malachorGland = new Color(0.93f, 0.96f, 1.00f);
        var saddleWarm = new Color(0.62f, 0.38f, 0.22f);

        for (int z = -4; z <= 4; z++)
        {
            int wingSpan = 5 - Math.Abs(z + 1);
            if (wingSpan < 1) wingSpan = 1;
            for (int x = -wingSpan; x <= wingSpan; x++)
            {
                bool isSpine = Math.Abs(x) <= 1 && Math.Abs(z) <= 2;
                int yMin = isSpine ? -1 : 0;
                int yMax = isSpine ? 1 : 0;
                for (int y = yMin; y <= yMax; y++)
                {
                    Color col = y < 0
                        ? malachorGland
                        : (isSpine && z == 0 ? saddleWarm : (Math.Abs(x) >= wingSpan - 1 ? wingTip : bodyTop));
                    AddVoxelCubeCW(verts, norms, colors, new Vector3(x * v, y * v, z * v), v, col);
                }
            }
        }

        return FinalizeMesh(verts, norms, colors);
    }

    private static ArrayMesh BuildSkyLeviathanVoxelMesh()
    {
        var verts = new List<Vector3>(4096);
        var norms = new List<Vector3>(4096);
        var colors = new List<Color>(4096);

        // Discrete 0.65m micro-voxel Sky Leviathan with pale white Malachor V ballast belly & timber nomad deck
        const float v = 0.65f;
        var hullSlate = new Color(0.32f, 0.42f, 0.48f);
        var malachorGland = new Color(0.94f, 0.96f, 0.99f);
        var deckTimber = new Color(0.55f, 0.39f, 0.24f);
        var sailBanner = new Color(0.82f, 0.32f, 0.24f);

        for (int z = -7; z <= 7; z++)
        {
            int halfW = Math.Max(1, 5 - Math.Abs(z) / 2);
            for (int x = -halfW; x <= halfW; x++)
            {
                for (int y = -2; y <= 2; y++)
                {
                    // Tapered underside + flat dorsal nomad deck
                    if (y == -2 && (Math.Abs(x) > halfW - 2 || Math.Abs(z) > 4)) continue;
                    if (y == 2 && (Math.Abs(x) > halfW - 1 || Math.Abs(z) > 5)) continue;

                    Color col = y <= -1
                        ? malachorGland
                        : (y == 2 ? deckTimber : hullSlate);
                    AddVoxelCubeCW(verts, norms, colors, new Vector3(x * v, y * v, z * v), v, col);
                }
            }

            // Swept outrigger fins (ATMOSFAR silhouette)
            if (z == -2 || z == 2 || z == 5)
            {
                for (int side = -1; side <= 1; side += 2)
                {
                    for (int fx = 1; fx <= 4; fx++)
                    {
                        int x = side * (halfW + fx);
                        AddVoxelCubeCW(verts, norms, colors, new Vector3(x * v, 0.4f * v, z * v), v,
                            fx >= 3 ? sailBanner : malachorGland);
                    }
                }
            }
        }

        // Nomad helm mast & Malachor lantern spire on dorsal deck
        for (int my = 3; my <= 6; my++)
        {
            AddVoxelCubeCW(verts, norms, colors, new Vector3(0f, my * v, -1f * v), v * 0.85f,
                my == 6 ? malachorGland : deckTimber);
        }

        return FinalizeMesh(verts, norms, colors);
    }

    private static ArrayMesh FinalizeMesh(List<Vector3> verts, List<Vector3> norms, List<Color> colors)
    {
        var mesh = new ArrayMesh();
        var arrays = new global::Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = verts.ToArray();
        arrays[(int)Mesh.ArrayType.Normal] = norms.ToArray();
        arrays[(int)Mesh.ArrayType.Color] = colors.ToArray();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        return mesh;
    }

    private static void AddVoxelCubeCW(
        List<Vector3> verts, List<Vector3> norms, List<Color> colors,
        Vector3 center, float size, Color color)
    {
        float h = size * 0.5f;
        Vector3 p000 = center + new Vector3(-h, -h, -h);
        Vector3 p100 = center + new Vector3(h, -h, -h);
        Vector3 p110 = center + new Vector3(h, h, -h);
        Vector3 p010 = center + new Vector3(-h, h, -h);
        Vector3 p001 = center + new Vector3(-h, -h, h);
        Vector3 p101 = center + new Vector3(h, -h, h);
        Vector3 p111 = center + new Vector3(h, h, h);
        Vector3 p011 = center + new Vector3(-h, h, h);

        // Strict Godot CW outward winding when looking toward the face from outside
        AddQuadCW(verts, norms, colors, p011, p111, p101, p001, Vector3.Back, color * 0.96f);    // +Z
        AddQuadCW(verts, norms, colors, p110, p010, p000, p100, Vector3.Forward, color * 0.90f); // -Z
        AddQuadCW(verts, norms, colors, p111, p110, p100, p101, Vector3.Right, color * 0.93f);   // +X
        AddQuadCW(verts, norms, colors, p010, p011, p001, p000, Vector3.Left, color * 0.88f);    // -X
        AddQuadCW(verts, norms, colors, p010, p110, p111, p011, Vector3.Up, color * 1.04f);      // +Y
        AddQuadCW(verts, norms, colors, p001, p101, p100, p000, Vector3.Down, color * 0.72f);    // -Y
    }

    private static void AddQuadCW(
        List<Vector3> verts, List<Vector3> norms, List<Color> colors,
        Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 n, Color col)
    {
        verts.Add(a); verts.Add(b); verts.Add(c);
        verts.Add(a); verts.Add(c); verts.Add(d);
        for (int i = 0; i < 6; i++)
        {
            norms.Add(n);
            colors.Add(col);
        }
    }
}
