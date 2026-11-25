// ============================================================================
// Project Chimera: Emergent Voxel Sandbox & Simulation Engine
// Subsystem: Chimera.Core.Macro.Acoustics
// File: SubterraneanAcousticResonanceEngine.cs
// Purpose: Subterranean Acoustic Resonance & Seismic Cavern Echoes.
//          Models Sabine reverberation (RT60), Helmholtz cavern resonance,
//          rock surface acoustic absorption, and seismic echo delay
//          with 0-byte steady-state GC allocation across 60Hz discrete ticks.
// ============================================================================

using System;
using System.Numerics;
using System.Runtime.InteropServices;
using Chimera.Core.Macro.Materials;

namespace Chimera.Core.Macro.Acoustics
{
    /// <summary>
    /// Blittable unmanaged record tracking cavern chamber acoustic resonance,
    /// Sabine reverberation time (RT60), Helmholtz cavity frequencies, and seismic echo delays.
    /// Pack = 4, 44 bytes exact.
    /// </summary>
    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    public struct SubterraneanAcousticResonanceState
    {
        /// <summary>3D world coordinate center of the resonant cavern chamber.</summary>
        public Vector3 ChamberCenter;              // 12 bytes

        /// <summary>Enclosed air volume of the cavern chamber in cubic meters (m³).</summary>
        public float ChamberVolumeM3;              // 4 bytes

        /// <summary>Total boundary surface area of surrounding rock walls in square meters (m²).</summary>
        public float BoundaryAreaM2;               // 4 bytes

        /// <summary>Effective acoustic absorption coefficient (0.015 for solid rock to 0.15 for porous soil).</summary>
        public float EffectiveAbsorptionAlpha;     // 4 bytes

        /// <summary>Sabine reverberation time in seconds (RT60: time for sound energy to drop 60 dB).</summary>
        public float ReverberationTimeRt60Sec;     // 4 bytes

        /// <summary>Helmholtz acoustic cavity resonance frequency in Hertz (Hz).</summary>
        public float HelmholtzResonanceHz;         // 4 bytes

        /// <summary>Distance to nearest reflective cavern rock boundary wall in meters (m).</summary>
        public float NearestBoundaryDistanceM;     // 4 bytes

        /// <summary>Seismic round-trip acoustic echo delay time in milliseconds (ms).</summary>
        public float EchoDelayMs;                  // 4 bytes

        /// <summary>Dominant boundary wall material (e.g. RockGranite, RockBasalt, RockLimestone).</summary>
        public MaterialId DominantRockMaterial;    // 2 bytes

        /// <summary>1 if cavern chamber is actively in standing-wave resonance, 0 if quiet.</summary>
        public byte IsResonating;                  // 1 byte

        private byte _pad0;                        // 1 byte (Total = 44 bytes)

        public readonly bool IsActive => IsResonating == 1;
        public readonly bool IsDeepCavern => ChamberVolumeM3 > 500.0f && ReverberationTimeRt60Sec > 2.5f;
    }

    /// <summary>
    /// Pure C# Subterranean Acoustic Resonance & Seismic Echo Engine.
    /// Evaluates room acoustics, Sabine reverberation times, cavity standing waves,
    /// and boundary echo delays with zero steady-state heap allocations.
    /// </summary>
    public static class SubterraneanAcousticResonanceEngine
    {
        public const float SpeedOfSoundAirMps = 343.2f;       // Speed of sound in 20°C subterranean air
        public const float DefaultRockAbsorption = 0.02f;     // Solid granite/basalt rock boundary absorption
        public const float DefaultSoilAbsorption = 0.12f;     // Loose soil/silt boundary absorption
        public const float DefaultCavernVolumeM3 = 1250.0f;   // 1,250 m³ medium cavern chamber
        public const float DefaultBoundaryAreaM2 = 750.0f;    // 750 m² rock boundary area

        /// <summary>
        /// Creates a default initialized cavern acoustic resonance state.
        /// </summary>
        public static SubterraneanAcousticResonanceState CreateChamber(
            Vector3 center,
            float volumeM3 = DefaultCavernVolumeM3,
            float boundaryAreaM2 = DefaultBoundaryAreaM2,
            float nearestWallDistanceM = 18.0f,
            float throatAreaM2 = 6.0f,
            float throatNeckLengthM = 4.0f,
            MaterialId rockMaterial = MaterialId.RockGranite)
        {
            float alpha = rockMaterial == MaterialId.SoilLoam || rockMaterial == MaterialId.SoilSilt
                ? DefaultSoilAbsorption
                : DefaultRockAbsorption;

            float rt60 = CalculateSabineRt60(volumeM3, boundaryAreaM2, alpha);
            float helmholtzHz = CalculateHelmholtzFrequency(throatAreaM2, volumeM3, throatNeckLengthM);
            float echoMs = (2.0f * nearestWallDistanceM / SpeedOfSoundAirMps) * 1000.0f;

            return new SubterraneanAcousticResonanceState
            {
                ChamberCenter = center,
                ChamberVolumeM3 = volumeM3,
                BoundaryAreaM2 = boundaryAreaM2,
                EffectiveAbsorptionAlpha = alpha,
                ReverberationTimeRt60Sec = rt60,
                HelmholtzResonanceHz = helmholtzHz,
                NearestBoundaryDistanceM = nearestWallDistanceM,
                EchoDelayMs = echoMs,
                DominantRockMaterial = rockMaterial,
                IsResonating = 1
            };
        }

        /// <summary>
        /// Computes Sabine reverberation time: RT60 = (0.161 * V) / (A * alpha).
        /// </summary>
        public static float CalculateSabineRt60(float volumeM3, float boundaryAreaM2, float alpha)
        {
            if (boundaryAreaM2 <= 0.01f || alpha <= 0.001f) return 10.0f;
            float totalAbsorption = boundaryAreaM2 * alpha;
            return (0.161f * volumeM3) / totalAbsorption;
        }

        /// <summary>
        /// Computes Helmholtz cavity resonance frequency: f_H = (c / 2*pi) * sqrt(S / (V * L_eff)).
        /// </summary>
        public static float CalculateHelmholtzFrequency(float throatAreaM2, float chamberVolumeM3, float neckLengthM)
        {
            if (throatAreaM2 <= 0.01f || chamberVolumeM3 <= 0.1f) return 12.0f;
            float radius = MathF.Sqrt(throatAreaM2 / MathF.PI);
            float effectiveNeck = neckLengthM + (0.6f * radius);
            if (effectiveNeck <= 0.01f) effectiveNeck = 0.5f;

            float term = throatAreaM2 / (chamberVolumeM3 * effectiveNeck);
            return (SpeedOfSoundAirMps / (2.0f * MathF.PI)) * MathF.Sqrt(term);
        }

        /// <summary>
        /// Evaluates acoustic reverberation decay, standing wave excitation, and echo delays
        /// across a discrete 60Hz simulation step.
        /// </summary>
        public static void StepAcousticKinetics(
            ref SubterraneanAcousticResonanceState state,
            float excitationEnergyDecibels,
            float dtSeconds = 0.01666667f)
        {
            // Recalculate round-trip echo delay
            state.EchoDelayMs = (2.0f * state.NearestBoundaryDistanceM / SpeedOfSoundAirMps) * 1000.0f;

            // Recalculate Sabine RT60
            state.ReverberationTimeRt60Sec = CalculateSabineRt60(
                state.ChamberVolumeM3,
                state.BoundaryAreaM2,
                state.EffectiveAbsorptionAlpha);

            // Standing wave excitation trigger
            if (excitationEnergyDecibels >= 65.0f)
            {
                state.IsResonating = 1;
            }
            else if (excitationEnergyDecibels < 30.0f)
            {
                state.IsResonating = 0;
            }
        }
    }
}
