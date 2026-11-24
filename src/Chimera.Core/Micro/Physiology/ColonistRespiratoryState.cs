using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Chimera.Core.Micro.Physiology;

/// <summary>
/// Clinical pathology stages of subterranean pulmonary fungal spore infection.
/// </summary>
public enum SporeSicknessStage : byte
{
    Clear = 0,             // PulmonarySporeLoad < 0.10
    MildIrritation = 1,    // 0.10 <= Load < 0.30 (Throat tickle, -3 mood, 90% breathing)
    FungalBronchitis = 2,  // 0.30 <= Load < 0.65 (Involuntary coughing spasms, -10 mood, 70% breathing, -20% speed)
    MycotoxicInfection = 3 // Load >= 0.65 (Severe pulmonary necrosis, pain shock, -18 mood, 45% breathing)
}

/// <summary>
/// Unmanaged 36-byte blittable struct modeling colonist pulmonary fungal spore inhalation,
/// gas mask charcoal filtration kinetics, involuntary coughing spasms, and antiseptic tincture cleansing.
/// Zero steady-state heap allocations across 60Hz discrete ticks (Law I, Law V, Law XI).
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct ColonistRespiratoryState : IEquatable<ColonistRespiratoryState>
{
    public float PulmonarySporeLoad;          // Circulating bronchial fungal particle load [0.0 to 1.0]
    public float GasMaskFilterIntegrity;       // Charcoal canister filtration efficiency [0.0 to 1.0] (1.0 = 95% filtration)
    public float CoughSpasmTimer;              // Seconds accumulator towards next involuntary coughing spasm
    public float CoughSpasmDurationRemaining; // Duration of active coughing fit (spastic movement interruption)
    public float LocalSporeAerosolTiter;       // Current ambient atmospheric spore density [0.0 to 1.0]
    public byte Flags;                         // Bit 0 = IsGasMaskEquipped, Bit 1 = InCoughingSpasm
    public ulong ContinuousTicksExposed;       // Continuous ticks in hazardous spore atmosphere

    public bool IsGasMaskEquipped
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        readonly get => (Flags & 0x01) != 0;
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        set => Flags = value ? (byte)(Flags | 0x01) : (byte)(Flags & ~0x01);
    }

    public bool InCoughingSpasm
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        readonly get => (Flags & 0x02) != 0;
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        set => Flags = value ? (byte)(Flags | 0x02) : (byte)(Flags & ~0x02);
    }

    public static ColonistRespiratoryState CreateDefault()
    {
        return new ColonistRespiratoryState
        {
            PulmonarySporeLoad = 0.0f,
            GasMaskFilterIntegrity = 1.0f,
            CoughSpasmTimer = 0.0f,
            CoughSpasmDurationRemaining = 0.0f,
            LocalSporeAerosolTiter = 0.0f,
            Flags = 0,
            ContinuousTicksExposed = 0
        };
    }

    /// <summary>
    /// Equips a Copper & Leather Spore Filter Gas Mask with pristine charcoal canister.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void EquipGasMask(float initialIntegrity = 1.0f)
    {
        IsGasMaskEquipped = true;
        GasMaskFilterIntegrity = Math.Clamp(initialIntegrity, 0.0f, 1.0f);
    }

    /// <summary>
    /// Removes the gas mask, exposing the airway directly to ambient atmosphere.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void UnequipGasMask()
    {
        IsGasMaskEquipped = false;
    }

    /// <summary>
    /// Discrete 60Hz tick simulation step for pulmonary inhalation, gas mask filtration, and coughing spasms.
    /// Pure C#, 0-byte steady-state GC allocation (Law I, Law V, Law XI).
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void StepSimulation(float ambientSporeDensity, float deltaSeconds = 1.0f / 60.0f)
    {
        LocalSporeAerosolTiter = Math.Clamp(ambientSporeDensity, 0.0f, 1.0f);

        // 1. Inhalation & Gas Mask Filtration ODE
        if (LocalSporeAerosolTiter > 0.01f)
        {
            ContinuousTicksExposed++;
            float inhaledSporeDensity = LocalSporeAerosolTiter;

            if (IsGasMaskEquipped && GasMaskFilterIntegrity > 0.01f)
            {
                // Gas mask filters up to 95% of airborne spores when filter is fresh
                float filtrationFactor = 0.95f * GasMaskFilterIntegrity;
                inhaledSporeDensity = LocalSporeAerosolTiter * (1.0f - filtrationFactor);

                // Charcoal filter canister gradually saturates under high spore load
                const float filterDepletionRate = 0.004f; // ~4 minutes in dense spore fog per canister
                GasMaskFilterIntegrity = Math.Max(0.0f, GasMaskFilterIntegrity - (LocalSporeAerosolTiter * filterDepletionRate * deltaSeconds));
            }

            // Inhalation rate into pulmonary alveolar tissue
            const float alveolarDepositionRate = 0.090f;
            PulmonarySporeLoad = Math.Min(1.0f, PulmonarySporeLoad + (inhaledSporeDensity * alveolarDepositionRate * deltaSeconds));
        }
        else
        {
            ContinuousTicksExposed = 0;
        }

        // 2. Natural Mucociliary Escalator Clearance (lungs naturally expel small particle loads in clean air)
        const float mucociliaryClearanceRate = 0.006f; // Slowly clears in clean air
        PulmonarySporeLoad = Math.Max(0.0f, PulmonarySporeLoad - (mucociliaryClearanceRate * deltaSeconds));

        // 3. Coughing Spasm State Machine
        if (CoughSpasmDurationRemaining > 0.0f)
        {
            CoughSpasmDurationRemaining = Math.Max(0.0f, CoughSpasmDurationRemaining - deltaSeconds);
            InCoughingSpasm = CoughSpasmDurationRemaining > 0.0f;
        }
        else
        {
            InCoughingSpasm = false;

            // Fungal Bronchitis triggers periodic involuntary coughing spasms
            if (PulmonarySporeLoad >= 0.30f)
            {
                CoughSpasmTimer += deltaSeconds;

                // Spasm frequency scales non-linearly with spore load (every 6s at high load, 12s at threshold)
                float spasmInterval = Math.Clamp(12.0f - ((PulmonarySporeLoad - 0.30f) * 15.0f), 4.0f, 12.0f);
                if (CoughSpasmTimer >= spasmInterval)
                {
                    CoughSpasmTimer = 0.0f;
                    InCoughingSpasm = true;
                    CoughSpasmDurationRemaining = 0.50f; // 0.5s sharp coughing fit
                }
            }
            else
            {
                CoughSpasmTimer = 0.0f;
            }
        }
    }

    /// <summary>
    /// Applies Cinder Tincture antiseptic wash directly purging pulmonary fungal spores.
    /// Synergy with Priority H & K brewing!
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void ApplyAntisepticCleansing(float cleansingEfficiency = 0.60f)
    {
        // Rapidly purges fungal spores from respiratory tract
        PulmonarySporeLoad = Math.Max(0.0f, PulmonarySporeLoad - (cleansingEfficiency * 0.50f));
        InCoughingSpasm = false;
        CoughSpasmDurationRemaining = 0.0f;
    }

    /// <summary>
    /// Current clinical pathology stage of pulmonary spore sickness.
    /// </summary>
    public readonly SporeSicknessStage SicknessStage
    {
        get
        {
            if (PulmonarySporeLoad < 0.10f) return SporeSicknessStage.Clear;
            if (PulmonarySporeLoad < 0.30f) return SporeSicknessStage.MildIrritation;
            if (PulmonarySporeLoad < 0.65f) return SporeSicknessStage.FungalBronchitis;
            return SporeSicknessStage.MycotoxicInfection;
        }
    }

    /// <summary>
    /// Net mood offset [-18.0, 0.0] caused by bronchial spore irritation.
    /// </summary>
    public readonly float MoodOffset
    {
        get
        {
            return SicknessStage switch
            {
                SporeSicknessStage.Clear => 0.0f,
                SporeSicknessStage.MildIrritation => -3.0f,
                SporeSicknessStage.FungalBronchitis => -10.0f,
                SporeSicknessStage.MycotoxicInfection => -18.0f,
                _ => 0.0f
            };
        }
    }

    /// <summary>
    /// Pulmonary breathing capacity multiplier [0.45, 1.0].
    /// </summary>
    public readonly float BreathingCapacityMultiplier
    {
        get
        {
            return SicknessStage switch
            {
                SporeSicknessStage.Clear => 1.0f,
                SporeSicknessStage.MildIrritation => 0.90f,
                SporeSicknessStage.FungalBronchitis => 0.70f,
                SporeSicknessStage.MycotoxicInfection => 0.45f,
                _ => 1.0f
            };
        }
    }

    /// <summary>
    /// Locomotion velocity multiplier [0.20, 1.0].
    /// Acute coughing spasms cause violent movement interruption (down to 20% speed).
    /// </summary>
    public readonly float LocomotionMultiplier
    {
        get
        {
            if (InCoughingSpasm) return 0.20f;

            return SicknessStage switch
            {
                SporeSicknessStage.Clear => 1.0f,
                SporeSicknessStage.MildIrritation => 0.95f,
                SporeSicknessStage.FungalBronchitis => 0.80f,
                SporeSicknessStage.MycotoxicInfection => 0.55f,
                _ => 1.0f
            };
        }
    }

    /// <summary>
    /// Hand-eye manipulation multiplier [0.50, 1.0].
    /// </summary>
    public readonly float ManipulationMultiplier
    {
        get
        {
            if (InCoughingSpasm) return 0.35f;

            return SicknessStage switch
            {
                SporeSicknessStage.Clear => 1.0f,
                SporeSicknessStage.MildIrritation => 0.95f,
                SporeSicknessStage.FungalBronchitis => 0.80f,
                SporeSicknessStage.MycotoxicInfection => 0.50f,
                _ => 1.0f
            };
        }
    }

    public readonly bool Equals(ColonistRespiratoryState other) =>
        PulmonarySporeLoad.Equals(other.PulmonarySporeLoad) &&
        GasMaskFilterIntegrity.Equals(other.GasMaskFilterIntegrity) &&
        Flags == other.Flags &&
        LocalSporeAerosolTiter.Equals(other.LocalSporeAerosolTiter);

    public override readonly bool Equals(object? obj) => obj is ColonistRespiratoryState other && Equals(other);

    public override readonly int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(PulmonarySporeLoad);
        hash.Add(GasMaskFilterIntegrity);
        hash.Add(Flags);
        hash.Add(LocalSporeAerosolTiter);
        return hash.ToHashCode();
    }
}
