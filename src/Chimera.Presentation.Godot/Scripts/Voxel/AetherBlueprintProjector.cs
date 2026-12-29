using System;
using Godot;
using Chimera.Core.Macro.Architecture;
using Chimera.Core.Voxels;

namespace Chimera.Presentation.Godot.Voxel;

/// <summary>
/// Aetheric 3D Blue Volume Projector for Commander Mode architectural construction.
/// In Commander Mode ([V]), selecting a blueprint renders a translucent cyan/blue aether projection
/// over the terrain at the cursor's raycast contact point.
/// Allows rotation ([R]), bounds inspection, and stamps discrete voxels into <see cref="VoxelWorld"/> on Left-Click.
/// Adheres strictly to Law IV (Voxel Primacy) and Law IX (Physical Grounding).
/// </summary>
public partial class AetherBlueprintProjector : Node3D
{
    private StructureBlueprint? _activeBlueprint;
    private int _rotationSteps = 0;
    private Vector3I _currentOriginVoxel = Vector3I.Zero;
    private bool _isValidPlacement = true;
    private bool _hasEvaluatedPlacement;
    private int _evaluatedRotationSteps = -1;
    private BlueprintLayout? _activeLayout;
    private BlueprintPlacementReport _placementReport;

    private static readonly Color ValidTagColor = new(0.0f, 0.95f, 1.0f);
    private static readonly Color InvalidTagColor = new(1.0f, 0.45f, 0.40f);

    private MeshInstance3D _aetherMeshInstance = null!;
    private StandardMaterial3D _aetherMaterial = null!;
    private StandardMaterial3D _invalidMaterial = null!;
    private Label3D _floatingInfoTag = null!;

    public StructureBlueprint? ActiveBlueprint => _activeBlueprint;
    public bool HasActiveBlueprint => _activeBlueprint != null;
    public int RotationSteps => _rotationSteps;
    public Vector3I CurrentOriginVoxel => _currentOriginVoxel;
    public bool IsPlacementValid => _hasEvaluatedPlacement && _isValidPlacement;
    public BlueprintPlacementReport PlacementReport => _placementReport;

    public event Action<StructureBlueprint, Vector3I, int>? OnBlueprintPlaced;
    public event Action? OnPlacementCancelled;

    public override void _Ready()
    {
        // 1. Aether Mesh Instance
        _aetherMeshInstance = new MeshInstance3D
        {
            Name = "BlueprintAetherMesh",
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
        AddChild(_aetherMeshInstance);

        // 2. Cyan Aether Shader Material (Semi-transparent additive glowing blue)
        _aetherMaterial = new StandardMaterial3D
        {
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            AlbedoColor = new Color(0.0f, 0.85f, 1.0f, 0.38f),
            EmissionEnabled = true,
            Emission = new Color(0.0f, 0.70f, 1.0f),
            EmissionEnergyMultiplier = 1.25f,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.PerPixel,
            CullMode = BaseMaterial3D.CullModeEnum.Back,
            DepthDrawMode = BaseMaterial3D.DepthDrawModeEnum.Always
        };

        // 3. Red Warning Material for invalid obstructions
        _invalidMaterial = new StandardMaterial3D
        {
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            AlbedoColor = new Color(1.0f, 0.20f, 0.20f, 0.45f),
            EmissionEnabled = true,
            Emission = new Color(1.0f, 0.15f, 0.15f),
            EmissionEnergyMultiplier = 1.4f,
            CullMode = BaseMaterial3D.CullModeEnum.Back
        };

        // 4. Floating 3D Info Tag above aether projection
        _floatingInfoTag = new Label3D
        {
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            // Constant size on screen: the Commander camera is tens of metres away, where world-size text is not readable.
            FixedSize = true,
            PixelSize = 0.0015f,
            NoDepthTest = true,
            FontSize = 26,
            OutlineSize = 8,
            Modulate = new Color(0.0f, 0.95f, 1.0f),
            OutlineModulate = new Color(0.0f, 0.05f, 0.15f, 0.9f)
        };
        AddChild(_floatingInfoTag);

        Visible = false;
    }

    /// <summary>
    /// Selects and activates a blueprint for aetheric placement.
    /// </summary>
    public void SetBlueprint(StructureBlueprint blueprint)
    {
        _activeBlueprint = blueprint;
        _rotationSteps = 0;
        _activeLayout = BlueprintLayout.Resolve(blueprint, _rotationSteps);
        _hasEvaluatedPlacement = false;
        Visible = true;
        RebuildAetherMesh();
    }

    /// <summary>
    /// Clears active blueprint and hides aether projection.
    /// </summary>
    public void CancelPlacement()
    {
        _activeBlueprint = null;
        _activeLayout = null;
        _hasEvaluatedPlacement = false;
        Visible = false;
        if (_aetherMeshInstance != null)
        {
            _aetherMeshInstance.Mesh = null;
        }
        OnPlacementCancelled?.Invoke();
    }

    /// <summary>
    /// Rotates the active blueprint by 90 degrees around the Y axis.
    /// </summary>
    public void Rotate(int deltaSteps = 1)
    {
        if (_activeBlueprint == null) return;
        _rotationSteps = (_rotationSteps + deltaSteps + 4) % 4;
        _activeLayout = BlueprintLayout.Resolve(_activeBlueprint, _rotationSteps);
        _hasEvaluatedPlacement = false;
        RebuildAetherMesh();
    }

    /// <summary>
    /// Updates world position of the aether projection matching cursor raycast ground hit.
    /// </summary>
    public void UpdateCursorPosition(Vector3 hitGroundPos, VoxelWorld? world = null)
    {
        if (_activeBlueprint == null || !Visible) return;

        var (dimX, dimY, dimZ) = _activeBlueprint.GetRotatedDimensions(_rotationSteps);

        // Center the structure footprint around the hit cursor.
        // hitGroundPos is the empty cell above the ground voxel, so the foundation layer sits on the ground.
        int originX = Mathf.FloorToInt(hitGroundPos.X - dimX * 0.5f);
        int originY = Mathf.FloorToInt(hitGroundPos.Y);
        int originZ = Mathf.FloorToInt(hitGroundPos.Z - dimZ * 0.5f);

        var newOrigin = new Vector3I(originX, originY, originZ);
        if (newOrigin == _currentOriginVoxel && _evaluatedRotationSteps == _rotationSteps && _hasEvaluatedPlacement)
        {
            return; // Same cell and rotation: the placement check result does not change.
        }

        _currentOriginVoxel = newOrigin;
        GlobalPosition = new Vector3(originX, originY, originZ);

        // The Core placement check decides if the site is valid (ground contact, no fluid under the foundation).
        if (world != null && _activeLayout != null)
        {
            _placementReport = BlueprintConstructionSite.EvaluatePlacement(world, _activeLayout, originX, originY, originZ);
            _isValidPlacement = _placementReport.IsValid;
        }
        else
        {
            _placementReport = default;
            _isValidPlacement = true;
        }
        _hasEvaluatedPlacement = true;
        _evaluatedRotationSteps = _rotationSteps;

        string status = _placementReport.Verdict switch
        {
            BlueprintPlacementVerdict.FoundationUnsupported => "✖ No ground below the foundation",
            BlueprintPlacementVerdict.FoundationSubmerged => "✖ Foundation is in a fluid",
            _ => _placementReport.PlinthVoxels > 0
                ? $"✔ Valid site (+{_placementReport.PlinthVoxels} foundation plinth voxels)"
                : "✔ Valid site"
        };

        // Position floating info tag at the top center of the structure
        _floatingInfoTag.Position = new Vector3(dimX * 0.5f, dimY + 2.5f, dimZ * 0.5f);
        _floatingInfoTag.Text = $"🏛️ {_activeBlueprint.DisplayName}\n" +
                                $"Footprint: {dimX} x {dimY} x {dimZ} (Rot: {_rotationSteps * 90}°) | {status}\n" +
                                $"[Left-Click] Place | [R] Rotate 90° | [Right-Click] Cancel";
        _floatingInfoTag.Modulate = _isValidPlacement ? ValidTagColor : InvalidTagColor;

        _aetherMeshInstance.MaterialOverride = _isValidPlacement ? _aetherMaterial : _invalidMaterial;
    }

    /// <summary>
    /// Confirms the placement at the current cursor cell. Fires <see cref="OnBlueprintPlaced"/> and keeps the
    /// aether projection active, so the player can place the same blueprint again. Returns false if the site is not valid.
    /// The caller creates the construction site on the simulation thread; this node does not write voxels.
    /// </summary>
    public bool TryConfirmPlacement()
    {
        if (_activeBlueprint == null || !Visible || !_hasEvaluatedPlacement || !_isValidPlacement) return false;
        OnBlueprintPlaced?.Invoke(_activeBlueprint, _currentOriginVoxel, _rotationSteps);
        return true;
    }

    /// <summary>
    /// Places the structure: stamps authentic discrete voxels into the simulation world.
    /// </summary>
    public bool TryPlace(VoxelWorld world)
    {
        if (_activeBlueprint == null || !Visible) return false;

        ArgumentNullException.ThrowIfNull(world);

        int placed = _activeBlueprint.StampToWorld(
            world,
            _currentOriginVoxel.X,
            _currentOriginVoxel.Y,
            _currentOriginVoxel.Z,
            _rotationSteps
        );

        OnBlueprintPlaced?.Invoke(_activeBlueprint, _currentOriginVoxel, _rotationSteps);
        CancelPlacement();
        return placed > 0;
    }

    private void RebuildAetherMesh()
    {
        if (_activeBlueprint == null)
        {
            _aetherMeshInstance.Mesh = null;
            return;
        }

        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        var voxels = _activeBlueprint.Voxels;
        for (int i = 0; i < voxels.Count; i++)
        {
            var bv = voxels[i];
            if (bv.Material == Core.Macro.Materials.MaterialId.None)
                continue; // Skip air hollows in aether projection

            var (rx, ry, rz) = _activeBlueprint.TransformVoxel(
                bv.RelX, bv.RelY, bv.RelZ,
                0, 0, 0,
                _rotationSteps
            );

            AddAetherCube(st, new Vector3(rx, ry, rz));
        }

        st.GenerateNormals();
        _aetherMeshInstance.Mesh = st.Commit();
        _aetherMeshInstance.MaterialOverride = _aetherMaterial;
    }

    private static void AddAetherCube(SurfaceTool st, Vector3 pos)
    {
        // Dimensions slightly shrunken (0.02m margin) to emphasize individual voxel blueprint blocks
        float minX = pos.X + 0.02f, maxX = pos.X + 0.98f;
        float minY = pos.Y + 0.02f, maxY = pos.Y + 0.98f;
        float minZ = pos.Z + 0.02f, maxZ = pos.Z + 0.98f;

        // Strict Clockwise winding (p0, p2, p1) & (p0, p3, p2) for CullMode.Back
        // +Y Top Face
        AddQuad(st, new Vector3(minX, maxY, minZ), new Vector3(maxX, maxY, minZ), new Vector3(maxX, maxY, maxZ), new Vector3(minX, maxY, maxZ), Vector3.Up);
        // -Y Bottom Face
        AddQuad(st, new Vector3(minX, minY, maxZ), new Vector3(maxX, minY, maxZ), new Vector3(maxX, minY, minZ), new Vector3(minX, minY, minZ), Vector3.Down);
        // +Z South Face
        AddQuad(st, new Vector3(minX, minY, maxZ), new Vector3(maxX, minY, maxZ), new Vector3(maxX, maxY, maxZ), new Vector3(minX, maxY, maxZ), Vector3.Back);
        // -Z North Face
        AddQuad(st, new Vector3(maxX, minY, minZ), new Vector3(minX, minY, minZ), new Vector3(minX, maxY, minZ), new Vector3(maxX, maxY, minZ), Vector3.Forward);
        // +X East Face
        AddQuad(st, new Vector3(maxX, minY, maxZ), new Vector3(maxX, minY, minZ), new Vector3(maxX, maxY, minZ), new Vector3(maxX, maxY, maxZ), Vector3.Right);
        // -X West Face
        AddQuad(st, new Vector3(minX, minY, minZ), new Vector3(minX, minY, maxZ), new Vector3(minX, maxY, maxZ), new Vector3(minX, maxY, minZ), Vector3.Left);
    }

    private static void AddQuad(SurfaceTool st, Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, Vector3 normal)
    {
        // Clockwise winding for Godot StandardMaterial3D Backface Culling
        st.SetNormal(normal);
        st.SetUV(new Vector2(0, 0)); st.AddVertex(p0);
        st.SetUV(new Vector2(1, 1)); st.AddVertex(p2);
        st.SetUV(new Vector2(1, 0)); st.AddVertex(p1);

        st.SetNormal(normal);
        st.SetUV(new Vector2(0, 0)); st.AddVertex(p0);
        st.SetUV(new Vector2(0, 1)); st.AddVertex(p3);
        st.SetUV(new Vector2(1, 1)); st.AddVertex(p2);
    }
}
