using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Chimera.Core.Macro.Minecarts;

/// <summary>
/// Directional routing setting for a mechanical track switch / turnout point.
/// </summary>
public enum TrackSwitchDirection : byte
{
    Straight = 0,           // Route straight along the mainline axis
    TurnoutDivergent = 1    // Divert along the siding / curved turnout branch
}

/// <summary>
/// Friction brake shoe retarding mode for mechanical minecart arrestor rails.
/// </summary>
public enum BrakeRailKind : byte
{
    FreeRolling = 0,        // Minimal iron-on-steel rolling friction (mu = 0.005)
    FrictionBrakeLight = 1, // Mild spring-loaded retarding brake (mu = 0.25)
    FrictionBrakeHeavy = 2, // Heavy cast-iron clasp brake (mu = 0.85)
    EmergencyArrestor = 3   // High-friction arrestor shoe / sand trough (mu = 2.50)
}

/// <summary>
/// Unmanaged 28-byte blittable state of a subterranean minecart track switch and kinetic brake rail.
/// Zero heap allocations, Pack = 4.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct MinecartTrackSwitchState : IEquatable<MinecartTrackSwitchState>
{
    public int VoxelX;                                  // 4 bytes: World voxel X
    public int VoxelY;                                  // 4 bytes: World voxel Y
    public int VoxelZ;                                  // 4 bytes: World voxel Z
    public TrackSwitchDirection CurrentDirection;       // 1 byte: Current routing alignment
    public byte IsMechanicallyLinked;                   // 1 byte: 1 if linked to Dwarven mechanical lever
    public ushort LinkedDeviceId;                       // 2 bytes: Device ID in mechanical network
    public BrakeRailKind ActiveBraking;                 // 1 byte: Brake retardation intensity
    public byte Reserved1;                              // 1 byte: Alignment padding
    public ushort Reserved2;                            // 2 bytes: Alignment padding
    public float KineticEnergyDissipatedJoules;         // 4 bytes: Total mechanical energy converted to heat
    public float BrakeShoeTemperatureK;                 // 4 bytes: Brake shoe temperature in Kelvin

    public bool Equals(MinecartTrackSwitchState other) =>
        VoxelX == other.VoxelX &&
        VoxelY == other.VoxelY &&
        VoxelZ == other.VoxelZ &&
        CurrentDirection == other.CurrentDirection &&
        ActiveBraking == other.ActiveBraking;

    public override bool Equals(object? obj) => obj is MinecartTrackSwitchState other && Equals(other);
    public override int GetHashCode() => HashCode.Combine(VoxelX, VoxelY, VoxelZ, (byte)CurrentDirection);
    public static bool operator ==(MinecartTrackSwitchState left, MinecartTrackSwitchState right) => left.Equals(right);
    public static bool operator !=(MinecartTrackSwitchState left, MinecartTrackSwitchState right) => !left.Equals(right);
}

/// <summary>
/// Pure C# discrete 60Hz kinematics and mechanical routing engine for Subterranean Minecart Switches and Kinetic Brakes.
/// Evaluates turnout track diversion, momentum conservation, and frictional kinetic dissipation with zero GC allocations.
/// </summary>
public static class MinecartTrackSwitchingEngine
{
    public const float StandardGravity = 9.81f;
    public const float CastIronBrakeHeatCapacity = 450.0f; // J/(kg*K)
    public const float BrakeShoeMassKg = 12.0f;           // Mass of mechanical brake shoe

    /// <summary>
    /// Instantiates a default track switch and brake rail at the specified voxel coordinate.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static MinecartTrackSwitchState CreateSwitch(
        int x, int y, int z,
        TrackSwitchDirection direction = TrackSwitchDirection.Straight,
        BrakeRailKind braking = BrakeRailKind.FreeRolling,
        ushort linkedDeviceId = 0)
    {
        return new MinecartTrackSwitchState
        {
            VoxelX = x,
            VoxelY = y,
            VoxelZ = z,
            CurrentDirection = direction,
            IsMechanicallyLinked = linkedDeviceId > 0 ? (byte)1 : (byte)0,
            LinkedDeviceId = linkedDeviceId,
            ActiveBraking = braking,
            Reserved1 = 0,
            Reserved2 = 0,
            KineticEnergyDissipatedJoules = 0.0f,
            BrakeShoeTemperatureK = 293.15f
        };
    }

    /// <summary>
    /// Toggles the mechanical switch turnout direction (Straight &lt;-&gt; TurnoutDivergent).
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void ToggleSwitch(ref MinecartTrackSwitchState trackSwitch)
    {
        trackSwitch.CurrentDirection = trackSwitch.CurrentDirection == TrackSwitchDirection.Straight
            ? TrackSwitchDirection.TurnoutDivergent
            : TrackSwitchDirection.Straight;
    }

    /// <summary>
    /// Routes the minecart's velocity vector through the track switch point.
    /// If divergent, redirects forward momentum into the siding tangent while conserving speed magnitude.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void RouteCartThroughSwitch(
        in MinecartTrackSwitchState trackSwitch,
        ref DfMinecart cart)
    {
        float speed = cart.Speed;
        if (speed < 0.001f) return;

        if (trackSwitch.CurrentDirection == TrackSwitchDirection.TurnoutDivergent)
        {
            // Divert: If moving along Z (North/South), divert into +X (East); if moving X, divert into +Z
            if (MathF.Abs(cart.Velocity.Z) > MathF.Abs(cart.Velocity.X))
            {
                float signZ = MathF.Sign(cart.Velocity.Z);
                cart.Velocity = new Vector3(speed * (signZ >= 0 ? 1.0f : -1.0f), 0.0f, 0.0f);
            }
            else
            {
                float signX = MathF.Sign(cart.Velocity.X);
                cart.Velocity = new Vector3(0.0f, 0.0f, speed * (signX >= 0 ? 1.0f : -1.0f));
            }
        }
    }

    /// <summary>
    /// Applies friction brake shoe retardation, reducing minecart speed and converting kinetic energy into heat.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float ApplyBrakeRailRetardation(
        ref MinecartTrackSwitchState trackSwitch,
        ref DfMinecart cart,
        float dt = 1.0f / 60.0f)
    {
        float speed = cart.Speed;
        if (speed < 0.001f || trackSwitch.ActiveBraking == BrakeRailKind.FreeRolling)
        {
            return 0.0f;
        }

        float frictionCoeff = trackSwitch.ActiveBraking switch
        {
            BrakeRailKind.FrictionBrakeLight => 0.25f,
            BrakeRailKind.FrictionBrakeHeavy => 0.85f,
            BrakeRailKind.EmergencyArrestor => 2.50f,
            _ => 0.005f
        };

        float initialKineticEnergy = 0.5f * cart.TotalMassKg * speed * speed;
        float deceleration = frictionCoeff * StandardGravity;
        float speedLoss = deceleration * dt;
        float newSpeed = MathF.Max(0.0f, speed - speedLoss);

        cart.Velocity = speed > 0.0001f
            ? (cart.Velocity / speed) * newSpeed
            : Vector3.Zero;

        float finalKineticEnergy = 0.5f * cart.TotalMassKg * newSpeed * newSpeed;
        float energyDissipated = MathF.Max(0.0f, initialKineticEnergy - finalKineticEnergy);

        trackSwitch.KineticEnergyDissipatedJoules += energyDissipated;

        // Thermal heating: deltaT = Q / (m * c)
        float deltaTempK = energyDissipated / (BrakeShoeMassKg * CastIronBrakeHeatCapacity);
        trackSwitch.BrakeShoeTemperatureK += deltaTempK;

        return energyDissipated;
    }
}
