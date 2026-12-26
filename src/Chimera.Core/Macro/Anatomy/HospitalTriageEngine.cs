using System;
using System.Runtime.InteropServices;
using Chimera.Core.Micro.Anatomy;

namespace Chimera.Core.Macro.Anatomy;

/// <summary>
/// Triage urgency classification for wounded patients awaiting or receiving hospital care.
/// </summary>
public enum TriagePriority : byte
{
    None = 0,
    Minor = 1,
    Urgent = 2,
    Critical = 3,
    Immediate = 4
}

/// <summary>
/// Unmanaged descriptor for a physical infirmary/hospital bed slot.
/// Zero heap allocations.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct HospitalBedSlot
{
    public int SlotIndex;
    public int WorldX;
    public int WorldY;
    public int WorldZ;
    public ulong PatientEntityId;
    public ulong AssignedDoctorEntityId;
    public float Cleanliness01;    // [0.0, 1.0]: 0 = filthy/septic risk, 1 = sterile
    public float MedicalQuality01; // [0.0, 1.0]: bed comfort & surgical support
    public byte IsOccupied;        // 0 = free, 1 = occupied
    public byte IsSterile;         // 1 when Cleanliness01 >= 0.70f

    public readonly bool Occupied => IsOccupied != 0;

    /// <summary>
    /// Hygiene multiplier applied to infection progression (&lt; 1.0 slows infection; &gt; 1.0 accelerates it).
    /// Clean beds (&gt;= 0.70) suppress infection growth; dirty beds amplify it.
    /// </summary>
    public readonly float HygieneInfectionMultiplier =>
        Math.Clamp(1.45f - (0.90f * Math.Clamp(Cleanliness01, 0.0f, 1.0f)), 0.45f, 1.45f);

    /// <summary>
    /// Hygiene multiplier applied to patient immunity buildup (&gt;= 0.80f).
    /// </summary>
    public readonly float HygieneImmunityMultiplier =>
        0.80f + (0.55f * Math.Clamp(Cleanliness01, 0.0f, 1.0f));
}

/// <summary>
/// Unmanaged wound stabilization state: triage priority, bone-setting, splint, suture, and crutch mobility assist.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct WoundTreatmentState
{
    public ulong PatientEntityId;
    public TriagePriority Priority;
    public byte IsBoneSet;
    public byte HasSplint;
    public byte HasSuture;
    public byte HasCrutchAssist;
    public int AssignedBedSlot; // -1 if unassigned
    public float TriageUrgencyScore;
    public float BoneSettingQuality01;
    public float SplintQuality01;
    public float SutureQuality01;
    public float CrutchMobilityAssist01;

    public readonly float HealingMultiplier
    {
        get
        {
            float mult = 1.0f;
            if (IsBoneSet != 0) mult += 0.25f * Math.Clamp(BoneSettingQuality01, 0.0f, 1.0f);
            if (HasSplint != 0) mult += 0.40f * Math.Clamp(SplintQuality01, 0.0f, 1.0f);
            if (HasSuture != 0) mult += 0.65f * Math.Clamp(SutureQuality01, 0.0f, 1.0f);
            return mult;
        }
    }

    public static WoundTreatmentState CreateDefault(ulong patientEntityId = 0) => new()
    {
        PatientEntityId = patientEntityId,
        Priority = TriagePriority.None,
        AssignedBedSlot = -1
    };
}

/// <summary>
/// Unmanaged state tracking the continuous <see cref="Infection01"/> vs <see cref="Immunity01"/> race,
/// sepsis threshold, and clean/dirty bed hygiene modulation.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct WoundInfectionState
{
    public const float DefaultSepsisThreshold01 = 0.80f;

    public ulong PatientEntityId;
    public PawnBodyPartIndex AffectedPart;
    public byte IsActive;
    public byte IsCured;
    public byte IsFatalSepsis;
    public float Infection01;
    public float Immunity01;
    public float SepsisThreshold01;
    public float BedHygieneMultiplier;

    public readonly bool IsSeptic => IsActive != 0 && Infection01 >= (SepsisThreshold01 > 0.0f ? SepsisThreshold01 : DefaultSepsisThreshold01);

    public static WoundInfectionState CreateActive(
        ulong patientEntityId,
        PawnBodyPartIndex part,
        float initialInfection01 = 0.08f,
        float initialImmunity01 = 0.0f,
        float sepsisThreshold01 = DefaultSepsisThreshold01) => new()
    {
        PatientEntityId = patientEntityId,
        AffectedPart = part,
        IsActive = 1,
        IsCured = 0,
        IsFatalSepsis = 0,
        Infection01 = Math.Clamp(initialInfection01, 0.0f, 1.0f),
        Immunity01 = Math.Clamp(initialImmunity01, 0.0f, 1.0f),
        SepsisThreshold01 = Math.Clamp(sepsisThreshold01, 0.30f, 0.99f),
        BedHygieneMultiplier = 1.0f
    };
}

/// <summary>
/// Pure C# hospital triage, bed assignment, wound stabilization, and infection-vs-immunity simulation engine.
/// Pre-allocates fixed capacity pools on construction for 0-byte steady-state GC allocation at 60Hz.
/// </summary>
public sealed class HospitalTriageEngine
{
    public const float FixedDeltaTime = 1.0f / 60.0f;
    public const float BaseInfectionRatePerSec = 0.012f;
    public const float BaseImmunityRatePerSec = 0.015f;

    private readonly HospitalBedSlot[] _beds;
    private int _registeredBedCount;

    public HospitalTriageEngine(int bedCapacity = 16)
    {
        int cap = Math.Clamp(bedCapacity, 1, 256);
        _beds = new HospitalBedSlot[cap];
        for (int i = 0; i < cap; i++)
        {
            _beds[i] = new HospitalBedSlot
            {
                SlotIndex = i,
                Cleanliness01 = 0.85f,
                MedicalQuality01 = 0.80f,
                IsSterile = 1
            };
        }
    }

    public int BedCapacity => _beds.Length;
    public int RegisteredBedCount => _registeredBedCount;
    public ReadOnlySpan<HospitalBedSlot> Beds => _beds.AsSpan(0, _registeredBedCount);
    public Span<HospitalBedSlot> MutableBeds => _beds.AsSpan(0, _registeredBedCount);

    public int CountOccupiedBeds()
    {
        int count = 0;
        for (int i = 0; i < _registeredBedCount; i++)
        {
            if (_beds[i].IsOccupied != 0) count++;
        }
        return count;
    }

    /// <summary>
    /// Registers a hospital bed slot at the specified voxel coordinates. Zero heap allocation.
    /// </summary>
    public int RegisterBed(int worldX, int worldY, int worldZ, float cleanliness01 = 0.85f, float medicalQuality01 = 0.80f)
    {
        if (_registeredBedCount >= _beds.Length) return -1;

        int idx = _registeredBedCount++;
        float clean = Math.Clamp(cleanliness01, 0.0f, 1.0f);
        _beds[idx] = new HospitalBedSlot
        {
            SlotIndex = idx,
            WorldX = worldX,
            WorldY = worldY,
            WorldZ = worldZ,
            PatientEntityId = 0,
            AssignedDoctorEntityId = 0,
            Cleanliness01 = clean,
            MedicalQuality01 = Math.Clamp(medicalQuality01, 0.1f, 1.0f),
            IsOccupied = 0,
            IsSterile = (byte)(clean >= 0.70f ? 1 : 0)
        };
        return idx;
    }

    public void SetBedCleanliness(int bedSlotIndex, float cleanliness01)
    {
        if ((uint)bedSlotIndex >= (uint)_registeredBedCount) return;
        float clean = Math.Clamp(cleanliness01, 0.0f, 1.0f);
        _beds[bedSlotIndex].Cleanliness01 = clean;
        _beds[bedSlotIndex].IsSterile = (byte)(clean >= 0.70f ? 1 : 0);
    }

    /// <summary>
    /// Evaluates triage priority and continuous urgency score from blood loss, pain, vital part damage, and sepsis risk.
    /// </summary>
    public static TriagePriority EvaluateTriagePriority(
        in PawnHealthSet health,
        in WoundInfectionState infection,
        out float urgencyScore)
    {
        if (health.IsDead)
        {
            urgencyScore = 0.0f;
            return TriagePriority.None;
        }

        float minPartEff = 1.0f;
        for (int i = 0; i < PawnBodyPartRegistry.TotalParts; i++)
        {
            float eff = health.GetPartEfficiency((PawnBodyPartIndex)i);
            if (eff > 0.0f && eff < minPartEff) minPartEff = eff;
        }

        float infectionDelta = infection.IsActive != 0 ? Math.Max(0.0f, infection.Infection01 - infection.Immunity01 * 0.5f) : 0.0f;
        urgencyScore = (health.BloodLoss * 3.0f) + (health.Pain * 1.5f) + ((1.0f - minPartEff) * 1.2f) + (infectionDelta * 2.0f);

        if (health.BloodLoss >= 0.45f || infection.IsSeptic || minPartEff < 0.25f)
            return TriagePriority.Immediate;
        if (health.BloodLoss >= 0.20f || health.Pain >= 0.55f || minPartEff < 0.55f || (infection.IsActive != 0 && infection.Infection01 >= 0.40f))
            return TriagePriority.Critical;
        if (health.Pain >= 0.20f || minPartEff < 0.85f || infection.IsActive != 0)
            return TriagePriority.Urgent;
        if (minPartEff < 0.99f || health.BloodLoss > 0.01f || health.Pain > 0.01f)
            return TriagePriority.Minor;

        return TriagePriority.None;
    }

    /// <summary>
    /// Applies bone-setting, splint, suture, and crutch mobility assist to a patient's <see cref="WoundTreatmentState"/>.
    /// </summary>
    public static void ApplyTreatment(
        ref WoundTreatmentState treatment,
        bool setBone,
        bool applySplint,
        bool applySuture,
        bool grantCrutch,
        float doctorSkill01)
    {
        float quality = Math.Clamp(doctorSkill01, 0.1f, 1.0f);
        if (setBone)
        {
            treatment.IsBoneSet = 1;
            treatment.BoneSettingQuality01 = Math.Max(treatment.BoneSettingQuality01, quality);
        }
        if (applySplint)
        {
            treatment.HasSplint = 1;
            treatment.SplintQuality01 = Math.Max(treatment.SplintQuality01, quality);
        }
        if (applySuture)
        {
            treatment.HasSuture = 1;
            treatment.SutureQuality01 = Math.Max(treatment.SutureQuality01, quality);
        }
        if (grantCrutch)
        {
            treatment.HasCrutchAssist = 1;
            treatment.CrutchMobilityAssist01 = Math.Max(treatment.CrutchMobilityAssist01, 0.45f + 0.55f * quality);
        }
    }

    /// <summary>
    /// Computes effective moving capacity when crutch mobility assist compensates for leg/foot impairment.
    /// </summary>
    public static float ComputeCrutchAssistedMoving(float baseMovingCapacity, in WoundTreatmentState treatment)
    {
        if (treatment.HasCrutchAssist == 0) return baseMovingCapacity;
        float floorBoost = 0.35f * Math.Clamp(treatment.CrutchMobilityAssist01, 0.0f, 1.0f);
        return Math.Max(baseMovingCapacity, Math.Min(0.70f, baseMovingCapacity + floorBoost));
    }

    /// <summary>
    /// Assigns an injured/infected patient to the cleanest unoccupied <see cref="HospitalBedSlot"/>.
    /// Returns assigned slot index, or -1 if no bed is available or triage priority is None.
    /// </summary>
    public int AssignPatientToBestBed(
        ulong patientEntityId,
        ref WoundTreatmentState treatment,
        in PawnHealthSet health,
        in WoundInfectionState infection)
    {
        treatment.PatientEntityId = patientEntityId;
        treatment.Priority = EvaluateTriagePriority(in health, in infection, out float score);
        treatment.TriageUrgencyScore = score;

        if (treatment.Priority == TriagePriority.None)
        {
            ReleaseBed(patientEntityId);
            treatment.AssignedBedSlot = -1;
            return -1;
        }

        // Keep existing bed if still valid and assigned to this patient.
        if ((uint)treatment.AssignedBedSlot < (uint)_registeredBedCount &&
            _beds[treatment.AssignedBedSlot].IsOccupied != 0 &&
            _beds[treatment.AssignedBedSlot].PatientEntityId == patientEntityId)
        {
            return treatment.AssignedBedSlot;
        }

        int bestIdx = -1;
        float bestScore = float.MinValue;
        for (int i = 0; i < _registeredBedCount; i++)
        {
            if (_beds[i].IsOccupied != 0 && _beds[i].PatientEntityId != patientEntityId) continue;
            float bedScore = (_beds[i].Cleanliness01 * 2.0f) + _beds[i].MedicalQuality01;
            if (bedScore > bestScore)
            {
                bestScore = bedScore;
                bestIdx = i;
            }
        }

        if (bestIdx >= 0)
        {
            _beds[bestIdx].IsOccupied = 1;
            _beds[bestIdx].PatientEntityId = patientEntityId;
            treatment.AssignedBedSlot = bestIdx;
        }

        return bestIdx;
    }

    public void ReleaseBed(ulong patientEntityId)
    {
        for (int i = 0; i < _registeredBedCount; i++)
        {
            if (_beds[i].IsOccupied != 0 && _beds[i].PatientEntityId == patientEntityId)
            {
                _beds[i].IsOccupied = 0;
                _beds[i].PatientEntityId = 0;
                _beds[i].AssignedDoctorEntityId = 0;
            }
        }
    }

    /// <summary>
    /// Advances the continuous infection vs immunity race at 60Hz, applying clean vs dirty bed hygiene multipliers.
    /// </summary>
    public static void StepInfectionImmunityRace(
        ref WoundInfectionState infection,
        float bedCleanliness01,
        float bloodPumping01,
        float antibioticBoost01 = 0.0f,
        float dtSeconds = FixedDeltaTime)
    {
        if (infection.IsActive == 0 || infection.IsCured != 0 || infection.IsFatalSepsis != 0) return;

        float clean = Math.Clamp(bedCleanliness01, 0.0f, 1.0f);
        float hygieneMult = Math.Clamp(1.45f - (0.90f * clean), 0.45f, 1.45f);
        float immunityHygieneMult = 0.80f + (0.55f * clean);
        infection.BedHygieneMultiplier = hygieneMult;

        float immunityRate = BaseImmunityRatePerSec * immunityHygieneMult * (0.65f + 0.35f * Math.Clamp(bloodPumping01, 0.1f, 1.5f)) * (1.0f + Math.Clamp(antibioticBoost01, 0.0f, 1.0f));
        float infectionRate = BaseInfectionRatePerSec * hygieneMult * (1.0f - 0.30f * Math.Clamp(antibioticBoost01, 0.0f, 1.0f));

        infection.Immunity01 = Math.Clamp(infection.Immunity01 + (immunityRate * dtSeconds), 0.0f, 1.0f);
        infection.Infection01 = Math.Clamp(infection.Infection01 + (infectionRate * dtSeconds), 0.0f, 1.0f);

        if (infection.Immunity01 >= 1.0f && infection.Immunity01 >= infection.Infection01)
        {
            infection.IsCured = 1;
            infection.IsActive = 0;
            infection.Infection01 = Math.Max(0.0f, infection.Infection01 * 0.25f);
        }
        else if (infection.Infection01 >= 1.0f && infection.Immunity01 < 1.0f)
        {
            infection.IsFatalSepsis = 1;
        }
    }

    /// <summary>
    /// 60Hz steady-state zero-allocation simulation tick for hospital triage, bed assignment,
    /// infection vs immunity race, and splint/suture accelerated tissue recovery.
    /// </summary>
    public unsafe void StepTick(
        ulong microTickIndex,
        ref PawnHealthSet health,
        ref WoundTreatmentState treatment,
        ref WoundInfectionState infection,
        ulong patientEntityId = 201,
        float antibioticBoost01 = 0.0f,
        float dtSeconds = FixedDeltaTime)
    {
        if (health.IsDead)
        {
            ReleaseBed(patientEntityId);
            treatment.AssignedBedSlot = -1;
            treatment.Priority = TriagePriority.None;
            return;
        }

        int bedIdx = AssignPatientToBestBed(patientEntityId, ref treatment, in health, in infection);
        float bedCleanliness = (uint)bedIdx < (uint)_registeredBedCount ? _beds[bedIdx].Cleanliness01 : 0.35f;
        float bedQualityBonus = (uint)bedIdx < (uint)_registeredBedCount ? (1.0f + 0.35f * _beds[bedIdx].MedicalQuality01) : 1.0f;

        health.CalculateCapacities(out _, out _, out _, out _, out _, out _, out _, out float bloodPumping);

        // 1. Advance infection vs immunity race
        if (infection.IsActive != 0)
        {
            StepInfectionImmunityRace(ref infection, bedCleanliness, bloodPumping, antibioticBoost01, dtSeconds);

            if (infection.IsFatalSepsis != 0)
            {
                health.IsDead = true;
                return;
            }

            if (infection.IsSeptic)
            {
                // Sepsis induces systemic pain and slow organ deterioration until cured.
                health.Pain = Math.Clamp(health.Pain + (0.04f * dtSeconds), 0.0f, 1.0f);
                if (microTickIndex % 30 == 0)
                {
                    health.InflictDamage(infection.AffectedPart, 0.15f);
                }
            }
        }

        // 2. Apply splint / suture / bone-setting / bed hygiene healing multipliers onto injured parts.
        float totalHealMult = treatment.HealingMultiplier * bedQualityBonus;
        if (treatment.AssignedBedSlot >= 0 || totalHealMult > 1.01f)
        {
            float basePartHealPerSec = 0.25f;
            float deltaHeal = basePartHealPerSec * totalHealMult * dtSeconds;

            for (int i = 0; i < PawnBodyPartRegistry.TotalParts; i++)
            {
                float maxHp = PawnBodyPartRegistry.GetPart((PawnBodyPartIndex)i).MaxHp;
                if (health.PartHealth[i] > 0.0f && health.PartHealth[i] < maxHp)
                {
                    health.PartHealth[i] = MathF.Min(maxHp, health.PartHealth[i] + deltaHeal);
                }
            }

            if (treatment.HasSuture != 0 && health.BloodLoss > 0.0f)
            {
                health.BloodLoss = MathF.Max(0.0f, health.BloodLoss - (0.025f * treatment.SutureQuality01 * dtSeconds));
            }
        }
    }
}
