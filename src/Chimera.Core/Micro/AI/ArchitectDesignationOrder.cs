using System;
using System.Numerics;
using System.Runtime.InteropServices;
using Chimera.Core.Macro.Materials;

namespace Chimera.Core.Micro.AI;

/// <summary>
/// Unmanaged 3D Architect Designation Order representing a physical task queued for autonomous colonist execution
/// in Commander Mode (Mine Voxel, Clear Silt, Fell Flora, Smooth Rock, Construct Structure).
/// Blittable, zero-allocation struct.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public readonly struct ArchitectDesignationOrder : IEquatable<ArchitectDesignationOrder>
{
    public readonly PawnJobKind JobKind;
    public readonly int TargetX;
    public readonly int TargetY;
    public readonly int TargetZ;
    public readonly MaterialId BuildMaterial;

    public Vector3 TargetCenter => new(TargetX + 0.5f, TargetY + 0.5f, TargetZ + 0.5f);

    public ArchitectDesignationOrder(
        PawnJobKind jobKind,
        int targetX,
        int targetY,
        int targetZ,
        MaterialId buildMaterial = MaterialId.None)
    {
        JobKind = jobKind;
        TargetX = targetX;
        TargetY = targetY;
        TargetZ = targetZ;
        BuildMaterial = buildMaterial;
    }

    public static ArchitectDesignationOrder CreateMineVoxel(int x, int y, int z) =>
        new(PawnJobKind.MineVoxel, x, y, z, MaterialId.None);

    public static ArchitectDesignationOrder CreateClearSilt(int x, int y, int z) =>
        new(PawnJobKind.ClearSilt, x, y, z, MaterialId.None);

    public static ArchitectDesignationOrder CreateFellFlora(int x, int y, int z) =>
        new(PawnJobKind.FellFlora, x, y, z, MaterialId.None);

    public static ArchitectDesignationOrder CreateSmoothRock(int x, int y, int z) =>
        new(PawnJobKind.SmoothRock, x, y, z, MaterialId.None);

    public static ArchitectDesignationOrder CreateConstructStructure(int x, int y, int z, MaterialId material) =>
        new(PawnJobKind.ConstructStructure, x, y, z, material);

    public static ArchitectDesignationOrder CreateHarvestCrop(int x, int y, int z) =>
        new(PawnJobKind.HarvestCrop, x, y, z, MaterialId.None);

    public static ArchitectDesignationOrder CreateHaulToStockpile(int x, int y, int z, MaterialId itemMat = MaterialId.None) =>
        new(PawnJobKind.HaulToStockpile, x, y, z, itemMat);

    public bool Equals(ArchitectDesignationOrder other) =>
        JobKind == other.JobKind &&
        TargetX == other.TargetX &&
        TargetY == other.TargetY &&
        TargetZ == other.TargetZ &&
        BuildMaterial == other.BuildMaterial;

    public override bool Equals(object? obj) => obj is ArchitectDesignationOrder other && Equals(other);

    public override int GetHashCode() => HashCode.Combine((byte)JobKind, TargetX, TargetY, TargetZ, (ushort)BuildMaterial);

    public static bool operator ==(ArchitectDesignationOrder left, ArchitectDesignationOrder right) => left.Equals(right);
    public static bool operator !=(ArchitectDesignationOrder left, ArchitectDesignationOrder right) => !left.Equals(right);

    public override string ToString() => $"{JobKind}({TargetX},{TargetY},{TargetZ}, Mat:{BuildMaterial})";
}
