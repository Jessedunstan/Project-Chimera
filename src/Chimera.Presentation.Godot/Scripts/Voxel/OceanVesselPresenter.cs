using System.Collections.Generic;
using Godot;
using Chimera.Core.Physics.Hydrology;
using Chimera.Core.Presentation;
using GColor = Godot.Color;
using GVector3 = Godot.Vector3;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.Voxel;

/// <summary>
/// Discrete micro-voxel presenter for Buoyant Wooden Boats and Pressurized Dwarven Bathyscaphes.
/// Built strictly with <see cref="ToolMicroVoxel"/> + <see cref="VoxelToolMeshBuilder"/> (Law IV &amp; Law X).
/// </summary>
public partial class OceanVesselPresenter : Node3D
{
    private MeshInstance3D? _boatMesh;
    private MeshInstance3D? _subMesh;
    private SpotLight3D? _subSpotlight;

    public override void _Ready()
    {
        var mat = new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true,
            Roughness = 0.55f,
            Metallic = 0.25f
        };

        _boatMesh = new MeshInstance3D
        {
            Name = "WoodenBoatMicroVoxel",
            Mesh = BuildBoatMesh(),
            MaterialOverride = mat,
            Visible = false
        };
        AddChild(_boatMesh);

        _subMesh = new MeshInstance3D
        {
            Name = "DwarvenBathyscapheMicroVoxel",
            Mesh = BuildBathyscapheMesh(),
            MaterialOverride = mat,
            Visible = false
        };
        _subSpotlight = new SpotLight3D
        {
            Name = "BathyscapheHeadlight",
            LightColor = new GColor(0.45f, 0.92f, 1.0f),
            LightEnergy = 4.5f,
            SpotRange = 55.0f,
            SpotAngle = 32.0f,
            Position = new GVector3(0f, 0.2f, 1.35f),
            Rotation = new GVector3(0f, Mathf.Pi, 0f)
        };
        _subMesh.AddChild(_subSpotlight);
        AddChild(_subMesh);
    }

    public bool FloodlightEnabled { get; set; } = true;

    public void UpdateVessel(in OceanVesselState state)
    {
        if (_boatMesh == null || _subMesh == null) return;

        bool showBoat = state.Kind == OceanVesselKind.WoodenBoat;
        bool showSub = state.Kind == OceanVesselKind.DwarvenBathyscaphe;
        _boatMesh.Visible = showBoat;
        _subMesh.Visible = showSub;

        if (_subSpotlight != null)
        {
            _subSpotlight.Visible = showSub && FloodlightEnabled;
            float stress = state.HullCrushToleranceMPa > 0.01f
                ? System.Math.Clamp(state.CurrentPressureMPa / state.HullCrushToleranceMPa, 0f, 1f)
                : 0f;
            _subSpotlight.LightColor = (stress > 0.75f || state.IsHullBreached)
                ? new GColor(1.0f, 0.45f, 0.22f)
                : new GColor(0.45f, 0.92f, 1.0f);
            _subSpotlight.LightEnergy = (stress > 0.75f || state.IsHullBreached) ? 6.0f : 4.5f;
        }

        var active = showBoat ? _boatMesh : (showSub ? _subMesh : null);
        if (active != null)
        {
            active.Position = new GVector3(state.Position.X, state.Position.Y, state.Position.Z);
            active.Rotation = new GVector3(state.PitchRad, state.HeadingRad, state.RollRad);
        }
    }

    private static ArrayMesh BuildBoatMesh()
    {
        var v = new List<ToolMicroVoxel>(16)
        {
            new(new SVector3(0f, -0.15f, 0f), new SVector3(1.5f, 0.25f, 3.2f), 0xFF6B4226u, 0),   // Keel hull
            new(new SVector3(-0.68f, 0.12f, 0f), new SVector3(0.22f, 0.42f, 3.0f), 0xFF8C5A34u, 0), // Port gunwale
            new(new SVector3(0.68f, 0.12f, 0f), new SVector3(0.22f, 0.42f, 3.0f), 0xFF8C5A34u, 0),  // Starboard gunwale
            new(new SVector3(0f, 0.18f, 1.65f), new SVector3(0.85f, 0.38f, 0.65f), 0xFF9B6842u, 0),  // Bow prow
            new(new SVector3(0f, 0.18f, -1.55f), new SVector3(1.35f, 0.38f, 0.25f), 0xFF7A4B2Cu, 0), // Stern transom
            new(new SVector3(0f, 1.15f, 0.1f), new SVector3(0.14f, 1.85f, 0.14f), 0xFF54341Eu, 0),   // Mast
        };
        return VoxelToolMeshBuilder.BuildMesh(v.ToArray());
    }

    private static ArrayMesh BuildBathyscapheMesh()
    {
        var v = new List<ToolMicroVoxel>(16)
        {
            new(new SVector3(0f, 0f, 0f), new SVector3(1.65f, 1.45f, 2.35f), 0xFF4F5D6Bu, 0),       // Riveted iron hull
            new(new SVector3(0f, 0.85f, 0.15f), new SVector3(0.85f, 0.45f, 0.95f), 0xFFB8863Bu, 0), // Brass conning tower
            new(new SVector3(0f, 0.15f, 1.22f), new SVector3(0.72f, 0.68f, 0.18f), 0xFF45E6FFu, 0), // Glowing quartz viewport
            new(new SVector3(-0.92f, -0.25f, 0f), new SVector3(0.28f, 0.35f, 1.75f), 0xFF39424Au, 0), // Port ballast tank
            new(new SVector3(0.92f, -0.25f, 0f), new SVector3(0.28f, 0.35f, 1.75f), 0xFF39424Au, 0),  // Starboard ballast tank
            new(new SVector3(0f, 0f, -1.32f), new SVector3(0.55f, 0.55f, 0.25f), 0xFFD09840u, 0),     // Brass propeller shroud
        };
        return VoxelToolMeshBuilder.BuildMesh(v.ToArray());
    }
}
