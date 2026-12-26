using System;
using Chimera.Core.Micro.Physiology;

namespace Chimera.Core.Micro.Anatomy;

/// <summary>
/// Unmanaged, zero-allocation struct tracking pawn bodily health, part damage, pain, blood loss,
/// and computing continuous pawn capacities. Adheres to strict DoD memory invariants.
/// </summary>
public unsafe struct PawnHealthSet
{
    public fixed float PartHealth[PawnBodyPartRegistry.TotalParts];
    public fixed byte InstalledAugmentations[PawnBodyPartRegistry.TotalParts];
    public float BloodLoss; // [0.0, 1.0]; > 0.8 is fatal shock
    public float Pain;      // [0.0, 1.0]; >= 0.8 causes pain shock (downed)
    public bool IsDead;

    public static PawnHealthSet CreateFresh()
    {
        var set = new PawnHealthSet
        {
            BloodLoss = 0.0f,
            Pain = 0.0f,
            IsDead = false
        };

        for (int i = 0; i < PawnBodyPartRegistry.TotalParts; i++)
        {
            set.PartHealth[i] = PawnBodyPartRegistry.GetPart((PawnBodyPartIndex)i).MaxHp;
            set.InstalledAugmentations[i] = (byte)RunicAugmentationKind.None;
        }

        return set;
    }

    /// <summary>
    /// Computes overall normalized body health fraction [0.0..1.0] taking blood loss, pain, and death into account.
    /// </summary>
    public readonly float GetOverallHealthFraction() => IsDead ? 0.0f : Math.Clamp(1.0f - (BloodLoss * 0.7f + Pain * 0.3f), 0.0f, 1.0f);

    /// <summary>
    /// Inflicts damage onto a specific body part.
    /// Returns true if the part was destroyed or severed by this damage.
    /// </summary>
    public bool InflictDamage(PawnBodyPartIndex partIndex, float damageAmount)
    {
        if (IsDead || damageAmount <= 0.0f || (uint)partIndex >= PawnBodyPartRegistry.TotalParts) return false;

        int idx = (int)partIndex;
        PartHealth[idx] = MathF.Max(0.0f, PartHealth[idx] - damageAmount);

        // Pain accumulation: damage builds pain proportional to part sensitivity
        Pain = Math.Clamp(Pain + (damageAmount * 0.015f), 0.0f, 1.0f);

        // Check part destruction
        if (PartHealth[idx] <= 0.0f)
        {
            InstalledAugmentations[idx] = (byte)RunicAugmentationKind.None;
            ref readonly var info = ref PawnBodyPartRegistry.GetPart(partIndex);
            if (info.IsVital)
            {
                IsDead = true;
            }

            // Sever child parts in hierarchy
            AmputateChildren(partIndex);
            return true;
        }

        return false;
    }

    /// <summary>
    /// Amputates or completely destroys a body part and all its children.
    /// </summary>
    public void AmputatePart(PawnBodyPartIndex partIndex)
    {
        if ((uint)partIndex >= PawnBodyPartRegistry.TotalParts) return;

        int idx = (int)partIndex;
        PartHealth[idx] = 0.0f;
        InstalledAugmentations[idx] = (byte)RunicAugmentationKind.None;

        ref readonly var info = ref PawnBodyPartRegistry.GetPart(partIndex);
        if (info.IsVital)
        {
            IsDead = true;
        }

        AmputateChildren(partIndex);
    }

    private void AmputateChildren(PawnBodyPartIndex parentPart)
    {
        sbyte parentId = (sbyte)parentPart;
        for (int i = 0; i < PawnBodyPartRegistry.TotalParts; i++)
        {
            if (PawnBodyPartRegistry.GetPart((PawnBodyPartIndex)i).ParentIndex == parentId)
            {
                PartHealth[i] = 0.0f;
                InstalledAugmentations[i] = (byte)RunicAugmentationKind.None;
                AmputateChildren((PawnBodyPartIndex)i);
            }
        }
    }

    /// <summary>
    /// Returns the installed <see cref="RunicAugmentationKind"/> for the given body part.
    /// </summary>
    public readonly RunicAugmentationKind GetInstalledAugmentation(PawnBodyPartIndex partIndex)
    {
        if ((uint)partIndex >= PawnBodyPartRegistry.TotalParts) return RunicAugmentationKind.None;
        return (RunicAugmentationKind)InstalledAugmentations[(int)partIndex];
    }

    /// <summary>
    /// Installs or clears a <see cref="RunicAugmentationKind"/> on the given body part.
    /// Restores part health (and severed terminal extremity on limb replacements) when installing an augmentation.
    /// </summary>
    public void SetInstalledAugmentation(PawnBodyPartIndex partIndex, RunicAugmentationKind kind)
    {
        if ((uint)partIndex >= PawnBodyPartRegistry.TotalParts) return;

        int idx = (int)partIndex;
        InstalledAugmentations[idx] = (byte)kind;
        if (kind == RunicAugmentationKind.None) return;

        PartHealth[idx] = PawnBodyPartRegistry.GetPart(partIndex).MaxHp;

        // Full limb prosthetics/grafts restore missing terminal hand/foot connectors so capacity products remain valid.
        PawnBodyPartIndex? terminalExtremity = partIndex switch
        {
            PawnBodyPartIndex.LeftArm => PawnBodyPartIndex.LeftHand,
            PawnBodyPartIndex.RightArm => PawnBodyPartIndex.RightHand,
            PawnBodyPartIndex.LeftLeg => PawnBodyPartIndex.LeftFoot,
            PawnBodyPartIndex.RightLeg => PawnBodyPartIndex.RightFoot,
            _ => null
        };

        if (terminalExtremity is PawnBodyPartIndex ext && PartHealth[(int)ext] <= 0.0f)
        {
            PartHealth[(int)ext] = PawnBodyPartRegistry.GetPart(ext).MaxHp;
        }
    }

    /// <summary>
    /// Evaluates continuous health ratio [0.0, 1.0] of a specific body part.
    /// </summary>
    public readonly float GetPartEfficiency(PawnBodyPartIndex partIndex)
    {
        if ((uint)partIndex >= PawnBodyPartRegistry.TotalParts) return 0.0f;

        int idx = (int)partIndex;
        float max = PawnBodyPartRegistry.GetPart(partIndex).MaxHp;
        return max > 0.0f ? Math.Clamp(PartHealth[idx] / max, 0.0f, 1.0f) : 0.0f;
    }

    /// <summary>
    /// Evaluates continuous efficiency [0.0, 1.0+] of a specific body part, multiplying base health ratio
    /// by <see cref="RunicAugmentationDef.EfficiencyMultiplier"/> when an augmentation is installed.
    /// </summary>
    public readonly float GetAugmentedPartEfficiency(PawnBodyPartIndex partIndex)
    {
        float baseEff = GetPartEfficiency(partIndex);
        if (baseEff <= 0.0f) return 0.0f;

        RunicAugmentationKind kind = GetInstalledAugmentation(partIndex);
        if (kind == RunicAugmentationKind.None) return baseEff;

        float multiplier = RunicAugmentationRegistry.GetDef(kind).EfficiencyMultiplier;
        return baseEff * MathF.Max(0.0f, multiplier);
    }

    /// <summary>
    /// Computes continuous pawn functional capacities [0.0, 1.0+].
    /// </summary>
    public void CalculateCapacities(
        out float consciousness,
        out float moving,
        out float manipulation,
        out float sight,
        out float hearing,
        out float talking,
        out float breathing,
        out float bloodPumping)
    {
        if (IsDead)
        {
            consciousness = moving = manipulation = sight = hearing = talking = breathing = bloodPumping = 0.0f;
            return;
        }

        float brainEff = GetAugmentedPartEfficiency(PawnBodyPartIndex.Brain);
        float spineEff = GetAugmentedPartEfficiency(PawnBodyPartIndex.Spine);
        float neckEff = GetAugmentedPartEfficiency(PawnBodyPartIndex.Neck);
        float heartEff = GetAugmentedPartEfficiency(PawnBodyPartIndex.Heart);
        float lungEff = (GetAugmentedPartEfficiency(PawnBodyPartIndex.LeftLung) + GetAugmentedPartEfficiency(PawnBodyPartIndex.RightLung)) * 0.5f;

        breathing = lungEff * neckEff;
        bloodPumping = heartEff;

        // Consciousness rolls up brain, breathing, heart, blood loss, and pain
        float vitalSupport = (breathing * 0.5f + bloodPumping * 0.5f);
        float bloodLossDampener = MathF.Max(0.0f, 1.0f - (BloodLoss * 1.2f));
        float painConsciousnessDampener = MathF.Max(0.0f, 1.0f - (Pain * 0.40f));

        consciousness = brainEff * vitalSupport * bloodLossDampener * painConsciousnessDampener;
        consciousness = Math.Clamp(consciousness, 0.0f, 1.0f);

        if (consciousness <= 0.001f)
        {
            IsDead = true;
            consciousness = 0.0f;
        }

        // Sight: average of eyes
        sight = (GetAugmentedPartEfficiency(PawnBodyPartIndex.LeftEye) + GetAugmentedPartEfficiency(PawnBodyPartIndex.RightEye)) * 0.5f;

        // Hearing: average of ears
        hearing = (GetAugmentedPartEfficiency(PawnBodyPartIndex.LeftEar) + GetAugmentedPartEfficiency(PawnBodyPartIndex.RightEar)) * 0.5f;

        // Talking: jaw, tongue (assumed via jaw), hearing
        talking = GetAugmentedPartEfficiency(PawnBodyPartIndex.Jaw) * (0.8f + hearing * 0.2f);

        // Moving: average legs * spine * consciousness
        float legsEff = (GetAugmentedPartEfficiency(PawnBodyPartIndex.LeftLeg) * GetAugmentedPartEfficiency(PawnBodyPartIndex.LeftFoot)
                      + GetAugmentedPartEfficiency(PawnBodyPartIndex.RightLeg) * GetAugmentedPartEfficiency(PawnBodyPartIndex.RightFoot)) * 0.5f;
        moving = legsEff * spineEff * consciousness;

        // Manipulation: average arms * sight * consciousness
        float armsEff = (GetAugmentedPartEfficiency(PawnBodyPartIndex.LeftArm) * GetAugmentedPartEfficiency(PawnBodyPartIndex.LeftHand)
                       + GetAugmentedPartEfficiency(PawnBodyPartIndex.RightArm) * GetAugmentedPartEfficiency(PawnBodyPartIndex.RightHand)) * 0.5f;
        manipulation = armsEff * (0.5f + sight * 0.5f) * consciousness;
    }

    /// <summary>
    /// True if pawn is incapacitated (Downed) due to loss of legs, pain shock, or low consciousness.
    /// </summary>
    public readonly bool IsDowned
    {
        get
        {
            if (IsDead) return false;
            if (Pain >= 0.80f) return true; // Pain shock

            float legsEff = (GetAugmentedPartEfficiency(PawnBodyPartIndex.LeftLeg) + GetAugmentedPartEfficiency(PawnBodyPartIndex.RightLeg)) * 0.5f;
            float spineEff = GetAugmentedPartEfficiency(PawnBodyPartIndex.Spine);
            float brainEff = GetAugmentedPartEfficiency(PawnBodyPartIndex.Brain);

            return legsEff < 0.15f || spineEff < 0.15f || brainEff < 0.25f;
        }
    }

    /// <summary>
    /// Discrete 60Hz tick simulation step applying active pharmacokinetics (Cinder Tincture cellular healing & alcohol analgesia).
    /// Pure C#, 0-byte steady-state GC allocation (Law I, Law V, Law XI).
    /// </summary>
    public void StepPharmacokinetics(in ColonistPharmacokineticsRecord pk, float deltaSeconds = 1.0f / 60.0f)
    {
        if (IsDead) return;

        // 1. Analgesic Pain Dampening
        float painDampening = pk.PainDampeningRatio;
        if (painDampening > 0.001f)
        {
            // Rapidly soothes acute bodily pain
            Pain = Math.Clamp(Pain - (painDampening * deltaSeconds * 0.50f), 0.0f, 1.0f);
        }

        // 2. Cinder Tincture Accelerated Cellular Tissue Healing
        float healingMult = pk.CellularHealingMultiplier;
        if (healingMult > 1.01f)
        {
            // Base cellular repair of 0.40 HP/sec scaled by active tincture
            float deltaHeal = 0.40f * healingMult * deltaSeconds;

            for (int i = 0; i < PawnBodyPartRegistry.TotalParts; i++)
            {
                float maxHp = PawnBodyPartRegistry.GetPart((PawnBodyPartIndex)i).MaxHp;
                if (PartHealth[i] > 0.0f && PartHealth[i] < maxHp)
                {
                    PartHealth[i] = Math.Min(maxHp, PartHealth[i] + deltaHeal);
                }
            }
        }
    }
}
