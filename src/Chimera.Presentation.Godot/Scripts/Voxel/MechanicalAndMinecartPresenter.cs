using System;
using Godot;
using Chimera.Core.Macro.Mechanisms;
using Chimera.Core.Macro.Minecarts;
using GColor = Godot.Color;
using GVector3 = Godot.Vector3;
using NVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.Voxel;

/// <summary>
/// 3D Compound Voxel Presentation Node for Dwarf Fortress Rotational Power Grids &amp; Minecarts.
/// Actualizes <see cref="DfMechanicalPowerGrid"/>, <see cref="DfMachineComponent"/>,
/// <see cref="DfMinecart"/>, and <see cref="DfMinecartKinematicsEngine"/> in Godot 4.7.2.
///
/// Renders:
/// 1. 8-Paddle Oak &amp; Iron Waterwheel (100 Power generated when in flowing river/aquifer).
/// 2. Horizontal Drive Axle &amp; Interlocking Brass Gear Assembly (with Clutch engage/disengage visual state).
/// 3. Archimedes Screw Pump Assembly &amp; Powered Track Rollers.
/// 4. 3D Iron &amp; Oak Timber Rail Track Circuit (Slopes, Flat Straights, 90-Degree Curves, Powered Rollers).
/// 5. Forged Iron Minecart with 4 rotating flanged wheels and glowing Gold/Magma Ore payload.
/// </summary>
public partial class MechanicalAndMinecartPresenter : Node3D
{
    private readonly DfMechanicalPowerGrid _powerGrid = new();
    private readonly DfMinecartKinematicsEngine _kinematics = new();
    private readonly MinecartTrackNetworkAndForgeEngine _trackAndForge = new(forgeX: 3, forgeY: 0, forgeZ: 0);
    private DfMinecart _activeCart;

    private Node3D _waterwheelRotor = null!;
    private Node3D _horizontalAxleRotor = null!;
    private Node3D _gearAssemblyRotor = null!;
    private Node3D _screwPumpRotor = null!;
    private Node3D _minecartRoot = null!;
    private readonly Node3D[] _cartWheels = new Node3D[4];
    private StandardMaterial3D _gearMaterial = null!;
    private Label3D _telemetryLabel = null!;

    // Closed-loop 8m x 8m track circuit in local space around origin
    private const int TrackGridSize = 9;
    private readonly DfTrackType[,] _trackGrid = new DfTrackType[TrackGridSize, TrackGridSize];
    private GVector3 _anchorOrigin;
    private bool _clutchDisengaged;
    private float _waterwheelAngularVelocity;

    public DfMechanicalPowerGrid PowerGrid => _powerGrid;
    public DfMinecart ActiveCart => _activeCart;
    public DfMinecartKinematicsEngine KinematicsEngine => _kinematics;
    public bool IsClutchDisengaged => _clutchDisengaged;
    public Chimera.Core.Voxels.VoxelWorld? VoxelWorld { get; set; }

    public void UpdateWaterwheelState(float angularVelocityRadS, int dfPowerUnits, bool isFlowing)
    {
        _waterwheelAngularVelocity = angularVelocityRadS;
        if (_powerGrid.ComponentCount > 0)
        {
            ref var wheel = ref _powerGrid.GetComponent(0);
            wheel.IsInFlowingWater = isFlowing;
            wheel.BasePowerProduced = dfPowerUnits;
            _powerGrid.EvaluatePowerGrid();
        }
    }

    public void InitializeAtPosition(GVector3 worldAnchor)
    {
        _anchorOrigin = worldAnchor;
        Position = worldAnchor;

        BuildPowerGridModel();
        BuildTrackCircuitMap();
        BuildVisualMachinery();
        BuildVisualTrackCircuit();
        BuildVisualMinecart();

        // Spawn cart on the North-West corner heading East along Powered Rollers
        _activeCart = new DfMinecart(
            cartId: 1,
            materialCode: 201, // Forged Iron
            emptyMassKg: 60.0f,
            cargoMassKg: 140.0f, // Loaded with gold ore
            position: new NVector3(1.0f, 0.25f, 0.0f),
            velocity: new NVector3(4.5f, 0.0f, 0.0f));
    }

    private void BuildPowerGridModel()
    {
        // 1. Waterwheel (+100 Power)
        var wheel = new DfMachineComponent(1, DfMachineComponentType.Waterwheel, 0, 0, 0)
        {
            IsInFlowingWater = true
        };
        _powerGrid.TryAddComponent(in wheel);

        // 2. Horizontal Axle (-1 Power)
        var axle = new DfMachineComponent(2, DfMachineComponentType.HorizontalAxle, 1, 0, 0);
        _powerGrid.TryAddComponent(in axle);

        // 3. Gear Assembly (-5 Power)
        var gear = new DfMachineComponent(3, DfMachineComponentType.GearAssembly, 2, 0, 0);
        _powerGrid.TryAddComponent(in gear);

        // 4. Screw Pump (-10 Power, Magma-Safe)
        var pump = new DfMachineComponent(4, DfMachineComponentType.ScrewPump, 3, 0, 0, isMagmaSafe: true);
        _powerGrid.TryAddComponent(in pump);

        _powerGrid.EvaluatePowerGrid();
    }

    private void BuildTrackCircuitMap()
    {
        // Create a rectangular closed loop from X=[0..6], Z=[0..6]
        // Corner (0,0) = TurnSouthEast (Wait: if moving North (Z decreasing) to (0,0), turn East (+X))
        // Let's trace clockwise in (X, Z):
        // North edge (Z=0, X=1..5): Moving East (+X) with PoweredRollerEast
        // NE Corner (X=6, Z=0): Moving East (+X) -> turns South (+Z) => TurnNorthWest in DfMinecartKinematicsEngine
        // East edge (X=6, Z=1..5): Moving South (+Z) with SlopeDownSouth boost
        // SE Corner (X=6, Z=6): Moving South (+Z) -> turns West (-X) => TurnSouthWest
        // South edge (Z=6, X=1..5): Moving West (-X) with SlopeDownWest
        // SW Corner (X=0, Z=6): Moving West (-X) -> turns North (-Z) => TurnSouthEast
        // West edge (X=0, Z=1..5): Moving North (-Z) with PoweredRollerNorth
        // NW Corner (X=0, Z=0): Moving North (-Z) -> turns East (+X) => TurnNorthEast

        _trackGrid[0, 0] = DfTrackType.TurnNorthEast;
        _trackGrid[6, 0] = DfTrackType.TurnNorthWest;
        _trackGrid[6, 6] = DfTrackType.TurnSouthWest;
        _trackGrid[0, 6] = DfTrackType.TurnSouthEast;

        for (int i = 1; i <= 5; i++)
        {
            _trackGrid[i, 0] = DfTrackType.PoweredRollerEast;
            _trackGrid[6, i] = DfTrackType.SlopeDownSouth;
            _trackGrid[i, 6] = DfTrackType.SlopeDownWest;
            _trackGrid[0, i] = DfTrackType.PoweredRollerNorth;

            _trackAndForge.PlaceOrUpdateTrack(i, 0, 0, DfTrackType.PoweredRollerEast, isPowered: true);
            _trackAndForge.PlaceOrUpdateTrack(6, 0, i, DfTrackType.SlopeDownSouth, isPowered: false);
            _trackAndForge.PlaceOrUpdateTrack(i, 0, 6, DfTrackType.SlopeDownWest, isPowered: false);
            _trackAndForge.PlaceOrUpdateTrack(0, 0, i, DfTrackType.PoweredRollerNorth, isPowered: true);
        }
    }

    public void ToggleGearClutch()
    {
        _clutchDisengaged = !_clutchDisengaged;
        _powerGrid.TrySetGearClutch(3, _clutchDisengaged);
        _powerGrid.EvaluatePowerGrid();
    }

    public void ConfigureHydrologyCoordinates(int intakeLocalX, int intakeLocalY, int intakeLocalZ)
    {
        for (int i = 0; i < _powerGrid.ComponentCount; i++)
        {
            ref var c = ref _powerGrid.GetComponent(i);
            if (c.Type == DfMachineComponentType.ScrewPump)
            {
                c.X = intakeLocalX;
                c.Y = intakeLocalY;
                c.Z = intakeLocalZ;
            }
        }
    }

    public bool IsTargetingScrewPump(GVector3 rayOrigin, GVector3 rayDir, float maxDist, out GVector3 pumpWorldPos)
    {
        pumpWorldPos = _anchorOrigin + new GVector3(2.8f, 0.4f, 0.0f);
        var toPump = pumpWorldPos - rayOrigin;
        float proj = toPump.Dot(rayDir);
        if (proj > 0.0f && proj <= maxDist)
        {
            var closest = rayOrigin + (rayDir * proj);
            if (closest.DistanceTo(pumpWorldPos) <= 1.5f)
            {
                return true;
            }
        }
        return false;
    }

    public bool IsHeroRiding { get; set; }

    public GVector3 GetCartWorldPosition()
    {
        return _anchorOrigin + new GVector3(_activeCart.Position.X, _activeCart.Position.Y + 0.35f, _activeCart.Position.Z);
    }

    public NVector3 GetCartVelocity() => _activeCart.Velocity;

    public float GetCartSpeed() => _activeCart.Speed;

    public void PushCart(NVector3 impulse)
    {
        _activeCart.Velocity += impulse;
    }

    public bool ToggleRideState()
    {
        IsHeroRiding = !IsHeroRiding;
        if (IsHeroRiding)
        {
            if (_activeCart.Speed < 1.0f)
            {
                _activeCart.Velocity = new NVector3(3.5f, 0, 0);
            }
        }
        return IsHeroRiding;
    }

    public bool IsTargetingMinecart(GVector3 rayOrigin, GVector3 rayDir, float maxDist, out GVector3 cartWorldPos)
    {
        cartWorldPos = GetCartWorldPosition();
        var toCart = cartWorldPos - rayOrigin;
        float proj = toCart.Dot(rayDir);
        if (proj > 0.0f && proj <= maxDist)
        {
            var closest = rayOrigin + (rayDir * proj);
            if (closest.DistanceTo(cartWorldPos) <= 1.4f)
            {
                return true;
            }
        }
        return false;
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        _powerGrid.EvaluatePowerGrid();

        bool powered = _powerGrid.IsGridOperational && !_clutchDisengaged;
        float angularSpeed = powered ? 2.8f : 0.0f;

        // 1. Spin Waterwheel (hydrodynamic kinetics from flume chute or default)
        if (_waterwheelRotor != null && _waterwheelAngularVelocity > 0.01f)
            _waterwheelRotor.RotateZ(-_waterwheelAngularVelocity * dt);
        else if (_waterwheelRotor != null && _powerGrid.IsGridOperational && _waterwheelAngularVelocity <= 0.0f)
            _waterwheelRotor.RotateZ(-2.4f * dt);

        // 2. Spin Horizontal Axle, Gear Assembly & Screw Pump if clutch engaged
        if (powered)
        {
            _horizontalAxleRotor?.RotateX(angularSpeed * dt);
            _gearAssemblyRotor?.RotateY(angularSpeed * 1.5f * dt);
            _screwPumpRotor?.RotateY(-angularSpeed * 2.2f * dt);
        }

        if (_gearMaterial != null)
        {
            _gearMaterial.AlbedoColor = _clutchDisengaged
                ? new GColor(0.55f, 0.25f, 0.22f) // Disengaged rust-red
                : new GColor(0.85f, 0.68f, 0.24f); // Active Dwarven Brass
        }

        // 3. Step Minecart 60Hz Kinematics along the closed loop & Magma Forge Crucible Smelting
        StepMinecartOnCircuit();
        if (!_activeCart.HasPayload && _activeCart.Position.Z > 4.5f)
        {
            // Reload fresh gold/iron ore at the Southern mine chute so continuous smelting runs
            _activeCart.CargoMassKg = 100.0f;
            _activeCart.HasPayload = true;
        }
        _trackAndForge.StepMagmaForge(_powerGrid, ref _activeCart, dt);
    }

    private void StepMinecartOnCircuit()
    {
        // Continuous Swept Voxel Collision: never clip through solid granite/dirt walls
        if (VoxelWorld != null)
        {
            float dt = 1.0f / 60.0f;
            int cartWorldX = (int)MathF.Round(_anchorOrigin.X + _activeCart.Position.X + (_activeCart.Velocity.X * dt));
            int cartWorldY = (int)MathF.Round(_anchorOrigin.Y + _activeCart.Position.Y + 0.35f);
            int cartWorldZ = (int)MathF.Round(_anchorOrigin.Z + _activeCart.Position.Z + (_activeCart.Velocity.Z * dt));

            if (VoxelWorld.GetVoxel(cartWorldX, cartWorldY, cartWorldZ).IsSolid)
            {
                // Solid obstacle encountered: kinetic rebound & stop phasing
                _activeCart.Velocity = new NVector3(-_activeCart.Velocity.X * 0.4f, 0.0f, -_activeCart.Velocity.Z * 0.4f);
            }
        }

        int gx = Math.Clamp((int)MathF.Round(_activeCart.Position.X), 0, 6);
        int gz = Math.Clamp((int)MathF.Round(_activeCart.Position.Z), 0, 6);
        DfTrackType track = _trackGrid[gx, gz];

        bool rollersPowered = _powerGrid.IsGridOperational && !_clutchDisengaged;

        // Keep speed below critical derailment (18 m/s) during normal loop operation while allowing high-speed cornering
        if (_activeCart.Speed > 11.5f)
        {
            _activeCart.Velocity = NVector3.Normalize(_activeCart.Velocity) * 11.5f;
        }
        else if (_activeCart.Speed < 2.5f && rollersPowered)
        {
            _activeCart.Velocity = _activeCart.Velocity.LengthSquared() > 0.01f
                ? NVector3.Normalize(_activeCart.Velocity) * 4.5f
                : new NVector3(4.5f, 0, 0);
        }

        _kinematics.StepCart(ref _activeCart, track, rollersPowered, frictionMultiplier: 0.6f);

        // Snap gentle rail guide alignment so cart stays centered on the 6m x 6m square rails
        if (!_activeCart.IsDerailed)
        {
            if (MathF.Abs(_activeCart.Velocity.X) > MathF.Abs(_activeCart.Velocity.Z))
            {
                float targetZ = _activeCart.Position.Z < 3.0f ? 0.0f : 6.0f;
                _activeCart.Position.Z = Mathf.Lerp(_activeCart.Position.Z, targetZ, 0.35f);
                if (_activeCart.Position.X >= 6.0f && _activeCart.Velocity.X > 0)
                {
                    _activeCart.Position.X = 6.0f;
                    _kinematics.StepCart(ref _activeCart, DfTrackType.TurnNorthWest, rollersPowered);
                }
                else if (_activeCart.Position.X <= 0.0f && _activeCart.Velocity.X < 0)
                {
                    _activeCart.Position.X = 0.0f;
                    _kinematics.StepCart(ref _activeCart, DfTrackType.TurnSouthEast, rollersPowered);
                }
            }
            else
            {
                float targetX = _activeCart.Position.X < 3.0f ? 0.0f : 6.0f;
                _activeCart.Position.X = Mathf.Lerp(_activeCart.Position.X, targetX, 0.35f);
                if (_activeCart.Position.Z >= 6.0f && _activeCart.Velocity.Z > 0)
                {
                    _activeCart.Position.Z = 6.0f;
                    _kinematics.StepCart(ref _activeCart, DfTrackType.TurnSouthWest, rollersPowered);
                }
                else if (_activeCart.Position.Z <= 0.0f && _activeCart.Velocity.Z < 0)
                {
                    _activeCart.Position.Z = 0.0f;
                    _kinematics.StepCart(ref _activeCart, DfTrackType.TurnNorthEast, rollersPowered);
                }
            }
        }

        // Update 3D visual cart transform & wheel rotation
        if (_minecartRoot != null)
        {
            _minecartRoot.Position = new GVector3(_activeCart.Position.X, _activeCart.Position.Y, _activeCart.Position.Z);
            if (_activeCart.Velocity.LengthSquared() > 0.01f)
            {
                float yaw = MathF.Atan2(_activeCart.Velocity.X, _activeCart.Velocity.Z);
                _minecartRoot.Rotation = new GVector3(0.0f, yaw, 0.0f);
            }

            float wheelSpin = _activeCart.Speed * 0.06f;
            for (int i = 0; i < _cartWheels.Length; i++)
            {
                _cartWheels[i]?.RotateX(wheelSpin);
            }
        }

        if (_telemetryLabel != null)
        {
            _telemetryLabel.Text =
                $"[DF POWER GRID, TRACK NETWORK & MAGMA FORGE]\n" +
                $"Gen: {_powerGrid.TotalPowerGenerated}W | Load: {_powerGrid.TotalPowerLoad}W | Tracks Laid: {_trackAndForge.TrackCount}\n" +
                $"Cart: {_activeCart.Speed:F1} m/s ({_activeCart.KineticEnergyJoules:F0} J) | Forge Crucible: {_trackAndForge.ForgeState.TemperatureCelsius:F0}°C | Ingots Smelted: {_trackAndForge.ForgeState.RefinedIngotsProduced}";
        }
    }

    private void BuildVisualMachinery()
    {
        var oakMat = new StandardMaterial3D { AlbedoColor = new GColor(0.46f, 0.32f, 0.18f), Roughness = 0.85f };
        var darkOakMat = new StandardMaterial3D { AlbedoColor = new GColor(0.32f, 0.21f, 0.12f), Roughness = 0.90f };
        var ironMat = new StandardMaterial3D { AlbedoColor = new GColor(0.38f, 0.40f, 0.44f), Metallic = 0.75f, Roughness = 0.35f };
        _gearMaterial = new StandardMaterial3D { AlbedoColor = new GColor(0.85f, 0.68f, 0.24f), Metallic = 0.80f, Roughness = 0.30f };

        // 1. Waterwheel Assembly at (-2.2, 1.5, 0.0)
        var wheelStanchion = new Node3D { Name = "WaterwheelAssembly", Position = new GVector3(-2.4f, 1.4f, 0.0f) };
        AddChild(wheelStanchion);

        // Stone support piers
        AddVoxelBox(wheelStanchion, new GVector3(0.5f, 1.8f, 0.5f), new GVector3(0.0f, -0.5f, -0.7f), ironMat);
        AddVoxelBox(wheelStanchion, new GVector3(0.5f, 1.8f, 0.5f), new GVector3(0.0f, -0.5f, 0.7f), ironMat);

        _waterwheelRotor = new Node3D { Name = "WaterwheelRotor" };
        wheelStanchion.AddChild(_waterwheelRotor);

        // Central iron hub + 8 radial timber spokes & paddles
        AddVoxelBox(_waterwheelRotor, new GVector3(0.45f, 0.45f, 1.1f), GVector3.Zero, ironMat);
        for (int i = 0; i < 8; i++)
        {
            float angle = i * MathF.PI * 0.25f;
            var spokePivot = new Node3D { Rotation = new GVector3(0, 0, angle) };
            _waterwheelRotor.AddChild(spokePivot);

            // Spoke beam
            AddVoxelBox(spokePivot, new GVector3(0.14f, 2.4f, 0.16f), new GVector3(0, 0, -0.35f), oakMat);
            AddVoxelBox(spokePivot, new GVector3(0.14f, 2.4f, 0.16f), new GVector3(0, 0, 0.35f), oakMat);
            // Outer paddle blade
            AddVoxelBox(spokePivot, new GVector3(0.42f, 0.12f, 0.95f), new GVector3(0, 1.15f, 0), darkOakMat);
        }

        // 2. Horizontal Drive Axle connecting Waterwheel to Gear Assembly
        _horizontalAxleRotor = new Node3D { Name = "HorizontalAxle", Position = new GVector3(-1.2f, 1.4f, 0.0f) };
        AddChild(_horizontalAxleRotor);
        AddVoxelBox(_horizontalAxleRotor, new GVector3(1.8f, 0.24f, 0.24f), GVector3.Zero, oakMat);
        AddVoxelBox(_horizontalAxleRotor, new GVector3(0.3f, 0.32f, 0.32f), new GVector3(-0.6f, 0, 0), ironMat);
        AddVoxelBox(_horizontalAxleRotor, new GVector3(0.3f, 0.32f, 0.32f), new GVector3(0.6f, 0, 0), ironMat);

        // 3. Interlocking Gear Assembly at (0.0, 0.7, -0.8)
        var gearBase = new Node3D { Name = "GearAssembly", Position = new GVector3(0.0f, 0.6f, -0.85f) };
        AddChild(gearBase);
        AddVoxelBox(gearBase, new GVector3(0.8f, 0.3f, 0.8f), new GVector3(0, -0.45f, 0), ironMat);

        _gearAssemblyRotor = new Node3D { Name = "GearRotor", Position = new GVector3(0, 0.1f, 0) };
        gearBase.AddChild(_gearAssemblyRotor);
        AddVoxelBox(_gearAssemblyRotor, new GVector3(0.75f, 0.22f, 0.75f), GVector3.Zero, _gearMaterial);
        for (int t = 0; t < 4; t++)
        {
            var toothNode = new Node3D { Rotation = new GVector3(0, t * MathF.PI * 0.25f, 0) };
            _gearAssemblyRotor.AddChild(toothNode);
            AddVoxelBox(toothNode, new GVector3(1.05f, 0.18f, 0.22f), GVector3.Zero, _gearMaterial);
        }

        // 4. Archimedes Screw Pump at (1.4, 0.8, -0.85)
        var pumpHousing = new Node3D { Name = "ScrewPump", Position = new GVector3(1.35f, 0.8f, -0.85f) };
        AddChild(pumpHousing);
        AddVoxelBox(pumpHousing, new GVector3(0.12f, 1.6f, 0.65f), new GVector3(-0.32f, 0, 0), darkOakMat);
        AddVoxelBox(pumpHousing, new GVector3(0.12f, 1.6f, 0.65f), new GVector3(0.32f, 0, 0), darkOakMat);

        _screwPumpRotor = new Node3D { Name = "ScrewHelix" };
        pumpHousing.AddChild(_screwPumpRotor);
        AddVoxelBox(_screwPumpRotor, new GVector3(0.16f, 1.55f, 0.16f), GVector3.Zero, ironMat);
        for (int h = 0; h < 6; h++)
        {
            float y = -0.6f + h * 0.24f;
            var vane = new Node3D { Position = new GVector3(0, y, 0), Rotation = new GVector3(0, h * 0.8f, 0) };
            _screwPumpRotor.AddChild(vane);
            AddVoxelBox(vane, new GVector3(0.52f, 0.08f, 0.22f), GVector3.Zero, _gearMaterial);
        }

        // 4b. Dwarven Magma Smelting Crucible & Ingot Rack fed by Screw Pump at (2.8, 0.4, -0.85)
        var basaltMat = new StandardMaterial3D { AlbedoColor = new GColor(0.20f, 0.21f, 0.24f), Roughness = 0.85f };
        var magmaMat = new StandardMaterial3D
        {
            AlbedoColor = new GColor(1.0f, 0.38f, 0.05f),
            EmissionEnabled = true,
            Emission = new GColor(1.0f, 0.32f, 0.02f),
            EmissionEnergyMultiplier = 3.2f
        };
        var goldIngotMat = new StandardMaterial3D
        {
            AlbedoColor = new GColor(0.98f, 0.82f, 0.22f),
            Metallic = 0.90f,
            Roughness = 0.18f,
            EmissionEnabled = true,
            Emission = new GColor(0.65f, 0.48f, 0.08f),
            EmissionEnergyMultiplier = 0.8f
        };

        var forgeNode = new Node3D { Name = "MagmaForgeCrucible", Position = new GVector3(2.75f, 0.35f, -0.95f) };
        AddChild(forgeNode);
        AddVoxelBox(forgeNode, new GVector3(1.25f, 0.65f, 1.25f), GVector3.Zero, basaltMat);
        AddVoxelBox(forgeNode, new GVector3(0.95f, 0.25f, 0.95f), new GVector3(0, 0.28f, 0), magmaMat);
        for (int ing = 0; ing < 3; ing++)
        {
            AddVoxelBox(forgeNode, new GVector3(0.32f, 0.14f, 0.18f), new GVector3(0.85f, -0.15f + ing * 0.15f, 0.0f), goldIngotMat);
        }

        // 5. 3D Floating Telemetry Label above Gear Assembly
        _telemetryLabel = new Label3D
        {
            Position = new GVector3(1.0f, 2.75f, 0.0f),
            PixelSize = 0.0085f,
            FontSize = 32,
            OutlineSize = 8,
            Modulate = new GColor(1.0f, 0.88f, 0.42f),
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            Text = "[DF POWER GRID & MINECART]"
        };
        AddChild(_telemetryLabel);
    }

    private void BuildVisualTrackCircuit()
    {
        var sleeperMat = new StandardMaterial3D { AlbedoColor = new GColor(0.38f, 0.25f, 0.14f), Roughness = 0.9f };
        var railMat = new StandardMaterial3D { AlbedoColor = new GColor(0.62f, 0.65f, 0.70f), Metallic = 0.85f, Roughness = 0.25f };
        var rollerMat = new StandardMaterial3D
        {
            AlbedoColor = new GColor(0.88f, 0.64f, 0.20f),
            Metallic = 0.85f,
            Roughness = 0.25f,
            EmissionEnabled = true,
            Emission = new GColor(0.45f, 0.28f, 0.05f),
            EmissionEnergyMultiplier = 0.6f
        };

        var trackParent = new Node3D { Name = "RailTrackCircuit" };
        AddChild(trackParent);

        for (int x = 0; x <= 6; x++)
        {
            for (int z = 0; z <= 6; z++)
            {
                DfTrackType t = _trackGrid[x, z];
                if (t == DfTrackType.None) continue;

                var seg = new Node3D { Position = new GVector3(x, 0.04f, z) };
                trackParent.AddChild(seg);

                bool isEastWest = (z == 0 || z == 6) && (x > 0 && x < 6);
                bool isCorner = (x == 0 || x == 6) && (z == 0 || z == 6);
                bool isPoweredRoller = t == DfTrackType.PoweredRollerEast || t == DfTrackType.PoweredRollerNorth;

                // Wooden crossties (sleepers)
                for (int s = -1; s <= 1; s++)
                {
                    GVector3 tieSize = isEastWest ? new GVector3(0.14f, 0.06f, 0.82f) : new GVector3(0.82f, 0.06f, 0.14f);
                    GVector3 tiePos = isEastWest ? new GVector3(s * 0.32f, 0.0f, 0.0f) : new GVector3(0.0f, 0.0f, s * 0.32f);
                    AddVoxelBox(seg, tieSize, tiePos, sleeperMat);
                }

                // Twin steel rails
                if (isEastWest || isCorner)
                {
                    AddVoxelBox(seg, new GVector3(1.0f, 0.08f, 0.08f), new GVector3(0, 0.06f, -0.28f), railMat);
                    AddVoxelBox(seg, new GVector3(1.0f, 0.08f, 0.08f), new GVector3(0, 0.06f, 0.28f), railMat);
                }
                if (!isEastWest || isCorner)
                {
                    AddVoxelBox(seg, new GVector3(0.08f, 0.08f, 1.0f), new GVector3(-0.28f, 0.06f, 0), railMat);
                    AddVoxelBox(seg, new GVector3(0.08f, 0.08f, 1.0f), new GVector3(0.28f, 0.06f, 0), railMat);
                }

                if (isPoweredRoller)
                {
                    AddVoxelBox(seg, new GVector3(0.42f, 0.09f, 0.42f), new GVector3(0, 0.05f, 0), rollerMat);
                }
            }
        }
    }

    private void BuildVisualMinecart()
    {
        var ironTubMat = new StandardMaterial3D { AlbedoColor = new GColor(0.30f, 0.33f, 0.38f), Metallic = 0.80f, Roughness = 0.35f };
        var trimMat = new StandardMaterial3D { AlbedoColor = new GColor(0.52f, 0.56f, 0.62f), Metallic = 0.90f, Roughness = 0.25f };
        var goldPayloadMat = new StandardMaterial3D
        {
            AlbedoColor = new GColor(0.95f, 0.78f, 0.20f),
            Metallic = 0.85f,
            Roughness = 0.20f,
            EmissionEnabled = true,
            Emission = new GColor(0.85f, 0.55f, 0.10f),
            EmissionEnergyMultiplier = 0.75f
        };

        _minecartRoot = new Node3D { Name = "DfMinecart3D", Position = new GVector3(1.0f, 0.25f, 0.0f) };
        AddChild(_minecartRoot);

        // Cart chassis & discrete micro-voxel walls (hollow tub with gold ore boulders inside)
        AddVoxelBox(_minecartRoot, new GVector3(0.76f, 0.10f, 0.88f), new GVector3(0, 0.15f, 0), ironTubMat); // Floor
        AddVoxelBox(_minecartRoot, new GVector3(0.08f, 0.48f, 0.88f), new GVector3(-0.34f, 0.40f, 0), ironTubMat); // Left wall
        AddVoxelBox(_minecartRoot, new GVector3(0.08f, 0.48f, 0.88f), new GVector3(0.34f, 0.40f, 0), ironTubMat); // Right wall
        AddVoxelBox(_minecartRoot, new GVector3(0.76f, 0.48f, 0.08f), new GVector3(0, 0.40f, -0.40f), ironTubMat); // Rear wall
        AddVoxelBox(_minecartRoot, new GVector3(0.76f, 0.48f, 0.08f), new GVector3(0, 0.40f, 0.40f), ironTubMat); // Front wall
        AddVoxelBox(_minecartRoot, new GVector3(0.82f, 0.06f, 0.94f), new GVector3(0, 0.64f, 0), trimMat); // Reinforced lip

        // Discrete micro-voxel Gold/Magma Ore payload chunks inside the tub
        AddVoxelBox(_minecartRoot, new GVector3(0.56f, 0.28f, 0.66f), new GVector3(0, 0.36f, 0), goldPayloadMat);
        AddVoxelBox(_minecartRoot, new GVector3(0.32f, 0.18f, 0.38f), new GVector3(-0.08f, 0.52f, 0.06f), goldPayloadMat);
        AddVoxelBox(_minecartRoot, new GVector3(0.28f, 0.16f, 0.28f), new GVector3(0.12f, 0.50f, -0.12f), goldPayloadMat);

        // 4 Rotating Flanged Wheels
        GVector3[] wheelOffsets =
        {
            new(-0.38f, 0.08f, -0.28f),
            new( 0.38f, 0.08f, -0.28f),
            new(-0.38f, 0.08f,  0.28f),
            new( 0.38f, 0.08f,  0.28f)
        };

        for (int i = 0; i < 4; i++)
        {
            var wNode = new Node3D { Position = wheelOffsets[i] };
            _minecartRoot.AddChild(wNode);
            AddVoxelBox(wNode, new GVector3(0.08f, 0.24f, 0.24f), GVector3.Zero, trimMat);
            AddVoxelBox(wNode, new GVector3(0.10f, 0.10f, 0.28f), GVector3.Zero, ironTubMat);
            _cartWheels[i] = wNode;
        }
    }

    private static void AddVoxelBox(Node3D parent, GVector3 size, GVector3 localPos, Material material)
    {
        var inst = new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = size },
            Position = localPos,
            MaterialOverride = material
        };
        parent.AddChild(inst);
    }
}
