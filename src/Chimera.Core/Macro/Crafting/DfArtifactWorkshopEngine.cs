using System;
using Chimera.Core.Macro.History;
using Chimera.Core.Macro.Items;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Macro.Sliders;

namespace Chimera.Core.Macro.Crafting;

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

                    MaterialId primaryMat = ResolvePrimaryMaterial(mood.DemandsRequired, mood.MoodType);
                    float baseVal = 300.0f;
                    if (MaterialRegistry.TryGetProperties(primaryMat, out var props))
                    {
                        baseVal = MathF.Max(300.0f, props.ImpactFracture * 0.002f + props.SolidDensity * 0.05f);
                    }

                    outArtifacts[artifactCount++] = new DfArtifactRecord(
                        artifactId: artifactId,
                        name: new DfFixedString64(artifactName),
                        creatorEntityId: mood.CrafterEntityId,
                        primaryMaterialId: (ushort)primaryMat,
                        baseMaterialValue: baseVal,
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

    public static MaterialId ResolvePrimaryMaterial(DfCraftingDemandFlags demands, DfStrangeMoodType moodType)
    {
        if (moodType == DfStrangeMoodType.Fey) return MaterialId.MetalAdamantine;
        if ((demands & DfCraftingDemandFlags.MetalBars) != 0) return MaterialId.MetalSteel;
        if ((demands & (DfCraftingDemandFlags.CutGems | DfCraftingDemandFlags.RoughGems)) != 0) return MaterialId.GemSapphire;
        if ((demands & DfCraftingDemandFlags.RawStone) != 0) return MaterialId.RockGranite;
        if ((demands & DfCraftingDemandFlags.WoodLogs) != 0) return MaterialId.WoodOak;
        if ((demands & (DfCraftingDemandFlags.Bones | DfCraftingDemandFlags.Shells)) != 0) return MaterialId.Bone;
        return MaterialId.MetalAdamantine;
    }

    public static bool TryGetDemandArchetype(DfCraftingDemandFlags demandBit, out SimItemArchetypeId archetype)
    {
        switch (demandBit)
        {
            case DfCraftingDemandFlags.WoodLogs: archetype = SimItemArchetypeId.TimberWoodLog; return true;
            case DfCraftingDemandFlags.CutGems: archetype = SimItemArchetypeId.CutGemstone; return true;
            case DfCraftingDemandFlags.RoughGems: archetype = SimItemArchetypeId.RoughGemstone; return true;
            case DfCraftingDemandFlags.MetalBars: archetype = SimItemArchetypeId.ForgedMetalIngot; return true;
            case DfCraftingDemandFlags.RawStone: archetype = SimItemArchetypeId.GraniteVoxelBlock; return true;
            case DfCraftingDemandFlags.Cloth: archetype = SimItemArchetypeId.WovenClothRoll; return true;
            case DfCraftingDemandFlags.Bones: archetype = SimItemArchetypeId.AnimalTibiaBone; return true;
            case DfCraftingDemandFlags.Shells: archetype = SimItemArchetypeId.ChitinShellPlate; return true;
            default: archetype = SimItemArchetypeId.None; return false;
        }
    }
}
