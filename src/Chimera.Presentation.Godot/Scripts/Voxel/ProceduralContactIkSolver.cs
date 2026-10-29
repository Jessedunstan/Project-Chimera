using System;
using Godot;
using GVector3 = Godot.Vector3;
using GBasis = Godot.Basis;
using GTransform3D = Godot.Transform3D;

namespace Chimera.Presentation.Godot.Voxel;

/// <summary>
/// Procedural Inverse Kinematics solver for contact combat and anatomical target tracking.
/// Implements:
/// 1. Analytical Two-Bone IK with pole-vector orientation (law of cosines).
/// 2. Multi-joint FABRIK (Forward And Backward Reaching Inverse Kinematics) for continuous chains.
/// 3. Cranial / Mandibular Jaw targeting solver for predatory bites and anatomical grapples.
/// All methods operate deterministically on value types with zero heap allocations.
/// </summary>
public static class ProceduralContactIkSolver
{
    private const float Epsilon = 1e-4f;

    /// <summary>
    /// Analytical Two-Bone IK solver.
    /// Computes the intermediate joint position (e.g. elbow or knee) and end-effector alignment
    /// given root origin, target position, segment lengths, and a bend pole vector.
    /// </summary>
    /// <param name="rootPos">Global position of root joint (e.g. shoulder).</param>
    /// <param name="targetPos">Global position of target anatomical socket.</param>
    /// <param name="upperLen">Length of proximal segment (e.g. upper arm).</param>
    /// <param name="lowerLen">Length of distal segment (e.g. forearm + hand).</param>
    /// <param name="poleDir">Preferred bend normal / direction (e.g. backward/lateral).</param>
    /// <param name="jointPos">Computed intermediate joint position (e.g. elbow).</param>
    /// <param name="endPos">Computed clamped end position.</param>
    /// <returns>True if target was reachable within reach envelope, false if clamped to max reach.</returns>
    public static bool SolveTwoBoneIk(
        GVector3 rootPos,
        GVector3 targetPos,
        float upperLen,
        float lowerLen,
        GVector3 poleDir,
        out GVector3 jointPos,
        out GVector3 endPos)
    {
        GVector3 toTarget = targetPos - rootPos;
        float dist = toTarget.Length();
        float maxReach = upperLen + lowerLen;
        float minReach = MathF.Abs(upperLen - lowerLen);

        bool reachable = true;
        GVector3 targetDir;

        if (dist < Epsilon)
        {
            targetDir = GVector3.Forward;
            dist = Epsilon;
        }
        else
        {
            targetDir = toTarget / dist;
        }

        // Clamp reach envelope
        if (dist >= maxReach - Epsilon)
        {
            dist = maxReach - Epsilon;
            reachable = false;
        }
        else if (dist <= minReach + Epsilon)
        {
            dist = minReach + Epsilon;
        }

        endPos = rootPos + (targetDir * dist);

        // Law of Cosines: a = upperLen, b = dist, c = lowerLen
        // c^2 = a^2 + b^2 - 2ab * cos(alpha)
        // cos(alpha) = (upperLen^2 + dist^2 - lowerLen^2) / (2 * upperLen * dist)
        float cosAlpha = (upperLen * upperLen + dist * dist - lowerLen * lowerLen) / (2.0f * upperLen * dist);
        cosAlpha = Math.Clamp(cosAlpha, -1.0f, 1.0f);
        float sinAlpha = MathF.Sqrt(MathF.Max(0.0f, 1.0f - (cosAlpha * cosAlpha)));

        // Establish orthogonal bend plane using pole vector
        GVector3 bendNormal = poleDir.Cross(targetDir);
        if (bendNormal.LengthSquared() < Epsilon)
        {
            // Fallback if pole vector is parallel to target direction
            bendNormal = GVector3.Up.Cross(targetDir);
            if (bendNormal.LengthSquared() < Epsilon)
            {
                bendNormal = GVector3.Right.Cross(targetDir);
            }
        }
        bendNormal = bendNormal.Normalized();

        // Direction perpendicular to target ray in the bend plane
        GVector3 bendUp = bendNormal.Cross(targetDir).Normalized();

        // Calculate intermediate joint position (e.g. elbow)
        jointPos = rootPos + (targetDir * (upperLen * cosAlpha)) + (bendUp * (upperLen * sinAlpha));
        return reachable;
    }

    /// <summary>
    /// Forward And Backward Reaching Inverse Kinematics (FABRIK) solver for N-joint chains.
    /// Iterates forward from target to root, then backward from root to target until convergence.
    /// </summary>
    public static int SolveFabrik(
        Span<GVector3> chain,
        GVector3 targetPos,
        ReadOnlySpan<float> boneLengths,
        int maxIterations = 6,
        float tolerance = 0.005f)
    {
        if (chain.Length < 2 || boneLengths.Length < chain.Length - 1)
        {
            return 0;
        }

        int n = chain.Length;
        GVector3 rootOrigin = chain[0];

        // Total reach check
        float totalLength = 0.0f;
        for (int i = 0; i < n - 1; i++)
        {
            totalLength += boneLengths[i];
        }

        float distToTarget = (targetPos - rootOrigin).Length();
        if (distToTarget >= totalLength)
        {
            // Target is unreachable: stretch entire chain towards target
            GVector3 dir = (targetPos - rootOrigin).Normalized();
            for (int i = 0; i < n - 1; i++)
            {
                chain[i + 1] = chain[i] + (dir * boneLengths[i]);
            }
            return 1;
        }

        // Iterative refinement
        float sqTolerance = tolerance * tolerance;
        int iter = 0;
        while (iter < maxIterations)
        {
            iter++;

            // Backward pass: set end-effector to target and project toward root
            chain[n - 1] = targetPos;
            for (int i = n - 2; i >= 0; i--)
            {
                GVector3 diff = chain[i] - chain[i + 1];
                float r = diff.Length();
                if (r < Epsilon) r = Epsilon;
                float lambda = boneLengths[i] / r;
                chain[i] = chain[i + 1] + (diff * lambda);
            }

            // Forward pass: anchor root back to origin and project toward end-effector
            chain[0] = rootOrigin;
            for (int i = 0; i < n - 1; i++)
            {
                GVector3 diff = chain[i + 1] - chain[i];
                float r = diff.Length();
                if (r < Epsilon) r = Epsilon;
                float lambda = boneLengths[i] / r;
                chain[i + 1] = chain[i] + (diff * lambda);
            }

            // Convergence check
            if ((chain[n - 1] - targetPos).LengthSquared() <= sqTolerance)
            {
                break;
            }
        }

        return iter;
    }

    /// <summary>
    /// Computes predatory bite cranial orientation and mandibular jaw opening angle
    /// to dynamically bite into a defender anatomical socket (e.g. LeftEar, Throat).
    /// </summary>
    /// <param name="headPivotGlobal">Attacker head pivot global position.</param>
    /// <param name="attackerForward">Attacker base facing vector.</param>
    /// <param name="targetSocketPos">Defender anatomical socket global position.</param>
    /// <param name="biteProgress">Bite animation phase [0 = closed/stalk, 0.5 = gaping jaw, 1.0 = clenched clamp].</param>
    /// <param name="maxJawGapeRad">Maximum mandibular jaw opening angle in radians.</param>
    /// <param name="headRotationEuler">Resulting head rotation (Euler angles in radians).</param>
    /// <param name="jawOpeningAngleRad">Resulting jaw rotation relative to skull.</param>
    public static void SolveJawBiteAim(
        GVector3 headPivotGlobal,
        GVector3 attackerForward,
        GVector3 targetSocketPos,
        float biteProgress,
        float maxJawGapeRad,
        out GVector3 headRotationEuler,
        out float jawOpeningAngleRad)
    {
        GVector3 dirToTarget = targetSocketPos - headPivotGlobal;
        float dist = dirToTarget.Length();

        if (dist > Epsilon)
        {
            dirToTarget /= dist;
        }
        else
        {
            dirToTarget = attackerForward;
        }

        // Cranial pitch and yaw to aim face squarely at defender socket
        // Clamp angles to physiological humanoid / beast neck limits (-60 deg to +60 deg)
        float targetYaw = MathF.Atan2(-dirToTarget.X, -dirToTarget.Z);
        float baseYaw = MathF.Atan2(-attackerForward.X, -attackerForward.Z);
        float deltaYaw = Mathf.Wrap(targetYaw - baseYaw, -Mathf.Pi, Mathf.Pi);
        deltaYaw = Math.Clamp(deltaYaw, -Mathf.DegToRad(65.0f), Mathf.DegToRad(65.0f));

        float targetPitch = MathF.Asin(Math.Clamp(dirToTarget.Y, -0.99f, 0.99f));
        targetPitch = Math.Clamp(targetPitch, -Mathf.DegToRad(45.0f), Mathf.DegToRad(45.0f));

        headRotationEuler = new GVector3(targetPitch, deltaYaw, 0.0f);

        // Mandibular jaw articulation:
        // Progress 0.0 -> 0.5: Jaw gapes open to maxJawGapeRad
        // Progress 0.5 -> 1.0: Jaw snaps shut onto socket, clamping with crushing force
        if (biteProgress <= 0.5f)
        {
            float t = biteProgress / 0.5f;
            jawOpeningAngleRad = t * maxJawGapeRad;
        }
        else
        {
            float t = (biteProgress - 0.5f) / 0.5f;
            // Snaps closed with a slight clamp indentation
            jawOpeningAngleRad = (1.0f - t) * maxJawGapeRad;
        }
    }
}
