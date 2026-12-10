using System;
using Godot;
using Chimera.Core.Micro.AI;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.Voxel;

/// <summary>
/// 3D Volume Drag-Selection Marquee for Dwarf Fortress / RimWorld Commander Mode.
/// Renders an authentic pulsating translucent bounding box with grid-snapped corner brackets
/// and active volume dimension telemetry (e.g. "4x2x5 = 40 voxels").
/// </summary>
public partial class VolumeSelectionMarqueeNode3D : Node3D
{
    private MeshInstance3D _boxMeshInstance = null!;
    private StandardMaterial3D _boxMaterial = null!;
    private Label3D _dimensionLabel = null!;

    public bool IsDragging { get; private set; } = false;
    public Vector3I DragStartVoxel { get; private set; }
    public Vector3I DragCurrentVoxel { get; private set; }

    public PawnJobKind ActiveDesignationMode { get; set; } = PawnJobKind.MineVoxel;
    public ColonyZoneKind ActiveZoneMode { get; set; } = ColonyZoneKind.None;
    public bool IsCancelMode { get; set; } = false;

    public override void _Ready()
    {
        _boxMaterial = new StandardMaterial3D
        {
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
            AlbedoColor = new Color(1.0f, 0.70f, 0.15f, 0.35f) // Default gold/amber for mining
        };

        _boxMeshInstance = new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = Vector3.One },
            MaterialOverride = _boxMaterial,
            Visible = false
        };
        AddChild(_boxMeshInstance);

        _dimensionLabel = new Label3D
        {
            Text = "",
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            Modulate = new Color(1.0f, 1.0f, 1.0f),
            OutlineModulate = new Color(0.1f, 0.1f, 0.1f),
            OutlineSize = 4,
            FontSize = 22,
            Visible = false
        };
        AddChild(_dimensionLabel);
    }

    public void StartDrag(Vector3I voxelCoord)
    {
        IsDragging = true;
        DragStartVoxel = voxelCoord;
        DragCurrentVoxel = voxelCoord;
        UpdateVisualTransform();
        _boxMeshInstance.Visible = true;
        _dimensionLabel.Visible = true;
    }

    public void UpdateDrag(Vector3I voxelCoord)
    {
        if (!IsDragging) return;
        DragCurrentVoxel = voxelCoord;
        UpdateVisualTransform();
    }

    public void EndDrag(out Vector3I minCoord, out Vector3I maxCoord)
    {
        IsDragging = false;
        _boxMeshInstance.Visible = false;
        _dimensionLabel.Visible = false;

        minCoord = new Vector3I(
            Math.Min(DragStartVoxel.X, DragCurrentVoxel.X),
            Math.Min(DragStartVoxel.Y, DragCurrentVoxel.Y),
            Math.Min(DragStartVoxel.Z, DragCurrentVoxel.Z)
        );

        maxCoord = new Vector3I(
            Math.Max(DragStartVoxel.X, DragCurrentVoxel.X),
            Math.Max(DragStartVoxel.Y, DragCurrentVoxel.Y),
            Math.Max(DragStartVoxel.Z, DragCurrentVoxel.Z)
        );
    }

    public void CancelDrag()
    {
        IsDragging = false;
        _boxMeshInstance.Visible = false;
        _dimensionLabel.Visible = false;
    }

    private void UpdateVisualTransform()
    {
        int minX = Math.Min(DragStartVoxel.X, DragCurrentVoxel.X);
        int maxX = Math.Max(DragStartVoxel.X, DragCurrentVoxel.X);
        int minY = Math.Min(DragStartVoxel.Y, DragCurrentVoxel.Y);
        int maxY = Math.Max(DragStartVoxel.Y, DragCurrentVoxel.Y);
        int minZ = Math.Min(DragStartVoxel.Z, DragCurrentVoxel.Z);
        int maxZ = Math.Max(DragStartVoxel.Z, DragCurrentVoxel.Z);

        int sizeX = maxX - minX + 1;
        int sizeY = maxY - minY + 1;
        int sizeZ = maxZ - minZ + 1;
        int totalVoxels = sizeX * sizeY * sizeZ;

        Vector3 center = new Vector3(
            minX + sizeX * 0.5f,
            minY + sizeY * 0.5f,
            minZ + sizeZ * 0.5f
        );

        _boxMeshInstance.GlobalPosition = center;
        _boxMeshInstance.Scale = new Vector3(sizeX + 0.02f, sizeY + 0.02f, sizeZ + 0.02f);

        // Update tint color based on active mode
        Color tint = GetActiveModeColor();
        _boxMaterial.AlbedoColor = tint;

        // Position dimension label above the marquee
        _dimensionLabel.GlobalPosition = new Vector3(center.X, maxY + 1.25f, center.Z);
        string modeName = GetActiveModeName();
        _dimensionLabel.Text = $"{modeName}\n{sizeX}x{sizeY}x{sizeZ} ({totalVoxels} voxels)";
        _dimensionLabel.Modulate = new Color(tint.R, tint.G, tint.B, 1.0f);
    }

    private Color GetActiveModeColor()
    {
        if (IsCancelMode)
        {
            return new Color(0.95f, 0.20f, 0.20f, 0.40f); // Red for cancel
        }

        if (ActiveZoneMode != ColonyZoneKind.None)
        {
            return ActiveZoneMode switch
            {
                ColonyZoneKind.FarmPlotPlumpHelmet => new Color(0.70f, 0.30f, 0.95f, 0.40f), // Purple for farm
                ColonyZoneKind.FoodStockpile => new Color(0.75f, 0.45f, 0.20f, 0.40f),       // Brown for food stockpile
                ColonyZoneKind.MineralStoneStockpile => new Color(0.50f, 0.55f, 0.65f, 0.40f),// Slate for stone stockpile
                _ => new Color(0.20f, 0.75f, 0.95f, 0.40f)
            };
        }

        return ActiveDesignationMode switch
        {
            PawnJobKind.MineVoxel => new Color(1.0f, 0.70f, 0.15f, 0.38f),         // Amber gold
            PawnJobKind.FellFlora => new Color(0.20f, 0.85f, 0.35f, 0.38f),         // Forest green
            PawnJobKind.ClearSilt => new Color(0.15f, 0.80f, 0.95f, 0.38f),         // Aqua cyan
            PawnJobKind.HarvestCrop => new Color(0.85f, 0.40f, 0.90f, 0.38f),       // Violet
            PawnJobKind.HaulToStockpile => new Color(1.0f, 0.55f, 0.20f, 0.38f),    // Orange
            PawnJobKind.SmoothRock => new Color(0.80f, 0.85f, 0.90f, 0.38f),        // White stone
            PawnJobKind.ConstructStructure => new Color(0.95f, 0.85f, 0.30f, 0.38f),// Blueprint yellow
            _ => new Color(1.0f, 0.70f, 0.15f, 0.38f)
        };
    }

    private string GetActiveModeName()
    {
        if (IsCancelMode) return "❌ Cancel Designation";
        if (ActiveZoneMode != ColonyZoneKind.None)
        {
            return ActiveZoneMode switch
            {
                ColonyZoneKind.FarmPlotPlumpHelmet => "🍄 Farm Plot Zone (Plump Helmets)",
                ColonyZoneKind.FoodStockpile => "📦 Food Stockpile Zone",
                ColonyZoneKind.MineralStoneStockpile => "🪨 Stone Stockpile Zone",
                _ => "📦 Colony Zone"
            };
        }

        return ActiveDesignationMode switch
        {
            PawnJobKind.MineVoxel => "⛏️ Mine Voxels [D -> M]",
            PawnJobKind.FellFlora => "🪓 Fell Flora & Trees [D -> F]",
            PawnJobKind.ClearSilt => "🧹 Clear Mud Silt [D -> S]",
            PawnJobKind.HarvestCrop => "🧺 Harvest Crops [D -> H]",
            PawnJobKind.HaulToStockpile => "📦 Haul Loose Blocks To Stockpile",
            PawnJobKind.SmoothRock => "✨ Smooth Rock [D -> R]",
            PawnJobKind.ConstructStructure => "🔨 Construct Structure [D -> C]",
            _ => "📐 Architect Designation"
        };
    }
}
