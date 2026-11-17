using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Chimera.Core.Voxels;

namespace Chimera.Staging.HypergraphGenetics;

/// <summary>
/// Unmanaged 32-byte perception evaluation result across visual, seismic-acoustic, and infrared bands.
/// Strictly 0-byte GC allocation, pure C# (Law I & Law XI).
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct PhenotypicSensoryReading : IEquatable<PhenotypicSensoryReading>
{
    public float VisualPerceptionStrength;    // 0.0 to 1.0 (attenuated by darkness & ocular acuity)
    public float SeismicVibrationStrength;   // 0.0 to 1.0 (acoustic wave / rock tremor amplitude)
    public float InfraredThermalStrength;     // 0.0 to 1.0 (thermal pit organ flux from hot magma/bodies)
    public float EcholocationClarity;         // 0.0 to 1.0 (acoustic pulse echo resolution)
    public Vector3 EstimatedBearing;          // 12 bytes: estimated direction vector to detected entity
    public byte TargetDetected;               // 1 if any sensory modality breached perception threshold
    public byte DominantModality;             // 0=None, 1=Visual, 2=Seismic, 3=Infrared, 4=Echolocation
    public ushort Pad;

    public readonly bool Equals(PhenotypicSensoryReading other) =>
        VisualPerceptionStrength.Equals(other.VisualPerceptionStrength) &&
        SeismicVibrationStrength.Equals(other.SeismicVibrationStrength) &&
        InfraredThermalStrength.Equals(other.InfraredThermalStrength) &&
        EcholocationClarity.Equals(other.EcholocationClarity) &&
        EstimatedBearing.Equals(other.EstimatedBearing) &&
        TargetDetected == other.TargetDetected &&
        DominantModality == other.DominantModality;

    public override readonly bool Equals(object? obj) => obj is PhenotypicSensoryReading other && Equals(other);
    public override readonly int GetHashCode() => HashCode.Combine(VisualPerceptionStrength, SeismicVibrationStrength, DominantModality);
}

/// <summary>
/// Universal multi-modal sensory perception coupler connecting evolvable genomes to the physical world:
/// 1. Troglodyte Vibrissal Sensors: Subterranean micro-seismic bedrock tremors & footstep resonance.
/// 2. Subterranean Lizard Pit Receptors: Thermal infrared sensing of magma plumes & warm endothermic prey through total darkness.
/// 3. Elf Hypertrophic Conchs: High-frequency ultrasonic echolocation off cavern walls.
/// 4. Dwarf Subterranean Acclimation: Low-light scotopic night-vision & mineral resonance sensing.
/// 5. Human Generalist: Balanced photopic cone daylight vision.
///
/// Pure C#, 0-byte steady-state GC allocation (Law I, Law V, Law XI).
/// </summary>
public static class MultiSpeciesSensoryPerceptionEngine
{
    private const float Epsilon = 1e-5f;

    /// <summary>
    /// Evaluates multi-modal perception of a target in 3D voxel space according to the observer's specific genome.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static PhenotypicSensoryReading EvaluatePerception(
        IVoxelVolume volume,
        in MultiSpeciesGenome observerGenome,
        Vector3 observerEyePos,
        Vector3 observerForward,
        Vector3 targetPos,
        float targetLoudnessPa = 5.0f,
        float targetTemperatureK = 310.15f, // ~37°C body temp
        float ambientLightLevel = 0.05f)    // 0.0 = pitch black cavern, 1.0 = full daylight
    {
        var reading = new PhenotypicSensoryReading();
        Vector3 toTarget = targetPos - observerEyePos;
        float distSq = toTarget.LengthSquared();
        if (distSq < Epsilon)
        {
            reading.TargetDetected = 1;
            reading.DominantModality = 1;
            reading.VisualPerceptionStrength = 1.0f;
            reading.EstimatedBearing = observerForward;
            return reading;
        }

        float distance = MathF.Sqrt(distSq);
        Vector3 direction = toTarget / distance;
        reading.EstimatedBearing = direction;

        // =========================================================================
        // 1. VISUAL MODALITY (Photopic & Scotopic Vision)
        // =========================================================================
        if ((observerGenome.Morphology & MorphologicalFlags.AtrophiedBlindOcularPits) == 0 && observerGenome.OcularAcuity > 0.1f)
        {
            // Vision cone check
            float halfAngle = observerGenome.Species == SpeciesArchetype.SubterraneanLizard ? 70.0f : 55.0f;
            float minDot = MathF.Cos(halfAngle * (MathF.PI / 180.0f));
            Vector3 fwdNorm = Vector3.Normalize(observerForward);
            if (float.IsNaN(fwdNorm.X)) fwdNorm = Vector3.UnitZ;

            float dot = Vector3.Dot(fwdNorm, direction);
            if (dot >= minDot)
            {
                // Effective luminance available to the eye
                float effectiveLux = ambientLightLevel;
                if (observerGenome.Species == SpeciesArchetype.Dwarf)
                {
                    // Dwarven dark adaptation amplifies low ambient light
                    effectiveLux = MathF.Min(1.0f, ambientLightLevel * 4.0f + 0.15f);
                }

                if (effectiveLux > 0.02f)
                {
                    // Check line of sight occlusion
                    if (VoxelRaycast.Cast(volume, observerEyePos, direction, distance, out var hit))
                    {
                        if (!hit.HasHit || hit.Distance >= (distance - 0.4f))
                        {
                            // Clear line of sight
                            float visualMaxDist = 15.0f * observerGenome.OcularAcuity;
                            if (distance <= visualMaxDist)
                            {
                                float falloff = 1.0f - (distance / visualMaxDist);
                                reading.VisualPerceptionStrength = Math.Clamp(falloff * effectiveLux * observerGenome.OcularAcuity, 0.0f, 1.0f);
                            }
                        }
                    }
                }
            }
        }

        // =========================================================================
        // 2. SEISMIC / ACOUSTIC VIBRATION MODALITY (Troglodyte Vibrissal & Dwarf Resonance)
        // =========================================================================
        float acousticSensitivity = observerGenome.SensoryPitOrganSensitivity;
        if ((observerGenome.Morphology & MorphologicalFlags.VibrissalCrustaceanSensors) != 0)
        {
            // Crustacean / Troglodyte whiskers amplify subterranean ground vibrations 3.5x
            acousticSensitivity *= 3.5f;
        }

        // Lizards rely predominantly on thermal pit sensing and have atrophied tympanic ears
        if (observerGenome.Species == SpeciesArchetype.SubterraneanLizard)
        {
            acousticSensitivity *= 0.10f;
        }

        if (targetLoudnessPa > 0.1f && acousticSensitivity > 0.1f)
        {
            // Sound propagates through rock and air with distance attenuation
            float effectivePressure = targetLoudnessPa / (1.0f + (distance * 0.4f));
            float hearingThreshold = 0.5f / acousticSensitivity;

            if (effectivePressure > hearingThreshold)
            {
                reading.SeismicVibrationStrength = Math.Clamp(effectivePressure * acousticSensitivity * 0.15f, 0.0f, 1.0f);
            }
        }

        // =========================================================================
        // 3. INFRARED THERMAL PIT MODALITY (Lizard Thermal Pit Organs)
        // =========================================================================
        if ((observerGenome.Morphology & MorphologicalFlags.InfraredPitReceptors) != 0 || observerGenome.Species == SpeciesArchetype.SubterraneanLizard)
        {
            // Thermal radiation Stefan-Boltzmann contrast: ΔT = T_target - T_ambient (assumed 293K)
            float deltaT = targetTemperatureK - 293.15f;
            if (deltaT > 2.0f) // Warm body or magma plume
            {
                // Thermal pit organs have an omnidirectional or wide 160° sensing field
                float maxThermalRange = 18.0f * observerGenome.SensoryPitOrganSensitivity;
                if (distance <= maxThermalRange)
                {
                    // Thermal radiation penetrates absolute darkness, occluded only by dense cold rock
                    float thermalFlux = (deltaT / 25.0f) / (1.0f + (distance * 0.25f));
                    reading.InfraredThermalStrength = Math.Clamp(thermalFlux * observerGenome.SensoryPitOrganSensitivity, 0.0f, 1.0f);
                }
            }
        }

        // =========================================================================
        // 4. ECHOLOCATION ULTRASONIC MODALITY (Elf / Subterranean Echo Scouts)
        // =========================================================================
        if ((observerGenome.Morphology & MorphologicalFlags.HypertrophicAuditoryConchs) != 0)
        {
            // Hypertrophic pinnas resolve acoustic pulse reflections off solid cavern boundaries
            float echoRange = 22.0f;
            if (distance <= echoRange)
            {
                reading.EcholocationClarity = Math.Clamp((1.0f - (distance / echoRange)) * observerGenome.SensoryPitOrganSensitivity, 0.0f, 1.0f);
            }
        }

        // =========================================================================
        // 5. MODALITY ARBITRATION & TARGET DETECTION
        // =========================================================================
        float maxSignal = reading.VisualPerceptionStrength;
        reading.DominantModality = reading.VisualPerceptionStrength > 0.2f ? (byte)1 : (byte)0;

        if (reading.SeismicVibrationStrength > maxSignal && reading.SeismicVibrationStrength > 0.2f)
        {
            maxSignal = reading.SeismicVibrationStrength;
            reading.DominantModality = 2; // Seismic
        }

        if (reading.InfraredThermalStrength > maxSignal && reading.InfraredThermalStrength > 0.2f)
        {
            maxSignal = reading.InfraredThermalStrength;
            reading.DominantModality = 3; // Infrared
        }

        if (reading.EcholocationClarity > maxSignal && reading.EcholocationClarity > 0.2f)
        {
            maxSignal = reading.EcholocationClarity;
            reading.DominantModality = 4; // Echolocation
        }

        reading.TargetDetected = maxSignal > 0.2f ? (byte)1 : (byte)0;
        return reading;
    }
}
