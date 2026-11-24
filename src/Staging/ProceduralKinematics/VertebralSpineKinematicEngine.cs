using System;
using System.Numerics;
using System.Runtime.CompilerServices;

namespace Chimera.Staging.ProceduralKinematics;

public sealed class VertebralSpineKinematicEngine
{
    public const float Gravity = 9.81f;

    /// <summary>
    /// Updates multi-segment vertebral spine using angular spring-dampers and Verlet integration.
    /// Operates with ZERO heap allocations.
    /// </summary>
    public static void StepVertebralChain(
        Span<KinematicVertebra> chain,
        Vector3 rootAnchorPos,
        float dtSeconds,
        float springStiffness = 120.0f,
        float angularDamping = 18.0f)
    {
        if (chain.Length < 1 || dtSeconds <= 0f)
            return;

        // Anchor the base vertebra
        chain[0].Position = rootAnchorPos;

        for (int i = 0; i < chain.Length; i++)
        {
            ref var v = ref chain[i];

            // Angular PD spring-damper
            float angleError = v.TargetAngleRad - v.CurrentAngleRad;
            float springTorque = (springStiffness * angleError) - (angularDamping * v.AngularVelocity);
            float angularAccel = springTorque / MathF.Max(0.1f, v.MassKg * v.LengthMeters * v.LengthMeters);

            v.AngularVelocity += angularAccel * dtSeconds;
            v.CurrentAngleRad += v.AngularVelocity * dtSeconds;

            if (i > 0)
            {
                ref readonly var prev = ref chain[i - 1];
                // Segment offset along cumulative angle in XZ plane or vertical Y plane
                float dx = MathF.Sin(v.CurrentAngleRad) * v.LengthMeters;
                float dy = MathF.Cos(v.CurrentAngleRad) * v.LengthMeters;

                Vector3 targetPos = prev.Position + new Vector3(dx, dy, 0f);
                v.Velocity = (targetPos - v.PreviousPosition) / dtSeconds;
                v.PreviousPosition = v.Position;
                v.Position = targetPos;
            }
            else
            {
                v.PreviousPosition = v.Position;
            }
        }
    }

    /// <summary>
    /// Analytical two-bone inverse kinematics (cosine rule) for foot/hand placement on uneven voxel terrain.
    /// Allocates ZERO heap memory.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool SolveTwoBoneIk(
        Vector3 rootJoint,
        Vector3 targetEffector,
        Vector3 poleVector,
        float length1,
        float length2,
        out AnalyticalTwoBoneIkResult result)
    {
        result = default;
        result.RootJoint = rootJoint;
        result.EndEffector = targetEffector;

        Vector3 toTarget = targetEffector - rootJoint;
        float dist = toTarget.Length();
        float maxReach = length1 + length2;
        float minReach = MathF.Abs(length1 - length2);

        if (dist >= maxReach)
        {
            // Fully extended straight towards target
            Vector3 dir = Vector3.Normalize(toTarget);
            result.MidJoint = rootJoint + dir * length1;
            result.IsReachable = false;
            result.BendAngleRad = MathF.PI;
            return false;
        }

        if (dist <= minReach)
        {
            dist = minReach + 0.001f;
        }

        // Cosine rule for angle at root (alpha) and mid-joint (beta)
        float cosBeta = (dist * dist - length1 * length1 - length2 * length2) / (2.0f * length1 * length2);
        cosBeta = Math.Clamp(cosBeta, -1.0f, 1.0f);
        float beta = MathF.Acos(cosBeta);

        float cosAlpha = (length1 * length1 + dist * dist - length2 * length2) / (2.0f * length1 * dist);
        cosAlpha = Math.Clamp(cosAlpha, -1.0f, 1.0f);
        float alpha = MathF.Acos(cosAlpha);

        // Plane normal constructed from target direction and pole vector
        Vector3 targetDir = Vector3.Normalize(toTarget);
        Vector3 planeNormal = Vector3.Cross(targetDir, poleVector);
        if (planeNormal.LengthSquared() < 0.0001f)
        {
            planeNormal = Vector3.UnitZ;
        }
        else
        {
            planeNormal = Vector3.Normalize(planeNormal);
        }

        Vector3 bendDir = Vector3.Cross(planeNormal, targetDir);

        // Calculate mid joint position
        float projLength = length1 * cosAlpha;
        float height = length1 * MathF.Sin(alpha);
        result.MidJoint = rootJoint + (targetDir * projLength) + (bendDir * height);
        result.IsReachable = true;
        result.BendAngleRad = beta;
        return true;
    }

    /// <summary>
    /// Computes postural balance state and corrective ground reaction force for active ragdoll stabilization.
    /// </summary>
    public static void EvaluatePosturalBalance(
        ReadOnlySpan<KinematicVertebra> chain,
        Vector3 leftFootContact,
        Vector3 rightFootContact,
        bool isGrounded,
        out SpineBalanceState state,
        float kp = 250.0f,
        float kd = 35.0f)
    {
        state = default;
        state.IsGrounded = isGrounded;

        if (chain.Length < 1)
            return;

        // Calculate total mass and center of mass
        float totalMass = 0f;
        Vector3 weightedPos = Vector3.Zero;
        Vector3 weightedVel = Vector3.Zero;

        for (int i = 0; i < chain.Length; i++)
        {
            ref readonly var v = ref chain[i];
            totalMass += v.MassKg;
            weightedPos += v.Position * v.MassKg;
            weightedVel += v.Velocity * v.MassKg;
        }

        if (totalMass <= 0.01f)
            return;

        state.CenterOfMass = weightedPos / totalMass;
        Vector3 comVel = weightedVel / totalMass;

        // Support base centroid (Center of Pressure)
        state.CenterOfPressure = (leftFootContact + rightFootContact) * 0.5f;

        if (!isGrounded)
        {
            state.PosturalStability = 0.0f; // Airborne/tumbling
            state.BalanceRecoveryImpulse = Vector3.Zero;
            return;
        }

        // Horizontal balance displacement
        Vector2 horizontalDisp = new Vector2(
            state.CenterOfMass.X - state.CenterOfPressure.X,
            state.CenterOfMass.Z - state.CenterOfPressure.Z);

        float dispMag = horizontalDisp.Length();
        state.PosturalStability = Math.Clamp(1.0f - (dispMag / 0.60f), 0.0f, 1.0f); // Unstable beyond 60cm offset

        // Corrective ground reaction force (PD controller)
        float correctiveFx = (-kp * horizontalDisp.X) - (kd * comVel.X);
        float correctiveFz = (-kp * horizontalDisp.Y) - (kd * comVel.Z);
        float verticalSupportFy = totalMass * Gravity;

        state.BalanceRecoveryImpulse = new Vector3(correctiveFx, verticalSupportFy, correctiveFz);
    }
}
