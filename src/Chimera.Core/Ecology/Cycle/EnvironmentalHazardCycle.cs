using System;
using Chimera.Core.MathEngine;

namespace Chimera.Core.Ecology.Cycle;

/// <summary>
/// Continuous environmental hazard simulation covering rain cycles, flood accumulation, and seasonal pressure.
/// Operates on fixed 1 Hz discrete simulation ticks, with macro seasonal cycles on macro ticks.
/// </summary>
public sealed class EnvironmentalHazardCycle
{
    public const int DefaultCycleDurationSeconds = 600; // 10 minutes (within 400s - 800s specification)
    public const int WarningLeadTimeSeconds = 120;       // Tremor warning at T - 120s
    public const int FloodOnsetDurationSeconds = 30;     // Flood accumulation from T to T + 30s

    public int CycleDurationSeconds { get; private set; }
    public int CurrentCycleTimerSeconds { get; private set; }
    public ulong TotalCompletedCycles { get; private set; }

    public RainHazardPhase CurrentPhase { get; private set; }
    public float TremorIntensity { get; private set; }
    public float LightDarkeningFactor { get; private set; }
    public float FloodLevelMeters { get; private set; }
    public float KineticCrushForceNewtons { get; private set; }
    public bool SheltersLocked { get; private set; }

    /// <summary>The storm water budget (the storm mode of <see cref="StepStormTick"/>): built up by cloud water, spent by the downpour.</summary>
    public float StormWaterBudget { get; private set; }

    // Seasonal macro properties
    public float AmbientTemperatureKelvin { get; private set; } = 293.15f; // 20 C
    public float SeasonalScarcityFactor { get; private set; } = 0.0f;     // 0.0 = abundance, 1.0 = severe winter scarcity
    public float SeasonalHypothermiaRate { get; private set; } = 0.0f;

    public EnvironmentalHazardCycle(int cycleDurationSeconds = DefaultCycleDurationSeconds)
    {
        CycleDurationSeconds = Math.Clamp(cycleDurationSeconds, 400, 800);
        CurrentCycleTimerSeconds = 0;
        CurrentPhase = RainHazardPhase.Clear;
    }

    /// <summary>
    /// Discrete 1 Hz simulation tick update.
    /// Evaluates hazard phases, tremor warnings, flood accumulation, and lethal crushing downpour forces.
    /// </summary>
    public void StepSimulationTick(ulong simulationTickIndex)
    {
        CurrentCycleTimerSeconds++;

        int warningStart = Math.Max(0, CycleDurationSeconds - WarningLeadTimeSeconds);
        int floodStart = CycleDurationSeconds;
        int lethalStart = CycleDurationSeconds + FloodOnsetDurationSeconds;

        if (CurrentCycleTimerSeconds < warningStart)
        {
            CurrentPhase = RainHazardPhase.Clear;
            TremorIntensity = 0.0f;
            LightDarkeningFactor = 0.0f;
            FloodLevelMeters = 0.0f;
            KineticCrushForceNewtons = 0.0f;
            SheltersLocked = false;
        }
        else if (CurrentCycleTimerSeconds < floodStart)
        {
            CurrentPhase = RainHazardPhase.PrecycleTremor;
            float progress = (float)(CurrentCycleTimerSeconds - warningStart) / WarningLeadTimeSeconds;
            TremorIntensity = ContinuousCurves.SmoothStep(0.0f, 1.0f, progress);
            LightDarkeningFactor = TremorIntensity * 0.85f;
            FloodLevelMeters = 0.0f;
            KineticCrushForceNewtons = 0.0f;
            SheltersLocked = false;
        }
        else if (CurrentCycleTimerSeconds < lethalStart)
        {
            CurrentPhase = RainHazardPhase.WaterAccumulation;
            float floodProgress = (float)(CurrentCycleTimerSeconds - floodStart) / FloodOnsetDurationSeconds;
            TremorIntensity = 1.0f;
            LightDarkeningFactor = 0.85f + (0.15f * floodProgress);
            FloodLevelMeters = floodProgress * 3.5f; // Rising water level
            KineticCrushForceNewtons = floodProgress * 1500.0f; // Light falling drizzle force
            SheltersLocked = floodProgress >= 0.7f; // Shelters lock down just before lethal rain
        }
        else
        {
            CurrentPhase = RainHazardPhase.LethalDownpour;
            TremorIntensity = 1.0f;
            LightDarkeningFactor = 1.0f;
            int lethalSeconds = CurrentCycleTimerSeconds - lethalStart;
            FloodLevelMeters = 3.5f + MathF.Min(15.0f, lethalSeconds * 0.25f);
            // Catastrophic kinetic impact crushing force (>10 kN)
            KineticCrushForceNewtons = 15000.0f + (lethalSeconds * 200.0f);
            SheltersLocked = true;
        }
    }

    /// <summary>
    /// The storm mode of the 1 Hz tick (beside the timer path of <see cref="StepSimulationTick"/>). The state of the
    /// weather starts and ends a hazard, not a clock:
    /// Clear: cloud water above the threshold builds up the storm water budget; the precycle starts when the budget
    /// reaches the start budget. The precycle and the water accumulation run as in the timer path and build up more.
    /// LethalDownpour: the budget drains; when it is spent, the cycle ends (<see cref="ResetCycle"/>) and is Clear again.
    /// Deterministic for the same inputs, and it does not allocate.
    /// </summary>
    public void StepStormTick(ulong simulationTickIndex, float cloudWater01, in StormWaterSettings settings)
    {
        float cloud = Math.Clamp(cloudWater01, 0.0f, 1.0f);
        float buildUp = cloud > settings.CloudThreshold01 ? settings.BuildUpPerSecond * cloud : 0.0f;

        if (CurrentPhase == RainHazardPhase.Clear)
        {
            StormWaterBudget = MathF.Min(settings.MaxBudget, StormWaterBudget + buildUp);
            if (StormWaterBudget < settings.StartBudget) return; // the timer does not run while the sky is clear
            CurrentCycleTimerSeconds = Math.Max(0, CycleDurationSeconds - WarningLeadTimeSeconds - 1);
            StepSimulationTick(simulationTickIndex); // enters PrecycleTremor
            return;
        }

        if (CurrentPhase != RainHazardPhase.LethalDownpour)
        {
            StormWaterBudget = MathF.Min(settings.MaxBudget, StormWaterBudget + buildUp);
            StepSimulationTick(simulationTickIndex);
            return;
        }

        StormWaterBudget -= settings.DrainPerSecond;
        if (StormWaterBudget <= 0.0f)
        {
            ResetCycle(CycleDurationSeconds); // the natural end: the storm water is spent
            return;
        }
        StepSimulationTick(simulationTickIndex);
    }

    /// <summary>
    /// A command (for example the /hazard chat command) moves the cycle to its next phase now. The storm water budget is
    /// at least the start budget after it, so that a forced storm has a real downpour in the storm mode and does not end
    /// on the next tick for want of water.
    /// </summary>
    /// <summary>
    /// True while the cloud signal is static (it did not change in the last window of
    /// <see cref="StormWaterSettings.StaticWindowSeconds"/>): then the old timer starts each storm. True at the start,
    /// until a window shows a change.
    /// </summary>
    public bool UsesTimerFallback { get; private set; } = true;
    private float _cloudWindowMin = float.MaxValue;
    private float _cloudWindowMax = float.MinValue;
    private int _cloudWindowSeconds;

    /// <summary>
    /// 1 Hz step that the game uses. When the cloud signal changes, it is the storm mode (<see cref="StepStormTick"/>).
    /// When the cloud signal is static, no budget can build up from it, so the old timer starts each storm
    /// (<see cref="StepSimulationTick"/>, one cycle of <see cref="CycleDurationSeconds"/>), and the downpour has the
    /// start budget and ends when it is spent (the natural end).
    /// </summary>
    public void StepWeatherTick(ulong simulationTickIndex, float cloudWater01, in StormWaterSettings settings)
    {
        float cloud = Math.Clamp(cloudWater01, 0.0f, 1.0f);
        _cloudWindowMin = MathF.Min(_cloudWindowMin, cloud);
        _cloudWindowMax = MathF.Max(_cloudWindowMax, cloud);
        if (++_cloudWindowSeconds >= settings.StaticWindowSeconds)
        {
            UsesTimerFallback = _cloudWindowMax - _cloudWindowMin <= 0.0f;
            _cloudWindowMin = float.MaxValue;
            _cloudWindowMax = float.MinValue;
            _cloudWindowSeconds = 0;
        }

        if (!UsesTimerFallback)
        {
            StepStormTick(simulationTickIndex, cloud, in settings);
            return;
        }
        if (CurrentPhase != RainHazardPhase.LethalDownpour)
        {
            StepSimulationTick(simulationTickIndex);
            if (CurrentPhase == RainHazardPhase.LethalDownpour) StormWaterBudget = MathF.Max(StormWaterBudget, settings.StartBudget);
            return;
        }
        StormWaterBudget -= settings.DrainPerSecond;
        if (StormWaterBudget <= 0.0f)
        {
            ResetCycle(CycleDurationSeconds); // the natural end: the storm water is spent
            return;
        }
        StepSimulationTick(simulationTickIndex);
    }

    public void ForceNextPhase(ulong simulationTickIndex, in StormWaterSettings settings)
    {
        if (CurrentPhase == RainHazardPhase.LethalDownpour) return;
        var start = CurrentPhase;
        int limit = (CycleDurationSeconds * 2) + 1; // more than one full cycle: the loop always ends
        for (int s = 0; s < limit && CurrentPhase == start; s++)
        {
            StepSimulationTick(simulationTickIndex);
        }
        StormWaterBudget = MathF.Max(StormWaterBudget, settings.StartBudget);
    }

    /// <summary>
    /// Macro-tick execution for seasonal cycles (e.g. 1 macro tick per season or multi-cycle epoch).
    /// </summary>
    public void StepMacroTick(ulong macroTickIndex)
    {
        // 4-season sinusoidal temperature and resource oscillation
        float seasonalPhase = (float)(macroTickIndex % 4UL) / 4.0f * MathF.Tau;
        float tempDelta = MathF.Sin(seasonalPhase) * 15.0f; // -15 K (winter) to +15 K (summer)
        AmbientTemperatureKelvin = 293.15f + tempDelta;

        // Winter incurs food scarcity and hypothermia exposure
        if (AmbientTemperatureKelvin < 283.15f) // < 10 C
        {
            float coldSeverity = (283.15f - AmbientTemperatureKelvin) / 15.0f;
            SeasonalScarcityFactor = Math.Clamp(coldSeverity * 0.7f, 0.0f, 0.85f);
            SeasonalHypothermiaRate = Math.Clamp(coldSeverity * 0.05f, 0.0f, 0.1f);
        }
        else
        {
            SeasonalScarcityFactor = 0.0f;
            SeasonalHypothermiaRate = 0.0f;
        }
    }

    /// <summary>
    /// Resets the cycle after hibernation, picking a new deterministic cycle duration.
    /// </summary>
    public void ResetCycle(int newDurationSeconds = DefaultCycleDurationSeconds)
    {
        CycleDurationSeconds = Math.Clamp(newDurationSeconds, 400, 800);
        CurrentCycleTimerSeconds = 0;
        CurrentPhase = RainHazardPhase.Clear;
        TremorIntensity = 0.0f;
        LightDarkeningFactor = 0.0f;
        FloodLevelMeters = 0.0f;
        KineticCrushForceNewtons = 0.0f;
        SheltersLocked = false;
        StormWaterBudget = 0.0f;
        TotalCompletedCycles++;
    }
}

/// <summary>Storm water budget parameters from the slider bank (sliders 799 to 803).</summary>
public readonly struct StormWaterSettings
{
    /// <summary>Budget units per second for each unit of cloud water (0 to 1) above the threshold.</summary>
    public float BuildUpPerSecond { get; }
    /// <summary>Budget units that the lethal downpour spends each second.</summary>
    public float DrainPerSecond { get; }
    /// <summary>The cloud water (0 to 1) above which the budget builds up.</summary>
    public float CloudThreshold01 { get; }
    /// <summary>The budget at which the precycle starts.</summary>
    public float StartBudget { get; }
    /// <summary>The largest budget.</summary>
    public float MaxBudget { get; }
    /// <summary>Seconds of cloud signal with no change after which the old timer starts the storms.</summary>
    public int StaticWindowSeconds { get; }

    public StormWaterSettings(float buildUpPerSecond, float drainPerSecond, float cloudThreshold01, float startBudget, float maxBudget, int staticWindowSeconds = 300)
    {
        StaticWindowSeconds = Math.Max(1, staticWindowSeconds);
        BuildUpPerSecond = MathF.Max(0.0f, buildUpPerSecond);
        DrainPerSecond = MathF.Max(1e-3f, drainPerSecond);
        CloudThreshold01 = Math.Clamp(cloudThreshold01, 0.0f, 1.0f);
        StartBudget = MathF.Max(1e-3f, startBudget);
        MaxBudget = MathF.Max(StartBudget, maxBudget);
    }

    public static StormWaterSettings FromBank(ContinuousParameterBank bank)
    {
        ArgumentNullException.ThrowIfNull(bank);
        return new StormWaterSettings(
            bank.GetSliderValue(SliderId.EcologyStormBuildUpRate),
            bank.GetSliderValue(SliderId.EcologyStormDrainRate),
            bank.GetSliderValue(SliderId.EcologyStormCloudThreshold),
            bank.GetSliderValue(SliderId.EcologyStormStartBudget),
            bank.GetSliderValue(SliderId.EcologyStormMaxBudget),
            (int)MathF.Round(bank.GetSliderValue(SliderId.EcologyStormStaticWindowSeconds)));
    }
}
