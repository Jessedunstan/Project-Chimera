using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Chimera.Core.Macro.Biomes;
using Chimera.Core.Macro.Geology;

namespace Chimera.Core.HollowEarthRadial;

/// <summary>
/// Unmanaged configuration for rolling low-land/swamp mist density and player-emitted outward shockwave rings.
/// Pure C# (<see cref="System.Numerics"/> only); 0-byte steady-state GC.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public readonly struct LowlandMistConfig : IEquatable<LowlandMistConfig>
{
    public readonly ulong Seed;
    public readonly float SeaLevelElevation;
    public readonly float BasinElevationCeiling;
    public readonly float MistCeilingHeightMeters;
    public readonly float BaseMistDensity;
    public readonly float ShockwaveTriggerSpeedMs;
    public readonly float DashImpulseThresholdMs;
    public readonly uint ShockwaveEmitCooldownTicks;
    public readonly float RingInitialRadiusMeters;
    public readonly float RingMaxRadiusMeters;
    public readonly float RingBaseExpansionSpeedMs;
    public readonly float RingBandHalfWidthMeters;
    public readonly float RingLifetimeSeconds;

    public static LowlandMistConfig Default => new(
        seed: HollowEarthSeedMirror.CanonicalTestSeed,
        seaLevelElevation: 0.0f,
        basinElevationCeiling: 24.0f,
        mistCeilingHeightMeters: 18.0f,
        baseMistDensity: 0.88f,
        shockwaveTriggerSpeedMs: 4.5f,
        dashImpulseThresholdMs: 3.2f,
        shockwaveEmitCooldownTicks: 6u,
        ringInitialRadiusMeters: 1.25f,
        ringMaxRadiusMeters: 28.0f,
        ringBaseExpansionSpeedMs: 14.0f,
        ringBandHalfWidthMeters: 2.6f,
        ringLifetimeSeconds: 2.4f);

    public LowlandMistConfig(
        ulong seed = HollowEarthSeedMirror.CanonicalTestSeed,
        float seaLevelElevation = 0.0f,
        float basinElevationCeiling = 24.0f,
        float mistCeilingHeightMeters = 18.0f,
        float baseMistDensity = 0.88f,
        float shockwaveTriggerSpeedMs = 4.5f,
        float dashImpulseThresholdMs = 3.2f,
        uint shockwaveEmitCooldownTicks = 6u,
        float ringInitialRadiusMeters = 1.25f,
        float ringMaxRadiusMeters = 28.0f,
        float ringBaseExpansionSpeedMs = 14.0f,
        float ringBandHalfWidthMeters = 2.6f,
        float ringLifetimeSeconds = 2.4f)
    {
        Seed = seed;
        SeaLevelElevation = float.IsFinite(seaLevelElevation) ? seaLevelElevation : 0.0f;
        BasinElevationCeiling = float.IsFinite(basinElevationCeiling) ? MathF.Max(2.0f, basinElevationCeiling) : 24.0f;
        MistCeilingHeightMeters = float.IsFinite(mistCeilingHeightMeters) ? MathF.Max(1.0f, mistCeilingHeightMeters) : 18.0f;
        BaseMistDensity = float.IsFinite(baseMistDensity) ? Math.Clamp(baseMistDensity, 0.0f, 1.0f) : 0.88f;
        ShockwaveTriggerSpeedMs = float.IsFinite(shockwaveTriggerSpeedMs) ? MathF.Max(0.25f, shockwaveTriggerSpeedMs) : 4.5f;
        DashImpulseThresholdMs = float.IsFinite(dashImpulseThresholdMs) ? MathF.Max(0.25f, dashImpulseThresholdMs) : 3.2f;
        ShockwaveEmitCooldownTicks = Math.Max(1u, shockwaveEmitCooldownTicks);
        RingInitialRadiusMeters = float.IsFinite(ringInitialRadiusMeters) ? MathF.Max(0.1f, ringInitialRadiusMeters) : 1.25f;
        RingMaxRadiusMeters = float.IsFinite(ringMaxRadiusMeters) ? MathF.Max(RingInitialRadiusMeters + 1.0f, ringMaxRadiusMeters) : 28.0f;
        RingBaseExpansionSpeedMs = float.IsFinite(ringBaseExpansionSpeedMs) ? MathF.Max(1.0f, ringBaseExpansionSpeedMs) : 14.0f;
        RingBandHalfWidthMeters = float.IsFinite(ringBandHalfWidthMeters) ? MathF.Max(0.25f, ringBandHalfWidthMeters) : 2.6f;
        RingLifetimeSeconds = float.IsFinite(ringLifetimeSeconds) ? MathF.Max(0.2f, ringLifetimeSeconds) : 2.4f;
    }

    public bool Equals(LowlandMistConfig other) =>
        Seed == other.Seed &&
        SeaLevelElevation.Equals(other.SeaLevelElevation) &&
        BasinElevationCeiling.Equals(other.BasinElevationCeiling) &&
        MistCeilingHeightMeters.Equals(other.MistCeilingHeightMeters) &&
        BaseMistDensity.Equals(other.BaseMistDensity) &&
        ShockwaveTriggerSpeedMs.Equals(other.ShockwaveTriggerSpeedMs) &&
        DashImpulseThresholdMs.Equals(other.DashImpulseThresholdMs) &&
        ShockwaveEmitCooldownTicks == other.ShockwaveEmitCooldownTicks &&
        RingInitialRadiusMeters.Equals(other.RingInitialRadiusMeters) &&
        RingMaxRadiusMeters.Equals(other.RingMaxRadiusMeters) &&
        RingBaseExpansionSpeedMs.Equals(other.RingBaseExpansionSpeedMs) &&
        RingBandHalfWidthMeters.Equals(other.RingBandHalfWidthMeters) &&
        RingLifetimeSeconds.Equals(other.RingLifetimeSeconds);

    public override bool Equals(object? obj) => obj is LowlandMistConfig other && Equals(other);

    public override int GetHashCode() => HashCode.Combine(Seed, BasinElevationCeiling, MistCeilingHeightMeters, ShockwaveTriggerSpeedMs);
}

/// <summary>
/// Unmanaged expanding shockwave ring emitted around the moving/dashing/flying player
/// that parts and dissolves the low-land mist blanket.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct MistShockwaveRing : IEquatable<MistShockwaveRing>
{
    public Vector3 Origin;
    public Vector3 PlaneNormal;
    public Vector3 EmitVelocityDir;
    public float CurrentRadiusMeters;
    public float MaxRadiusMeters;
    public float ExpansionSpeedMs;
    public float BandHalfWidthMeters;
    public float Strength01;
    public float AgeSeconds;
    public float MaxAgeSeconds;
    public ulong EmittedTick;
    public int RingId;
    public byte Active;
    private byte _pad0;
    private ushort _pad1;

    public readonly bool IsActive => Active != 0 && AgeSeconds < MaxAgeSeconds && CurrentRadiusMeters < MaxRadiusMeters;

    public readonly bool Equals(MistShockwaveRing other) =>
        Origin.Equals(other.Origin) &&
        PlaneNormal.Equals(other.PlaneNormal) &&
        EmitVelocityDir.Equals(other.EmitVelocityDir) &&
        CurrentRadiusMeters.Equals(other.CurrentRadiusMeters) &&
        MaxRadiusMeters.Equals(other.MaxRadiusMeters) &&
        ExpansionSpeedMs.Equals(other.ExpansionSpeedMs) &&
        BandHalfWidthMeters.Equals(other.BandHalfWidthMeters) &&
        Strength01.Equals(other.Strength01) &&
        AgeSeconds.Equals(other.AgeSeconds) &&
        MaxAgeSeconds.Equals(other.MaxAgeSeconds) &&
        EmittedTick == other.EmittedTick &&
        RingId == other.RingId &&
        Active == other.Active;

    public override readonly bool Equals(object? obj) => obj is MistShockwaveRing other && Equals(other);

    public override readonly int GetHashCode() => HashCode.Combine(RingId, EmittedTick, Origin, CurrentRadiusMeters);
}

/// <summary>
/// Fixed-capacity unmanaged inline ring buffer of <see cref="MistShockwaveRing"/> instances (0-byte steady-state GC).
/// </summary>
[InlineArray(LowlandMistShockwaveState.MaxShockwaveRings)]
public struct MistShockwaveRingBuffer
{
    private MistShockwaveRing _element0;
}

/// <summary>
/// Unmanaged evaluation sample combining ambient rolling low-land/swamp mist density
/// with outward player shockwave clearance.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public readonly struct LowlandMistSample : IEquatable<LowlandMistSample>
{
    public readonly float BaseDensity01;
    public readonly float ShockwaveClearance01;
    public readonly float EffectiveDensity01;
    public readonly float ShockwaveRingEdge01;
    public readonly Vector2 RollingDriftOffset;

    public bool IsMistParted => ShockwaveClearance01 > 0.05f;

    public LowlandMistSample(
        float baseDensity01,
        float shockwaveClearance01,
        float effectiveDensity01,
        float shockwaveRingEdge01,
        Vector2 rollingDriftOffset)
    {
        BaseDensity01 = baseDensity01;
        ShockwaveClearance01 = shockwaveClearance01;
        EffectiveDensity01 = effectiveDensity01;
        ShockwaveRingEdge01 = shockwaveRingEdge01;
        RollingDriftOffset = rollingDriftOffset;
    }

    public bool Equals(LowlandMistSample other) =>
        BaseDensity01.Equals(other.BaseDensity01) &&
        ShockwaveClearance01.Equals(other.ShockwaveClearance01) &&
        EffectiveDensity01.Equals(other.EffectiveDensity01) &&
        ShockwaveRingEdge01.Equals(other.ShockwaveRingEdge01) &&
        RollingDriftOffset.Equals(other.RollingDriftOffset);

    public override bool Equals(object? obj) => obj is LowlandMistSample other && Equals(other);

    public override int GetHashCode() => HashCode.Combine(BaseDensity01, ShockwaveClearance01, EffectiveDensity01);
}

/// <summary>
/// Unmanaged deterministic state and physics kernel for rolling low-land/swamp mist
/// and outward player shockwave rings. Fixed 60Hz ticks, zero heap allocations.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct LowlandMistShockwaveState
{
    public const int MaxShockwaveRings = 16;
    private const float FixedDtSeconds = 1.0f / HollowEarthSeedMirror.FixedTickRateHz;

    public LowlandMistConfig Config;
    public MistShockwaveRingBuffer Rings;
    public Vector3 LastPlayerPosition;
    public Vector3 LastPlayerVelocity;
    public ulong LastSteppedTick;
    public int NextRingId;
    public int ActiveRingCount;
    public int NextSlotCursor;
    public uint TicksUntilNextEmit;
    public byte Initialized;
    private byte _pad0;
    private ushort _pad1;

    public static LowlandMistShockwaveState Create(in LowlandMistConfig config)
    {
        var state = new LowlandMistShockwaveState
        {
            Config = config,
            LastPlayerPosition = Vector3.Zero,
            LastPlayerVelocity = Vector3.Zero,
            LastSteppedTick = 0UL,
            NextRingId = 1,
            ActiveRingCount = 0,
            NextSlotCursor = 0,
            TicksUntilNextEmit = 0u,
            Initialized = 1
        };
        return state;
    }

    public static LowlandMistShockwaveState CreateDefault() => Create(LowlandMistConfig.Default);

    /// <summary>
    /// Advances all expanding shockwave rings at fixed 60Hz and emits new outward rings
    /// around the moving/dashing/flying player. Allocates 0 bytes.
    /// </summary>
    public void Step(ulong microTickIndex, Vector3 playerPos, Vector3 playerVel, bool forceShockwaveBurst = false) =>
        Step(microTickIndex, playerPos, playerVel, Vector3.UnitY, forceShockwaveBurst);

    /// <summary>
    /// Advances all expanding shockwave rings at fixed 60Hz on an arbitrary local surface normal
    /// (supporting both planar +Y worlds and 360-degree Hollow Earth interiors). Allocates 0 bytes.
    /// </summary>
    public void Step(
        ulong microTickIndex,
        Vector3 playerPos,
        Vector3 playerVel,
        Vector3 surfaceUpNormal,
        bool forceShockwaveBurst = false)
    {
        if (Initialized == 0)
        {
            Config = LowlandMistConfig.Default;
            Initialized = 1;
            NextRingId = 1;
        }

        Vector3 safePos = SanitizeVector3(playerPos, LastPlayerPosition);
        Vector3 safeVel = SanitizeVector3(playerVel, Vector3.Zero);
        Vector3 safeNormal = NormalizeOrDefault(surfaceUpNormal, Vector3.UnitY);

        // 1. Advance existing rings at fixed 60Hz timestep.
        int activeCount = 0;
        for (int i = 0; i < MaxShockwaveRings; i++)
        {
            ref MistShockwaveRing ring = ref Rings[i];
            if (ring.Active == 0)
            {
                continue;
            }

            ring.AgeSeconds += FixedDtSeconds;
            ring.CurrentRadiusMeters += ring.ExpansionSpeedMs * FixedDtSeconds;

            if (ring.AgeSeconds >= ring.MaxAgeSeconds || ring.CurrentRadiusMeters >= ring.MaxRadiusMeters)
            {
                ring.Active = 0;
                continue;
            }

            activeCount++;
        }

        if (TicksUntilNextEmit > 0u)
        {
            TicksUntilNextEmit--;
        }

        // 2. Determine kinetic speed and dash acceleration impulse.
        float speed = safeVel.Length();
        float deltaVel = (safeVel - LastPlayerVelocity).Length();
        bool hasDashImpulse = deltaVel >= Config.DashImpulseThresholdMs && speed >= (Config.ShockwaveTriggerSpeedMs * 0.65f);
        bool movingFast = speed >= Config.ShockwaveTriggerSpeedMs;

        if (forceShockwaveBurst || (hasDashImpulse && TicksUntilNextEmit <= 1u) || (movingFast && TicksUntilNextEmit == 0u))
        {
            float effectiveSpeed = forceShockwaveBurst ? MathF.Max(speed, Config.ShockwaveTriggerSpeedMs * 2.2f) : speed;
            EmitRing(microTickIndex, safePos, safeVel, safeNormal, effectiveSpeed, forceShockwaveBurst || hasDashImpulse);
            activeCount = CountActiveRings();

            // Faster flight / dashes emit tighter concentric ripples.
            float speedRatio = Math.Clamp(effectiveSpeed / MathF.Max(1.0f, Config.ShockwaveTriggerSpeedMs * 3.0f), 0.0f, 1.0f);
            uint minCooldown = Math.Max(2u, Config.ShockwaveEmitCooldownTicks / 2u);
            TicksUntilNextEmit = (uint)MathF.Round(MathHelperLerp(Config.ShockwaveEmitCooldownTicks, minCooldown, speedRatio));
        }

        ActiveRingCount = activeCount;
        LastPlayerPosition = safePos;
        LastPlayerVelocity = safeVel;
        LastSteppedTick = microTickIndex;
    }

    /// <summary>
    /// Evaluates how strongly active expanding shockwave rings part/dissolve mist at <paramref name="worldPos"/>
    /// in <c>[0.0, 1.0]</c> (<c>0</c> = untouched mist, <c>1</c> = fully parted). Allocates 0 bytes.
    /// </summary>
    public readonly float EvaluateMistClearance01(Vector3 worldPos) =>
        EvaluateMistClearance01(worldPos, out _);

    /// <summary>
    /// Evaluates shockwave mist clearance in <c>[0.0, 1.0]</c> and the turbulent shockwave rim crest factor
    /// <paramref name="shockwaveRingEdge01"/> at <paramref name="worldPos"/>. Allocates 0 bytes.
    /// </summary>
    public readonly float EvaluateMistClearance01(Vector3 worldPos, out float shockwaveRingEdge01)
    {
        shockwaveRingEdge01 = 0.0f;
        if (!IsFinite(worldPos) || ActiveRingCount <= 0)
        {
            return 0.0f;
        }

        float mistSurvival = 1.0f;
        float maxEdge = 0.0f;
        float maxVerticalColumn = MathF.Max(4.0f, Config.MistCeilingHeightMeters * 1.15f);

        for (int i = 0; i < MaxShockwaveRings; i++)
        {
            MistShockwaveRing ring = Rings[i];
            if (!ring.IsActive)
            {
                continue;
            }

            Vector3 offset = worldPos - ring.Origin;
            float verticalDist = MathF.Abs(Vector3.Dot(offset, ring.PlaneNormal));
            if (verticalDist >= maxVerticalColumn)
            {
                continue;
            }

            Vector3 planarOffset = offset - (ring.PlaneNormal * Vector3.Dot(offset, ring.PlaneNormal));
            float radialDist = planarOffset.Length();
            float outerLimit = ring.CurrentRadiusMeters + (ring.BandHalfWidthMeters * 1.5f);
            if (radialDist > outerLimit)
            {
                continue;
            }

            float ageFrac = Math.Clamp(ring.AgeSeconds / MathF.Max(1e-4f, ring.MaxAgeSeconds), 0.0f, 1.0f);
            float radiusFrac = Math.Clamp(ring.CurrentRadiusMeters / MathF.Max(1e-4f, ring.MaxRadiusMeters), 0.0f, 1.0f);
            float lifeFade = (1.0f - SmoothStep(0.35f, 1.0f, ageFrac)) * (1.0f - SmoothStep(0.70f, 1.0f, radiusFrac));
            if (lifeFade <= 1e-4f)
            {
                continue;
            }

            float verticalFalloff = 1.0f - SmoothStep(maxVerticalColumn * 0.45f, maxVerticalColumn, verticalDist);
            float halfBand = MathF.Max(0.25f, ring.BandHalfWidthMeters);
            float distFromWavefront = MathF.Abs(radialDist - ring.CurrentRadiusMeters);

            // Sharp blast crest right along the outward shockwave ring.
            float rimFactor = MathF.Exp(-(distFromWavefront * distFromWavefront) / (2.0f * halfBand * halfBand));

            // Swept interior wake: once the ring sweeps past radialDist, mist stays parted behind it and slowly closes back in.
            float sweptWake = 0.0f;
            if (radialDist < ring.CurrentRadiusMeters)
            {
                float wakeFade = 1.0f - SmoothStep(0.15f, 0.95f, ageFrac);
                float innerSmoothing = 1.0f - SmoothStep(0.0f, ring.CurrentRadiusMeters + 0.01f, radialDist) * 0.15f;
                sweptWake = 0.78f * wakeFade * innerSmoothing;
            }

            float localClearance = Math.Clamp(
                MathF.Max(rimFactor, sweptWake) * ring.Strength01 * lifeFade * verticalFalloff,
                0.0f,
                1.0f);

            mistSurvival *= (1.0f - localClearance);

            float rimStrength = Math.Clamp(rimFactor * ring.Strength01 * lifeFade * verticalFalloff, 0.0f, 1.0f);
            if (rimStrength > maxEdge)
            {
                maxEdge = rimStrength;
            }
        }

        shockwaveRingEdge01 = maxEdge;
        return Math.Clamp(1.0f - mistSurvival, 0.0f, 1.0f);
    }

    /// <summary>
    /// Evaluates ambient rolling low-land/swamp mist density in <c>[0.0, 1.0]</c> from explicit terrain,
    /// river valley, moisture, biome, and 60Hz <paramref name="microTickIndex"/>. Allocates 0 bytes.
    /// </summary>
    public readonly float EvaluateAmbientMistDensity01(
        Vector3 worldPos,
        float surfaceElevation,
        float moisture01,
        float riverValleyFactor01,
        BiomeId biomeId,
        ulong microTickIndex)
    {
        if (!IsFinite(worldPos) || !float.IsFinite(surfaceElevation))
        {
            return 0.0f;
        }

        float heightAboveSurface = worldPos.Y - surfaceElevation;
        float ceiling = MathF.Max(1.0f, Config.MistCeilingHeightMeters);
        if (heightAboveSurface < -2.0f || heightAboveSurface >= ceiling)
        {
            return 0.0f;
        }

        // Mist settles densely near ground/water surface and feathers out toward MistCeilingHeightMeters.
        float heightWeight = heightAboveSurface <= 0.0f
            ? SmoothStep(-2.0f, 0.0f, heightAboveSurface)
            : (1.0f - SmoothStep(ceiling * 0.20f, ceiling, heightAboveSurface));

        // Low-elevation basins (near/below BasinElevationCeiling) pool much thicker mist than high ridges.
        float basinLowlandWeight = 1.0f - SmoothStep(
            Config.SeaLevelElevation + 2.0f,
            Config.SeaLevelElevation + Config.BasinElevationCeiling,
            surfaceElevation);

        float safeValley = float.IsFinite(riverValleyFactor01) ? Math.Clamp(riverValleyFactor01, 0.0f, 1.0f) : 0.0f;
        float safeMoisture = float.IsFinite(moisture01) ? Math.Clamp(moisture01, 0.0f, 1.0f) : 0.5f;
        float biomeAffinity = GetBiomeMistAffinity(biomeId);

        // Combine basin pooling, river valley corridors, and humid/swamp affinity cleanly without flat clamping.
        float topographicPool = MathF.Max(basinLowlandWeight * 0.85f, safeValley * 0.92f);
        float humidityWeight = Math.Clamp((0.30f + (0.70f * safeMoisture)) * (0.45f + (0.85f * biomeAffinity)), 0.0f, 1.25f);
        float environmentalWeight = Math.Clamp((topographicPool * 0.72f + biomeAffinity * 0.38f) * humidityWeight, 0.0f, 1.0f);

        if (environmentalWeight <= 1e-4f)
        {
            return 0.0f;
        }

        // Rolling deterministic mist billows advecting slowly across valleys at 60Hz.
        Vector2 drift = ComputeRollingDriftOffset(microTickIndex);
        float sampleX = worldPos.X + drift.X;
        float sampleZ = worldPos.Z + drift.Y;
        float billowA = DeterministicNoise3D.OctaveNoise2D(Config.Seed + 4111UL, sampleX * 0.022f, sampleZ * 0.022f, 2, 0.5f);
        float billowB = MathF.Sin((sampleX * 0.075f) + (sampleZ * 0.055f)) * 0.5f + 0.5f;
        float billowNorm = Math.Clamp(0.60f + (0.28f * billowA) + (0.16f * billowB), 0.25f, 1.15f);

        return Math.Clamp(Config.BaseMistDensity * heightWeight * environmentalWeight * billowNorm, 0.0f, 1.0f);
    }

    /// <summary>
    /// Evaluates ambient rolling low-land/swamp mist density at <paramref name="worldPos"/> by querying
    /// <see cref="ContinuousBiomeBlender"/> with <see cref="LowlandMistConfig.Seed"/>. Allocates 0 bytes.
    /// </summary>
    public readonly float EvaluateAmbientMistDensityAtWorldPos01(Vector3 worldPos, ulong microTickIndex)
    {
        if (!IsFinite(worldPos))
        {
            return 0.0f;
        }

        float surfaceY = ContinuousBiomeBlender.CalculateContinuousSurfaceElevation(Config.Seed, worldPos.X, worldPos.Z);
        BiomeClimateParameters climate = ContinuousBiomeBlender.SampleClimate(Config.Seed, worldPos.X, worldPos.Z);
        BiomeId biomeId = BiomeRegistry.FindSurfaceBiome(in climate);
        float valleyFactor = ContinuousBiomeBlender.SampleWatershedValleyFactor(Config.Seed, worldPos.X, worldPos.Z);
        float moisture01 = Math.Clamp((climate.Moisture + 1.0f) * 0.5f, 0.0f, 1.0f);

        return EvaluateAmbientMistDensity01(worldPos, surfaceY, moisture01, valleyFactor, biomeId, microTickIndex);
    }

    /// <summary>
    /// Evaluates full mist + shockwave clearance sample from explicit environmental parameters. Allocates 0 bytes.
    /// </summary>
    public readonly LowlandMistSample EvaluateMist(
        Vector3 worldPos,
        float surfaceElevation,
        float moisture01,
        float riverValleyFactor01,
        BiomeId biomeId,
        ulong microTickIndex)
    {
        float baseDensity = EvaluateAmbientMistDensity01(worldPos, surfaceElevation, moisture01, riverValleyFactor01, biomeId, microTickIndex);
        float clearance = EvaluateMistClearance01(worldPos, out float ringEdge);
        float effectiveDensity = Math.Clamp(baseDensity * (1.0f - clearance), 0.0f, 1.0f);
        Vector2 drift = ComputeRollingDriftOffset(microTickIndex);

        return new LowlandMistSample(
            baseDensity01: baseDensity,
            shockwaveClearance01: clearance,
            effectiveDensity01: effectiveDensity,
            shockwaveRingEdge01: ringEdge,
            rollingDriftOffset: drift);
    }

    /// <summary>
    /// Evaluates full mist + shockwave clearance sample at <paramref name="worldPos"/> using
    /// <see cref="ContinuousBiomeBlender"/>. Allocates 0 bytes.
    /// </summary>
    public readonly LowlandMistSample EvaluateMistAtWorldPos(Vector3 worldPos, ulong microTickIndex)
    {
        float baseDensity = EvaluateAmbientMistDensityAtWorldPos01(worldPos, microTickIndex);
        float clearance = EvaluateMistClearance01(worldPos, out float ringEdge);
        float effectiveDensity = Math.Clamp(baseDensity * (1.0f - clearance), 0.0f, 1.0f);
        Vector2 drift = ComputeRollingDriftOffset(microTickIndex);

        return new LowlandMistSample(
            baseDensity01: baseDensity,
            shockwaveClearance01: clearance,
            effectiveDensity01: effectiveDensity,
            shockwaveRingEdge01: ringEdge,
            rollingDriftOffset: drift);
    }

    /// <summary>
    /// Copies currently active shockwave rings into <paramref name="destination"/> with 0-byte steady-state GC.
    /// </summary>
    public readonly int CopyActiveRings(Span<MistShockwaveRing> destination)
    {
        int written = 0;
        for (int i = 0; i < MaxShockwaveRings && written < destination.Length; i++)
        {
            MistShockwaveRing ring = Rings[i];
            if (ring.IsActive)
            {
                destination[written++] = ring;
            }
        }

        return written;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float GetBiomeMistAffinity(BiomeId biomeId) => biomeId switch
    {
        BiomeId.Swamp => 1.00f,
        BiomeId.MangroveSwamp => 1.00f,
        BiomeId.DfPeatBog => 0.98f,
        BiomeId.DfMarsh => 0.96f,
        BiomeId.DfSiltBasin => 0.88f,
        BiomeId.DfSunkenSea => 0.90f,
        BiomeId.SubterraneanLushCaves => 0.84f,
        BiomeId.Jungle => 0.72f,
        BiomeId.BambooJungle => 0.70f,
        BiomeId.Meadow => 0.48f,
        BiomeId.Forest => 0.46f,
        BiomeId.DarkForest => 0.56f,
        BiomeId.OldGrowthTaiga => 0.52f,
        BiomeId.Ocean => 0.40f,
        BiomeId.Beach => 0.42f,
        BiomeId.Desert => 0.04f,
        BiomeId.BadlandsMesa => 0.06f,
        BiomeId.DfVolcanicCaldera => 0.08f,
        _ => 0.32f
    };

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private readonly Vector2 ComputeRollingDriftOffset(ulong microTickIndex)
    {
        double timeSec = microTickIndex / (double)HollowEarthSeedMirror.FixedTickRateHz;
        ulong h = HollowEarthSeedMirror.SplitMix64(Config.Seed ^ 0x517CC1B727220A95UL);
        float angle = ((h & 0xFFFFUL) / 65535.0f) * MathF.PI * 2.0f;
        float speedMs = 0.85f + (((h >> 16) & 0xFFUL) / 255.0f) * 0.55f;
        float travel = (float)(timeSec * speedMs);
        return new Vector2(MathF.Cos(angle) * travel, MathF.Sin(angle) * travel);
    }

    private void EmitRing(
        ulong microTickIndex,
        Vector3 playerPos,
        Vector3 playerVel,
        Vector3 surfaceUpNormal,
        float speed,
        bool isBurst)
    {
        int slot = FindAvailableSlot();
        Vector3 velDir = NormalizeOrDefault(playerVel, Vector3.UnitZ);

        float speedRatio = Math.Clamp(
            (speed - Config.ShockwaveTriggerSpeedMs) / MathF.Max(1.0f, Config.ShockwaveTriggerSpeedMs * 3.0f),
            0.0f,
            1.0f);
        float strength = Math.Clamp((isBurst ? 0.82f : 0.48f) + (0.52f * speedRatio), 0.35f, 1.0f);
        float expansionSpeed = Config.RingBaseExpansionSpeedMs + (speed * 0.48f) + (isBurst ? 4.5f : 0.0f);
        float maxRadius = Config.RingMaxRadiusMeters * (0.72f + (0.48f * speedRatio) + (isBurst ? 0.25f : 0.0f));
        float bandHalfWidth = Config.RingBandHalfWidthMeters * (0.85f + (0.55f * strength));

        Rings[slot] = new MistShockwaveRing
        {
            Origin = playerPos,
            PlaneNormal = surfaceUpNormal,
            EmitVelocityDir = velDir,
            CurrentRadiusMeters = Config.RingInitialRadiusMeters,
            MaxRadiusMeters = maxRadius,
            ExpansionSpeedMs = expansionSpeed,
            BandHalfWidthMeters = bandHalfWidth,
            Strength01 = strength,
            AgeSeconds = 0.0f,
            MaxAgeSeconds = Config.RingLifetimeSeconds,
            EmittedTick = microTickIndex,
            RingId = NextRingId++,
            Active = 1
        };
    }

    private int FindAvailableSlot()
    {
        for (int offset = 0; offset < MaxShockwaveRings; offset++)
        {
            int idx = (NextSlotCursor + offset) % MaxShockwaveRings;
            if (Rings[idx].Active == 0)
            {
                NextSlotCursor = (idx + 1) % MaxShockwaveRings;
                return idx;
            }
        }

        // Ring buffer full: overwrite the oldest active ring (FIFO eviction, 0-byte GC).
        int oldestIdx = 0;
        float maxAge = -1.0f;
        for (int i = 0; i < MaxShockwaveRings; i++)
        {
            if (Rings[i].AgeSeconds > maxAge)
            {
                maxAge = Rings[i].AgeSeconds;
                oldestIdx = i;
            }
        }

        NextSlotCursor = (oldestIdx + 1) % MaxShockwaveRings;
        return oldestIdx;
    }

    private readonly int CountActiveRings()
    {
        int count = 0;
        for (int i = 0; i < MaxShockwaveRings; i++)
        {
            if (Rings[i].Active != 0)
            {
                count++;
            }
        }

        return count;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool IsFinite(Vector3 v) =>
        float.IsFinite(v.X) && float.IsFinite(v.Y) && float.IsFinite(v.Z);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector3 SanitizeVector3(Vector3 v, Vector3 fallback) =>
        IsFinite(v) ? v : (IsFinite(fallback) ? fallback : Vector3.Zero);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector3 NormalizeOrDefault(Vector3 v, Vector3 fallback)
    {
        float lenSq = v.LengthSquared();
        return (float.IsFinite(lenSq) && lenSq > 1e-8f) ? (v / MathF.Sqrt(lenSq)) : fallback;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float MathHelperLerp(float a, float b, float t) => a + ((b - a) * t);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float SmoothStep(float edge0, float edge1, float x)
    {
        if (edge1 <= edge0)
        {
            return x >= edge0 ? 1.0f : 0.0f;
        }

        float t = Math.Clamp((x - edge0) / (edge1 - edge0), 0.0f, 1.0f);
        return t * t * (3.0f - (2.0f * t));
    }
}

/// <summary>
/// Pure C# engine wrapper around <see cref="LowlandMistShockwaveState"/> providing 60Hz deterministic
/// shockwave stepping, ambient low-land/swamp mist density evaluation, and 0-byte GC batch queries.
/// </summary>
public sealed class LowlandMistShockwaveEngine
{
    private LowlandMistShockwaveState _state;

    public LowlandMistConfig Config => _state.Config;
    public ref readonly LowlandMistShockwaveState State => ref _state;
    public int ActiveRingCount => _state.ActiveRingCount;

    public LowlandMistShockwaveEngine(in LowlandMistConfig config)
    {
        _state = LowlandMistShockwaveState.Create(in config);
    }

    public LowlandMistShockwaveEngine(ulong seed = HollowEarthSeedMirror.CanonicalTestSeed)
        : this(new LowlandMistConfig(seed: seed))
    {
    }

    public void Step(ulong microTickIndex, Vector3 playerPos, Vector3 playerVel, bool forceShockwaveBurst = false) =>
        _state.Step(microTickIndex, playerPos, playerVel, forceShockwaveBurst);

    public void Step(ulong microTickIndex, Vector3 playerPos, Vector3 playerVel, Vector3 surfaceUpNormal, bool forceShockwaveBurst = false) =>
        _state.Step(microTickIndex, playerPos, playerVel, surfaceUpNormal, forceShockwaveBurst);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public float EvaluateMistClearance01(Vector3 worldPos) =>
        _state.EvaluateMistClearance01(worldPos);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public float EvaluateMistClearance01(Vector3 worldPos, out float shockwaveRingEdge01) =>
        _state.EvaluateMistClearance01(worldPos, out shockwaveRingEdge01);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public float EvaluateAmbientMistDensity01(
        Vector3 worldPos,
        float surfaceElevation,
        float moisture01,
        float riverValleyFactor01,
        BiomeId biomeId,
        ulong microTickIndex) =>
        _state.EvaluateAmbientMistDensity01(worldPos, surfaceElevation, moisture01, riverValleyFactor01, biomeId, microTickIndex);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public float EvaluateAmbientMistDensityAtWorldPos01(Vector3 worldPos, ulong microTickIndex) =>
        _state.EvaluateAmbientMistDensityAtWorldPos01(worldPos, microTickIndex);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public LowlandMistSample EvaluateMist(
        Vector3 worldPos,
        float surfaceElevation,
        float moisture01,
        float riverValleyFactor01,
        BiomeId biomeId,
        ulong microTickIndex) =>
        _state.EvaluateMist(worldPos, surfaceElevation, moisture01, riverValleyFactor01, biomeId, microTickIndex);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public LowlandMistSample EvaluateMistAtWorldPos(Vector3 worldPos, ulong microTickIndex) =>
        _state.EvaluateMistAtWorldPos(worldPos, microTickIndex);

    public int CopyActiveRings(Span<MistShockwaveRing> destination) =>
        _state.CopyActiveRings(destination);

    /// <summary>
    /// Evaluates mist density and player shockwave clearance across a span of world positions with 0-byte steady-state GC.
    /// </summary>
    public void EvaluateMistBatch(ReadOnlySpan<Vector3> worldPositions, ulong microTickIndex, Span<LowlandMistSample> results)
    {
        int count = Math.Min(worldPositions.Length, results.Length);
        for (int i = 0; i < count; i++)
        {
            results[i] = _state.EvaluateMistAtWorldPos(worldPositions[i], microTickIndex);
        }
    }
}
