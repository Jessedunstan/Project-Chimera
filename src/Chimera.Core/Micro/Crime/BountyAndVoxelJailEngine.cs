using System;
using System.Runtime.InteropServices;
using Chimera.Core.Physics;
using Chimera.Core.Voxels;

namespace Chimera.Core.Micro.Crime;

[Flags]
public enum CrimeKind : byte
{
    None = 0,
    Theft = 1 << 0,
    Assault = 1 << 1,
    Jailbreak = 1 << 2,
}

[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct CrimeBountyRecord
{
    public ulong EntityId;
    public CrimeKind Crimes;
    public float BountyGold;
    public byte IsHogtied;
    public byte IsJailed;
    public int JailCellX;
    public int JailCellY;
    public int JailCellZ;
}

[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct VoxelCellEnclosureResult
{
    public byte IsEnclosed;
    public int BreachCount;
    public int WeakestX;
    public int WeakestY;
    public int WeakestZ;
}

/// <summary>
/// Pure C# Living Crimes, Pickpockets, Rope Hogtying &amp; Voxel Jail Enclosure Engine (Pillar 7B.R2 / CD-5).
/// Zero Godot references; zero steady-state GC allocations.
/// </summary>
public static class BountyAndVoxelJailEngine
{
    /// <summary>
    /// Validates that a 3D VoxelWorld cell has solid floor, ceiling, and perimeter walls
    /// so prisoners cannot walk out without digging or being rescued.
    /// </summary>
    public static VoxelCellEnclosureResult ValidateVoxelCellEnclosure(
        VoxelWorld world,
        int centerX,
        int floorY,
        int centerZ,
        int halfSpanX = 1,
        int interiorHeightY = 2,
        int halfSpanZ = 1)
    {
        ArgumentNullException.ThrowIfNull(world);

        int hx = Math.Clamp(halfSpanX, 1, 4);
        int hy = Math.Clamp(interiorHeightY, 2, 5);
        int hz = Math.Clamp(halfSpanZ, 1, 4);
        int breaches = 0;
        int wx = centerX;
        int wy = floorY;
        int wz = centerZ;

        for (int dy = 0; dy <= hy + 1; dy++)
        {
            int y = floorY + dy;
            bool isFloorOrCeiling = dy == 0 || dy == hy + 1;

            for (int dz = -hz - 1; dz <= hz + 1; dz++)
            {
                for (int dx = -hx - 1; dx <= hx + 1; dx++)
                {
                    bool isPerimeter = Math.Abs(dx) == hx + 1 || Math.Abs(dz) == hz + 1;
                    if (isFloorOrCeiling || isPerimeter)
                    {
                        Voxel v = world.GetVoxel(centerX + dx, y, centerZ + dz);
                        if (!v.IsSolid)
                        {
                            breaches++;
                            wx = centerX + dx;
                            wy = y;
                            wz = centerZ + dz;
                        }
                    }
                }
            }
        }

        return new VoxelCellEnclosureResult
        {
            IsEnclosed = breaches == 0 ? (byte)1 : (byte)0,
            BreachCount = breaches,
            WeakestX = wx,
            WeakestY = wy,
            WeakestZ = wz,
        };
    }

    public static bool TryPickpocketAndTriggerBounty(
        ref CrimeBountyRecord record,
        float stealthRoll01,
        float witnessPerception01,
        float stolenValueGold)
    {
        if (stealthRoll01 >= witnessPerception01)
        {
            return true; // Clean pickpocket
        }

        record.Crimes |= CrimeKind.Theft;
        record.BountyGold += MathF.Max(10.0f, stolenValueGold * 1.5f);
        return false; // Caught -> bounty issued
    }

    public static void HogtieWithGrappleJoint(ref PhysicalGrappleJoint joint, ref CrimeBountyRecord record)
    {
        joint.IsActive = 1;
        joint.RestDistanceMeters = 0.25f;
        record.IsHogtied = 1;
    }

    public static float DeliverToVoxelJail(
        VoxelWorld world,
        ref CrimeBountyRecord record,
        int jailCenterX,
        int jailFloorY,
        int jailCenterZ)
    {
        if (record.IsHogtied == 0 || record.BountyGold <= 0.0f)
        {
            return 0.0f;
        }

        VoxelCellEnclosureResult cell = ValidateVoxelCellEnclosure(world, jailCenterX, jailFloorY, jailCenterZ);
        if (cell.IsEnclosed == 0)
        {
            return 0.0f;
        }

        record.IsJailed = 1;
        record.JailCellX = jailCenterX;
        record.JailCellY = jailFloorY;
        record.JailCellZ = jailCenterZ;
        float payout = record.BountyGold;
        record.BountyGold = 0.0f;
        return payout;
    }
}
