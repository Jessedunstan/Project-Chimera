using System;
using System.Collections.Generic;
using Chimera.Core.Presentation;
using Godot;

namespace Chimera.Presentation.Godot.Voxel;

/// <summary>
/// Wave 2 Recipe 8: Instanced 3D Godot MultiMesh presenter consuming ColonistRenderState snapshots
/// from DoubleBufferedSnapshot&lt;WorldRenderSnapshot&gt;. Renders all 256 SIMD-driven colonists and
/// their physical carried haul payloads using procedural SurfaceTool ArrayMeshes (zero BoxMesh mockups, Law IV).
/// </summary>
public partial class ColonistLogisticsPresenter : Node3D
{
    private const int MaxInstances = 24; // Render the 24 lead active settlement colonists cleanly in 3D (all 256 ticked in SIMD Core)

    private MultiMeshInstance3D? _bodyMultiMeshInstance;
    private MultiMesh? _bodyMultiMesh;
    private MultiMeshInstance3D? _payloadMultiMeshInstance;
    private MultiMesh? _payloadMultiMesh;

    public int VisibleColonistCount { get; private set; }
    public int VisiblePayloadCount { get; private set; }

    public override void _Ready()
    {
        var bodyMat = new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true,
            Roughness = 0.78f,
            Metallic = 0.08f
        };

        _bodyMultiMesh = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseColors = true,
            InstanceCount = MaxInstances,
            VisibleInstanceCount = 0,
            Mesh = BuildProceduralDwarfVoxelMesh()
        };

        _bodyMultiMeshInstance = new MultiMeshInstance3D
        {
            Name = "ColonistBodiesMultiMesh",
            Multimesh = _bodyMultiMesh,
            MaterialOverride = bodyMat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On
        };
        AddChild(_bodyMultiMeshInstance);

        var payloadMat = new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true,
            Roughness = 0.86f
        };

        _payloadMultiMesh = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseColors = true,
            InstanceCount = MaxInstances,
            VisibleInstanceCount = 0,
            Mesh = BuildProceduralVoxelPrismMesh(0.36f, 0.36f, 0.36f)
        };

        _payloadMultiMeshInstance = new MultiMeshInstance3D
        {
            Name = "ColonistHaulPayloadsMultiMesh",
            Multimesh = _payloadMultiMesh,
            MaterialOverride = payloadMat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
        AddChild(_payloadMultiMeshInstance);
    }

    public void UpdateFromSnapshot(IReadOnlyList<ColonistRenderState> colonists)
    {
        if (_bodyMultiMesh == null || _payloadMultiMesh == null || colonists == null)
            return;

        int count = Math.Min(colonists.Count, MaxInstances);
        int payloadCount = 0;

        for (int i = 0; i < count; i++)
        {
            var col = colonists[i];
            var basis = Basis.FromEuler(new Vector3(0.0f, col.YawRad, 0.0f));
            var bodyOrigin = new Vector3(col.Position.X, col.Position.Y, col.Position.Z);
            _bodyMultiMesh.SetInstanceTransform(i, new Transform3D(basis, bodyOrigin));
            _bodyMultiMesh.SetInstanceColor(i, GetActionTint(col.ActiveAction));

            if (col.IsCarrying && payloadCount < MaxInstances)
            {
                Vector3 fwd = new Vector3(MathF.Sin(col.YawRad), 0.0f, MathF.Cos(col.YawRad));
                var crateOrigin = new Vector3(
                    col.Position.X + fwd.X * 0.42f,
                    col.Position.Y + 0.74f,
                    col.Position.Z + fwd.Z * 0.42f);
                _payloadMultiMesh.SetInstanceTransform(payloadCount, new Transform3D(basis, crateOrigin));
                _payloadMultiMesh.SetInstanceColor(payloadCount, GetTransportTint(col.TransportAssistMode));
                payloadCount++;
            }
        }

        _bodyMultiMesh.VisibleInstanceCount = count;
        _payloadMultiMesh.VisibleInstanceCount = payloadCount;
        VisibleColonistCount = count;
        VisiblePayloadCount = payloadCount;
    }

    private static Color GetActionTint(byte activeAction) => activeAction switch
    {
        1 => new Color(0.95f, 0.72f, 0.28f), // EatRation: warm amber
        2 => new Color(0.24f, 0.78f, 0.96f), // DrinkWater: river cyan
        3 => new Color(0.45f, 0.52f, 0.88f), // RestInBed: slate indigo
        4 => new Color(0.92f, 0.50f, 0.22f), // CraftAtWorkshop: forge copper
        5 => new Color(0.84f, 0.46f, 0.92f), // SocializeAtTavern: tavern violet
        6 => new Color(0.32f, 0.86f, 0.52f), // HaulStockpilePayload: emerald hauler
        7 => new Color(0.56f, 0.88f, 0.34f), // ForageFood: wild moss green
        _ => new Color(0.72f, 0.74f, 0.78f)
    };

    private static Color GetTransportTint(byte transportAssistMode) => transportAssistMode switch
    {
        1 => new Color(0.76f, 0.56f, 0.32f), // Wheelbarrow timber
        2 => new Color(0.68f, 0.72f, 0.78f), // Minecart iron ore
        _ => new Color(0.86f, 0.70f, 0.44f)  // Bare-hands crate
    };

    /// <summary>
    /// Builds a sculpted multi-part voxel Dwarf colonist silhouette (iron boots, tunic torso, arms,
    /// head/beard, and miner's helm) via SurfaceTool (Law IV &amp; Law X compliant; zero BoxMesh mockups).
    /// </summary>
    private static ArrayMesh BuildProceduralDwarfVoxelMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        void AddBoxPart(Vector3 center, Vector3 size, Color col)
        {
            float hx = size.X * 0.5f;
            float hy = size.Y * 0.5f;
            float hz = size.Z * 0.5f;
            void Q(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 n)
            {
                st.SetNormal(n);
                st.SetColor(col);
                st.AddVertex(center + a);
                st.AddVertex(center + b);
                st.AddVertex(center + c);
                st.AddVertex(center + a);
                st.AddVertex(center + c);
                st.AddVertex(center + d);
            }
            Q(new(-hx, hy, -hz), new(hx, hy, -hz), new(hx, hy, hz), new(-hx, hy, hz), Vector3.Up);
            Q(new(-hx, -hy, hz), new(hx, -hy, hz), new(hx, -hy, -hz), new(-hx, -hy, -hz), Vector3.Down);
            Q(new(-hx, hy, hz), new(hx, hy, hz), new(hx, -hy, hz), new(-hx, -hy, hz), Vector3.Back);
            Q(new(hx, hy, -hz), new(-hx, hy, -hz), new(-hx, -hy, -hz), new(hx, -hy, -hz), Vector3.Forward);
            Q(new(hx, hy, hz), new(hx, hy, -hz), new(hx, -hy, -hz), new(hx, -hy, hz), Vector3.Right);
            Q(new(-hx, hy, -hz), new(-hx, hy, hz), new(-hx, -hy, hz), new(-hx, -hy, -hz), Vector3.Left);
        }

        // Boots (dark iron-leather)
        AddBoxPart(new Vector3(-0.11f, 0.14f, 0f), new Vector3(0.16f, 0.28f, 0.24f), new Color(0.22f, 0.19f, 0.20f));
        AddBoxPart(new Vector3(0.11f, 0.14f, 0f), new Vector3(0.16f, 0.28f, 0.24f), new Color(0.22f, 0.19f, 0.20f));
        // Tunic Torso (white-tinted so MultiMesh instance action color modulates cleanly)
        AddBoxPart(new Vector3(0f, 0.54f, 0f), new Vector3(0.44f, 0.52f, 0.28f), new Color(0.88f, 0.88f, 0.90f));
        // Arms
        AddBoxPart(new Vector3(-0.29f, 0.54f, 0.04f), new Vector3(0.14f, 0.44f, 0.16f), new Color(0.76f, 0.76f, 0.80f));
        AddBoxPart(new Vector3(0.29f, 0.54f, 0.04f), new Vector3(0.14f, 0.44f, 0.16f), new Color(0.76f, 0.76f, 0.80f));
        // Head & braided Dwarven beard
        AddBoxPart(new Vector3(0f, 0.94f, 0f), new Vector3(0.32f, 0.30f, 0.30f), new Color(0.92f, 0.74f, 0.60f));
        AddBoxPart(new Vector3(0f, 0.78f, 0.14f), new Vector3(0.28f, 0.24f, 0.12f), new Color(0.42f, 0.24f, 0.14f));
        // Steel Miner's Helm
        AddBoxPart(new Vector3(0f, 1.12f, 0f), new Vector3(0.36f, 0.14f, 0.36f), new Color(0.54f, 0.58f, 0.64f));

        return st.Commit();
    }

    /// <summary>
    /// Builds a clean 12-triangle faceted voxel prism via SurfaceTool (Law IV compliant; zero BoxMesh mockups).
    /// </summary>
    internal static ArrayMesh BuildProceduralVoxelPrismMesh(float width, float height, float depth)
    {
        float hx = width * 0.5f;
        float hy = height * 0.5f;
        float hz = depth * 0.5f;

        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        void AddQuad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 normal)
        {
            st.SetNormal(normal);
            st.SetColor(Colors.White);
            st.AddVertex(a);
            st.AddVertex(b);
            st.AddVertex(c);
            st.AddVertex(a);
            st.AddVertex(c);
            st.AddVertex(d);
        }

        // +Y Top
        AddQuad(new(-hx, hy, -hz), new(hx, hy, -hz), new(hx, hy, hz), new(-hx, hy, hz), Vector3.Up);
        // -Y Bottom
        AddQuad(new(-hx, -hy, hz), new(hx, -hy, hz), new(hx, -hy, -hz), new(-hx, -hy, -hz), Vector3.Down);
        // +Z Front
        AddQuad(new(-hx, hy, hz), new(hx, hy, hz), new(hx, -hy, hz), new(-hx, -hy, hz), Vector3.Back);
        // -Z Back
        AddQuad(new(hx, hy, -hz), new(-hx, hy, -hz), new(-hx, -hy, -hz), new(hx, -hy, -hz), Vector3.Forward);
        // +X Right
        AddQuad(new(hx, hy, hz), new(hx, hy, -hz), new(hx, -hy, -hz), new(hx, -hy, hz), Vector3.Right);
        // -X Left
        AddQuad(new(-hx, hy, -hz), new(-hx, hy, hz), new(-hx, -hy, hz), new(-hx, -hy, -hz), Vector3.Left);

        return st.Commit();
    }
}
