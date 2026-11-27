using System;
using System.Numerics;
using System.Runtime.InteropServices;
using Chimera.Core.Macro.Materials;

namespace Chimera.Core.Macro.Minecarts;

/// <summary>
/// Physical direction and gradient topology of a laid minecart rail section.
/// </summary>
public enum TrackDirection : byte
{
    NorthSouth = 0,
    EastWest = 1,
    CurveNorthEast = 2,
    CurveNorthWest = 3,
    CurveSouthEast = 4,
    CurveSouthWest = 5,
    SlopeNorthUp = 6,
    SlopeSouthUp = 7,
    SlopeEastUp = 8,
    SlopeWestUp = 9,
    BumperBuffer = 10
}

/// <summary>
/// Unmanaged 3D rail track piece for high-speed subterranean transport and cargo logistics.
/// Blittable struct with 0-byte GC allocation.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct RailTrackPiece
{
    public int X;
    public int Y;
    public int Z;
    public TrackDirection Direction;
    public byte IsPoweredRoller; // 1 = powered roller, 0 = regular rail
    public float RollerSpeedLimit; // Max speed roller can propel cart to (m/s)
    public float RollerAcceleration; // m/s^2 impulse
    public float FrictionCoefficient; // Rolling friction (e.g. 0.002 for steel-on-steel)

    public static RailTrackPiece CreateStandard(int x, int y, int z, TrackDirection dir)
    {
        return new RailTrackPiece
        {
            X = x,
            Y = y,
            Z = z,
            Direction = dir,
            IsPoweredRoller = 0,
            RollerSpeedLimit = 0f,
            RollerAcceleration = 0f,
            FrictionCoefficient = 0.002f
        };
    }

    public static RailTrackPiece CreateRoller(int x, int y, int z, TrackDirection dir, float maxSpeed = 12.0f, float accel = 6.0f)
    {
        return new RailTrackPiece
        {
            X = x,
            Y = y,
            Z = z,
            Direction = dir,
            IsPoweredRoller = 1,
            RollerSpeedLimit = maxSpeed,
            RollerAcceleration = accel,
            FrictionCoefficient = 0.001f
        };
    }
}

/// <summary>
/// Unmanaged 60Hz kinetic state of a physical minecart riding rails or flying ballistically.
/// Blittable struct with 0-byte GC allocation.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct MinecartState
{
    public ulong CartId;
    public Vector3 Position;
    public Vector3 Velocity;
    public float YawRad;
    public float PitchRad;
    public float BaseMassKg; // Empty cart mass (e.g., 150 kg iron cart)
    public float CargoMassKg; // Stone/ore cargo mass (up to 2000 kg)
    public MaterialId CargoMaterial;
    public ushort CargoVoxelCount;
    public byte IsOnRail; // 1 = tracking on rail, 0 = derailed / ballistic
    public byte IsBraked; // 1 = mechanical brake engaged
    public float DerailmentRisk; // 0.0 to 1.0 (approaching centrifugal flange limit)

    public readonly float TotalMassKg => BaseMassKg + CargoMassKg;
    public readonly float KineticEnergyJ => 0.5f * TotalMassKg * Velocity.LengthSquared();
    public readonly float Speed => Velocity.Length();
}
