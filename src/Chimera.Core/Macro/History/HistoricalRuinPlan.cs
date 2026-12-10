using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Chimera.Core.Macro.Materials;
using Chimera.Core.MathEngine;
using Chimera.Core.Voxels;

namespace Chimera.Core.Macro.History;

/// <summary>The role of one ruin voxel. Only a foundation voxel may replace terrain; all others go into air only.</summary>
public enum RuinVoxelKind : byte
{
    Foundation = 0,
    Wall = 1,
    Rubble = 2
}

/// <summary>One voxel of a ruin plan, in world coordinates.</summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public readonly struct RuinVoxel
{
    public readonly int X;
    public readonly int Y;
    public readonly int Z;
    public readonly MaterialId Material;
    public readonly RuinVoxelKind Kind;

    public RuinVoxel(int x, int y, int z, MaterialId material, RuinVoxelKind kind)
    {
        X = x;
        Y = y;
        Z = z;
        Material = material;
        Kind = kind;
    }
}

/// <summary>Why a ruin site was not placed.</summary>
public enum RuinSkipReason : byte
{
    None = 0,
    OutsideWorldBounds = 1,
    UnderWater = 2,
    NearKeepOutZone = 3,
    WorldCapReached = 4,
    OverlapsRuin = 5
}

/// <summary>A circle (x, z, radius) where no ruin may stand: the shelter, the elven grove, a living capital, the Hero spawn.</summary>
public readonly record struct RuinKeepOutZone(int X, int Z, int Radius);

/// <summary>Ruin tuning from the slider bank (ids 980 - 988).</summary>
public readonly struct HistoricalRuinSettings
{
    public float AreaPerPerson { get; }
    public int MinHalfSize { get; }
    public int MaxHalfSize { get; }
    public int OriginalWallHeight { get; }
    public float WallLossPerCentury { get; }
    public int MaxVoxels { get; }
    public int TimberLifetimeYears { get; }
    public int SiteMargin { get; }
    public int RuinsPerWorldCap { get; }

    public HistoricalRuinSettings(float areaPerPerson, int minHalfSize, int maxHalfSize, int originalWallHeight, float wallLossPerCentury,
        int maxVoxels, int timberLifetimeYears, int siteMargin, int ruinsPerWorldCap)
    {
        AreaPerPerson = Math.Max(0.0f, areaPerPerson);
        MinHalfSize = Math.Max(1, minHalfSize);
        MaxHalfSize = Math.Max(MinHalfSize, maxHalfSize);
        OriginalWallHeight = Math.Max(1, originalWallHeight);
        WallLossPerCentury = Math.Max(0.0f, wallLossPerCentury);
        MaxVoxels = Math.Max(1, maxVoxels);
        TimberLifetimeYears = Math.Max(1, timberLifetimeYears);
        SiteMargin = Math.Max(0, siteMargin);
        RuinsPerWorldCap = Math.Max(0, ruinsPerWorldCap);
    }

    public static HistoricalRuinSettings Default { get; } = FromBank(new ContinuousParameterBank());

    public static HistoricalRuinSettings FromBank(ContinuousParameterBank bank)
    {
        ArgumentNullException.ThrowIfNull(bank);
        return new HistoricalRuinSettings(
            bank.GetSliderValue(SliderId.RuinAreaPerPerson),
            (int)bank.GetSliderValue(SliderId.RuinMinHalfSize),
            (int)bank.GetSliderValue(SliderId.RuinMaxHalfSize),
            (int)bank.GetSliderValue(SliderId.RuinOriginalWallHeight),
            bank.GetSliderValue(SliderId.RuinWallLossPerCentury),
            (int)bank.GetSliderValue(SliderId.RuinMaxVoxels),
            (int)bank.GetSliderValue(SliderId.RuinTimberLifetimeYears),
            (int)bank.GetSliderValue(SliderId.RuinSiteMargin),
            (int)bank.GetSliderValue(SliderId.RuinsPerWorldCap));
    }
}

/// <summary>
/// The voxel plan of one ruin from its history: a square wall ring whose size comes from the peak population,
/// whose remaining height falls with the age of the ruin, with rubble at the wall feet (the removed volume is conserved:
/// rubble voxels = removed wall voxels, exact, unless the voxel cap truncates the plan) and a breach toward the enemy after a war.
/// Materials by people: dwarves granite (hard stone; the terrain query has no material sampler, so it is not the local rock);
/// humans limestone with an oak top course that rots away after the timber lifetime; elves dead redwood (their living-wood halls)
/// that rots to a humus ring after the timber lifetime; goblins rough basalt.
/// Deterministic from the seed and the site. Zero allocation after construction (one pre-sized buffer).
/// </summary>
public sealed class HistoricalRuinPlan
{
    private const int YearsPerCentury = 100; // calendar constant
    private const int DoorHeight = 2; // a doorway is two voxels high: the Hero is about 1.8 m tall
    private const int BreachHalfWidth = 1; // the breach is 3 columns wide: the centre column and one each side

    private readonly RuinVoxel[] _voxels;
    private int _count;

    public HistoricalRuinPlan(int capacity) => _voxels = new RuinVoxel[Math.Max(1, capacity)];

    public ReadOnlySpan<RuinVoxel> Voxels => _voxels.AsSpan(0, _count);
    public int HalfSize { get; private set; }
    public int StandingHeight { get; private set; }
    public int RemovedWallVoxels { get; private set; }
    public int RubbleVoxels { get; private set; }
    public bool Truncated { get; private set; }
    public int PolityId { get; private set; }
    public int CenterX { get; private set; }
    public int CenterZ { get; private set; }
    /// <summary>Wall and rubble columns whose ground is at or below sea level (water is not air, so those voxels would not be written). Skip such a plan.</summary>
    public int WetColumns { get; private set; }
    public int MinX { get; private set; }
    public int MaxX { get; private set; }
    public int MinY { get; private set; }
    public int MaxY { get; private set; }
    public int MinZ { get; private set; }
    public int MaxZ { get; private set; }

    /// <summary>Checks the placement rules of a site. Returns <see cref="RuinSkipReason.None"/> when the ruin may stand.</summary>
    public static RuinSkipReason CheckSite(in HistoricalRuinSite site, in ChronicleTerrainQuery terrain, ReadOnlySpan<RuinKeepOutZone> keepOut,
        in HistoricalRuinSettings settings, int worldBound)
    {
        int reach = settings.MaxHalfSize + 2; // the wall ring and the rubble column outside it
        if (Math.Abs(site.X) + reach > worldBound || Math.Abs(site.Z) + reach > worldBound) return RuinSkipReason.OutsideWorldBounds;
        if (!terrain.IsLand(terrain.Elevation(site.X, site.Z))) return RuinSkipReason.UnderWater;
        for (int i = 0; i < keepOut.Length; i++)
        {
            long dx = site.X - keepOut[i].X, dz = site.Z - keepOut[i].Z;
            long limit = keepOut[i].Radius + settings.SiteMargin + reach;
            if ((dx * dx) + (dz * dz) < limit * limit) return RuinSkipReason.NearKeepOutZone;
        }
        return RuinSkipReason.None;
    }

    /// <summary>
    /// Builds the plan. <paramref name="currentYear"/> is the last year of the history; (breachX, breachZ) points from the ruin
    /// toward the enemy for a fall to war (0, 0 means no breach).
    /// </summary>
    public void Build(in HistoricalRuinSite site, int currentYear, ulong worldSeed, in ChronicleTerrainQuery terrain, in HistoricalRuinSettings settings,
        int breachX = 0, int breachZ = 0)
    {
        _count = 0;
        RemovedWallVoxels = 0;
        RubbleVoxels = 0;
        Truncated = false;
        PolityId = site.PolityId;
        CenterX = site.X;
        CenterZ = site.Z;
        WetColumns = 0;

        float side = MathF.Sqrt(site.PeakPopulation * settings.AreaPerPerson);
        HalfSize = Math.Clamp((int)(side / 2.0f), settings.MinHalfSize, settings.MaxHalfSize);
        int age = Math.Max(0, currentYear - site.FallYear);
        StandingHeight = Math.Clamp(settings.OriginalWallHeight - (int)(age * settings.WallLossPerCentury / YearsPerCentury), 0, settings.OriginalWallHeight);
        bool timberGone = age >= settings.TimberLifetimeYears;

        ulong hash = SplitMix64(worldSeed ^ ((ulong)(uint)site.PolityId * 0x9E3779B97F4A7C15UL) ^ ((ulong)(uint)site.X << 32) ^ (uint)site.Z);
        int doorSide = (int)(hash % 4); // 0 north (-z), 1 east (+x), 2 south (+z), 3 west (-x)
        int breachSide = site.FallCause == CivilizationFallCause.War && (breachX != 0 || breachZ != 0) ? SideToward(breachX, breachZ) : -1;

        MinX = site.X - HalfSize - 1; MaxX = site.X + HalfSize + 1;
        MinZ = site.Z - HalfSize - 1; MaxZ = site.Z + HalfSize + 1;
        MinY = int.MaxValue; MaxY = int.MinValue;

        int h = HalfSize;
        for (int side4 = 0; side4 < 4; side4++)
        {
            // Each side owns the columns from -h to h - 1 along it, so the 4 corners are visited one time.
            for (int t = -h; t < h; t++)
            {
                int x, z, outX, outZ;
                switch (side4)
                {
                    case 0: x = site.X + t; z = site.Z - h; outX = 0; outZ = -1; break;
                    case 1: x = site.X + h; z = site.Z + t; outX = 1; outZ = 0; break;
                    case 2: x = site.X - t; z = site.Z + h; outX = 0; outZ = 1; break;
                    default: x = site.X - h; z = site.Z - t; outX = -1; outZ = 0; break;
                }

                int ground = terrain.Elevation(x, z);
                if (!terrain.IsLand(ground)) WetColumns++;
                MaterialId footMaterial = FoundationMaterial(site.SpeciesId, timberGone);
                Add(x, ground, z, footMaterial, RuinVoxelKind.Foundation);

                int standing = StandingHeight;
                if (side4 == breachSide && Math.Abs(t) <= BreachHalfWidth) standing = 0; // the enemy broke the wall here
                bool door = side4 == doorSide && t == 0 && standing >= DoorHeight;

                int removedHere = 0;
                for (int level = 1; level <= settings.OriginalWallHeight; level++)
                {
                    MaterialId m = WallMaterial(site.SpeciesId, level, settings.OriginalWallHeight, timberGone);
                    if (m == MaterialId.None) continue; // rotted away: no wall and no rubble
                    if (level <= standing)
                    {
                        if (door && level <= DoorHeight) continue;
                        Add(x, ground + level, z, m, RuinVoxelKind.Wall);
                    }
                    else
                    {
                        removedHere++;
                    }
                }

                // Rubble at the wall foot: half outside, half inside, so the removed volume stays at the ruin.
                RemovedWallVoxels += removedHere;
                int outside = (removedHere + 1) / 2;
                int inside = removedHere - outside;
                MaterialId rubble = WallMaterial(site.SpeciesId, 1, settings.OriginalWallHeight, timberGone);
                AddRubbleStack(x + outX, z + outZ, outside, rubble, in terrain);
                AddRubbleStack(x - outX, z - outZ, inside, rubble, in terrain);
            }
        }
    }

    private void AddRubbleStack(int x, int z, int count, MaterialId material, in ChronicleTerrainQuery terrain)
    {
        if (count <= 0) return;
        int ground = terrain.Elevation(x, z);
        if (!terrain.IsLand(ground)) WetColumns++;
        for (int k = 1; k <= count; k++)
        {
            if (Add(x, ground + k, z, material, RuinVoxelKind.Rubble)) RubbleVoxels++;
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private bool Add(int x, int y, int z, MaterialId material, RuinVoxelKind kind)
    {
        if (_count >= _voxels.Length) { Truncated = true; return false; }
        _voxels[_count++] = new RuinVoxel(x, y, z, material, kind);
        if (y < MinY) MinY = y;
        if (y > MaxY) MaxY = y;
        return true;
    }

    private static int SideToward(int dx, int dz) =>
        Math.Abs(dx) >= Math.Abs(dz) ? (dx > 0 ? 1 : 3) : (dz > 0 ? 2 : 0);

    /// <summary>Wall material of a level for a people. None means the material rotted away.</summary>
    public static MaterialId WallMaterial(byte speciesId, int level, int wallHeight, bool timberGone) => speciesId switch
    {
        1 => MaterialId.RockGranite,
        2 => timberGone ? MaterialId.None : MaterialId.WoodRedwood,
        3 => level == wallHeight ? (timberGone ? MaterialId.None : MaterialId.WoodOak) : MaterialId.RockLimestone,
        _ => MaterialId.RockBasalt
    };

    private static MaterialId FoundationMaterial(byte speciesId, bool timberGone) => speciesId switch
    {
        2 => timberGone ? MaterialId.SoilHumus : MaterialId.WoodRedwood,
        _ => WallMaterial(speciesId, 1, 2, timberGone)
    };

    private static ulong SplitMix64(ulong x)
    {
        x += 0x9E3779B97F4A7C15UL;
        x = (x ^ (x >> 30)) * 0xBF58476D1CE4E5B9UL;
        x = (x ^ (x >> 27)) * 0x94D049BB133111EBUL;
        return x ^ (x >> 31);
    }
}

/// <summary>
/// The ruins of one world, applied by chunk generation: each generated chunk gets the ruin voxels inside it, so a ruin
/// survives unload, reload and any load order. Built before the simulation worker starts; read-only after.
/// </summary>
public sealed class HistoricalRuinRegistry
{
    private static readonly ConditionalWeakTable<VoxelWorld, HistoricalRuinRegistry> Registries = new();
    private readonly HistoricalRuinPlan[] _plans;
    private int _count;

    public HistoricalRuinRegistry(int capacity, int voxelsPerRuin)
    {
        _plans = new HistoricalRuinPlan[Math.Max(0, capacity)];
        for (int i = 0; i < _plans.Length; i++) _plans[i] = new HistoricalRuinPlan(voxelsPerRuin);
    }

    public int Count => _count;
    public HistoricalRuinPlan this[int index] => _plans[index];

    /// <summary>The next free plan to build, or null when the registry is full.</summary>
    public HistoricalRuinPlan? NextFreePlan() => _count < _plans.Length ? _plans[_count] : null;

    /// <summary>Keeps the plan returned by <see cref="NextFreePlan"/>.</summary>
    public void CommitPlan() => _count++;

    /// <summary>The footprint of placed ruin <paramref name="index"/> (0 to Count - 1): centre and half size, rubble ring included (HalfSize + 1).</summary>
    public RuinKeepOutZone GetPlacedRuinFootprint(int index) => new(_plans[index].CenterX, _plans[index].CenterZ, _plans[index].HalfSize + 1);

    /// <summary>True when the box of <paramref name="candidate"/> (walls and rubble) touches the box of a placed ruin.</summary>
    public bool OverlapsPlacedRuin(HistoricalRuinPlan candidate)
    {
        for (int i = 0; i < _count; i++)
        {
            var p = _plans[i];
            if (candidate.MinX <= p.MaxX && candidate.MaxX >= p.MinX && candidate.MinZ <= p.MaxZ && candidate.MaxZ >= p.MinZ) return true;
        }
        return false;
    }

    /// <summary>True when a placed ruin belongs to this polity.</summary>
    public bool HasPolity(int polityId)
    {
        for (int i = 0; i < _count; i++) if (_plans[i].PolityId == polityId) return true;
        return false;
    }

    /// <summary>Makes chunk generation of <paramref name="world"/> apply these ruins.</summary>
    public void AttachTo(VoxelWorld world)
    {
        ArgumentNullException.ThrowIfNull(world);
        Registries.AddOrUpdate(world, this);
    }

    /// <summary>Called by chunk generation after the terrain and the structures of a chunk. Zero allocation.</summary>
    public static void ApplyToChunk(VoxelWorld world, ChunkCoord coord)
    {
        if (Registries.TryGetValue(world, out var registry)) registry.Apply(world, coord);
    }

    /// <summary>Applies the ruins to every chunk that exists now (the first region is generated without the chunk path).</summary>
    public void ApplyToExistingChunks(VoxelWorld world)
    {
        for (int p = 0; p < _count; p++)
        {
            var plan = _plans[p];
            for (int cx = FloorDiv(plan.MinX, VoxelChunk.SizeX); cx <= FloorDiv(plan.MaxX, VoxelChunk.SizeX); cx++)
            for (int cy = FloorDiv(plan.MinY, VoxelChunk.SizeY); cy <= FloorDiv(plan.MaxY, VoxelChunk.SizeY); cy++)
            for (int cz = FloorDiv(plan.MinZ, VoxelChunk.SizeZ); cz <= FloorDiv(plan.MaxZ, VoxelChunk.SizeZ); cz++)
            {
                ApplyPlan(world, plan, new ChunkCoord(cx, cy, cz));
            }
        }
    }

    private void Apply(VoxelWorld world, ChunkCoord coord)
    {
        for (int p = 0; p < _count; p++) ApplyPlan(world, _plans[p], coord);
    }

    private static void ApplyPlan(VoxelWorld world, HistoricalRuinPlan plan, ChunkCoord coord)
    {
        int x0 = coord.X * VoxelChunk.SizeX, y0 = coord.Y * VoxelChunk.SizeY, z0 = coord.Z * VoxelChunk.SizeZ;
        if (plan.MaxX < x0 || plan.MinX >= x0 + VoxelChunk.SizeX || plan.MaxY < y0 || plan.MinY >= y0 + VoxelChunk.SizeY ||
            plan.MaxZ < z0 || plan.MinZ >= z0 + VoxelChunk.SizeZ)
        {
            return;
        }
        if (!world.TryGetChunk(coord, out var chunk)) return;

        var voxels = plan.Voxels;
        for (int i = 0; i < voxels.Length; i++)
        {
            ref readonly var v = ref voxels[i];
            int lx = v.X - x0, ly = v.Y - y0, lz = v.Z - z0;
            if ((uint)lx >= VoxelChunk.SizeX || (uint)ly >= VoxelChunk.SizeY || (uint)lz >= VoxelChunk.SizeZ) continue;
            // Only a foundation voxel may replace terrain (to seat the ruin); walls and rubble go into air only.
            if (v.Kind != RuinVoxelKind.Foundation && !chunk.GetVoxel(lx, ly, lz).IsAir) continue;
            chunk.SetVoxel(lx, ly, lz, new Voxel(v.Material));
        }
    }

    private static int FloorDiv(int a, int b) => a >= 0 ? a / b : ((a - b + 1) / b);
}
