using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using Chimera.Core.Physics;
using Chimera.Core.Voxels;

namespace Chimera.Core.Navigation;

/// <summary>
/// Per-cell passability classification produced by <see cref="WalkabilitySliceExporter"/>.
/// </summary>
public enum WalkabilityCellState : byte
{
    Blocked = 0,
    PassableExact = 1,
    PassableStep = 2
}

/// <summary>
/// Zero-allocation summary metrics from a 2D walkability slice evaluation.
/// </summary>
public readonly struct WalkabilitySliceSummary
{
    public readonly int Width;
    public readonly int Height;
    public readonly int CenterX;
    public readonly int CenterY;
    public readonly int CenterZ;
    public readonly int PassableCells;
    public readonly int BlockedCells;
    public readonly bool CenterPassable;

    public int TotalCells => Width * Height;

    public WalkabilitySliceSummary(
        int width,
        int height,
        int centerX,
        int centerY,
        int centerZ,
        int passableCells,
        int blockedCells,
        bool centerPassable)
    {
        Width = width;
        Height = height;
        CenterX = centerX;
        CenterY = centerY;
        CenterZ = centerZ;
        PassableCells = passableCells;
        BlockedCells = blockedCells;
        CenterPassable = centerPassable;
    }
}

/// <summary>
/// Pure-C# 2D horizontal walkability slice evaluator and RGBA8 exporter.
/// Combines <see cref="VoxelPathfinder.IsValidStandPosition(IVoxelVolume, int, int, int)"/>
/// and <see cref="AabbVoxelCollider.Overlaps(IVoxelVolume, in Aabb)"/> into a green (passable)
/// vs red (blocked/trapped) diagnostic buffer using caller-owned <see cref="Span{T}"/> with 0B steady-state GC.
/// </summary>
public static class WalkabilitySliceExporter
{
    /// <summary>Default humanoid collider half-extents matching hero/colonist physics bounds.</summary>
    public static readonly Vector3 DefaultBodyHalfExtents = new(0.3f, 0.9f, 0.3f);

    /// <summary>
    /// Evaluates whether a standing floor voxel at (<paramref name="x"/>, <paramref name="floorY"/>, <paramref name="z"/>)
    /// is passable by both <see cref="VoxelPathfinder"/> headroom/support rules and <see cref="AabbVoxelCollider"/> swept bounds.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool IsCellPassable(IVoxelVolume volume, int x, int floorY, int z, Vector3 halfExtents)
    {
        ArgumentNullException.ThrowIfNull(volume);
        if (!VoxelPathfinder.IsValidStandPosition(volume, x, floorY, z))
        {
            return false;
        }

        Vector3 feet = new(x + 0.5f, floorY + 1.0f, z + 0.5f);
        return !AabbVoxelCollider.Overlaps(volume, Aabb.FromFeetCenter(feet, halfExtents));
    }

    /// <summary>
    /// Evaluates a 2D slice of size <paramref name="width"/> x <paramref name="height"/> centered at
    /// (<paramref name="centerX"/>, <paramref name="centerY"/>, <paramref name="centerZ"/>), where
    /// <paramref name="centerY"/> is the standing floor voxel Y coordinate, and writes RGBA8 pixels into
    /// <paramref name="rgbaBuffer"/> (green = passable, red = blocked/trapped).
    /// </summary>
    public static WalkabilitySliceSummary ExportSliceRgba(
        IVoxelVolume volume,
        int centerX,
        int centerY,
        int centerZ,
        int width,
        int height,
        Span<byte> rgbaBuffer,
        int verticalSearchRadius = 0,
        Vector3? bodyHalfExtents = null)
    {
        ArgumentNullException.ThrowIfNull(volume);
        if (width <= 0) throw new ArgumentOutOfRangeException(nameof(width));
        if (height <= 0) throw new ArgumentOutOfRangeException(nameof(height));
        if (verticalSearchRadius < 0) throw new ArgumentOutOfRangeException(nameof(verticalSearchRadius));

        int requiredBytes = width * height * 4;
        if (rgbaBuffer.Length < requiredBytes)
        {
            throw new ArgumentException($"RGBA buffer must be at least {requiredBytes} bytes.", nameof(rgbaBuffer));
        }

        Vector3 halfExtents = bodyHalfExtents ?? DefaultBodyHalfExtents;
        int minX = centerX - (width / 2);
        int minZ = centerZ - (height / 2);

        int passableCount = 0;
        int blockedCount = 0;
        bool centerPassable = false;

        for (int gz = 0; gz < height; gz++)
        {
            int wz = minZ + gz;
            int rowOffset = gz * width * 4;

            for (int gx = 0; gx < width; gx++)
            {
                int wx = minX + gx;
                WalkabilityCellState state = ClassifyColumn(volume, wx, centerY, wz, verticalSearchRadius, halfExtents);
                bool isCenter = wx == centerX && wz == centerZ;
                bool passable = state != WalkabilityCellState.Blocked;

                if (passable) passableCount++;
                else blockedCount++;
                if (isCenter) centerPassable = passable;

                int pixelOffset = rowOffset + (gx * 4);
                WriteCellColor(rgbaBuffer.Slice(pixelOffset, 4), state, isCenter, ((wx + wz) & 1) == 0);
            }
        }

        return new WalkabilitySliceSummary(
            width,
            height,
            centerX,
            centerY,
            centerZ,
            passableCount,
            blockedCount,
            centerPassable);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static WalkabilityCellState ClassifyColumn(
        IVoxelVolume volume,
        int wx,
        int centerFloorY,
        int wz,
        int verticalSearchRadius,
        Vector3 halfExtents)
    {
        if (IsCellPassable(volume, wx, centerFloorY, wz, halfExtents))
        {
            return WalkabilityCellState.PassableExact;
        }

        for (int d = 1; d <= verticalSearchRadius; d++)
        {
            if (IsCellPassable(volume, wx, centerFloorY + d, wz, halfExtents) ||
                IsCellPassable(volume, wx, centerFloorY - d, wz, halfExtents))
            {
                return WalkabilityCellState.PassableStep;
            }
        }

        return WalkabilityCellState.Blocked;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void WriteCellColor(Span<byte> px, WalkabilityCellState state, bool isCenter, bool checkerEven)
    {
        if (isCenter)
        {
            if (state != WalkabilityCellState.Blocked)
            {
                // Center passable highlight (bright mint/cyan-green)
                px[0] = 96;
                px[1] = 248;
                px[2] = 176;
                px[3] = 255;
            }
            else
            {
                // Center trapped highlight (bright alert crimson/amber)
                px[0] = 255;
                px[1] = 72;
                px[2] = 72;
                px[3] = 255;
            }
            return;
        }

        switch (state)
        {
            case WalkabilityCellState.PassableExact:
                px[0] = checkerEven ? (byte)52 : (byte)42;
                px[1] = checkerEven ? (byte)198 : (byte)176;
                px[2] = checkerEven ? (byte)108 : (byte)94;
                px[3] = 240;
                break;

            case WalkabilityCellState.PassableStep:
                px[0] = checkerEven ? (byte)44 : (byte)36;
                px[1] = checkerEven ? (byte)154 : (byte)138;
                px[2] = checkerEven ? (byte)88 : (byte)78;
                px[3] = 235;
                break;

            default:
                px[0] = checkerEven ? (byte)214 : (byte)190;
                px[1] = checkerEven ? (byte)58 : (byte)48;
                px[2] = checkerEven ? (byte)58 : (byte)48;
                px[3] = 240;
                break;
        }
    }
}
