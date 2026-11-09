using System;
using System.Numerics;

namespace Chimera.Staging.RainWorldEcology.Hazards;

/// <summary>
/// Emergent disaster types for Project Chimera's dynamic ecology.
/// In strict accordance with the Anti-Den Mandate, constant cyclic rain clocks are excluded.
/// Natural disasters occur emergently and occasionally, driving dynamic animal flight.
/// </summary>
public enum EmergentDisasterType : byte
{
    None = 0,
    FlashFlood = 1,
    SeismicTremor = 2,
    ViolentEarthquake = 3
}

/// <summary>
/// Operational severity levels for emergent disasters.
/// </summary>
public enum DisasterSeverity : byte
{
    Advisory = 0,
    Warning = 1,
    Critical = 2,
    Catastrophic = 3
}

/// <summary>
/// Emergent Natural Disaster Simulation Engine.
/// Replaces cyclic rain timers with episodic, dynamic natural hazards.
/// Simulates flash floods (water table surge and elevation ascent pressure)
/// and seismic acoustic tremors (cantilever overhang vibration and cave-in hazards).
/// 60Hz discrete tick determinism with zero steady-state heap allocations.
/// </summary>
public sealed class NaturalDisasterEngine
{
    public const float BaselineBarometricKpa = 101.325f;
    public const float SevereStormBarometricKpa = 89.2f;

    public EmergentDisasterType ActiveDisaster { get; private set; } = EmergentDisasterType.None;
    public DisasterSeverity Severity { get; private set; } = DisasterSeverity.Advisory;
    public float Intensity { get; private set; } // 0.0f to 1.0f
    public float ElapsedTimeSeconds { get; private set; }
    public float DurationSeconds { get; private set; }
    public ulong StartTick { get; private set; }

    public bool IsActive => ActiveDisaster != EmergentDisasterType.None && ElapsedTimeSeconds < DurationSeconds;

    // --- Flood Hydrology Telemetry ---
    public float FloodWaterLevelY { get; private set; }
    public float BaselineWaterLevelY { get; private set; }
    public float PeakWaterLevelY { get; private set; }
    public float FloodSurgeVelocity { get; private set; } // m/s

    // --- Seismic Acoustic Telemetry ---
    public float TremorAmplitude { get; private set; } // 0.0f to 1.0f (relative g-acceleration)
    public float AcousticRumbleFrequencyHz { get; private set; } // Low-frequency rumble
    public float StructuralCollapseRiskModifier { get; private set; } // Cantilever overhang stress multiplier

    public float BarometricPressureKpa { get; private set; } = BaselineBarometricKpa;

    /// <summary>
    /// Explicitly triggers an emergent natural disaster with specified parameters.
    /// Used by world climate events, geological events, or automated testing harnesses.
    /// </summary>
    public void TriggerDisaster(
        EmergentDisasterType type,
        float intensity,
        float durationSeconds,
        ulong currentTick,
        float baselineWaterY = 0.0f,
        float peakWaterY = 10.0f)
    {
        ActiveDisaster = type;
        Intensity = Math.Clamp(intensity, 0.0f, 1.0f);
        DurationSeconds = MathF.Max(1.0f, durationSeconds);
        ElapsedTimeSeconds = 0.0f;
        StartTick = currentTick;
        BaselineWaterLevelY = baselineWaterY;
        PeakWaterLevelY = peakWaterY;
        FloodWaterLevelY = baselineWaterY;

        UpdateSeverity();
    }

    /// <summary>
    /// Clears any active natural disaster, restoring environmental equilibrium.
    /// </summary>
    public void ClearDisaster()
    {
        ActiveDisaster = EmergentDisasterType.None;
        Severity = DisasterSeverity.Advisory;
        Intensity = 0.0f;
        ElapsedTimeSeconds = 0.0f;
        DurationSeconds = 0.0f;
        FloodWaterLevelY = BaselineWaterLevelY;
        FloodSurgeVelocity = 0.0f;
        TremorAmplitude = 0.0f;
        AcousticRumbleFrequencyHz = 0.0f;
        StructuralCollapseRiskModifier = 1.0f;
        BarometricPressureKpa = BaselineBarometricKpa;
    }

    /// <summary>
    /// Advances the disaster state across a single 60Hz discrete tick.
    /// Zero heap allocations in steady-state loop.
    /// </summary>
    public void StepMicroTick(ulong microTickIndex)
    {
        if (!IsActive)
        {
            if (ActiveDisaster != EmergentDisasterType.None)
            {
                ClearDisaster();
            }
            return;
        }

        ulong deltaTicks = microTickIndex - StartTick;
        ElapsedTimeSeconds = deltaTicks * (1.0f / 60.0f);

        if (ElapsedTimeSeconds >= DurationSeconds)
        {
            ClearDisaster();
            return;
        }

        // Normalized progress across event lifetime [0.0 .. 1.0]
        float progress = ElapsedTimeSeconds / DurationSeconds;

        // Smooth sinusoidal envelope: ramps up, peaks in middle, ramps down
        float envelope = MathF.Sin(progress * MathF.PI);

        switch (ActiveDisaster)
        {
            case EmergentDisasterType.FlashFlood:
                StepFlashFlood(progress, envelope);
                break;

            case EmergentDisasterType.SeismicTremor:
                StepSeismicTremor(progress, envelope, maxAmplitude: 0.55f);
                break;

            case EmergentDisasterType.ViolentEarthquake:
                StepSeismicTremor(progress, envelope, maxAmplitude: 1.00f);
                break;
        }

        UpdateSeverity();
    }

    /// <summary>
    /// Evaluates stochastic / Poisson hazard emergence from continuous world noise without cyclic modulo timers.
    /// </summary>
    public void EvaluateClimaticNoise(ulong microTickIndex, uint worldSeed, float hazardProbabilityPerMinute = 0.05f)
    {
        if (IsActive)
        {
            return;
        }

        // Evaluated once every 600 ticks (10 seconds)
        if (microTickIndex % 600 != 0)
        {
            return;
        }

        // Deterministic hash of world seed and tick epoch
        ulong epoch = microTickIndex / 600;
        uint hash = (uint)(epoch ^ worldSeed ^ 0x9E3779B97F4A7C15UL);
        hash ^= hash >> 16;
        hash *= 0x85ebca6b;
        hash ^= hash >> 13;
        hash *= 0xc2b2ae35;
        hash ^= hash >> 16;

        float roll = (hash & 0xFFFF) / 65535.0f;
        float threshold = hazardProbabilityPerMinute * (10.0f / 60.0f);

        if (roll < threshold)
        {
            // Trigger emergent disaster
            EmergentDisasterType chosenType = ((hash >> 16) & 1) == 0 
                ? EmergentDisasterType.FlashFlood 
                : EmergentDisasterType.SeismicTremor;

            float chosenIntensity = 0.5f + (0.5f * (((hash >> 18) & 0xFF) / 255.0f));
            float durationSec = 45.0f + (45.0f * (((hash >> 26) & 0x3F) / 63.0f));

            TriggerDisaster(chosenType, chosenIntensity, durationSec, microTickIndex, baselineWaterY: 0.0f, peakWaterY: 8.0f);
        }
    }

    private void StepFlashFlood(float progress, float envelope)
    {
        // Water rises to peak and subsides
        float currentTargetWaterY = BaselineWaterLevelY + ((PeakWaterLevelY - BaselineWaterLevelY) * envelope * Intensity);
        float deltaY = currentTargetWaterY - FloodWaterLevelY;
        FloodSurgeVelocity = deltaY * 60.0f; // m/s
        FloodWaterLevelY = currentTargetWaterY;

        TremorAmplitude = 0.05f * envelope * Intensity; // Slight ground vibration from rushing torrent
        AcousticRumbleFrequencyHz = 12.0f;
        StructuralCollapseRiskModifier = 1.0f + (0.5f * envelope * Intensity); // Hydraulic scouring stress
        BarometricPressureKpa = BaselineBarometricKpa - ((BaselineBarometricKpa - SevereStormBarometricKpa) * envelope * Intensity);
    }

    private void StepSeismicTremor(float progress, float envelope, float maxAmplitude)
    {
        TremorAmplitude = maxAmplitude * envelope * Intensity;
        AcousticRumbleFrequencyHz = 4.0f + (14.0f * Intensity);
        StructuralCollapseRiskModifier = 1.0f + (TremorAmplitude * 3.5f); // High risk of cantilever shear
        FloodWaterLevelY = BaselineWaterLevelY;
        FloodSurgeVelocity = 0.0f;
        BarometricPressureKpa = BaselineBarometricKpa;
    }

    private void UpdateSeverity()
    {
        if (ActiveDisaster == EmergentDisasterType.None || !IsActive)
        {
            Severity = DisasterSeverity.Advisory;
            return;
        }

        float effectiveScale = Intensity * (TremorAmplitude > 0.0f ? TremorAmplitude : (FloodWaterLevelY - BaselineWaterLevelY) / Math.Max(1.0f, PeakWaterLevelY - BaselineWaterLevelY));

        if (effectiveScale >= 0.75f)
        {
            Severity = DisasterSeverity.Catastrophic;
        }
        else if (effectiveScale >= 0.50f)
        {
            Severity = DisasterSeverity.Critical;
        }
        else if (effectiveScale >= 0.25f)
        {
            Severity = DisasterSeverity.Warning;
        }
        else
        {
            Severity = DisasterSeverity.Advisory;
        }
    }
}
