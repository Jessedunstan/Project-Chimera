using System;
using System.Numerics;
using Chimera.Core.Ecology.Cycle;
using Chimera.Core.Voxels;

namespace Chimera.Core.Ecology.Hazards;

/// <summary>
/// Full-fidelity simulation of catastrophic diluvian rain hazard cycles.
/// Simulates barometric pressure drop, micro-seismic tremors, surface flood accumulation,
/// and crushing kinetic impact forces (>15,000 N) on unshielded voxel entities.
/// 60Hz discrete tick determinism with zero steady-state heap allocations.
/// </summary>
public sealed class DiluvianRainHazardEngine
{
    public const ulong DefaultCycleDurationTicks = 36000UL; // 600s = 10 minutes @ 60Hz
    public const float BaselineBarometricKpa = 101.325f;
    public const float StormBarometricKpa = 88.5f;
    public const float TerminalCrushForceNewtons = 18500.0f;

    public ulong CycleDurationTicks { get; set; } = DefaultCycleDurationTicks;
    public ulong CurrentCycleTick { get; private set; }
    public RainHazardPhase CurrentPhase { get; private set; } = RainHazardPhase.Clear;

    public float CycleProgress { get; private set; }
    public float BarometricPressureKpa { get; private set; } = BaselineBarometricKpa;
    public float TremorIntensity { get; private set; }
    public float RainIntensity { get; private set; }
    public float FloodWaterDepth { get; private set; }
    public bool SheltersLocked { get; private set; }

    /// <summary>
    /// Executes a discrete 60Hz micro-tick simulation step.
    /// </summary>
    public void StepMicroTick(ulong microTickIndex)
    {
        CurrentCycleTick = microTickIndex % CycleDurationTicks;
        CycleProgress = (float)CurrentCycleTick / CycleDurationTicks;

        if (CycleProgress < 0.70f)
        {
            CurrentPhase = RainHazardPhase.Clear;
            BarometricPressureKpa = BaselineBarometricKpa;
            TremorIntensity = 0.0f;
            RainIntensity = 0.0f;
            FloodWaterDepth = 0.0f;
            SheltersLocked = false;
        }
        else if (CycleProgress < 0.85f)
        {
            CurrentPhase = RainHazardPhase.PrecycleTremor;
            float t = (CycleProgress - 0.70f) / 0.15f;
            BarometricPressureKpa = MathF.Max(StormBarometricKpa, BaselineBarometricKpa - (t * 8.0f));
            TremorIntensity = t * 0.40f;
            RainIntensity = 0.0f;
            FloodWaterDepth = 0.0f;
            SheltersLocked = false;
        }
        else if (CycleProgress < 0.95f)
        {
            CurrentPhase = RainHazardPhase.WaterAccumulation;
            float t = (CycleProgress - 0.85f) / 0.10f;
            BarometricPressureKpa = MathF.Max(StormBarometricKpa, 93.3f - (t * 4.0f));
            TremorIntensity = 0.40f + (t * 0.40f);
            RainIntensity = t * 0.50f;
            FloodWaterDepth = t * 1.5f; // Up to 1.5 voxel blocks of standing water
            SheltersLocked = false;
        }
        else
        {
            CurrentPhase = RainHazardPhase.LethalDownpour;
            float t = (CycleProgress - 0.95f) / 0.05f;
            BarometricPressureKpa = StormBarometricKpa;
            TremorIntensity = 0.80f + (t * 0.20f);
            RainIntensity = 0.50f + (t * 0.50f);
            FloodWaterDepth = 1.5f + (t * 3.0f);
            SheltersLocked = true; // Blast doors seal
        }
    }

    /// <summary>
    /// Evaluates hydraulic impact force on a creature at <paramref name="position"/>.
    /// If an overhead solid voxel ceiling exists, force is 0.0 N (creature is sheltered).
    /// If exposed to lethal downpour, returns up to 18,500 N crushing force.
    /// </summary>
    public float CalculateHydraulicCrushForce(Vector3 position, IVoxelVolume? volume)
    {
        if (CurrentPhase != RainHazardPhase.LethalDownpour || RainIntensity <= 0.1f)
        {
            return 0.0f;
        }

        // Check for solid overhead roof
        if (volume != null)
        {
            int blockX = (int)MathF.Floor(position.X);
            int startY = (int)MathF.Floor(position.Y) + 2;
            int blockZ = (int)MathF.Floor(position.Z);

            for (int y = startY; y < startY + 32; y++)
            {
                if (volume.GetVoxel(blockX, y, blockZ).IsSolid)
                {
                    // Protected by solid voxel roof
                    return 0.0f;
                }
            }
        }

        // Unshielded exposure to lethal hydraulic downpour
        return TerminalCrushForceNewtons * RainIntensity;
    }

    /// <summary>
    /// Synchronizes this 60 Hz hazard engine with an authoritative <see cref="EnvironmentalHazardCycle"/>
    /// so weather-driven storm budgets, manual phase advances, and natural storm endings produce
    /// continuous 60 Hz tremor, barometric pressure, rain intensity, and crush-force telemetry
    /// with zero heap allocations.
    /// </summary>
    public void SyncFromHazardCycle(EnvironmentalHazardCycle cycle, ulong microTickIndex)
    {
        ArgumentNullException.ThrowIfNull(cycle);

        ulong durationSecs = (ulong)Math.Max(1, cycle.CycleDurationSeconds);
        CycleDurationTicks = durationSecs * 60UL;
        CurrentCycleTick = Math.Min(CycleDurationTicks, ((ulong)Math.Max(0, cycle.CurrentCycleTimerSeconds) * 60UL) + (microTickIndex % 60UL));
        CycleProgress = Math.Clamp((float)CurrentCycleTick / Math.Max(1UL, CycleDurationTicks), 0.0f, 1.0f);
        CurrentPhase = cycle.CurrentPhase;
        SheltersLocked = cycle.SheltersLocked;

        switch (cycle.CurrentPhase)
        {
            case RainHazardPhase.Clear:
                BarometricPressureKpa = BaselineBarometricKpa;
                TremorIntensity = 0.0f;
                RainIntensity = 0.0f;
                FloodWaterDepth = 0.0f;
                SheltersLocked = false;
                break;

            case RainHazardPhase.PrecycleTremor:
            {
                float baseTremor = Math.Clamp(MathF.Max(0.05f, cycle.TremorIntensity), 0.0f, 1.0f);
                float microPulse = 0.90f + (0.10f * MathF.Sin(microTickIndex * 0.25f));
                BarometricPressureKpa = MathF.Max(StormBarometricKpa, BaselineBarometricKpa - (baseTremor * 8.0f));
                TremorIntensity = Math.Clamp(baseTremor * microPulse, 0.0f, 1.0f);
                RainIntensity = 0.0f;
                FloodWaterDepth = MathF.Max(0.0f, cycle.FloodLevelMeters);
                break;
            }

            case RainHazardPhase.WaterAccumulation:
            {
                float accumProgress = Math.Clamp(cycle.FloodLevelMeters / 3.5f, 0.0f, 1.0f);
                float baseTremor = Math.Clamp(MathF.Max(0.60f, cycle.TremorIntensity), 0.0f, 1.0f);
                float microPulse = 0.92f + (0.08f * MathF.Sin(microTickIndex * 0.42f));
                BarometricPressureKpa = MathF.Max(StormBarometricKpa, 93.3f - (accumProgress * 4.0f));
                TremorIntensity = Math.Clamp(baseTremor * microPulse, 0.0f, 1.0f);
                RainIntensity = Math.Clamp(MathF.Max(0.15f, accumProgress * 0.50f), 0.0f, 0.50f);
                FloodWaterDepth = MathF.Max(0.0f, cycle.FloodLevelMeters);
                break;
            }

            case RainHazardPhase.LethalDownpour:
            {
                float microPulse = 0.85f + (0.15f * (0.5f + (0.5f * MathF.Sin(microTickIndex * 0.53f))));
                BarometricPressureKpa = StormBarometricKpa;
                TremorIntensity = Math.Clamp(microPulse, 0.0f, 1.0f);
                RainIntensity = Math.Clamp(MathF.Max(0.85f, cycle.KineticCrushForceNewtons / TerminalCrushForceNewtons), 0.50f, 1.0f);
                FloodWaterDepth = MathF.Max(1.5f, cycle.FloodLevelMeters);
                SheltersLocked = true;
                break;
            }

            case RainHazardPhase.ShelterHibernation:
                BarometricPressureKpa = StormBarometricKpa;
                TremorIntensity = 0.0f;
                RainIntensity = 0.0f;
                FloodWaterDepth = MathF.Max(0.0f, cycle.FloodLevelMeters);
                SheltersLocked = true;
                break;
        }
    }

    /// <summary>
    /// Force reset the cycle to starting calm phase.
    /// </summary>
    public void ResetCycle()
    {
        CurrentCycleTick = 0;
        CycleProgress = 0.0f;
        CurrentPhase = RainHazardPhase.Clear;
        BarometricPressureKpa = BaselineBarometricKpa;
        TremorIntensity = 0.0f;
        RainIntensity = 0.0f;
        FloodWaterDepth = 0.0f;
        SheltersLocked = false;
    }
}
