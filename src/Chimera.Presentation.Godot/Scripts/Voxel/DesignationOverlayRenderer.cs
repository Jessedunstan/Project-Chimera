using System;
using System.Collections.Generic;
using Godot;
using Chimera.Core.Micro.AI;

namespace Chimera.Presentation.Godot.Voxel;

/// <summary>
/// Presentation renderer that draws 3D highlight brackets and zone boundaries
/// over all active colony designations in <see cref="ColonyDesignationRegistry"/>.
/// Uses pure dynamic vertex generation in ImmediateMesh with zero texture allocations.
/// </summary>
public partial class DesignationOverlayRenderer : Node3D
{
    private MeshInstance3D _wireframeMeshInstance = null!;
    private ImmediateMesh _immediateMesh = null!;
    private StandardMaterial3D _overlayMaterial = null!;

    public ColonyDesignationRegistry? Registry { get; set; }

    public override void _Ready()
    {
        _immediateMesh = new ImmediateMesh();
        _overlayMaterial = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            VertexColorUseAsAlbedo = true,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
            NoDepthTest = false
        };

        _wireframeMeshInstance = new MeshInstance3D
        {
            Mesh = _immediateMesh,
            MaterialOverride = _overlayMaterial
        };
        AddChild(_wireframeMeshInstance);
    }

    public void Redraw()
    {
        if (Registry == null || _immediateMesh == null) return;

        _immediateMesh.ClearSurfaces();

        var entries = Registry.Entries;
        var zones = Registry.Zones;

        if (entries.Length == 0 && zones.Length == 0) return;

        _immediateMesh.SurfaceBegin(Mesh.PrimitiveType.Lines);

        // 1. Draw wireframe brackets around individual designated voxels
        for (int i = 0; i < entries.Length; i++)
        {
            ref readonly var entry = ref entries[i];
            if (!entry.IsActive) continue;

            Color col = GetOrderColor(entry.Order.JobKind, entry.State);
            DrawVoxelWireframe(entry.Order.TargetX, entry.Order.TargetY, entry.Order.TargetZ, col);
        }

        // 2. Draw bounding boundary lines around active colony zones
        for (int i = 0; i < zones.Length; i++)
        {
            ref readonly var zone = ref zones[i];
            Color zoneCol = GetZoneColor(zone.Kind);
            DrawZoneBoundingBox(zone.MinX, zone.MinY, zone.MinZ, zone.MaxX + 1, zone.MaxY + 1, zone.MaxZ + 1, zoneCol);
        }

        _immediateMesh.SurfaceEnd();
    }

    private void DrawVoxelWireframe(int x, int y, int z, Color color)
    {
        float x0 = x + 0.02f;
        float y0 = y + 0.02f;
        float z0 = z + 0.02f;
        float x1 = x + 0.98f;
        float y1 = y + 0.98f;
        float z1 = z + 0.98f;

        // Bottom quad
        Line(x0, y0, z0, x1, y0, z0, color);
        Line(x1, y0, z0, x1, y0, z1, color);
        Line(x1, y0, z1, x0, y0, z1, color);
        Line(x0, y0, z1, x0, y0, z0, color);

        // Top quad
        Line(x0, y1, z0, x1, y1, z0, color);
        Line(x1, y1, z0, x1, y1, z1, color);
        Line(x1, y1, z1, x0, y1, z1, color);
        Line(x0, y1, z1, x0, y1, z0, color);

        // Vertical pillars
        Line(x0, y0, z0, x0, y1, z0, color);
        Line(x1, y0, z0, x1, y1, z0, color);
        Line(x1, y0, z1, x1, y1, z1, color);
        Line(x0, y0, z1, x0, y1, z1, color);
    }

    private void DrawZoneBoundingBox(int minX, int minY, int minZ, int maxX, int maxY, int maxZ, Color color)
    {
        float x0 = minX;
        float y0 = minY + 0.05f; // slightly raised above floor
        float z0 = minZ;
        float x1 = maxX;
        float y1 = maxY;
        float z1 = maxZ;

        // Base perimeter
        Line(x0, y0, z0, x1, y0, z0, color);
        Line(x1, y0, z0, x1, y0, z1, color);
        Line(x1, y0, z1, x0, y0, z1, color);
        Line(x0, y0, z1, x0, y0, z0, color);

        // Top perimeter
        Line(x0, y1, z0, x1, y1, z0, color);
        Line(x1, y1, z0, x1, y1, z1, color);
        Line(x1, y1, z1, x0, y1, z1, color);
        Line(x0, y1, z1, x0, y1, z0, color);

        // Vertical corner pillars
        Line(x0, y0, z0, x0, y1, z0, color);
        Line(x1, y0, z0, x1, y1, z0, color);
        Line(x1, y0, z1, x1, y1, z1, color);
        Line(x0, y0, z1, x0, y1, z1, color);
    }

    private void Line(float x0, float y0, float z0, float x1, float y1, float z1, Color color)
    {
        _immediateMesh.SurfaceSetColor(color);
        _immediateMesh.SurfaceAddVertex(new Vector3(x0, y0, z0));
        _immediateMesh.SurfaceSetColor(color);
        _immediateMesh.SurfaceAddVertex(new Vector3(x1, y1, z1));
    }

    private static Color GetOrderColor(PawnJobKind kind, DesignationState state)
    {
        float alpha = state == DesignationState.Claimed ? 0.95f : 0.70f;
        return kind switch
        {
            PawnJobKind.MineVoxel => new Color(1.0f, 0.75f, 0.15f, alpha),     // Amber
            PawnJobKind.FellFlora => new Color(0.20f, 0.90f, 0.35f, alpha),     // Green
            PawnJobKind.ClearSilt => new Color(0.15f, 0.85f, 0.95f, alpha),     // Cyan
            PawnJobKind.HarvestCrop => new Color(0.85f, 0.40f, 0.95f, alpha),   // Violet
            PawnJobKind.HaulToStockpile => new Color(1.0f, 0.55f, 0.20f, alpha), // Orange
            PawnJobKind.SmoothRock => new Color(0.90f, 0.90f, 0.95f, alpha),    // Silver
            PawnJobKind.ConstructStructure => new Color(0.95f, 0.85f, 0.25f, alpha),
            _ => new Color(1.0f, 0.75f, 0.15f, alpha)
        };
    }

    private static Color GetZoneColor(ColonyZoneKind kind) => kind switch
    {
        ColonyZoneKind.FarmPlotPlumpHelmet => new Color(0.75f, 0.35f, 0.95f, 0.85f),
        ColonyZoneKind.FoodStockpile => new Color(0.80f, 0.50f, 0.20f, 0.85f),
        ColonyZoneKind.MineralStoneStockpile => new Color(0.55f, 0.60f, 0.70f, 0.85f),
        _ => new Color(0.30f, 0.80f, 0.95f, 0.85f)
    };
}
