using System;
using Godot;
using Chimera.Core.Ecology.Behavior;
using Chimera.Core.Ecology.Kinematics;
using GColor = Godot.Color;
using GVector3 = Godot.Vector3;
using NVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.Voxel;

/// <summary>
/// Specialized Multi-Limb 3D Voxel Rig &amp; Presentation Node for Rain World's 4 Apex Species:
/// 1. <see cref="DropbugAmbushEngine"/>: Inverted ceiling stalker, 35-deg frustum cone, parabolic drop &amp; mandible clamp.
/// 2. <see cref="CentipedeKinematicsEngine"/>: 8-segment bi-directional Verlet chain, armored chitin plates &amp; bio-electric arc.
/// 3. <see cref="VultureKinematicsAndHarpoonEngine"/>: 1.5Hz flapping wings, detachable bone mask &amp; twin pneumatic harpoons.
/// 4. <see cref="ScavengerTribeAndBallisticsEngine"/>: 3-slot spear/pearl/bomb inventory, tribal karma stance &amp; spear ballistics.
/// </summary>
public partial class ApexCavernEcologyPresenter : Node3D
{
    private DropbugAmbushEngine _dropbugEngine = null!;
    private CentipedeKinematicsEngine _centipedeEngine = null!;
    private VultureKinematicsAndHarpoonEngine _vultureEngine = null!;
    private ScavengerTribeAndBallisticsEngine _scavengerEngine = null!;
    private ScavengerTollOutpostAndHarpoonCombatEngine _tollOutpostEngine = null!;

    private Node3D _dropbugRig = null!;
    private Node3D[] _centipedeSegmentNodes = null!;
    private Node3D _vultureRig = null!;
    private Node3D _vultureLeftWing = null!;
    private Node3D _vultureRightWing = null!;
    private Node3D _scavengerRig = null!;
    private Label3D _ecologyLabel = null!;

    private ulong _microTick;
    private readonly NVector3[] _preyPositions = new NVector3[1];
    private readonly NVector3[] _preyVelocities = new NVector3[1];
    private readonly ulong[] _preyIds = { 101UL };

    public DropbugAmbushEngine Dropbug => _dropbugEngine;
    public CentipedeKinematicsEngine Centipede => _centipedeEngine;
    public VultureKinematicsAndHarpoonEngine Vulture => _vultureEngine;
    public ScavengerTribeAndBallisticsEngine Scavenger => _scavengerEngine;

    public void InitializeAtPosition(GVector3 worldAnchor)
    {
        Position = worldAnchor;

        // 1. Initialize Core Engines
        _dropbugEngine = new DropbugAmbushEngine(new NVector3(0.0f, 5.5f, 0.0f));
        _centipedeEngine = new CentipedeKinematicsEngine();
        _centipedeEngine.Initialize(new NVector3(-3.0f, 0.45f, 1.5f), segmentCount: 8, chunkRadius: 0.28f, segmentSpacing: 0.42f);
        _vultureEngine = new VultureKinematicsAndHarpoonEngine(new NVector3(2.8f, 3.8f, -1.2f));
        _vultureEngine.FireHarpoons(new NVector3(0.0f, 0.5f, 1.5f), targetEntityId: 101UL);
        _scavengerEngine = new ScavengerTribeAndBallisticsEngine(initialKarma: 35.0f);
        _tollOutpostEngine = new ScavengerTollOutpostAndHarpoonCombatEngine(new NVector3(2.2f, 0.0f, 2.2f));
        _tollOutpostEngine.TryBarterPearlForTool(_scavengerEngine, requestExplosiveBomb: true, out _);

        BuildDropbugRig();
        BuildCentipedeRig();
        BuildKingVultureRig();
        BuildScavengerRig();
        BuildScavengerTollOutpostVisuals();

        _ecologyLabel = new Label3D
        {
            Position = new GVector3(0.0f, 4.8f, 0.0f),
            PixelSize = 0.008f,
            FontSize = 30,
            OutlineSize = 8,
            Modulate = new GColor(0.55f, 1.0f, 0.72f),
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            Text = "[APEX ECOLOGY MULTI-LIMB RIGS]",
            Visible = false // Default OFF to prevent overlapping courtyard text; toggled via [B]
        };
        AddChild(_ecologyLabel);
    }

    public void SetOverlayLabelsVisible(bool visible)
    {
        if (_ecologyLabel != null)
            _ecologyLabel.Visible = visible;
    }

    public override void _Process(double delta)
    {
        if (_dropbugEngine == null) return;
        _microTick++;
        float t = _microTick / 60.0f;

        // Simulated moving prey passing beneath the Dropbug's ambush cone
        _preyPositions[0] = new NVector3(MathF.Sin(t * 0.8f) * 1.4f, 0.5f, MathF.Cos(t * 0.8f) * 1.4f);
        _preyVelocities[0] = new NVector3(MathF.Cos(t * 0.8f) * 1.1f, 0.0f, -MathF.Sin(t * 0.8f) * 1.1f);

        // 1. Step Dropbug Ambush Engine
        _dropbugEngine.StepSimulation(_microTick, _preyPositions, _preyVelocities, _preyIds);
        if (_dropbugRig != null)
        {
            _dropbugRig.Position = new GVector3(_dropbugEngine.Position.X, _dropbugEngine.Position.Y, _dropbugEngine.Position.Z);
            // Invert upside-down when stalking on ceiling
            float roll = _dropbugEngine.State == DropbugState.CeilingStalking ? MathF.PI : 0.0f;
            _dropbugRig.Rotation = new GVector3(0.0f, t * 0.5f, roll);
        }

        // 2. Step Centipede Bi-Directional Verlet Engine
        if (_microTick % 240 == 0)
        {
            _centipedeEngine.ReverseLocomotionDirection();
        }
        NVector3 centipedeDir = new NVector3(MathF.Cos(t * 0.9f), 0.0f, MathF.Sin(t * 0.9f));
        _centipedeEngine.StepSimulation(centipedeDir, targetSpeed: 2.2f, voxelVolume: null, gravity: 0.0f);

        var chunks = _centipedeEngine.Chunks;
        for (int i = 0; i < chunks.Length && i < _centipedeSegmentNodes.Length; i++)
        {
            var cPos = chunks[i].Position;
            _centipedeSegmentNodes[i].Position = new GVector3(cPos.X, MathF.Max(0.35f, cPos.Y), cPos.Z);
        }

        // 3. Step King Vulture Aerodynamics & Harpoons
        NVector3 flightDir = new NVector3(-MathF.Sin(t * 0.6f), 0.0f, MathF.Cos(t * 0.6f));
        _vultureEngine.StepFlightSimulation(_microTick, flightDir, targetSpeed: 1.8f);
        if (_vultureRig != null)
        {
            var vp = _vultureEngine.TorsoPosition;
            _vultureRig.Position = new GVector3(vp.X, Math.Clamp(vp.Y, 2.5f, 4.8f), vp.Z);
            float flapAngle = MathF.Sin(2.0f * MathF.PI * VultureKinematicsAndHarpoonEngine.FlapFrequencyHz * t) * 0.55f;
            if (_vultureLeftWing != null) _vultureLeftWing.Rotation = new GVector3(0, 0, flapAngle);
            if (_vultureRightWing != null) _vultureRightWing.Rotation = new GVector3(0, 0, -flapAngle);
        }

        // 4. Step Scavenger Karma Decay & Idle Vigilance
        _scavengerEngine.StepKarmaDecay(1.0f / 60.0f);
        if (_scavengerRig != null)
        {
            _scavengerRig.Rotation = new GVector3(0, MathF.Sin(t * 1.4f) * 0.45f, 0);
        }

        if (_ecologyLabel != null)
        {
            _ecologyLabel.Text =
                $"[APEX ECOLOGY, SCAVENGER TOLL OUTPOST & HARPOON COMBAT]\n" +
                $"Dropbug: {_dropbugEngine.State} | Centipede Lead Seg: #{_centipedeEngine.ActiveLeadSegmentIndex} ({_centipedeEngine.BioChargeLevel01 * 100f:F0}% kV)\n" +
                $"King Vulture Harpoons: ACTIVE | Scavenger Toll: {(_tollOutpostEngine.Outpost.IsPassagePaidForCurrentCycle ? "PASSAGE PAID" : "TOLL DUE")} (Pearls: {_tollOutpostEngine.Outpost.TreasuryPearlCount} | Karma {_scavengerEngine.TribalKarmaScore:+0;-0})";
        }
    }

    private void BuildScavengerTollOutpostVisuals()
    {
        var timberMat = new StandardMaterial3D { AlbedoColor = new GColor(0.36f, 0.24f, 0.14f), Roughness = 0.90f };
        var boneMat = new StandardMaterial3D { AlbedoColor = new GColor(0.90f, 0.86f, 0.76f), Roughness = 0.50f };
        var lanternMat = new StandardMaterial3D
        {
            AlbedoColor = new GColor(1.0f, 0.48f, 0.12f),
            EmissionEnabled = true,
            Emission = new GColor(1.0f, 0.42f, 0.08f),
            EmissionEnergyMultiplier = 2.6f
        };
        var pearlTreasuryMat = new StandardMaterial3D
        {
            AlbedoColor = new GColor(0.75f, 0.94f, 1.0f),
            EmissionEnabled = true,
            Emission = new GColor(0.55f, 0.88f, 1.0f),
            EmissionEnergyMultiplier = 2.2f
        };

        var outpostNode = new Node3D { Name = "ScavengerTollOutpost", Position = new GVector3(3.4f, 0.0f, 1.6f) };
        AddChild(outpostNode);

        // Tall Toll Totem Pole + Crossbar + Bone Skull Trophy + Hanging Orange Lanterns + Pearl Treasury Bowl
        AddBox(outpostNode, new GVector3(0.22f, 2.8f, 0.22f), new GVector3(0, 1.4f, 0), timberMat);
        AddBox(outpostNode, new GVector3(1.40f, 0.16f, 0.16f), new GVector3(0, 2.45f, 0), timberMat);
        AddBox(outpostNode, new GVector3(0.42f, 0.38f, 0.42f), new GVector3(0, 2.85f, 0), boneMat);
        AddBox(outpostNode, new GVector3(0.24f, 0.32f, 0.24f), new GVector3(-0.58f, 2.15f, 0), lanternMat);
        AddBox(outpostNode, new GVector3(0.24f, 0.32f, 0.24f), new GVector3( 0.58f, 2.15f, 0), lanternMat);

        // Pearl Barter Pedestal & Treasury Pearls
        AddBox(outpostNode, new GVector3(0.65f, 0.35f, 0.65f), new GVector3(-0.75f, 0.18f, 0.35f), timberMat);
        AddBox(outpostNode, new GVector3(0.18f, 0.18f, 0.18f), new GVector3(-0.85f, 0.42f, 0.35f), pearlTreasuryMat);
        AddBox(outpostNode, new GVector3(0.18f, 0.18f, 0.18f), new GVector3(-0.65f, 0.42f, 0.35f), pearlTreasuryMat);
    }

    private void BuildDropbugRig()
    {
        var chitinMat = new StandardMaterial3D { AlbedoColor = new GColor(0.14f, 0.12f, 0.18f), Roughness = 0.45f };
        var mandibleMat = new StandardMaterial3D { AlbedoColor = new GColor(0.75f, 0.18f, 0.22f), Roughness = 0.35f };

        _dropbugRig = new Node3D { Name = "DropbugRig", Position = new GVector3(0, 5.5f, 0) };
        AddChild(_dropbugRig);

        // Chitinous arched carapace + 6 grasping ceiling legs + twin scythe mandibles
        AddBox(_dropbugRig, new GVector3(0.55f, 0.28f, 0.85f), GVector3.Zero, chitinMat);
        AddBox(_dropbugRig, new GVector3(0.08f, 0.12f, 0.45f), new GVector3(-0.18f, -0.05f, 0.55f), mandibleMat);
        AddBox(_dropbugRig, new GVector3(0.08f, 0.12f, 0.45f), new GVector3( 0.18f, -0.05f, 0.55f), mandibleMat);

        for (int leg = -1; leg <= 1; leg++)
        {
            AddBox(_dropbugRig, new GVector3(0.50f, 0.08f, 0.08f), new GVector3(-0.42f, -0.10f, leg * 0.28f), chitinMat);
            AddBox(_dropbugRig, new GVector3(0.50f, 0.08f, 0.08f), new GVector3( 0.42f, -0.10f, leg * 0.28f), chitinMat);
        }
    }

    private void BuildCentipedeRig()
    {
        var darkBodyMat = new StandardMaterial3D { AlbedoColor = new GColor(0.15f, 0.15f, 0.17f), Roughness = 0.6f };
        var armorPlateMat = new StandardMaterial3D { AlbedoColor = new GColor(0.92f, 0.36f, 0.08f), Roughness = 0.35f };
        var shockNodeMat = new StandardMaterial3D
        {
            AlbedoColor = new GColor(0.30f, 0.88f, 1.0f),
            EmissionEnabled = true,
            Emission = new GColor(0.25f, 0.80f, 1.0f),
            EmissionEnergyMultiplier = 2.4f
        };

        _centipedeSegmentNodes = new Node3D[8];
        for (int i = 0; i < 8; i++)
        {
            var seg = new Node3D { Name = $"CentipedeSeg_{i}" };
            AddChild(seg);

            // Inner segment core + dorsal orange chitinous carapace shell + lateral legs
            AddBox(seg, new GVector3(0.38f, 0.26f, 0.38f), GVector3.Zero, darkBodyMat);
            AddBox(seg, new GVector3(0.44f, 0.14f, 0.40f), new GVector3(0, 0.12f, 0), armorPlateMat);
            AddBox(seg, new GVector3(0.68f, 0.06f, 0.08f), new GVector3(0, -0.08f, 0), darkBodyMat);

            // Terminal bio-electric capacitor electrodes on both Head (0) and Tail (7)
            if (i == 0 || i == 7)
            {
                AddBox(seg, new GVector3(0.12f, 0.12f, 0.26f), new GVector3(-0.14f, 0.04f, 0.24f), shockNodeMat);
                AddBox(seg, new GVector3(0.12f, 0.12f, 0.26f), new GVector3( 0.14f, 0.04f, 0.24f), shockNodeMat);
            }

            _centipedeSegmentNodes[i] = seg;
        }
    }

    private void BuildKingVultureRig()
    {
        var plumageMat = new StandardMaterial3D { AlbedoColor = new GColor(0.26f, 0.22f, 0.28f), Roughness = 0.75f };
        var maskMat = new StandardMaterial3D { AlbedoColor = new GColor(0.92f, 0.88f, 0.78f), Roughness = 0.40f };
        var harpoonMat = new StandardMaterial3D
        {
            AlbedoColor = new GColor(0.95f, 0.22f, 0.18f),
            EmissionEnabled = true,
            Emission = new GColor(0.90f, 0.15f, 0.10f),
            EmissionEnergyMultiplier = 1.6f
        };

        _vultureRig = new Node3D { Name = "KingVultureRig", Position = new GVector3(2.8f, 3.8f, -1.2f) };
        AddChild(_vultureRig);

        // Thoracic gas-sac body + cranial bone mask + twin pneumatic harpoon pylons
        AddBox(_vultureRig, new GVector3(0.75f, 0.65f, 1.15f), GVector3.Zero, plumageMat);
        AddBox(_vultureRig, new GVector3(0.46f, 0.42f, 0.36f), new GVector3(0, 0.22f, 0.72f), maskMat);
        AddBox(_vultureRig, new GVector3(0.14f, 0.14f, 0.65f), new GVector3(-0.48f, 0.25f, 0.35f), harpoonMat);
        AddBox(_vultureRig, new GVector3(0.14f, 0.14f, 0.65f), new GVector3( 0.48f, 0.25f, 0.35f), harpoonMat);

        _vultureLeftWing = new Node3D { Position = new GVector3(-0.40f, 0.15f, 0.0f) };
        _vultureRig.AddChild(_vultureLeftWing);
        AddBox(_vultureLeftWing, new GVector3(1.65f, 0.10f, 0.65f), new GVector3(-0.82f, 0, 0), plumageMat);

        _vultureRightWing = new Node3D { Position = new GVector3(0.40f, 0.15f, 0.0f) };
        _vultureRig.AddChild(_vultureRightWing);
        AddBox(_vultureRightWing, new GVector3(1.65f, 0.10f, 0.65f), new GVector3(0.82f, 0, 0), plumageMat);
    }

    private void BuildScavengerRig()
    {
        var furMat = new StandardMaterial3D { AlbedoColor = new GColor(0.58f, 0.42f, 0.28f), Roughness = 0.85f };
        var eyeMat = new StandardMaterial3D
        {
            AlbedoColor = new GColor(1.0f, 0.85f, 0.20f),
            EmissionEnabled = true,
            Emission = new GColor(1.0f, 0.75f, 0.10f),
            EmissionEnergyMultiplier = 2.0f
        };
        var spearMat = new StandardMaterial3D { AlbedoColor = new GColor(0.70f, 0.72f, 0.78f), Metallic = 0.85f, Roughness = 0.25f };
        var pearlMat = new StandardMaterial3D
        {
            AlbedoColor = new GColor(0.95f, 0.96f, 1.0f),
            EmissionEnabled = true,
            Emission = new GColor(0.75f, 0.88f, 1.0f),
            EmissionEnergyMultiplier = 1.8f
        };

        _scavengerRig = new Node3D { Name = "ScavengerTribalRig", Position = new GVector3(2.2f, 0.0f, 2.2f) };
        AddChild(_scavengerRig);

        // Hunched torso, head, wide expressive eyes, antlers, and 3-slot back/hand inventory (Spear + Data Pearl)
        AddBox(_scavengerRig, new GVector3(0.44f, 0.68f, 0.32f), new GVector3(0, 0.65f, 0), furMat);
        AddBox(_scavengerRig, new GVector3(0.38f, 0.36f, 0.38f), new GVector3(0, 1.18f, 0.08f), furMat);
        AddBox(_scavengerRig, new GVector3(0.10f, 0.10f, 0.06f), new GVector3(-0.11f, 1.22f, 0.26f), eyeMat);
        AddBox(_scavengerRig, new GVector3(0.10f, 0.10f, 0.06f), new GVector3( 0.11f, 1.22f, 0.26f), eyeMat);

        // Held Rebar Spear in right hand + Glowing Pearl at belt
        AddBox(_scavengerRig, new GVector3(0.06f, 0.06f, 1.55f), new GVector3(0.32f, 0.82f, 0.25f), spearMat);
        AddBox(_scavengerRig, new GVector3(0.16f, 0.16f, 0.16f), new GVector3(-0.28f, 0.72f, 0.12f), pearlMat);
    }

    private static void AddBox(Node3D parent, GVector3 size, GVector3 localPos, Material mat)
    {
        var inst = new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = size },
            Position = localPos,
            MaterialOverride = mat
        };
        parent.AddChild(inst);
    }
}
