using System;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Voxels;

namespace Chimera.Core.Macro.Flora;

/// <summary>
/// Unmanaged 0-byte steady-state GC simulation engine for Subterranean Cavern Flora & Agriculture.
/// Operates deterministically at 60 Hz discrete micro-ticks in pure C#.
/// </summary>
public sealed class CavernFloraSimEngine
{
    public const int MaxCapacity = 2048;

    private readonly PlumpHelmetCrop[] _crops = new PlumpHelmetCrop[MaxCapacity];
    private int _cropCount = 0;

    /// <summary>
    /// Interactive growth acceleration multiplier (1x baseline, up to 50x for rapid testing).
    /// </summary>
    public float GrowthSpeedMultiplier { get; set; } = 1.0f;

    /// <summary>
    /// Base natural growth rate per second under optimal conditions (~30 seconds from spore to mature at 1x).
    /// </summary>
    public float BaseGrowthRatePerSecond { get; set; } = 0.035f;

    /// <summary>
    /// When enabled, mature Plump Helmets and Tower Caps broadcast fungal spores to adjacent fertile silt.
    /// </summary>
    public bool EnableNaturalSporeDispersal { get; set; } = false;

    public int ActiveCropCount => _cropCount;

    public ReadOnlySpan<PlumpHelmetCrop> Crops => _crops.AsSpan(0, _cropCount);

    /// <summary>
    /// Resets all registered crops in the pool.
    /// </summary>
    public void Clear()
    {
        _cropCount = 0;
        Array.Clear(_crops, 0, _crops.Length);
    }

    /// <summary>
    /// Seeds an initial crop at the specified coordinate.
    /// Requires that the underlying voxel has mud silt.
    /// </summary>
    public bool PlantCrop(int x, int y, int z, VoxelWorld world, float initialProgress = 0.0f, bool isWild = false)
    {
        if (_cropCount >= MaxCapacity)
        {
            return false;
        }

        // Subterranean Mud Silt check on floor (y - 1)
        Voxel floorVoxel = world.GetVoxel(x, y - 1, z);
        if (!floorVoxel.IsSolid)
        {
            return false;
        }

        MudSiltDepth silt = floorVoxel.CustomData.MudSilt;
        if (silt == MudSiltDepth.CleanBedrock && !isWild)
        {
            // Plump Helmets strictly refuse to root on clean barren stone without silt
            return false;
        }

        // Check target voxel is air or replantable
        Voxel target = world.GetVoxel(x, y, z);
        if (!target.IsAir && target.Material != MaterialId.FloraPlumpHelmet)
        {
            return false;
        }

        // Existing crop update or new entry
        int existingIndex = FindCropIndex(x, y, z);
        if (existingIndex >= 0)
        {
            _crops[existingIndex] = PlumpHelmetCrop.Create(x, y, z, initialProgress, isWild);
            _crops[existingIndex].MoistureMultiplier = GetMoistureMultiplier(silt);
            UpdateVoxelPresentation(x, y, z, ref _crops[existingIndex], world);
            return true;
        }

        var crop = PlumpHelmetCrop.Create(x, y, z, initialProgress, isWild);
        crop.MoistureMultiplier = GetMoistureMultiplier(silt);

        _crops[_cropCount++] = crop;
        UpdateVoxelPresentation(x, y, z, ref _crops[_cropCount - 1], world);
        return true;
    }

    /// <summary>
    /// Sets or updates the alluvial sediment fertility multiplier for a crop at (x, y, z).
    /// Typically derived from FluidSlurryErosionEngine's AlluvialFanConeDescriptor (1.0x to 3.5x).
    /// </summary>
    public bool SetAlluvialFertility(int x, int y, int z, float fertilityMultiplier)
    {
        int idx = FindCropIndex(x, y, z);
        if (idx >= 0)
        {
            _crops[idx].AlluvialFertilityMultiplier = Math.Clamp(fertilityMultiplier, 1.0f, 3.5f);
            return true;
        }
        return false;
    }

    /// <summary>
    /// Harvests a mature Plump Helmet crop at (x, y, z).
    /// Returns 1 Plump Helmet and 1-2 Spores, then resets the bed to Air (or Harvested stub).
    /// </summary>
    public bool HarvestCrop(int x, int y, int z, VoxelWorld world, out HarvestYield yield)
    {
        int index = FindCropIndex(x, y, z);
        if (index < 0)
        {
            // If the voxel in world is FloraPlumpHelmet but not in pool, allow harvesting as wild
            Voxel v = world.GetVoxel(x, y, z);
            if (v.Material == MaterialId.FloraPlumpHelmet)
            {
                world.SetVoxel(x, y, z, Voxel.Air);
                yield = new HarvestYield(1, 1, 10, true);
                return true;
            }

            yield = HarvestYield.Failed;
            return false;
        }

        ref PlumpHelmetCrop crop = ref _crops[index];
        if (crop.Stage != FungalGrowthStage.Mature)
        {
            yield = HarvestYield.Failed;
            return false;
        }

        uint sporesCount = (uint)(1 + ((x ^ z) & 1)); // 1 or 2 spores deterministically
        yield = new HarvestYield(plumpHelmets: 1, spores: sporesCount, microNutrients: 15, success: true);

        // Remove voxel from world
        world.SetVoxel(x, y, z, Voxel.Air);

        // Remove from crop array using fast swap-with-last (0 GC alloc)
        _crops[index] = _crops[_cropCount - 1];
        _crops[_cropCount - 1] = default;
        _cropCount--;

        return true;
    }

    /// <summary>
    /// Tactile Foraging of giant Tower Cap Spore Canopies (<c>MaterialId.FloraSporeCap</c>).
    /// Clears canopy voxel and returns foraged caps and giant tree spores.
    /// </summary>
    public bool HarvestCanopy(int x, int y, int z, VoxelWorld world, out CanopyYield yield)
    {
        Voxel current = world.GetVoxel(x, y, z);
        if (current.Material != MaterialId.FloraSporeCap)
        {
            yield = CanopyYield.Failed;
            return false;
        }

        world.SetVoxel(x, y, z, Voxel.Air);

        uint treeSpores = (uint)(1 + ((x * 7 + z * 13) % 3)); // 1 to 3 spores
        yield = new CanopyYield(foragedCaps: 1, treeSpores: treeSpores, bioluminescentDust: 25, success: true);
        return true;
    }

    /// <summary>
    /// Procedurally erects a majestic Tower Cap mushroom in VoxelWorld with trunk and glowing canopy.
    /// </summary>
    public bool PlantTowerCap(int x, int y, int z, VoxelWorld world, int trunkHeight = 4)
    {
        trunkHeight = Math.Clamp(trunkHeight, 3, 7);

        // Verify solid floor
        Voxel floor = world.GetVoxel(x, y - 1, z);
        if (!floor.IsSolid) return false;

        // Verify headroom
        for (int dy = 0; dy <= trunkHeight + 1; dy++)
        {
            if (!world.GetVoxel(x, y + dy, z).IsAir) return false;
        }

        // Build Tower Cap ivory-white fungal wood trunk
        for (int dy = 0; dy < trunkHeight; dy++)
        {
            world.SetVoxel(x, y + dy, z, Voxel.CreateSolid(MaterialId.WoodTowerCap, 298, bioluminescence: 35));
        }

        // Build glowing spore canopy
        int capY = y + trunkHeight;
        world.SetVoxel(x, capY, z, Voxel.CreateSolid(MaterialId.FloraSporeCap, 298, bioluminescence: 235));

        // Surrounding umbrella quads
        Span<(int dx, int dz)> offsets = stackalloc (int, int)[] { (-1, 0), (1, 0), (0, -1), (0, 1) };
        foreach (var (dx, dz) in offsets)
        {
            if (world.GetVoxel(x + dx, capY, z + dz).IsAir)
            {
                world.SetVoxel(x + dx, capY, z + dz, Voxel.CreateSolid(MaterialId.FloraSporeCap, 298, bioluminescence: 215));
            }
        }

        // Crown top center
        world.SetVoxel(x, capY + 1, z, Voxel.CreateSolid(MaterialId.FloraSporeCap, 298, bioluminescence: 250));
        return true;
    }

    /// <summary>
    /// Executes a discrete 60Hz micro-tick step across all registered cavern crops.
    /// 0-byte steady-state GC allocation.
    /// </summary>
    public void StepTick(VoxelWorld world, ulong microTickIndex, float deltaSeconds)
    {
        if (_cropCount == 0 || deltaSeconds <= 0f) return;

        float step = deltaSeconds * BaseGrowthRatePerSecond * GrowthSpeedMultiplier;

        for (int i = 0; i < _cropCount; i++)
        {
            ref PlumpHelmetCrop crop = ref _crops[i];
            if (!crop.Active) continue;

            // Sample underlying mud silt moisture
            Voxel floorVoxel = world.GetVoxel(crop.WorldX, crop.WorldY - 1, crop.WorldZ);
            if (!floorVoxel.IsSolid)
            {
                crop.MoistureMultiplier = 0.0f;
            }
            else
            {
                crop.MoistureMultiplier = GetMoistureMultiplier(floorVoxel.CustomData.MudSilt);
            }

            if (crop.MoistureMultiplier <= 0f)
            {
                // Stalled growth due to dry barren bedrock
                continue;
            }

            // Advance growth progress accelerated by moisture and mineral-rich alluvial silt
            float effectiveStep = step * crop.MoistureMultiplier * Math.Max(1.0f, crop.AlluvialFertilityMultiplier);
            crop.GrowthProgress = Math.Min(1.0f, crop.GrowthProgress + effectiveStep);

            FungalGrowthStage previousStage = crop.Stage;
            crop.Stage = crop.GrowthProgress switch
            {
                < 0.25f => FungalGrowthStage.Spores,
                < 0.50f => FungalGrowthStage.Sprout,
                < 0.90f => FungalGrowthStage.Stalk,
                _ => FungalGrowthStage.Mature
            };

            // When crossing growth threshold, refresh voxel presentation and bioluminescence
            if (crop.Stage != previousStage)
            {
                UpdateVoxelPresentation(crop.WorldX, crop.WorldY, crop.WorldZ, ref crop, world);
            }
        }

        // Natural Spore Diffusion across adjacent arable mud silt
        if (EnableNaturalSporeDispersal && (microTickIndex % 120 == 0) && _cropCount < MaxCapacity)
        {
            PerformSporeDispersal(world, microTickIndex);
        }
    }

    private void PerformSporeDispersal(VoxelWorld world, ulong microTickIndex)
    {
        int initialCount = _cropCount;
        for (int i = 0; i < initialCount && _cropCount < MaxCapacity; i++)
        {
            ref readonly var crop = ref _crops[i];
            if (!crop.Active || crop.Stage != FungalGrowthStage.Mature) continue;

            // Deterministic candidate offset (-1, 0, 1) based on tick and coordinates
            int ox = ((int)((microTickIndex >> 2) ^ (ulong)(crop.WorldX * 17)) % 3) - 1;
            int oz = ((int)((microTickIndex >> 4) ^ (ulong)(crop.WorldZ * 31)) % 3) - 1;
            if (ox == 0 && oz == 0) continue;

            int tx = crop.WorldX + ox;
            int ty = crop.WorldY;
            int tz = crop.WorldZ + oz;

            // Underlying floor must have viable mud silt
            Voxel floor = world.GetVoxel(tx, ty - 1, tz);
            if (!floor.IsSolid) continue;
            MudSiltDepth silt = floor.CustomData.MudSilt;
            if (silt != MudSiltDepth.ArableSporeSoil && silt != MudSiltDepth.MoistSilt) continue;

            // Target space must be air
            Voxel target = world.GetVoxel(tx, ty, tz);
            if (!target.IsAir) continue;

            PlantCrop(tx, ty, tz, world, initialProgress: 0.0f, isWild: true);
        }
    }

    /// <summary>
    /// Counts crops at each growth stage for telemetry and HUD diagnostics.
    /// </summary>
    public void GetCropStatistics(out int total, out int spores, out int sprouts, out int stalks, out int mature, out int harvested)
    {
        total = _cropCount;
        spores = 0;
        sprouts = 0;
        stalks = 0;
        mature = 0;
        harvested = 0;

        for (int i = 0; i < _cropCount; i++)
        {
            ref readonly var crop = ref _crops[i];
            if (!crop.Active) continue;

            switch (crop.Stage)
            {
                case FungalGrowthStage.Spores: spores++; break;
                case FungalGrowthStage.Sprout: sprouts++; break;
                case FungalGrowthStage.Stalk: stalks++; break;
                case FungalGrowthStage.Mature: mature++; break;
                case FungalGrowthStage.Harvested: harvested++; break;
            }
        }
    }

    private static float GetMoistureMultiplier(MudSiltDepth silt) => silt switch
    {
        MudSiltDepth.ArableSporeSoil => 1.25f,
        MudSiltDepth.MoistSilt => 1.0f,
        MudSiltDepth.LightDust => 0.4f,
        MudSiltDepth.CleanBedrock => 0.0f,
        _ => 0.0f
    };

    private static void UpdateVoxelPresentation(int x, int y, int z, ref PlumpHelmetCrop crop, VoxelWorld world)
    {
        byte bioluminescence = crop.Stage switch
        {
            FungalGrowthStage.Spores => 20,
            FungalGrowthStage.Sprout => 45,
            FungalGrowthStage.Stalk => 75,
            FungalGrowthStage.Mature => 125,
            _ => 0
        };

        world.SetVoxel(x, y, z, Voxel.CreateSolid(MaterialId.FloraPlumpHelmet, 298, bioluminescence));
    }

    private int FindCropIndex(int x, int y, int z)
    {
        for (int i = 0; i < _cropCount; i++)
        {
            ref readonly var crop = ref _crops[i];
            if (crop.Active && crop.WorldX == x && crop.WorldY == y && crop.WorldZ == z)
            {
                return i;
            }
        }
        return -1;
    }
}
