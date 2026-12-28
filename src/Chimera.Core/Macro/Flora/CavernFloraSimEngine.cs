using System;
using Chimera.Core.Common;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Simulation;
using Chimera.Core.Voxels;

namespace Chimera.Core.Macro.Flora;

/// <summary>
/// Unmanaged 0-byte steady-state GC simulation engine for Subterranean Cavern Flora &amp; Agriculture.
/// Operates deterministically at 60 Hz discrete micro-ticks in pure C#.
/// </summary>
public sealed class CavernFloraSimEngine
{
    public const int MaxCapacity = 2048;

    private readonly ContiguousBuffer<PlumpHelmetCrop> _crops = new(MaxCapacity);
    private UnifiedPotentialField? _unifiedField;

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

    public int ActiveCropCount => _crops.Count;

    public UnifiedPotentialField? UnifiedField => _unifiedField;

    public ReadOnlySpan<PlumpHelmetCrop> Crops => _crops.AsReadOnlySpan();

    /// <summary>
    /// Attaches a <see cref="UnifiedPotentialField"/> and binds active crops into its sparse crop hash (0B GC).
    /// </summary>
    public void AttachUnifiedField(UnifiedPotentialField? field)
    {
        _unifiedField = field;
        if (field == null) return;

        for (int i = 0; i < _crops.Count; i++)
        {
            ref readonly PlumpHelmetCrop crop = ref _crops[i];
            if (crop.Active)
            {
                SyncCropToUnifiedField(in crop);
            }
        }
    }

    /// <summary>
    /// Resets all registered crops in the pool.
    /// </summary>
    public void Clear()
    {
        if (_unifiedField != null)
        {
            for (int i = 0; i < _crops.Count; i++)
            {
                ref readonly PlumpHelmetCrop crop = ref _crops[i];
                if (crop.Active)
                {
                    _unifiedField.RemoveCropSlot(crop.WorldX, crop.WorldY, crop.WorldZ);
                }
            }
        }

        _crops.AsSpan().Clear();
        _crops.Clear();
    }

    /// <summary>
    /// Seeds an initial crop at the specified coordinate.
    /// Requires that the underlying voxel has mud silt.
    /// </summary>
    public bool PlantCrop(int x, int y, int z, VoxelWorld world, float initialProgress = 0.0f, bool isWild = false)
    {
        if (_crops.Count >= MaxCapacity)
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
            UpdateVoxelPresentation(x, y, z, ref _crops[existingIndex], world, _unifiedField);
            SyncCropToUnifiedField(in _crops[existingIndex]);
            return true;
        }

        var crop = PlumpHelmetCrop.Create(x, y, z, initialProgress, isWild);
        crop.MoistureMultiplier = GetMoistureMultiplier(silt);

        ref PlumpHelmetCrop added = ref _crops.Add(in crop);
        UpdateVoxelPresentation(x, y, z, ref added, world, _unifiedField);
        SyncCropToUnifiedField(in added);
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
                Voxel airVoxel = Voxel.Air;
                UnifiedPotentialField.CommitVoxelConservative(world, x, y, z, in airVoxel, _unifiedField);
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
        uint microNutrients = 15;

        if (_unifiedField != null)
        {
            if (_unifiedField.TryGetCropSlot(x, y, z, out SparseCropSlot slot))
            {
                if (float.IsFinite(slot.BiomassKg) && slot.BiomassKg > 0.0f)
                {
                    uint extraNutrients = (uint)Math.Clamp((int)MathF.Round(slot.BiomassKg * 10.0f), 0, 50);
                    microNutrients += extraNutrients;

                    // Conserve residual root carbon into underlying substrate cell if loaded
                    float rootCarbonKg = MathF.Max(0.0f, slot.BiomassKg * 0.25f);
                    if (rootCarbonKg > 0.0f && _unifiedField.TryGetCell(x, y - 1, z, out _))
                    {
                        _unifiedField.AddTrophicBiomass(x, y - 1, z, rootCarbonKg);
                    }
                }
            }

            _unifiedField.RemoveCropSlot(x, y, z);
        }

        yield = new HarvestYield(plumpHelmets: 1, spores: sporesCount, microNutrients: microNutrients, success: true);

        // Remove voxel from world conservatively
        Voxel clearVoxel = Voxel.Air;
        UnifiedPotentialField.CommitVoxelConservative(world, x, y, z, in clearVoxel, _unifiedField);

        // Remove from crop buffer using fast swap-with-last (0 GC alloc)
        int lastIdx = _crops.Count - 1;
        if (index != lastIdx)
        {
            _crops[index] = _crops[lastIdx];
        }
        _crops[lastIdx] = default;
        _crops.Count = lastIdx;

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

        Voxel clearVoxel = Voxel.Air;
        UnifiedPotentialField.CommitVoxelConservative(world, x, y, z, in clearVoxel, _unifiedField);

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
        Voxel trunkVoxel = Voxel.CreateSolid(MaterialId.WoodTowerCap, 298, bioluminescence: 35);
        for (int dy = 0; dy < trunkHeight; dy++)
        {
            UnifiedPotentialField.CommitVoxelConservative(world, x, y + dy, z, in trunkVoxel, _unifiedField);
        }

        // Build glowing spore canopy
        int capY = y + trunkHeight;
        Voxel capCenter = Voxel.CreateSolid(MaterialId.FloraSporeCap, 298, bioluminescence: 235);
        UnifiedPotentialField.CommitVoxelConservative(world, x, capY, z, in capCenter, _unifiedField);

        // Surrounding umbrella quads
        Voxel capRim = Voxel.CreateSolid(MaterialId.FloraSporeCap, 298, bioluminescence: 215);
        Span<(int dx, int dz)> offsets = stackalloc (int, int)[] { (-1, 0), (1, 0), (0, -1), (0, 1) };
        foreach (var (dx, dz) in offsets)
        {
            if (world.GetVoxel(x + dx, capY, z + dz).IsAir)
            {
                UnifiedPotentialField.CommitVoxelConservative(world, x + dx, capY, z + dz, in capRim, _unifiedField);
            }
        }

        // Crown top center
        Voxel capCrown = Voxel.CreateSolid(MaterialId.FloraSporeCap, 298, bioluminescence: 250);
        UnifiedPotentialField.CommitVoxelConservative(world, x, capY + 1, z, in capCrown, _unifiedField);
        return true;
    }

    /// <summary>
    /// Executes a discrete 60Hz micro-tick step across all registered cavern crops.
    /// 0-byte steady-state GC allocation.
    /// </summary>
    public void StepTick(VoxelWorld world, ulong microTickIndex, float deltaSeconds)
    {
        if (_crops.Count == 0 || deltaSeconds <= 0f) return;

        float step = deltaSeconds * BaseGrowthRatePerSecond * GrowthSpeedMultiplier;

        for (int i = 0; i < _crops.Count; i++)
        {
            ref PlumpHelmetCrop crop = ref _crops[i];
            if (!crop.Active) continue;

            // Sample underlying mud silt moisture
            Voxel floorVoxel = world.GetVoxel(crop.WorldX, crop.WorldY - 1, crop.WorldZ);
            float voxelMoisture = !floorVoxel.IsSolid
                ? 0.0f
                : GetMoistureMultiplier(floorVoxel.CustomData.MudSilt);

            int boundSlotIdx = -1;
            if (_unifiedField != null)
            {
                boundSlotIdx = _unifiedField.EnsureCropSlot(
                    crop.WorldX,
                    crop.WorldY,
                    crop.WorldZ,
                    (ushort)MaterialId.FloraPlumpHelmet);

                if (boundSlotIdx >= 0 && _unifiedField.TryGetCropSlot(crop.WorldX, crop.WorldY, crop.WorldZ, out SparseCropSlot slot))
                {
                    float voxelMoisture01 = Math.Clamp(voxelMoisture / 1.25f, 0.0f, 1.0f);

                    // Seed crop-cell moisture from floor cell or voxel silt when higher
                    if (_unifiedField.TryGetCell(crop.WorldX, crop.WorldY - 1, crop.WorldZ, out UnifiedCellState floorCell) &&
                        floorCell.SubstrateMoisture01 > slot.Moisture01)
                    {
                        slot.Moisture01 = Math.Clamp(floorCell.SubstrateMoisture01, 0.0f, 1.0f);
                        _unifiedField.SetCropSlot(crop.WorldX, crop.WorldY, crop.WorldZ, in slot);
                    }

                    if (voxelMoisture01 > slot.Moisture01)
                    {
                        slot.Moisture01 = voxelMoisture01;
                        _unifiedField.SetCropSlot(crop.WorldX, crop.WorldY, crop.WorldZ, in slot);
                    }

                    if (voxelMoisture01 > 0.0f &&
                        _unifiedField.TryGetCell(crop.WorldX, crop.WorldY, crop.WorldZ, out UnifiedCellState cropCell) &&
                        voxelMoisture01 > cropCell.SubstrateMoisture01)
                    {
                        _unifiedField.AddTrophicBiomass(
                            crop.WorldX,
                            crop.WorldY,
                            crop.WorldZ,
                            0.0f,
                            voxelMoisture01 - cropCell.SubstrateMoisture01);
                    }

                    if (slot.LastStepTick != microTickIndex)
                    {
                        _unifiedField.StepCropSlot(boundSlotIdx, microTickIndex, deltaSeconds);
                    }

                    if (_unifiedField.TryGetCropSlot(crop.WorldX, crop.WorldY, crop.WorldZ, out SparseCropSlot steppedSlot))
                    {
                        float fieldMoistureMult = Math.Clamp(steppedSlot.Moisture01 * 1.25f, 0.0f, 1.25f);
                        crop.MoistureMultiplier = MathF.Max(voxelMoisture, fieldMoistureMult);
                        if (steppedSlot.GrowthProgress01 > crop.GrowthProgress)
                        {
                            crop.GrowthProgress = Math.Clamp(steppedSlot.GrowthProgress01, 0.0f, 1.0f);
                        }
                    }
                    else
                    {
                        crop.MoistureMultiplier = voxelMoisture;
                    }
                }
                else
                {
                    crop.MoistureMultiplier = voxelMoisture;
                }
            }
            else
            {
                crop.MoistureMultiplier = voxelMoisture;
            }

            if (crop.MoistureMultiplier <= 0f)
            {
                // Stalled growth due to dry barren bedrock
                continue;
            }

            // Advance growth progress accelerated by moisture and mineral-rich alluvial silt
            float effectiveStep = step * crop.MoistureMultiplier * Math.Max(1.0f, crop.AlluvialFertilityMultiplier);
            crop.GrowthProgress = Math.Min(1.0f, crop.GrowthProgress + effectiveStep);

            if (_unifiedField != null && boundSlotIdx >= 0 &&
                _unifiedField.TryGetCropSlot(crop.WorldX, crop.WorldY, crop.WorldZ, out SparseCropSlot syncSlot))
            {
                syncSlot.GrowthProgress01 = crop.GrowthProgress;
                float minBiomass = 0.05f + crop.GrowthProgress * 0.45f;
                if (syncSlot.BiomassKg < minBiomass)
                {
                    syncSlot.BiomassKg = minBiomass;
                }
                _unifiedField.SetCropSlot(crop.WorldX, crop.WorldY, crop.WorldZ, in syncSlot);
            }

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
                UpdateVoxelPresentation(crop.WorldX, crop.WorldY, crop.WorldZ, ref crop, world, _unifiedField);
            }
        }

        // Natural Spore Diffusion across adjacent arable mud silt
        if (EnableNaturalSporeDispersal && (microTickIndex % 120 == 0) && _crops.Count < MaxCapacity)
        {
            PerformSporeDispersal(world, microTickIndex);
        }
    }

    private void PerformSporeDispersal(VoxelWorld world, ulong microTickIndex)
    {
        int initialCount = _crops.Count;
        for (int i = 0; i < initialCount && _crops.Count < MaxCapacity; i++)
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
        total = _crops.Count;
        spores = 0;
        sprouts = 0;
        stalks = 0;
        mature = 0;
        harvested = 0;

        for (int i = 0; i < _crops.Count; i++)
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

    private static void UpdateVoxelPresentation(int x, int y, int z, ref PlumpHelmetCrop crop, VoxelWorld world, UnifiedPotentialField? field)
    {
        byte bioluminescence = crop.Stage switch
        {
            FungalGrowthStage.Spores => 20,
            FungalGrowthStage.Sprout => 45,
            FungalGrowthStage.Stalk => 75,
            FungalGrowthStage.Mature => 125,
            _ => 0
        };

        Voxel floraVoxel = Voxel.CreateSolid(MaterialId.FloraPlumpHelmet, 298, bioluminescence);
        UnifiedPotentialField.CommitVoxelConservative(world, x, y, z, in floraVoxel, field);
    }

    private void SyncCropToUnifiedField(in PlumpHelmetCrop crop)
    {
        if (_unifiedField == null) return;
        int idx = _unifiedField.EnsureCropSlot(crop.WorldX, crop.WorldY, crop.WorldZ, (ushort)MaterialId.FloraPlumpHelmet);
        if (idx < 0) return;

        if (!_unifiedField.TryGetCropSlot(crop.WorldX, crop.WorldY, crop.WorldZ, out SparseCropSlot slot))
        {
            return;
        }

        slot.GrowthProgress01 = Math.Clamp(crop.GrowthProgress, 0.0f, 1.0f);
        slot.Moisture01 = Math.Clamp(crop.MoistureMultiplier / 1.25f, 0.0f, 1.0f);
        float minBiomass = 0.05f + slot.GrowthProgress01 * 0.45f;
        if (slot.BiomassKg < minBiomass)
        {
            slot.BiomassKg = minBiomass;
        }
        _unifiedField.SetCropSlot(crop.WorldX, crop.WorldY, crop.WorldZ, in slot);
    }

    private int FindCropIndex(int x, int y, int z)
    {
        for (int i = 0; i < _crops.Count; i++)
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
