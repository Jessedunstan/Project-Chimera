using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Chimera.Core.Physics;

/// <summary>
/// Unmanaged 32-byte continuous magnetic buoyancy evaluation for Malachor V (ATMOSFAR sky physics).
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4, Size = 32)]
public readonly struct ShatteredSpireBuoyancyState
{
    public readonly float MagneticFieldStrength01;     // 4 bytes: B(y) normalized [0..1]
    public readonly float UpwardMagneticLiftNewtons;   // 4 bytes: m_malachor * alpha_mag * B(y)
    public readonly float DownwardGravityNewtons;      // 4 bytes: m_total * g
    public readonly float NetVerticalAccelMs2;         // 4 bytes: (F_lift - F_grav) / m_total (+ = rises, - = falls)
    public readonly float EffectiveGravityScale;       // 4 bytes: 1.0 = normal, 0.0 = weightless float, <0 = shoots upward
    public readonly float EquilibriumAltitudeM;        // 4 bytes: Exact altitude Y_eq where F_lift(Y_eq) == F_grav
    public readonly byte IsLevitationPositive;         // 1 byte
    public readonly byte Pad0;
    public readonly byte Pad1;
    public readonly byte Pad2;
    public readonly float Pad3;                        // 4 bytes -> 32B exact

    public ShatteredSpireBuoyancyState(
        float magneticFieldStrength01,
        float upwardMagneticLiftNewtons,
        float downwardGravityNewtons,
        float netVerticalAccelMs2,
        float effectiveGravityScale,
        float equilibriumAltitudeM)
    {
        MagneticFieldStrength01 = magneticFieldStrength01;
        UpwardMagneticLiftNewtons = upwardMagneticLiftNewtons;
        DownwardGravityNewtons = downwardGravityNewtons;
        NetVerticalAccelMs2 = netVerticalAccelMs2;
        EffectiveGravityScale = effectiveGravityScale;
        EquilibriumAltitudeM = equilibriumAltitudeM;
        IsLevitationPositive = (byte)(netVerticalAccelMs2 > 0.05f ? 1 : 0);
        Pad0 = 0;
        Pad1 = 0;
        Pad2 = 0;
        Pad3 = 0f;
    }

    public bool IsFloatingOrRising => IsLevitationPositive != 0 || EffectiveGravityScale <= 0.05f;
}

/// <summary>
/// Pure C# Malachor V Planetary Magnetic Field &amp; Buoyancy Equilibrium Engine.
/// - Planetary geomagnetic field B(y) stays strong at low/mid altitudes and tapers off rapidly
///   above CriticalTaperAltitudeM (~135m -> 215m).
/// - Both floating sky islands (core Malachor V vs. soil/rock overburden) and entities carrying
///   Malachor V shards obey the exact same force-balance law: F_lift(y) = m_malachor * alpha * B(y).
/// Zero steady-state GC allocations.
/// </summary>
public static class ShatteredSpireBuoyancyEngine
{
    public const float GravityMs2 = 9.81f;

    /// <summary>
    /// Base specific magnetic lift ratio (N per kg of Malachor V at B=1.0).
    /// 6.5x g means ~15.4% Malachor V mass fraction is neutral buoyancy at low altitude,
    /// and a pure Malachor V core (100%) stabilizes near the upper magnetic taper ceiling!
    /// </summary>
    public const float SpecificMagneticLiftPerKg = 6.5f * GravityMs2;

    /// <summary>Altitude (m) where the planetary magnetic field begins tapering rapidly.</summary>
    public const float CriticalTaperAltitudeM = 135.0f;

    /// <summary>Upper ceiling (m) where the magnetic field vanishes to near-zero.</summary>
    public const float MaxMagneticCeilingM = 215.0f;

    /// <summary>
    /// Evaluates normalized planetary magnetic field intensity B(y) in [0..1].
    /// Strong and nearly uniform below CriticalTaperAltitudeM, then tapers off rapidly
    /// via smooth inverse-quadratic falloff so levitating bodies lock into stable altitude bands.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float EvaluateMagneticFieldStrength01(float altitudeMeters)
    {
        if (altitudeMeters <= CriticalTaperAltitudeM)
        {
            return 1.0f;
        }
        if (altitudeMeters >= MaxMagneticCeilingM)
        {
            return 0.0f;
        }

        float t = (altitudeMeters - CriticalTaperAltitudeM) / (MaxMagneticCeilingM - CriticalTaperAltitudeM);
        float inv = 1.0f - t;
        // Rapid quadratic-smoothstep taper at high altitude
        return inv * inv * (1.0f + 0.5f * t);
    }

    /// <summary>
    /// Computes the exact magnetic equilibrium altitude Y_eq (meters) where F_lift(Y_eq) == F_gravity
    /// for a body or floating island with <paramref name="malachorMassKg"/> and <paramref name="totalMassKg"/>.
    /// Islands with heavy dirt/rock overburden stabilize lower; pure Malachor V cores float higher.
    /// </summary>
    public static float EvaluateEquilibriumAltitudeMeters(float malachorMassKg, float totalMassKg)
    {
        float safeTotal = MathF.Max(0.01f, totalMassKg);
        float safeMalachor = Math.Clamp(malachorMassKg, 0.0f, safeTotal);
        if (safeMalachor <= 1e-5f) return 0.0f;

        float maxLiftN = safeMalachor * SpecificMagneticLiftPerKg;
        float weightN = safeTotal * GravityMs2;

        // Insufficient Malachor V to overcome total weight -> reduces weight on ground, cannot levitate
        if (maxLiftN < weightN)
        {
            return 0.0f;
        }

        float requiredB = Math.Clamp(weightN / maxLiftN, 0.0f, 1.0f);
        // Binary search monotonic B(y) on [CriticalTaperAltitudeM .. MaxMagneticCeilingM] in 16 steps (0 GC, <100ns)
        float lo = CriticalTaperAltitudeM;
        float hi = MaxMagneticCeilingM;
        for (int i = 0; i < 16; i++)
        {
            float mid = 0.5f * (lo + hi);
            if (EvaluateMagneticFieldStrength01(mid) >= requiredB)
                lo = mid;
            else
                hi = mid;
        }
        return 0.5f * (lo + hi);
    }

    /// <summary>
    /// Evaluates continuous buoyancy forces for an entity (player, colonist, or air creature) carrying
    /// <paramref name="carriedMalachorKg"/> at <paramref name="currentAltitudeM"/>.
    /// Small shards reduce weight; sufficient shards float or shoot the carrier upward until Y_eq.
    /// <paramref name="liftMalachorKg"/>: the Malachor mass that pulls on the field (a lodestone rune shard pulls more than its
    /// mass, <c>RuneEnchanting.MalachorLiftKg</c>); below 0 it is <paramref name="carriedMalachorKg"/>. The weight uses the real mass.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ShatteredSpireBuoyancyState EvaluateCarriedBuoyancy(
        float carrierDryMassKg,
        float carriedMalachorKg,
        float currentAltitudeM,
        float liftMalachorKg = -1f)
    {
        float safeDry = MathF.Max(1.0f, carrierDryMassKg);
        float safeMalachor = MathF.Max(0.0f, carriedMalachorKg);
        float totalMass = safeDry + safeMalachor;
        float pulling = liftMalachorKg < 0f ? safeMalachor : liftMalachorKg;

        float bField = EvaluateMagneticFieldStrength01(currentAltitudeM);
        float fLift = pulling * SpecificMagneticLiftPerKg * bField;
        float fGrav = totalMass * GravityMs2;
        float netAccel = (fLift - fGrav) / totalMass;
        float gravScale = 1.0f - (fLift / fGrav);
        float yEq = EvaluateEquilibriumAltitudeMeters(safeMalachor, totalMass);

        return new ShatteredSpireBuoyancyState(bField, fLift, fGrav, netAccel, gravScale, yEq);
    }
}
