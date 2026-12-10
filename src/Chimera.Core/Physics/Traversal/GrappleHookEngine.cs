using System;
using System.Numerics;
using Chimera.Core.Macro.Materials;
using Chimera.Core.MathEngine;
using Chimera.Core.Voxels;

namespace Chimera.Core.Physics.Traversal;

/// <summary>
/// Tuning values of the grapple hook and the rope. All values come from sliders 950 to 962.
/// </summary>
public readonly struct GrappleSettings
{
    /// <summary>Mass of the hook, kg.</summary>
    public float HookMassKg { get; init; }
    /// <summary>Speed of the hook relative to the hand at the throw, m/s.</summary>
    public float LaunchSpeedMs { get; init; }
    /// <summary>Full length of the rope, m.</summary>
    public float MaxRopeLengthM { get; init; }
    /// <summary>Tension at which the rope breaks, N.</summary>
    public float RopeBreakingStrengthN { get; init; }
    /// <summary>Width of one hook tine, m.</summary>
    public float TineWidthM { get; init; }
    /// <summary>Tangent of the half angle of the tine wedge.</summary>
    public float TineWedgeSlope { get; init; }
    /// <summary>Length of a tine: the deepest bite, m.</summary>
    public float TineLengthM { get; init; }
    /// <summary>Number of tines that bear on the material when the rope pulls.</summary>
    public float TineCount { get; init; }
    /// <summary>Smallest tine depth that holds the hook, m. A shallower impact bounces.</summary>
    public float MinBiteDepthM { get; init; }
    /// <summary>Fraction of the normal speed that the hook keeps when it bounces.</summary>
    public float BounceRestitution { get; init; }
    /// <summary>Power of the arms on the rope, W. Reel speed = power / tension.</summary>
    public float ArmPowerW { get; init; }
    /// <summary>Fastest hand-over-hand rope speed, m/s.</summary>
    public float MaxHandSpeedMs { get; init; }
    /// <summary>Drag coefficient times the frontal area of the hook, m^2.</summary>
    public float HookDragAreaM2 { get; init; }
    /// <summary>Strain of the rope at its breaking load (stretch / length). Sets the rope stiffness.</summary>
    public float RopeStretchAtBreak { get; init; }

    public static GrappleSettings Default { get; } = FromBank(new ContinuousParameterBank());

    public static GrappleSettings FromBank(ContinuousParameterBank bank)
    {
        ArgumentNullException.ThrowIfNull(bank);
        return new GrappleSettings
        {
            HookMassKg = bank.GetSliderValue(SliderId.GrappleHookMass),
            LaunchSpeedMs = bank.GetSliderValue(SliderId.GrappleLaunchSpeed),
            MaxRopeLengthM = bank.GetSliderValue(SliderId.GrappleMaxRopeLength),
            RopeBreakingStrengthN = bank.GetSliderValue(SliderId.GrappleRopeBreakingStrength),
            TineWidthM = bank.GetSliderValue(SliderId.GrappleTineWidth),
            TineWedgeSlope = bank.GetSliderValue(SliderId.GrappleTineWedgeSlope),
            TineLengthM = bank.GetSliderValue(SliderId.GrappleTineLength),
            TineCount = bank.GetSliderValue(SliderId.GrappleTineCount),
            MinBiteDepthM = bank.GetSliderValue(SliderId.GrappleMinBiteDepth),
            BounceRestitution = bank.GetSliderValue(SliderId.GrappleBounceRestitution),
            ArmPowerW = bank.GetSliderValue(SliderId.GrappleArmPower),
            MaxHandSpeedMs = bank.GetSliderValue(SliderId.GrappleMaxHandSpeed),
            HookDragAreaM2 = bank.GetSliderValue(SliderId.GrappleHookDragArea),
            RopeStretchAtBreak = bank.GetSliderValue(SliderId.GrappleRopeStretchAtBreak),
        };
    }
}

/// <summary>The stage of the hook and the rope.</summary>
public enum GrapplePhase : byte
{
    Stowed = 0,
    InFlight = 1,
    Anchored = 2,
}

/// <summary>A change that happened in one tick. The game shows it as a chat line.</summary>
public enum GrappleEvent : byte
{
    None = 0,
    /// <summary>The hook bit into a solid voxel and holds.</summary>
    Bit = 1,
    /// <summary>The hook hit a voxel but did not bite: it bounced off.</summary>
    Bounced = 2,
    /// <summary>The rope paid out to full length: the hook stops and falls.</summary>
    RopeAtFullLength = 3,
    /// <summary>The hook came to rest without a hold.</summary>
    Missed = 4,
    /// <summary>The rope tension was more than the hold strength of the anchor.</summary>
    AnchorTornOut = 5,
    /// <summary>The rope tension was more than the breaking strength of the rope.</summary>
    RopeBroke = 6,
    /// <summary>A solid voxel came between the anchor and the body: the rope jerked the hook free.</summary>
    RopeSnaggedOnTerrain = 7,
    /// <summary>The rope became taut.</summary>
    RopeTaut = 8,
    /// <summary>The voxel that held the hook is gone (mined or collapsed): the hook falls free.</summary>
    AnchorLost = 9,
}

/// <summary>Rope command of the Hero: reel in, hold, or pay out.</summary>
public enum RopeCommand : sbyte
{
    ReelIn = -1,
    Hold = 0,
    PayOut = 1,
}

/// <summary>
/// State of one grapple hook and its rope. Unmanaged; zero heap allocation.
/// The hook flight reuses <see cref="CrossbowBoltState"/> (drag, gravity and swept voxel ray).
/// The rope reuses <see cref="PhysicalGrappleJoint"/> as the record of rope length (RestDistanceMeters),
/// breaking strength (MaxTensionBreakForce) and tension (CurrentTensionMagnitude).
/// </summary>
public struct GrappleHookState
{
    public CrossbowBoltState Hook;
    public PhysicalGrappleJoint Rope;
    public GrapplePhase Phase;
    public RopeCommand Command;
    public bool RopeTaut;
    public bool ReachedFullLength;
    public Vector3 Anchor;
    public Vector3 AnchorNormal;
    public MaterialId AnchorMaterial;
    public float BiteDepthM;
    public float HoldStrengthN;
    public float LastTensionN;
    /// <summary>The rope bends over one terrain edge (one wrap point only; no second wrap).</summary>
    public bool HasWrap;
    /// <summary>The terrain edge where the rope bends, just outside the solid voxels.</summary>
    public Vector3 WrapPoint;
    /// <summary>Rope length from the anchor to the wrap point, m.</summary>
    public float WrapSegmentM;

    public readonly bool IsAnchored => Phase == GrapplePhase.Anchored;
}

/// <summary>
/// Grapple hook flight, bite, rope swing and reel for a <see cref="KinematicBodyState"/>.
/// Fixed 60 Hz ticks. Zero heap allocation. The body still moves only through <see cref="AabbVoxelCollider.Step"/>.
/// The rope does not wrap around terrain: if a solid voxel blocks the straight line from the anchor
/// to a taut body, the rope jerks the hook free (event <see cref="GrappleEvent.RopeSnaggedOnTerrain"/>).
/// </summary>
public static class GrappleHookEngine
{
    /// <summary>Length of one 60 Hz tick, s.</summary>
    public const float TickSeconds = 1f / 60f;

    /// <summary>Kilopascal to pascal (SI).</summary>
    private const float PascalsPerKilopascal = 1000f;

    /// <summary>Offset out of a surface so that a ray does not start inside the voxel, m (numeric margin).</summary>
    private const float SurfaceOffsetM = 0.02f;

    /// <summary>Depth behind the anchor surface where the anchor voxel is read, m (inside the voxel; numeric probe).</summary>
    private const float AnchorProbeDepthM = 0.05f;

    /// <summary>Throws the hook from the hand along the aim. The hook velocity adds the hand (body) velocity.</summary>
    public static void Throw(ref GrappleHookState state, Vector3 handPosition, Vector3 aimDirection, Vector3 bodyVelocity, in GrappleSettings settings)
    {
        Vector3 aim = aimDirection.LengthSquared() > 1e-8f ? Vector3.Normalize(aimDirection) : -Vector3.UnitY;
        var hook = new CrossbowBoltState(0, handPosition, bodyVelocity + aim * settings.LaunchSpeedMs, settings.HookMassKg, MaterialId.MetalSteel, MaterialId.MetalSteel);
        // The hook is not a bolt: Cd * A is one slider value.
        hook.DragCoefficient = 1f;
        hook.CrossSectionalAreaM2 = settings.HookDragAreaM2;

        state = default;
        state.Hook = hook;
        state.Rope = new PhysicalGrappleJoint(0, 0, 0, 0, restDistanceMeters: settings.MaxRopeLengthM, maxTensionBreakForce: settings.RopeBreakingStrengthN);
        state.Phase = GrapplePhase.InFlight;
    }

    /// <summary>Lets go of the rope. The hook stays where it is; the rope no longer acts on the body.</summary>
    public static void Release(ref GrappleHookState state)
    {
        state.Phase = GrapplePhase.Stowed;
        state.HasWrap = false;
        state.Rope.IsActive = 0;
        state.RopeTaut = false;
        state.LastTensionN = 0f;
    }

    /// <summary>
    /// Bite rule. The normal impact energy crushes a wedge crater: E = H * w * s * d^2
    /// (H = hardness of the material, w = tine width, s = wedge slope, d = depth).
    /// The hook holds if d is at least the minimum bite depth. The hold (pull-out) force is the
    /// compressive strength of the material on the bearing face of the tines: F = Yc * w * d * n.
    /// A shallow angle gives a small normal energy, so the hook bounces.
    /// </summary>
    public static bool EvaluateBite(MaterialId material, Vector3 impactVelocity, Vector3 surfaceNormal, in GrappleSettings settings, out float depthM, out float holdStrengthN)
    {
        depthM = 0f;
        holdStrengthN = 0f;
        float normalSpeed = -Vector3.Dot(impactVelocity, surfaceNormal);
        if (normalSpeed <= 0f || !MaterialRegistry.TryGetProperties(material, out var props)) return false;

        float normalEnergyJ = 0.5f * settings.HookMassKg * normalSpeed * normalSpeed;
        float hardnessPa = props.Hardness * PascalsPerKilopascal;
        depthM = MathF.Min(settings.TineLengthM, MathF.Sqrt(normalEnergyJ / (hardnessPa * settings.TineWidthM * settings.TineWedgeSlope)));
        if (depthM < settings.MinBiteDepthM) return false;

        holdStrengthN = props.CompressiveYield * PascalsPerKilopascal * settings.TineWidthM * depthM * settings.TineCount;
        return true;
    }

    /// <summary>
    /// Advances a hook in flight by one tick. The flight uses the crossbow drag and gravity rule
    /// and its swept voxel ray, so the hook cannot pass through a thin wall.
    /// </summary>
    public static GrappleEvent StepHook(ref GrappleHookState state, IVoxelVolume world, Vector3 handPosition, in GrappleSettings settings)
    {
        if (state.Phase != GrapplePhase.InFlight) return GrappleEvent.None;

        Vector3 velocityBefore = state.Hook.Velocity;
        CrossbowBallisticEngine.StepBoltSimulation(ref state.Hook, world, TickSeconds, out bool impact, out VoxelRaycastHit hit);

        if (impact)
        {
            MaterialId material = hit.Voxel.Material;
            if (EvaluateBite(material, velocityBefore, hit.Normal, settings, out float depth, out float hold))
            {
                state.Phase = GrapplePhase.Anchored;
                state.Anchor = state.Hook.Position;
                state.AnchorNormal = hit.Normal;
                state.AnchorMaterial = material;
                state.BiteDepthM = depth;
                state.HoldStrengthN = hold;
                state.Rope.RestDistanceMeters = MathF.Min(settings.MaxRopeLengthM, MathF.Max(0.01f, Vector3.Distance(state.Anchor, handPosition)));
                state.Rope.IsActive = 1;
                return GrappleEvent.Bit;
            }

            // Bounce: the normal speed reverses with the restitution; the tangential speed stays.
            float vn = Vector3.Dot(velocityBefore, hit.Normal);
            Vector3 bounced = velocityBefore - (1f + settings.BounceRestitution) * vn * hit.Normal;
            float outSpeed = Vector3.Dot(bounced, hit.Normal);
            state.Hook.Position += hit.Normal * SurfaceOffsetM;
            // If one tick of gravity cancels the rebound, the hook lies on the surface.
            if (outSpeed < CrossbowBallisticEngine.StandardGravity * TickSeconds * 2f && hit.Normal.Y > 0.5f)
            {
                state.Hook.Velocity = Vector3.Zero;
                if (TryCatchLedgeLip(ref state, world, in hit, handPosition, in settings)) return GrappleEvent.Bit;
                state.Phase = GrapplePhase.Stowed;
                return GrappleEvent.Missed;
            }

            state.Hook.Velocity = bounced;
            state.Hook.Flags = 0x01; // in flight again
            return GrappleEvent.Bounced;
        }

        if (!state.Hook.IsInFlight)
        {
            state.Phase = GrapplePhase.Stowed;
            return GrappleEvent.Missed;
        }

        // The rope pays out as the hook flies. At full length the outward speed stops and the hook falls.
        Vector3 fromHand = state.Hook.Position - handPosition;
        float dist = fromHand.Length();
        if (dist >= settings.MaxRopeLengthM && dist > 1e-4f)
        {
            Vector3 u = fromHand / dist;
            state.Hook.Position = handPosition + u * settings.MaxRopeLengthM;
            float vr = Vector3.Dot(state.Hook.Velocity, u);
            if (vr > 0f) state.Hook.Velocity -= vr * u;
            if (!state.ReachedFullLength)
            {
                state.ReachedFullLength = true;
                return GrappleEvent.RopeAtFullLength;
            }
        }

        return GrappleEvent.None;
    }

    /// <summary>
    /// Ledge rule. A hook that comes to rest on the top of a voxel whose neighbour toward the hand is open
    /// lies at a ledge edge: the rope pulls it onto the lip, and the tines hook over the corner.
    /// The hold is the compressive strength of the lip on the full tine length: F = Yc * w * L * n.
    /// </summary>
    private static bool TryCatchLedgeLip(ref GrappleHookState state, IVoxelVolume world, in VoxelRaycastHit hit, Vector3 handPosition, in GrappleSettings settings)
    {
        Vector3 toHand = handPosition - state.Hook.Position;
        int sx = 0, sz = 0;
        if (MathF.Abs(toHand.X) >= MathF.Abs(toHand.Z)) sx = toHand.X >= 0f ? 1 : -1;
        else sz = toHand.Z >= 0f ? 1 : -1;
        if (world.GetVoxel(hit.VoxelX + sx, hit.VoxelY, hit.VoxelZ + sz).IsSolid) return false;
        if (!MaterialRegistry.TryGetProperties(hit.Voxel.Material, out var props)) return false;

        // The lip corner: the top edge of the voxel on the side of the hand.
        float lipX = sx == 0 ? state.Hook.Position.X : hit.VoxelX + (sx > 0 ? 1f : 0f);
        float lipZ = sz == 0 ? state.Hook.Position.Z : hit.VoxelZ + (sz > 0 ? 1f : 0f);
        state.Phase = GrapplePhase.Anchored;
        state.Anchor = new Vector3(lipX, hit.VoxelY + 1f, lipZ);
        state.AnchorNormal = Vector3.Normalize(new Vector3(sx, 1f, sz));
        state.AnchorMaterial = hit.Voxel.Material;
        state.BiteDepthM = settings.TineLengthM;
        state.HoldStrengthN = props.CompressiveYield * PascalsPerKilopascal * settings.TineWidthM * settings.TineLengthM * settings.TineCount;
        state.Rope.RestDistanceMeters = MathF.Min(settings.MaxRopeLengthM, MathF.Max(0.01f, Vector3.Distance(state.Anchor, handPosition)));
        state.Rope.IsActive = 1;
        return true;
    }

    /// <summary>Rope attachment point on the body: the center of the AABB.</summary>
    public static Vector3 BodyRopePoint(in KinematicBodyState body) => body.Position + new Vector3(0f, body.HalfExtents.Y, 0f);

    /// <summary>
    /// Applies the rope to the body before <see cref="AabbVoxelCollider.Step"/>. Call once per tick.
    /// When the rope is taut it is inelastic: the body goes back onto the rope sphere (if that place is free)
    /// and the velocity part that lengthens the rope is removed. The tension is the weight along the rope,
    /// plus m v_t^2 / L, plus v_r * sqrt(k m) on the catch (k from the rope stretch at break).
    /// When the body is in the air on an anchored rope, the returned input carries the body's own horizontal
    /// velocity, so that the collider keeps the swing (the collider sets horizontal velocity from the input).
    /// </summary>
    public static GrappleEvent PrepareBodyForStep(
        ref GrappleHookState state,
        ref KinematicBodyState body,
        IVoxelVolume world,
        float bodyMassKg,
        in GrappleSettings settings,
        ref KinematicInput input)
    {
        if (state.Phase != GrapplePhase.Anchored) return GrappleEvent.None;

        // The hook holds only while the voxel behind the anchor is still solid.
        Vector3 behind = state.Anchor - state.AnchorNormal * AnchorProbeDepthM;
        if (!world.GetVoxel((int)MathF.Floor(behind.X), (int)MathF.Floor(behind.Y), (int)MathF.Floor(behind.Z)).IsSolid)
        {
            Release(ref state);
            return GrappleEvent.AnchorLost;
        }

        Vector3 center = BodyRopePoint(in body);
        Vector3 anchorStart = state.Anchor + state.AnchorNormal * SurfaceOffsetM;
        // Unwrap when the straight line from the anchor to the body is clear again.
        bool straightBlocked = IsLineBlocked(world, anchorStart, center, body.HalfExtents.Y);
        if (state.HasWrap && !straightBlocked) state.HasWrap = false;

        // A solid voxel between the anchor and the body: the rope bends over that edge (one wrap point only).
        if (!state.HasWrap && straightBlocked)
        {
            if (TryWrap(ref state, world, anchorStart, center, body.HalfExtents.Y))
            {
                // The pull at the anchor now points at the wrap point. If it points out of the surface by more
                // than the tine wedge angle, the tines slide out of the bite.
                Vector3 pull = Vector3.Normalize(state.WrapPoint - state.Anchor);
                float wedgeSin = settings.TineWedgeSlope / MathF.Sqrt(1f + settings.TineWedgeSlope * settings.TineWedgeSlope);
                if (Vector3.Dot(pull, state.AnchorNormal) > wedgeSin)
                {
                    Release(ref state);
                    return GrappleEvent.AnchorTornOut;
                }
            }
            else if (Vector3.Distance(state.Anchor, center) >= state.Rope.RestDistanceMeters)
            {
                // No single edge (or the edge is out of reach) and the rope is taut: it jerks the hook free.
                Release(ref state);
                return GrappleEvent.RopeSnaggedOnTerrain;
            }
        }

        Vector3 pivot = state.HasWrap ? state.WrapPoint : state.Anchor;
        float length = state.Rope.RestDistanceMeters - (state.HasWrap ? state.WrapSegmentM : 0f);
        Vector3 delta = center - pivot;
        float dist = delta.Length();
        float tension = 0f;
        var evt = GrappleEvent.None;

        // A second block between the wrap point and a taut body: no second wrap; the rope jerks the hook free.
        if (state.HasWrap && dist >= length && IsLineBlocked(world, state.WrapPoint, center, body.HalfExtents.Y))
        {
            Release(ref state);
            return GrappleEvent.RopeSnaggedOnTerrain;
        }

        if (dist >= length && dist > 1e-4f)
        {
            Vector3 u = delta / dist;
            bool tautEvent = !state.RopeTaut;
            float vr = Vector3.Dot(body.Velocity, u);
            float vt2 = (body.Velocity - vr * u).LengthSquared();
            // Static part (weight along the rope) and centripetal part of the swing.
            tension = bodyMassKg * (MathF.Max(0f, -input.Gravity * u.Y) + vt2 / length);
            if (tautEvent && vr > 0f)
            {
                // Catch: the rope stretches like a spring of stiffness k = F_break / (strain * L) and takes the
                // radial kinetic energy: 0.5 m vr^2 = 0.5 k x^2, so the peak force is vr * sqrt(k m). No tick length.
                float stiffness = state.Rope.MaxTensionBreakForce / (settings.RopeStretchAtBreak * state.Rope.RestDistanceMeters);
                tension += vr * MathF.Sqrt(stiffness * bodyMassKg);
            }

            // The tear-out and break checks come before any change: a broken rope does not touch the body.
            state.LastTensionN = tension;
            state.Rope.CurrentTensionMagnitude = tension;
            if (tension > state.HoldStrengthN)
            {
                Release(ref state);
                state.LastTensionN = tension;
                return GrappleEvent.AnchorTornOut;
            }
            if (tension > state.Rope.MaxTensionBreakForce)
            {
                Release(ref state);
                state.LastTensionN = tension;
                return GrappleEvent.RopeBroke;
            }

            // Inelastic rope: back onto the rope sphere if that place is free of solid voxels.
            // If a wall blocks the full correction, the body slides along the wall: drop the blocked axis.
            Vector3 correction = -u * (dist - length);
            bool moved = TryCorrect(world, ref body, correction)
                || TryCorrect(world, ref body, correction with { X = 0f })
                || TryCorrect(world, ref body, correction with { Z = 0f })
                || TryCorrect(world, ref body, new Vector3(0f, correction.Y, 0f));
            if (!moved) correction = Vector3.Zero;
            else correction = body.Position - (center - new Vector3(0f, body.HalfExtents.Y, 0f));

            if (vr > 0f)
            {
                Vector3 tangent = body.Velocity - vr * u;
                if (tautEvent)
                {
                    // The rope goes taut: an inelastic catch removes the radial speed and its kinetic energy.
                    body.Velocity = tangent;
                }
                else
                {
                    // Taut swing: the rope does no work. The speed comes from energy conservation (0.5 v^2 + g y);
                    // the direction is the tangent. The collider integrates gravity with semi-implicit Euler, which
                    // loses 0.5 g^2 dt^2 per tick of free motion (per unit mass): the rope gives that back.
                    bool freeMotion = (body.Flags & (KinematicCollisionFlags.Grounded | KinematicCollisionFlags.WallX | KinematicCollisionFlags.WallZ | KinematicCollisionFlags.Ceiling)) == 0;
                    float integratorLoss = freeMotion ? input.Gravity * input.Gravity * TickSeconds * TickSeconds : 0f;
                    float speedSq = body.Velocity.LengthSquared() + integratorLoss + 2f * input.Gravity * -correction.Y;
                    float tangentLength = tangent.Length();
                    body.Velocity = tangentLength > 1e-6f ? tangent * (MathF.Sqrt(MathF.Max(0f, speedSq)) / tangentLength) : Vector3.Zero;
                }
            }

            if (tautEvent) evt = GrappleEvent.RopeTaut;
            state.RopeTaut = true;
        }
        else
        {
            state.RopeTaut = false;
            state.LastTensionN = 0f;
            state.Rope.CurrentTensionMagnitude = 0f;
        }

        // Reel in or pay out. The hands move the rope at most at the hand speed.
        float minRest = (state.HasWrap ? state.WrapSegmentM : 0f) + body.HalfExtents.Y;
        if (state.Command == RopeCommand.ReelIn)
        {
            float step = MathF.Min(settings.MaxHandSpeedMs * TickSeconds, state.Rope.RestDistanceMeters - minRest);
            if (state.RopeTaut && step > 0f)
                ReelTautRope(ref state, ref body, world, bodyMassKg, in settings, pivot, length, input.Gravity, step);
            else if (step > 0f)
                state.Rope.RestDistanceMeters -= step; // slack rope: no load on the arms
        }
        else if (state.Command == RopeCommand.PayOut)
        {
            state.Rope.RestDistanceMeters = MathF.Min(settings.MaxRopeLengthM, state.Rope.RestDistanceMeters + settings.MaxHandSpeedMs * TickSeconds);
        }

        if (!body.IsGrounded)
        {
            float hx = body.Velocity.X, hz = body.Velocity.Z;
            float hs = MathF.Sqrt(hx * hx + hz * hz);
            Vector2 dir = hs > 1e-5f ? new Vector2(hx / hs, hz / hs) : Vector2.Zero;
            input = new KinematicInput(dir, false, input.Dive, hs, input.JumpVelocity, input.Gravity, input.TerminalVelocity);
        }

        return evt;
    }

    /// <summary>
    /// Reels in a taut rope by up to <paramref name="step"/>. The arms do the work: the body moves up the rope,
    /// and the tangential speed grows by L_old / L_new (angular momentum about the pivot stays the same).
    /// The energy added in one tick (kinetic + lift) is at most arm power x tick; a smaller step is used if needed.
    /// </summary>
    private static void ReelTautRope(ref GrappleHookState state, ref KinematicBodyState body, IVoxelVolume world, float massKg, in GrappleSettings settings, Vector3 pivot, float swingLength, float gravity, float step)
    {
        Vector3 center = BodyRopePoint(in body);
        Vector3 d = center - pivot;
        float dist = d.Length();
        if (dist < 1e-4f || swingLength - step <= 1e-3f) return;
        Vector3 u = d / dist;
        float vr = Vector3.Dot(body.Velocity, u);
        Vector3 vt = body.Velocity - vr * u;
        float vt2 = vt.LengthSquared();

        float EnergyFor(float s)
        {
            float ratio = swingLength / (swingLength - s);
            return 0.5f * massKg * vt2 * (ratio * ratio - 1f) + massKg * gravity * s * -u.Y;
        }

        float budget = settings.ArmPowerW * TickSeconds;
        float energy = EnergyFor(step);
        if (energy > budget) step *= budget / energy; // the energy grows faster than the step, so this stays in budget
        if (!TryCorrect(world, ref body, -u * step)) return;
        body.Velocity = vr * u + vt * (swingLength / (swingLength - step));
        state.Rope.RestDistanceMeters -= step;
    }

    private static bool TryCorrect(IVoxelVolume world, ref KinematicBodyState body, Vector3 correction)
    {
        var corrected = Aabb.FromFeetCenter(body.Position + correction, body.HalfExtents);
        if (AabbVoxelCollider.Overlaps(world, in corrected)) return false;
        body.Position += correction;
        return true;
    }

    private static bool IsLineBlocked(IVoxelVolume world, Vector3 from, Vector3 to, float endMargin)
    {
        Vector3 d = to - from;
        float rayLength = d.Length() - endMargin;
        return rayLength > 0f && VoxelRaycast.Cast(world, from, d, rayLength, out _);
    }

    /// <summary>
    /// Finds the terrain edge between the anchor and the body: the forward ray gives the entry face,
    /// the reverse ray from the body gives the exit face, and the edge is where the two face planes meet.
    /// </summary>
    private static bool TryWrap(ref GrappleHookState state, IVoxelVolume world, Vector3 anchorStart, Vector3 center, float endMargin)
    {
        Vector3 d = center - anchorStart;
        float len = d.Length();
        if (len < 1e-4f) return false;
        Vector3 dir = d / len;
        if (!VoxelRaycast.Cast(world, anchorStart, dir, len, out var entry)) return false;
        if (!VoxelRaycast.Cast(world, center, -dir, len, out var exit)) return false;
        int a1 = DominantAxis(entry.Normal), a2 = DominantAxis(exit.Normal);
        if (a1 == a2) return false; // a slab crossed from face to opposite face: no single edge

        Vector3 p1 = anchorStart + dir * entry.Distance;
        Vector3 p2 = center - dir * exit.Distance;
        // The edge line: fixed on the two face axes, free on the third. The rope crosses it where the path
        // anchor -> edge -> body is shortest: unfold the two planes, so the free coordinate splits by distance.
        float e1 = Axis(p1, a1), e2 = Axis(p2, a2);
        int a3 = 3 - a1 - a2;
        float dA = MathF.Sqrt(Sq(Axis(anchorStart, a1) - e1) + Sq(Axis(anchorStart, a2) - e2));
        float dB = MathF.Sqrt(Sq(Axis(center, a1) - e1) + Sq(Axis(center, a2) - e2));
        float fA = Axis(anchorStart, a3), fB = Axis(center, a3);
        float free = dA + dB > 1e-6f ? fA + (fB - fA) * dA / (dA + dB) : fA;
        Vector3 edge = WithAxis(WithAxis(WithAxis(Vector3.Zero, a1, e1), a2, e2), a3, free);
        Vector3 wrap = edge + (entry.Normal + exit.Normal) * SurfaceOffsetM;

        float segment = Vector3.Distance(state.Anchor, wrap);
        if (segment >= state.Rope.RestDistanceMeters) return false;
        if (IsLineBlocked(world, wrap, center, endMargin)) return false;

        state.HasWrap = true;
        state.WrapPoint = wrap;
        state.WrapSegmentM = segment;
        return true;
    }

    private static float Sq(float v) => v * v;

    private static int DominantAxis(Vector3 n) =>
        MathF.Abs(n.X) >= MathF.Abs(n.Y) && MathF.Abs(n.X) >= MathF.Abs(n.Z) ? 0 : MathF.Abs(n.Y) >= MathF.Abs(n.Z) ? 1 : 2;

    private static float Axis(Vector3 v, int axis) => axis == 0 ? v.X : axis == 1 ? v.Y : v.Z;

    private static Vector3 WithAxis(Vector3 v, int axis, float value) => axis switch
    {
        0 => new Vector3(value, v.Y, v.Z),
        1 => new Vector3(v.X, value, v.Z),
        _ => new Vector3(v.X, v.Y, value),
    };

    /// <summary>One full tick of a roped body: the rope step, then the one swept collision path.</summary>
    public static GrappleEvent StepRopedBody(
        ref GrappleHookState state,
        ref KinematicBodyState body,
        IVoxelVolume world,
        float bodyMassKg,
        in GrappleSettings settings,
        KinematicInput input)
    {
        var evt = PrepareBodyForStep(ref state, ref body, world, bodyMassKg, in settings, ref input);
        AabbVoxelCollider.Step(world, ref body, in input);
        return evt;
    }
}
