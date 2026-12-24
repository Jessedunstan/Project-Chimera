using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Chimera.Core.Common;

namespace Chimera.Core.HollowEarthRadial;

/// <summary>
/// Interface for zero-allocation queries of the Hollow Earth interior floor elevation.
/// </summary>
public interface IHollowEarthFloorSampler
{
    float SampleFloorElevation(float worldX, float worldZ);
}

/// <summary>
/// Lifecycle stage of the central Primordial Dragon "False Sun" egg (REQ-PRT-08).
/// Hatching consumes the planet in a planetary mana cataclysm.
/// </summary>
public enum PrimordialDragonEggStage : byte
{
    DormantCore = 0,
    Stirring = 1,
    Fissuring = 2,
    HatchingImminent = 3,
    PlanetaryConsumption = 4
}

/// <summary>
/// Ecological specialization driven by the Primordial Dragon False Sun's planetary mana (REQ-PRT-08).
/// </summary>
public enum HollowEarthEcologyRole : byte
{
    None = 0,
    ManaGrazer = 1,
    Predator = 2
}

/// <summary>
/// Unmanaged configuration for the Primordial Dragon "False Sun" egg and rapid-evolution ecology.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public readonly struct PrimordialDragonConfig : IEquatable<PrimordialDragonConfig>
{
    public readonly ulong Seed;
    public readonly Vector3 FalseSunCenter;
    public readonly float ShellRadiusMeters;
    public readonly float BasePlanetaryManaOutput;
    public readonly float BaseMetamorphosisRatePerSec;
    public readonly float EvolutionAccelerationFactor;
    public readonly float BasinRadiusMeters;

    public static PrimordialDragonConfig Default => new(
        seed: HollowEarthSeedMirror.CanonicalTestSeed,
        falseSunCenter: new Vector3(0.0f, 72.0f, 0.0f),
        shellRadiusMeters: 7.5f,
        basePlanetaryManaOutput: 120.0f,
        baseMetamorphosisRatePerSec: 0.00045f,
        evolutionAccelerationFactor: 3.5f,
        basinRadiusMeters: 42.0f);

    public PrimordialDragonConfig(
        ulong seed = HollowEarthSeedMirror.CanonicalTestSeed,
        Vector3 falseSunCenter = default,
        float shellRadiusMeters = 7.5f,
        float basePlanetaryManaOutput = 120.0f,
        float baseMetamorphosisRatePerSec = 0.00045f,
        float evolutionAccelerationFactor = 3.5f,
        float basinRadiusMeters = 42.0f)
    {
        Seed = seed;
        FalseSunCenter = falseSunCenter == default ? new Vector3(0.0f, 72.0f, 0.0f) : falseSunCenter;
        ShellRadiusMeters = MathF.Max(2.0f, shellRadiusMeters);
        BasePlanetaryManaOutput = MathF.Max(1.0f, basePlanetaryManaOutput);
        BaseMetamorphosisRatePerSec = Math.Clamp(baseMetamorphosisRatePerSec, 0.0f, 0.1f);
        EvolutionAccelerationFactor = Math.Clamp(evolutionAccelerationFactor, 0.1f, 20.0f);
        BasinRadiusMeters = MathF.Max(12.0f, basinRadiusMeters);
    }

    public bool Equals(PrimordialDragonConfig other) =>
        Seed == other.Seed &&
        FalseSunCenter.Equals(other.FalseSunCenter) &&
        ShellRadiusMeters.Equals(other.ShellRadiusMeters) &&
        BasePlanetaryManaOutput.Equals(other.BasePlanetaryManaOutput) &&
        BaseMetamorphosisRatePerSec.Equals(other.BaseMetamorphosisRatePerSec) &&
        EvolutionAccelerationFactor.Equals(other.EvolutionAccelerationFactor) &&
        BasinRadiusMeters.Equals(other.BasinRadiusMeters);

    public override bool Equals(object? obj) => obj is PrimordialDragonConfig other && Equals(other);
    public override int GetHashCode() => HashCode.Combine(Seed, FalseSunCenter, ShellRadiusMeters, BasePlanetaryManaOutput);
}

/// <summary>
/// Unmanaged live state of the curled-up Primordial Dragon "False Sun" egg floating at the Hollow Earth center.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct PrimordialDragonEggState
{
    public Vector3 CenterPosition;
    public float ShellRadiusMeters;
    public float MetamorphosisProgress01;
    public float ShellFracture01;
    public float SolarPulse01;
    public float PlanetaryManaOutput;
    public float EvolutionRateMultiplier;
    public float CoreTemperatureKelvin;
    public float PlanetaryConsumptionRisk01;
    public double TotalManaEmitted;
    public ulong MicroTickIndex;
    public uint SuppressionTicksRemaining;
    public PrimordialDragonEggStage Stage;
    public byte IsConsumingPlanet;
}

/// <summary>
/// Unmanaged autonomous Hollow Earth organism (either <see cref="HollowEarthEcologyRole.ManaGrazer"/>
/// or <see cref="HollowEarthEcologyRole.Predator"/>) evolving under the False Sun's mana radiation.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct HollowEarthEcologyEntity
{
    public int Id;
    public HollowEarthEcologyRole Role;
    public byte Alive;
    public byte IsGrazing;
    public byte IsHunting;
    public Vector3 Position;
    public Vector3 Velocity;
    public float Health;
    public float MaxHealth;
    public float MassKg;
    public float ManaStored;
    public float MutationScore01;
    public float SpeedMultiplier;
    public float ScaleMultiplier;
    public float Aggression01;
    public float ManaAffinity;
    public float LastSunDot;
    public Vector3 TargetPosition;
    public int TargetEntityId;
    public int EvolutionGeneration;
    public uint CooldownTicks;
}

/// <summary>
/// Unmanaged deterministic snapshot of <see cref="PrimordialDragonAndEcologyEngine"/>.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct PrimordialDragonAndEcologySnapshot
{
    public ulong MicroTickIndex;
    public ulong StateHash;
    public PrimordialDragonEggState FalseSunEgg;
    public int TotalEntityCount;
    public int AliveGrazerCount;
    public int AlivePredatorCount;
    public int TotalEvolutions;
    public int TotalPredations;
    public double TotalManaGrazed;
    public float MeanEvolutionGeneration;
}

/// <summary>
/// Pure-C# 60Hz deterministic simulation for <c>REQ-PRT-08</c>:
/// <list type="bullet">
/// <item>The central Primordial Dragon "False Sun" egg nearing metamorphosis (hatching consumes the planet),</item>
/// <item>Planetary mana emission &amp; rapid evolutionary acceleration,</item>
/// <item>Split Hollow Earth ecology of <see cref="HollowEarthEcologyRole.ManaGrazer"/>s and <see cref="HollowEarthEcologyRole.Predator"/>s.</item>
/// </list>
/// Zero Godot references, zero <c>System.Random</c>, and 0-byte steady-state GC allocation.
/// </summary>
public sealed class PrimordialDragonAndEcologyEngine
{
    public const int MaxEcologyEntities = 48;
    public const float Dt = SimulationConstants.FixedMicroDeltaTime;

    private const float GrazerBaseSpeed = 3.1f;
    private const float PredatorBaseSpeed = 4.25f;
    private const float PredatorStrikeRange = 1.85f;
    private const float GrazerFleeRadius = 11.0f;
    private const float GrazerArriveDistSq = 1.2f;
    private const float GrazerMinFloraThreshold = 0.2f;
    private const uint GrazerDwellTicks = 120U;
    private const float GrazerEvolutionManaThreshold = 35.0f;
    private const float PredatorEvolutionManaThreshold = 45.0f;

    private PrimordialDragonConfig _config;
    private DragonSunLighting _sunLighting;
    private PrimordialDragonEggState _egg;
    private readonly HollowEarthEcologyEntity[] _entities = new HollowEarthEcologyEntity[MaxEcologyEntities];

    private int _entityCount;
    private int _totalEvolutions;
    private int _totalPredations;
    private double _totalManaGrazed;
    private ulong _stateHash;
    private ulong _rngState;

    public PrimordialDragonConfig Config => _config;
    public ref readonly PrimordialDragonEggState FalseSunEgg => ref _egg;
    public int EntityCount => _entityCount;
    public int TotalEvolutions => _totalEvolutions;
    public int TotalPredations => _totalPredations;
    public double TotalManaGrazed => _totalManaGrazed;
    public ulong StateHash => _stateHash;

    public ReadOnlySpan<HollowEarthEcologyEntity> Entities => _entities.AsSpan(0, _entityCount);

    public PrimordialDragonAndEcologyEngine()
        : this(PrimordialDragonConfig.Default)
    {
    }

    public PrimordialDragonAndEcologyEngine(in PrimordialDragonConfig config)
    {
        _config = config;
        _sunLighting = new DragonSunLighting(
            seed: config.Seed,
            sphereCenter: config.FalseSunCenter,
            referenceRadius: MathF.Max(16.0f, config.FalseSunCenter.Y));
        Reset(in config);
    }

    /// <summary>
    /// Resets the Primordial Dragon False Sun egg and deterministically populates the Hollow Earth ecology.
    /// </summary>
    public void Reset(in PrimordialDragonConfig config, float initialMetamorphosis01 = 0.28f)
    {
        _config = config;
        _sunLighting = new DragonSunLighting(
            seed: config.Seed,
            sphereCenter: config.FalseSunCenter,
            referenceRadius: MathF.Max(16.0f, config.FalseSunCenter.Y));

        _rngState = HollowEarthSeedMirror.DeriveSubSeed(config.Seed, "primordial_dragon_eco"u8);
        _entityCount = 0;
        _totalEvolutions = 0;
        _totalPredations = 0;
        _totalManaGrazed = 0.0;
        Array.Clear(_entities, 0, _entities.Length);

        float clampedMeta = Math.Clamp(initialMetamorphosis01, 0.0f, 0.99f);
        _egg = new PrimordialDragonEggState
        {
            CenterPosition = config.FalseSunCenter,
            ShellRadiusMeters = config.ShellRadiusMeters,
            MetamorphosisProgress01 = clampedMeta,
            ShellFracture01 = EvaluateFracture(clampedMeta),
            SolarPulse01 = _sunLighting.EvaluateSolarPulse01(0UL),
            PlanetaryManaOutput = config.BasePlanetaryManaOutput * (1.0f + clampedMeta),
            EvolutionRateMultiplier = 1.0f + (config.EvolutionAccelerationFactor * clampedMeta),
            CoreTemperatureKelvin = 3800.0f + (2600.0f * clampedMeta),
            PlanetaryConsumptionRisk01 = EvaluateConsumptionRisk(clampedMeta),
            TotalManaEmitted = 0.0,
            MicroTickIndex = 0UL,
            SuppressionTicksRemaining = 0U,
            Stage = ClassifyEggStage(clampedMeta),
            IsConsumingPlanet = 0
        };

        SpawnDefaultEcology();
        _stateHash = ComputeStateHash(0UL);
    }

    /// <summary>
    /// Convenience reset keeping current geometric configuration under a new seed.
    /// </summary>
    public void Reset(ulong seed, Vector3 falseSunCenter, float initialMetamorphosis01 = 0.28f)
    {
        var cfg = new PrimordialDragonConfig(
            seed: seed,
            falseSunCenter: falseSunCenter,
            shellRadiusMeters: _config.ShellRadiusMeters,
            basePlanetaryManaOutput: _config.BasePlanetaryManaOutput,
            baseMetamorphosisRatePerSec: _config.BaseMetamorphosisRatePerSec,
            evolutionAccelerationFactor: _config.EvolutionAccelerationFactor,
            basinRadiusMeters: _config.BasinRadiusMeters);
        Reset(in cfg, initialMetamorphosis01);
    }

    /// <summary>
    /// Evaluates continuous False Sun mana-flora density at horizontal coordinates (<paramref name="worldX"/>, <paramref name="worldZ"/>).
    /// Zero allocations.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public float EvaluateManaFloraDensity(float worldX, float worldZ, float floorY, ulong microTickIndex)
    {
        Vector3 surfPos = new(worldX, floorY, worldZ);
        DragonSunSample sun = _sunLighting.EvaluateSurface(surfPos, Vector3.UnitY, microTickIndex);
        float radialWave = 0.5f + 0.5f * MathF.Sin((worldX * 0.17f) + (worldZ * 0.13f));
        float manaScale = MathF.Max(0.2f, _egg.PlanetaryManaOutput / MathF.Max(1.0f, _config.BasePlanetaryManaOutput));
        return MathF.Max(0.0f, sun.Irradiance * (0.45f + 0.55f * radialWave) * manaScale);
    }

    /// <summary>
    /// Applies stabilizing cooling/seal energy to delay the Primordial Dragon egg's hatching.
    /// </summary>
    public void SuppressMetamorphosis(float sealStrength01, uint durationTicks = 360U)
    {
        float reduction = Math.Clamp(sealStrength01, 0.0f, 0.35f);
        _egg.MetamorphosisProgress01 = Math.Clamp(_egg.MetamorphosisProgress01 - reduction, 0.02f, 0.995f);
        _egg.IsConsumingPlanet = 0;
        _egg.SuppressionTicksRemaining = Math.Max(_egg.SuppressionTicksRemaining, durationTicks);
        RefreshDerivedEggMetrics(_egg.MicroTickIndex);
    }

    /// <summary>
    /// Advances or rewinds metamorphosis directly for deterministic scenarios and commands.
    /// </summary>
    public void AdjustMetamorphosis(float delta01)
    {
        _egg.MetamorphosisProgress01 = Math.Clamp(_egg.MetamorphosisProgress01 + delta01, 0.0f, 1.0f);
        RefreshDerivedEggMetrics(_egg.MicroTickIndex);
    }

    /// <summary>
    /// Spawns a <see cref="HollowEarthEcologyEntity"/> into the pre-allocated ecological pool.
    /// </summary>
    public int SpawnEcologyEntity(HollowEarthEcologyRole role, Vector3 position, ulong lineageSeed = 0UL)
    {
        if (role == HollowEarthEcologyRole.None || _entityCount >= _entities.Length)
        {
            return -1;
        }

        int idx = _entityCount++;
        ulong s = HollowEarthSeedMirror.SplitMix64((lineageSeed != 0UL ? lineageSeed : _config.Seed) ^ (ulong)(idx + 1) * 0x9E3779B97F4A7C15UL);
        float speedVar = 0.92f + ((s & 0xFFUL) / 255.0f) * 0.16f;
        float scaleVar = 0.90f + (((s >> 8) & 0xFFUL) / 255.0f) * 0.22f;

        bool isPredator = role == HollowEarthEcologyRole.Predator;
        float maxHp = isPredator ? 135.0f : 85.0f;
        float mass = isPredator ? 110.0f : 62.0f;

        _entities[idx] = new HollowEarthEcologyEntity
        {
            Id = idx + 1,
            Role = role,
            Alive = 1,
            IsGrazing = 0,
            IsHunting = 0,
            Position = position,
            Velocity = Vector3.Zero,
            Health = maxHp,
            MaxHealth = maxHp,
            MassKg = mass,
            ManaStored = isPredator ? 10.0f : 14.0f,
            MutationScore01 = 0.0f,
            SpeedMultiplier = speedVar,
            ScaleMultiplier = scaleVar,
            Aggression01 = isPredator ? 0.78f : 0.10f,
            ManaAffinity = isPredator ? 0.55f : 0.95f,
            LastSunDot = 1.0f,
            TargetPosition = position,
            TargetEntityId = -1,
            EvolutionGeneration = 1,
            CooldownTicks = 0U
        };

        return idx;
    }

    /// <summary>
    /// Applies a kinetic strike to an ecological entity, returning remaining health.
    /// </summary>
    public bool TryStrikeEntity(int entityIndex, float damage, Vector3 impulse, out float remainingHealth)
    {
        if ((uint)entityIndex >= (uint)_entityCount || _entities[entityIndex].Alive == 0)
        {
            remainingHealth = 0.0f;
            return false;
        }

        ref HollowEarthEcologyEntity entity = ref _entities[entityIndex];
        float validDmg = MathF.Max(0.0f, float.IsFinite(damage) ? damage : 0.0f);
        entity.Health = MathF.Max(0.0f, entity.Health - validDmg);
        entity.Velocity += impulse / MathF.Max(10.0f, entity.MassKg);

        if (entity.Health <= 0.0f)
        {
            entity.Alive = 0;
            entity.IsGrazing = 0;
            entity.IsHunting = 0;
        }

        remainingHealth = entity.Health;
        return true;
    }

    /// <summary>
    /// Advances the Primordial Dragon "False Sun" egg and all Mana-Grazers / Predators by one fixed 60Hz tick.
    /// Allocates 0 bytes.
    /// </summary>
    public void StepMicroTick(ulong microTickIndex, IHollowEarthFloorSampler? floorSampler = null)
    {
        StepFalseSunEgg(microTickIndex);
        StepEcology(microTickIndex, floorSampler);
        _stateHash = ComputeStateHash(microTickIndex);
    }

    /// <summary>
    /// Copies active ecological entities into a caller-owned buffer with zero heap allocations.
    /// </summary>
    public int CopyEntities(Span<HollowEarthEcologyEntity> destination)
    {
        int count = Math.Min(_entityCount, destination.Length);
        _entities.AsSpan(0, count).CopyTo(destination);
        return count;
    }

    /// <summary>
    /// Copies a full unmanaged telemetry snapshot into <paramref name="destination"/> with zero heap allocations.
    /// </summary>
    public void CopySnapshotTo(ref PrimordialDragonAndEcologySnapshot destination)
    {
        int grazers = 0;
        int predators = 0;
        int genSum = 0;
        int aliveTotal = 0;

        for (int i = 0; i < _entityCount; i++)
        {
            ref readonly HollowEarthEcologyEntity e = ref _entities[i];
            if (e.Alive == 0) continue;
            aliveTotal++;
            genSum += e.EvolutionGeneration;
            if (e.Role == HollowEarthEcologyRole.ManaGrazer) grazers++;
            else if (e.Role == HollowEarthEcologyRole.Predator) predators++;
        }

        destination.MicroTickIndex = _egg.MicroTickIndex;
        destination.StateHash = _stateHash;
        destination.FalseSunEgg = _egg;
        destination.TotalEntityCount = _entityCount;
        destination.AliveGrazerCount = grazers;
        destination.AlivePredatorCount = predators;
        destination.TotalEvolutions = _totalEvolutions;
        destination.TotalPredations = _totalPredations;
        destination.TotalManaGrazed = _totalManaGrazed;
        destination.MeanEvolutionGeneration = aliveTotal > 0 ? (float)genSum / aliveTotal : 1.0f;
    }

    private void SpawnDefaultEcology()
    {
        const int initialGrazers = 10;
        const int initialPredators = 4;
        float radius = _config.BasinRadiusMeters * 0.55f;

        for (int i = 0; i < initialGrazers; i++)
        {
            float angle = (MathF.Tau * i / initialGrazers) + 0.17f;
            float r = radius * (0.45f + 0.45f * NextUnitFloat());
            Vector3 pos = new(MathF.Cos(angle) * r, 15.0f, MathF.Sin(angle) * r);
            SpawnEcologyEntity(HollowEarthEcologyRole.ManaGrazer, pos, _rngState);
        }

        for (int i = 0; i < initialPredators; i++)
        {
            float angle = (MathF.Tau * i / initialPredators) + 0.72f;
            float r = radius * (0.65f + 0.30f * NextUnitFloat());
            Vector3 pos = new(MathF.Cos(angle) * r, 15.0f, MathF.Sin(angle) * r);
            SpawnEcologyEntity(HollowEarthEcologyRole.Predator, pos, _rngState);
        }
    }

    private void StepFalseSunEgg(ulong microTickIndex)
    {
        _egg.MicroTickIndex = microTickIndex;
        _egg.SolarPulse01 = _sunLighting.EvaluateSolarPulse01(microTickIndex);

        if (_egg.SuppressionTicksRemaining > 0U)
        {
            _egg.SuppressionTicksRemaining--;
        }

        float rateMultiplier = _egg.SuppressionTicksRemaining > 0U ? 0.18f : 1.0f;
        float pulseBoost = 0.85f + (0.30f * _egg.SolarPulse01);
        float deltaMeta = _config.BaseMetamorphosisRatePerSec * rateMultiplier * pulseBoost * Dt;

        _egg.MetamorphosisProgress01 = Math.Clamp(_egg.MetamorphosisProgress01 + deltaMeta, 0.0f, 1.0f);
        RefreshDerivedEggMetrics(microTickIndex);

        _egg.TotalManaEmitted += _egg.PlanetaryManaOutput * Dt;
    }

    private void RefreshDerivedEggMetrics(ulong microTickIndex)
    {
        float m = _egg.MetamorphosisProgress01;
        _egg.ShellFracture01 = EvaluateFracture(m);
        _egg.PlanetaryConsumptionRisk01 = EvaluateConsumptionRisk(m);
        _egg.Stage = ClassifyEggStage(m);
        _egg.IsConsumingPlanet = m >= 1.0f ? (byte)1 : (byte)0;

        float flareMultiplier = 1.0f + (1.75f * m) + (0.35f * _egg.SolarPulse01);
        _egg.PlanetaryManaOutput = _config.BasePlanetaryManaOutput * flareMultiplier;
        _egg.EvolutionRateMultiplier = 1.0f + (_config.EvolutionAccelerationFactor * m * (0.75f + 0.5f * _egg.SolarPulse01));
        _egg.CoreTemperatureKelvin = 3800.0f + (3400.0f * m) + (420.0f * _egg.SolarPulse01);
        _egg.MicroTickIndex = microTickIndex;
    }

    private void StepEcology(ulong microTickIndex, IHollowEarthFloorSampler? floorSampler)
    {
        float basinLimit = _config.BasinRadiusMeters * 0.88f;
        float evoMult = _egg.EvolutionRateMultiplier;

        for (int i = 0; i < _entityCount; i++)
        {
            ref HollowEarthEcologyEntity entity = ref _entities[i];
            if (entity.Alive == 0) continue;

            if (entity.CooldownTicks > 0U)
            {
                entity.CooldownTicks--;
            }

            float floorY = floorSampler != null
                ? floorSampler.SampleFloorElevation(entity.Position.X, entity.Position.Z)
                : 14.0f;

            DragonSunSample sunSample = _sunLighting.EvaluateSurface(
                new Vector3(entity.Position.X, floorY, entity.Position.Z),
                Vector3.UnitY,
                microTickIndex);
            entity.LastSunDot = sunSample.SunDot;

            if (entity.Role == HollowEarthEcologyRole.ManaGrazer)
            {
                StepManaGrazer(i, ref entity, floorY, basinLimit, evoMult, sunSample.Irradiance, microTickIndex);
            }
            else if (entity.Role == HollowEarthEcologyRole.Predator)
            {
                StepPredator(i, ref entity, floorY, basinLimit, evoMult, microTickIndex);
            }

            // Clamp within interior basin & keep feet cleanly on +Y floor surface
            float distSq = (entity.Position.X * entity.Position.X) + (entity.Position.Z * entity.Position.Z);
            if (distSq > basinLimit * basinLimit)
            {
                float inv = basinLimit / MathF.Sqrt(distSq);
                entity.Position.X *= inv;
                entity.Position.Z *= inv;
            }

            float newFloorY = floorSampler != null
                ? floorSampler.SampleFloorElevation(entity.Position.X, entity.Position.Z)
                : floorY;
            entity.Position.Y = newFloorY;
        }
    }

    private void StepManaGrazer(
        int index,
        ref HollowEarthEcologyEntity grazer,
        float floorY,
        float basinLimit,
        float evoMult,
        float irradiance,
        ulong microTickIndex)
    {
        // 1. Check predator threat
        int threatIdx = FindNearestEntity(grazer.Position, HollowEarthEcologyRole.Predator, GrazerFleeRadius);
        Vector2 moveDir = Vector2.Zero;
        float speed = GrazerBaseSpeed * grazer.SpeedMultiplier;

        if (threatIdx >= 0)
        {
            Vector3 away = grazer.Position - _entities[threatIdx].Position;
            moveDir = NormalizeXZ(away);
            speed *= 1.32f;
            grazer.IsGrazing = 0;
            grazer.CooldownTicks = 0U;
            grazer.TargetEntityId = _entities[threatIdx].Id;
        }
        else
        {
            // 2. Seek False Sun mana flora patch and dwell to graze once arrived
            Vector3 toPatch = grazer.TargetPosition - grazer.Position;
            float distSq = (toPatch.X * toPatch.X) + (toPatch.Z * toPatch.Z);
            float flora = EvaluateManaFloraDensity(grazer.Position.X, grazer.Position.Z, floorY, microTickIndex);

            if (grazer.IsGrazing != 0 && (distSq > GrazerArriveDistSq || grazer.CooldownTicks == 0U || flora < GrazerMinFloraThreshold))
            {
                grazer.IsGrazing = 0;
                grazer.CooldownTicks = 0U;
                grazer.TargetPosition = SelectRichManaPatch(grazer.Position, floorY, basinLimit, microTickIndex, index);
                toPatch = grazer.TargetPosition - grazer.Position;
                distSq = (toPatch.X * toPatch.X) + (toPatch.Z * toPatch.Z);
            }

            if (grazer.IsGrazing == 0 && distSq <= GrazerArriveDistSq)
            {
                if (flora >= GrazerMinFloraThreshold)
                {
                    grazer.IsGrazing = 1;
                    grazer.CooldownTicks = GrazerDwellTicks;
                }
                else
                {
                    grazer.TargetPosition = SelectRichManaPatch(grazer.Position, floorY, basinLimit, microTickIndex, index);
                    toPatch = grazer.TargetPosition - grazer.Position;
                }
            }

            if (grazer.IsGrazing != 0)
            {
                float manaGain = (1.6f + flora * 2.2f) * grazer.ManaAffinity * evoMult * Dt;
                grazer.ManaStored += manaGain;
                grazer.Health = MathF.Min(grazer.MaxHealth, grazer.Health + (0.8f * Dt));
                _totalManaGrazed += manaGain;
            }
            else
            {
                if ((microTickIndex + (ulong)(index * 17)) % 180UL == 0UL)
                {
                    grazer.TargetPosition = SelectRichManaPatch(grazer.Position, floorY, basinLimit, microTickIndex, index);
                    toPatch = grazer.TargetPosition - grazer.Position;
                }
                moveDir = NormalizeXZ(toPatch);
            }
        }

        // Planetary False Sun ambient mana radiation drives rapid evolution even while moving
        float ambientMana = MathF.Max(0.1f, irradiance) * 0.45f * evoMult * Dt;
        grazer.ManaStored += ambientMana;
        grazer.MutationScore01 = Math.Clamp(grazer.ManaStored / GrazerEvolutionManaThreshold, 0.0f, 1.0f);

        if (grazer.ManaStored >= GrazerEvolutionManaThreshold)
        {
            ApplyRapidEvolution(ref grazer, GrazerEvolutionManaThreshold, microTickIndex);
        }

        grazer.Velocity = new Vector3(moveDir.X * speed, 0.0f, moveDir.Y * speed);
        grazer.Position.X += grazer.Velocity.X * Dt;
        grazer.Position.Z += grazer.Velocity.Z * Dt;
    }

    private void StepPredator(
        int index,
        ref HollowEarthEcologyEntity predator,
        float floorY,
        float basinLimit,
        float evoMult,
        ulong microTickIndex)
    {
        int preyIdx = FindNearestEntity(predator.Position, HollowEarthEcologyRole.ManaGrazer, 64.0f);
        Vector2 moveDir = Vector2.Zero;
        float speed = PredatorBaseSpeed * predator.SpeedMultiplier;

        if (preyIdx >= 0)
        {
            ref HollowEarthEcologyEntity prey = ref _entities[preyIdx];
            predator.IsHunting = 1;
            predator.TargetEntityId = prey.Id;
            predator.TargetPosition = prey.Position;

            Vector3 toPrey = prey.Position - predator.Position;
            float distSq = (toPrey.X * toPrey.X) + (toPrey.Z * toPrey.Z);
            moveDir = NormalizeXZ(toPrey);

            if (distSq <= PredatorStrikeRange * PredatorStrikeRange && predator.CooldownTicks == 0U)
            {
                float dmg = 26.0f * (0.85f + 0.35f * predator.Aggression01) * predator.ScaleMultiplier;
                prey.Health = MathF.Max(0.0f, prey.Health - dmg);
                predator.CooldownTicks = 50U;
                _totalPredations++;

                float siphonedMana = MathF.Min(prey.ManaStored, 14.0f) + 8.0f;
                prey.ManaStored = MathF.Max(0.0f, prey.ManaStored - 14.0f);
                predator.ManaStored += siphonedMana * (0.65f + 0.35f * predator.ManaAffinity);
                predator.Health = MathF.Min(predator.MaxHealth, predator.Health + 12.0f);

                if (prey.Health <= 0.0f)
                {
                    // Respawn a new mutated grazer generation elsewhere in the basin to sustain ecological cycling
                    float respawnAngle = MathF.Tau * NextUnitFloat();
                    float respawnR = basinLimit * (0.4f + 0.45f * NextUnitFloat());
                    prey.Position = new Vector3(MathF.Cos(respawnAngle) * respawnR, floorY, MathF.Sin(respawnAngle) * respawnR);
                    prey.Health = prey.MaxHealth;
                    prey.ManaStored = 8.0f;
                    prey.EvolutionGeneration++;
                    _totalEvolutions++;
                }
            }
        }
        else
        {
            predator.IsHunting = 0;
            predator.TargetEntityId = -1;
            float patrolAngle = ((microTickIndex * 0.012f) + (index * 1.57f));
            Vector3 patrolPos = new(MathF.Cos(patrolAngle) * (basinLimit * 0.55f), floorY, MathF.Sin(patrolAngle) * (basinLimit * 0.55f));
            moveDir = NormalizeXZ(patrolPos - predator.Position);
            speed *= 0.65f;
        }

        predator.ManaStored += 0.25f * evoMult * Dt;
        predator.MutationScore01 = Math.Clamp(predator.ManaStored / PredatorEvolutionManaThreshold, 0.0f, 1.0f);
        if (predator.ManaStored >= PredatorEvolutionManaThreshold)
        {
            ApplyRapidEvolution(ref predator, PredatorEvolutionManaThreshold, microTickIndex);
        }

        predator.Velocity = new Vector3(moveDir.X * speed, 0.0f, moveDir.Y * speed);
        predator.Position.X += predator.Velocity.X * Dt;
        predator.Position.Z += predator.Velocity.Z * Dt;
    }

    private void ApplyRapidEvolution(ref HollowEarthEcologyEntity entity, float threshold, ulong microTickIndex)
    {
        entity.ManaStored = MathF.Max(0.0f, entity.ManaStored - threshold);
        entity.EvolutionGeneration++;
        _totalEvolutions++;

        ulong traitHash = HollowEarthSeedMirror.SplitMix64(_config.Seed ^ (ulong)entity.Id ^ ((ulong)entity.EvolutionGeneration << 16) ^ microTickIndex);
        float deltaA = ((traitHash & 0xFFUL) / 255.0f);
        float deltaB = (((traitHash >> 8) & 0xFFUL) / 255.0f);

        entity.SpeedMultiplier = Math.Clamp(entity.SpeedMultiplier + (0.04f + 0.04f * deltaA), 0.8f, 2.2f);
        entity.ScaleMultiplier = Math.Clamp(entity.ScaleMultiplier + (0.03f + 0.03f * deltaB), 0.8f, 1.95f);
        entity.MaxHealth = Math.Clamp(entity.MaxHealth + 10.0f, 50.0f, 420.0f);
        entity.Health = entity.MaxHealth;
        entity.MutationScore01 = 0.0f;
    }

    private Vector3 SelectRichManaPatch(Vector3 current, float floorY, float basinLimit, ulong microTickIndex, int entityIndex)
    {
        Vector3 best = current;
        float bestDensity = -1.0f;
        ulong baseHash = HollowEarthSeedMirror.SplitMix64(_config.Seed ^ (ulong)entityIndex ^ (microTickIndex / 30UL));

        for (int s = 0; s < 5; s++)
        {
            baseHash = HollowEarthSeedMirror.SplitMix64(baseHash + (ulong)s * 0x517CC1B727220A95UL);
            float angle = ((baseHash & 0xFFFFUL) / 65535.0f) * MathF.Tau;
            float dist = 4.0f + (((baseHash >> 16) & 0xFFFFUL) / 65535.0f) * 14.0f;
            float cx = Math.Clamp(current.X + MathF.Cos(angle) * dist, -basinLimit, basinLimit);
            float cz = Math.Clamp(current.Z + MathF.Sin(angle) * dist, -basinLimit, basinLimit);
            float density = EvaluateManaFloraDensity(cx, cz, floorY, microTickIndex);
            if (density > bestDensity)
            {
                bestDensity = density;
                best = new Vector3(cx, floorY, cz);
            }
        }

        return best;
    }

    private int FindNearestEntity(Vector3 from, HollowEarthEcologyRole role, float maxDistance)
    {
        float bestDistSq = maxDistance * maxDistance;
        int bestIdx = -1;

        for (int i = 0; i < _entityCount; i++)
        {
            ref readonly HollowEarthEcologyEntity e = ref _entities[i];
            if (e.Alive == 0 || e.Role != role) continue;
            float dx = e.Position.X - from.X;
            float dz = e.Position.Z - from.Z;
            float dSq = (dx * dx) + (dz * dz);
            if (dSq < bestDistSq)
            {
                bestDistSq = dSq;
                bestIdx = i;
            }
        }

        return bestIdx;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private float NextUnitFloat()
    {
        _rngState = HollowEarthSeedMirror.SplitMix64(_rngState);
        return (_rngState & 0xFFFFFFUL) / (float)0x1000000UL;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector2 NormalizeXZ(Vector3 v)
    {
        float lenSq = (v.X * v.X) + (v.Z * v.Z);
        if (lenSq < 1e-8f) return Vector2.Zero;
        float inv = 1.0f / MathF.Sqrt(lenSq);
        return new Vector2(v.X * inv, v.Z * inv);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float EvaluateFracture(float meta01) =>
        Math.Clamp((meta01 - 0.15f) / 0.85f, 0.0f, 1.0f);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float EvaluateConsumptionRisk(float meta01) =>
        Math.Clamp(MathF.Pow(meta01, 2.4f), 0.0f, 1.0f);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static PrimordialDragonEggStage ClassifyEggStage(float meta01)
    {
        if (meta01 >= 1.0f) return PrimordialDragonEggStage.PlanetaryConsumption;
        if (meta01 >= 0.82f) return PrimordialDragonEggStage.HatchingImminent;
        if (meta01 >= 0.55f) return PrimordialDragonEggStage.Fissuring;
        if (meta01 >= 0.25f) return PrimordialDragonEggStage.Stirring;
        return PrimordialDragonEggStage.DormantCore;
    }

    private ulong ComputeStateHash(ulong microTickIndex)
    {
        ulong h = HollowEarthSeedMirror.Fnv1aOffsetBasis ^ microTickIndex ^ _config.Seed;
        h ^= (ulong)BitConverter.SingleToUInt32Bits(_egg.MetamorphosisProgress01);
        h *= HollowEarthSeedMirror.Fnv1aPrime;
        h ^= (ulong)BitConverter.SingleToUInt32Bits(_egg.PlanetaryManaOutput);
        h *= HollowEarthSeedMirror.Fnv1aPrime;

        for (int i = 0; i < _entityCount; i++)
        {
            ref readonly HollowEarthEcologyEntity e = ref _entities[i];
            h ^= (ulong)e.Id ^ ((ulong)e.Alive << 8) ^ ((ulong)e.EvolutionGeneration << 16);
            h *= HollowEarthSeedMirror.Fnv1aPrime;
            h ^= (ulong)BitConverter.SingleToUInt32Bits(e.Position.X);
            h *= HollowEarthSeedMirror.Fnv1aPrime;
            h ^= (ulong)BitConverter.SingleToUInt32Bits(e.Position.Z);
            h *= HollowEarthSeedMirror.Fnv1aPrime;
        }
        return h;
    }
}
