using System;
using System.Numerics;
using System.Runtime.InteropServices;
using Chimera.Core.Common;
using Chimera.Core.Ecology.Anatomy;
using Chimera.Core.Ecology.FoodWeb;
using Chimera.Core.Genetics;

namespace Chimera.Core.Ecology;

/// <summary>
/// Unmanaged render telemetry for a single marine/abyssal creature published via DoubleBufferedSnapshot (0-byte GC).
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public readonly record struct MarineCreatureRenderState(
    uint EntityId,
    CreatureSpeciesId SpeciesId,
    Vector3 Position,
    float HeadingRad,
    float PitchRad,
    float SwimPhaseRad,
    float Scale,
    float BioluminescenceIntensity,
    float DepthMeters,
    byte TrophicLevel);

[StructLayout(LayoutKind.Sequential, Pack = 4)]
internal struct MarineCreatureInstance
{
    public uint EntityId;
    public CreatureSpeciesId SpeciesId;
    public Vector3 Position;
    public Vector3 AnchorCenter;
    public float PatrolRadiusMeters;
    public float TargetDepthMeters;
    public float HeadingRad;
    public float PitchRad;
    public float SwimPhaseRad;
    public float BaseSpeedMs;
    public float BaseFreqHz;
    public float BiolumBase;
    public float BaseMassKg;
    public CreatureEcologyVitality Vitality;
    public CreatureSomaticState Somatic;
    public byte TrophicLevel;
    public byte IsBenthic;
}

/// <summary>
/// Pure C# 60Hz Deterministic Marine &amp; Abyssal Ecology Engine.
/// Simulates depth-stratified pods across all 4 marine archetypes from BasicCreatureRigCatalog
/// (Epipelagic ReefMantaRay, Bathypelagic AbyssalAngler, AbyssalLeviathan, Benthic ArmoredTrenchCrab)
/// with Kleiber's Law stride/swim frequency scaling (f ~ s^-0.5) and 0-byte steady-state GC.
/// </summary>
public sealed class MarineEcologyEngine
{
    public const float FixedDt = SimulationConstants.FixedMicroDeltaTime;

    private readonly MarineCreatureInstance[] _creatures;
    private int _count;
    private float _pendingConsumedDeltaKg;

    public int CreatureCount => _count;
    public float TotalConsumedBiomassKg { get; private set; }

    public MarineEcologyEngine(int capacity = 64)
    {
        _creatures = new MarineCreatureInstance[Math.Max(8, capacity)];
    }

    public void Clear()
    {
        _count = 0;
        TotalConsumedBiomassKg = 0.0f;
        _pendingConsumedDeltaKg = 0.0f;
    }

    public bool TryGetSomaticState(int index, out CreatureSomaticState somatic)
    {
        if ((uint)index >= (uint)_count)
        {
            somatic = default;
            return false;
        }
        somatic = _creatures[index].Somatic;
        return true;
    }

    public bool ApplyGenome(int index, in MultiSpeciesGenome genome)
    {
        if ((uint)index >= (uint)_count) return false;
        _creatures[index].Somatic.ApplyGenome(in genome);
        _creatures[index].Vitality.BodyScale = _creatures[index].Somatic.SizeScale;
        _creatures[index].Vitality.MetabolicRate = _creatures[index].Somatic.MetabolismScale;
        return true;
    }

    public float DrainConsumedBiomassDeltaKg()
    {
        float d = _pendingConsumedDeltaKg;
        _pendingConsumedDeltaKg = 0.0f;
        return d;
    }

    public int SpawnCreature(
        CreatureSpeciesId speciesId,
        Vector3 anchorCenter,
        float targetDepthMeters,
        float patrolRadiusMeters,
        float initialHeadingRad,
        float seaLevelY)
    {
        if (_count >= _creatures.Length) return -1;

        var rec = CreatureSpeciesCatalog.GetRecord(speciesId);
        float spawnY = seaLevelY - MathF.Max(1.0f, targetDepthMeters);
        Vector3 pos = new(
            anchorCenter.X + MathF.Cos(initialHeadingRad) * patrolRadiusMeters * 0.5f,
            spawnY,
            anchorCenter.Z + MathF.Sin(initialHeadingRad) * patrolRadiusMeters * 0.5f);

        float speed;
        float freq;
        float biolum;
        byte benthic = 0;
        switch (speciesId)
        {
            case CreatureSpeciesId.ReefMantaRay:
                speed = 4.2f;
                freq = 0.85f;
                biolum = 0.25f;
                break;
            case CreatureSpeciesId.AbyssalAngler:
                speed = 2.4f;
                freq = 1.35f;
                biolum = 3.2f;
                break;
            case CreatureSpeciesId.AbyssalLeviathan:
                speed = 5.8f;
                freq = 0.42f;
                biolum = 1.9f;
                break;
            case CreatureSpeciesId.ArmoredTrenchCrab:
            default:
                speed = 1.6f;
                freq = 1.80f;
                biolum = 0.85f;
                benthic = 1;
                break;
        }

        int idx = _count++;
        bool isNocturnal = speciesId == CreatureSpeciesId.AbyssalAngler ||
                           speciesId == CreatureSpeciesId.AbyssalLeviathan ||
                           speciesId == CreatureSpeciesId.ArmoredTrenchCrab;
        bool isCarnivore = speciesId == CreatureSpeciesId.AbyssalAngler ||
                           speciesId == CreatureSpeciesId.AbyssalLeviathan;
        var trophicEnum = (FoodWeb.TrophicLevel)Math.Clamp((int)rec.TrophicLevel, 0, 4);
        uint seed = (uint)(7000 + idx) ^ ((uint)speciesId * 0x9E3779B9u);

        _creatures[idx] = new MarineCreatureInstance
        {
            EntityId = (uint)(7000 + idx),
            SpeciesId = speciesId,
            Position = pos,
            AnchorCenter = anchorCenter,
            PatrolRadiusMeters = MathF.Max(4.0f, patrolRadiusMeters),
            TargetDepthMeters = MathF.Max(1.0f, targetDepthMeters),
            HeadingRad = initialHeadingRad,
            PitchRad = 0f,
            SwimPhaseRad = initialHeadingRad * 1.7f,
            BaseSpeedMs = speed,
            BaseFreqHz = freq,
            BiolumBase = biolum,
            BaseMassKg = rec.BaseMassKg,
            Vitality = CreatureEcologyVitality.Create(seed, trophicEnum, isNocturnal),
            Somatic = CreatureSomaticState.Create(seed, isNocturnal, isCarnivore),
            TrophicLevel = rec.TrophicLevel,
            IsBenthic = benthic
        };
        return idx;
    }

    /// <summary>
    /// Deterministically populates all 4 ocean depth strata around an open-water ocean coordinate.
    /// </summary>
    public void SpawnDefaultMarineEcosystem(Vector3 oceanOrigin, float seaLevelY, ulong seed)
    {
        Clear();
        uint rng = (uint)(seed ^ 0x9E3779B9UL);
        if (rng == 0) rng = 0xCAFEBABE;
        float NextAngle()
        {
            rng ^= rng << 13;
            rng ^= rng >> 17;
            rng ^= rng << 5;
            return ((rng & 0xFFFF) / 65535.0f) * MathF.PI * 2.0f;
        }

        // Epipelagic pod: 4 Reef Manta Rays (6m - 22m depth)
        for (int i = 0; i < 4; i++)
        {
            SpawnCreature(CreatureSpeciesId.ReefMantaRay, oceanOrigin, 6.0f + i * 4.5f, 28.0f + i * 4.0f, NextAngle(), seaLevelY);
        }

        // Bathypelagic predators: 4 Bioluminescent Abyssal Anglers (48m - 92m depth)
        for (int i = 0; i < 4; i++)
        {
            SpawnCreature(CreatureSpeciesId.AbyssalAngler, oceanOrigin + new Vector3((i - 1.5f) * 18f, 0f, (i % 2 - 0.5f) * 20f), 48.0f + i * 14.0f, 18.0f, NextAngle(), seaLevelY);
        }

        // Abyssal Trench Titan: 2 Colossal Abyssal Leviathans (95m - 155m depth)
        SpawnCreature(CreatureSpeciesId.AbyssalLeviathan, oceanOrigin, 95.0f, 52.0f, NextAngle(), seaLevelY);
        SpawnCreature(CreatureSpeciesId.AbyssalLeviathan, oceanOrigin + new Vector3(36f, 0f, -24f), 145.0f, 64.0f, NextAngle(), seaLevelY);

        // Benthic Trench Crabs: 4 seafloor scavengers (24m - 110m depth)
        for (int i = 0; i < 4; i++)
        {
            SpawnCreature(CreatureSpeciesId.ArmoredTrenchCrab, oceanOrigin + new Vector3((i - 1.5f) * 14f, 0f, 12f), 26.0f + i * 24.0f, 10.0f, NextAngle(), seaLevelY);
        }
    }

    /// <summary>
    /// Steps 60Hz deterministic marine swimming/scuttling and Kleiber stride scaling (backward-compatible overload). Zero heap allocations.
    /// </summary>
    public void StepMicroTick(
        ulong microTickIndex,
        float seaLevelY,
        float allometricScaleSlider = 1.0f,
        float bioluminescenceSlider = 1.5f)
    {
        StepMicroTick(microTickIndex, seaLevelY, allometricScaleSlider, bioluminescenceSlider, daylight01: 1.0f, foodWeb: null);
    }

    /// <summary>
    /// Steps 60Hz deterministic marine swimming/scuttling, depth-attenuated circadian cycles,
    /// somatic homeostasis, and real trophic biomass consumption. Zero heap allocations.
    /// </summary>
    public void StepMicroTick(
        ulong microTickIndex,
        float seaLevelY,
        float allometricScaleSlider,
        float bioluminescenceSlider,
        float daylight01,
        FoodWebEcosystem? foodWeb = null)
    {
        float s = Math.Clamp(allometricScaleSlider, 0.1f, 25.0f);
        float bioMult = Math.Clamp(bioluminescenceSlider, 0.0f, 5.0f);
        // Kleiber stride/tail frequency scaling: larger creatures beat slower (s^-0.5)
        float freqScale = 1.0f / MathF.Sqrt(s);
        float timeSec = microTickIndex * FixedDt;
        float surfaceDaylight = Math.Clamp(daylight01, 0.0f, 1.0f);

        for (int i = 0; i < _count; i++)
        {
            ref var c = ref _creatures[i];

            // Photopelagic attenuation: surface rays feel daylight directly; abyssal strata remain dim
            float depthAtten = MathF.Exp(-c.TargetDepthMeters / 45.0f);
            float localDaylight = surfaceDaylight * depthAtten;

            bool isExerting = c.Somatic.BehaviorMode == CreatureBehaviorMode.Hunting ||
                              c.Somatic.BehaviorMode == CreatureBehaviorMode.Fleeing;
            c.Somatic.StepSomatic(microTickIndex, FixedDt, localDaylight, isExerting, hasTarget: c.Somatic.Hunger01 > 0.45f);
            c.Vitality.Step(FixedDt, localDaylight, isExerting);

            // Real foraging/predation biomass consumption on 1Hz staggered cadence (0-byte GC)
            if ((c.Somatic.BehaviorMode == CreatureBehaviorMode.Foraging || c.Somatic.BehaviorMode == CreatureBehaviorMode.Hunting) &&
                c.Somatic.Hunger01 > 0.30f &&
                (microTickIndex % 60UL) == (ulong)(i % 60))
            {
                var preyTier = c.Somatic.IsCarnivore != 0
                    ? FoodWeb.TrophicLevel.PrimaryConsumer
                    : FoodWeb.TrophicLevel.PrimaryProducer;
                float biteKg = MathF.Max(0.2f, c.BaseMassKg * 0.04f * c.Somatic.SizeScale);
                float consumed = 0.0f;
                if (foodWeb != null)
                {
                    consumed = c.Somatic.ConsumePreyBiomass(biteKg, c.BaseMassKg * c.Somatic.SizeScale, foodWeb, null, null, preyTier, microTickIndex);
                }
                else
                {
                    // Ambient benthic detritus / plankton availability scaled by patrol radius (0 when radius exhausted)
                    float ambientPreyKg = c.Somatic.IsCarnivore != 0
                        ? FindNearbyPreyPoolKg(i, c.Position)
                        : MathF.Max(0.15f, c.PatrolRadiusMeters * 0.03f);
                    float actualTake = MathF.Min(biteKg, ambientPreyKg);
                    if (actualTake > 0.0f)
                    {
                        consumed = c.Somatic.ConsumePreyBiomass(actualTake, c.BaseMassKg * c.Somatic.SizeScale, null, null, null, preyTier, microTickIndex);
                    }
                }

                if (consumed > 0.0f)
                {
                    TotalConsumedBiomassKg += consumed;
                    _pendingConsumedDeltaKg += consumed;
                    c.Vitality.ConsumeMeal(Math.Clamp(consumed / MathF.Max(1.0f, c.BaseMassKg * 0.20f), 0.05f, 1.0f), microTickIndex);
                }
            }

            c.Vitality.Hunger01 = c.Somatic.Hunger01;
            c.Vitality.Stamina01 = c.Somatic.Stamina01;
            c.Vitality.RestEnergy01 = 1.0f - c.Somatic.Fatigue01;
            c.Vitality.Fear01 = c.Somatic.Fear01;

            float circadianSpeedMul = c.Somatic.BehaviorMode == CreatureBehaviorMode.Resting
                ? 0.25f
                : (0.65f + 0.45f * c.Somatic.CircadianActivity01);
            float effectiveSpeedScale = c.Somatic.SpeedScale * circadianSpeedMul;

            float omega = 2.0f * MathF.PI * c.BaseFreqHz * freqScale * effectiveSpeedScale;
            c.SwimPhaseRad = (c.SwimPhaseRad + omega * FixedDt) % (MathF.PI * 2.0f);

            float angularRate = ((c.BaseSpeedMs * effectiveSpeedScale) / c.PatrolRadiusMeters) * (c.IsBenthic == 1 ? 0.55f : 1.0f);
            c.HeadingRad = (c.HeadingRad + angularRate * FixedDt) % (MathF.PI * 2.0f);

            float targetX = c.AnchorCenter.X + MathF.Cos(c.HeadingRad) * c.PatrolRadiusMeters;
            float targetZ = c.AnchorCenter.Z + MathF.Sin(c.HeadingRad) * c.PatrolRadiusMeters;
            float bob = c.IsBenthic == 1 ? 0.0f : MathF.Sin(timeSec * 0.9f + i) * 1.4f;
            float targetY = (seaLevelY - c.TargetDepthMeters) + bob;

            float prevY = c.Position.Y;
            c.Position = new Vector3(
                c.Position.X + (targetX - c.Position.X) * 0.06f,
                c.Position.Y + (targetY - c.Position.Y) * 0.04f,
                c.Position.Z + (targetZ - c.Position.Z) * 0.06f);

            float vy = (c.Position.Y - prevY) / FixedDt;
            c.PitchRad = Math.Clamp(vy / MathF.Max(1.0f, c.BaseSpeedMs) * 0.45f, -0.55f, 0.55f);
        }
    }

    private float FindNearbyPreyPoolKg(int predatorIdx, Vector3 pos)
    {
        byte predTrophic = _creatures[predatorIdx].TrophicLevel;
        float available = 0.0f;
        for (int j = 0; j < _count; j++)
        {
            if (j == predatorIdx) continue;
            if (_creatures[j].TrophicLevel < predTrophic &&
                Vector3.DistanceSquared(pos, _creatures[j].Position) <= 1800.0f)
            {
                available += _creatures[j].BaseMassKg * 0.10f;
            }
        }
        return available;
    }

    /// <summary>
    /// Projects live marine creature states into a pre-allocated double-buffered span (0-byte GC).
    /// </summary>
    public void ProjectRenderStates(
        Span<MarineCreatureRenderState> output,
        float seaLevelY,
        float allometricScaleSlider,
        float bioluminescenceSlider,
        out int written)
    {
        float s = Math.Clamp(allometricScaleSlider, 0.1f, 25.0f);
        float bioMult = Math.Clamp(bioluminescenceSlider, 0.0f, 5.0f);
        int n = Math.Min(_count, output.Length);
        for (int i = 0; i < n; i++)
        {
            ref readonly var c = ref _creatures[i];
            float depth = MathF.Max(0.0f, seaLevelY - c.Position.Y);
            float pulse = 0.78f + 0.22f * MathF.Sin(c.SwimPhaseRad);
            output[i] = new MarineCreatureRenderState(
                EntityId: c.EntityId,
                SpeciesId: c.SpeciesId,
                Position: c.Position,
                HeadingRad: c.HeadingRad + MathF.PI * 0.5f,
                PitchRad: c.PitchRad,
                SwimPhaseRad: c.SwimPhaseRad,
                Scale: s,
                BioluminescenceIntensity: c.BiolumBase * bioMult * pulse,
                DepthMeters: depth,
                TrophicLevel: c.TrophicLevel);
        }
        written = n;
    }
}
