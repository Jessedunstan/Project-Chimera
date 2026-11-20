using System;
using Chimera.Core.Contracts;
using Chimera.Core.MathEngine;
using Chimera.Core.Micro.Psychology;

namespace Chimera.Core.Micro.Needs;

/// <summary>
/// High-performance, zero-allocation physiological and psychological need tracker for pawn entities.
/// Updates continuously over 1Hz discrete simulation ticks.
/// </summary>
public sealed class PawnNeedTracker : ISliderModifiable
{
    public ulong EntityId { get; }

    // Primary need levels [0.0, 1.0]
    public float FoodSaturation { get; set; } = 0.80f;
    public float RestEnergy { get; set; } = 0.90f;
    public float JoyLevel { get; set; } = 0.70f;
    public float ComfortLevel { get; set; } = 0.50f;
    public float BeautyLevel { get; set; } = 0.0f;
    public float OutdoorsExposure { get; set; } = 0.80f;

    // Environmental targets for asymptotic approach
    public float TargetComfort { get; set; } = 0.50f;
    public float TargetBeauty { get; set; } = 0.0f;

    // Pawn physical attributes & states
    public float BodyMassKg { get; set; } = 70.0f;
    public float PhysicalExertion { get; set; } = 0.0f;
    public bool IsSleeping { get; set; } = false;
    public bool IsIndoors { get; set; } = false;
    public float BedQualityComfort { get; set; } = 0.75f;

    // Subterranean Species & Spatial Comfort Acclimation (Law XI)
    private SubterraneanSpeciesKind _species = SubterraneanSpeciesKind.Dwarf;
    public SubterraneanSpeciesKind Species
    {
        get => _species;
        set
        {
            _species = value;
            SpatialComfort.Species = value;
        }
    }
    public SpatialComfortProfile SpatialComfort;

    // Fixed array for recreation tolerances (0 steady-state allocs)
    private readonly float[] _recreationTolerances = new float[(int)RecreationKind.Count];

    // Fixed array for chemical dependencies
    private readonly ChemicalDependencyRecord[] _chemicalDependencies = new ChemicalDependencyRecord[(int)ChemicalKind.Count];

    public PawnNeedTracker(ulong entityId, SubterraneanSpeciesKind species = SubterraneanSpeciesKind.Dwarf)
    {
        EntityId = entityId;
        _species = species;
        SpatialComfort = SpatialComfortProfile.Create(species);
        for (int i = 0; i < (int)ChemicalKind.Count; i++)
        {
            _chemicalDependencies[i] = ChemicalDependencyRecord.Create((ChemicalKind)i);
        }
    }

    /// <summary>
    /// Updates the pawn's spatial psychological profile from a physical voxel enclosure scan.
    /// Pure C#, 0-byte steady-state GC allocation.
    /// </summary>
    public void UpdateSpatialPsychology(in EnclosureVoxelScan scan, ulong tickDelta = 1)
    {
        SpatialComfort.Species = _species;
        SubterraneanPsychologyEngine.UpdatePsychology(in scan, ref SpatialComfort, tickDelta);
    }

    /// <summary>
    /// Gets tolerance for a specific recreation kind.
    /// </summary>
    public float GetRecreationTolerance(RecreationKind kind) => _recreationTolerances[(int)kind];

    /// <summary>
    /// Gets reference to a chemical dependency record.
    /// </summary>
    public ref ChemicalDependencyRecord GetChemicalDependency(ChemicalKind kind) => ref _chemicalDependencies[(int)kind];

    /// <summary>
    /// Adds food/nutrition to saturation.
    /// </summary>
    public void IngestFood(float nutritionAmount)
    {
        FoodSaturation = Math.Clamp(FoodSaturation + nutritionAmount, 0.0f, 1.0f);
    }

    /// <summary>
    /// Gained recreation from an activity, accounting for boredom tolerance.
    /// </summary>
    public void GainRecreation(RecreationKind kind, float rawJoyAmount)
    {
        int idx = (int)kind;
        float effective = ContinuousNeedCurves.ComputeEffectiveRecreationGain(rawJoyAmount, _recreationTolerances[idx]);
        JoyLevel = Math.Clamp(JoyLevel + effective, 0.0f, 1.0f);

        // Build tolerance to this recreation kind
        _recreationTolerances[idx] = Math.Clamp(
            _recreationTolerances[idx] + (rawJoyAmount * NeedConstants.RecreationToleranceBuildPerJoyPoint),
            0.0f,
            1.0f);
    }

    /// <summary>
    /// Ingests a chemical substance.
    /// </summary>
    public void IngestDrug(ChemicalKind kind, float doseAmount, ulong currentTick, float addictiveness = 0.02f)
    {
        _chemicalDependencies[(int)kind].IngestDose(doseAmount, currentTick, addictiveness);
    }

    /// <summary>
    /// Advances all needs over elapsed discrete simulation ticks (1Hz).
    /// Zero heap allocations.
    /// </summary>
    public void StepSimulationTicks(ulong currentSimulationTick, long elapsedTicks = 1)
    {
        if (elapsedTicks <= 0) return;

        // 1. Food decay
        float foodBurn = ContinuousNeedCurves.ComputeMetabolicConsumption(BodyMassKg, PhysicalExertion) * elapsedTicks;
        FoodSaturation = MathF.Max(0.0f, FoodSaturation - foodBurn);

        // 2. Rest decay / sleep recovery
        if (IsSleeping)
        {
            // Sleeping restores rest proportional to bed quality
            float restGain = NeedConstants.BaseRestGainPerTick * (0.5f + BedQualityComfort * 0.7f) * elapsedTicks;
            RestEnergy = MathF.Min(1.0f, RestEnergy + restGain);
            // Sleeping entities track target comfort to bed comfort
            TargetComfort = BedQualityComfort;
        }
        else
        {
            float exertionFatigueMultiplier = 1.0f + PhysicalExertion * 0.8f;
            float restDecay = NeedConstants.BaseRestDecayPerTick * exertionFatigueMultiplier * elapsedTicks;
            RestEnergy = MathF.Max(0.0f, RestEnergy - restDecay);
        }

        // 3. Joy decay
        float joyDecay = NeedConstants.BaseJoyDecayPerTick * elapsedTicks;
        JoyLevel = MathF.Max(0.0f, JoyLevel - joyDecay);

        // 4. Comfort asymptotic convergence toward TargetComfort
        ComfortLevel = ContinuousNeedCurves.StepAsymptoticValue(
            ComfortLevel,
            TargetComfort,
            NeedConstants.ComfortApproachHalfLifeSeconds,
            elapsedTicks);

        // 5. Beauty asymptotic convergence toward TargetBeauty
        BeautyLevel = ContinuousNeedCurves.StepAsymptoticValue(
            BeautyLevel,
            TargetBeauty,
            NeedConstants.BeautyApproachHalfLifeSeconds,
            elapsedTicks);

        // 6. Outdoors exposure & cabin fever decay
        if (IsIndoors)
        {
            // Law XI: For Dwarfs in deep stone, OutdoorsExposure does not decay into cabin fever
            if (_species == SubterraneanSpeciesKind.Dwarf && SpatialComfort.State == SpatialPsychologyState.DeepStoneJoy)
            {
                OutdoorsExposure = 1.0f; // Satiated by deep stone
            }
            else
            {
                OutdoorsExposure = MathF.Max(0.0f, OutdoorsExposure - (NeedConstants.OutdoorsDecayPerTick * elapsedTicks));
            }
        }
        else
        {
            OutdoorsExposure = MathF.Min(1.0f, OutdoorsExposure + (NeedConstants.OutdoorsRecoveryPerTick * elapsedTicks));
        }

        // 7. Recreation tolerance continuous decay
        for (int i = 0; i < _recreationTolerances.Length; i++)
        {
            if (_recreationTolerances[i] > 0.0f)
            {
                _recreationTolerances[i] = MathF.Max(
                    0.0f,
                    _recreationTolerances[i] - (NeedConstants.RecreationToleranceDecayPerTick * elapsedTicks));
            }
        }

        // 8. Chemical dependencies decay
        for (int i = 0; i < _chemicalDependencies.Length; i++)
        {
            _chemicalDependencies[i].StepDecay(elapsedTicks);
        }
    }

    /// <summary>
    /// Evaluates aggregate mood offsets contributed by all physiological needs and chemical dependencies.
    /// </summary>
    public float CalculateTotalNeedMoodOffset(
        out float foodOffset,
        out float restOffset,
        out float joyOffset,
        out float comfortOffset,
        out float beautyOffset,
        out float cabinFeverOffset,
        out float drugWithdrawalOffset)
    {
        foodOffset = ContinuousMoodModel.EvaluateHungerMoodOffset(FoodSaturation);
        restOffset = ContinuousMoodModel.EvaluateRestMoodOffset(RestEnergy);
        joyOffset = ContinuousMoodModel.EvaluateJoyMoodOffset(JoyLevel);
        comfortOffset = ContinuousMoodModel.EvaluateComfortMoodOffset(ComfortLevel);
        beautyOffset = ContinuousMoodModel.EvaluateBeautyMoodOffset(BeautyLevel);

        // Law XI & Invariant §4, §14: Dwarf Subterranean Acclimation & Biome Psychology
        if (_species == SubterraneanSpeciesKind.Dwarf)
        {
            if (SpatialComfort.State == SpatialPsychologyState.DeepStoneJoy)
            {
                // Vaulted stone caverns: suppress cabin fever entirely, grant +3 Joy of Deep Stone!
                cabinFeverOffset = SubterraneanPsychologyEngine.DwarfDeepStoneJoyMood;
            }
            else if (SpatialComfort.IsConfined)
            {
                // Confined to quarters < 3x3 or tight crawlways
                cabinFeverOffset = SpatialComfort.ContinuousMoodOffset;
            }
            else
            {
                cabinFeverOffset = 0.0f;
            }
        }
        else
        {
            // Human / Elf / Surface lineages: Low ceilings or prolonged sky deprivation trigger acute panic
            if (SpatialComfort.State is SpatialPsychologyState.ClaustrophobicPanic or SpatialPsychologyState.DesperateTunneling)
            {
                cabinFeverOffset = SpatialComfort.ContinuousMoodOffset;
            }
            else
            {
                cabinFeverOffset = ContinuousNeedCurves.EvaluateCabinFeverMoodOffset(OutdoorsExposure) + SpatialComfort.ContinuousMoodOffset;
            }
        }

        drugWithdrawalOffset = 0.0f;
        for (int i = 0; i < _chemicalDependencies.Length; i++)
        {
            drugWithdrawalOffset += _chemicalDependencies[i].EvaluateWithdrawalMoodOffset();
        }

        return foodOffset + restOffset + joyOffset + comfortOffset + beautyOffset + cabinFeverOffset + drugWithdrawalOffset;
    }

    public float GetSliderValue(SliderId sliderId)
    {
        return sliderId switch
        {
            SliderId.MicroMoodHungerRate => FoodSaturation,
            SliderId.MicroMoodRestExhaustionRate => RestEnergy,
            SliderId.MicroMoodJoyDepletionRate => JoyLevel,
            _ => 0.0f
        };
    }

    public void SetSliderValue(SliderId sliderId, float value)
    {
        switch (sliderId)
        {
            case SliderId.MicroMoodHungerRate:
                FoodSaturation = Math.Clamp(value, 0.0f, 1.0f);
                break;
            case SliderId.MicroMoodRestExhaustionRate:
                RestEnergy = Math.Clamp(value, 0.0f, 1.0f);
                break;
            case SliderId.MicroMoodJoyDepletionRate:
                JoyLevel = Math.Clamp(value, 0.0f, 1.0f);
                break;
        }
    }

    public float GetSliderValue(string sliderKey)
    {
        return sliderKey.ToLowerInvariant() switch
        {
            "food" or "saturation" => FoodSaturation,
            "rest" or "energy" => RestEnergy,
            "joy" or "recreation" => JoyLevel,
            "comfort" => ComfortLevel,
            "beauty" => BeautyLevel,
            "outdoors" => OutdoorsExposure,
            _ => 0.0f
        };
    }

    public void SetSliderValue(string sliderKey, float value)
    {
        switch (sliderKey.ToLowerInvariant())
        {
            case "food" or "saturation":
                FoodSaturation = Math.Clamp(value, 0.0f, 1.0f);
                break;
            case "rest" or "energy":
                RestEnergy = Math.Clamp(value, 0.0f, 1.0f);
                break;
            case "joy" or "recreation":
                JoyLevel = Math.Clamp(value, 0.0f, 1.0f);
                break;
            case "comfort":
                ComfortLevel = Math.Clamp(value, 0.0f, 1.0f);
                break;
            case "beauty":
                BeautyLevel = Math.Clamp(value, -1.0f, 1.0f);
                break;
            case "outdoors":
                OutdoorsExposure = Math.Clamp(value, 0.0f, 1.0f);
                break;
        }
    }
}
