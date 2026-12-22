using System;
using System.Numerics;
using Chimera.Core.MathEngine;

namespace Chimera.Core.Presentation.Foveation;

/// <summary>What the observer sees now: the inputs of the detail scorer. The caller fills it from the camera.</summary>
public struct ObserverView
{
    /// <summary>Eye position in world metres.</summary>
    public Vector3 Position;

    /// <summary>Gaze direction (the camera forward axis). The scorer normalizes it.</summary>
    public Vector3 GazeDirection;

    /// <summary>Observer travel velocity in metres per second.</summary>
    public Vector3 LinearVelocity;

    /// <summary>Gaze rotation speed in radians per second.</summary>
    public float AngularSpeedRadPerSec;

    /// <summary>Half angle of the view in degrees (centre to a corner of the screen). A target outside it gets level 2.</summary>
    public float ViewHalfAngleDeg;

    /// <summary>Screen pixels for each degree of view (viewport height divided by the vertical field of view).</summary>
    public float PixelsPerDegree;
}

/// <summary>One target of the scorer: a chunk or a brick, as a bounding sphere.</summary>
public struct DetailTarget
{
    /// <summary>Centre in world metres.</summary>
    public Vector3 Centre;

    /// <summary>Bounding sphere radius in metres.</summary>
    public float Radius;

    /// <summary>Edge length of one voxel of the target in metres.</summary>
    public float VoxelSize;
}

/// <summary>The result of the scorer for one target.</summary>
public struct DetailScore
{
    /// <summary>Angle in degrees from the gaze axis to the nearest edge of the target (0 when the target touches the axis).</summary>
    public float EccentricityDeg;

    /// <summary>Angular radius of the target in degrees, as the observer sees it.</summary>
    public float AngularRadiusDeg;

    /// <summary>Screen size in pixels of one voxel at the nearest edge of the target.</summary>
    public float PixelsPerVoxel;

    /// <summary>Order of work: a larger value is more important. Finite and not negative.</summary>
    public float Priority;

    /// <summary>Detail level: 0 = full QEF and micro-voxel detail, 1 = coarse, 2 = coarsest (the Level-2 4x4x4 collapse).</summary>
    public byte Level;
}

/// <summary>
/// Small per-observer state: the last gaze sample and the settle timer. Rotation and travel speeds come from
/// tick index differences (60 Hz), not from a float delta time.
/// </summary>
public struct ObserverMotionState
{
    public Vector3 LastGaze;
    public Vector3 LastPosition;
    public ulong LastTick;
    public bool HasSample;
    public float AngularSpeedRadPerSec;
    public float LinearSpeedMetersPerSec;
    public Vector3 LinearVelocity;
    public ulong LastFastTick;
    public bool HasFastMotion;

    /// <summary>
    /// Records a camera sample at a simulation tick and returns true when the gaze is settled.
    /// A sample at the same tick as the last sample does not change the speeds. A tick index that goes back resets the state.
    /// </summary>
    public bool Observe(Vector3 position, Vector3 gaze, ulong tick, in FoveationSettings settings)
    {
        if (HasSample && tick < LastTick)
        {
            // The tick index went back (a new session): start again.
            this = default;
        }

        if (HasSample && tick > LastTick)
        {
            AngularSpeedRadPerSec = ObserverDetailScorer.AngularSpeedRadPerSec(LastGaze, LastTick, gaze, tick);
            float seconds = (tick - LastTick) / ObserverDetailScorer.TicksPerSecond;
            LinearVelocity = (position - LastPosition) / seconds;
            LinearSpeedMetersPerSec = LinearVelocity.Length();
        }

        if (!HasSample || tick > LastTick)
        {
            LastGaze = gaze;
            LastPosition = position;
            LastTick = tick;
            HasSample = true;
        }

        if (AngularSpeedRadPerSec * ObserverDetailScorer.RadToDeg > settings.SaccadeSpeedDegPerSec
            || LinearSpeedMetersPerSec > settings.FastTravelSpeedMetersPerSec)
        {
            LastFastTick = tick;
            HasFastMotion = true;
        }

        return IsSettled(tick, in settings);
    }

    /// <summary>True when no fast motion happened in the last settle time.</summary>
    public readonly bool IsSettled(ulong tick, in FoveationSettings settings)
    {
        if (!HasFastMotion)
        {
            return true;
        }

        ulong settleTicks = (ulong)MathF.Round(MathF.Max(0f, settings.SettleTimeSeconds) * ObserverDetailScorer.TicksPerSecond);
        return tick >= LastFastTick && tick - LastFastTick >= settleTicks;
    }
}

/// <summary>
/// Observer-driven mesh detail ("Quantum Observer Perception"). Scores a target from the gaze cone, a human acuity curve,
/// the gaze motion and the screen size of a voxel. It reads its inputs only and writes only presentation buffers,
/// so the simulation voxels stay the same. Zero heap allocation.
/// </summary>
public static class ObserverDetailScorer
{
    /// <summary>The fixed simulation tick rate (60 Hz).</summary>
    public const float TicksPerSecond = 1.0f / FixedTimeStep.MicroTickDeltaTime;

    /// <summary>Degrees in one radian (math constant).</summary>
    public const float RadToDeg = 180.0f / MathF.PI;

    /// <summary>Marks a target that has no last level (the first selection).</summary>
    public const byte NoLastLevel = byte.MaxValue;

    /// <summary>The coarsest level (the Level-2 4x4x4 QEF collapse of the mesher).</summary>
    public const byte CoarsestLevel = 2;

    /// <summary>Gaze rotation speed in radians per second from two gaze samples and their tick indices. 0 when the ticks do not advance.</summary>
    public static float AngularSpeedRadPerSec(Vector3 previousGaze, ulong previousTick, Vector3 gaze, ulong tick)
    {
        if (tick <= previousTick)
        {
            return 0f;
        }

        float angle = AngleBetween(previousGaze, gaze);
        return angle * TicksPerSecond / (tick - previousTick);
    }

    /// <summary>Angle in radians between two vectors. Uses atan2 so it is finite for all inputs (0 for a zero vector).</summary>
    public static float AngleBetween(Vector3 a, Vector3 b)
    {
        float cross = Vector3.Cross(a, b).Length();
        float dot = Vector3.Dot(a, b);
        return MathF.Atan2(cross, dot);
    }

    /// <summary>Human acuity relative to the gaze axis: 1 / (1 + e / e2).</summary>
    public static float Acuity(float eccentricityDeg, float halfEccentricityDeg)
    {
        float e2 = MathF.Max(halfEccentricityDeg, 1e-3f); // guard against a zero divisor
        return 1f / (1f + (MathF.Max(0f, eccentricityDeg) / e2));
    }

    /// <summary>
    /// Scores one target. <paramref name="lastLevel"/> is the level that the caller kept from the last selection
    /// (<see cref="NoLastLevel"/> if none): it gives hysteresis, so a target at a threshold does not change level each tick.
    /// </summary>
    public static DetailScore Score(in ObserverView view, bool settled, in DetailTarget target, byte lastLevel, in FoveationSettings settings)
    {
        Vector3 toTarget = target.Centre - view.Position;
        float distance = toTarget.Length();
        float radius = MathF.Max(0f, target.Radius);

        float angularRadiusDeg;
        float edgeEccentricityDeg;
        float edgeDistance;
        if (distance <= radius)
        {
            // The observer is inside the bounding sphere: the target fills the view.
            angularRadiusDeg = 90f;
            edgeEccentricityDeg = 0f;
            edgeDistance = 0f;
        }
        else
        {
            angularRadiusDeg = MathF.Asin(radius / distance) * RadToDeg;
            float centreAngleDeg = AngleBetween(view.GazeDirection, toTarget) * RadToDeg;
            edgeEccentricityDeg = MathF.Max(0f, centreAngleDeg - angularRadiusDeg);
            edgeDistance = distance - radius;
        }

        // Screen size of one voxel at the nearest edge: 2 atan(s / 2d) is finite at d = 0 (180 degrees).
        float voxelSize = MathF.Max(0f, target.VoxelSize);
        float voxelAngleDeg = 2f * MathF.Atan2(voxelSize, 2f * edgeDistance) * RadToDeg;
        float pixelsPerVoxel = voxelAngleDeg * MathF.Max(0f, view.PixelsPerDegree);

        byte level;
        byte baseLevel = LevelFor(edgeEccentricityDeg, pixelsPerVoxel, 0, in view, in settings);
        if (lastLevel > CoarsestLevel)
        {
            level = baseLevel;
        }
        else
        {
            byte finer = LevelFor(edgeEccentricityDeg, pixelsPerVoxel, +1, in view, in settings);
            byte coarser = LevelFor(edgeEccentricityDeg, pixelsPerVoxel, -1, in view, in settings);
            level = finer < lastLevel ? finer : (coarser > lastLevel ? coarser : lastLevel);
        }

        if (!settled && level < CoarsestLevel)
        {
            // Nobody sees fine detail during a fast turn or fast travel.
            level++;
        }

        float priority = 0f;
        if (edgeEccentricityDeg <= MathF.Max(0f, view.ViewHalfAngleDeg))
        {
            float sizeFactor = settings.Level0MinPixelsPerVoxel > 0f
                ? MathF.Min(1f, pixelsPerVoxel / settings.Level0MinPixelsPerVoxel)
                : 1f;
            priority = Acuity(edgeEccentricityDeg, settings.AcuityHalfEccentricityDeg) * sizeFactor;
        }

        return new DetailScore
        {
            EccentricityDeg = edgeEccentricityDeg,
            AngularRadiusDeg = angularRadiusDeg,
            PixelsPerVoxel = pixelsPerVoxel,
            Priority = priority,
            Level = level,
        };
    }

    /// <summary>
    /// The level from eccentricity and screen size. A bias of +1 makes the test harder to pass (for a level-up);
    /// a bias of -1 makes it easier (for a level-down). Level never falls as eccentricity rises.
    /// </summary>
    private static byte LevelFor(float eccentricityDeg, float pixelsPerVoxel, int bias, in ObserverView view, in FoveationSettings settings)
    {
        float e = MathF.Max(0f, eccentricityDeg + (bias * MathF.Max(0f, settings.HysteresisMarginDeg)));
        float pixelScale = MathF.Max(0f, 1f - (bias * Math.Clamp(settings.HysteresisPixelMargin, 0f, 1f)));
        float px = pixelsPerVoxel * pixelScale;

        if (e > MathF.Max(0f, view.ViewHalfAngleDeg))
        {
            return CoarsestLevel;
        }

        byte eccLevel;
        if (e <= MathF.Max(0f, settings.ConeHalfAngleDeg))
        {
            eccLevel = 0;
        }
        else if (Acuity(e, settings.AcuityHalfEccentricityDeg) >= settings.Level1MinAcuity)
        {
            eccLevel = 1;
        }
        else
        {
            eccLevel = CoarsestLevel;
        }

        byte pixelLevel = px >= settings.Level0MinPixelsPerVoxel ? (byte)0
            : px >= settings.Level1MinPixelsPerVoxel ? (byte)1
            : CoarsestLevel;

        return Math.Max(eccLevel, pixelLevel);
    }

    /// <summary>
    /// Scores all targets and gives the detail to the best-scored targets within the level budgets.
    /// <paramref name="levels"/> holds the last levels on input (<see cref="NoLastLevel"/> if none) and the new levels on output.
    /// <paramref name="order"/> receives the target indices from the most important to the least important.
    /// <paramref name="sortScratch"/> is a caller buffer. Equal priorities keep index order. Returns the number of targets.
    /// </summary>
    public static int SelectBatch(
        in ObserverView view,
        bool settled,
        in FoveationSettings settings,
        ReadOnlySpan<DetailTarget> targets,
        Span<byte> levels,
        Span<int> order,
        Span<ulong> sortScratch)
    {
        int count = targets.Length;
        if (levels.Length < count || order.Length < count || sortScratch.Length < count)
        {
            throw new ArgumentException("SelectBatch: levels, order and sortScratch must hold one entry for each target.");
        }

        float holdBonus = 1f + Math.Clamp(settings.BudgetHoldMargin, 0f, float.MaxValue);
        for (int i = 0; i < count; i++)
        {
            byte last = levels[i];
            DetailScore score = Score(in view, settled, in targets[i], last, in settings);
            levels[i] = score.Level;

            // Budget hysteresis: a target that holds a finer level keeps its place in the cut unless another is clearly better.
            // One bonus step for each level finer than the coarsest: level 0 beats level 1 by one step at the level-0 cut.
            float priority = last == 0 ? score.Priority * holdBonus * holdBonus
                : last == 1 ? score.Priority * holdBonus
                : score.Priority;
            if (!float.IsFinite(priority)) priority = float.MaxValue;

            // Key: descending priority in the high 32 bits, ascending index in the low 32 bits.
            // The bits of a float that is not negative sort in the same order as the float.
            uint priorityBits = BitConverter.SingleToUInt32Bits(priority);
            sortScratch[i] = ((ulong)(~priorityBits) << 32) | (uint)i;
        }

        Span<ulong> keys = sortScratch[..count];
        keys.Sort();

        int level0Left = Math.Max(0, settings.Level0Budget);
        int level1Left = Math.Max(0, settings.Level1Budget);
        for (int k = 0; k < count; k++)
        {
            int index = (int)(uint)keys[k];
            order[k] = index;

            byte wanted = levels[index];
            if (wanted == 0 && level0Left > 0)
            {
                level0Left--;
                levels[index] = 0;
            }
            else if (wanted <= 1 && level1Left > 0)
            {
                level1Left--;
                levels[index] = 1;
            }
            else
            {
                levels[index] = CoarsestLevel;
            }
        }

        return count;
    }

    /// <summary>
    /// Orders <paramref name="coords"/> from highest foveated presentation priority (gaze cone, screen size,
    /// settled motion) to lowest, writing the permutation indices into <paramref name="order"/> with zero heap allocations.
    /// </summary>
    public static int PrioritizeChunkCoords(
        in ObserverView view,
        bool settled,
        in FoveationSettings settings,
        ReadOnlySpan<Chimera.Core.Voxels.ChunkCoord> coords,
        Span<DetailTarget> targets,
        Span<byte> levels,
        Span<int> order,
        Span<ulong> sortScratch)
    {
        int count = coords.Length;
        if (targets.Length < count || levels.Length < count || order.Length < count || sortScratch.Length < count)
        {
            throw new ArgumentException("PrioritizeChunkCoords: scratch spans must hold one entry for each coord.");
        }

        for (int i = 0; i < count; i++)
        {
            targets[i] = FoveatedDetailMesher.ChunkTarget(coords[i]);
            levels[i] = NoLastLevel;
        }

        return SelectBatch(in view, settled, in settings, targets[..count], levels[..count], order[..count], sortScratch[..count]);
    }
}
