using System;
using System.Runtime.CompilerServices;

namespace Chimera.Staging.CavernAcousticReverb;

/// <summary>
/// Continuous Parametric Acoustic Reverberation & RT60 Impulse Profiling Engine.
/// Derives real-time spatial audio DSP parameters (Sabine/Eyring RT60 decay, early reflection delay,
/// wet/dry mix, and high-frequency damping) directly from discrete 3D voxel cavern geometry.
/// Guarantees 0-byte steady-state GC allocation across 60Hz discrete ticks.
/// </summary>
public static class CavernReverbImpulseEngine
{
    public const float ReferenceMetricFactor = 0.161f; // Standard metric Sabine constant

    /// <summary>
    /// Computes acoustic reverberation parameters from a spatial cavern sample.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void ComputeReverb(
        in CavernAcousticSampleRecord sample,
        out CavernReverbParameters reverb)
    {
        reverb = default;

        float volume = Math.Max(1.0f, sample.AirVolumeCubicMeters);
        float surfaceArea = Math.Max(1.0f, sample.ExposedSurfaceAreaSqMeters);
        float alpha = Math.Clamp(sample.MeanAbsorptionCoefficient, 0.005f, 0.95f);
        float tempK = Math.Max(200.0f, sample.AirTemperatureKelvin);

        // Speed of sound derived continuously from air temperature
        float speedOfSound = 331.3f * MathF.Sqrt(tempK / 273.15f);

        // 1. Reverberation Time (RT60) Evaluation
        float rt60;
        byte eyringUsed = 0;

        if (alpha < 0.20f)
        {
            // Sabine Equation for reflective vaulted stone halls: RT60 = (0.161 * V) / (A * alpha)
            rt60 = (ReferenceMetricFactor * volume) / (surfaceArea * alpha);
        }
        else
        {
            // Eyring-Norris Equation for deadening fungal/soil tunnels: RT60 = (0.161 * V) / (-A * ln(1 - alpha))
            eyringUsed = 1;
            float lnTerm = -MathF.Log(1.0f - alpha);
            rt60 = (ReferenceMetricFactor * volume) / (surfaceArea * lnTerm);
        }

        // Clamp RT60 to physical bounds: 0.1s (tight closet) to 12.0s (massive subterranean abyss)
        rt60 = Math.Clamp(rt60, 0.08f, 12.0f);

        // 2. Initial Time Delay Gap (ITDG) / Early Reflection Delay in milliseconds
        // t_early = (2 * mean_wall_distance) / c * 1000ms
        float meanDist = Math.Max(0.5f, sample.MeanWallDistanceMeters);
        float itdgMs = (2.0f * meanDist / speedOfSound) * 1000.0f;
        itdgMs = Math.Clamp(itdgMs, 2.0f, 150.0f);

        // 3. Wet Mix Ratio (0.0 = completely dry, 1.0 = fully reverberant)
        // Scaled with cavern volume and reflective efficiency
        float volumeScale = MathF.Sqrt(volume) / 25.0f;
        float wetMix = Math.Clamp(volumeScale * (1.0f - alpha * 0.8f), 0.04f, 0.85f);

        // 4. Low-Pass Filter Damping Cutoff (Hz)
        // High frequencies absorb faster in porous fungal mats or moist silt
        float cutoffHz = 18000.0f * (1.0f - 0.72f * alpha);
        cutoffHz = Math.Clamp(cutoffHz, 1500.0f, 18000.0f);

        // 5. Clarity Index C80 (dB): ratio of early energy (<80ms) to late reverberation energy
        // High positive values (>10dB) = high clarity, negative values (<0dB) = reverberant wash
        float c80 = Math.Clamp(14.0f - 3.2f * rt60, -8.0f, 22.0f);

        reverb.ReverberationTimeRt60Sec = rt60;
        reverb.EarlyReflectionDelayMs = itdgMs;
        reverb.WetMixRatio = wetMix;
        reverb.LowPassCutoffHz = cutoffHz;
        reverb.ClarityIndexC80Db = c80;
        reverb.IsValid = 1;
        reverb.IsEyringModelUsed = eyringUsed;
    }
}
