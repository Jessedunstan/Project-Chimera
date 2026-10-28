using System;
using System.Runtime.InteropServices;
using Chimera.Staging.DwarfFortress.Materials;

namespace Chimera.Staging.DwarfFortress.Geology;

[StructLayout(LayoutKind.Sequential, Pack = 4)]
public readonly struct DfCaveInEvent
{
    public int X { get; }
    public int Y { get; }
    public int Z { get; }
    public ushort MaterialCode { get; }
    public float KineticEnergyJoules { get; }
    public bool TriggeredCollapse { get; }

    public DfCaveInEvent(int x, int y, int z, ushort materialCode, float kineticEnergyJoules, bool triggeredCollapse)
    {
        X = x;
        Y = y;
        Z = z;
        MaterialCode = materialCode;
        KineticEnergyJoules = kineticEnergyJoules;
        TriggeredCollapse = triggeredCollapse;
    }
}

/// <summary>
/// Unmanaged structural integrity and cave-in simulation scanner adhering to Dwarf Fortress physics.
/// Models beam bending stress, shear support propagation down to bedrock pillars, and collapse kinetics.
/// Zero heap allocations during evaluation.
/// </summary>
public static class DfStructuralIntegrityScanner
{
    private const float EarthGravity = 9.81f;

    /// <summary>
    /// Computes the maximum safe unsupported overhang span (in meters) for a rock ceiling beam.
    /// Derived from classical cantilever beam mechanics:
    /// sigma_max = (3 * rho * g * L^2) / t <= BendingFracture
    /// L_crit = sqrt((BendingFracture * t) / (3 * rho * g))
    /// </summary>
    public static float CalculateMaxUnsupportedSpan(in DfMaterialTensor rock, float beamThicknessMeters = 1.0f)
    {
        float density = MathF.Max(100.0f, rock.SolidDensity);
        float bendingKpa = MathF.Max(10.0f, rock.BendingFracture);
        float bendingPa = bendingKpa * 1000.0f; // Convert kPa to N/m^2

        float denominator = 3.0f * density * EarthGravity;
        float lSq = (bendingPa * beamThicknessMeters) / denominator;

        return MathF.Sqrt(MathF.Max(0.1f, lSq));
    }

    /// <summary>
    /// Evaluates whether a ceiling voxel at (x, y, z) has structural pillar support down to bedrock.
    /// If unsupported and distance to nearest solid pillar exceeds max span, triggers a cave-in event.
    /// </summary>
    public static DfCaveInEvent EvaluateCeilingSupport(
        in DfMaterialTensor ceilingMaterial,
        int x, int y, int z,
        int distanceToPillarVoxels,
        float fallHeightMeters = 5.0f)
    {
        float maxSpan = CalculateMaxUnsupportedSpan(ceilingMaterial, beamThicknessMeters: 1.0f);

        // If span distance exceeds structural capacity, the roof collapses
        if ((float)distanceToPillarVoxels > maxSpan)
        {
            float massKg = ceilingMaterial.SolidDensity; // 1 m^3 rock block mass
            float impactVelocity = MathF.Sqrt(2.0f * EarthGravity * MathF.Max(1.0f, fallHeightMeters));
            float kineticEnergy = 0.5f * massKg * impactVelocity * impactVelocity;

            return new DfCaveInEvent(x, y, z, ceilingMaterial.MaterialCode, kineticEnergy, triggeredCollapse: true);
        }

        return new DfCaveInEvent(x, y, z, ceilingMaterial.MaterialCode, kineticEnergyJoules: 0.0f, triggeredCollapse: false);
    }
}
