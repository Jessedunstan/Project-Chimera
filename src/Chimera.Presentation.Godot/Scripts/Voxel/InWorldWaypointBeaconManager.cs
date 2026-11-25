using System;
using System.Collections.Generic;
using Godot;

namespace Chimera.Presentation.Godot.Voxel;

/// <summary>
/// Floating In-World 3D Waypoint Beacons and Landmark Pillars.
/// Renders vertical glowing light pillars, floating gemstone markers, and billboard distance tags
/// over all key landmarks so they can be identified from hundreds of meters across mountain terrain.
/// Follows Law I (Pure Presentation), Law IV (Spatial Grounding), and Law VIII (Tactile Feedback).
/// </summary>
public partial class InWorldWaypointBeaconManager : Node3D
{
    public sealed class WaypointBeacon
    {
        public string Id { get; }
        public string Title { get; }
        public Vector3 Position { get; set; }
        public Color ThemeColor { get; }
        public Node3D ContainerNode { get; }
        public MeshInstance3D BeamMesh { get; }
        public MeshInstance3D DiamondMesh { get; }
        public Label3D Label { get; }

        public WaypointBeacon(
            string id,
            string title,
            Vector3 position,
            Color themeColor,
            Node3D container,
            MeshInstance3D beam,
            MeshInstance3D diamond,
            Label3D label)
        {
            Id = id;
            Title = title;
            Position = position;
            ThemeColor = themeColor;
            ContainerNode = container;
            BeamMesh = beam;
            DiamondMesh = diamond;
            Label = label;
        }
    }

    private readonly List<WaypointBeacon> _beacons = new(16);
    private bool _beaconsVisible = true;
    private float _timeAccumulator = 0f;

    public bool BeaconsVisible
    {
        get => _beaconsVisible;
        set
        {
            _beaconsVisible = value;
            Visible = value;
        }
    }

    public void RegisterOrUpdateBeacon(string id, string title, Vector3 position, Color themeColor)
    {
        var existing = _beacons.Find(b => b.Id == id);
        if (existing != null)
        {
            existing.Position = position;
            existing.ContainerNode.GlobalPosition = position;
            return;
        }

        var container = new Node3D { Name = $"Beacon_{id}" };
        AddChild(container);
        container.GlobalPosition = position;

        // 1. Tall glowing vertical light pillar beam (180m high cylinder)
        var beamMat = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            BlendMode = BaseMaterial3D.BlendModeEnum.Add,
            AlbedoColor = new Color(themeColor.R, themeColor.G, themeColor.B, 0.42f),
            CullMode = BaseMaterial3D.CullModeEnum.Disabled
        };

        var cylinder = new CylinderMesh
        {
            TopRadius = 0.22f,
            BottomRadius = 0.28f,
            Height = 180.0f,
            RadialSegments = 12
        };

        var beamMesh = new MeshInstance3D
        {
            Name = "BeamPillar",
            Mesh = cylinder,
            MaterialOverride = beamMat,
            Position = new Vector3(0, 90.0f, 0)
        };
        container.AddChild(beamMesh);

        // 2. Floating hovering diamond icon
        var diamondMat = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            AlbedoColor = themeColor
        };

        var box = new BoxMesh
        {
            Size = new Vector3(0.9f, 0.9f, 0.9f)
        };

        var diamondMesh = new MeshInstance3D
        {
            Name = "FloatingDiamond",
            Mesh = box,
            MaterialOverride = diamondMat,
            Position = new Vector3(0, 4.2f, 0),
            Rotation = new Vector3(Mathf.DegToRad(45), Mathf.DegToRad(45), 0)
        };
        container.AddChild(diamondMesh);

        // 3. 3D Billboard Distance Tag (visible through fog & terrain)
        var label = new Label3D
        {
            Name = "DistanceTag",
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            NoDepthTest = true, // Guarantees beacon name can be read from deep across the valley
            FontSize = 20,
            OutlineSize = 6,
            Modulate = themeColor,
            OutlineModulate = new Color(0.02f, 0.04f, 0.08f, 0.95f),
            Position = new Vector3(0, 5.6f, 0),
            Text = $"{title}\n[Calculating...]"
        };
        container.AddChild(label);

        _beacons.Add(new WaypointBeacon(id, title, position, themeColor, container, beamMesh, diamondMesh, label));
    }

    public void UpdateBeacons(Vector3 heroPos, float delta)
    {
        if (!_beaconsVisible || _beacons.Count == 0)
        {
            return;
        }

        _timeAccumulator += delta;

        for (int i = 0; i < _beacons.Count; i++)
        {
            var b = _beacons[i];
            float dist = heroPos.DistanceTo(b.Position);

            // Dynamic rotation and hovering float
            float bob = Mathf.Sin(_timeAccumulator * 2.5f + i) * 0.35f;
            b.DiamondMesh.Position = new Vector3(0, 4.2f + bob, 0);
            b.DiamondMesh.RotateY(delta * 1.8f);

            b.Label.Position = new Vector3(0, 5.6f + bob, 0);
            b.Label.Text = $"{b.Title}\n[{dist:F0}m]";

            // Smooth proximity fade: if standing directly inside the beacon, fade beam to avoid blinding
            if (b.BeamMesh.MaterialOverride is StandardMaterial3D beamMat)
            {
                float alpha = Mathf.Clamp((dist - 2.0f) / 6.0f, 0.05f, 0.45f);
                beamMat.AlbedoColor = new Color(b.ThemeColor.R, b.ThemeColor.G, b.ThemeColor.B, alpha);
            }
        }
    }
}
