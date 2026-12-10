using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Micro.Psychology;
using Chimera.Core.Voxels;

namespace Chimera.Core.Micro.Races;

/// <summary>
/// What an elf senses of its surroundings: how much of the solid matter near it is alive, how dense the leaves are,
/// and how much sky reaches it. Blittable value type.
/// </summary>
public readonly record struct ElvenArborealComfortReading(
    float LivingEnclosure01,
    float CanopyDensity01,
    float SkyAccess01,
    bool HasLivingRoof,
    bool HasDeadRoof,
    float Comfort01,
    bool IsAtHome);

/// <summary>
/// Arboreal comfort rule for elves. The stock <see cref="SubterraneanPsychologyEngine"/> treats every solid ceiling
/// and every narrow space as confinement, so an elf inside a hollow redwood would panic. This rule reads the real
/// voxels: when most of the solid matter around the elf is living wood, leaf or vine, the elf is at home.
/// Pure functions, zero heap allocations.
/// </summary>
public static class ElvenArborealComfort
{
    /// <summary>True for materials that are part of a living tree.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool IsLivingMaterial(MaterialId material) =>
        MaterialRegistry.IsWood(material) ||
        material == MaterialId.FloraLeaves ||
        material == MaterialId.FloraVine;

    /// <summary>
    /// Samples the voxels around <paramref name="position"/> (feet position) and returns the comfort reading.
    /// The sample cube reaches one voxel beyond the elf's standing height in every direction.
    /// Sky is scanned straight up: leaves let dappled light through, living wood counts in part, stone does not.
    /// </summary>
    public static ElvenArborealComfortReading Evaluate(IVoxelVolume world, Vector3 position, in ElvenPhenotype phenotype)
    {
        ArgumentNullException.ThrowIfNull(world);

        int footX = (int)MathF.Floor(position.X);
        int footY = (int)MathF.Floor(position.Y);
        int footZ = (int)MathF.Floor(position.Z);
        int reach = phenotype.HeadroomVoxels + 1;

        int solidCount = 0;
        int livingCount = 0;
        int leafCount = 0;
        int sampleCount = 0;
        for (int dy = -reach; dy <= reach; dy++)
        {
            for (int dz = -reach; dz <= reach; dz++)
            {
                for (int dx = -reach; dx <= reach; dx++)
                {
                    sampleCount++;
                    Voxel voxel = world.GetVoxel(footX + dx, footY + dy, footZ + dz);
                    if (!voxel.IsSolid)
                    {
                        continue;
                    }

                    solidCount++;
                    if (IsLivingMaterial(voxel.Material))
                    {
                        livingCount++;
                        if (voxel.Material == MaterialId.FloraLeaves)
                        {
                            leafCount++;
                        }
                    }
                }
            }
        }

        float livingEnclosure = solidCount > 0 ? (float)livingCount / solidCount : 0.0f;
        float canopyDensity = (float)leafCount / sampleCount;

        // Sky scan from the head cell upward.
        int headY = footY + phenotype.HeadroomVoxels;
        int airCells = 0;
        int leafCells = 0;
        bool livingRoof = false;
        bool deadRoof = false;
        for (int dy = 0; dy < SpatialEnclosureCalculator.DefaultMaxSkyScan; dy++)
        {
            Voxel voxel = world.GetVoxel(footX, headY + dy, footZ);
            if (!voxel.IsSolid)
            {
                airCells++;
                continue;
            }

            if (voxel.Material == MaterialId.FloraLeaves)
            {
                leafCells++;
                continue;
            }

            if (IsLivingMaterial(voxel.Material))
            {
                livingRoof = true;
            }
            else
            {
                deadRoof = true;
            }
            break;
        }

        float affinity = phenotype.CanopyAffinity01;
        float skyNeed = phenotype.SkyNeed01;

        // Open sky is full sky. Leaves let dappled light through. A roof of living wood stands in for the sky
        // as far as the elf loves the canopy. A roof of dead matter (stone, soil) is no sky at all.
        float skyAccess;
        if (deadRoof)
        {
            skyAccess = 0.0f;
        }
        else if (livingRoof)
        {
            skyAccess = livingEnclosure * affinity;
        }
        else
        {
            skyAccess = (float)airCells / (airCells + leafCells);
        }

        float weight = affinity + skyNeed;
        float comfort = weight > 0.0f
            ? ((affinity * livingEnclosure) + (skyNeed * skyAccess)) / weight
            : 1.0f;

        // At home: the majority of the solid matter in reach is alive, and no dead ceiling hangs overhead.
        bool atHome = solidCount > 0 && (livingCount * 2) >= solidCount && !deadRoof;

        return new ElvenArborealComfortReading(
            LivingEnclosure01: livingEnclosure,
            CanopyDensity01: canopyDensity,
            SkyAccess01: skyAccess,
            HasLivingRoof: livingRoof,
            HasDeadRoof: deadRoof,
            Comfort01: comfort,
            IsAtHome: atHome);
    }

    /// <summary>
    /// Corrects a stock psychology profile for an elf that is at home in living wood: clears confinement,
    /// sky deprivation and break hazard, and grants a joy offset. The joy unit is the stock
    /// <see cref="SubterraneanPsychologyEngine.DwarfDeepStoneJoyMood"/> (a dwarf's joy of deep stone),
    /// scaled by the comfort reading. Does nothing and returns false when the elf is not at home.
    /// Call it after <see cref="SubterraneanPsychologyEngine.UpdatePsychology"/>.
    /// </summary>
    public static bool ApplyToProfile(in ElvenArborealComfortReading reading, ref SpatialComfortProfile profile)
    {
        if (!reading.IsAtHome)
        {
            return false;
        }

        profile.IsConfined = false;
        profile.IsDeprivedOfSky = false;
        profile.UndergroundTicks = 0;
        profile.CircadianMelatoninLevel = 0.0f;
        profile.AcuteClaustrophobiaSeverity = 0.0f;
        profile.PoissonBreakHazardRate = 0.0f;
        profile.State = SpatialPsychologyState.Content;
        profile.ContinuousMoodOffset = SubterraneanPsychologyEngine.DwarfDeepStoneJoyMood * reading.Comfort01;
        return true;
    }
}
