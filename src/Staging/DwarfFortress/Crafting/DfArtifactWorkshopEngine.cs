using System;
using Chimera.Staging.DwarfFortress.History;
using Chimera.Staging.DwarfFortress.Sliders;

namespace Chimera.Staging.DwarfFortress.Crafting;

/// <summary>
/// Workshop progression engine for Dwarf Fortress strange moods and artifact creation.
/// Zero-allocation, continuous slider modulated, deterministic 60Hz evaluation.
/// </summary>
public static class DfArtifactWorkshopEngine
{
    /// <summary>
    /// Evaluates active strange moods across all artisan slots.
    /// Fulfills artifact creation or initiates psychological insanity if timeout is exceeded.
    /// </summary>
    public static void Step(
        Span<DfStrangeMoodState> moods,
        Span<DfArtifactRecord> outArtifacts,
        ref int artifactCount,
        ulong currentMicroTick,
        float artifactValueSliderVal = 0.5f,
        float berserkRatioSliderVal = 0.5f)
    {
        float valueMult = DfSliderDefinitions.EvaluateSliderMultiplier(
            DfSliderDefinitions.ArtifactValueMultiplierSliderId, artifactValueSliderVal);
        float berserkRatio = DfSliderDefinitions.EvaluateSliderMultiplier(
            DfSliderDefinitions.MoodInsanityBerserkRatioSliderId, berserkRatioSliderVal);

        for (int i = 0; i < moods.Length; i++)
        {
            ref DfStrangeMoodState mood = ref moods[i];
            if (mood.MoodType == DfStrangeMoodType.None || mood.IsCompleted || mood.InsanityResult != DfInsanityType.None)
            {
                continue;
            }

            if (currentMicroTick < mood.StartMicroTick)
            {
                continue;
            }

            ulong elapsed = currentMicroTick - mood.StartMicroTick;

            // Check if demands are met
            if (mood.AreAllDemandsMet)
            {
                mood.IsCompleted = true;

                if (artifactCount < outArtifacts.Length)
                {
                    uint artifactId = (uint)(artifactCount + 1001);
                    ReadOnlySpan<char> artifactName = mood.MoodType switch
                    {
                        DfStrangeMoodType.Fey => "The Sun of Adamant",
                        DfStrangeMoodType.Secretive => "The Veiled Aegis",
                        DfStrangeMoodType.Possessed => "The Whisper of the Gods",
                        DfStrangeMoodType.Fell => "The Flayed Masterpiece",
                        DfStrangeMoodType.Macabre => "The Bone Scepter of Terror",
                        _ => "The Unknown Masterwork"
                    };

                    outArtifacts[artifactCount++] = new DfArtifactRecord(
                        artifactId: artifactId,
                        name: new DfFixedString64(artifactName),
                        creatorEntityId: mood.CrafterEntityId,
                        primaryMaterialId: 5, // Adamantine / Fine Metal
                        baseMaterialValue: 300.0f,
                        qualityMultiplier: valueMult,
                        creationMicroTick: currentMicroTick
                    );
                }
                continue;
            }

            // Check for timeout failure
            if (elapsed >= mood.TimeoutTicks)
            {
                // Breakdown into Insanity
                if (mood.MoodType == DfStrangeMoodType.Fell || mood.MoodType == DfStrangeMoodType.Macabre)
                {
                    // Morbid moods bias heavily towards homicidal Berserk
                    mood.InsanityResult = DfInsanityType.Berserk;
                }
                else
                {
                    // Modulated by continuous slider ratio
                    if (berserkRatio > 0.65f)
                    {
                        mood.InsanityResult = DfInsanityType.Berserk;
                    }
                    else if (berserkRatio < 0.35f)
                    {
                        mood.InsanityResult = DfInsanityType.Melancholy;
                    }
                    else
                    {
                        mood.InsanityResult = DfInsanityType.Catatonic;
                    }
                }
            }
        }
    }
}
