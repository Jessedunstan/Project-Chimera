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
    /// Evaluates active strange moods across all artisan slots using a default myth context.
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
        WorldCreationMyth fallbackMyth = ProceduralCreationMythEngine.Generate(0x3249654F4F44954UL);
        StepWithMyth(
            moods,
            outArtifacts,
            ref artifactCount,
            currentMicroTick,
            in fallbackMyth,
            artifactValueSliderVal,
            berserkRatioSliderVal);
    }

    /// <summary>
    /// Evaluates active strange moods across all artisan slots, linking artifact naming and
    /// quality bias to the world's procedural Creation Myth. Zero heap allocation.
    /// </summary>
    public static void StepWithMyth(
        Span<DfStrangeMoodState> moods,
        Span<DfArtifactRecord> outArtifacts,
        ref int artifactCount,
        ulong currentMicroTick,
        in WorldCreationMyth myth,
        float artifactValueSliderVal = 0.5f,
        float berserkRatioSliderVal = 0.5f)
    {
        float valueMult = DfSliderDefinitions.EvaluateSliderMultiplier(
            DfSliderDefinitions.ArtifactValueMultiplierSliderId, artifactValueSliderVal);
        float mythBias = myth.ArtifactQualityBias > 0.0f ? myth.ArtifactQualityBias : 1.0f;
        float finalQualityMult = valueMult * mythBias;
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
                    MaterialId primaryMat = ResolvePrimaryMaterial(mood.DemandsRequired, mood.MoodType);
                    DfFixedString64 artifactName = BuildProceduralArtifactName(in myth, in mood, primaryMat, artifactId);

                    float baseVal = 300.0f;
                    if (MaterialRegistry.TryGetProperties(primaryMat, out var props))
                    {
                        baseVal = MathF.Max(300.0f, props.ImpactFracture * 0.002f + props.SolidDensity * 0.05f);
                    }

                    outArtifacts[artifactCount++] = new DfArtifactRecord(
                        artifactId: artifactId,
                        name: artifactName,
                        creatorEntityId: mood.CrafterEntityId,
                        primaryMaterialId: (ushort)primaryMat,
                        baseMaterialValue: baseVal,
                        qualityMultiplier: finalQualityMult,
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

    /// <summary>
    /// Deterministically constructs a zero-allocation procedural artifact name linked to the
    /// world's Creation Myth, primary material, and strange mood classification.
    /// </summary>
    public static DfFixedString64 BuildProceduralArtifactName(
        in WorldCreationMyth myth,
        in DfStrangeMoodState mood,
        MaterialId primaryMat,
        uint artifactId)
    {
        uint mix = (uint)(myth.WorldSeed ^ (myth.WorldSeed >> 32)) ^ (mood.CrafterEntityId * 2654435761u) ^ (artifactId * 747796405u);
        MythSphereKind sphere = (mix & 1u) == 0 ? myth.DominantSphere : myth.SecondarySphere;
        ReadOnlySpan<char> sphereAdj = ProceduralCreationMythEngine.GetSphereAdjective(sphere);

        ReadOnlySpan<char> matNoun = primaryMat switch
        {
            MaterialId.MetalAdamantine => "Adamant",
            MaterialId.MetalElectrum => "Electrum",
            MaterialId.MetalSilver => "Quicksilver",
            MaterialId.MetalPlatinum => "Platinum",
            MaterialId.MetalSteel => "Steel",
            MaterialId.GemSapphire => "Sapphire",
            MaterialId.GemDiamond => "Diamond",
            MaterialId.RockGranite => "Granite",
            MaterialId.RockObsidian => "Obsidian",
            MaterialId.RockBasalt => "Basalt",
            MaterialId.WoodOak => "Heartwood",
            MaterialId.Bone => "Ivory",
            _ => "Runestone"
        };

        ReadOnlySpan<char> formNoun = mood.MoodType switch
        {
            DfStrangeMoodType.Fey => (mix % 2 == 0) ? "Crown" : "Sunblade",
            DfStrangeMoodType.Secretive => (mix % 2 == 0) ? "Aegis" : "Astrolabe",
            DfStrangeMoodType.Possessed => (mix % 2 == 0) ? "Reliquary" : "Chalice",
            DfStrangeMoodType.Fell => (mix % 2 == 0) ? "Cleaver" : "Idol",
            DfStrangeMoodType.Macabre => (mix % 2 == 0) ? "Scepter" : "Censer",
            _ => "Masterwork"
        };

        Span<char> buf = stackalloc char[64];
        int pos = 0;
        pos += CopyClamp("The ", buf.Slice(pos));
        pos += CopyClamp(sphereAdj, buf.Slice(pos));
        pos += CopyClamp(" ", buf.Slice(pos));
        pos += CopyClamp(matNoun, buf.Slice(pos));
        pos += CopyClamp(" ", buf.Slice(pos));
        pos += CopyClamp(formNoun, buf.Slice(pos));
        return new DfFixedString64(buf.Slice(0, pos));
    }

    private static int CopyClamp(ReadOnlySpan<char> src, Span<char> dst)
    {
        int n = Math.Min(src.Length, dst.Length);
        src.Slice(0, n).CopyTo(dst);
        return n;
    }
}
