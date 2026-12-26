using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Chimera.Core.Micro.Perception;

/// <summary>
/// Hierarchical visual perception concepts evaluated by micro-recognizer scripts.
/// Coarse scene concepts form root nodes; localized cues trigger child zoom-in scripts.
/// </summary>
public enum ConceptKind : byte
{
    None = 0,
    Sky = 1,
    Street = 2,
    Tree = 3,
    House = 4,
    Window = 5,
    Door = 6,
    GroupOfPeople = 7,
    Creature = 8,
    Face = 9,
    Eyes = 10,
    Mouth = 11,
    WavingInWindow = 12,
    HeldWeapon = 13,
    DeadBody = 14,
    FireHazard = 15,
    WaterBody = 16
}

/// <summary>
/// Unmanaged definition for a single micro-recognizer perception script.
/// Contains zero managed references so static tables and evaluation loops stay 0-byte GC.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public readonly struct MicroScriptDef
{
    public readonly int ScriptId;
    public readonly ConceptKind Concept;
    public readonly ConceptKind ParentConcept;
    public readonly float BasePriority;
    public readonly int DataPointsRequired;
    public readonly float BaseThreatLevel01;
    public readonly bool InfersConnectedBodyModel;

    public MicroScriptDef(
        int scriptId,
        ConceptKind concept,
        ConceptKind parentConcept,
        float basePriority,
        int dataPointsRequired,
        float baseThreatLevel01,
        bool infersConnectedBodyModel)
    {
        ScriptId = scriptId;
        Concept = concept;
        ParentConcept = parentConcept;
        BasePriority = basePriority;
        DataPointsRequired = dataPointsRequired;
        BaseThreatLevel01 = baseThreatLevel01;
        InfersConnectedBodyModel = infersConnectedBodyModel;
    }
}

/// <summary>
/// Unmanaged visual cue observation snapshot fed into the hierarchical perception engine per tick.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public struct ConceptObservationInput
{
    public float Motion01;
    public float BlinkRateHz;
    public float FaceVisible01;
    public float SkinToneRatio;
    public float Verticality01;
    public float LeafGreenRatio;
    public float WindowRect01;
    public float HandObjectGlint01;
    public float FlameFlicker01;
    public float WaterSpecular01;
    public float CrowdDensity01;
    public float DistanceMeters;
    public float SecondsUnmoving;
}

/// <summary>
/// Inline fixed buffer of executed script IDs (zero heap allocation).
/// </summary>
[InlineArray(32)]
public struct ExecutedScriptIdBuffer
{
    private int _element0;
}

/// <summary>
/// Inline fixed buffer of executed concepts in chronological execution order (zero heap allocation).
/// </summary>
[InlineArray(32)]
public struct ExecutedConceptBuffer
{
    private ConceptKind _element0;
}

/// <summary>
/// Unmanaged per-tick result produced by <see cref="ConceptScheduler.EvaluateGlance"/>.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public struct ConceptGlanceResult
{
    public uint DetectedConceptMask;
    public ExecutedScriptIdBuffer ExecutedScriptIds;
    public ExecutedConceptBuffer ExecutedConcepts;
    public int ScriptsExecutedCount;
    public int CoarseScriptsExecutedCount;
    public int ZoomScriptsExecutedCount;
    public ConceptKind PrimaryConcept;
    public bool InferredBodyModel;
    public bool IsAssumedDead;
    public float ThreatLevel01;
    public float SurvivalConfidence01;

    public readonly bool HasConcept(ConceptKind concept) =>
        concept != ConceptKind.None && (DetectedConceptMask & (1U << (int)concept)) != 0;

    public readonly ReadOnlySpan<int> GetExecutedScriptIds()
    {
        int count = Math.Clamp(ScriptsExecutedCount, 0, 32);
        return MemoryMarshal.CreateReadOnlySpan(ref Unsafe.AsRef(in ExecutedScriptIds[0]), count);
    }

    public readonly ReadOnlySpan<ConceptKind> GetExecutedConcepts()
    {
        int count = Math.Clamp(ScriptsExecutedCount, 0, 32);
        return MemoryMarshal.CreateReadOnlySpan(ref Unsafe.AsRef(in ExecutedConcepts[0]), count);
    }
}

/// <summary>
/// Unmanaged hostile-environment trial scenario for <see cref="ConceptScriptRefiner"/>.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public readonly struct HostileTrialCase
{
    public readonly ConceptObservationInput Input;
    public readonly ConceptKind ExpectedThreatConcept;
    public readonly float MinimumExpectedThreat01;
    public readonly bool ExpectsInferredBodyModel;
    public readonly bool ExpectsAssumedDead;

    public HostileTrialCase(
        in ConceptObservationInput input,
        ConceptKind expectedThreatConcept,
        float minimumExpectedThreat01,
        bool expectsInferredBodyModel = false,
        bool expectsAssumedDead = false)
    {
        Input = input;
        ExpectedThreatConcept = expectedThreatConcept;
        MinimumExpectedThreat01 = minimumExpectedThreat01;
        ExpectsInferredBodyModel = expectsInferredBodyModel;
        ExpectsAssumedDead = expectsAssumedDead;
    }
}

/// <summary>
/// Static registry of hierarchical micro-recognizer perception scripts (56 scripts across 16 active concepts).
/// </summary>
public static class ConceptRecognizerEngine
{
    public const int MaxScriptsPerGlance = 32;

    private static readonly MicroScriptDef[] s_scripts =
    {
        // Sky (3) - Coarse
        new(101, ConceptKind.Sky, ConceptKind.None, 0.35f, 1, 0.00f, false),
        new(102, ConceptKind.Sky, ConceptKind.None, 0.40f, 2, 0.00f, false),
        new(103, ConceptKind.Sky, ConceptKind.None, 0.45f, 3, 0.02f, false),

        // Street (3) - Coarse
        new(111, ConceptKind.Street, ConceptKind.None, 0.40f, 1, 0.02f, false),
        new(112, ConceptKind.Street, ConceptKind.None, 0.45f, 2, 0.03f, false),
        new(113, ConceptKind.Street, ConceptKind.None, 0.50f, 4, 0.05f, false),

        // Tree (3) - Coarse
        new(121, ConceptKind.Tree, ConceptKind.None, 0.45f, 1, 0.00f, false),
        new(122, ConceptKind.Tree, ConceptKind.None, 0.50f, 3, 0.00f, false),
        new(123, ConceptKind.Tree, ConceptKind.None, 0.55f, 5, 0.02f, false),

        // House (4) - Coarse
        new(131, ConceptKind.House, ConceptKind.None, 0.72f, 1, 0.05f, false),
        new(132, ConceptKind.House, ConceptKind.None, 0.76f, 2, 0.06f, false),
        new(133, ConceptKind.House, ConceptKind.None, 0.80f, 4, 0.08f, false),
        new(134, ConceptKind.House, ConceptKind.None, 0.84f, 6, 0.10f, false),

        // Window (4) - Child of House
        new(201, ConceptKind.Window, ConceptKind.House, 0.82f, 2, 0.10f, false),
        new(202, ConceptKind.Window, ConceptKind.House, 0.85f, 3, 0.12f, false),
        new(203, ConceptKind.Window, ConceptKind.House, 0.88f, 5, 0.15f, false),
        new(204, ConceptKind.Window, ConceptKind.House, 0.90f, 7, 0.18f, false),

        // Door (3) - Child of House
        new(211, ConceptKind.Door, ConceptKind.House, 0.65f, 2, 0.08f, false),
        new(212, ConceptKind.Door, ConceptKind.House, 0.70f, 4, 0.10f, false),
        new(213, ConceptKind.Door, ConceptKind.House, 0.74f, 6, 0.12f, false),

        // GroupOfPeople (4) - Coarse
        new(141, ConceptKind.GroupOfPeople, ConceptKind.None, 0.75f, 2, 0.18f, true),
        new(142, ConceptKind.GroupOfPeople, ConceptKind.None, 0.79f, 3, 0.22f, true),
        new(143, ConceptKind.GroupOfPeople, ConceptKind.None, 0.83f, 5, 0.25f, true),
        new(144, ConceptKind.GroupOfPeople, ConceptKind.None, 0.86f, 7, 0.28f, true),

        // Creature (4) - Coarse
        new(151, ConceptKind.Creature, ConceptKind.None, 0.80f, 1, 0.15f, true),
        new(152, ConceptKind.Creature, ConceptKind.None, 0.84f, 2, 0.18f, true),
        new(153, ConceptKind.Creature, ConceptKind.None, 0.88f, 4, 0.22f, true),
        new(154, ConceptKind.Creature, ConceptKind.None, 0.91f, 6, 0.25f, true),

        // Face (4) - Child of Creature (infers whole connected body even if occluded)
        new(221, ConceptKind.Face, ConceptKind.Creature, 0.90f, 2, 0.20f, true),
        new(222, ConceptKind.Face, ConceptKind.Creature, 0.92f, 3, 0.22f, true),
        new(223, ConceptKind.Face, ConceptKind.Creature, 0.94f, 5, 0.25f, true),
        new(224, ConceptKind.Face, ConceptKind.Creature, 0.96f, 8, 0.28f, true),

        // Eyes (3) - Child of Face
        new(301, ConceptKind.Eyes, ConceptKind.Face, 0.86f, 2, 0.15f, true),
        new(302, ConceptKind.Eyes, ConceptKind.Face, 0.89f, 4, 0.18f, true),
        new(303, ConceptKind.Eyes, ConceptKind.Face, 0.92f, 6, 0.22f, true),

        // Mouth (3) - Child of Face
        new(311, ConceptKind.Mouth, ConceptKind.Face, 0.81f, 2, 0.12f, true),
        new(312, ConceptKind.Mouth, ConceptKind.Face, 0.84f, 4, 0.15f, true),
        new(313, ConceptKind.Mouth, ConceptKind.Face, 0.87f, 6, 0.18f, true),

        // WavingInWindow (4) - Child of Window
        new(321, ConceptKind.WavingInWindow, ConceptKind.Window, 0.93f, 2, 0.35f, true),
        new(322, ConceptKind.WavingInWindow, ConceptKind.Window, 0.95f, 3, 0.40f, true),
        new(323, ConceptKind.WavingInWindow, ConceptKind.Window, 0.97f, 5, 0.45f, true),
        new(324, ConceptKind.WavingInWindow, ConceptKind.Window, 0.98f, 7, 0.48f, true),

        // HeldWeapon (5) - Child of WavingInWindow (3) or Creature (2); requires >= 3 data points for reliable glint/haft verification
        new(401, ConceptKind.HeldWeapon, ConceptKind.WavingInWindow, 0.98f, 3, 0.85f, true),
        new(402, ConceptKind.HeldWeapon, ConceptKind.WavingInWindow, 0.99f, 5, 0.90f, true),
        new(403, ConceptKind.HeldWeapon, ConceptKind.WavingInWindow, 1.00f, 8, 0.95f, true),
        new(404, ConceptKind.HeldWeapon, ConceptKind.Creature,       0.97f, 3, 0.82f, true),
        new(405, ConceptKind.HeldWeapon, ConceptKind.Creature,       0.99f, 6, 0.92f, true),

        // DeadBody (3) - Child of Creature; requires >= 3 data points (blink + motion + unmoving duration)
        new(231, ConceptKind.DeadBody, ConceptKind.Creature, 0.88f, 3, 0.30f, true),
        new(232, ConceptKind.DeadBody, ConceptKind.Creature, 0.91f, 4, 0.35f, true),
        new(233, ConceptKind.DeadBody, ConceptKind.Creature, 0.94f, 6, 0.40f, true),

        // FireHazard (3) - Coarse
        new(161, ConceptKind.FireHazard, ConceptKind.None, 0.95f, 1, 0.75f, false),
        new(162, ConceptKind.FireHazard, ConceptKind.None, 0.97f, 3, 0.84f, false),
        new(163, ConceptKind.FireHazard, ConceptKind.None, 0.99f, 5, 0.92f, false),

        // WaterBody (3) - Coarse
        new(171, ConceptKind.WaterBody, ConceptKind.None, 0.62f, 1, 0.12f, false),
        new(172, ConceptKind.WaterBody, ConceptKind.None, 0.66f, 3, 0.20f, false),
        new(173, ConceptKind.WaterBody, ConceptKind.None, 0.70f, 5, 0.30f, false)
    };

    public static ReadOnlySpan<MicroScriptDef> RegisteredScripts => s_scripts;

    public static int ScriptCount => s_scripts.Length;

    /// <summary>
    /// Selects the highest-fidelity registered script for <paramref name="concept"/> (and optional parent)
    /// that fits within <paramref name="maxDataPoints"/>.
    /// </summary>
    internal static bool TrySelectBestScript(
        ConceptKind concept,
        ConceptKind preferredParent,
        int maxDataPoints,
        out MicroScriptDef selected)
    {
        bool found = false;
        selected = default;
        int bestDataPoints = -1;
        float bestPriority = -1.0f;

        ReadOnlySpan<MicroScriptDef> scripts = s_scripts;
        for (int i = 0; i < scripts.Length; i++)
        {
            ref readonly MicroScriptDef candidate = ref scripts[i];
            if (candidate.Concept != concept)
                continue;
            if (preferredParent != ConceptKind.None && candidate.ParentConcept != preferredParent)
                continue;
            if (candidate.DataPointsRequired > maxDataPoints)
                continue;

            if (!found ||
                candidate.DataPointsRequired > bestDataPoints ||
                (candidate.DataPointsRequired == bestDataPoints && candidate.BasePriority > bestPriority))
            {
                selected = candidate;
                bestDataPoints = candidate.DataPointsRequired;
                bestPriority = candidate.BasePriority;
                found = true;
            }
        }

        return found;
    }
}

/// <summary>
/// Per-bot tick budget scheduler executing hierarchical coarse-to-fine micro-recognizer scripts
/// with zero heap allocations.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public struct ConceptScheduler
{
    public const int DefaultMaxConcurrentScripts = 8;

    public int MaxConcurrentScripts;

    public ConceptScheduler()
    {
        MaxConcurrentScripts = DefaultMaxConcurrentScripts;
    }

    public ConceptScheduler(int maxConcurrentScripts)
    {
        MaxConcurrentScripts = Math.Clamp(maxConcurrentScripts, 1, ConceptRecognizerEngine.MaxScriptsPerGlance);
    }

    public readonly ConceptGlanceResult EvaluateGlance(in ConceptObservationInput input, in ConceptScriptRefiner refiner)
    {
        int dataBudget = refiner.IsLocked ? refiner.LockedDataPoints : refiner.CurrentDataPoints;
        return EvaluateGlance(in input, dataBudget);
    }

    /// <summary>
    /// Evaluates one hierarchical glance within <see cref="MaxConcurrentScripts"/> and
    /// <paramref name="maxDataPointsBudget"/> without allocating on the managed heap.
    /// </summary>
    public readonly ConceptGlanceResult EvaluateGlance(in ConceptObservationInput input, int maxDataPointsBudget = 8)
    {
        ConceptGlanceResult result = default;
        int budget = Math.Clamp(MaxConcurrentScripts > 0 ? MaxConcurrentScripts : DefaultMaxConcurrentScripts, 1, ConceptRecognizerEngine.MaxScriptsPerGlance);
        int dataCap = Math.Clamp(maxDataPointsBudget, 1, 8);

        // Coarse scene concepts evaluated first
        Span<ConceptKind> coarseConcepts = stackalloc ConceptKind[8]
        {
            ConceptKind.FireHazard,
            ConceptKind.House,
            ConceptKind.Creature,
            ConceptKind.GroupOfPeople,
            ConceptKind.WaterBody,
            ConceptKind.Tree,
            ConceptKind.Street,
            ConceptKind.Sky
        };

        Span<float> coarseSalience = stackalloc float[8];
        Span<float> coarseScore = stackalloc float[8];
        Span<MicroScriptDef> coarseBestScripts = stackalloc MicroScriptDef[8];
        Span<bool> coarseHasScript = stackalloc bool[8];

        for (int i = 0; i < 8; i++)
        {
            ConceptKind kind = coarseConcepts[i];
            float salience = ComputeCoarseSalience(kind, in input);
            coarseSalience[i] = salience;
            if (ConceptRecognizerEngine.TrySelectBestScript(kind, ConceptKind.None, dataCap, out MicroScriptDef script))
            {
                coarseBestScripts[i] = script;
                coarseHasScript[i] = true;
                coarseScore[i] = salience * script.BasePriority;
            }
            else
            {
                coarseHasScript[i] = false;
                coarseScore[i] = -1.0f;
            }
        }

        // Sort the 8 coarse candidates descending by (salience * BasePriority) using insertion sort (0 alloc)
        for (int i = 1; i < 8; i++)
        {
            float keyScore = coarseScore[i];
            float keySalience = coarseSalience[i];
            ConceptKind keyKind = coarseConcepts[i];
            MicroScriptDef keyScript = coarseBestScripts[i];
            bool keyHas = coarseHasScript[i];

            int j = i - 1;
            while (j >= 0 && coarseScore[j] < keyScore)
            {
                coarseScore[j + 1] = coarseScore[j];
                coarseSalience[j + 1] = coarseSalience[j];
                coarseConcepts[j + 1] = coarseConcepts[j];
                coarseBestScripts[j + 1] = coarseBestScripts[j];
                coarseHasScript[j + 1] = coarseHasScript[j];
                j--;
            }

            coarseScore[j + 1] = keyScore;
            coarseSalience[j + 1] = keySalience;
            coarseConcepts[j + 1] = keyKind;
            coarseBestScripts[j + 1] = keyScript;
            coarseHasScript[j + 1] = keyHas;
        }

        // Reserve slots for high-priority hierarchical zoom-ins so coarse glance doesn't starve active threat checks
        int reservedZoomSlots = 0;
        bool hasWindowMotion = input.WindowRect01 > 0.4f && input.Motion01 > 0.25f;
        bool hasFaceCue = input.FaceVisible01 > 0.5f;
        bool hasDeadCue = input.BlinkRateHz < 0.05f && input.Motion01 < 0.02f && input.SecondsUnmoving > 6.0f;
        bool hasWeaponGlint = input.HandObjectGlint01 > 0.5f;

        if (hasWindowMotion)
        {
            reservedZoomSlots += hasWeaponGlint ? 3 : 2;
        }
        else if (hasWeaponGlint)
        {
            reservedZoomSlots += 1;
        }

        if (hasFaceCue)
        {
            reservedZoomSlots += 1;
        }

        if (hasDeadCue)
        {
            reservedZoomSlots += 1;
        }

        int coarseCap = Math.Max(1, budget - Math.Min(reservedZoomSlots, Math.Max(0, budget - 1)));
        float bestPrimaryScore = -1.0f;

        // Phase 1: Execute Coarse Glance scripts first
        for (int i = 0; i < 8 && result.ScriptsExecutedCount < coarseCap && result.ScriptsExecutedCount < budget; i++)
        {
            if (!coarseHasScript[i])
                continue;

            float salience = coarseSalience[i];
            if (salience < 0.25f)
                continue;

            MicroScriptDef script = coarseBestScripts[i];
            RecordExecution(ref result, script, isCoarse: true);

            if (salience >= 0.35f)
            {
                MarkDetected(ref result, script, salience, ref bestPrimaryScore);
            }
        }

        // Phase 2: Hierarchical Zoom-In Child Scripts
        // 2a. House -> Window -> WavingInWindow -> HeldWeapon
        if (result.HasConcept(ConceptKind.House) && input.WindowRect01 > 0.4f && result.ScriptsExecutedCount < budget)
        {
            if (ConceptRecognizerEngine.TrySelectBestScript(ConceptKind.Window, ConceptKind.House, dataCap, out MicroScriptDef windowScript))
            {
                RecordExecution(ref result, windowScript, isCoarse: false);
                MarkDetected(ref result, windowScript, input.WindowRect01, ref bestPrimaryScore);

                if (input.Motion01 > 0.25f && result.ScriptsExecutedCount < budget)
                {
                    if (ConceptRecognizerEngine.TrySelectBestScript(ConceptKind.WavingInWindow, ConceptKind.Window, dataCap, out MicroScriptDef wavingScript))
                    {
                        RecordExecution(ref result, wavingScript, isCoarse: false);
                        float wavingConf = Math.Clamp((input.WindowRect01 + input.Motion01) * 0.5f, 0.0f, 1.0f);
                        MarkDetected(ref result, wavingScript, wavingConf, ref bestPrimaryScore);

                        if (input.HandObjectGlint01 > 0.5f && result.ScriptsExecutedCount < budget)
                        {
                            if (ConceptRecognizerEngine.TrySelectBestScript(ConceptKind.HeldWeapon, ConceptKind.WavingInWindow, dataCap, out MicroScriptDef weaponScript))
                            {
                                RecordExecution(ref result, weaponScript, isCoarse: false);
                                MarkDetected(ref result, weaponScript, input.HandObjectGlint01, ref bestPrimaryScore);
                                result.ThreatLevel01 = Math.Max(
                                    result.ThreatLevel01,
                                    Math.Clamp(weaponScript.BaseThreatLevel01 + input.HandObjectGlint01 * 0.15f, 0.0f, 1.0f));
                            }
                        }
                    }
                }
            }
        }
        else if (result.HasConcept(ConceptKind.House) && input.Verticality01 > 0.5f && input.WindowRect01 > 0.15f && result.ScriptsExecutedCount < budget)
        {
            if (ConceptRecognizerEngine.TrySelectBestScript(ConceptKind.Door, ConceptKind.House, dataCap, out MicroScriptDef doorScript))
            {
                RecordExecution(ref result, doorScript, isCoarse: false);
                MarkDetected(ref result, doorScript, input.Verticality01 * 0.7f, ref bestPrimaryScore);
            }
        }

        // 2b. Face -> Infers whole connected body model even when body is occluded
        if (hasFaceCue && result.ScriptsExecutedCount < budget)
        {
            if (ConceptRecognizerEngine.TrySelectBestScript(ConceptKind.Face, ConceptKind.Creature, dataCap, out MicroScriptDef faceScript))
            {
                RecordExecution(ref result, faceScript, isCoarse: false);
                MarkDetected(ref result, faceScript, input.FaceVisible01, ref bestPrimaryScore);

                if (result.ScriptsExecutedCount < budget &&
                    ConceptRecognizerEngine.TrySelectBestScript(ConceptKind.Eyes, ConceptKind.Face, dataCap, out MicroScriptDef eyesScript))
                {
                    RecordExecution(ref result, eyesScript, isCoarse: false);
                    MarkDetected(ref result, eyesScript, input.FaceVisible01 * 0.9f, ref bestPrimaryScore);
                }

                if (result.ScriptsExecutedCount < budget &&
                    ConceptRecognizerEngine.TrySelectBestScript(ConceptKind.Mouth, ConceptKind.Face, dataCap, out MicroScriptDef mouthScript))
                {
                    RecordExecution(ref result, mouthScript, isCoarse: false);
                    MarkDetected(ref result, mouthScript, Math.Max(input.FaceVisible01 * 0.8f, input.SkinToneRatio), ref bestPrimaryScore);
                }
            }
        }

        // 2c. Unblinking & unmoving > 6s -> DeadBody
        if (hasDeadCue && result.ScriptsExecutedCount < budget)
        {
            if (ConceptRecognizerEngine.TrySelectBestScript(ConceptKind.DeadBody, ConceptKind.Creature, dataCap, out MicroScriptDef deadScript))
            {
                RecordExecution(ref result, deadScript, isCoarse: false);
                float deadConf = Math.Clamp(input.SecondsUnmoving / 10.0f, 0.65f, 1.0f);
                MarkDetected(ref result, deadScript, deadConf, ref bestPrimaryScore);
                result.IsAssumedDead = true;
            }
        }

        // 2d. Direct Creature + HeldWeapon glint outside window
        if (hasWeaponGlint && !result.HasConcept(ConceptKind.HeldWeapon) && result.ScriptsExecutedCount < budget)
        {
            if (ConceptRecognizerEngine.TrySelectBestScript(ConceptKind.HeldWeapon, ConceptKind.Creature, dataCap, out MicroScriptDef weaponScript))
            {
                RecordExecution(ref result, weaponScript, isCoarse: false);
                MarkDetected(ref result, weaponScript, input.HandObjectGlint01, ref bestPrimaryScore);
                result.ThreatLevel01 = Math.Max(
                    result.ThreatLevel01,
                    Math.Clamp(weaponScript.BaseThreatLevel01 + input.HandObjectGlint01 * 0.15f, 0.0f, 1.0f));
            }
        }

        if (result.ScriptsExecutedCount > 0)
        {
            result.SurvivalConfidence01 = Math.Clamp(result.SurvivalConfidence01 / result.ScriptsExecutedCount, 0.0f, 1.0f);
        }

        return result;
    }

    private static float ComputeCoarseSalience(ConceptKind kind, in ConceptObservationInput input)
    {
        return kind switch
        {
            ConceptKind.FireHazard => Math.Clamp(input.FlameFlicker01, 0.0f, 1.0f),
            ConceptKind.House => Math.Clamp(
                Math.Max(
                    input.WindowRect01,
                    input.Verticality01 * (1.0f - input.LeafGreenRatio * 0.6f) * (1.0f - input.SkinToneRatio * 0.5f)),
                0.0f, 1.0f),
            ConceptKind.Creature => Math.Clamp(
                Math.Max(
                    input.FaceVisible01,
                    Math.Max(
                        input.SkinToneRatio * 1.15f,
                        (input.BlinkRateHz < 0.05f && input.Motion01 < 0.02f && input.SecondsUnmoving > 6.0f)
                            ? 0.60f
                            : (input.Verticality01 > 0.35f && input.Motion01 > 0.10f && input.WindowRect01 < 0.25f && input.LeafGreenRatio < 0.25f ? 0.55f : 0.0f))),
                0.0f, 1.0f),
            ConceptKind.GroupOfPeople => Math.Clamp(input.CrowdDensity01, 0.0f, 1.0f),
            ConceptKind.WaterBody => Math.Clamp(input.WaterSpecular01, 0.0f, 1.0f),
            ConceptKind.Tree => Math.Clamp(input.LeafGreenRatio * 0.85f + (input.LeafGreenRatio > 0.25f ? input.Verticality01 * 0.25f : 0.0f), 0.0f, 1.0f),
            ConceptKind.Street => (input.DistanceMeters > 1.0f && input.Verticality01 < 0.45f && input.WaterSpecular01 < 0.30f && input.LeafGreenRatio < 0.35f) ? 0.42f : 0.08f,
            ConceptKind.Sky => (input.DistanceMeters >= 15.0f && input.Verticality01 < 0.30f && input.CrowdDensity01 < 0.20f && input.FlameFlicker01 < 0.20f) ? 0.38f : 0.05f,
            _ => 0.0f
        };
    }

    private static void RecordExecution(ref ConceptGlanceResult result, in MicroScriptDef script, bool isCoarse)
    {
        int idx = result.ScriptsExecutedCount;
        if (idx >= ConceptRecognizerEngine.MaxScriptsPerGlance)
            return;

        result.ExecutedScriptIds[idx] = script.ScriptId;
        result.ExecutedConcepts[idx] = script.Concept;
        result.ScriptsExecutedCount = idx + 1;
        if (isCoarse)
        {
            result.CoarseScriptsExecutedCount++;
        }
        else
        {
            result.ZoomScriptsExecutedCount++;
        }
    }

    private static void MarkDetected(ref ConceptGlanceResult result, in MicroScriptDef script, float confidence, ref float bestPrimaryScore)
    {
        result.DetectedConceptMask |= 1U << (int)script.Concept;

        if (script.InfersConnectedBodyModel)
        {
            result.InferredBodyModel = true;
        }

        float threat = script.BaseThreatLevel01 * Math.Clamp(confidence, 0.25f, 1.0f);
        if (threat > result.ThreatLevel01)
        {
            result.ThreatLevel01 = threat;
        }

        float fidelityFactor = Math.Clamp(script.DataPointsRequired / 8.0f, 0.25f, 1.0f);
        result.SurvivalConfidence01 += Math.Clamp(confidence * (0.65f + 0.35f * fidelityFactor), 0.0f, 1.0f);

        float score = script.BasePriority * confidence;
        if (score > bestPrimaryScore)
        {
            bestPrimaryScore = score;
            result.PrimaryConcept = script.Concept;
        }
    }
}

/// <summary>
/// Hostile-environment script complexity refiner.
/// Iteratively shrinks <see cref="CurrentDataPoints"/> along the ladder (8 -> 6 -> 4 -> 3 -> 2 -> 1),
/// rolling back 1 step and locking <see cref="LockedDataPoints"/> when survival score drops below <see cref="MinSurvivalScore"/>.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public struct ConceptScriptRefiner
{
    public const int LadderLength = 6;

    public float MinSurvivalScore;
    public int StepIndex;
    public int CurrentDataPoints;
    public int PreviousDataPoints;
    public int LockedDataPoints;
    public bool IsLocked;
    public float LastSurvivalScore;
    public int TrialCount;

    public ConceptScriptRefiner() : this(0.85f)
    {
    }

    public ConceptScriptRefiner(float minSurvivalScore)
    {
        MinSurvivalScore = Math.Clamp(minSurvivalScore, 0.05f, 1.0f);
        StepIndex = 0;
        CurrentDataPoints = GetStepDataPoints(0);
        PreviousDataPoints = CurrentDataPoints;
        LockedDataPoints = 0;
        IsLocked = false;
        LastSurvivalScore = 1.0f;
        TrialCount = 0;
    }

    public static int GetStepDataPoints(int index)
    {
        return index switch
        {
            0 => 8,
            1 => 6,
            2 => 4,
            3 => 3,
            4 => 2,
            _ => 1
        };
    }

    /// <summary>
    /// Evaluates one trial survival score at <see cref="CurrentDataPoints"/>.
    /// Advances to a smaller data-point count while >= <see cref="MinSurvivalScore"/>,
    /// or rolls back 1 step and locks on failure.
    /// </summary>
    public bool StepTrial(float survivalScore)
    {
        if (IsLocked)
            return false;

        TrialCount++;
        LastSurvivalScore = survivalScore;

        if (survivalScore < MinSurvivalScore)
        {
            int rolledBackIndex = Math.Max(0, StepIndex - 1);
            StepIndex = rolledBackIndex;
            CurrentDataPoints = GetStepDataPoints(rolledBackIndex);
            LockedDataPoints = CurrentDataPoints;
            IsLocked = true;
            return false;
        }

        if (StepIndex >= LadderLength - 1)
        {
            LockedDataPoints = CurrentDataPoints;
            IsLocked = true;
            return true;
        }

        PreviousDataPoints = CurrentDataPoints;
        StepIndex++;
        CurrentDataPoints = GetStepDataPoints(StepIndex);
        return true;
    }

    /// <summary>
    /// Runs automated hostile-environment trials using <paramref name="scheduler"/> across <paramref name="cases"/>,
    /// shrinking data-point requirements until survival drops below <see cref="MinSurvivalScore"/>, then rolling back 1 step and locking.
    /// Zero steady-state heap allocations.
    /// </summary>
    public void RefineUntilLocked(in ConceptScheduler scheduler, ReadOnlySpan<HostileTrialCase> cases)
    {
        if (cases.IsEmpty)
        {
            LockedDataPoints = CurrentDataPoints;
            IsLocked = true;
            return;
        }

        while (!IsLocked)
        {
            float score = EvaluateHostileSuite(in scheduler, cases, CurrentDataPoints);
            StepTrial(score);
        }
    }

    public static float EvaluateHostileSuite(
        in ConceptScheduler scheduler,
        ReadOnlySpan<HostileTrialCase> cases,
        int maxDataPoints)
    {
        if (cases.IsEmpty)
            return 1.0f;

        int passed = 0;
        for (int i = 0; i < cases.Length; i++)
        {
            ref readonly HostileTrialCase testCase = ref cases[i];
            ConceptGlanceResult glance = scheduler.EvaluateGlance(in testCase.Input, maxDataPoints);

            bool ok = true;
            if (testCase.ExpectedThreatConcept != ConceptKind.None && !glance.HasConcept(testCase.ExpectedThreatConcept))
            {
                ok = false;
            }
            if (glance.ThreatLevel01 < testCase.MinimumExpectedThreat01)
            {
                ok = false;
            }
            if (testCase.ExpectsInferredBodyModel && !glance.InferredBodyModel)
            {
                ok = false;
            }
            if (testCase.ExpectsAssumedDead && !glance.IsAssumedDead)
            {
                ok = false;
            }

            if (ok)
            {
                passed++;
            }
        }

        return (float)passed / cases.Length;
    }
}
