using System;
using System.Numerics;
using Chimera.Core.Common;
using Chimera.Core.Ecology;
using Chimera.Core.Macro.Flora;
using Chimera.Core.Macro.Materials;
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
    private readonly bool[] _footGrounded = new bool[MaxLegs];
    private readonly float[] _phaseOffset = new float[MaxLegs];
    private readonly float[] _swingElapsed = new float[MaxLegs];
    private readonly float[] _footTraction = new float[MaxLegs];
    private readonly Vector3[] _footNormals = new Vector3[MaxLegs];
    private ulong _tick;
    private bool _swingFoundNoGround;
    private float _slopeX, _slopeZ;
    private float _bodyVy, _slopeVx, _slopeVz;
    private Vector2 _bodyVelXZ;
    private float _yawVel;
    private bool _hasDirectSteer;
    private float _directThrottle;
    private float _directTurnInput;
    private bool _directHasTargetHeading;
    private float _directTargetHeading;
    private bool _directHas2DMove;
    private Vector2 _directMoveXZ;
    private float _directSpeedScale = 1f;
    private bool _directJumpSurge;
    private bool _prevDirectJumpSurge;
    private float _surgeHeight;
    private float _surgeVelY;
    private float _stepClearanceBoost;
    private float _prevBaseTargetY;
    private bool _hasPrevBaseTargetY;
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
    /// <summary>Number of feet currently in verified solid voxel contact.</summary>
    public int PlantedFootCount { get; private set; }
    /// <summary>Mean Coulomb slope-grip traction in [0, 1] across planted feet.</summary>
    public float MeanTraction01 { get; private set; }
    /// <summary>Current world-space body velocity (m/s).</summary>
    public Vector3 Velocity => new(_bodyVelXZ.X, _bodyVy, _bodyVelXZ.Y);
    /// <summary>True when player direct steering overrides autonomous goal navigation.</summary>
    public bool IsDirectSteering => _hasDirectSteer;

    /// <summary>Largest hip-to-foot distance, as a multiple of the leg length (two leg segments of 0.75 leg length; bumpy voxel terrain needs the spare reach).</summary>
    public const float MaxLegReachRatio = 1.5f;

    public ReadOnlySpan<Vector3> Feet => _feet.AsSpan(0, LegCount);
    public bool IsPlanted(int leg) => _planted[leg];
    public bool IsFootGrounded(int leg) => _footGrounded[leg];
    public float FootSlopeCos(int leg) => _footNormals[leg].Y;
    public float FootTraction(int leg) => _footTraction[leg];
    public Vector3 FootNormal(int leg) => _footNormals[leg];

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
            _swingElapsed[i] = 0f;
            _footNormals[i] = Vector3.UnitY;
            _footTraction[i] = 1f;
        }
        EvaluateAllFeetContact(world, allowRecoverySwing: false);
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

    /// <summary>Engages direct rider steering with explicit throttle [-1, 1] and normalized turn rate [-1, 1].</summary>
    public void SetDirectSteer(float throttle01, float turnRate01)
    {
        _hasDirectSteer = true;
        _directHasTargetHeading = false;
        _directHas2DMove = false;
        _directMoveXZ = Vector2.Zero;
        _directSpeedScale = 1f;
        _directJumpSurge = false;
        _directThrottle = Math.Clamp(throttle01, -1f, 1f);
        _directTurnInput = Math.Clamp(turnRate01, -1f, 1f);
        HasGoal = false;
        Arrived = false;
    }

    /// <summary>Engages direct rider steering toward a world heading (radians) with signed throttle [-1, 1].</summary>
    public void SetDirectSteerDirection(float throttle01, float targetHeadingRad)
    {
        _hasDirectSteer = true;
        _directHasTargetHeading = true;
        _directHas2DMove = false;
        _directMoveXZ = Vector2.Zero;
        _directSpeedScale = 1f;
        _directJumpSurge = false;
        _directThrottle = Math.Clamp(throttle01, -1f, 1f);
        _directTargetHeading = WrapAngle(targetHeadingRad);
        _directTurnInput = 0f;
        HasGoal = false;
        Arrived = false;
    }

    /// <summary>
    /// Engages direct rider steering with full 2D world-space horizontal velocity intent (forward/back + lateral crab-strafe),
    /// smooth yaw alignment toward <paramref name="targetHeadingRad"/>, and optional <paramref name="jumpSurge"/> (Space)
    /// for vertical surge / cliff step-up.
    /// </summary>
    public void SetDirectSteer2D(Vector2 worldMoveXZ, float targetHeadingRad, bool jumpSurge = false, float speedScale = 1f)
    {
        _hasDirectSteer = true;
        _directHasTargetHeading = true;
        _directHas2DMove = true;
        float lenSq = worldMoveXZ.LengthSquared();
        _directMoveXZ = lenSq > 1f ? worldMoveXZ / MathF.Sqrt(lenSq) : worldMoveXZ;
        _directSpeedScale = Math.Clamp(speedScale, 0.25f, 1.8f);
        _directJumpSurge = jumpSurge;
        _directTargetHeading = WrapAngle(targetHeadingRad);
        _directThrottle = 0f;
        _directTurnInput = 0f;
        HasGoal = false;
        Arrived = false;
    }

    /// <summary>Releases direct rider steering so autonomous nomad navigation can resume.</summary>
    public void ClearDirectSteer()
    {
        _hasDirectSteer = false;
        _directHasTargetHeading = false;
        _directHas2DMove = false;
        _directMoveXZ = Vector2.Zero;
        _directSpeedScale = 1f;
        _directJumpSurge = false;
        _prevDirectJumpSurge = false;
        _directThrottle = 0f;
        _directTurnInput = 0f;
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
    /// Travel rule: the body may move to <paramref name="candidate"/> only when ground exists under the footprint, every
    /// planted foot stays inside the leg reach of its hip (unless airborne in a jump surge), and the deck at the moved
    /// pose (or within a climbable step-up lift) does not overlap more world voxels than now.
    /// </summary>
    private bool CanTravelTo(IVoxelVolume world, Vector3 candidate, float heading, out float requiredStepLiftY)
    {
        requiredStepLiftY = 0f;
        if (_swingFoundNoGround && _surgeHeight <= 0.1f && (PlantedFootCount < 3 || !HasGroundUnderBodyFootprint(world, candidate)))
        {
            LastBlockReason = CrabBlockReason.NoGround;
            return false;
        }

        float reach = MaxLegReachRatio * LegLength * (_surgeHeight > 0.15f ? 1.25f : 1.0f);
        Quaternion yaw = Quaternion.CreateFromAxisAngle(Vector3.UnitY, heading);
        if (_surgeHeight <= 0.25f)
        {
            for (int i = 0; i < LegCount; i++)
            {
                if (!_planted[i]) continue;
                Vector3 n = _neutralLocal[i];
                Vector3 hipLocal = new(MathF.Sign(n.X) * 0.5f * Deck.SizeX, 0f, n.Z);
                Vector3 hip = candidate + Vector3.Transform(hipLocal, yaw);
                if (Vector3.DistanceSquared(hip, _feet[i]) > reach * reach) { LastBlockReason = CrabBlockReason.LegReach; return false; }
            }
        }

        Vector3 delta = new(candidate.X - BodyCenter.X, 0f, candidate.Z - BodyCenter.Z);
        int now = MobilePlatformDynamics.CountHullOverlaps(Deck, world, Deck.Position, Deck.Orientation);
        int moved = MobilePlatformDynamics.CountHullOverlaps(Deck, world, Deck.Position + delta, Deck.Orientation);
        if (moved > now)
        {
            // Attempt smooth terrain step-up (1-2m slopes normally, taller cliffs during Space surge/step-up)
            float maxStepLift = _directJumpSurge
                ? MathF.Min(3.0f, 0.50f * LegLength)
                : MathF.Min(1.5f, 0.25f * LegLength);
            bool cleared = false;
            for (float lift = 0.5f; lift <= maxStepLift + 0.01f; lift += 0.5f)
            {
                int liftedOverlaps = MobilePlatformDynamics.CountHullOverlaps(
                    Deck, world, Deck.Position + delta + new Vector3(0f, lift, 0f), Deck.Orientation);
                if (liftedOverlaps <= now && FeetWithinReachAt(candidate + new Vector3(0f, lift, 0f), yaw, reach))
                {
                    requiredStepLiftY = lift;
                    cleared = true;
                    break;
                }
            }
            if (!cleared)
            {
                LastBlockReason = CrabBlockReason.DeckOverlap;
                return false;
            }
        }

        LastBlockReason = CrabBlockReason.None;
        return true;
    }

    private bool FeetWithinReachAt(Vector3 center, Quaternion yaw, float reach)
    {
        if (_surgeHeight > 0.25f) return true;
        float reachSq = reach * reach;
        for (int i = 0; i < LegCount; i++)
        {
            if (!_planted[i]) continue;
            Vector3 n = _neutralLocal[i];
            Vector3 hipLocal = new(MathF.Sign(n.X) * 0.5f * Deck.SizeX, 0f, n.Z);
            Vector3 hip = center + Vector3.Transform(hipLocal, yaw);
            if (Vector3.DistanceSquared(hip, _feet[i]) > reachSq) return false;
        }
        return true;
    }

    private bool HasGroundUnderBodyFootprint(IVoxelVolume world, Vector3 center)
    {
        float probeHipY = center.Y - _surgeHeight;
        if (TerrainTop(world, center.X, center.Z, probeHipY, out _)) return true;
        float hx = 0.45f * Deck.SizeX;
        float hz = 0.45f * Deck.SizeZ;
        return TerrainTop(world, center.X + hx, center.Z, probeHipY, out _)
            || TerrainTop(world, center.X - hx, center.Z, probeHipY, out _)
            || TerrainTop(world, center.X, center.Z + hz, probeHipY, out _)
            || TerrainTop(world, center.X, center.Z - hz, probeHipY, out _);
    }

    /// <summary>
    /// Validates whether the deck can rotate in place at <paramref name="center"/> without exceeding leg reach or deck collisions.
    /// </summary>
    private bool CanRotateTo(IVoxelVolume world, Vector3 center, float heading)
    {
        float reach = MaxLegReachRatio * LegLength * (_hasDirectSteer ? 1.15f : 1.0f);
        Quaternion yaw = Quaternion.CreateFromAxisAngle(Vector3.UnitY, heading);
        if (_surgeHeight <= 0.25f)
        {
            for (int i = 0; i < LegCount; i++)
            {
                if (!_planted[i]) continue;
                Vector3 n = _neutralLocal[i];
                Vector3 hipLocal = new(MathF.Sign(n.X) * 0.5f * Deck.SizeX, 0f, n.Z);
                Vector3 hip = center + Vector3.Transform(hipLocal, yaw);
                if (Vector3.DistanceSquared(hip, _feet[i]) > reach * reach) { LastBlockReason = CrabBlockReason.LegReach; return false; }
            }
        }
        int now = MobilePlatformDynamics.CountHullOverlaps(Deck, world, Deck.Position, Deck.Orientation);
        if (now > 0)
        {
            Quaternion tilt = Quaternion.CreateFromAxisAngle(Vector3.UnitY, heading - Heading);
            Quaternion qRot = Quaternion.Normalize(tilt * Deck.Orientation);
            Vector3 localCenter = new(0.5f * Deck.SizeX, 0f, 0.5f * Deck.SizeZ);
            Vector3 posRot = center - Vector3.Transform(localCenter, qRot);
            int rotated = MobilePlatformDynamics.CountHullOverlaps(Deck, world, posRot, qRot);
            if (rotated > now) { LastBlockReason = CrabBlockReason.DeckOverlap; return false; }
        }
        return true;
    }

    /// <summary>Stops the walk. Swinging feet finish their step and plant; the deck stays on the planted feet.</summary>
    public void Halt()
    {
        HasGoal = false;
        _bodyVelXZ = Vector2.Zero;
        _yawVel = 0f;
    }

    /// <summary>Top face of the terrain in the column (x, z), searched from 1 leg length above to 3 below <paramref name="hipY"/>.</summary>
    public bool TryGetTerrainTop(IVoxelVolume world, float x, float z, float hipY, out float top) => TerrainTop(world, x, z, hipY, out top);

    /// <summary>Advances the crab one 60 Hz tick. Returns true when the crab is at its goal.</summary>
    public bool Step(IVoxelVolume world)
    {
        ArgumentNullException.ThrowIfNull(world);
        _tick++;

        // --- Per-foot contact, surface normal & Coulomb traction evaluation ---
        EvaluateAllFeetContact(world, allowRecoverySwing: true);

        // --- Space jump/surge & step-up boost integration ---
        if (_hasDirectSteer && _directJumpSurge)
        {
            if (!_prevDirectJumpSurge && _surgeHeight < 0.25f && PlantedFootCount >= 2)
            {
                float jumpHeight = Math.Clamp(0.30f * LegLength, 1.5f, 3.2f);
                _surgeVelY = MathF.Sqrt(2f * _settings.GravityMs2 * jumpHeight);
            }
            float climbClearance = MathF.Min(1.8f, 0.22f * LegLength);
            _stepClearanceBoost = MathF.Max(_stepClearanceBoost, climbClearance);
        }
        else if (_stepClearanceBoost > 0f)
        {
            _stepClearanceBoost = MathF.Max(0f, _stepClearanceBoost - 3.5f * Dt);
        }
        _prevDirectJumpSurge = _hasDirectSteer && _directJumpSurge;

        if (_surgeHeight > 0f || _surgeVelY > 0f)
        {
            if (_surgeVelY > 0f)
            {
                int nowOverlaps = MobilePlatformDynamics.CountHullOverlaps(Deck, world, Deck.Position, Deck.Orientation);
                float testDy = MathF.Max(0.25f, _surgeVelY * Dt);
                int upOverlaps = MobilePlatformDynamics.CountHullOverlaps(Deck, world, Deck.Position + new Vector3(0f, testDy, 0f), Deck.Orientation);
                if (upOverlaps > nowOverlaps)
                {
                    _surgeVelY = 0f;
                }
            }
            float effGravity = (_hasDirectSteer && _directJumpSurge) ? 0.75f * _settings.GravityMs2 : _settings.GravityMs2;
            _surgeVelY -= effGravity * Dt;
            _surgeHeight += _surgeVelY * Dt;
            if (_surgeHeight <= 0f)
            {
                _surgeHeight = 0f;
                _surgeVelY = 0f;
            }
        }

        bool wantsDirectTurn = _hasDirectSteer && _directHasTargetHeading && MathF.Abs(WrapAngle(_directTargetHeading - Heading)) > 0.03f;
        bool hasDirectMove = _directHas2DMove
            ? (_directMoveXZ.LengthSquared() > 1e-4f || _directJumpSurge)
            : (MathF.Abs(_directThrottle) > 0.01f || MathF.Abs(_directTurnInput) > 0.01f);
        bool activeDrive = _hasDirectSteer
            ? (hasDirectMove || wantsDirectTurn)
            : (HasGoal && !Arrived);

        // --- Body travel & traction-modulated velocity integration ---
        Vector2 desiredVelXZ = Vector2.Zero;
        float footRadius = 0.5f * MathF.Sqrt((Deck.SizeX * Deck.SizeX) + (Deck.SizeZ * Deck.SizeZ)) + (0.5f * LegLength);
        float baseTurnRate = Speed / MathF.Max(0.5f, footRadius);
        float maxTurnRate = _hasDirectSteer ? MathF.Max(baseTurnRate * 5.0f, 2.2f) : baseTurnRate;
        float targetYawRate = 0f;

        if (_hasDirectSteer)
        {
            if (_directHas2DMove)
            {
                float speedMul = _directSpeedScale;
                if (_directJumpSurge) speedMul = MathF.Max(speedMul, 1.25f);
                desiredVelXZ = _directMoveXZ * (Speed * speedMul);
                float diff = WrapAngle(_directTargetHeading - Heading);
                targetYawRate = MathF.Abs(diff) > 0.005f
                    ? Math.Clamp(diff * 8.0f, -maxTurnRate, maxTurnRate)
                    : 0f;
            }
            else if (_directHasTargetHeading)
            {
                float diff = WrapAngle(_directTargetHeading - Heading);
                targetYawRate = MathF.Abs(diff) > 0.005f
                    ? Math.Clamp(diff * 8.0f, -maxTurnRate, maxTurnRate)
                    : 0f;
                float alignScale = Math.Clamp(MathF.Cos(diff), 0.20f, 1f);
                Vector2 fwdXZ = new(MathF.Sin(Heading), MathF.Cos(Heading));
                desiredVelXZ = fwdXZ * (_directThrottle * Speed * alignScale);
            }
            else
            {
                targetYawRate = _directTurnInput * maxTurnRate;
                Vector2 fwdXZ = new(MathF.Sin(Heading), MathF.Cos(Heading));
                desiredVelXZ = fwdXZ * (_directThrottle * Speed);
            }
        }
        else if (HasGoal && !Arrived)
        {
            var toGoal = new Vector2(Goal.X - BodyCenter.X, Goal.Z - BodyCenter.Z);
            float dist = toGoal.Length();
            if (dist <= ArrivalRadius)
            {
                Arrived = true;
                activeDrive = false;
            }
            else
            {
                float wanted = MathF.Atan2(toGoal.X, toGoal.Y);
                float diff = WrapAngle(wanted - Heading);
                targetYawRate = Math.Clamp(diff / Dt, -maxTurnRate, maxTurnRate);
                // Smoothly prioritize turning when goal is far off-bow instead of side-ramming obstacles
                float alignScale = MathF.Abs(diff) > 0.55f ? Math.Clamp(MathF.Cos(diff), 0.12f, 1f) : Math.Clamp(MathF.Cos(diff), 0.35f, 1f);
                Vector2 fwdXZ = new(MathF.Sin(Heading), MathF.Cos(Heading));
                desiredVelXZ = fwdXZ * (Speed * alignScale);
            }
        }

        // Traction & planted-foot support scaling (preserve airborne momentum during jump surges)
        float tractionAuthority;
        if (_surgeHeight > 0.15f)
        {
            tractionAuthority = 0.5f;
            float airAlpha = Math.Clamp(3.5f * Dt, 0f, 1f);
            _bodyVelXZ = Vector2.Lerp(_bodyVelXZ, desiredVelXZ, airAlpha);
            float yawAlpha = Math.Clamp(10f * Dt, 0f, 1f);
            _yawVel += (targetYawRate - _yawVel) * yawAlpha;
        }
        else if (PlantedFootCount < 2)
        {
            tractionAuthority = 0f;
            float damp = MathF.Exp(-10f * Dt);
            _bodyVelXZ *= damp;
            _yawVel *= damp;
            if (_bodyVelXZ.LengthSquared() < 1e-4f) _bodyVelXZ = Vector2.Zero;
        }
        else
        {
            float supportFactor = PlantedFootCount == 2 ? 0.55f : 1.0f;
            tractionAuthority = supportFactor * Math.Clamp(0.25f + 0.75f * MeanTraction01, 0.25f, 1f);

            float accelRate = activeDrive ? (10f * Math.Max(0.35f, MeanTraction01)) : 12f;
            float alpha = Math.Clamp(accelRate * Dt, 0f, 1f);
            Vector2 targetVel = desiredVelXZ * tractionAuthority;
            _bodyVelXZ = Vector2.Lerp(_bodyVelXZ, targetVel, alpha);

            // Downslope Coulomb slip if mean traction drops near friction cone limit while on a steep slope
            if (MeanTraction01 < 0.20f && (_slopeX * _slopeX + _slopeZ * _slopeZ) > 0.04f)
            {
                Vector2 downslope = new Vector2(_slopeX, _slopeZ);
                float slipScale = (0.20f - MeanTraction01) * 2.5f * Speed * Dt;
                _bodyVelXZ += downslope * (-slipScale);
            }

            float yawAlpha = Math.Clamp(12f * Math.Max(0.35f, MeanTraction01) * Dt, 0f, 1f);
            _yawVel += (targetYawRate * Math.Clamp(0.4f + 0.6f * tractionAuthority, 0.45f, 1f) - _yawVel) * yawAlpha;
            if (!activeDrive && _bodyVelXZ.LengthSquared() < 1e-4f) _bodyVelXZ = Vector2.Zero;
        }

        float nextHeading = WrapAngle(Heading + _yawVel * Dt);
        if (MathF.Abs(_yawVel) > 1e-5f && CanRotateTo(world, BodyCenter, nextHeading))
        {
            Heading = nextHeading;
        }
        else
        {
            nextHeading = Heading;
        }

        if (_bodyVelXZ.LengthSquared() > 1e-6f)
        {
            Vector3 candidate = BodyCenter + new Vector3(_bodyVelXZ.X * Dt, 0f, _bodyVelXZ.Y * Dt);
            if (CanTravelTo(world, candidate, Heading, out float stepLiftY))
            {
                if (stepLiftY > 0f)
                {
                    _stepClearanceBoost = MathF.Max(_stepClearanceBoost, stepLiftY);
                    candidate.Y += MathF.Min(stepLiftY, 0.5f);
                }
                BodyCenter = candidate;
                Blocked = false;
                BlockedTicks = 0;
            }
            else
            {
                // Try sliding along X or Z axis when grazing a cliff face before declaring blocked
                bool movedSlide = false;
                if (LastBlockReason == CrabBlockReason.DeckOverlap)
                {
                    float minSlideSpeed = _hasDirectSteer ? (0.05f * Speed) : (0.25f * Speed);
                    float slideScale = _hasDirectSteer ? 0.75f : 0.65f;
                    Vector3 slideX = BodyCenter + new Vector3(_bodyVelXZ.X * Dt * slideScale, 0f, 0f);
                    Vector3 slideZ = BodyCenter + new Vector3(0f, 0f, _bodyVelXZ.Y * Dt * slideScale);
                    bool tryXFirst = MathF.Abs(_bodyVelXZ.X) >= MathF.Abs(_bodyVelXZ.Y);
                    if (tryXFirst)
                    {
                        if (MathF.Abs(_bodyVelXZ.X) > minSlideSpeed && CanTravelTo(world, slideX, Heading, out float liftX))
                        {
                            if (liftX > 0f) { _stepClearanceBoost = MathF.Max(_stepClearanceBoost, liftX); slideX.Y += MathF.Min(liftX, 0.5f); }
                            BodyCenter = slideX;
                            _bodyVelXZ = new Vector2(_bodyVelXZ.X * slideScale, 0f);
                            movedSlide = true;
                        }
                        else if (_hasDirectSteer && MathF.Abs(_bodyVelXZ.Y) > minSlideSpeed && CanTravelTo(world, slideZ, Heading, out float liftZ))
                        {
                            if (liftZ > 0f) { _stepClearanceBoost = MathF.Max(_stepClearanceBoost, liftZ); slideZ.Y += MathF.Min(liftZ, 0.5f); }
                            BodyCenter = slideZ;
                            _bodyVelXZ = new Vector2(0f, _bodyVelXZ.Y * slideScale);
                            movedSlide = true;
                        }
                    }
                    else
                    {
                        if (MathF.Abs(_bodyVelXZ.Y) > minSlideSpeed && CanTravelTo(world, slideZ, Heading, out float liftZ))
                        {
                            if (liftZ > 0f) { _stepClearanceBoost = MathF.Max(_stepClearanceBoost, liftZ); slideZ.Y += MathF.Min(liftZ, 0.5f); }
                            BodyCenter = slideZ;
                            _bodyVelXZ = new Vector2(0f, _bodyVelXZ.Y * slideScale);
                            movedSlide = true;
                        }
                        else if (_hasDirectSteer && MathF.Abs(_bodyVelXZ.X) > minSlideSpeed && CanTravelTo(world, slideX, Heading, out float liftX))
                        {
                            if (liftX > 0f) { _stepClearanceBoost = MathF.Max(_stepClearanceBoost, liftX); slideX.Y += MathF.Min(liftX, 0.5f); }
                            BodyCenter = slideX;
                            _bodyVelXZ = new Vector2(_bodyVelXZ.X * slideScale, 0f);
                            movedSlide = true;
                        }
                    }
                }

                if (!movedSlide)
                {
                    // Smooth velocity damping rather than rigid binary snap
                    _bodyVelXZ *= MathF.Exp(-12f * Dt);
                    if (_bodyVelXZ.LengthSquared() < 1e-4f) _bodyVelXZ = Vector2.Zero;
                    Blocked = true;
                    BlockedTicks++;
                }
                else
                {
                    Blocked = false;
                    BlockedTicks = 0;
                }
            }
        }
        else
        {
            if (activeDrive && PlantedFootCount < 2 && _surgeHeight <= 0.15f)
            {
                Blocked = true;
                BlockedTicks++;
            }
            else if (!activeDrive)
            {
                Blocked = false;
                BlockedTicks = 0;
            }
        }

        _swingFoundNoGround = false;
        bool isTurning = MathF.Abs(_yawVel) > 0.05f || MathF.Abs(targetYawRate) > 0.05f;
        bool walking = activeDrive || _bodyVelXZ.LengthSquared() > 0.04f || isTurning;

        // --- Gait & smooth stride recovery ---
        float duty = _settings.DutyFactor;
        float swingSeconds = MathF.Max(Dt, _swingSeconds);
        float maxReach = MaxLegReachRatio * LegLength;
        float stretchRatio = (isTurning || _directHas2DMove) ? 0.78f : 0.88f;
        float recoveryReachSq = (stretchRatio * maxReach) * (stretchRatio * maxReach);
        float idleRecoverySq = (0.65f * StrideLength) * (0.65f * StrideLength);
        int minSupportFeet = Math.Max(2, (LegCount / 2) - 1);
        int currentPlanted = PlantedFootCount;
        float groundProbeHipY = BodyCenter.Y - _surgeHeight;

        for (int i = 0; i < LegCount; i++)
        {
            float phase = Frac((float)(_tick % (ulong)CycleTicks) / CycleTicks + _phaseOffset[i]);
            bool stance = phase < duty;
            if (_planted[i])
            {
                Vector3 hip = HipWorld(i);
                bool overstretched = Vector3.DistanceSquared(hip, _feet[i]) > recoveryReachSq;
                bool idleMisaligned = !walking && (HasGoal || _hasDirectSteer) &&
                    Vector3.DistanceSquared(_feet[i], NeutralWorld(i, BodyCenter)) > idleRecoverySq;
                bool scheduledLift = walking && !stance;

                if (!overstretched && !idleMisaligned && !scheduledLift) continue;
                // Preserve stance stability: never drop below minimum planted support unless a leg is overstretched
                if (!overstretched && currentPlanted <= minSupportFeet) continue;

                // Lift-off: predict landing ahead along actual 2D velocity (or desired 2D velocity) + angular turn lead
                Vector3 velLead = _bodyVelXZ.LengthSquared() > 0.04f
                    ? new Vector3(_bodyVelXZ.X, 0f, _bodyVelXZ.Y)
                    : (activeDrive
                        ? new Vector3(desiredVelXZ.X, 0f, desiredVelXZ.Y)
                        : Vector3.Zero);
                float predictedHeading = WrapAngle(Heading + (_yawVel * swingSeconds * 0.65f));
                Vector3 predicted = overstretched
                    ? BodyCenter + velLead * (0.35f * swingSeconds)
                    : BodyCenter + velLead * swingSeconds + (velLead.LengthSquared() > 0.01f ? Vector3.Normalize(velLead) * (0.5f * StrideLength) : Vector3.Zero);
                Vector3 n = NeutralWorld(i, predicted, predictedHeading);
                if (!TerrainTop(world, n.X, n.Z, groundProbeHipY, out float top))
                {
                    // Fallback closer to neutral hip and tight body edge before reporting no ground
                    Vector3 fallbackN = NeutralWorld(i, BodyCenter, predictedHeading);
                    if (!TerrainTop(world, fallbackN.X, fallbackN.Z, groundProbeHipY, out top))
                    {
                        Vector3 tightN = 0.5f * (BodyCenter + fallbackN);
                        if (!TerrainTop(world, tightN.X, tightN.Z, groundProbeHipY, out top))
                        {
                            _swingFoundNoGround = true;
                            continue;
                        }
                        n = tightN;
                    }
                    else
                    {
                        n = fallbackN;
                    }
                }
                _swingFrom[i] = _feet[i];
                _swingTo[i] = new Vector3(n.X, top, n.Z);
                _swingElapsed[i] = 0f;
                _planted[i] = false;
                currentPlanted = Math.Max(0, currentPlanted - 1);
            }
            else
            {
                _swingElapsed[i] += Dt;
                float u = Math.Clamp(_swingElapsed[i] / swingSeconds, 0f, 1f);
                if (u >= 0.999f)
                {
                    if (TerrainTop(world, _swingTo[i].X, _swingTo[i].Z, groundProbeHipY, out float finalTop))
                    {
                        _feet[i] = new Vector3(_swingTo[i].X, finalTop, _swingTo[i].Z);
                    }
                    else
                    {
                        _feet[i] = _swingTo[i];
                    }
                    _planted[i] = true;
                    _swingElapsed[i] = 0f;
                    currentPlanted++;
                }
                else
                {
                    float s = u * u * (3f - 2f * u);
                    Vector3 p = Vector3.Lerp(_swingFrom[i], _swingTo[i], s);
                    p.Y += MathF.Sin(MathF.PI * u) * SwingLiftFraction * LegLength + (0.35f * _surgeHeight);
                    _feet[i] = p;
                }
            }
        }

        EvaluateAllFeetContact(world, allowRecoverySwing: false);
        FitBody(applyToDeckTwice: false);
        return Arrived;
    }

    private void EvaluateAllFeetContact(IVoxelVolume world, bool allowRecoverySwing)
    {
        int planted = 0;
        float tractionSum = 0f;
        const float normalProbeSpan = 2.0f;

        for (int i = 0; i < LegCount; i++)
        {
            if (!_planted[i])
            {
                _footGrounded[i] = false;
                _footTraction[i] = 0f;
                _footNormals[i] = Vector3.UnitY;
                continue;
            }

            Vector3 f = _feet[i];
            int fx = (int)MathF.Floor(f.X);
            int fy = (int)MathF.Round(f.Y);
            int fz = (int)MathF.Floor(f.Z);

            Voxel below = world.GetVoxel(fx, fy - 1, fz);
            Voxel atFoot = world.GetVoxel(fx, fy, fz);
            bool validContact = below.IsSolid && !atFoot.IsSolid;
            _footGrounded[i] = validContact;

            if (!validContact)
            {
                _footTraction[i] = 0f;
                _footNormals[i] = Vector3.UnitY;
                if (allowRecoverySwing)
                {
                    // Ground under planted foot disappeared (mined/collapsed) -> smooth recovery swing
                    Vector3 n = NeutralWorld(i, BodyCenter);
                    float targetX = f.X, targetZ = f.Z, targetY = f.Y;
                    if (TerrainTop(world, f.X, f.Z, BodyCenter.Y, out float dropTop))
                    {
                        targetY = dropTop;
                    }
                    else if (TerrainTop(world, n.X, n.Z, BodyCenter.Y, out float neutralTop))
                    {
                        targetX = n.X;
                        targetZ = n.Z;
                        targetY = neutralTop;
                    }
                    _swingFrom[i] = f;
                    _swingTo[i] = new Vector3(targetX, targetY, targetZ);
                    _swingElapsed[i] = 0f;
                    _planted[i] = false;
                }
                continue;
            }

            // Sample local surface normal at stride-pad scale (±2m) so 1m voxel stairs reflect true terrain slope
            float hpx = TerrainTop(world, f.X + normalProbeSpan, f.Z, f.Y + LegLength * 0.5f, out float tpx) ? tpx : f.Y;
            float hnx = TerrainTop(world, f.X - normalProbeSpan, f.Z, f.Y + LegLength * 0.5f, out float tnx) ? tnx : f.Y;
            float hpz = TerrainTop(world, f.X, f.Z + normalProbeSpan, f.Y + LegLength * 0.5f, out float tpz) ? tpz : f.Y;
            float hnz = TerrainTop(world, f.X, f.Z - normalProbeSpan, f.Y + LegLength * 0.5f, out float tnz) ? tnz : f.Y;

            float dSlopeX = (hpx - hnx) / (2f * normalProbeSpan);
            float dSlopeZ = (hpz - hnz) / (2f * normalProbeSpan);
            Vector3 normal = Vector3.Normalize(new Vector3(-dSlopeX, 1f, -dSlopeZ));
            _footNormals[i] = normal;

            float mu = ComputeSurfaceFriction(below, atFoot.IsFluid);
            float cosTheta = Math.Clamp(normal.Y, 0.05f, 1f);
            float tanTheta = MathF.Sqrt(MathF.Max(0f, 1f - cosTheta * cosTheta)) / cosTheta;
            float coulombReserve = Math.Clamp(1f - (tanTheta / MathF.Max(mu, 0.05f)), 0f, 1f);
            // Hooked crab dactyl claws maintain mechanical grip on rocky/earthy 1:1 voxel stairs (except slick ice/fluid)
            if (below.Material != MaterialId.SolidIce && !atFoot.IsFluid)
            {
                coulombReserve = MathF.Max(coulombReserve, 0.38f);
            }
            float materialGrip = Math.Clamp(mu / 0.65f, 0.18f, 1f);
            float traction = Math.Clamp(cosTheta * coulombReserve * materialGrip, 0f, 1f);

            _footTraction[i] = traction;
            planted++;
            tractionSum += traction;
        }

        PlantedFootCount = planted;
        MeanTraction01 = planted > 0 ? tractionSum / planted : 0f;
    }

    private static float ComputeSurfaceFriction(in Voxel groundVoxel, bool submergedInFluid)
    {
        float mu = groundVoxel.Material switch
        {
            MaterialId.SolidIce => 0.20f,
            MaterialId.SolidSnow => 0.35f,
            MaterialId.SoilSand or MaterialId.SoilClay or MaterialId.SoilSilt => 0.55f,
            _ => MaterialRegistry.GetProperties(groundVoxel.Material).Category switch
            {
                MaterialCategory.Soil => 0.72f,
                MaterialCategory.Organic => 0.78f,
                MaterialCategory.Metal => 0.75f,
                _ => 0.88f
            }
        };
        if (submergedInFluid) mu *= 0.65f;
        return mu;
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

        // The body follows the foot plane as a critically damped spring, fast enough to climb 1-2m voxel stairs without
        // clipping while keeping position and velocity continuous so riders stay planted on the deck.
        float baseTargetY = a + _settings.BodyClearanceRatio * LegLength;
        if (_hasPrevBaseTargetY && _surgeHeight > 0f && baseTargetY > _prevBaseTargetY)
        {
            _surgeHeight = MathF.Max(0f, _surgeHeight - (baseTargetY - _prevBaseTargetY));
        }
        _prevBaseTargetY = baseTargetY;
        _hasPrevBaseTargetY = true;
        float targetY = baseTargetY + _surgeHeight + _stepClearanceBoost;
        if (applyToDeckTwice)
        {
            _slopeX = slopeX;
            _slopeZ = slopeZ;
            BodyCenter = new Vector3(BodyCenter.X, targetY, BodyCenter.Z);
        }
        else
        {
            // The semi-implicit spring is stable for w·Dt ≤ 1: limit w to 0.35 / Dt.
            float w = Math.Clamp(4.0f / MathF.Max(0.1f, _swingSeconds), 3.5f, 0.35f / Dt);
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

    private Vector3 NeutralWorld(int leg, Vector3 center) => NeutralWorld(leg, center, Heading);

    private Vector3 NeutralWorld(int leg, Vector3 center, float heading)
    {
        Quaternion yaw = Quaternion.CreateFromAxisAngle(Vector3.UnitY, heading);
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
