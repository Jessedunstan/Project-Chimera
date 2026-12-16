using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Chimera.Core.Common;

namespace Chimera.Core.Physics.Hydrology;

/// <summary>
/// Single directional Gerstner wave component used in both Core 60Hz buoyancy and Godot shaders.
/// Blittable 32-byte struct.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public readonly record struct GerstnerWaveCascade(
    float DirX,
    float DirZ,
    float WavelengthMeters,
    float AmplitudeMeters,
    float SteepnessQ,
    float SpeedScale);

/// <summary>
/// Deterministic point sample of the spectral ocean surface at (worldX, worldZ, microTickIndex).
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public readonly record struct OceanWaveSample(
    Vector3 Displacement,
    Vector3 SurfaceNormal,
    Vector3 OrbitalVelocity,
    float JacobianFoam01,
    float CrestSss01);

/// <summary>
/// Weather-coupled sea-state parameters derived continuously from AtmosphericWeatherEngine + SliderIds.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public readonly record struct OceanWaveParameters(
    Vector2 WindDirection,
    float WindSpeedMs,
    float SignificantWaveHeightM,
    float SwellAmplitudeM,
    float Steepness01,
    float RogueSolitonAmplitudeM,
    float StormSurgeMeters,
    float ShoreShoalingFactor);

/// <summary>
/// Pure C# 60Hz Deterministic Spectral Ocean & Weather-Coupled Wave Engine.
/// Combines:
/// 1. Beaufort / JONSWAP fetch-limited significant wave height from live wind & barometric pressure drop.
/// 2. 8-cascade directional trochoidal Gerstner synthesis with clamped steepness (sum(Q*A*k) <= 0.95) preventing self-intersection.
/// 3. Finite-depth dispersion omega^2 = g * k * tanh(k * d) + subterranean cavern roof attenuation.
/// 4. Korteweg-de Vries (KdV) sech^2 rogue soliton wave packets for monumental storm swells.
/// Zero Godot references. Zero steady-state heap allocations.
/// </summary>
public sealed class SpectralOceanField
{
    public const float GravityMs2 = 9.81f;
    public const float StandardSeaLevelPressureHPa = 1013.25f;
    public const int CascadeCount = 8;

    private static readonly float[] RelativeDirectionsRad =
    {
        0.00f, 0.24f, -0.31f, 0.52f, -0.68f, 0.88f, -1.05f, 1.32f
    };

    private static readonly float[] WavelengthRatios =
    {
        1.00f, 0.64f, 0.43f, 0.29f, 0.19f, 0.12f, 0.075f, 0.045f
    };

    private static readonly float[] EnergyWeights =
    {
        0.34f, 0.22f, 0.15f, 0.10f, 0.07f, 0.05f, 0.04f, 0.03f
    };

    private readonly GerstnerWaveCascade[] _cascades = new GerstnerWaveCascade[CascadeCount];
    public OceanWaveParameters CurrentParameters { get; private set; }

    public SpectralOceanField()
    {
        UpdateFromWeather(
            new Vector3(2.5f, 0f, 0.5f),
            StandardSeaLevelPressureHPa,
            rainIntensity01: 0f,
            fetchKm: 12f,
            steepnessSlider: 0.45f,
            swellMultiplierSlider: 1.0f,
            rogueSolitonSlider: 0.0f,
            shoreShoalingFactor: 1.0f);
    }

    public ReadOnlySpan<GerstnerWaveCascade> Cascades => _cascades;

    /// <summary>
    /// Computes physically grounded sea-state parameters from live weather telemetry and SliderId values.
    /// Zero allocations.
    /// </summary>
    public static OceanWaveParameters ComputeParametersFromWeather(
        Vector3 windVelocityMs,
        float pressureHPa,
        float rainIntensity01,
        float fetchKm,
        float steepnessSlider,
        float swellMultiplierSlider,
        float rogueSolitonSlider,
        float shoreShoalingFactor = 1.0f)
    {
        float windSpeed = MathF.Sqrt(windVelocityMs.X * windVelocityMs.X + windVelocityMs.Z * windVelocityMs.Z);
        Vector2 windDir = windSpeed > 1e-4f
            ? new Vector2(windVelocityMs.X / windSpeed, windVelocityMs.Z / windSpeed)
            : new Vector2(1.0f, 0.0f);

        float clampedFetch = Math.Clamp(fetchKm, 0.01f, 50.0f);
        float pressureDrop = MathF.Max(0.0f, StandardSeaLevelPressureHPa - pressureHPa);

        // Fetch-limited JONSWAP / Beaufort scaling: H_s = 0.0246 * U^1.24 * F^0.33 + storm pressure & rain contribution
        float hs = 0.0246f * MathF.Pow(MathF.Max(0.5f, windSpeed), 1.24f) * MathF.Pow(clampedFetch, 0.33f);
        hs += 0.025f * pressureDrop + 0.35f * Math.Clamp(rainIntensity01, 0f, 1f);
        float swellAmp = Math.Clamp(hs * 0.5f * Math.Clamp(swellMultiplierSlider, 0.0f, 12.0f), 0.02f, 14.0f);

        float steepness = Math.Clamp(steepnessSlider * (0.55f + 0.45f * MathF.Min(1.0f, windSpeed / 18.0f)), 0.0f, 0.90f);
        float rogueAmp = Math.Clamp(rogueSolitonSlider, 0.0f, 1.0f) * MathF.Max(2.0f, swellAmp * 3.5f);
        float stormSurge = 0.01f * pressureDrop;

        return new OceanWaveParameters(
            WindDirection: windDir,
            WindSpeedMs: windSpeed,
            SignificantWaveHeightM: hs,
            SwellAmplitudeM: swellAmp,
            Steepness01: steepness,
            RogueSolitonAmplitudeM: rogueAmp,
            StormSurgeMeters: stormSurge,
            ShoreShoalingFactor: Math.Clamp(shoreShoalingFactor, 0.0f, 2.0f));
    }

    /// <summary>
    /// Updates the 8 directional Gerstner cascades from weather + sliders. Zero heap allocations.
    /// </summary>
    public void UpdateFromWeather(
        Vector3 windVelocityMs,
        float pressureHPa,
        float rainIntensity01,
        float fetchKm,
        float steepnessSlider,
        float swellMultiplierSlider,
        float rogueSolitonSlider,
        float shoreShoalingFactor = 1.0f)
    {
        var p = ComputeParametersFromWeather(
            windVelocityMs,
            pressureHPa,
            rainIntensity01,
            fetchKm,
            steepnessSlider,
            swellMultiplierSlider,
            rogueSolitonSlider,
            shoreShoalingFactor);
        CurrentParameters = p;

        float baseAngle = MathF.Atan2(p.WindDirection.Y, p.WindDirection.X);
        float dominantWavelength = Math.Clamp(14.0f + p.WindSpeedMs * 2.2f + p.SwellAmplitudeM * 5.0f, 12.0f, 140.0f);

        // First pass: assign amplitudes & wavelengths, accumulate total A*k to clamp Q against self-intersection
        float sumAk = 0.0f;
        for (int i = 0; i < CascadeCount; i++)
        {
            float wl = MathF.Max(2.5f, dominantWavelength * WavelengthRatios[i]);
            float amp = p.SwellAmplitudeM * EnergyWeights[i];
            float k = (2.0f * MathF.PI) / wl;
            sumAk += amp * k;
        }

        float maxSafeSumQAk = 0.92f;
        float qGlobalScale = sumAk > 1e-5f ? MathF.Min(1.0f, (maxSafeSumQAk * p.Steepness01) / (sumAk * p.Steepness01 + 1e-5f)) : 1.0f;
        if (sumAk * p.Steepness01 > maxSafeSumQAk)
        {
            qGlobalScale = maxSafeSumQAk / (sumAk * MathF.Max(1e-4f, p.Steepness01));
        }

        for (int i = 0; i < CascadeCount; i++)
        {
            float angle = baseAngle + RelativeDirectionsRad[i];
            float dx = MathF.Cos(angle);
            float dz = MathF.Sin(angle);
            float wl = MathF.Max(2.5f, dominantWavelength * WavelengthRatios[i]);
            float amp = p.SwellAmplitudeM * EnergyWeights[i];
            float k = (2.0f * MathF.PI) / wl;
            float q = (p.Steepness01 * qGlobalScale) / MathF.Max(0.05f, amp * k * CascadeCount);
            q = Math.Clamp(q, 0.0f, 0.90f / MathF.Max(1e-4f, amp * k * CascadeCount));

            _cascades[i] = new GerstnerWaveCascade(dx, dz, wl, amp, q, SpeedScale: 1.0f + i * 0.04f);
        }
    }

    /// <summary>
    /// Samples deterministic wave displacement, surface normal, orbital velocity, Jacobian foam, and crest SSS
    /// at world (x, z) and discrete 60Hz microTickIndex. Zero heap allocations.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public OceanWaveSample SampleSurface(
        float worldX,
        float worldZ,
        ulong microTickIndex,
        float waterDepthMeters = 60.0f,
        bool isUnderRoof = false)
    {
        float timeSec = microTickIndex * SimulationConstants.FixedMicroDeltaTime;
        float depth = MathF.Max(0.25f, waterDepthMeters);

        // Cavern/indoor roof damping keeps subterranean pools calm while open seas roll
        float roofAtten = isUnderRoof ? 0.015f : 1.0f;
        // Shallow-water amplitude damping (approaching shoreline)
        float depthAtten = Math.Clamp(depth / 12.0f, 0.12f, 1.0f);
        float ampFactor = roofAtten * depthAtten;

        Vector3 disp = new(0f, CurrentParameters.StormSurgeMeters * roofAtten, 0f);
        Vector3 tangentX = Vector3.UnitX;
        Vector3 tangentZ = Vector3.UnitZ;
        Vector3 orbitalVel = Vector3.Zero;
        float jacobianSum = 0.0f;

        for (int i = 0; i < CascadeCount; i++)
        {
            ref readonly var c = ref _cascades[i];
            float k = (2.0f * MathF.PI) / c.WavelengthMeters;
            float tanhKd = MathF.Tanh(MathF.Min(20.0f, k * depth));
            float omega = MathF.Sqrt(GravityMs2 * k * tanhKd) * c.SpeedScale;
            float a = c.AmplitudeMeters * ampFactor;
            float q = c.SteepnessQ;

            float phase = k * (c.DirX * worldX + c.DirZ * worldZ) - omega * timeSec;
            float cosP = MathF.Cos(phase);
            float sinP = MathF.Sin(phase);

            float qa = q * a;
            disp.X += qa * c.DirX * cosP;
            disp.Z += qa * c.DirZ * cosP;
            disp.Y += a * sinP;

            float qak = qa * k;
            float ak = a * k;

            tangentX.X -= qak * c.DirX * c.DirX * sinP;
            tangentX.Y += ak * c.DirX * cosP;
            tangentX.Z -= qak * c.DirX * c.DirZ * sinP;

            tangentZ.X -= qak * c.DirX * c.DirZ * sinP;
            tangentZ.Y += ak * c.DirZ * cosP;
            tangentZ.Z -= qak * c.DirZ * c.DirZ * sinP;

            orbitalVel.X += a * omega * c.DirX * sinP;
            orbitalVel.Z += a * omega * c.DirZ * sinP;
            orbitalVel.Y += a * omega * cosP;

            jacobianSum += qak * sinP;
        }

        // Traveling KdV sech^2 rogue soliton crest in deep open water (zero inside subterranean caverns)
        float rogueAmp = isUnderRoof
            ? 0.0f
            : CurrentParameters.RogueSolitonAmplitudeM * Math.Clamp((depth - 12.0f) / 48.0f, 0.0f, 1.0f);
        float rogueCrestBoost = 0.0f;
        if (rogueAmp > 0.05f)
        {
            float hRef = MathF.Max(20.0f, depth);
            float cSol = MathF.Sqrt(GravityMs2 * hRef) * (1.0f + rogueAmp / (2.0f * hRef));
            float proj = CurrentParameters.WindDirection.X * worldX + CurrentParameters.WindDirection.Y * worldZ;
            // Periodic wrapping corridor every 420m so rogue peaks recur naturally across infinite terrain
            float traveled = ((proj - cSol * timeSec) % 420.0f + 420.0f) % 420.0f - 210.0f;
            float widthScale = MathF.Sqrt(MathF.Min(0.025f, (3.0f * rogueAmp) / (4.0f * hRef * hRef * hRef + 1e-4f) + 0.0018f));
            float arg = Math.Clamp(widthScale * traveled, -12.0f, 12.0f);
            float coshArg = MathF.Cosh(arg);
            float sech2 = 1.0f / (coshArg * coshArg);
            float tanhArg = MathF.Tanh(arg);

            float eta = rogueAmp * sech2;
            float dEtaDProj = -2.0f * rogueAmp * widthScale * sech2 * tanhArg;
            disp.Y += eta;
            tangentX.Y += dEtaDProj * CurrentParameters.WindDirection.X;
            tangentZ.Y += dEtaDProj * CurrentParameters.WindDirection.Y;
            rogueCrestBoost = sech2;
        }

        Vector3 normal = Vector3.Cross(tangentZ, tangentX);
        float nLenSq = normal.LengthSquared();
        normal = nLenSq > 1e-8f ? normal / MathF.Sqrt(nLenSq) : Vector3.UnitY;
        if (normal.Y < 0f) normal = -normal;

        float jacobian = 1.0f - jacobianSum;
        float shoreBreak = (depth < 3.5f && !isUnderRoof)
            ? CurrentParameters.ShoreShoalingFactor * Math.Clamp((3.5f - depth) / 3.5f, 0.0f, 1.0f) * 0.65f
            : 0.0f;
        float crestFoam = Math.Clamp((0.45f - jacobian) / 0.35f, 0.0f, 1.0f);
        float foam01 = Math.Clamp(MathF.Max(crestFoam, rogueCrestBoost * 0.85f) + shoreBreak, 0.0f, 1.0f);

        float crestSss = Math.Clamp((disp.Y / MathF.Max(0.4f, CurrentParameters.SwellAmplitudeM + rogueAmp * 0.5f)) * 0.5f + 0.25f, 0.0f, 1.0f);

        return new OceanWaveSample(disp, normal, orbitalVel, foam01, crestSss);
    }
}
