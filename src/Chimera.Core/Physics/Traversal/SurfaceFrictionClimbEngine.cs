using System;
using System.Numerics;
using Chimera.Core.Macro.Materials;
using Chimera.Core.MathEngine;
using Chimera.Core.Voxels;

namespace Chimera.Core.Physics.Traversal;

/// <summary>
/// Tuning values of surface-friction climbing. All values come from sliders 963 to 967.
/// </summary>
public readonly struct ClimbSettings
{
    /// <summary>Force with which the hands and feet press into the wall, N.</summary>
    public float GripNormalForceN { get; init; }
    /// <summary>Climb speed with an unlimited grip margin, m/s.</summary>
    public float MaxClimbSpeedMs { get; init; }
    /// <summary>Below this grip ratio (available / needed) the climber falls off. Above it and below 1 they slip.</summary>
    public float FallGripRatio { get; init; }
    /// <summary>Time for which the climber can hold at an effort of 1 (all the grip is used), s.</summary>
    public float StaminaSeconds { get; init; }
    /// <summary>Time to recover full stamina at rest on a ledge, s.</summary>
    public float StaminaRecoverySeconds { get; init; }

    public static ClimbSettings Default { get; } = FromBank(new ContinuousParameterBank());

    public static ClimbSettings FromBank(ContinuousParameterBank bank)
    {
        ArgumentNullException.ThrowIfNull(bank);
        return new ClimbSettings
        {
            GripNormalForceN = bank.GetSliderValue(SliderId.ClimbGripNormalForce),
            MaxClimbSpeedMs = bank.GetSliderValue(SliderId.ClimbMaxSpeed),
            FallGripRatio = bank.GetSliderValue(SliderId.ClimbFallGripRatio),
            StaminaSeconds = bank.GetSliderValue(SliderId.ClimbStaminaSeconds),
            StaminaRecoverySeconds = bank.GetSliderValue(SliderId.ClimbStaminaRecoverySeconds),
        };
    }
}

/// <summary>Result of one climbing tick.</summary>
public enum ClimbOutcome : byte
{
    NotClimbing = 0,
    /// <summary>Grip is enough; the climber holds or moves.</summary>
    Holding = 1,
    /// <summary>Grip is a little under the need; the climber slides down slowly.</summary>
    Slipping = 2,
    /// <summary>Grip is far under the need, or stamina is empty: the climber lets go.</summary>
    Fell = 3,
    /// <summary>No solid wall voxel touches the body.</summary>
    NoWall = 4,
}

/// <summary>Climbing state of one body. Unmanaged.</summary>
public struct ClimberState
{
    public bool IsClimbing;
    /// <summary>0 = exhausted, 1 = fresh.</summary>
    public float Stamina01;
    /// <summary>Available grip divided by the needed grip in the last tick.</summary>
    public float GripRatio;
    public Vector3 WallNormal;
    public MaterialId WallMaterial;
    public float WallWetness01;

    public static ClimberState Fresh => new() { Stamina01 = 1f };
}

/// <summary>
/// Surface-friction climbing on voxel faces. Grip = grip force x friction coefficient of the material x wet factor.
/// The friction coefficient is tan(internal friction angle) of the material (<see cref="MaterialTensorLookup"/>).
/// The wet factor is the ratio of wet to dry surface roughness from <see cref="VoxelStratigraphyEngine.EvaluateHydrology"/>.
/// Fixed 60 Hz ticks. Zero heap allocation. The body moves only through <see cref="AabbVoxelCollider.Step"/>.
/// </summary>
public static class SurfaceFrictionClimbEngine
{
    /// <summary>Standard gravity, m/s^2 (SI): weight = mass x g.</summary>
    public const float StandardGravity = CrossbowBallisticEngine.StandardGravity;

    /// <summary>Depth levels of the hydrology rule (DF water depth 1..7).</summary>
    private const float HydrologyDepthLevels = 7f;

    /// <summary>Reach of the hands past the body side, m (a touch test margin, not a tuning value).</summary>
    private const float TouchMarginM = 0.1f;

    /// <summary>
    /// Surface wetness 0..1 of a wall voxel: its moisture slider, fluid in the open cell in front of the face,
    /// or a melt film when the voxel is at or above its melting point (ice at room temperature).
    /// </summary>
    public static float EvaluateSurfaceWetness(in Voxel wall, in Voxel faceCell)
    {
        float wet = wall.Sliders.MoistureSlider;
        if (faceCell.FluidVolume > 0) wet = MathF.Max(wet, faceCell.FluidSlider);
        if (MaterialRegistry.TryGetProperties(wall.Material, out var props) && wall.TemperatureK >= props.MeltingPointK)
            wet = 1f;
        return Math.Clamp(wet, 0f, 1f);
    }

    /// <summary>Wet factor: wet surface roughness / dry surface roughness (the existing hydrology rule).</summary>
    public static float EvaluateWetFactor(float wetness01)
    {
        byte depth = (byte)MathF.Round(Math.Clamp(wetness01, 0f, 1f) * HydrologyDepthLevels);
        float dry = VoxelStratigraphyEngine.EvaluateHydrology(0f, 0, false, 0, 0, 0, 0).Roughness;
        float wet = VoxelStratigraphyEngine.EvaluateHydrology(0f, depth, false, 0, 0, 0, 0).Roughness;
        return wet / dry;
    }

    /// <summary>Effective friction coefficient of a wall: tan(internal friction angle) x wet factor.</summary>
    public static float EvaluateFrictionCoefficient(MaterialId material, float wetness01)
    {
        float angleDeg = MaterialTensorLookup.GetTensor((ushort)material).InternalFrictionAngle;
        return MathF.Tan(angleDeg * (MathF.PI / 180f)) * EvaluateWetFactor(wetness01);
    }

    /// <summary>
    /// Grip ratio = grip force / needed grip force. Static friction on a face with unit normal n:
    /// mu * (N + W * n.y) >= W * sqrt(1 - n.y^2), so N_needed = W * sqrt(1 - n.y^2) / mu - W * n.y.
    /// On an overhang or a ceiling (n.y &lt; 0) the grip is a pinch: N_needed = (W_t + W_off) / mu + W_off,
    /// with W_off = W * (-n.y). The need grows with the overhang and depends on the friction.
    /// Returns +infinity when the face carries the weight without grip (a floor).
    /// </summary>
    public static float EvaluateGripRatio(float frictionCoefficient, float gripNormalForceN, float totalMassKg, Vector3 faceNormal)
    {
        float weight = totalMassKg * StandardGravity;
        float ny = Math.Clamp(faceNormal.Y, -1f, 1f);
        float tangential = weight * MathF.Sqrt(MathF.Max(0f, 1f - ny * ny));
        float mu = MathF.Max(frictionCoefficient, 1e-6f);
        // Overhang or ceiling (n.y < 0): pressing does not help. A pinch grip must carry both weight parts by
        // friction, and the fingers must also pull against the off-wall part. At n.y = 0 this is W / mu, as on a wall.
        float offWall = weight * MathF.Max(0f, -ny);
        float needed = ny < 0f
            ? (tangential + offWall) / mu + offWall
            : tangential / mu - weight * ny;
        if (needed <= 0f) return float.PositiveInfinity;
        return gripNormalForceN / needed;
    }

    /// <summary>
    /// Finds a solid voxel that touches a side of the body at chest height, or the ceiling above the head.
    /// Returns the outward face normal of that voxel and the open cell in front of the face.
    /// </summary>
    public static bool TryFindWall(IVoxelVolume world, in KinematicBodyState body, out Voxel wall, out Voxel faceCell, out Vector3 faceNormal)
    {
        Vector3 c = GrappleHookEngine.BodyRopePoint(in body);
        int cy = (int)MathF.Floor(c.Y);
        int cx = (int)MathF.Floor(c.X);
        int cz = (int)MathF.Floor(c.Z);
        float rx = body.HalfExtents.X + TouchMarginM;
        float rz = body.HalfExtents.Z + TouchMarginM;

        if (TryCell(world, (int)MathF.Floor(c.X + rx), cy, cz, cx, cy, cz, -Vector3.UnitX, out wall, out faceCell, out faceNormal)) return true;
        if (TryCell(world, (int)MathF.Floor(c.X - rx), cy, cz, cx, cy, cz, Vector3.UnitX, out wall, out faceCell, out faceNormal)) return true;
        if (TryCell(world, cx, cy, (int)MathF.Floor(c.Z + rz), cx, cy, cz, -Vector3.UnitZ, out wall, out faceCell, out faceNormal)) return true;
        if (TryCell(world, cx, cy, (int)MathF.Floor(c.Z - rz), cx, cy, cz, Vector3.UnitZ, out wall, out faceCell, out faceNormal)) return true;
        int headY = (int)MathF.Floor(body.Position.Y + body.Height + TouchMarginM);
        return TryCell(world, cx, headY, cz, cx, cy, cz, -Vector3.UnitY, out wall, out faceCell, out faceNormal);
    }

    private static bool TryCell(IVoxelVolume world, int x, int y, int z, int fx, int fy, int fz, Vector3 normal, out Voxel wall, out Voxel faceCell, out Vector3 faceNormal)
    {
        wall = world.GetVoxel(x, y, z);
        faceCell = world.GetVoxel(fx, fy, fz);
        faceNormal = normal;
        return wall.IsSolid;
    }

    /// <summary>
    /// Advances a climbing body by one tick. <paramref name="climbInput"/> is +1 up, -1 down, 0 hold.
    /// Holding: speed = max speed x (1 - 1 / ratio) x input, so the speed falls as the grip margin falls.
    /// Slipping: the net downward acceleration is g x (1 - ratio). Stamina drains with the effort (1 / ratio).
    /// </summary>
    public static ClimbOutcome StepClimb(
        ref ClimberState climber,
        ref KinematicBodyState body,
        IVoxelVolume world,
        float totalMassKg,
        float climbInput,
        in ClimbSettings settings)
    {
        var input = KinematicInput.Idle;
        var outcome = PrepareClimbStep(ref climber, ref body, world, totalMassKg, climbInput, in settings, ref input);
        if (outcome is ClimbOutcome.Holding or ClimbOutcome.Slipping) AabbVoxelCollider.Step(world, ref body, in input);
        return outcome;
    }

    /// <summary>
    /// The climbing part of a tick, before <see cref="AabbVoxelCollider.Step"/>: sets the body velocity and
    /// replaces <paramref name="input"/> (no walk, gravity = the unbalanced part of the weight). If the outcome is
    /// not Holding or Slipping, the body and the input do not change.
    /// </summary>
    public static ClimbOutcome PrepareClimbStep(
        ref ClimberState climber,
        ref KinematicBodyState body,
        IVoxelVolume world,
        float totalMassKg,
        float climbInput,
        in ClimbSettings settings,
        ref KinematicInput input)
    {
        if (!climber.IsClimbing) return ClimbOutcome.NotClimbing;

        if (!TryFindWall(world, in body, out Voxel wall, out Voxel faceCell, out Vector3 normal))
        {
            climber.IsClimbing = false;
            return ClimbOutcome.NoWall;
        }

        float wetness = EvaluateSurfaceWetness(in wall, in faceCell);
        float mu = EvaluateFrictionCoefficient(wall.Material, wetness);
        float ratio = EvaluateGripRatio(mu, settings.GripNormalForceN, totalMassKg, normal);
        climber.GripRatio = ratio;
        climber.WallNormal = normal;
        climber.WallMaterial = wall.Material;
        climber.WallWetness01 = wetness;

        float effort = 1f / ratio;
        climber.Stamina01 -= effort * GrappleHookEngine.TickSeconds / settings.StaminaSeconds;

        if (ratio < settings.FallGripRatio || climber.Stamina01 <= 0f)
        {
            climber.Stamina01 = MathF.Max(0f, climber.Stamina01);
            climber.IsClimbing = false;
            return ClimbOutcome.Fell;
        }

        // Press into the wall so the collider keeps the contact; the collider does all moves.
        Vector2 press = new(-normal.X, -normal.Z);
        ClimbOutcome outcome;
        if (ratio >= 1f)
        {
            float speed = settings.MaxClimbSpeedMs * (1f - effort) * Math.Clamp(climbInput, -1f, 1f);
            body.Velocity = new Vector3(0f, speed, 0f);
            input = new KinematicInput(press, false, false, moveSpeed: 0f, gravity: 0f, terminalVelocity: input.TerminalVelocity);
            outcome = ClimbOutcome.Holding;
        }
        else
        {
            body.Velocity = new Vector3(0f, MathF.Min(0f, body.Velocity.Y), 0f);
            input = new KinematicInput(press, false, false, moveSpeed: 0f, gravity: input.Gravity * (1f - ratio), terminalVelocity: input.TerminalVelocity);
            outcome = ClimbOutcome.Slipping;
        }

        return outcome;
    }

    /// <summary>Recovers stamina while the body stands on a ledge (grounded) and does not climb.</summary>
    public static void RecoverAtRest(ref ClimberState climber, in KinematicBodyState body, in ClimbSettings settings)
    {
        if (climber.IsClimbing || !body.IsGrounded) return;
        climber.Stamina01 = MathF.Min(1f, climber.Stamina01 + GrappleHookEngine.TickSeconds / settings.StaminaRecoverySeconds);
    }
}
