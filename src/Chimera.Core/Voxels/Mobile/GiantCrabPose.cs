using System;
using System.Numerics;
using System.Runtime.CompilerServices;

namespace Chimera.Core.Voxels.Mobile;

/// <summary>Fixed inline buffer of leg points (no heap object), capacity <see cref="GiantCrabWalker.MaxLegs"/>.</summary>
[InlineArray(GiantCrabWalker.MaxLegs)]
public struct CrabLegPointBuffer
{
    private Vector3 _element0;
}

/// <summary>
/// A copy of the state of one giant crab that the simulation worker publishes and the main thread reads
/// (with <c>PublishedValue&lt;GiantCrabPose&gt;</c>). A plain value type: no reference to the live engines.
/// </summary>
public struct GiantCrabPose
{
    public ulong Tick;
    public Vector3 DeckPosition;
    public Quaternion DeckOrientation;
    public Vector3 BodyCenter;
    public int LegCount;
    public int PlantedFootCount;
    public float MeanTraction01;
    public CrabLegPointBuffer Hips;
    public CrabLegPointBuffer Feet;
    /// <summary>Bit i is set when foot i is planted.</summary>
    public int PlantedMask;
    public float Speed;
    public float ActualSpeedMs;
    public float StrideLength;
    public float LegLength;
    public float GaitPhase01;
    public float DeckTiltRadians;
    public float MassKg;
    public int DeckEditVersion;
    public float Need;
    public bool IsResting;
    public bool Arrived;
    public bool Blocked;
    public CrabBlockReason BlockReason;
    public int WaypointsSkipped;
    public int CurrentWaypoint;
    public int WaypointsReached;

    public readonly bool IsPlanted(int leg) => (PlantedMask & (1 << leg)) != 0;

    /// <summary>Copies the state of <paramref name="nomad"/> and its crab. Zero heap allocation.</summary>
    public static GiantCrabPose Capture(NomadRouteFollower nomad, ulong tick)
    {
        ArgumentNullException.ThrowIfNull(nomad);
        GiantCrabWalker crab = nomad.Crab;
        MobileVoxelPlatform deck = crab.Deck;
        var pose = new GiantCrabPose
        {
            Tick = tick,
            DeckPosition = deck.Position,
            DeckOrientation = deck.Orientation,
            BodyCenter = crab.BodyCenter,
            LegCount = crab.LegCount,
            PlantedFootCount = crab.PlantedFootCount,
            MeanTraction01 = crab.MeanTraction01,
            Speed = crab.Arrived || (!crab.HasGoal && !crab.IsDirectSteering) ? 0f : crab.Speed,
            ActualSpeedMs = crab.Velocity.Length(),
            StrideLength = crab.StrideLength,
            LegLength = crab.LegLength,
            GaitPhase01 = crab.GaitPhase01,
            DeckTiltRadians = crab.DeckTiltRadians,
            MassKg = deck.MassKg,
            DeckEditVersion = deck.EditVersion,
            Need = nomad.Need,
            IsResting = nomad.IsResting,
            Arrived = crab.Arrived,
            Blocked = crab.Blocked,
            BlockReason = crab.LastBlockReason,
            WaypointsSkipped = nomad.WaypointsSkipped,
            CurrentWaypoint = nomad.CurrentWaypoint,
            WaypointsReached = nomad.WaypointsReached,
        };
        ReadOnlySpan<Vector3> feet = crab.Feet;
        for (int i = 0; i < crab.LegCount; i++)
        {
            pose.Feet[i] = feet[i];
            pose.Hips[i] = crab.HipWorld(i);
            if (crab.IsPlanted(i)) pose.PlantedMask |= 1 << i;
        }
        return pose;
    }
}
