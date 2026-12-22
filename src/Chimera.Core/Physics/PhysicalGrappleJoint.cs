using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Chimera.Core.Physics;

/// <summary>
/// Unmanaged 3D physical grapple joint modeling distance-spring Verlet damping constraints
/// between attacker grasper/jaw and victim body chunk / socket.
/// Direct adaptation of Rain World physical grappling to 3D voxel space.
/// Zero steady-state heap allocations.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct PhysicalGrappleJoint : IEquatable<PhysicalGrappleJoint>
{
    public ulong AttackerEntityId;
    public ulong DefenderEntityId;
    public byte AttackerSocketId;
    public byte DefenderSocketId;
    public byte IsActive;
    public byte Padding;

    public float RestDistanceMeters;
    public float SpringStiffnessK;
    public float DampingCoefficient;
    public float MaxTensionBreakForce;
    public float CurrentTensionMagnitude;

    public PhysicalGrappleJoint(
        ulong attackerEntityId,
        ulong defenderEntityId,
        byte attackerSocketId,
        byte defenderSocketId,
        float restDistanceMeters = 0.40f,
        float springStiffnessK = 350.0f,
        float dampingCoefficient = 25.0f,
        float maxTensionBreakForce = 1500.0f)
    {
        AttackerEntityId = attackerEntityId;
        DefenderEntityId = defenderEntityId;
        AttackerSocketId = attackerSocketId;
        DefenderSocketId = defenderSocketId;
        IsActive = 1;
        Padding = 0;

        RestDistanceMeters = MathF.Max(0.01f, restDistanceMeters);
        SpringStiffnessK = MathF.Max(1.0f, springStiffnessK);
        DampingCoefficient = MathF.Max(0.0f, dampingCoefficient);
        MaxTensionBreakForce = MathF.Max(10.0f, maxTensionBreakForce);
        CurrentTensionMagnitude = 0.0f;
    }

    /// <summary>
    /// Evaluates restoring spring force and damping force acting on the defender.
    /// Returns the force vector applied TO the defender (attacker experiences -force).
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Vector3 EvaluateTension(
        in Vector3 posAttacker,
        in Vector3 velAttacker,
        in Vector3 posDefender,
        in Vector3 velDefender,
        out float tensionMagnitude)
    {
        if (IsActive == 0)
        {
            tensionMagnitude = 0f;
            CurrentTensionMagnitude = 0f;
            return Vector3.Zero;
        }

        Vector3 delta = posAttacker - posDefender; // Pulls defender toward attacker
        float dist = delta.Length();
        if (dist < 1e-4f)
        {
            tensionMagnitude = 0f;
            CurrentTensionMagnitude = 0f;
            return Vector3.Zero;
        }

        Vector3 dir = delta / dist;
        float stretch = dist - RestDistanceMeters;

        // Relative velocity along separation axis
        Vector3 relVel = velAttacker - velDefender;
        float velAlongAxis = Vector3.Dot(relVel, dir);

        // Spring + Damper force (Hooke's law with linear damping)
        float forceMag = (SpringStiffnessK * stretch) + (DampingCoefficient * velAlongAxis);

        // If compressed closer than rest distance, spring pushes back with 50% stiffness
        if (stretch < 0f)
        {
            forceMag *= 0.5f;
        }

        CurrentTensionMagnitude = MathF.Abs(forceMag);

        // Check break threshold
        if (CurrentTensionMagnitude > MaxTensionBreakForce)
        {
            IsActive = 0;
            tensionMagnitude = 0f;
            return Vector3.Zero;
        }

        tensionMagnitude = forceMag;
        return dir * forceMag;
    }

    /// <summary>
    /// Computes mass-weighted displacement deltas for attacker and defender over tick interval dt.
    /// Follows Rain World mass-ratio displacement sharing:
    /// Disp_Defender = +Force * (m_Attacker / (m_Attacker + m_Defender)) * (dt^2 / m_Defender)
    /// Disp_Attacker = -Force * (m_Defender / (m_Attacker + m_Defender)) * (dt^2 / m_Attacker)
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void CalculateDisplacements(
        in Vector3 forceOnDefender,
        float massAttackerKg,
        float massDefenderKg,
        float dt,
        out Vector3 dispAttacker,
        out Vector3 dispDefender)
    {
        float totalMass = MathF.Max(1.0f, massAttackerKg + massDefenderKg);
        float dtSq = dt * dt;

        float attackerWeight = massDefenderKg / totalMass;
        float defenderWeight = massAttackerKg / totalMass;

        dispDefender = forceOnDefender * (defenderWeight * (dtSq / MathF.Max(0.1f, massDefenderKg)));
        dispAttacker = -forceOnDefender * (attackerWeight * (dtSq / MathF.Max(0.1f, massAttackerKg)));
    }

    /// <summary>
    /// Releases an active entity-to-entity grapple with a momentum-conserving throw impulse (7A.R1).
    /// Deactivates the joint and returns recoil/throw velocity deltas.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void ReleaseThrowImpulse(
        float throwImpulseNs,
        in Vector3 throwDirection,
        float massAttackerKg,
        float massDefenderKg,
        out Vector3 attackerRecoilVel,
        out Vector3 defenderThrowVel)
    {
        IsActive = 0;
        CurrentTensionMagnitude = 0.0f;

        float dirLenSq = throwDirection.LengthSquared();
        if (throwImpulseNs <= 0.0f || dirLenSq <= 1e-8f)
        {
            attackerRecoilVel = Vector3.Zero;
            defenderThrowVel = Vector3.Zero;
            return;
        }

        Vector3 dir = throwDirection / MathF.Sqrt(dirLenSq);
        float safeAttackerMass = MathF.Max(1.0f, massAttackerKg);
        float safeDefenderMass = MathF.Max(1.0f, massDefenderKg);

        defenderThrowVel = dir * (throwImpulseNs / safeDefenderMass);
        attackerRecoilVel = -dir * (throwImpulseNs / safeAttackerMass);
    }

    public bool Equals(PhysicalGrappleJoint other) =>
        AttackerEntityId == other.AttackerEntityId &&
        DefenderEntityId == other.DefenderEntityId &&
        AttackerSocketId == other.AttackerSocketId &&
        DefenderSocketId == other.DefenderSocketId &&
        IsActive == other.IsActive;

    public override bool Equals(object? obj) => obj is PhysicalGrappleJoint other && Equals(other);
    public override int GetHashCode() => HashCode.Combine(AttackerEntityId, DefenderEntityId, AttackerSocketId, DefenderSocketId);
}
