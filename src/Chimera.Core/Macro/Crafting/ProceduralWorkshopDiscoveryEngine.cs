using System;
using System.Runtime.InteropServices;
using Chimera.Core.Macro.History;
using Chimera.Core.Macro.Materials;

namespace Chimera.Core.Macro.Crafting;

/// <summary>Physical voxel workshop archetypes in Chimera.</summary>
public enum ProceduralWorkshopKind : byte
{
    Runeforge = 0,
    Alembic = 1,
    ArtisanBench = 2,
    RelicAltar = 3
}

/// <summary>
/// A world-seeded procedural workshop reaction unlocked through artisan/scholar research.
/// Zero-allocation unmanaged struct.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct ProceduralWorkshopReaction
{
    public ushort ReactionId;
    public ProceduralWorkshopKind WorkshopKind;
    public MythSphereKind AffinitySphere;
    public MaterialId InputPrimary;
    public MaterialId InputCatalyst;
    public MaterialId OutputMaterial;
    public float ResearchProgress;
    public float ResearchRequired;
    public float FaithCost;
    public float QualityBonus;
    public bool IsDiscovered;
    public DfFixedString64 Name;
}

/// <summary>
/// Continuous world-rule modifiers derived from the world's Creation Myth.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public readonly struct MythWorldModifiers
{
    public readonly float RunicResonanceMultiplier;
    public readonly float ArtifactQualityBias;
    public readonly float FaithPowerMultiplier;
    public readonly float ResearchSpeedMultiplier;

    public MythWorldModifiers(
        float runicResonanceMultiplier,
        float artifactQualityBias,
        float faithPowerMultiplier,
        float researchSpeedMultiplier)
    {
        RunicResonanceMultiplier = runicResonanceMultiplier;
        ArtifactQualityBias = artifactQualityBias;
        FaithPowerMultiplier = faithPowerMultiplier;
        ResearchSpeedMultiplier = researchSpeedMultiplier;
    }
}

/// <summary>
/// Pure C# Dwarf Fortress "Myth and Magic" style procedural workshop research & reaction engine.
/// Generates a world-specific knowledge web of runic & alchemical reactions from the Creation Myth,
/// and advances discovery deterministically at 60Hz with zero steady-state heap allocation.
/// </summary>
public static class ProceduralWorkshopDiscoveryEngine
{
    public const int DefaultReactionCount = 8;

    private static readonly MaterialId[] PrimaryInputs =
    {
        MaterialId.RockGranite,
        MaterialId.RockBasalt,
        MaterialId.RockObsidian,
        MaterialId.MetalSteel,
        MaterialId.MetalElectrum,
        MaterialId.WoodOak,
        MaterialId.GemSapphire,
        MaterialId.GemDiamond
    };

    private static readonly MaterialId[] CatalystInputs =
    {
        MaterialId.MetalAdamantine,
        MaterialId.GemSapphire,
        MaterialId.RockObsidian,
        MaterialId.MetalPlatinum,
        MaterialId.GemDiamond,
        MaterialId.RockBasalt
    };

    private static readonly string[] ReactionForms =
    {
        "Transmutation",
        "Tempering",
        "Distillation",
        "Etching",
        "Infusion",
        "Quenching",
        "Crystallization",
        "Sanctification"
    };

    /// <summary>
    /// Populates <paramref name="outReactions"/> with a deterministic, myth-aligned knowledge web.
    /// </summary>
    public static int GenerateKnowledgeWeb(in WorldCreationMyth myth, Span<ProceduralWorkshopReaction> outReactions)
    {
        int count = Math.Min(outReactions.Length, DefaultReactionCount);
        ulong s = myth.WorldSeed ^ 0xD1B54A32D192ED03UL;

        for (int i = 0; i < count; i++)
        {
            var kind = (ProceduralWorkshopKind)(i % 4);
            var sphere = (i % 2 == 0)
                ? myth.DominantSphere
                : (MythSphereKind)(((int)myth.SecondarySphere + i) % 8);

            MaterialId primary = PrimaryInputs[(NextUInt(ref s) + (uint)i) % (uint)PrimaryInputs.Length];
            MaterialId catalyst = (i == 0) ? myth.SacredMaterial : CatalystInputs[NextUInt(ref s) % (uint)CatalystInputs.Length];
            MaterialId output = ResolveOutputMaterial(sphere, kind, i);

            float req = 40.0f + (i * 15.0f) + (NextUInt(ref s) % 25);
            float faithCost = 5.0f + (i * 2.5f);
            float qualBonus = 1.15f + (i * 0.08f) * myth.ArtifactQualityBias;

            DfFixedString64 name = BuildReactionName(sphere, kind, i);

            outReactions[i] = new ProceduralWorkshopReaction
            {
                ReactionId = (ushort)(i + 1),
                WorkshopKind = kind,
                AffinitySphere = sphere,
                InputPrimary = primary,
                InputCatalyst = catalyst,
                OutputMaterial = output,
                ResearchProgress = 0.0f,
                ResearchRequired = req,
                FaithCost = faithCost,
                QualityBonus = qualBonus,
                IsDiscovered = (i == 0), // First foundational rite is known at embark
                Name = name
            };
        }

        return count;
    }

    /// <summary>
    /// Advances research on the next undiscovered reaction matching <paramref name="kind"/> (or any if null),
    /// returning the 0-based index of a newly discovered reaction, or -1 if none completed this tick.
    /// </summary>
    public static int StepResearch(
        Span<ProceduralWorkshopReaction> reactions,
        in WorldCreationMyth myth,
        float researchRatePerSecond,
        float dt,
        ProceduralWorkshopKind? filterKind = null)
    {
        if (researchRatePerSecond <= 0.0f || dt <= 0.0f) return -1;

        var mods = EvaluateMythWorldModifiers(in myth);
        float delta = researchRatePerSecond * mods.ResearchSpeedMultiplier * dt;

        for (int i = 0; i < reactions.Length; i++)
        {
            ref var rx = ref reactions[i];
            if (rx.ReactionId == 0 || rx.IsDiscovered) continue;
            if (filterKind.HasValue && rx.WorkshopKind != filterKind.Value) continue;

            float sphereBoost = rx.AffinitySphere == myth.DominantSphere ? 1.25f : 1.0f;
            rx.ResearchProgress += delta * sphereBoost;
            if (rx.ResearchProgress >= rx.ResearchRequired)
            {
                rx.ResearchProgress = rx.ResearchRequired;
                rx.IsDiscovered = true;
                return i;
            }

            // Advance one active research target at a time
            break;
        }

        return -1;
    }

    public static MythWorldModifiers EvaluateMythWorldModifiers(in WorldCreationMyth myth)
    {
        float res = myth.RunicResonanceMultiplier > 0.0f ? myth.RunicResonanceMultiplier : 1.0f;
        float qual = myth.ArtifactQualityBias > 0.0f ? myth.ArtifactQualityBias : 1.0f;
        float faith = myth.FaithPowerMultiplier > 0.0f ? myth.FaithPowerMultiplier : 1.0f;
        float researchSpeed = 0.5f * (res + faith);
        return new MythWorldModifiers(res, qual, faith, researchSpeed);
    }

    /// <summary>
    /// Computes an emergent research-speed multiplier from real surrounding VoxelWorld blocks
    /// (sacred material blocks, magma/obsidian thermal blocks, and gem/rune inlays). Zero GC.
    /// </summary>
    public static float ComputeVoxelResonanceBonus(
        in WorldCreationMyth myth,
        int sacredVoxelCount,
        int thermalVoxelCount,
        int gemVoxelCount)
    {
        float sacred = Math.Clamp(sacredVoxelCount, 0, 12) * 0.08f;
        float thermal = Math.Clamp(thermalVoxelCount, 0, 12) * 0.05f;
        float gem = Math.Clamp(gemVoxelCount, 0, 12) * 0.06f;
        float mult = myth.RunicResonanceMultiplier > 0.0f ? myth.RunicResonanceMultiplier : 1.0f;
        return 1.0f + (sacred + thermal + gem) * mult;
    }

    /// <summary>
    /// Computes the faith reservoir power surge granted when a Strange Mood artifact aligned
    /// with the world's Creation Myth is forged. Zero GC.
    /// </summary>
    public static float ComputeArtifactFaithSurge(in WorldCreationMyth myth, in DfArtifactRecord artifact)
    {
        float faithMult = myth.FaithPowerMultiplier > 0.0f ? myth.FaithPowerMultiplier : 1.0f;
        float baseVal = Math.Clamp(artifact.TotalValue, 0.0f, 5000000.0f);
        return MathF.Log10(1.0f + baseVal) * 4.0f * faithMult;
    }

    public static int CountDiscovered(ReadOnlySpan<ProceduralWorkshopReaction> reactions)
    {
        int n = 0;
        for (int i = 0; i < reactions.Length; i++)
        {
            if (reactions[i].ReactionId != 0 && reactions[i].IsDiscovered) n++;
        }
        return n;
    }

    private static MaterialId ResolveOutputMaterial(MythSphereKind sphere, ProceduralWorkshopKind kind, int index)
    {
        if (kind == ProceduralWorkshopKind.RelicAltar || sphere == MythSphereKind.Forge)
            return MaterialId.MetalAdamantine;
        if (sphere == MythSphereKind.Quicksilver)
            return MaterialId.MetalElectrum;
        if (sphere == MythSphereKind.Aether || sphere == MythSphereKind.Frost)
            return (index % 2 == 0) ? MaterialId.GemSapphire : MaterialId.GemDiamond;
        if (sphere == MythSphereKind.Ember || sphere == MythSphereKind.Shadow)
            return MaterialId.RockObsidian;
        return MaterialId.MetalSteel;
    }

    private static DfFixedString64 BuildReactionName(MythSphereKind sphere, ProceduralWorkshopKind kind, int index)
    {
        ReadOnlySpan<char> adj = ProceduralCreationMythEngine.GetSphereAdjective(sphere);
        ReadOnlySpan<char> form = ReactionForms[index % ReactionForms.Length].AsSpan();
        ReadOnlySpan<char> station = kind switch
        {
            ProceduralWorkshopKind.Runeforge => "Rune",
            ProceduralWorkshopKind.Alembic => "Elixir",
            ProceduralWorkshopKind.ArtisanBench => "Craft",
            _ => "Relic"
        };

        Span<char> buf = stackalloc char[64];
        int pos = 0;
        pos += CopyClamp(adj, buf.Slice(pos));
        pos += CopyClamp(" ", buf.Slice(pos));
        pos += CopyClamp(station, buf.Slice(pos));
        pos += CopyClamp(" ", buf.Slice(pos));
        pos += CopyClamp(form, buf.Slice(pos));
        return new DfFixedString64(buf.Slice(0, pos));
    }

    private static int CopyClamp(ReadOnlySpan<char> src, Span<char> dst)
    {
        int n = Math.Min(src.Length, dst.Length);
        src.Slice(0, n).CopyTo(dst);
        return n;
    }

    private static uint NextUInt(ref ulong state)
    {
        state ^= state >> 12;
        state ^= state << 25;
        state ^= state >> 27;
        return (uint)((state * 0x2545F4914F6CDD1DUL) >> 32);
    }
}
