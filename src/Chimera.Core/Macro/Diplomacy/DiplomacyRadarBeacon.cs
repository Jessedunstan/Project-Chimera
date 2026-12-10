using System;
using System.Runtime.InteropServices;
using Chimera.Core.Macro.History;

namespace Chimera.Core.Macro.Diplomacy;

public enum RadarBeaconKind : byte
{
    CivilizationCapital = 0,
    FrontierBattlefield = 1,
    NecromancerSpire = 2,
    RaidWarpathWaypoint = 3,
    /// <summary>The capital of a realm that fell before play (from the history era summaries).</summary>
    RuinSite = 4
}

[StructLayout(LayoutKind.Sequential, Pack = 4)]
public readonly struct DiplomacyRadarBeacon
{
    public readonly RadarBeaconKind Kind;
    public readonly byte CivId;
    public readonly ushort Flags;
    public readonly int WorldX;
    public readonly int WorldY;
    public readonly int WorldZ;
    public readonly FixedString64 Label;

    public DiplomacyRadarBeacon(
        RadarBeaconKind kind,
        byte civId,
        int worldX, int worldY, int worldZ,
        FixedString64 label,
        ushort flags = 0)
    {
        Kind = kind;
        CivId = civId;
        WorldX = worldX;
        WorldY = worldY;
        WorldZ = worldZ;
        Label = label;
        Flags = flags;
    }
}

[StructLayout(LayoutKind.Sequential, Pack = 4)]
public readonly struct RadarProjectedBlip
{
    public readonly RadarBeaconKind Kind;
    public readonly byte CivId;
    public readonly bool IsPerimeter;     // True if landmark is beyond radar radius and pinned to perimeter ring
    public readonly float NormalizedX;    // [-1.0 .. 1.0] relative to radar center (Right = +X / East)
    public readonly float NormalizedY;    // [-1.0 .. 1.0] relative to radar center (Top = -Z / North)
    public readonly float DistanceMeters;
    public readonly float BearingRad;     // Bearing angle from North (0 = North, PI/2 = East)
    public readonly FixedString64 Label;

    public RadarProjectedBlip(
        RadarBeaconKind kind,
        byte civId,
        bool isPerimeter,
        float normX,
        float normY,
        float distMeters,
        float bearingRad,
        FixedString64 label)
    {
        Kind = kind;
        CivId = civId;
        IsPerimeter = isPerimeter;
        NormalizedX = normX;
        NormalizedY = normY;
        DistanceMeters = distMeters;
        BearingRad = bearingRad;
        Label = label;
    }
}
