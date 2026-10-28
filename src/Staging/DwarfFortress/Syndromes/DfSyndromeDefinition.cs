using System.Runtime.InteropServices;

namespace Chimera.Staging.DwarfFortress.Syndromes;

/// <summary>
/// Unmanaged immutable definition of a biological or magical syndrome.
/// Governs progression, symptom bitmasks, and tissue targeting.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public readonly struct DfSyndromeDefinition
{
    public ushort SyndromeId { get; }
    public DfTransmissionVector TransmissionVectors { get; }
    public byte TargetTissueLayer { get; } // 0=Systemic, 1=Skin, 2=Fat, 3=Muscle, 4=Bone
    public DfSymptomFlags Symptoms { get; }
    public uint IncubationTicks { get; }
    public uint PeakStartTicks { get; }
    public uint PeakEndTicks { get; }
    public uint TotalDurationTicks { get; }
    public float PeakSeverity { get; }
    public bool CausesTissueNecrosis { get; }

    public DfSyndromeDefinition(
        ushort syndromeId,
        DfTransmissionVector vectors,
        DfSymptomFlags symptoms,
        uint incubationTicks,
        uint peakStartTicks,
        uint peakEndTicks,
        uint totalDurationTicks,
        float peakSeverity,
        bool causesTissueNecrosis = false,
        byte targetTissueLayer = 0)
    {
        SyndromeId = syndromeId;
        TransmissionVectors = vectors;
        Symptoms = symptoms;
        IncubationTicks = incubationTicks;
        PeakStartTicks = peakStartTicks;
        PeakEndTicks = peakEndTicks;
        TotalDurationTicks = totalDurationTicks;
        PeakSeverity = peakSeverity;
        CausesTissueNecrosis = causesTissueNecrosis;
        TargetTissueLayer = targetTissueLayer;
    }

    /// <summary>
    /// Cave Spider Venom: Injected neurotoxin inducing rapid paralysis and numbness.
    /// </summary>
    public static DfSyndromeDefinition CreateCaveSpiderVenom() => new(
        syndromeId: 101,
        vectors: DfTransmissionVector.Injected,
        symptoms: DfSymptomFlags.Numbness | DfSymptomFlags.Paralysis | DfSymptomFlags.Drowsiness,
        incubationTicks: 60,     // 1 sec
        peakStartTicks: 300,     // 5 sec
        peakEndTicks: 1800,      // 30 sec
        totalDurationTicks: 3600,// 60 sec
        peakSeverity: 0.95f
    );

    /// <summary>
    /// Thrilling Sludge: Evil weather contact poison causing intense skin blistering, pain, and necrotic decay.
    /// </summary>
    public static DfSyndromeDefinition CreateThrillingSludge() => new(
        syndromeId: 102,
        vectors: DfTransmissionVector.Contact,
        symptoms: DfSymptomFlags.Pain | DfSymptomFlags.Blisters | DfSymptomFlags.Necrosis | DfSymptomFlags.Bleeding,
        incubationTicks: 120,
        peakStartTicks: 600,
        peakEndTicks: 2400,
        totalDurationTicks: 4800,
        peakSeverity: 0.85f,
        causesTissueNecrosis: true,
        targetTissueLayer: 1 // Skin
    );

    /// <summary>
    /// Rotten Spores: Inhaled cavern spore pathogen causing fever, violent coughing of blood, and nausea.
    /// </summary>
    public static DfSyndromeDefinition CreateRottenCavernSpores() => new(
        syndromeId: 103,
        vectors: DfTransmissionVector.Inhaled,
        symptoms: DfSymptomFlags.Fever | DfSymptomFlags.Nausea | DfSymptomFlags.CoughBlood,
        incubationTicks: 240,
        peakStartTicks: 900,
        peakEndTicks: 2100,
        totalDurationTicks: 3600,
        peakSeverity: 0.70f
    );

    private static DfSymptomFlags DizzinessOrDrowsiness() => DfSymptomFlags.Drowsiness | DfSymptomFlags.ImpairFunction;
}
