using System;
using System.Globalization;
using System.Text;
using Chimera.Core.Macro.Anatomy;
using Chimera.Core.Micro.Anatomy;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Hospital triage, wound infection-vs-immunity race, and bionic/runic surgery bridge for MainWorld.
/// Uses <see cref="_colonistHealthLock"/> to coordinate SimulationWorker ticks with Command Chat commands.
/// </summary>
public partial class MainWorld
{
    private readonly object _colonistHealthLock = new();
    private HospitalTriageEngine? _hospitalTriageEngine;
    private WoundTreatmentState _colonistWoundTreatment;
    private WoundInfectionState _colonistWoundInfection;
    private SurgeryOutcome _lastRunicProstheticSurgeryOutcome;
    private bool _hospitalAndBionicsInitialized;

    private void InitializeHospitalAndRunicProsthetics()
    {
        lock (_colonistHealthLock)
        {
            if (_hospitalAndBionicsInitialized) return;

            _hospitalTriageEngine = new HospitalTriageEngine(bedCapacity: 8);
            _hospitalTriageEngine.RegisterBed(2, 1, 2, cleanliness01: 0.90f, medicalQuality01: 0.85f);
            _hospitalTriageEngine.RegisterBed(4, 1, 2, cleanliness01: 0.82f, medicalQuality01: 0.80f);

            _colonistWoundTreatment = WoundTreatmentState.CreateDefault(patientEntityId: 201);
            _colonistWoundInfection = default;
            _lastRunicProstheticSurgeryOutcome = default;
            _hospitalAndBionicsInitialized = true;
        }
    }

    private void StepHospitalAndRunicProsthetics(ulong microTickIndex)
    {
        if (!_hospitalAndBionicsInitialized)
        {
            InitializeHospitalAndRunicProsthetics();
        }

        lock (_colonistHealthLock)
        {
            if (_hospitalTriageEngine == null) return;

            float antibioticBoost = Math.Clamp(_colonistPharmacokinetics.ActiveTinctureAntisepticLevel, 0.0f, 1.0f);
            _hospitalTriageEngine.StepTick(
                microTickIndex,
                ref _colonistHealth,
                ref _colonistWoundTreatment,
                ref _colonistWoundInfection,
                patientEntityId: 201,
                antibioticBoost01: antibioticBoost);
        }
    }

    private bool TryHandleHospitalCommand(string cmd)
    {
        if (string.IsNullOrWhiteSpace(cmd)) return false;

        string[] parts = cmd.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0) return false;

        string verb = parts[0].ToLowerInvariant();
        if (verb != "/triage" && verb != "/hospital" && verb != "/surgery")
        {
            return false;
        }

        if (!_hospitalAndBionicsInitialized)
        {
            InitializeHospitalAndRunicProsthetics();
        }

        if (verb == "/triage")
        {
            HandleTriageCommand(parts);
            return true;
        }

        if (verb == "/hospital")
        {
            HandleHospitalOverviewCommand(parts);
            return true;
        }

        HandleSurgeryCommand(parts);
        return true;
    }

    private void HandleTriageCommand(string[] parts)
    {
        string sub = parts.Length > 1 ? parts[1].ToLowerInvariant() : string.Empty;

        lock (_colonistHealthLock)
        {
            if (sub == "treat" || sub == "stabilize")
            {
                HospitalTriageEngine.ApplyTreatment(
                    ref _colonistWoundTreatment,
                    setBone: true,
                    applySplint: true,
                    applySuture: true,
                    grantCrutch: true,
                    doctorSkill01: 0.80f);
                _hospitalTriageEngine?.AssignPatientToBestBed(201, ref _colonistWoundTreatment, in _colonistHealth, in _colonistWoundInfection);
            }
            else if (sub == "infect")
            {
                _colonistWoundInfection = WoundInfectionState.CreateActive(201, PawnBodyPartIndex.LeftLeg, initialInfection01: 0.25f, initialImmunity01: 0.05f);
                _hospitalTriageEngine?.AssignPatientToBestBed(201, ref _colonistWoundTreatment, in _colonistHealth, in _colonistWoundInfection);
            }

            TriagePriority priority = HospitalTriageEngine.EvaluateTriagePriority(in _colonistHealth, in _colonistWoundInfection, out float urgency);
            _colonistHealth.CalculateCapacities(out float cons, out float rawMoving, out float manip, out _, out _, out _, out _, out _);
            float crutchMoving = HospitalTriageEngine.ComputeCrutchAssistedMoving(rawMoving, in _colonistWoundTreatment);

            _commandChat?.AddLogMessage(
                $"[color=#4fc3f7]🏥 Triage:[/color] Priority={priority} (Urgency={urgency:F2}) | BedSlot={_colonistWoundTreatment.AssignedBedSlot} | " +
                $"HealMult={_colonistWoundTreatment.HealingMultiplier:F2}x (Bone={_colonistWoundTreatment.IsBoneSet}, Splint={_colonistWoundTreatment.HasSplint}, Suture={_colonistWoundTreatment.HasSuture}, Crutch={_colonistWoundTreatment.HasCrutchAssist}) | " +
                $"Move={rawMoving:P0} (Crutch={crutchMoving:P0}) | Manip={manip:P0} | Cons={cons:P0}");
        }
    }

    private void HandleHospitalOverviewCommand(string[] parts)
    {
        string sub = parts.Length > 1 ? parts[1].ToLowerInvariant() : string.Empty;

        lock (_colonistHealthLock)
        {
            if (sub == "clean" && parts.Length > 2 &&
                float.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float cleanVal) &&
                _hospitalTriageEngine != null)
            {
                for (int i = 0; i < _hospitalTriageEngine.RegisteredBedCount; i++)
                {
                    _hospitalTriageEngine.SetBedCleanliness(i, cleanVal);
                }
            }

            int bedCount = _hospitalTriageEngine?.RegisteredBedCount ?? 0;
            int occupied = _hospitalTriageEngine?.CountOccupiedBeds() ?? 0;
            float bestClean = 0.0f;
            if (_hospitalTriageEngine != null)
            {
                var beds = _hospitalTriageEngine.Beds;
                for (int i = 0; i < beds.Length; i++)
                {
                    if (beds[i].Cleanliness01 > bestClean) bestClean = beds[i].Cleanliness01;
                }
            }

            var augSummary = new StringBuilder();
            for (int i = 0; i < PawnBodyPartRegistry.TotalParts; i++)
            {
                var aug = _colonistHealth.GetInstalledAugmentation((PawnBodyPartIndex)i);
                if (aug != RunicAugmentationKind.None)
                {
                    if (augSummary.Length > 0) augSummary.Append(", ");
                    augSummary.Append((PawnBodyPartIndex)i).Append('=').Append(aug);
                }
            }
            string augText = augSummary.Length > 0 ? augSummary.ToString() : "None";

            _commandChat?.AddLogMessage(
                $"[color=#81c784]🛏️ Hospital:[/color] Beds={occupied}/{bedCount} (BestClean={bestClean:P0}) | " +
                $"Infection={_colonistWoundInfection.Infection01:P0} vs Immunity={_colonistWoundInfection.Immunity01:P0} (Septic={_colonistWoundInfection.IsSeptic}, Active={_colonistWoundInfection.IsActive != 0}) | " +
                $"LastSurgery={_lastRunicProstheticSurgeryOutcome.OutcomeKind} ({_lastRunicProstheticSurgeryOutcome.InstalledKind}) | Augs=[{augText}]");
        }
    }

    private void HandleSurgeryCommand(string[] parts)
    {
        if (parts.Length < 3 ||
            !Enum.TryParse<PawnBodyPartIndex>(parts[1], ignoreCase: true, out var targetPart) ||
            !Enum.TryParse<RunicAugmentationKind>(parts[2], ignoreCase: true, out var augKind) ||
            augKind == RunicAugmentationKind.None)
        {
            _commandChat?.AddLogMessage(
                "[color=#ffb74d]Usage:[/color] /surgery <part> <kind> [skill 0..20] " +
                "(e.g., /surgery LeftLeg IronwoodPegLeg | /surgery RightArm DwarvenClockworkArm | /surgery Heart TrollBloodHeartGraft)");
            return;
        }

        float skill = 14.0f;
        if (parts.Length > 3 && float.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out float parsedSkill))
        {
            skill = Math.Clamp(parsedSkill, 0.0f, 20.0f);
        }

        lock (_colonistHealthLock)
        {
            float cleanliness = 0.85f;
            if (_hospitalTriageEngine != null && _hospitalTriageEngine.RegisteredBedCount > 0)
            {
                int slot = _colonistWoundTreatment.AssignedBedSlot >= 0 ? _colonistWoundTreatment.AssignedBedSlot : 0;
                cleanliness = _hospitalTriageEngine.Beds[Math.Clamp(slot, 0, _hospitalTriageEngine.RegisteredBedCount - 1)].Cleanliness01;
            }

            float anesthesia = Math.Clamp(
                Math.Max(_colonistAlchemicalState.TissueConcentration, _colonistPharmacokinetics.ActiveTinctureAntisepticLevel) + 0.65f,
                0.0f,
                1.0f);

            var bill = new SurgicalBill(
                targetPart: targetPart,
                augmentationKind: augKind,
                anesthesiaDepth01: anesthesia,
                surgeonSkill: skill,
                roomCleanliness01: cleanliness);

            ulong seed = _config.Seed ^ ((ulong)_currentSimMicroTick << 8) ^ (ulong)targetPart;
            bool ok = RunicProstheticSurgeryEngine.TryExecuteSurgery(ref _colonistHealth, in bill, seed, out _lastRunicProstheticSurgeryOutcome);

            if (!ok && _lastRunicProstheticSurgeryOutcome.InfectionSeed01 >= 0.15f)
            {
                _colonistWoundInfection = WoundInfectionState.CreateActive(
                    201,
                    targetPart,
                    initialInfection01: _lastRunicProstheticSurgeryOutcome.InfectionSeed01 * 0.5f,
                    initialImmunity01: 0.05f);
            }

            _colonistHealth.CalculateCapacities(out float cons, out float move, out float manip, out float sight, out _, out _, out float breath, out float pump);

            string tagColor = ok ? "#00e676" : "#ef5350";
            _commandChat?.AddLogMessage(
                $"[color={tagColor}]🩺 Surgery {(_lastRunicProstheticSurgeryOutcome.OutcomeKind)}[/color]: {targetPart} <- {augKind} | " +
                $"Chance={_lastRunicProstheticSurgeryOutcome.SuccessChance01:P0}, Roll={_lastRunicProstheticSurgeryOutcome.Roll01:P0}, Eff={_lastRunicProstheticSurgeryOutcome.ResultingEfficiencyMultiplier:F2}x | " +
                $"Move={move:P0}, Manip={manip:P0}, Sight={sight:P0}, Breath={breath:P0}, Pump={pump:P0}, Cons={cons:P0}");
        }
    }
}
