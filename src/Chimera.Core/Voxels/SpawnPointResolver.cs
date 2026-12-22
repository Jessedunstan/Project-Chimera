using System;
using System.Numerics;
using Chimera.Core.Macro.Geology;

namespace Chimera.Core.Voxels;

/// <summary>
/// Deterministic spawn point resolver adhering to Minecraft/voxel standards:
/// 1. Searches within a configurable radius (canonical: 500 meters) around world origin (0, 0).
/// 2. Ensures the player never spawns entombed or inside solid matter.
/// 3. Guarantees solid grounded footing and 2 blocks of clear open-air headroom above.
/// </summary>
public static class SpawnPointResolver
{
    public const int DefaultSpawnRadiusMeters = 500;

    /// <summary>
    /// Resolves a safe, grounded surface spawn position with open-air headroom within <paramref name="maxRadiusMeters"/> of origin.
    /// Uses deterministic 64-bit noise hashing so the initial spawn point for a given seed is strictly reproducible.
    /// </summary>
    public static Vector3 FindSafeSurfaceSpawn(GeologicalStratigraphyGenerator stratigraphy, ulong worldSeed, int maxRadiusMeters = DefaultSpawnRadiusMeters)
    {
        ArgumentNullException.ThrowIfNull(stratigraphy);

        // Try up to 32 candidate locations derived deterministically from the world seed
        for (int attempt = 0; attempt < 32; attempt++)
        {
            ulong hash = DeterministicHash(worldSeed, (ulong)attempt);

            // Derive (x, z) coordinates in [-maxRadiusMeters, +maxRadiusMeters]
            int x = (int)((hash & 0xFFFF_FFFFUL) % (ulong)(maxRadiusMeters * 2 + 1)) - maxRadiusMeters;
            int z = (int)(((hash >> 32) & 0xFFFF_FFFFUL) % (ulong)(maxRadiusMeters * 2 + 1)) - maxRadiusMeters;

            if (IsDryStandableColumn(stratigraphy, x, z, out int surfaceY))
            {
                // Safe spawn found! Feet rest on top face of surfaceY (surfaceY + 1.0f)
                return new Vector3(x + 0.5f, surfaceY + 1.0f, z + 0.5f);
            }
        }

        // Fallback: the nearest dry column to the origin; expand search to 2048m so oceanic plates never spawn underwater.
        var near = FindNearestDryStandable(stratigraphy, 0, 0, maxRadiusMeters);
        if (near.Y > stratigraphy.SeaLevelY)
        {
            return near;
        }
        return FindNearestDryStandable(stratigraphy, 0, 0, Math.Max(maxRadiusMeters, 2048));
    }

    /// <summary>
    /// True when the column has solid ground at its surface, and the feet and head cells above it are open air: not
    /// sea or lake water (the generator fills each cell above the surface up to sea level with water).
    /// </summary>
    public static bool IsDryStandableColumn(GeologicalStratigraphyGenerator stratigraphy, int x, int z, out int surfaceY)
    {
        ArgumentNullException.ThrowIfNull(stratigraphy);
        surfaceY = stratigraphy.GetSurfaceElevation(x, z);
        if (surfaceY < stratigraphy.SeaLevelY) return false;
        if (!stratigraphy.SampleVoxel(x, surfaceY, z).IsSolid) return false;
        return IsOpenDryAir(stratigraphy.SampleVoxel(x, surfaceY + 1, z)) && IsOpenDryAir(stratigraphy.SampleVoxel(x, surfaceY + 2, z));
    }

    /// <summary>
    /// Searches square rings of 4 m steps outward from (<paramref name="startX"/>, <paramref name="startZ"/>) for the
    /// nearest dry standable column, at most <paramref name="maxRadiusMeters"/> away. Returns the feet position. If there
    /// is none, returns the start column surface.
    /// </summary>
    public static Vector3 FindNearestDryStandable(GeologicalStratigraphyGenerator stratigraphy, int startX, int startZ, int maxRadiusMeters = DefaultSpawnRadiusMeters)
    {
        ArgumentNullException.ThrowIfNull(stratigraphy);
        const int step = 4;
        for (int r = 0; r <= maxRadiusMeters; r += step)
        {
            for (int dz = -r; dz <= r; dz += step)
            {
                for (int dx = -r; dx <= r; dx += step)
                {
                    if (Math.Max(Math.Abs(dx), Math.Abs(dz)) != r) continue; // ring cells only
                    if (IsDryStandableColumn(stratigraphy, startX + dx, startZ + dz, out int surfaceY))
                    {
                        return new Vector3(startX + dx + 0.5f, surfaceY + 1.0f, startZ + dz + 0.5f);
                    }
                }
            }
        }

        int fallbackY = stratigraphy.GetSurfaceElevation(startX, startZ);
        return new Vector3(startX + 0.5f, fallbackY + 1.0f, startZ + 0.5f);
    }

    /// <summary>The Hero start and the world start of a session.</summary>
    /// <param name="Hero">Where the Hero stands: the saved position, if it passes <see cref="IsStandableSavedPosition"/>, else the world start.</param>
    /// <param name="World">The start position of the seed (<see cref="FindSafeSurfaceSpawn"/>): the shelter, the structures and the first chunks go here.</param>
    public readonly record struct StartPositions(Vector3 Hero, Vector3 World, bool UsesSavedPosition);

    /// <summary>
    /// Resolves the start of a session. The world start depends on the seed only, so a saved Hero position far away does
    /// not move the shelter or the structures. The Hero starts at the saved position when it is standable.
    /// </summary>
    public static StartPositions ResolveStartPositions(GeologicalStratigraphyGenerator stratigraphy, ulong worldSeed, Vector3? savedHeroPosition)
    {
        ArgumentNullException.ThrowIfNull(stratigraphy);
        Vector3 world = FindSafeSurfaceSpawn(stratigraphy, worldSeed, DefaultSpawnRadiusMeters);
        if (savedHeroPosition is { } saved && IsStandableSavedPosition(stratigraphy, saved))
        {
            return new StartPositions(saved, world, UsesSavedPosition: true);
        }
        return new StartPositions(world, world, UsesSavedPosition: false);
    }

    /// <summary>
    /// The stand rule of a saved position: a dry standable column (not sea or lake water), the feet within 24 m of the
    /// standing height over the ground surface, and above 8 m (a session saved while falling in unstreamed air fails).
    /// </summary>
    public static bool IsStandableSavedPosition(GeologicalStratigraphyGenerator stratigraphy, Vector3 feet)
    {
        ArgumentNullException.ThrowIfNull(stratigraphy);
        if (!IsDryStandableColumn(stratigraphy, (int)MathF.Floor(feet.X), (int)MathF.Floor(feet.Z), out int surfaceY)) return false;
        return MathF.Abs(feet.Y - (surfaceY + 1.0f)) <= 24.0f && feet.Y > 8.0f;
    }

    /// <summary>The search bound for the dry arrival column of a surface teleport, in meters (a bound on the search).</summary>
    public const int TeleportDryLandSearchRadiusMeters = 64;

    /// <summary>
    /// The arrival position of a teleport to the surface at (<paramref name="x"/>, <paramref name="z"/>): that column when it is
    /// dry and standable (<see cref="IsDryStandableColumn"/>), else the nearest dry standable column
    /// (<see cref="FindNearestDryStandable"/>), so the Hero does not arrive in sea or lake water. Y is the continuous surface
    /// of the arrival column plus <paramref name="heightAboveSurface"/>.
    /// </summary>
    public static Vector3 ResolveDrySurfaceArrival(GeologicalStratigraphyGenerator stratigraphy, float x, float z, float heightAboveSurface, int maxRadiusMeters = TeleportDryLandSearchRadiusMeters)
    {
        ArgumentNullException.ThrowIfNull(stratigraphy);
        int columnX = (int)MathF.Floor(x);
        int columnZ = (int)MathF.Floor(z);
        if (!IsDryStandableColumn(stratigraphy, columnX, columnZ, out _))
        {
            Vector3 dry = FindNearestDryStandable(stratigraphy, columnX, columnZ, maxRadiusMeters);
            x = dry.X;
            z = dry.Z;
        }
        return new Vector3(x, stratigraphy.GetContinuousSurfaceElevation(x, z) + heightAboveSurface, z);
    }

    private static bool IsOpenDryAir(StratumSample sample) => sample.IsAir && sample.EffectiveMaterial == Chimera.Core.Macro.Materials.MaterialId.None;

    private static ulong DeterministicHash(ulong seed, ulong salt)
    {
        ulong h = seed ^ (salt * 0x517cc1b727220a95UL);
        h ^= h >> 30;
        h *= 0xbf58476d1ce4e5b9UL;
        h ^= h >> 27;
        h *= 0x94d049bb133111ebUL;
        h ^= h >> 31;
        return h;
    }
}
