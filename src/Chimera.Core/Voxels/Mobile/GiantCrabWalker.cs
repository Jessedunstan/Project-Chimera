using System;
using System.Numerics;
using Chimera.Core.Common;
using Chimera.Core.Ecology;
using Chimera.Core.Macro.Flora;
using Chimera.Core.MathEngine;

namespace Chimera.Core.Voxels.Mobile;

/// <summary>Why the travel rule of a <see cref="GiantCrabWalker"/> stopped the body.</summary>
public enum CrabBlockReason : byte { None, NoGround, LegReach, DeckOverlap }

/// <summary>Tuning values of a giant crab walker. All values come from sliders 850 and 854 to 860.</summary>
public readonly struct GiantCrabSettings
{
    /// <summary>Number of legs (even, half on each side of the body).</summary>
    public int LegCount { get; }
    /// <summary>Leg length divided by deck width (allometric: a wider deck has longer legs).</summary>
    public float LegLengthRatio { get; }
    /// <summary>Stride length divided by leg length.</summary>
    public float StrideRatio { get; }
    /// <summary>Froude number v² / (g·L). Walking speed is v = √(Fr·g·L).</summary>
    public float FroudeNumber { get; }
    /// <summary>Fraction of one gait cycle that a foot stays planted.</summary>
    public float DutyFactor { get; }
    /// <summary>Height of the deck bottom above the mean foot plane, divided by leg length.</summary>
    public float BodyClearanceRatio { get; }
    /// <summary>Largest tilt of the deck from the horizontal, radians.</summary>
    public float MaxDeckTiltRadians { get; }
    /// <summary>Gravity, m/s².</summary>
    public float GravityMs2 { get; }

    public GiantCrabSettings(int legCount, float legLengthRatio, float strideRatio, float froudeNumber, float dutyFactor,
        float bodyClearanceRatio, float maxDeckTiltRadians, float gravityMs2)
    {
        LegCount = Math.Clamp(legCount - (legCount & 1), 4, GiantCrabWalker.MaxLegs);
        LegLengthRatio = legLengthRatio;
        StrideRatio = strideRatio;
        FroudeNumber = froudeNumber;
        DutyFactor = Math.Clamp(dutyFactor, 0.5f, 0.95f);
        BodyClearanceRatio = bodyClearanceRatio;
        MaxDeckTiltRadians = maxDeckTiltRadians;
        GravityMs2 = gravityMs2;
    }

    public static GiantCrabSettings Default { get; } = FromBank(new ContinuousParameterBank());

    public static GiantCrabSettings FromBank(ContinuousParameterBank bank)
    {
        ArgumentNullException.ThrowIfNull(bank);
        return new GiantCrabSettings(
            (int)MathF.Round(bank.GetSliderValue(SliderId.CrabLegCount)),
            bank.GetSliderValue(SliderId.CrabLegLengthRatio),
            bank.GetSliderValue(SliderId.CrabStrideRatio),
            bank.GetSliderValue(SliderId.CrabFroudeNumber),
            bank.GetSliderValue(SliderId.CrabDutyFactor),
            bank.GetSliderValue(SliderId.CrabBodyClearanceRatio),
            bank.GetSliderValue(SliderId.CrabMaxDeckTilt) * (MathF.PI / 180f),
            bank.GetSliderValue(SliderId.MobilePlatformGravity));
    }
}

/// <summary>
/// A giant crab: an articulated walker that carries a <see cref="MobileVoxelPlatform"/> deck.
/// <para>
/// The legs sit in two rows on the left and right sides of the deck. Neighbour legs alternate between two gait
/// groups (half a cycle apart). A planted foot stays on the top face of a solid world voxel; a swinging foot moves on
/// an arc to a new target on the terrain under its hip. The deck height and tilt come from the least-squares plane of
/// the planted feet, with the tilt clamped to a slider bound. Leg length, stride and speed derive from the deck size.
/// Deterministic, fixed 60 Hz ticks, zero heap allocation in <see cref="Step"/>.
/// </para>
/// </summary>
public sealed class GiantCrabWalker
{
    /// <summary>Buffer capacity of the leg arrays.</summary>
    public const int MaxLegs = 12;
    private const float Dt = SimulationConstants.FixedMicroDeltaTime;
    // Foot lift at mid-swing as a fraction of leg length (gait shape, from the leg geometry).
    private const float SwingLiftFraction = 0.25f;

    private readonly GiantCrabSettings _settings;
    private readonly Vector3[] _neutralLocal = new Vector3[MaxLegs];
    private readonly Vector3[] _feet = new Vector3[MaxLegs];
    private readonly Vector3[] _swingFrom = new Vector3[MaxLegs];
    private readonly Vector3[] _swingTo = new Vector3[MaxLegs];
    private readonly bool[] _planted = new bool[MaxLegs];
    private readonly float[] _phaseOffset = new float[MaxLegs];
    private ulong _tick;
    private bool _swingFoundNoGround;
    private float _slopeX, _slopeZ;
    private float _bodyVy, _slopeVx, _slopeVz;
    private readonly float _swingSeconds;

    public MobileVoxelPlatform Deck { get; }
    public int LegCount { get; }
    public float LegLength { get; }
    public float StrideLength { get; }
    /// <summary>Walking speed, m/s: √(Fr·g·L).</summary>
    public float Speed { get; }
    public int CycleTicks { get; }
    /// <summary>Height of the deck bottom above the mean foot plane, m.</summary>
    public float BodyHeightAboveFeet => _settings.BodyClearanceRatio * LegLength;
    /// <summary>The crab stops within this distance of its goal, m (half a stride).</summary>
    public float ArrivalRadius => 0.5f * StrideLength;

    /// <summary>World position of the deck bottom centre.</summary>
    public Vector3 BodyCenter { get; private set; }
    /// <summary>Yaw, radians. Forward is the local +Z axis of the deck.</summary>
    public float Heading { get; private set; }
    public Vector3 Goal { get; private set; }
    public bool HasGoal { get; private set; }
    public bool Arrived { get; private set; }
    /// <summary>True when the travel rule stopped the body on the last tick (cliff, chasm, deep water, leg reach).</summary>
    public bool Blocked { get; private set; }
    /// <summary>Ticks in a row with <see cref="Blocked"/>.</summary>
    public int BlockedTicks { get; private set; }
    /// <summary>Why the travel rule last stopped the body.</summary>
    public CrabBlockReason LastBlockReason { get; private set; }

    /// <summary>Largest hip-to-foot distance, as a multiple of the leg length (two leg segments of 0.75 leg length; bumpy voxel terrain needs the spare reach).</summary>
    public const float MaxLegReachRatio = 1.5f;

    public ReadOnlySpan<Vector3> Feet => _feet.AsSpan(0, LegCount);
    public bool IsPlanted(int leg) => _planted[leg];

    /// <summary>Tilt of the deck up axis from the world up axis, radians.</summary>
    public float DeckTiltRadians
    {
        get
        {
            float y = Deck.LocalDirectionToWorld(Vector3.UnitY).Y;
            return MathF.Acos(Math.Clamp(y, -1f, 1f));
        }
    }

    /// <param name="startHip">A world point near the start, at about hip height above the terrain (for example from
    /// <c>GetSurfaceElevation</c> plus the leg length). The terrain under it is searched within 3 leg lengths.</param>
    public GiantCrabWalker(MobileVoxelPlatform deck, in GiantCrabSettings settings, IVoxelVolume world, Vector3 startHip, float heading)
    {
        ArgumentNullException.ThrowIfNull(deck);
        ArgumentNullException.ThrowIfNull(world);
        Deck = deck;
        _settings = settings;
        LegCount = settings.LegCount;
        LegLength = settings.LegLengthRatio * deck.SizeX;
        StrideLength = settings.StrideRatio * LegLength;
        Speed = MathF.Sqrt(settings.FroudeNumber * settings.GravityMs2 * LegLength);
        float cycleSeconds = StrideLength / (Speed * settings.DutyFactor);
        // At least 2 swing ticks in a cycle, so that a foot moves through the air (gait resolution at 60 Hz).
        int minCycle = (int)MathF.Ceiling(2f / (1f - settings.DutyFactor));
        CycleTicks = Math.Max(minCycle, (int)MathF.Round(cycleSeconds / Dt));
        _swingSeconds = (1f - settings.DutyFactor) * CycleTicks * Dt;
        Heading = heading;

        int perSide = LegCount / 2;
        float halfX = 0.5f * deck.SizeX;
        for (int i = 0; i < LegCount; i++)
        {
            int side = i < perSide ? -1 : 1;
            int k = i % perSide;
            float z = (k + 0.5f) * deck.SizeZ / perSide - 0.5f * deck.SizeZ;
            _neutralLocal[i] = new Vector3(side * (halfX + 0.5f * LegLength), 0f, z);
            _phaseOffset[i] = ((k + (side > 0 ? 1 : 0)) & 1) * 0.5f;
        }

        // Plant all feet on the terrain under the start pose, then fit the body to them.
        float probeY = TerrainTop(world, startHip.X, startHip.Z, startHip.Y, out float startTop) ? startTop : startHip.Y - LegLength;
        BodyCenter = new Vector3(startHip.X, probeY + settings.BodyClearanceRatio * LegLength, startHip.Z);
        for (int i = 0; i < LegCount; i++)
        {
            Vector3 n = NeutralWorld(i, BodyCenter);
            _feet[i] = TerrainTop(world, n.X, n.Z, BodyCenter.Y, out float top) ? new Vector3(n.X, top, n.Z) : new Vector3(n.X, probeY, n.Z);
            _planted[i] = true;
        }
        FitBody(applyToDeckTwice: true);
    }

    public void SetGoal(Vector3 goal)
    {
        Goal = goal;
        HasGoal = true;
        Arrived = false;
        Blocked = false;
        BlockedTicks = 0;
    }

    /// <summary>Phase of the gait cycle in [0, 1).</summary>
    public float GaitPhase01 => (float)(_tick % (ulong)CycleTicks) / CycleTicks;

    /// <summary>World position of the hip of a leg: on the side edge of the deck bottom.</summary>
    public Vector3 HipWorld(int leg)
    {
        Vector3 n = _neutralLocal[leg];
        var local = new Vector3(0.5f * Deck.SizeX + MathF.Sign(n.X) * 0.5f * Deck.SizeX, 0f, n.Z + 0.5f * Deck.SizeZ);
        return Deck.LocalToWorld(local);
    }

    /// <summary>
    /// Builds a crab deck of real voxels: a bone shell (y = 0), an oak plank floor (y = 1) and a low oak rail (y = 2)
    /// with a boarding gap in the middle of the rear edge (z = 0).
    /// </summary>
    public static MobileVoxelPlatform BuildDeck(int width, int length, in MobilePlatformSettings settings)
    {
        var deck = new MobileVoxelPlatform(width, 3, length, in settings);
        var shell = Voxel.CreateArchitectural(Chimera.Core.Macro.Materials.MaterialId.Bone);
        var plank = Voxel.CreateArchitectural(Chimera.Core.Macro.Materials.MaterialId.WoodOak);
        deck.Fill(0, 0, 0, width - 1, 0, length - 1, in shell);
        deck.Fill(0, 1, 0, width - 1, 1, length - 1, in plank);
        deck.Fill(0, 2, 0, width - 1, 2, 0, in plank);
        deck.Fill(0, 2, length - 1, width - 1, 2, length - 1, in plank);
        deck.Fill(0, 2, 0, 0, 2, length - 1, in plank);
        deck.Fill(width - 1, 2, 0, width - 1, 2, length - 1, in plank);
        int gap = width / 2;
        deck.SetVoxel(gap - 1, 2, 0, Voxel.Air);
        deck.SetVoxel(gap, 2, 0, Voxel.Air);
        return deck;
    }

    /// <summary>
    /// Travel rule: the body may move to <paramref name="candidate"/> only when the last lift-off found ground, every
    /// planted foot stays inside the leg reach of its hip, and the deck at the moved pose does not overlap more world
    /// voxels than now (a cliff face stops the crab; a chasm or deep water with no ground in reach stops it too).
    /// </summary>
    private bool CanTravelTo(IVoxelVolume world, Vector3 candidate, float heading)
    {
        if (_swingFoundNoGround) { LastBlockReason = CrabBlockReason.NoGround; return false; }
        float reach = MaxLegReachRatio * LegLength;
        Quaternion yaw = Quaternion.CreateFromAxisAngle(Vector3.UnitY, heading);
        for (int i = 0; i < LegCount; i++)
        {
            if (!_planted[i]) continue;
            Vector3 n = _neutralLocal[i];
            Vector3 hipLocal = new(MathF.Sign(n.X) * 0.5f * Deck.SizeX, 0f, n.Z);
            Vector3 hip = candidate + Vector3.Transform(hipLocal, yaw);
            if (Vector3.DistanceSquared(hip, _feet[i]) > reach * reach) { LastBlockReason = CrabBlockReason.LegReach; return false; }
        }
        Vector3 delta = new(candidate.X - BodyCenter.X, 0f, candidate.Z - BodyCenter.Z);
        int now = MobilePlatformDynamics.CountHullOverlaps(Deck, world, Deck.Position, Deck.Orientation);
        int moved = MobilePlatformDynamics.CountHullOverlaps(Deck, world, Deck.Position + delta, Deck.Orientation);
        if (moved > now) { LastBlockReason = CrabBlockReason.DeckOverlap; return false; }
        LastBlockReason = CrabBlockReason.None;
        return true;
    }

    /// <summary>Stops the walk. Swinging feet finish their step and plant; the deck stays on the planted feet.</summary>
    public void Halt() => HasGoal = false;

    /// <summary>Top face of the terrain in the column (x, z), searched from 1 leg length above to 3 below <paramref name="hipY"/>.</summary>
    public bool TryGetTerrainTop(IVoxelVolume world, float x, float z, float hipY, out float top) => TerrainTop(world, x, z, hipY, out top);

    /// <summary>Advances the crab one 60 Hz tick. Returns true when the crab is at its goal.</summary>
    public bool Step(IVoxelVolume world)
    {
        ArgumentNullException.ThrowIfNull(world);
        _tick++;

        // --- Body travel toward the goal ---
        if (HasGoal && !Arrived)
        {
            var toGoal = new Vector2(Goal.X - BodyCenter.X, Goal.Z - BodyCenter.Z);
            float dist = toGoal.Length();
            if (dist <= ArrivalRadius)
            {
                Arrived = true;
            }
            else
            {
                float wanted = MathF.Atan2(toGoal.X, toGoal.Y);
                float diff = WrapAngle(wanted - Heading);
                // Turn rate: the outermost foot circle moves at the walking speed (feet keep up with a turn).
                float footRadius = 0.5f * MathF.Sqrt((Deck.SizeX * Deck.SizeX) + (Deck.SizeZ * Deck.SizeZ)) + (0.5f * LegLength);
                float maxTurn = Speed / footRadius * Dt;
                float heading = Heading + Math.Clamp(diff, -maxTurn, maxTurn);
                Vector3 forward = new(MathF.Sin(heading), 0f, MathF.Cos(heading));
                Vector3 candidate = BodyCenter + forward * (Speed * Dt);
                if (CanTravelTo(world, candidate, heading))
                {
                    Heading = heading;
                    BodyCenter = candidate;
                    Blocked = false;
                    BlockedTicks = 0;
                }
                else
                {
                    Blocked = true;
                    BlockedTicks++;
                }
            }
        }
        _swingFoundNoGround = false;
        bool walking = HasGoal && !Arrived;

        // --- Gait: fixed two-group phase pattern ---
        float duty = _settings.DutyFactor;
        float swingSeconds = _swingSeconds;
        for (int i = 0; i < LegCount; i++)
        {
            float phase = Frac((float)(_tick % (ulong)CycleTicks) / CycleTicks + _phaseOffset[i]);
            bool stance = phase < duty;
            if (_planted[i])
            {
                // Feet keep stepping while the crab has a goal, also when the body is blocked: a foot that is out of
                // reach steps back under its hip, and the body can move again.
                if (stance || !walking) continue;
                // Lift-off: aim at the neutral spot under the hip at touchdown, half a stride ahead.
                Vector3 forward = new(MathF.Sin(Heading), 0f, MathF.Cos(Heading));
                Vector3 predicted = BodyCenter + forward * (Speed * swingSeconds + 0.5f * StrideLength);
                Vector3 n = NeutralWorld(i, predicted);
                if (!TerrainTop(world, n.X, n.Z, BodyCenter.Y, out float top))
                {
                    _swingFoundNoGround = true; // no ground: keep the foot planted; the body stops next tick
                    continue;
                }
                _swingFrom[i] = _feet[i];
                _swingTo[i] = new Vector3(n.X, top, n.Z);
                _planted[i] = false;
            }
            else if (stance)
            {
                _feet[i] = _swingTo[i]; // touchdown on the top face of a solid voxel
                _planted[i] = true;
            }
            else
            {
                float u = Math.Clamp((phase - duty) / (1f - duty), 0f, 1f);
                Vector3 p = Vector3.Lerp(_swingFrom[i], _swingTo[i], u);
                p.Y += MathF.Sin(MathF.PI * u) * SwingLiftFraction * LegLength;
                _feet[i] = p;
            }
        }

        FitBody(applyToDeckTwice: false);
        return Arrived;
    }

    /// <summary>
    /// Fits the plane y = a + b·dx + c·dz to the planted feet (least squares), clamps its tilt, and moves the deck.
    /// </summary>
    private void FitBody(bool applyToDeckTwice)
    {
        double n = 0, sx = 0, sz = 0, sy = 0, sxx = 0, szz = 0, sxz = 0, sxy = 0, szy = 0;
        for (int i = 0; i < LegCount; i++)
        {
            if (!_planted[i]) continue;
            double dx = _feet[i].X - BodyCenter.X, dz = _feet[i].Z - BodyCenter.Z, y = _feet[i].Y;
            n++; sx += dx; sz += dz; sy += y; sxx += dx * dx; szz += dz * dz; sxz += dx * dz; sxy += dx * y; szy += dz * y;
        }

        float a = BodyCenter.Y - _settings.BodyClearanceRatio * LegLength;
        float slopeX = _slopeX, slopeZ = _slopeZ;
        if (n >= 3)
        {
            // Normal equations [n sx sz; sx sxx sxz; sz sxz szz] [a b c] = [sy sxy szy] (Cramer's rule).
            double det = Det3(n, sx, sz, sx, sxx, sxz, sz, sxz, szz);
            if (Math.Abs(det) > 1e-9)
            {
                a = (float)(Det3(sy, sx, sz, sxy, sxx, sxz, szy, sxz, szz) / det);
                slopeX = (float)(Det3(n, sy, sz, sx, sxy, sxz, sz, szy, szz) / det);
                slopeZ = (float)(Det3(n, sx, sy, sx, sxx, sxy, sz, sxz, szy) / det);
            }
            else
            {
                a = (float)(sy / n);
            }
        }

        // Clamp the tilt: tan(tilt) = |slope|.
        float slope = MathF.Sqrt(slopeX * slopeX + slopeZ * slopeZ);
        float maxSlope = MathF.Tan(_settings.MaxDeckTiltRadians);
        if (slope > maxSlope)
        {
            float k = maxSlope / slope;
            slopeX *= k;
            slopeZ *= k;
        }

        // The body follows the foot plane as a critically damped spring with a time constant of one swing. Position
        // and velocity stay continuous, so a touchdown on a 1 m voxel step does not throw a rider off the deck.
        float targetY = a + _settings.BodyClearanceRatio * LegLength;
        if (applyToDeckTwice)
        {
            _slopeX = slopeX;
            _slopeZ = slopeZ;
            BodyCenter = new Vector3(BodyCenter.X, targetY, BodyCenter.Z);
        }
        else
        {
            // The semi-implicit spring is stable for w·Dt ≤ 1: limit w to half of that bound.
            float w = MathF.Min(1f / _swingSeconds, 0.5f / Dt);
            float bodyY = BodyCenter.Y;
            Follow(ref bodyY, ref _bodyVy, targetY, w);
            Follow(ref _slopeX, ref _slopeVx, slopeX, w);
            Follow(ref _slopeZ, ref _slopeVz, slopeZ, w);
            float filtered = MathF.Sqrt(_slopeX * _slopeX + _slopeZ * _slopeZ);
            if (filtered > maxSlope)
            {
                float k = maxSlope / filtered;
                _slopeX *= k;
                _slopeZ *= k;
            }
            BodyCenter = new Vector3(BodyCenter.X, bodyY, BodyCenter.Z);
        }

        Vector3 up = Vector3.Normalize(new Vector3(-_slopeX, 1f, -_slopeZ));
        Quaternion yaw = Quaternion.CreateFromAxisAngle(Vector3.UnitY, Heading);
        Quaternion tilt = Quaternion.Identity;
        Vector3 axis = Vector3.Cross(Vector3.UnitY, up);
        float axisLen = axis.Length();
        if (axisLen > 1e-7f) tilt = Quaternion.CreateFromAxisAngle(axis / axisLen, MathF.Acos(Math.Clamp(up.Y, -1f, 1f)));
        Quaternion q = Quaternion.Normalize(tilt * yaw);

        var localCenter = new Vector3(0.5f * Deck.SizeX, 0f, 0.5f * Deck.SizeZ);
        Vector3 origin = BodyCenter - Vector3.Transform(localCenter, q);
        Deck.MoveKinematic(origin, q);
        if (applyToDeckTwice) Deck.MoveKinematic(origin, q); // first placement: zero velocity, no jump
    }

    private Vector3 NeutralWorld(int leg, Vector3 center)
    {
        Quaternion yaw = Quaternion.CreateFromAxisAngle(Vector3.UnitY, Heading);
        return center + Vector3.Transform(_neutralLocal[leg], yaw);
    }

    /// <summary>
    /// Finds the top face of the highest solid voxel with air above it in the column (x, z), from 1 leg length above
    /// <paramref name="hipY"/> down to 3 leg lengths below it.
    /// </summary>
    private bool TerrainTop(IVoxelVolume world, float x, float z, float hipY, out float top)
    {
        int cx = (int)MathF.Floor(x), cz = (int)MathF.Floor(z);
        int yHigh = (int)MathF.Floor(hipY + LegLength);
        int yLow = (int)MathF.Floor(hipY - 3f * LegLength);
        bool aboveIsOpen = !world.GetVoxel(cx, yHigh + 1, cz).IsSolid;
        for (int y = yHigh; y >= yLow; y--)
        {
            bool solid = world.GetVoxel(cx, y, cz).IsSolid;
            if (solid && aboveIsOpen)
            {
                top = y + 1f;
                return true;
            }
            aboveIsOpen = !solid;
        }
        top = 0f;
        return false;
    }

    /// <summary>Critically damped follow (semi-implicit Euler, one 60 Hz tick): x'' = w² (target - x) - 2 w x'.</summary>
    private static void Follow(ref float x, ref float v, float target, float w)
    {
        v += (w * w * (target - x) - 2f * w * v) * Dt;
        x += v * Dt;
    }

    private static double Det3(double a, double b, double c, double d, double e, double f, double g, double h, double i)
        => a * (e * i - f * h) - b * (d * i - f * g) + c * (d * h - e * g);

    private static float Frac(float v) => v - MathF.Floor(v);

    private static float WrapAngle(float a)
    {
        while (a > MathF.PI) a -= 2f * MathF.PI;
        while (a < -MathF.PI) a += 2f * MathF.PI;
        return a;
    }

    /// <summary>
    /// Checks all Giant Crab legs against <paramref name="world"/> for touching tree trunks.
    /// When the crab's mass satisfies <see cref="HabitatAffordance.TrampleAndTopple"/>,
    /// pushes the tree via <see cref="TreeFellingEngine.Push"/> so the legs physically break and topple it.
    /// Zero heap allocations.
    /// </summary>
    public int TryKnockOverTouchingTrees(
        VoxelWorld world,
        CopyOnWriteMicroBrickPool pool,
        TreeFellingEngine felling,
        float crabMassKg)
    {
        if (HabitatAffordanceEngine.EvaluateAffordance(HabitatCreatureKind.GiantCrab, WorldFeatureKind.Tree, crabMassKg) != HabitatAffordance.TrampleAndTopple)
        {
            return 0;
        }

        Vector3 pushVel = new Vector3(MathF.Sin(Heading), 0f, MathF.Cos(Heading)) * MathF.Max(1.5f, Speed);

        int felled = 0;
        for (int i = 0; i < LegCount; i++)
        {
            Vector3 foot = _feet[i];
            int fx = (int)MathF.Floor(foot.X);
            int fy = (int)MathF.Floor(foot.Y);
            int fz = (int)MathF.Floor(foot.Z);

            for (int dy = 0; dy <= 2; dy++)
            {
                Voxel v = world.GetVoxel(fx, fy + dy, fz);
                if (v.IsSolid && HabitatAffordanceEngine.IsTreeWoodMaterial(v.Material))
                {
                    var verdict = felling.Push(world, pool, fx, fy + dy, fz, pushVel, crabMassKg);
                    if (verdict.State == TreeSectionState.Fails)
                    {
                        felled++;
                        break;
                    }
                }
            }
        }
        return felled;
    }
}
