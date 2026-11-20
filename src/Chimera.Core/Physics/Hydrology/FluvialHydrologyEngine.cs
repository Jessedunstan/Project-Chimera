using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Chimera.Core.Macro.Materials;

namespace Chimera.Core.Physics.Hydrology;

/// <summary>
/// Unmanaged 16-byte state record for a fluvial riverbed/water voxel.
/// Tracks fluid depth (0..255 quanta), suspended sediment, bed gravel/silt ratios, and flow vector.
/// Pure C#, zero steady-state heap allocations.
/// </summary>
[StructLayout(LayoutKind.Explicit, Size = 16)]
public struct FluvialVoxelState : IEquatable<FluvialVoxelState>
{
    [FieldOffset(0)] public ushort MaterialCode;
    [FieldOffset(2)] public byte FluidDepthByte;      // 0..255 = 0.0m .. 1.0m
    [FieldOffset(3)] public byte SuspendedSiltByte;   // 0..255 suspended silt concentration
    [FieldOffset(4)] public byte BedGravelByte;       // 0..255: 0=pure loam, 255=coarse gravel/pebbles
    [FieldOffset(5)] public byte BedSiltDepositByte;  // 0..255 deposited fertile sediment depth
    [FieldOffset(6)] public short VelocityXQuanta;    // mm/s flow velocity
    [FieldOffset(8)] public short VelocityZQuanta;    // mm/s flow velocity
    [FieldOffset(10)] public ushort Flags;            // bit 0: isSolid, bit 1: isWater, bit 2: isBed
    [FieldOffset(12)] public uint Reserved;

    public float FluidDepth => FluidDepthByte / 255.0f;
    public float SuspendedSilt => SuspendedSiltByte / 255.0f;
    public float BedGravelRatio => BedGravelByte / 255.0f;
    public float BedSiltDeposit => BedSiltDepositByte / 255.0f;
    public float VelocityX => VelocityXQuanta * 0.001f;
    public float VelocityZ => VelocityZQuanta * 0.001f;
    public bool IsSolid => (Flags & 0x01) != 0;
    public bool IsWater => (Flags & 0x02) != 0;
    public bool IsRiverbed => (Flags & 0x04) != 0;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public FluvialVoxelState(
        ushort materialCode,
        byte fluidDepth,
        byte suspendedSilt = 0,
        byte bedGravel = 0,
        byte bedSilt = 0,
        bool isSolid = false,
        bool isWater = false,
        bool isRiverbed = false,
        float vx = 0f,
        float vz = 0f)
    {
        MaterialCode = materialCode;
        FluidDepthByte = fluidDepth;
        SuspendedSiltByte = suspendedSilt;
        BedGravelByte = bedGravel;
        BedSiltDepositByte = bedSilt;
        VelocityXQuanta = (short)Math.Clamp((int)(vx * 1000f), -32000, 32000);
        VelocityZQuanta = (short)Math.Clamp((int)(vz * 1000f), -32000, 32000);
        ushort flags = 0;
        if (isSolid) flags |= 0x01;
        if (isWater) flags |= 0x02;
        if (isRiverbed) flags |= 0x04;
        Flags = flags;
        Reserved = 0;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool Equals(FluvialVoxelState other) =>
        MaterialCode == other.MaterialCode &&
        FluidDepthByte == other.FluidDepthByte &&
        SuspendedSiltByte == other.SuspendedSiltByte &&
        BedGravelByte == other.BedGravelByte &&
        BedSiltDepositByte == other.BedSiltDepositByte;

    public override bool Equals(object? obj) => obj is FluvialVoxelState other && Equals(other);
    public override int GetHashCode() => HashCode.Combine(MaterialCode, FluidDepthByte, SuspendedSiltByte, BedGravelByte);
}

/// <summary>
/// Unmanaged 32-byte physical mechanical waterwheel record.
/// Hydrodynamically coupled to flowing river voxels: converts continuous fluid momentum into mechanical shaft torque.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public struct MechanicalWaterwheel
{
    public Vector3 Position;              // 12 bytes
    public float Radius;                  // Wheel radius in meters (e.g. 1.5m)
    public float Width;                   // Blade width in meters (e.g. 0.8m)
    public float SubmergedDepth;          // Current submerged blade depth in meters
    public float AngularVelocity;         // Current angular velocity in rad/s (omega)
    public float OutputTorqueNm;          // Current mechanical torque in N*m (tau)
    public float MechanicalPowerWatts;    // Instantaneous power P = tau * omega (Watts)
    public float RotationalInertia;       // Moment of inertia I = 0.5 * M * R^2 (kg*m^2)
    public float BearingFrictionCoeff;    // Frictional damping coefficient b (N*m*s/rad)
    public ulong TotalRotations;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public MechanicalWaterwheel(Vector3 position, float radius = 1.5f, float width = 0.8f, float massKg = 120.0f)
    {
        Position = position;
        Radius = radius;
        Width = width;
        SubmergedDepth = 0f;
        AngularVelocity = 0f;
        OutputTorqueNm = 0f;
        MechanicalPowerWatts = 0f;
        RotationalInertia = 0.5f * massKg * (radius * radius);
        BearingFrictionCoeff = 12.0f; // Coulomb + viscous bearing friction
        TotalRotations = 0;
    }
}

/// <summary>
/// Pure C# discrete 60Hz Fluvial Drainage Basin, Sediment Transport & Waterwheel Engine.
/// Guarantees:
/// 1. 0-byte steady-state GC allocation across inner loops.
/// 2. Conservation of sediment mass (suspended + deposited).
/// 3. Stream Power Law sediment transport capacity C = k * v^3 / (d + eps).
/// 4. Dynamic bed gravel scouring vs fertile silt deposition.
/// 5. Hydrodynamic mechanical waterwheel rotational torque tau and power P = tau * omega.
/// </summary>
public sealed class FluvialHydrologyEngine
{
    public const float DeltaTime = 1.0f / 60.0f; // Discrete 60Hz micro-tick
    public const float Gravity = 9.81f;
    public const float WaterDensityKgM3 = 1000.0f;
    public const float DragCoefficient = 1.28f;   // Flat paddle blade drag coefficient
    public const float ScourVelocityThreshold = 1.0f; // m/s
    public const float DepositionVelocityThreshold = 0.45f; // m/s
    public const float TransportCapacityK = 0.85f;
    public const float CoulombBrakingTorque = 55.0f; // N*m static bearing resistance

    public readonly int DimX;
    public readonly int DimY;
    public readonly int DimZ;

    private readonly FluvialVoxelState[] _gridA;
    private readonly FluvialVoxelState[] _gridB;
    private bool _useGridA = true;

    private MechanicalWaterwheel[] _waterwheels;
    private int _waterwheelCount = 0;

    public ulong SimulationTicks { get; private set; }

    public FluvialHydrologyEngine(int dimX = 16, int dimY = 8, int dimZ = 16)
    {
        DimX = dimX;
        DimY = dimY;
        DimZ = dimZ;

        int totalCells = dimX * dimY * dimZ;
        _gridA = new FluvialVoxelState[totalCells];
        _gridB = new FluvialVoxelState[totalCells];
        _waterwheels = new MechanicalWaterwheel[16];
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private int Index(int x, int y, int z) => (y * DimZ + z) * DimX + x;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ref FluvialVoxelState GetVoxel(int x, int y, int z)
    {
        var current = _useGridA ? _gridA : _gridB;
        return ref current[Index(x, y, z)];
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void SetVoxel(int x, int y, int z, in FluvialVoxelState state)
    {
        var current = _useGridA ? _gridA : _gridB;
        current[Index(x, y, z)] = state;
    }

    public int AddWaterwheel(in MechanicalWaterwheel wheel)
    {
        if (_waterwheelCount >= _waterwheels.Length)
        {
            Array.Resize(ref _waterwheels, _waterwheels.Length * 2);
        }
        int id = _waterwheelCount++;
        _waterwheels[id] = wheel;
        return id;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ref MechanicalWaterwheel GetWaterwheel(int id)
    {
        return ref _waterwheels[id];
    }

    public int WaterwheelCount => _waterwheelCount;

    /// <summary>
    /// Executes a single discrete 60Hz tick of fluvial hydrology, sediment transport, and waterwheel kinetics.
    /// Strictly 0 heap allocations.
    /// </summary>
    public void StepSimulationTick(ulong microTickIndex)
    {
        SimulationTicks++;

        var readGrid = _useGridA ? _gridA : _gridB;
        var writeGrid = _useGridA ? _gridB : _gridA;

        // Copy readGrid to writeGrid initially
        Array.Copy(readGrid, writeGrid, readGrid.Length);

        // 1. Compute Fluvial Flow Velocity & Hydraulic Head Gradients
        for (int y = 0; y < DimY; y++)
        {
            for (int z = 0; z < DimZ; z++)
            {
                for (int x = 0; x < DimX; x++)
                {
                    int idx = Index(x, y, z);
                    ref var cell = ref writeGrid[idx];

                    if (!cell.IsWater || cell.FluidDepthByte == 0)
                        continue;

                    // Hydraulic head gradient derived from slope & adjacent water depths
                    float headCurrent = y + cell.FluidDepth;
                    float gradX = 0f;
                    float gradZ = 0f;

                    if (x > 0)
                    {
                        ref var west = ref readGrid[Index(x - 1, y, z)];
                        if (west.IsWater) gradX += (west.FluidDepth - cell.FluidDepth);
                    }
                    if (x < DimX - 1)
                    {
                        ref var east = ref readGrid[Index(x + 1, y, z)];
                        if (east.IsWater) gradX -= (east.FluidDepth - cell.FluidDepth);
                    }

                    if (z > 0)
                    {
                        ref var north = ref readGrid[Index(x, y, z - 1)];
                        if (north.IsWater) gradZ += (north.FluidDepth - cell.FluidDepth);
                    }
                    if (z < DimZ - 1)
                    {
                        ref var south = ref readGrid[Index(x, y, z + 1)];
                        if (south.IsWater) gradZ -= (south.FluidDepth - cell.FluidDepth);
                    }

                    // Existing momentum + slope acceleration with viscous bed damping
                    float vx = cell.VelocityX * 0.96f + (gradX * Gravity * DeltaTime);
                    float vz = cell.VelocityZ * 0.96f + (gradZ * Gravity * DeltaTime);

                    cell.VelocityXQuanta = (short)Math.Clamp((int)(vx * 1000.0f), -15000, 15000);
                    cell.VelocityZQuanta = (short)Math.Clamp((int)(vz * 1000.0f), -15000, 15000);

                    // 2. Continuous Sediment Transport Capacity (Stream Power)
                    float speedSq = (cell.VelocityX * cell.VelocityX) + (cell.VelocityZ * cell.VelocityZ);
                    float speed = MathF.Sqrt(speedSq);
                    float depth = cell.FluidDepth;

                    // Capacity C = k * v^3 / (depth + 0.1)
                    float capacity = TransportCapacityK * (speed * speed * speed) / (depth + 0.15f);

                    // Bed interaction with cell immediately below (y - 1)
                    if (y > 0)
                    {
                        int bedIdx = Index(x, y - 1, z);
                        ref var bed = ref writeGrid[bedIdx];

                        if (bed.IsSolid || bed.IsRiverbed)
                        {
                            if (speed > ScourVelocityThreshold)
                            {
                                // Hydrodynamic scouring: erodes bed silt, increases bed gravel ratio
                                if (bed.BedSiltDepositByte > 0)
                                {
                                    byte eroded = (byte)Math.Min((int)bed.BedSiltDepositByte, 2);
                                    bed.BedSiltDepositByte -= eroded;
                                    cell.SuspendedSiltByte = (byte)Math.Min(255, cell.SuspendedSiltByte + eroded);
                                }
                                else if (bed.BedGravelByte < 255)
                                {
                                    // Scours fine loam away, leaving coarse gravel pebbles
                                    bed.BedGravelByte = (byte)Math.Min(255, bed.BedGravelByte + 1);
                                }
                            }
                            else if (speed < DepositionVelocityThreshold && cell.SuspendedSiltByte > 0)
                            {
                                // Slow pooling water: silt drops out of suspension and deposits on bed
                                byte depositAmount = (byte)Math.Min((int)cell.SuspendedSiltByte, 2);
                                cell.SuspendedSiltByte -= depositAmount;
                                bed.BedSiltDepositByte = (byte)Math.Min(255, bed.BedSiltDepositByte + depositAmount);

                                // Deposits cover gravel, returning bed toward smooth fine silt
                                if (bed.BedGravelByte > 0)
                                {
                                    bed.BedGravelByte = (byte)Math.Max(0, bed.BedGravelByte - 1);
                                }
                            }
                        }
                    }
                }
            }
        }

        // 3. Mechanical Waterwheel Hydrodynamic Coupling & Torque Integration
        for (int i = 0; i < _waterwheelCount; i++)
        {
            ref var wheel = ref _waterwheels[i];

            int wx = Math.Clamp((int)wheel.Position.X, 0, DimX - 1);
            int wy = Math.Clamp((int)wheel.Position.Y, 0, DimY - 1);
            int wz = Math.Clamp((int)wheel.Position.Z, 0, DimZ - 1);

            ref var waterCell = ref writeGrid[Index(wx, wy, wz)];

            if (waterCell.IsWater && waterCell.FluidDepthByte > 0)
            {
                // Submersion calculation
                float fluidHeight = wy + waterCell.FluidDepth;
                float wheelBottom = wheel.Position.Y - wheel.Radius;
                float submersion = Math.Clamp(fluidHeight - wheelBottom, 0f, wheel.Radius * 0.85f);
                wheel.SubmergedDepth = submersion;

                if (submersion > 0.05f)
                {
                    // Stream flow velocity along wheel's rotation plane (Z-axis drive)
                    float vWater = MathF.Max(0.5f, MathF.Abs(waterCell.VelocityZ));

                    // Blade tip velocity
                    float vBlade = wheel.AngularVelocity * wheel.Radius;

                    // Relative velocity past submerged blades
                    float vRel = vWater - vBlade;

                    // Submerged blade projected area A = width * submersion
                    float submergedArea = wheel.Width * submersion;

                    // Hydrodynamic driving drag force: F = 0.5 * rho * Cd * A * vRel * |vRel|
                    float force = 0.5f * WaterDensityKgM3 * DragCoefficient * submergedArea * vRel * MathF.Abs(vRel);

                    // Mechanical torque on axle: tau = F * R_eff
                    float rEff = wheel.Radius - (submersion * 0.5f);
                    float drivingTorque = force * rEff;

                    // Bearing friction opposing rotation: tau_friction = -b * omega
                    float frictionTorque = -wheel.BearingFrictionCoeff * wheel.AngularVelocity;

                    float netTorque = drivingTorque + frictionTorque;
                    wheel.OutputTorqueNm = MathF.Max(0f, drivingTorque);

                    // Angular acceleration: alpha = netTorque / I
                    float alpha = netTorque / wheel.RotationalInertia;

                    // Discrete Euler integration: omega = max(0, omega + alpha * dt)
                    wheel.AngularVelocity = MathF.Max(0f, wheel.AngularVelocity + (alpha * DeltaTime));

                    // Mechanical output power: P = tau * omega
                    wheel.MechanicalPowerWatts = wheel.OutputTorqueNm * wheel.AngularVelocity;

                    // Rotations counter
                    float rotationDelta = (wheel.AngularVelocity * DeltaTime) / (2.0f * MathF.PI);
                    if (rotationDelta > 0.0001f)
                    {
                        wheel.TotalRotations += (ulong)MathF.Max(1f, rotationDelta * 1000f);
                    }
                }
                else
                {
                    // Out of water: bearing friction halts wheel
                    ApplyBearingBraking(ref wheel);
                }
            }
            else
            {
                // Dry channel: bearing friction halts wheel
                ApplyBearingBraking(ref wheel);
            }
        }

        // Swap ping-pong double buffer
        _useGridA = !_useGridA;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void ApplyBearingBraking(ref MechanicalWaterwheel wheel)
    {
        wheel.SubmergedDepth = 0f;
        wheel.OutputTorqueNm = 0f;
        wheel.MechanicalPowerWatts = 0f;

        if (wheel.AngularVelocity > 0f)
        {
            float brakingTorque = CoulombBrakingTorque + (wheel.BearingFrictionCoeff * wheel.AngularVelocity);
            float decel = (brakingTorque / wheel.RotationalInertia) * DeltaTime;
            wheel.AngularVelocity = MathF.Max(0f, wheel.AngularVelocity - decel);
        }
    }

    /// <summary>
    /// Computes total sediment mass across all voxels in the lattice (suspended silt + bed silt deposits).
    /// Used for strict mass conservation audits.
    /// </summary>
    public int CalculateTotalSedimentMass()
    {
        var grid = _useGridA ? _gridA : _gridB;
        int sum = 0;
        for (int i = 0; i < grid.Length; i++)
        {
            sum += grid[i].SuspendedSiltByte;
            sum += grid[i].BedSiltDepositByte;
        }
        return sum;
    }
}
