using System;
using System.Numerics;
using System.Runtime.InteropServices;

namespace Chimera.Staging.VerticalShaftNavigation;

/// <summary>
/// Physical transit modalities available in vertical subterranean shafts.
/// </summary>
public enum VerticalShaftModality : byte
{
    None = 0,
    Ladder = 1,
    SpiralStaircase = 2,
    GravityChuteWaterBrake = 3,
    MechanicalHoist = 4,
    FreeClimbRope = 5
}

/// <summary>
/// Fluid or atmospheric medium occupying the vertical shaft aperture.
/// </summary>
public enum ShaftAtmosphereState : byte
{
    ClearAir = 0,
    FloodedWater = 1,
    MagmaSubmerged = 2,
    ToxicSporeGas = 3
}

/// <summary>
/// Direction of transit requested by the entity or colony pathfinder.
/// </summary>
public enum VerticalTransitDirection : byte
{
    Ascending = 0,
    Descending = 1
}

/// <summary>
/// Unmanaged blittable descriptor of a multi-level vertical shaft aperture.
/// Pack = 4, exactly 32 bytes for zero-allocation cache-line residency.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct VerticalShaftDescriptor
{
    public int ShaftId;
    public int BottomVoxelY;
    public int TopVoxelY;
    public short CenterVoxelX;
    public short CenterVoxelZ;
    public byte CrossSectionWidth;    // 1x1, 2x2, 3x3 voxels
    public byte WaterCushionDepthMeters; // Depth of water pool at base of gravity chute
    public VerticalShaftModality Modality;
    public ShaftAtmosphereState Atmosphere;
    public float HoistSpeedMetersPerSec; // Configurable for mechanical lifts
    public float StructuralWearPercent; // 0.0 -> 1.0 (rotten rungs, cracked steps)

    public readonly int HeightVoxels => Math.Max(0, TopVoxelY - BottomVoxelY);

    public static VerticalShaftDescriptor Create(
        int shaftId,
        int bottomY,
        int topY,
        short centerX,
        short centerZ,
        byte width,
        VerticalShaftModality modality,
        ShaftAtmosphereState atmosphere = ShaftAtmosphereState.ClearAir,
        byte waterCushionDepth = 0,
        float hoistSpeed = 3.5f)
    {
        return new VerticalShaftDescriptor
        {
            ShaftId = shaftId,
            BottomVoxelY = bottomY,
            TopVoxelY = topY,
            CenterVoxelX = centerX,
            CenterVoxelZ = centerZ,
            CrossSectionWidth = width,
            WaterCushionDepthMeters = waterCushionDepth,
            Modality = modality,
            Atmosphere = atmosphere,
            HoistSpeedMetersPerSec = hoistSpeed,
            StructuralWearPercent = 0.0f
        };
    }
}

/// <summary>
/// Unmanaged evaluation output of traversing a vertical shaft.
/// Pack = 4, exactly 24 bytes.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct VerticalTransitResult
{
    public float DurationSeconds;
    public float EnergyCostJoules;
    public float TerminalVelocityMps;
    public float ImpactForceNewtons;
    public byte IsTraversable; // 1 = true, 0 = false
    public byte CausesBluntInjury; // 1 = true (insufficient water cushion or freefall crash)
    public byte RequiresBreathHolding; // 1 = true (flooded shaft)
    public byte Padding;

    public readonly bool Traversable => IsTraversable != 0;
    public readonly bool HasInjuryRisk => CausesBluntInjury != 0;
    public readonly bool NeedsBreath => RequiresBreathHolding != 0;
}
