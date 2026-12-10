using System;
using System.Numerics;
using Chimera.Core.Physics;

namespace Chimera.Core.Ecology.Possession;

/// <summary>
/// The movement limits of one creature body, from its species record and its current body size.
/// Body height h = species adult stature x body size. Gait speeds follow the Froude number Fr = v² / (g·h)
/// (dynamic similarity of legged animals, Alexander 1984): v = √(Fr·g·h), so a larger body is faster.
/// The jump and the step-up scale with h. Swimming uses the fluid rules of <see cref="AabbVoxelCollider"/> for every body.
/// </summary>
public readonly record struct CreatureLocomotionProfile(
    float BodyHeight,
    Vector3 HalfExtents,
    float TrotSpeed,
    float SprintSpeed,
    float JumpVelocity,
    float StepHeight,
    float Gravity)
{
    /// <summary>Standard gravity (SI), m/s². The Froude number of real animals uses it.</summary>
    public const float StandardGravity = 9.80665f;

    public static CreatureLocomotionProfile For(in CreatureSpeciesRecord species, float bodySize, in CreaturePossessionSettings s)
    {
        float h = MathF.Max(0.0f, species.AdultStatureMeters * bodySize);
        float halfWidth = 0.5f * h * s.BodyWidthPerHeight;
        float gravity = KinematicInput.DefaultGravity; // the same game gravity as the creature AI step
        float jumpHeight = h * s.JumpHeightPerBodyHeight;
        return new CreatureLocomotionProfile(
            h,
            new Vector3(halfWidth, 0.5f * h, halfWidth),
            MathF.Sqrt(s.TrotFroudeNumber * StandardGravity * h),
            MathF.Sqrt(s.SprintFroudeNumber * StandardGravity * h),
            MathF.Sqrt(2.0f * gravity * jumpHeight),
            MathF.Min(AabbVoxelCollider.StepHeight, h * s.StepHeightPerBodyHeight),
            gravity);
    }
}
