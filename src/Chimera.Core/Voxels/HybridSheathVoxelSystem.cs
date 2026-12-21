using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Chimera.Core.Macro.Materials;

namespace Chimera.Core.Voxels;

/// <summary>
/// Phase 5A: Authoritative archetype for objects that pair a tight-wrapped AAA smooth outer sheath
/// with an underlying destructible <see cref="IsotropicMicroVoxelGrid"/>.
/// </summary>
public enum SheathPropArchetype : byte
{
    None = 0,
    Candle = 1,
    Wheel = 2,
    Ball = 3,
    Pottery = 4,
    OrnateTap = 5,
    Anvil = 6,
    Pickaxe = 7,
    Battleaxe = 8,
    Dagger = 9,
    Warhammer = 10,
    Shield = 11,
    Breastplate = 12,
    WorkstationFurnace = 13,
    WorkstationGrinder = 14
}

/// <summary>
/// Unmanaged Phase 5A profile defining the underlying micro-voxel grid dimensions,
/// sheath curvature tightness, and brittle-shatter threshold for a <see cref="SheathPropArchetype"/>.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public readonly struct HybridSheathProfile
{
    public SheathPropArchetype Archetype { get; }
    public MaterialId DefaultMaterial { get; }
    public byte DimX { get; }
    public byte DimY { get; }
    public byte DimZ { get; }
    public float VoxelSizeMeters { get; }
    public float SheathCurvature01 { get; }
    public bool IsBrittleShatter { get; }
    public float ShatterEnergyThresholdJ { get; }

    public HybridSheathProfile(
        SheathPropArchetype archetype,
        MaterialId defaultMaterial,
        byte dimX,
        byte dimY,
        byte dimZ,
        float voxelSizeMeters,
        float sheathCurvature01,
        bool isBrittleShatter,
        float shatterEnergyThresholdJ)
    {
        Archetype = archetype;
        DefaultMaterial = defaultMaterial;
        DimX = dimX;
        DimY = dimY;
        DimZ = dimZ;
        VoxelSizeMeters = voxelSizeMeters;
        SheathCurvature01 = sheathCurvature01;
        IsBrittleShatter = isBrittleShatter;
        ShatterEnergyThresholdJ = shatterEnergyThresholdJ;
    }

    public Vector3 HalfExtents => new(
        DimX * VoxelSizeMeters * 0.5f,
        DimY * VoxelSizeMeters * 0.5f,
        DimZ * VoxelSizeMeters * 0.5f);
}

/// <summary>
/// Pure C# O(1) registry and implicit-SDF voxelizer for Phase 5A/5B hybrid sheath-voxel props,
/// tools, weapons, armor, and workstations. Zero heap allocations on steady-state queries.
/// </summary>
public static class HybridSheathVoxelRegistry
{
    private const int ArchetypeCount = 15;
    private static readonly HybridSheathProfile[] Profiles = BuildProfiles();

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static HybridSheathProfile GetProfile(SheathPropArchetype archetype)
    {
        byte idx = (byte)archetype;
        return idx < ArchetypeCount ? Profiles[idx] : Profiles[0];
    }

    /// <summary>
    /// Deterministically populates an <see cref="IsotropicMicroVoxelGrid"/> matching the exact
    /// physical silhouette of <paramref name="archetype"/>.
    /// </summary>
    public static IsotropicMicroVoxelGrid BuildMicroGrid(SheathPropArchetype archetype)
    {
        HybridSheathProfile p = GetProfile(archetype);
        if (archetype == SheathPropArchetype.None)
            return default;

        var grid = new IsotropicMicroVoxelGrid
        {
            DimX = p.DimX,
            DimY = p.DimY,
            DimZ = p.DimZ,
            VoxelSizeMeters = p.VoxelSizeMeters
        };

        float hx = p.DimX * 0.5f;
        float hy = p.DimY * 0.5f;
        float hz = p.DimZ * 0.5f;

        for (int z = 0; z < p.DimZ; z++)
        {
            float nz = ((z + 0.5f) - hz) / MathF.Max(0.5f, hz);
            for (int y = 0; y < p.DimY; y++)
            {
                float ny = ((y + 0.5f) - hy) / MathF.Max(0.5f, hy);
                for (int x = 0; x < p.DimX; x++)
                {
                    float nx = ((x + 0.5f) - hx) / MathF.Max(0.5f, hx);
                    if (EvaluateNormalizedOccupancy(archetype, nx, ny, nz))
                    {
                        grid.SetVoxel(x, y, z, true);
                    }
                }
            }
        }

        // Guarantee at least one core cell so degenerate tiny grids remain valid.
        if (grid.PopCount() == 0)
        {
            grid.SetVoxel(p.DimX / 2, p.DimY / 2, p.DimZ / 2, true);
        }

        return grid;
    }

    /// <summary>
    /// Evaluates whether a normalized local coordinate [-1..1]^3 lies inside the intact
    /// archetype volume. Used both to voxelize the grid and to distinguish intact exterior
    /// sheath faces from newly exposed interior fracture faces.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool EvaluateNormalizedOccupancy(SheathPropArchetype archetype, float nx, float ny, float nz)
    {
        switch (archetype)
        {
            case SheathPropArchetype.Candle:
            {
                float r2 = nx * nx + nz * nz;
                if (ny > 0.65f) return r2 <= 0.14f; // Wick
                return r2 <= 0.72f;                  // Tapered wax body
            }
            case SheathPropArchetype.Wheel:
            {
                float r = MathF.Sqrt(nx * nx + ny * ny);
                bool inRim = r >= 0.62f && r <= 1.0f && MathF.Abs(nz) <= 0.75f;
                bool inHub = r <= 0.28f;
                bool inSpoke = r < 0.70f && (MathF.Abs(nx) <= 0.18f || MathF.Abs(ny) <= 0.18f) && MathF.Abs(nz) <= 0.45f;
                return inRim || inHub || inSpoke;
            }
            case SheathPropArchetype.Ball:
                return (nx * nx + ny * ny + nz * nz) <= 1.0f;

            case SheathPropArchetype.Pottery:
            {
                // Amphora/vase silhouette: narrow base, wide belly, narrow neck, flared rim
                float profileR = 0.55f + 0.35f * MathF.Sin((ny + 0.6f) * 2.1f);
                if (ny > 0.65f) profileR = 0.58f;
                float r = MathF.Sqrt(nx * nx + nz * nz);
                // Hollow interior above base
                if (ny > -0.70f && r < profileR * 0.42f && ny < 0.85f)
                    return false;
                return r <= profileR;
            }
            case SheathPropArchetype.OrnateTap:
            {
                // Base stem + curved gooseneck + spout + cross-handle
                bool stem = (nx * nx + nz * nz) <= 0.22f && ny <= 0.45f;
                bool spout = ny >= 0.20f && ny <= 0.65f && MathF.Abs(nx) <= 0.24f && nz >= -0.1f;
                bool handle = ny >= 0.60f && MathF.Abs(nz) <= 0.22f && MathF.Abs(nx) <= 0.85f;
                return stem || spout || handle;
            }
            case SheathPropArchetype.Anvil:
            {
                bool baseFoot = ny <= -0.35f && MathF.Abs(nx) <= 0.85f && MathF.Abs(nz) <= 0.75f;
                bool waist = ny > -0.35f && ny < 0.25f && MathF.Abs(nx) <= 0.45f && MathF.Abs(nz) <= 0.48f;
                bool hornAndFace = ny >= 0.25f && MathF.Abs(nz) <= (nx > 0.2f ? 0.55f * (1.0f - 0.55f * nx) : 0.65f);
                return baseFoot || waist || hornAndFace;
            }
            case SheathPropArchetype.Pickaxe:
            {
                bool haft = (nx * nx + nz * nz) <= 0.16f && ny <= 0.72f;
                bool head = ny >= 0.45f && ny <= 0.88f && MathF.Abs(nz) <= 0.25f &&
                            MathF.Abs(ny - (0.72f - 0.28f * nx * nx)) <= 0.22f;
                return haft || head;
            }
            case SheathPropArchetype.Battleaxe:
            {
                bool haft = (nx * nx + nz * nz) <= 0.16f && ny <= 0.82f;
                bool blade = ny >= 0.25f && ny <= 0.88f && MathF.Abs(nz) <= 0.22f && MathF.Abs(nx) >= 0.12f;
                return haft || blade;
            }
            case SheathPropArchetype.Dagger:
            {
                bool grip = (nx * nx + nz * nz) <= 0.22f && ny <= -0.25f;
                bool guard = ny >= -0.32f && ny <= -0.14f && MathF.Abs(nz) <= 0.28f && MathF.Abs(nx) <= 0.85f;
                bool blade = ny > -0.14f && MathF.Abs(nx) <= 0.36f * (1.0f - 0.75f * MathF.Max(0f, ny)) && MathF.Abs(nz) <= 0.18f;
                return grip || guard || blade;
            }
            case SheathPropArchetype.Warhammer:
            {
                bool haft = (nx * nx + nz * nz) <= 0.16f && ny <= 0.65f;
                bool head = ny >= 0.38f && ny <= 0.92f && MathF.Abs(nz) <= 0.42f && MathF.Abs(nx) <= 0.95f;
                return haft || head;
            }
            case SheathPropArchetype.Shield:
            {
                float r2 = nx * nx + ny * ny;
                return r2 <= 1.0f && MathF.Abs(nz) <= 0.45f;
            }
            case SheathPropArchetype.Breastplate:
            {
                float torsoR = (nx * nx) / 0.85f + (nz * nz) / 0.65f;
                return torsoR <= 1.0f && torsoR >= 0.28f;
            }
            case SheathPropArchetype.WorkstationFurnace:
            {
                float r2 = nx * nx + nz * nz;
                bool chamber = r2 <= 0.95f && (ny < -0.55f || r2 >= 0.32f || ny > 0.70f);
                return chamber;
            }
            case SheathPropArchetype.WorkstationGrinder:
            {
                bool stand = ny <= 0.05f && MathF.Abs(nx) <= 0.75f && MathF.Abs(nz) <= 0.65f;
                float wheelR = MathF.Sqrt(ny * ny + nz * nz);
                bool stoneWheel = ny >= -0.2f && wheelR <= 0.78f && MathF.Abs(nx) <= 0.35f;
                return stand || stoneWheel;
            }
            default:
                return false;
        }
    }

    /// <summary>
    /// Tight-wraps a local surface vertex onto the smooth AAA outer sheath of <paramref name="archetype"/>,
    /// returning the projected local position and outward normal. Zero heap allocation.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void ProjectToSheathSurface(
        SheathPropArchetype archetype,
        Vector3 localPos,
        Vector3 halfExtents,
        float curvature01,
        out Vector3 projectedPos,
        out Vector3 smoothNormal)
    {
        float blend = Math.Clamp(curvature01, 0f, 1f);
        float len = localPos.Length();
        if (blend <= 0.001f || len <= 1e-5f)
        {
            projectedPos = localPos;
            smoothNormal = len > 1e-5f ? Vector3.Normalize(localPos) : Vector3.UnitY;
            return;
        }

        float invHx = 1.0f / MathF.Max(0.01f, halfExtents.X);
        float invHy = 1.0f / MathF.Max(0.01f, halfExtents.Y);
        float invHz = 1.0f / MathF.Max(0.01f, halfExtents.Z);
        Vector3 normCoords = new(localPos.X * invHx, localPos.Y * invHy, localPos.Z * invHz);

        Vector3 targetCoords = normCoords;
        switch (archetype)
        {
            case SheathPropArchetype.Ball:
            case SheathPropArchetype.Shield:
            {
                float r = normCoords.Length();
                if (r > 1e-4f) targetCoords = normCoords / r;
                if (archetype == SheathPropArchetype.Shield)
                    targetCoords.Z = Math.Clamp(normCoords.Z, -0.45f, 0.45f);
                break;
            }
            case SheathPropArchetype.Candle:
            case SheathPropArchetype.Pottery:
            case SheathPropArchetype.WorkstationFurnace:
            {
                float xzLen = MathF.Sqrt(normCoords.X * normCoords.X + normCoords.Z * normCoords.Z);
                if (xzLen > 1e-4f)
                {
                    float targetR = archetype == SheathPropArchetype.Pottery
                        ? 0.55f + 0.35f * MathF.Sin((normCoords.Y + 0.6f) * 2.1f)
                        : (archetype == SheathPropArchetype.Candle && normCoords.Y > 0.65f ? 0.32f : 0.85f);
                    float scale = targetR / xzLen;
                    // Only pull outer vertices toward the lathe envelope so inner hollow faces stay intact
                    if (xzLen > targetR * 0.55f)
                    {
                        targetCoords.X = normCoords.X * scale;
                        targetCoords.Z = normCoords.Z * scale;
                    }
                }
                break;
            }
            case SheathPropArchetype.Wheel:
            {
                float xyLen = MathF.Sqrt(normCoords.X * normCoords.X + normCoords.Y * normCoords.Y);
                if (xyLen > 0.60f)
                {
                    float scale = 0.96f / xyLen;
                    targetCoords.X = normCoords.X * scale;
                    targetCoords.Y = normCoords.Y * scale;
                }
                break;
            }
            default:
            {
                // Gentle radial smoothing for tools, weapons, armor, and taps
                Vector3 radial = Vector3.Normalize(normCoords);
                targetCoords = Vector3.Lerp(normCoords, radial * MathF.Min(1.0f, normCoords.Length()), 0.45f);
                break;
            }
        }

        Vector3 targetLocal = new(
            targetCoords.X * halfExtents.X,
            targetCoords.Y * halfExtents.Y,
            targetCoords.Z * halfExtents.Z);

        projectedPos = Vector3.Lerp(localPos, targetLocal, blend);
        Vector3 n = projectedPos;
        float nLen = n.Length();
        smoothNormal = nLen > 1e-5f ? n / nLen : Vector3.UnitY;
    }

    private static HybridSheathProfile[] BuildProfiles()
    {
        var arr = new HybridSheathProfile[ArchetypeCount];
        arr[(int)SheathPropArchetype.None] = new HybridSheathProfile(
            SheathPropArchetype.None, MaterialId.None, 0, 0, 0, 0.125f, 0f, false, 9999f);
        arr[(int)SheathPropArchetype.Candle] = new HybridSheathProfile(
            SheathPropArchetype.Candle, MaterialId.SoilClay, 4, 6, 4, 0.08f, 0.85f, false, 18f);
        arr[(int)SheathPropArchetype.Wheel] = new HybridSheathProfile(
            SheathPropArchetype.Wheel, MaterialId.WoodOak, 8, 8, 2, 0.125f, 0.90f, false, 65f);
        arr[(int)SheathPropArchetype.Ball] = new HybridSheathProfile(
            SheathPropArchetype.Ball, MaterialId.MetalBronze, 6, 6, 6, 0.09f, 0.95f, false, 140f);
        arr[(int)SheathPropArchetype.Pottery] = new HybridSheathProfile(
            SheathPropArchetype.Pottery, MaterialId.SoilClay, 6, 8, 6, 0.09f, 0.92f, true, 6.5f);
        arr[(int)SheathPropArchetype.OrnateTap] = new HybridSheathProfile(
            SheathPropArchetype.OrnateTap, MaterialId.MetalCopper, 6, 6, 6, 0.08f, 0.80f, false, 110f);
        arr[(int)SheathPropArchetype.Anvil] = new HybridSheathProfile(
            SheathPropArchetype.Anvil, MaterialId.MetalIron, 8, 6, 5, 0.125f, 0.65f, false, 350f);
        arr[(int)SheathPropArchetype.Pickaxe] = new HybridSheathProfile(
            SheathPropArchetype.Pickaxe, MaterialId.MetalSteel, 8, 10, 2, 0.09f, 0.75f, false, 160f);
        arr[(int)SheathPropArchetype.Battleaxe] = new HybridSheathProfile(
            SheathPropArchetype.Battleaxe, MaterialId.MetalSteel, 8, 10, 2, 0.09f, 0.75f, false, 175f);
        arr[(int)SheathPropArchetype.Dagger] = new HybridSheathProfile(
            SheathPropArchetype.Dagger, MaterialId.MetalSteel, 4, 8, 2, 0.07f, 0.80f, false, 120f);
        arr[(int)SheathPropArchetype.Warhammer] = new HybridSheathProfile(
            SheathPropArchetype.Warhammer, MaterialId.MetalIron, 8, 10, 4, 0.09f, 0.70f, false, 220f);
        arr[(int)SheathPropArchetype.Shield] = new HybridSheathProfile(
            SheathPropArchetype.Shield, MaterialId.WoodOak, 8, 8, 2, 0.10f, 0.85f, false, 95f);
        arr[(int)SheathPropArchetype.Breastplate] = new HybridSheathProfile(
            SheathPropArchetype.Breastplate, MaterialId.MetalSteel, 6, 8, 4, 0.10f, 0.80f, false, 260f);
        arr[(int)SheathPropArchetype.WorkstationFurnace] = new HybridSheathProfile(
            SheathPropArchetype.WorkstationFurnace, MaterialId.RockGranite, 10, 12, 10, 0.125f, 0.70f, false, 320f);
        arr[(int)SheathPropArchetype.WorkstationGrinder] = new HybridSheathProfile(
            SheathPropArchetype.WorkstationGrinder, MaterialId.RockGranite, 8, 8, 8, 0.125f, 0.78f, false, 200f);
        return arr;
    }
}
