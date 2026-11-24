using System;
using System.Runtime.CompilerServices;
using Chimera.Core.Macro.Geology;

namespace Chimera.Core.Micro.Physiology;

/// <summary>
/// Authoritative simulation engine for subterranean atmospheric aerosol spore dispersal,
/// Cavern Layer 1 Spore Forest inoculation, and respiratory gas mask filtration.
/// Pure C#, 0-byte steady-state GC allocation (Law I, Law V, Law XI).
/// </summary>
public static class SubterraneanSporeInhalationEngine
{
    public const float Cavern1SporeForestBaseDensity = 0.65f;
    public const float DenseSporeFloraBonus = 0.30f;
    public const int Cavern1MinY = 75;
    public const int Cavern1MaxY = 95;

    /// <summary>
    /// Calculates the continuous local atmospheric spore aerosol density [0.0, 1.0] at a given world position.
    /// Pure C#, 0-byte steady-state GC allocation.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float CalculateAmbientSporeDensity(
        int voxelX,
        int voxelY,
        int voxelZ,
        bool isInsideSealedShelter,
        bool isNearSporeTreeOrCrops)
    {
        // Sealed shelters protect against ambient cavern spore infiltration
        if (isInsideSealedShelter) return 0.0f;

        float density = 0.0f;

        // Cavern Layer 1 (Y: 75..95) is the primary Spore Forest biome
        if (voxelY >= Cavern1MinY && voxelY <= Cavern1MaxY)
        {
            density += Cavern1SporeForestBaseDensity;
        }

        // Proximity to living fungal flora (Tower Caps, Plump Helmet beds) concentrates local aerosol titer
        if (isNearSporeTreeOrCrops)
        {
            density += DenseSporeFloraBonus;
        }

        return Math.Clamp(density, 0.0f, 1.0f);
    }

    /// <summary>
    /// Evaluates one discrete 60Hz tick step for a colonist or hero entity respiratory state.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void StepRespiratoryState(
        ref ColonistRespiratoryState respiratoryState,
        float ambientSporeDensity,
        float deltaSeconds = 1.0f / 60.0f)
    {
        respiratoryState.StepSimulation(ambientSporeDensity, deltaSeconds);
    }
}
