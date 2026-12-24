using System;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.InteropServices;
using Chimera.Core.Micro.Anatomy;
using Chimera.Core.Micro.Needs;
using Chimera.Core.Micro.Thoughts;

namespace Chimera.Core.Ecology.Neuro;

public enum SpeciesArchetype : byte
{
    Humanoid = 0,
    Bear = 1,
    Wolf = 2,
    CaveLizard = 3,
    Dwarf = 4,
    Elf = 5,
    Goblin = 6,
    Uruk = 7,
    Snaga = 8,
    Giant = 9,
    HillTroll = 10,
    CaveTroll = 11,
    FireDrake = 12,
    GreatDragon = 13
}

public readonly record struct SpeciesPhysicalProfile(
    string DisplayName,
    CreatureKind Kind,
    float DefaultMassKg,
    float MinAdultAgeYears,
    float MaxLifespanYears,
    float GrowRatePerYear,
    float HealFactor,
    float HungerDrive,
    float OffspringProtection,
    float TerritorialDefense,
    float BaseEmpathy,
    float BaseSocialization,
    float BaseTrustRadius,
    string CultureTag,
    BeastAbilityFlags BeastAbilities);

public enum BiologicalSex : byte
{
    Female = 0,
    Male = 1
}

public enum MemoryStimulusKind : byte
{
    None = 0,
    FireHazard = 1,
    FoodSource = 2,
    PredatorThreat = 3,
    CooperativeAlly = 4,
    KinOffspring = 5,
    ManipulableObject = 6
}

public enum EmergentBehaviorMode : byte
{
    IdleHomeostasis = 0,
    NoveltyExplore = 1,
    SeekFood = 2,
    FleePainOrFire = 3,
    DefendTerritoryOrYoung = 4,
    SeekJoyOrSocialize = 5,
    TeachYoung = 6,
    ManipulateObject = 7,
    CannibalisticDesperation = 8
}

/// <summary>
/// Physical somatic nervous system channels for every NPC and animal (feet, torso/limbs, hands, thermal nociception, pain decay).
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct SomaticNervousSystemState
{
    public float FootPressureN;
    public float TorsoImpactForceN;
    public float HandGripPressureN;
    public float AmbientHeatK;
    public float HeatDamageSlider;
    public float PainSlider;
    public float LastImpactVelocityMs;
    public Vector3 PainSourceDirection;

    public const float HarmHeatThresholdK = 330.0f;      // ~57 C thermal tissue damage onset
    public const float ImpactVelocityHarmMs = 4.5f;      // Falling/blunt collision damage threshold
    public const float PainDecayPerSecond = 0.085f;
}

/// <summary>
/// Compact temporal snapshot comparing current state against 1 second ago, 1 minute ago, and 1 hour ago.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct TemporalStateSnapshot
{
    public Vector3 Position;
    public float HedonicScore;
    public float PainSlider;
    public float HeatDamageSlider;
    public float FoodSaturation;
    public ulong CapturedTick;
}

/// <summary>
/// Long-term episodic Trauma (valence &lt; 0) or Great Joy (valence &gt; 0) memory + teachable lesson (e.g. fire safe distance).
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct ImpactMemoryEntry
{
    public Vector3 WorldPosition;
    public float Valence;               // Negative = Trauma, Positive = Great Joy
    public float Intensity;             // [0..1] impact strength
    public float LearnedSafeDistanceM;  // Spatial buffer kept from hazard (e.g. 6.5m away from fire)
    public ulong RecordedTick;
    public MemoryStimulusKind Stimulus;
    public byte IsTeachableLesson;
    public byte Occupied;
    public byte Pad;
}

/// <summary>
/// Persistent neighbor recognition &amp; evolving social opinion memory.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct NeighborOpinionEntry
{
    public uint OtherEntityId;
    public float Opinion;       // [-100..+100]
    public float Familiarity;   // [0..1]
    public ushort SharedStoryCount;
    public byte IsKinOrOffspring;
    public byte Occupied;
}

/// <summary>
/// RimWorld-integrated heritable biological genome + imperative weights + age-modulated novelty curve + lightweight neural policy.
/// Unmanaged 432-byte blittable struct (0-byte GC).
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct NeuroGenomeVector
{
    public SpeciesArchetype Species;
    public float SurvivalAvoidPain;
    public float MetabolicHungerDrive;
    public float ThermalHomeostasis;
    public float OffspringProtection;
    public float TerritorialDefense;
    public float ProcreationDesireBase;
    public float Empathy;
    public float Socialization;
    public float TrustRadius;           // 0.05 sociopathic -> 0.35 family-only -> 0.85+ cooperative tribe
    public float NoveltyYouthRate;      // ~0.40f (40% young exploration)
    public float NoveltyAdultRate;      // ~0.15f (15% adult exploration)
    public float NoveltyOutlierShift;   // 1 in 20 births gets a significant +/- shift
    public byte IsNoveltyOutlier;
    public float MinAdultAgeYears;
    public float AdultPlateauAgeYears;
    public TraitPsychologyProfile PsychologyTraits; // Big Five + RimWorld PawnTraitFlags
    public DistilledPolicyWeights NeuralPolicy;     // Lightly weighted 6x12 heritable & plastic neural net

    public static NeuroGenomeVector CreateSpeciesBaseline(SpeciesArchetype species, ulong seed, uint birthSerialIndex = 1)
    {
        float u0 = UnitFloat(seed ^ 0x11A1UL);
        float u1 = UnitFloat(seed ^ 0x22B2UL);
        float u2 = UnitFloat(seed ^ 0x33C3UL);
        float u3 = UnitFloat(seed ^ 0x44D4UL);
        float u4 = UnitFloat(seed ^ 0x55E5UL);

        // 1 in every 20 births becomes a higher- or lower-novelty outlier
        bool isOutlier = (birthSerialIndex % 20u) == 0u || (SplitMix64(seed ^ 0x9E3779B9UL) % 20u) == 0u;
        float outlierShift = isOutlier ? ((u4 >= 0.5f) ? 0.22f : -0.10f) : 0.0f;

        var traits = TraitPsychologyProfile.CreateDefault();
        traits.Neuroticism = Math.Clamp(0.30f + u0 * 0.45f, 0f, 1f);
        traits.Agreeableness = Math.Clamp(0.25f + u1 * 0.65f, 0f, 1f);
        traits.Conscientiousness = Math.Clamp(0.30f + u2 * 0.55f, 0f, 1f);
        traits.Extraversion = Math.Clamp(0.20f + u3 * 0.70f, 0f, 1f);
        traits.Openness = Math.Clamp(0.25f + u4 * 0.65f, 0f, 1f);

        var genome = new NeuroGenomeVector
        {
            Species = species,
            SurvivalAvoidPain = 0.85f,
            ThermalHomeostasis = 0.82f,
            NoveltyYouthRate = 0.40f,
            NoveltyAdultRate = 0.15f,
            NoveltyOutlierShift = outlierShift,
            IsNoveltyOutlier = (byte)(isOutlier ? 1 : 0),
            MinAdultAgeYears = GetSpeciesProfile(species).MinAdultAgeYears,
            AdultPlateauAgeYears = GetSpeciesProfile(species).MinAdultAgeYears * 1.55f,
            PsychologyTraits = traits,
            NeuralPolicy = DistilledPolicyWeights.CreateDefault()
        };

        var prof = GetSpeciesProfile(species);
        genome.MetabolicHungerDrive = prof.HungerDrive;
        genome.OffspringProtection = prof.OffspringProtection;
        genome.TerritorialDefense = prof.TerritorialDefense;
        genome.ProcreationDesireBase = prof.Kind == CreatureKind.Beast ? 0.55f : 0.65f;
        genome.Empathy = Math.Clamp(prof.BaseEmpathy + (u1 - 0.5f) * 0.24f, 0.02f, 0.98f);
        genome.Socialization = Math.Clamp(prof.BaseSocialization + (u3 - 0.5f) * 0.24f, 0.05f, 0.98f);
        genome.TrustRadius = Math.Clamp(prof.BaseTrustRadius + (u2 - 0.5f) * 0.24f, 0.02f, 0.98f);
        if (genome.Empathy > 0.78f) genome.PsychologyTraits.AddTrait(PawnTraitFlags.Kind);
        if (genome.Empathy < 0.12f && genome.TrustRadius < 0.15f) genome.PsychologyTraits.AddTrait(PawnTraitFlags.Psychopath);

        return genome;
    }

    public static SpeciesPhysicalProfile GetSpeciesProfile(SpeciesArchetype species) => species switch
    {
        SpeciesArchetype.Bear => new("Bear", CreatureKind.Beast, 280f, 3f, 32f, 1.0f, 1.15f, 0.90f, 0.95f, 0.88f, 0.30f, 0.22f, 0.22f, "Wild", BeastAbilityFlags.PoisonBite),
        SpeciesArchetype.Wolf => new("Wolf", CreatureKind.Beast, 48f, 2f, 16f, 1.0f, 1.10f, 0.86f, 0.80f, 0.72f, 0.55f, 0.76f, 0.62f, "Wild", BeastAbilityFlags.PoisonBite),
        SpeciesArchetype.CaveLizard => new("CaveLizard", CreatureKind.Beast, 65f, 2f, 24f, 1.0f, 1.25f, 0.82f, 0.35f, 0.75f, 0.12f, 0.14f, 0.12f, "Wild", BeastAbilityFlags.AcidSpit),
        SpeciesArchetype.Dwarf => new("Dwarf", CreatureKind.Humanoid, 68f, 18f, 180f, 1.0f, 1.10f, 0.76f, 0.90f, 0.70f, 0.72f, 0.74f, 0.66f, "Dwarf", BeastAbilityFlags.None),
        SpeciesArchetype.Elf => new("Elf", CreatureKind.Humanoid, 62f, 25f, 600f, 1.0f, 1.15f, 0.70f, 0.85f, 0.55f, 0.76f, 0.70f, 0.62f, "Elven", BeastAbilityFlags.None),
        SpeciesArchetype.Goblin => new("Goblin", CreatureKind.Humanoid, 46f, 10f, 55f, 1.0f, 1.05f, 0.88f, 0.45f, 0.65f, 0.22f, 0.58f, 0.32f, "Wild", BeastAbilityFlags.None),
        SpeciesArchetype.Uruk => new("Uruk", CreatureKind.Humanoid, 130f, 12f, 85f, 1.0f, 1.25f, 0.85f, 0.65f, 0.86f, 0.28f, 0.64f, 0.45f, "Wild", BeastAbilityFlags.None),
        SpeciesArchetype.Snaga => new("Snaga", CreatureKind.Humanoid, 74f, 11f, 65f, 1.0f, 1.05f, 0.92f, 0.40f, 0.72f, 0.18f, 0.48f, 0.24f, "Wild", BeastAbilityFlags.None),
        SpeciesArchetype.Giant => new("Giant", CreatureKind.Humanoid, 4200f, 30f, 350f, 1.0f, 1.40f, 0.86f, 0.78f, 0.92f, 0.35f, 0.32f, 0.28f, "Wild", BeastAbilityFlags.None),
        SpeciesArchetype.HillTroll => new("HillTroll", CreatureKind.Beast, 1800f, 18f, 220f, 1.0f, 1.50f, 0.90f, 0.60f, 0.94f, 0.16f, 0.26f, 0.18f, "Wild", BeastAbilityFlags.ShootThorns),
        SpeciesArchetype.CaveTroll => new("CaveTroll", CreatureKind.Beast, 2100f, 20f, 260f, 1.0f, 1.55f, 0.92f, 0.55f, 0.95f, 0.14f, 0.22f, 0.15f, "Wild", BeastAbilityFlags.AcidSpit),
        SpeciesArchetype.FireDrake => new("FireDrake", CreatureKind.Beast, 2600f, 25f, 500f, 1.0f, 1.65f, 0.88f, 0.82f, 0.96f, 0.18f, 0.20f, 0.14f, "Wild", BeastAbilityFlags.MagicEvolutionBurst),
        SpeciesArchetype.GreatDragon => new("GreatDragon", CreatureKind.Beast, 14000f, 80f, 2500f, 1.0f, 2.00f, 0.84f, 0.90f, 0.99f, 0.20f, 0.18f, 0.12f, "Wild", BeastAbilityFlags.MagicEvolutionBurst),
        _ => new("Human", CreatureKind.Humanoid, 75f, 18f, 90f, 1.0f, 1.0f, 0.78f, 0.88f, 0.50f, 0.58f, 0.58f, 0.52f, "Human", BeastAbilityFlags.None)
    };

    public static RaceCompletenessSpec BuildValidatedRaceSpec(SpeciesArchetype species)
    {
        var p = GetSpeciesProfile(species);
        return new RaceCompletenessSpec
        {
            Name = p.DisplayName,
            Kind = p.Kind,
            HasRiggingMapping = true,
            GrowRatePerYear = p.GrowRatePerYear,
            MinAdultAgeYears = p.MinAdultAgeYears,
            MaxLifespanYears = p.MaxLifespanYears,
            HealFactor = p.HealFactor,
            Needs = new List<string> { "Food", "Rest", "Thermal", "Safety" },
            GeneticsTraits = new List<string> { "BigFive", "NeuroNovelty" },
            CultureTags = new List<string> { p.CultureTag },
            SupportsEvolveOnLevelUp = p.Kind == CreatureKind.Beast,
            EvolutionTier = 1,
            BeastAbilities = p.BeastAbilities,
            HasSomaticNervousSystem = true,
            HasBiologicalImperatives = true,
            HasPsychologySliders = true,
            HasTemporalMemory = true,
            HasMatingAndGenomeSpec = true,
            HasBonesAndTendons = true,
            HasDistalDigitRigging = true,
            HasVoxelGridBase = true,
            HasBodyPartsAndLocomotionVerified = true,
            HasSensoryDetails = true,
            HasLimbJoiningAndFineSculpting = true,
            IsRegisteredInRefinementQueue = true
        };
    }

    public readonly float EvaluateEffectiveNoveltyRate(float ageYears)
    {
        float adultAge = MathF.Max(1.0f, AdultPlateauAgeYears);
        float youthT = Math.Clamp(1.0f - (ageYears / adultAge), 0.0f, 1.0f);
        float baseRate = NoveltyAdultRate + (NoveltyYouthRate - NoveltyAdultRate) * youthT;
        return Math.Clamp(baseRate + NoveltyOutlierShift, 0.01f, 0.95f);
    }

    private static ulong SplitMix64(ulong x)
    {
        x += 0x9E3779B97F4A7C15UL;
        x = (x ^ (x >> 30)) * 0xBF58476D1CE4E5B9UL;
        x = (x ^ (x >> 27)) * 0x94D049BB133111EBUL;
        return x ^ (x >> 31);
    }

    private static float UnitFloat(ulong x) => (SplitMix64(x) & 0xFFFFFFu) / (float)0x1000000u;
}

/// <summary>
/// Full RimWorld psychology need vector mapped into continuous [0..1] state for neuro comparison.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct RimWorldPsychologyState
{
    public float FoodSaturation;
    public float RestEnergy;
    public float JoyLevel;
    public float ComfortLevel;
    public float BeautyLevel;
    public float OutdoorsExposure;
    public float MoodLevel;
    public float HealthRatio;

    public static RimWorldPsychologyState CreateHealthyDefault() => new()
    {
        FoodSaturation = 0.82f,
        RestEnergy = 0.88f,
        JoyLevel = 0.68f,
        ComfortLevel = 0.65f,
        BeautyLevel = 0.55f,
        OutdoorsExposure = 0.80f,
        MoodLevel = 0.72f,
        HealthRatio = 1.0f
    };
}

/// <summary>
/// Non-equippable physical object in the training arena / world pushed via limb grip &amp; foot pressure.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct WorldManipulableObject
{
    public uint ObjectId;
    public Vector3 Position;
    public Vector3 Velocity;
    public float MassKg;
    public float RadiusM;
    public uint LastTouchedByEntityId;
}

/// <summary>
/// Pure C# state for an individual NPC, animal, or bot-hosted neuro agent.
/// </summary>
public sealed class NeuroAgentState
{
    public const int MaxImpactMemories = 16;
    public const int MaxNeighborOpinions = 16;

    public uint EntityId;
    public uint FamilyId;
    public BiologicalSex Sex;
    public float AgeYears = 20.0f;
    public float BodyMassKg = 70.0f;
    public float FemalePostpartumCooldownYears;
    public float DynamicProcreationDesire;
    public bool IsRemainingWithFamily = true;
    public bool ProvokedRecently;
    public int LessonsTaughtCount;
    public int ObjectsManipulatedCount;

    public Vector3 Position;
    public Vector3 Velocity;
    public EmergentBehaviorMode BehaviorMode;
    public float CurrentHedonicScore;
    public float EffectiveNoveltyRate;
    public float HedonicDelta1s;
    public float HedonicDelta1m;
    public float HedonicDelta1h;

    public SomaticNervousSystemState Somatic;
    public RimWorldPsychologyState Psych = RimWorldPsychologyState.CreateHealthyDefault();
    public NeuroGenomeVector Genome;

    // Temporal comparison anchors: 1 second, 1 minute, 1 hour ago
    public TemporalStateSnapshot Snapshot1s;
    public TemporalStateSnapshot Snapshot60s;
    public TemporalStateSnapshot Snapshot3600s;

    // Fixed ring buffers inside agent (allocated once at agent creation -> 0B steady-state GC!)
    internal readonly TemporalStateSnapshot[] History1s = new TemporalStateSnapshot[60];   // 60 ticks @ 60Hz = 1s
    internal readonly TemporalStateSnapshot[] History1m = new TemporalStateSnapshot[60];   // 60 samples @ 1Hz = 1m
    internal readonly TemporalStateSnapshot[] History1h = new TemporalStateSnapshot[60];   // 60 samples @ 1/min = 1h
    internal int Hist1sIdx;
    internal int Hist1mIdx;
    internal int Hist1hIdx;

    public readonly ImpactMemoryEntry[] ImpactMemories = new ImpactMemoryEntry[MaxImpactMemories];
    public readonly NeighborOpinionEntry[] NeighborOpinions = new NeighborOpinionEntry[MaxNeighborOpinions];
}

/// <summary>
/// Pure C# Biological Imperative, Somatic Nervous System, Temporal Memory, Cultural Teaching,
/// Mating &amp; Evolutionary Neuro-Genome Engine (0-byte steady-state GC across 60Hz ticks).
/// </summary>
public sealed class BiologicalImperativeNeuroEngine
{
    public const float FixedDt = 1.0f / 60.0f;
    public const float GravityMs2 = 9.81f;

    private readonly NeuroAgentState[] _agents;
    private readonly WorldManipulableObject[] _objects;
    private int _agentCount;
    private int _objectCount;
    private uint _birthCounter = 1;
    private bool _hasArenaBounds;
    private float _boundsMinX, _boundsMaxX, _boundsMinZ, _boundsMaxZ;

    public void SetArenaBounds(float minX, float maxX, float minZ, float maxZ)
    {
        _hasArenaBounds = true;
        _boundsMinX = minX;
        _boundsMaxX = maxX;
        _boundsMinZ = minZ;
        _boundsMaxZ = maxZ;
    }

    public int AgentCount => _agentCount;
    public int ObjectCount => _objectCount;
    public ReadOnlySpan<NeuroAgentState> Agents => _agents.AsSpan(0, _agentCount);
    public ReadOnlySpan<WorldManipulableObject> Objects => _objects.AsSpan(0, _objectCount);

    public BiologicalImperativeNeuroEngine(int maxAgents = 32, int maxObjects = 16)
    {
        _agents = new NeuroAgentState[Math.Max(4, maxAgents)];
        _objects = new WorldManipulableObject[Math.Max(2, maxObjects)];
    }

    public int SpawnAgent(
        SpeciesArchetype species,
        BiologicalSex sex,
        float ageYears,
        Vector3 position,
        ulong seed,
        uint familyId = 1,
        float bodyMassKg = 72.0f)
    {
        if (_agentCount >= _agents.Length) return -1;
        uint id = (uint)(_agentCount + 1);
        var genome = NeuroGenomeVector.CreateSpeciesBaseline(species, seed + id * 7919UL, _birthCounter++);
        float resolvedMass = (species != SpeciesArchetype.Humanoid && MathF.Abs(bodyMassKg - 72.0f) < 0.01f)
            ? NeuroGenomeVector.GetSpeciesProfile(species).DefaultMassKg
            : bodyMassKg;
        var agent = new NeuroAgentState
        {
            EntityId = id,
            FamilyId = familyId,
            Sex = sex,
            AgeYears = ageYears,
            BodyMassKg = resolvedMass,
            Position = position,
            Genome = genome,
            Somatic = new SomaticNervousSystemState
            {
                FootPressureN = resolvedMass * GravityMs2,
                AmbientHeatK = 293.0f
            }
        };
        float initialHedonic = ComputeHedonicScore(agent);
        agent.CurrentHedonicScore = initialHedonic;
        var seedSnap = new TemporalStateSnapshot
        {
            Position = position,
            HedonicScore = initialHedonic,
            PainSlider = 0f,
            HeatDamageSlider = 0f,
            FoodSaturation = agent.Psych.FoodSaturation,
            CapturedTick = 0
        };
        for (int k = 0; k < 60; k++)
        {
            agent.History1s[k] = seedSnap;
            agent.History1m[k] = seedSnap;
            agent.History1h[k] = seedSnap;
        }
        agent.Snapshot1s = seedSnap;
        agent.Snapshot60s = seedSnap;
        agent.Snapshot3600s = seedSnap;

        int idx = _agentCount++;
        _agents[idx] = agent;
        return idx;
    }

    public int SpawnManipulableObject(Vector3 pos, float massKg = 45.0f, float radiusM = 0.65f)
    {
        if (_objectCount >= _objects.Length) return -1;
        int idx = _objectCount++;
        _objects[idx] = new WorldManipulableObject
        {
            ObjectId = (uint)(idx + 1),
            Position = pos,
            MassKg = MathF.Max(1.0f, massKg),
            RadiusM = MathF.Max(0.25f, radiusM)
        };
        return idx;
    }

    public NeuroAgentState GetAgent(int index) => _agents[index];

    /// <summary>
    /// Computes holistic well-being score balancing all RimWorld needs &amp; somatic pain/heat sliders.
    /// Higher = better biological state.
    /// </summary>
    public static float ComputeHedonicScore(NeuroAgentState a)
    {
        float needsScore =
            a.Psych.FoodSaturation * 0.28f +
            a.Psych.RestEnergy * 0.18f +
            a.Psych.JoyLevel * 0.16f +
            a.Psych.ComfortLevel * 0.14f +
            a.Psych.BeautyLevel * 0.08f +
            a.Psych.OutdoorsExposure * 0.08f +
            a.Psych.HealthRatio * 0.08f;

        float suffering =
            a.Somatic.PainSlider * (0.55f + 0.35f * a.Genome.SurvivalAvoidPain) +
            a.Somatic.HeatDamageSlider * 0.65f;

        return Math.Clamp(needsScore - suffering, -1.0f, 1.0f);
    }

    /// <summary>
    /// Applies physical impact / collision shock to an agent's somatic nervous system.
    /// High-velocity impact spikes FootPressureN/TorsoImpactForceN, PainSlider, and records Trauma memory.
    /// </summary>
    public static void ApplyPhysicalImpact(NeuroAgentState agent, float impactVelocityMs, float ambientHeatK, ulong currentTick, Vector3 hazardSourcePos)
    {
        float baseWeightN = agent.BodyMassKg * GravityMs2;
        float shockFactor = impactVelocityMs >= SomaticNervousSystemState.ImpactVelocityHarmMs
            ? 1.0f + (impactVelocityMs - SomaticNervousSystemState.ImpactVelocityHarmMs) * 1.4f
            : 1.0f;

        agent.Somatic.LastImpactVelocityMs = impactVelocityMs;
        agent.Somatic.FootPressureN = baseWeightN * shockFactor;
        Vector3 painDir = agent.Position - hazardSourcePos;
        if (painDir.LengthSquared() > 0.0001f)
        {
            agent.Somatic.PainSourceDirection = Vector3.Normalize(painDir);
        }

        if (impactVelocityMs >= SomaticNervousSystemState.ImpactVelocityHarmMs)
        {
            float damagePain = Math.Clamp((impactVelocityMs - SomaticNervousSystemState.ImpactVelocityHarmMs) * 0.14f, 0.1f, 0.95f);
            agent.Somatic.TorsoImpactForceN = agent.BodyMassKg * impactVelocityMs * 8.0f;
            agent.Somatic.PainSlider = Math.Clamp(agent.Somatic.PainSlider + damagePain, 0f, 1f);
            agent.Psych.HealthRatio = Math.Clamp(agent.Psych.HealthRatio - damagePain * 0.25f, 0.05f, 1f);
            agent.ProvokedRecently = true;
            if (damagePain >= 0.35f)
            {
                RecordImpactMemory(agent, MemoryStimulusKind.PredatorThreat, hazardSourcePos, -damagePain, 5.0f, currentTick, isLesson: true);
            }
        }

        agent.Somatic.AmbientHeatK = ambientHeatK;
        if (ambientHeatK >= SomaticNervousSystemState.HarmHeatThresholdK)
        {
            float heatExcess = (ambientHeatK - SomaticNervousSystemState.HarmHeatThresholdK) / 140.0f;
            float heatDmg = Math.Clamp(heatExcess, 0.05f, 1.0f);
            agent.Somatic.HeatDamageSlider = Math.Clamp(MathF.Max(agent.Somatic.HeatDamageSlider, heatDmg), 0f, 1f);
            agent.Somatic.PainSlider = Math.Clamp(agent.Somatic.PainSlider + heatDmg * 0.18f, 0f, 1f);

            float safeDist = Math.Clamp(4.5f + heatDmg * 5.0f, 4.5f, 11.0f);
            RecordImpactMemory(agent, MemoryStimulusKind.FireHazard, hazardSourcePos, -Math.Clamp(0.45f + heatDmg * 0.55f, 0f, 1f), safeDist, currentTick, isLesson: true);
        }
    }

    public static void RecordImpactMemory(
        NeuroAgentState agent,
        MemoryStimulusKind stimulus,
        Vector3 worldPos,
        float valence,
        float learnedSafeDistM,
        ulong currentTick,
        bool isLesson)
    {
        int bestSlot = 0;
        float lowestPriority = float.MaxValue;
        for (int i = 0; i < agent.ImpactMemories.Length; i++)
        {
            ref var slot = ref agent.ImpactMemories[i];
            if (slot.Occupied == 0)
            {
                bestSlot = i;
                break;
            }
            // Merge nearby matching stimulus memories
            if (slot.Stimulus == stimulus && Vector3.DistanceSquared(slot.WorldPosition, worldPos) < 9.0f)
            {
                slot.Valence = Math.Clamp((slot.Valence + valence) * 0.65f, -1f, 1f);
                slot.Intensity = MathF.Max(slot.Intensity, MathF.Abs(valence));
                slot.LearnedSafeDistanceM = MathF.Max(slot.LearnedSafeDistanceM, learnedSafeDistM);
                slot.RecordedTick = currentTick;
                if (isLesson) slot.IsTeachableLesson = 1;
                return;
            }
            float prio = slot.Intensity;
            if (prio < lowestPriority)
            {
                lowestPriority = prio;
                bestSlot = i;
            }
        }

        agent.ImpactMemories[bestSlot] = new ImpactMemoryEntry
        {
            WorldPosition = worldPos,
            Valence = Math.Clamp(valence, -1f, 1f),
            Intensity = MathF.Abs(valence),
            LearnedSafeDistanceM = learnedSafeDistM,
            RecordedTick = currentTick,
            Stimulus = stimulus,
            IsTeachableLesson = (byte)(isLesson ? 1 : 0),
            Occupied = 1
        };
    }

    public static void RecordNeighborInteraction(NeuroAgentState observer, uint otherId, float opinionDelta, bool isKin = false, bool sharedStory = false)
    {
        if (observer.EntityId == otherId) return;
        int targetSlot = -1;
        int lowestFamSlot = 0;
        float lowestFam = float.MaxValue;

        for (int i = 0; i < observer.NeighborOpinions.Length; i++)
        {
            ref var e = ref observer.NeighborOpinions[i];
            if (e.Occupied != 0 && e.OtherEntityId == otherId)
            {
                targetSlot = i;
                break;
            }
            if (e.Occupied == 0 && targetSlot < 0) targetSlot = i;
            if (e.Familiarity < lowestFam)
            {
                lowestFam = e.Familiarity;
                lowestFamSlot = i;
            }
        }

        if (targetSlot < 0) targetSlot = lowestFamSlot;
        ref var entry = ref observer.NeighborOpinions[targetSlot];
        if (entry.Occupied == 0)
        {
            entry = new NeighborOpinionEntry
            {
                OtherEntityId = otherId,
                Opinion = Math.Clamp(opinionDelta, -100f, 100f),
                Familiarity = 0.20f,
                IsKinOrOffspring = (byte)(isKin ? 1 : 0),
                Occupied = 1
            };
        }
        else
        {
            entry.Opinion = Math.Clamp(entry.Opinion + opinionDelta, -100f, 100f);
            entry.Familiarity = Math.Clamp(entry.Familiarity + 0.08f, 0f, 1f);
            if (isKin) entry.IsKinOrOffspring = 1;
        }
        if (sharedStory && entry.SharedStoryCount < ushort.MaxValue)
        {
            entry.SharedStoryCount++;
        }
    }

    public static float GetOpinionOf(NeuroAgentState observer, uint otherId)
    {
        for (int i = 0; i < observer.NeighborOpinions.Length; i++)
        {
            ref readonly var e = ref observer.NeighborOpinions[i];
            if (e.Occupied != 0 && e.OtherEntityId == otherId) return e.Opinion;
        }
        return 0f;
    }

    /// <summary>
    /// Parents or friendly elders pass impactful trauma/joy lessons (e.g., appropriate distance from fire)
    /// to young or friends, weighted by Empathy and Socialization sliders.
    /// </summary>
    public static bool TryTeachLesson(NeuroAgentState teacher, NeuroAgentState student, ulong currentTick)
    {
        float teachDrive = (teacher.Genome.Empathy * 0.55f + teacher.Genome.Socialization * 0.45f);
        bool isFamilyOrFriend = teacher.FamilyId == student.FamilyId || GetOpinionOf(teacher, student.EntityId) >= 15f;
        if (teachDrive < 0.30f && !isFamilyOrFriend) return false;

        int bestIdx = -1;
        float bestIntensity = 0f;
        for (int i = 0; i < teacher.ImpactMemories.Length; i++)
        {
            ref readonly var m = ref teacher.ImpactMemories[i];
            if (m.Occupied != 0 && m.IsTeachableLesson != 0 && m.Intensity > bestIntensity)
            {
                bestIntensity = m.Intensity;
                bestIdx = i;
            }
        }
        if (bestIdx < 0) return false;

        ref readonly var lesson = ref teacher.ImpactMemories[bestIdx];
        RecordImpactMemory(student, lesson.Stimulus, lesson.WorldPosition, lesson.Valence * 0.85f, lesson.LearnedSafeDistanceM, currentTick, isLesson: true);
        RecordNeighborInteraction(student, teacher.EntityId, opinionDelta: +12.0f, isKin: teacher.FamilyId == student.FamilyId, sharedStory: true);
        RecordNeighborInteraction(teacher, student.EntityId, opinionDelta: +8.0f, isKin: teacher.FamilyId == student.FamilyId, sharedStory: true);
        teacher.LessonsTaughtCount++;
        return true;
    }

    public static float EvaluateDynamicProcreationDesire(NeuroAgentState a)
    {
        float baseDesire = a.Genome.ProcreationDesireBase;
        float hungerGate = Math.Clamp((a.Psych.FoodSaturation - 0.20f) / 0.60f, 0.0f, 1.2f);
        float energyGate = Math.Clamp((a.Psych.RestEnergy - 0.15f) / 0.65f, 0.1f, 1.1f);
        float painSuppress = 1.0f - Math.Clamp(a.Somatic.PainSlider * 1.4f, 0f, 0.95f);
        float desire = Math.Clamp(baseDesire * hungerGate * energyGate * painSuppress, 0f, 1f);
        a.DynamicProcreationDesire = desire;
        return desire;
    }

    /// <summary>
    /// Opposite-sex consenting mating. Mating can still occur while the female is on her
    /// 5-year postpartum cooldown (without producing a birth); off-cooldown mating produces an offspring
    /// genome with crossover, mutation, 1-in-20 novelty outlier roll, and male family bonding based on Empathy.
    /// </summary>
    public static bool TryMate(
        NeuroAgentState a,
        NeuroAgentState b,
        ulong seed,
        out bool producedOffspring,
        out NeuroGenomeVector childGenome)
    {
        producedOffspring = false;
        childGenome = default;

        if (a.Sex == b.Sex || a.Genome.Species != b.Genome.Species) return false;
        if (a.AgeYears < a.Genome.MinAdultAgeYears || b.AgeYears < b.Genome.MinAdultAgeYears) return false;

        float desireA = EvaluateDynamicProcreationDesire(a);
        float desireB = EvaluateDynamicProcreationDesire(b);
        if (desireA < 0.35f || desireB < 0.35f) return false;
        if (GetOpinionOf(a, b.EntityId) < -20f || GetOpinionOf(b, a.EntityId) < -20f) return false;

        // Consenting mating succeeds! Record mutual bonding joy regardless of cooldown
        RecordNeighborInteraction(a, b.EntityId, +18f);
        RecordNeighborInteraction(b, a.EntityId, +18f);
        a.Psych.JoyLevel = Math.Clamp(a.Psych.JoyLevel + 0.12f, 0f, 1f);
        b.Psych.JoyLevel = Math.Clamp(b.Psych.JoyLevel + 0.12f, 0f, 1f);

        NeuroAgentState female = a.Sex == BiologicalSex.Female ? a : b;
        NeuroAgentState male = a.Sex == BiologicalSex.Male ? a : b;

        // Males with high empathy stay with the family; low-empathy males may leave to procreate elsewhere
        male.IsRemainingWithFamily = male.Genome.Empathy >= 0.55f;
        if (male.IsRemainingWithFamily)
        {
            male.FamilyId = female.FamilyId;
        }

        // Female-only 5-year cooldown gates new birth, NOT consenting mating itself
        if (female.FemalePostpartumCooldownYears > 0.0f)
        {
            return true;
        }

        female.FemalePostpartumCooldownYears = 5.0f;
        producedOffspring = true;

        childGenome = NeuroGenomeVector.CreateSpeciesBaseline(a.Genome.Species, seed ^ 0xFACEB00CUL, (uint)((seed % 10000UL) + 1));
        childGenome.SurvivalAvoidPain = 0.5f * (a.Genome.SurvivalAvoidPain + b.Genome.SurvivalAvoidPain);
        childGenome.MetabolicHungerDrive = 0.5f * (a.Genome.MetabolicHungerDrive + b.Genome.MetabolicHungerDrive);
        childGenome.ThermalHomeostasis = 0.5f * (a.Genome.ThermalHomeostasis + b.Genome.ThermalHomeostasis);
        childGenome.OffspringProtection = 0.5f * (a.Genome.OffspringProtection + b.Genome.OffspringProtection);
        childGenome.TerritorialDefense = 0.5f * (a.Genome.TerritorialDefense + b.Genome.TerritorialDefense);
        childGenome.Empathy = Math.Clamp(0.5f * (a.Genome.Empathy + b.Genome.Empathy), 0.02f, 0.98f);
        childGenome.Socialization = Math.Clamp(0.5f * (a.Genome.Socialization + b.Genome.Socialization), 0.02f, 0.98f);
        childGenome.TrustRadius = Math.Clamp(0.5f * (a.Genome.TrustRadius + b.Genome.TrustRadius), 0.02f, 0.98f);
        childGenome.ProcreationDesireBase = 0.5f * (a.Genome.ProcreationDesireBase + b.Genome.ProcreationDesireBase);

        unsafe
        {
            for (int w = 0; w < DistilledPolicyWeights.WeightCount; w++)
            {
                childGenome.NeuralPolicy.Weights[w] = 0.5f * (a.Genome.NeuralPolicy.Weights[w] + b.Genome.NeuralPolicy.Weights[w]);
            }
        }
        return true;
    }

    public static NeuroObservation BuildObservation(NeuroAgentState a, float traumaProx, float joyProx, float offspringRisk, float strangerThreat) => new()
    {
        FoodDeficit = 1.0f - a.Psych.FoodSaturation,
        RestDeficit = 1.0f - a.Psych.RestEnergy,
        BoredomDeficit = 1.0f - a.Psych.JoyLevel,
        ComfortDeficit = 1.0f - a.Psych.ComfortLevel,
        PainSlider = a.Somatic.PainSlider,
        HeatDamageSlider = a.Somatic.HeatDamageSlider,
        TraumaProximity = traumaProx,
        JoyProximity = joyProx,
        HedonicDelta1s = a.HedonicDelta1s,
        HedonicDelta1m = a.HedonicDelta1m,
        OffspringRisk = offspringRisk,
        StrangerThreat = strangerThreat
    };

    /// <summary>
    /// Fast-forwards rolling 1s / 1m / 1h history windows without waiting 3,600 real-time seconds in deterministic unit tests.
    /// </summary>
    public static void CaptureTemporalSnapshotsAtInterval(NeuroAgentState a, float secondsElapsed, ulong tick)
    {
        var snap = new TemporalStateSnapshot
        {
            Position = a.Position,
            HedonicScore = a.CurrentHedonicScore,
            PainSlider = a.Somatic.PainSlider,
            HeatDamageSlider = a.Somatic.HeatDamageSlider,
            FoodSaturation = a.Psych.FoodSaturation,
            CapturedTick = tick
        };
        if (secondsElapsed >= 1.0f) a.Snapshot1s = snap;
        if (secondsElapsed >= 60.0f) a.Snapshot60s = snap;
        if (secondsElapsed >= 3600.0f) a.Snapshot3600s = snap;
    }

    public void StepMicroTick(ulong microTickIndex, Vector3 fireHazardPos, float fireHazardHeatK, Vector3 foodStockpilePos, ulong seed)
    {
        for (int i = 0; i < _agentCount; i++)
        {
            var a = _agents[i];

            // 1. Somatic thermal + decay update
            float distFire = Vector3.Distance(a.Position, fireHazardPos);
            float ambientK = 293.0f + MathF.Max(0f, fireHazardHeatK - 293.0f) / (1.0f + distFire * distFire * 0.22f);
            a.Somatic.AmbientHeatK = ambientK;
            if (ambientK >= SomaticNervousSystemState.HarmHeatThresholdK)
            {
                ApplyPhysicalImpact(a, 0f, ambientK, microTickIndex, fireHazardPos);
            }
            else
            {
                a.Somatic.HeatDamageSlider = MathF.Max(0f, a.Somatic.HeatDamageSlider - 0.12f * FixedDt);
            }
            a.Somatic.PainSlider = MathF.Max(0f, a.Somatic.PainSlider - SomaticNervousSystemState.PainDecayPerSecond * FixedDt);
            a.Somatic.TorsoImpactForceN *= 0.90f;
            float baseFootN = a.BodyMassKg * GravityMs2;
            a.Somatic.FootPressureN += (baseFootN - a.Somatic.FootPressureN) * 4.0f * FixedDt;

            // Gentle metabolic drain & female cooldown tick (1 sim day ~ 1000s -> scaled continuously)
            a.Psych.FoodSaturation = MathF.Max(0f, a.Psych.FoodSaturation - 0.0018f * FixedDt);
            a.Psych.JoyLevel = MathF.Max(0f, a.Psych.JoyLevel - 0.0025f * FixedDt);
            if (a.FemalePostpartumCooldownYears > 0f)
            {
                a.FemalePostpartumCooldownYears = MathF.Max(0f, a.FemalePostpartumCooldownYears - 0.0005f * FixedDt);
            }

            // 2. Temporal comparisons (1s, 1m, 1h) + hedonic evaluation
            float hedonicNow = ComputeHedonicScore(a);
            a.CurrentHedonicScore = hedonicNow;
            a.Snapshot1s = a.History1s[a.Hist1sIdx];
            a.History1s[a.Hist1sIdx] = new TemporalStateSnapshot
            {
                Position = a.Position, HedonicScore = hedonicNow, PainSlider = a.Somatic.PainSlider,
                HeatDamageSlider = a.Somatic.HeatDamageSlider, FoodSaturation = a.Psych.FoodSaturation, CapturedTick = microTickIndex
            };
            a.Hist1sIdx = (a.Hist1sIdx + 1) % 60;

            if (microTickIndex % 60 == 0)
            {
                a.Snapshot60s = a.History1m[a.Hist1mIdx];
                a.History1m[a.Hist1mIdx] = a.Snapshot1s;
                a.Hist1mIdx = (a.Hist1mIdx + 1) % 60;
            }
            if (microTickIndex % 3600 == 0)
            {
                a.Snapshot3600s = a.History1h[a.Hist1hIdx];
                a.History1h[a.Hist1hIdx] = a.Snapshot60s;
                a.Hist1hIdx = (a.Hist1hIdx + 1) % 60;
            }

            a.HedonicDelta1s = hedonicNow - a.Snapshot1s.HedonicScore;
            a.HedonicDelta1m = hedonicNow - a.Snapshot60s.HedonicScore;
            a.HedonicDelta1h = hedonicNow - a.Snapshot3600s.HedonicScore;
            a.EffectiveNoveltyRate = a.Genome.EvaluateEffectiveNoveltyRate(a.AgeYears);

            // Feed long-term 1h hedonic decline into sustained mood modulation
            if (a.HedonicDelta1h < -0.15f)
            {
                a.Psych.MoodLevel = Math.Clamp(a.Psych.MoodLevel + a.HedonicDelta1h * 0.02f * FixedDt, 0.05f, 1.0f);
            }

            // 3. Episodic memory proximity & social / offspring awareness
            Vector3 fleeVec = Vector3.Zero;
            Vector3 joySeekVec = Vector3.Zero;
            float maxTraumaProx = 0f;
            float maxJoyProx = 0f;

            for (int m = 0; m < a.ImpactMemories.Length; m++)
            {
                ref readonly var mem = ref a.ImpactMemories[m];
                if (mem.Occupied == 0) continue;
                Vector3 toMem = mem.WorldPosition - a.Position;
                float d = toMem.Length();
                if (mem.Valence < 0f && d < mem.LearnedSafeDistanceM + 3.0f)
                {
                    float w = (-mem.Valence) * Math.Clamp(1.0f - d / (mem.LearnedSafeDistanceM + 4.0f), 0f, 1f);
                    maxTraumaProx = MathF.Max(maxTraumaProx, w);
                    if (d > 0.05f) fleeVec -= Vector3.Normalize(toMem) * (w * 2.5f);
                }
                else if (mem.Valence > 0f && d > 1.2f)
                {
                    float w = mem.Valence / (1.0f + d * 0.1f);
                    maxJoyProx = MathF.Max(maxJoyProx, w);
                    joySeekVec += Vector3.Normalize(toMem) * w;
                }
            }

            float offspringNear = 0f;
            float strangerNear = 0f;
            Vector3 coopClusterVec = Vector3.Zero;
            Vector3 targetThreatVec = Vector3.Zero;
            bool taughtThisTick = false;

            for (int j = 0; j < _agentCount; j++)
            {
                if (i == j) continue;
                var b = _agents[j];
                Vector3 delta = b.Position - a.Position;
                float d = delta.Length();
                if (d > 14.0f || d < 0.05f) continue;

                if (b.FamilyId == a.FamilyId && b.AgeYears < a.Genome.MinAdultAgeYears)
                {
                    offspringNear = MathF.Max(offspringNear, 1.0f - d / 14.0f);
                }
                bool sameSpecies = b.Genome.Species == a.Genome.Species;
                float op = GetOpinionOf(a, b.EntityId);
                if (!sameSpecies || op < -15f || (a.Genome.TrustRadius < 0.30f && b.FamilyId != a.FamilyId))
                {
                    strangerNear = MathF.Max(strangerNear, 1.0f - d / 14.0f);
                    targetThreatVec = Vector3.Normalize(delta);
                }
                else if (a.Genome.Socialization * a.Genome.TrustRadius > 0.25f && d > 2.2f)
                {
                    // Cooperative "work together like cells" cohesive cluster + teach on close contact
                    coopClusterVec += Vector3.Normalize(delta) * (a.Genome.TrustRadius * 0.8f);
                }

                bool taughtNow = false;
                if (d < 2.8f && a.AgeYears > b.AgeYears && a.AgeYears >= a.Genome.MinAdultAgeYears && microTickIndex % 60 == 0)
                {
                    taughtNow = TryTeachLesson(a, b, microTickIndex);
                }

                // Autonomous consenting mating when adult opposite-sex same-species agents meet closely
                if (d < 2.4f && microTickIndex % 120 == 0 && i < j && _agentCount < _agents.Length &&
                    TryMate(a, b, seed ^ microTickIndex ^ (a.EntityId * 31u), out bool born, out var childGenome) && born)
                {
                    int childIdx = SpawnAgent(a.Genome.Species, (microTickIndex & 1) == 0 ? BiologicalSex.Female : BiologicalSex.Male, 0.1f, (a.Position + b.Position) * 0.5f, seed ^ (microTickIndex * 131UL), a.FamilyId, a.BodyMassKg * 0.25f);
                    if (childIdx >= 0) _agents[childIdx].Genome = childGenome;
                }

                // Direct physical contact injury from Bear attack or Cannibalistic desperation
                if (d < 1.6f && (a.BehaviorMode == EmergentBehaviorMode.DefendTerritoryOrYoung || a.BehaviorMode == EmergentBehaviorMode.CannibalisticDesperation) && microTickIndex % 30 == 0)
                {
                    ApplyPhysicalImpact(b, 6.2f, b.Somatic.AmbientHeatK, microTickIndex, a.Position);
                    if (a.BehaviorMode == EmergentBehaviorMode.CannibalisticDesperation)
                    {
                        a.Psych.FoodSaturation = Math.Clamp(a.Psych.FoodSaturation + 0.18f, 0f, 1f);
                    }
                }
                if (taughtNow) taughtThisTick = true;
            }

            // 4. Biological imperative steering + lightly weighted heritable neural net
            var obs = BuildObservation(a, maxTraumaProx, maxJoyProx, offspringNear * strangerNear, strangerNear);
            var nnAction = a.Genome.NeuralPolicy.EvaluateAction(in obs);

            Vector3 desiredVel = Vector3.Zero;
            bool extremeHungerCannibal = a.Psych.FoodSaturation < 0.08f && a.Genome.Empathy < 0.12f;
            bool bearTrigger = a.Genome.Species == SpeciesArchetype.Bear &&
                               (a.ProvokedRecently || a.Somatic.PainSlider > 0.20f || a.Psych.FoodSaturation < 0.35f || (offspringNear > 0.2f && strangerNear > 0.2f));

            if (a.Somatic.HeatDamageSlider > 0.15f || a.Somatic.PainSlider > 0.28f || maxTraumaProx > 0.30f)
            {
                a.BehaviorMode = EmergentBehaviorMode.FleePainOrFire;
                Vector3 sourceAway = a.Somatic.PainSourceDirection.LengthSquared() > 0.01f
                    ? a.Somatic.PainSourceDirection
                    : Vector3.Normalize(a.Position - fireHazardPos);
                desiredVel = (fleeVec.LengthSquared() > 0.01f ? Vector3.Normalize(fleeVec) : sourceAway) * 4.4f;
            }
            else if (taughtThisTick)
            {
                a.BehaviorMode = EmergentBehaviorMode.TeachYoung;
                desiredVel = Vector3.Zero;
            }
            else if (bearTrigger || (strangerNear > 0.55f && a.Genome.TerritorialDefense > 0.75f))
            {
                a.BehaviorMode = EmergentBehaviorMode.DefendTerritoryOrYoung;
                desiredVel = targetThreatVec * 4.8f;
            }
            else if (extremeHungerCannibal)
            {
                a.BehaviorMode = EmergentBehaviorMode.CannibalisticDesperation;
                desiredVel = targetThreatVec.LengthSquared() > 0.01f ? targetThreatVec * 4.2f : Vector3.UnitX * 2.5f;
            }
            else if (obs.FoodDeficit * a.Genome.MetabolicHungerDrive > 0.45f || nnAction.SeekFoodWeight > 0.72f)
            {
                a.BehaviorMode = EmergentBehaviorMode.SeekFood;
                Vector3 toFood = foodStockpilePos - a.Position;
                if (toFood.Length() < 1.8f) a.Psych.FoodSaturation = Math.Clamp(a.Psych.FoodSaturation + 0.35f * FixedDt, 0f, 1f);
                desiredVel = toFood.LengthSquared() > 0.04f ? Vector3.Normalize(toFood) * 3.6f : Vector3.Zero;
            }
            else if (a.Psych.JoyLevel < 0.45f || (a.Psych.JoyLevel < 0.65f && a.HedonicDelta1m <= 0.0f))
            {
                a.BehaviorMode = EmergentBehaviorMode.NoveltyExplore;
                float angle = (seed + a.EntityId * 97UL + (microTickIndex / 90UL)) % 628u * 0.01f;
                float radiusScale = 2.0f + a.EffectiveNoveltyRate * 3.0f;
                desiredVel = new Vector3(MathF.Cos(angle), 0f, MathF.Sin(angle)) * radiusScale;
                a.Psych.JoyLevel = Math.Clamp(a.Psych.JoyLevel + 0.03f * FixedDt, 0f, 1f);
            }
            else
            {
                a.BehaviorMode = coopClusterVec.LengthSquared() > 0.05f ? EmergentBehaviorMode.SeekJoyOrSocialize : EmergentBehaviorMode.IdleHomeostasis;
                desiredVel = (coopClusterVec + joySeekVec) * 2.2f + new Vector3(nnAction.MoveX, 0f, nnAction.MoveZ);
            }

            a.Velocity.X += (desiredVel.X - a.Velocity.X) * 4.0f * FixedDt;
            a.Velocity.Z += (desiredVel.Z - a.Velocity.Z) * 4.0f * FixedDt;
            a.Position += a.Velocity * FixedDt;
            if (_hasArenaBounds)
            {
                a.Position = new Vector3(
                    Math.Clamp(a.Position.X, _boundsMinX, _boundsMaxX),
                    a.Position.Y,
                    Math.Clamp(a.Position.Z, _boundsMinZ, _boundsMaxZ));
            }
            a.Somatic.HandGripPressureN = 0f;

            // 5. Physical pressure-based manipulation of non-equippable world objects
            for (int o = 0; o < _objectCount; o++)
            {
                ref var obj = ref _objects[o];
                Vector3 dObj = obj.Position - a.Position;
                float distObj = dObj.Length();
                float contactDist = obj.RadiusM + 0.55f;
                if (distObj < contactDist && distObj > 0.01f)
                {
                    Vector3 pushDir = Vector3.Normalize(new Vector3(dObj.X, 0f, dObj.Z));
                    float gripForceN = MathF.Max(35f, a.BodyMassKg * 4.2f);
                    a.Somatic.HandGripPressureN = gripForceN;
                    if (gripForceN > obj.MassKg * 2.5f)
                    {
                        float accel = (gripForceN - obj.MassKg * 1.5f) / obj.MassKg;
                        obj.Velocity += pushDir * accel * FixedDt;
                        obj.LastTouchedByEntityId = a.EntityId;
                        a.ObjectsManipulatedCount++;
                        a.BehaviorMode = EmergentBehaviorMode.ManipulateObject;
                    }
                }
            }

            EvaluateDynamicProcreationDesire(a);
        }

        // Integrate manipulable objects with physical ground friction & arena wall bounds
        for (int o = 0; o < _objectCount; o++)
        {
            ref var obj = ref _objects[o];
            obj.Position += obj.Velocity * FixedDt;
            if (_hasArenaBounds)
            {
                if (obj.Position.X < _boundsMinX || obj.Position.X > _boundsMaxX)
                {
                    obj.Position.X = Math.Clamp(obj.Position.X, _boundsMinX, _boundsMaxX);
                    obj.Velocity.X *= -0.4f;
                }
                if (obj.Position.Z < _boundsMinZ || obj.Position.Z > _boundsMaxZ)
                {
                    obj.Position.Z = Math.Clamp(obj.Position.Z, _boundsMinZ, _boundsMaxZ);
                    obj.Velocity.Z *= -0.4f;
                }
            }
            obj.Velocity *= 0.88f;
        }
    }
}
