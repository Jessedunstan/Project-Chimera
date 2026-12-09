using System;
using System.Collections.Generic;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Voxels;

namespace Chimera.Core.Macro.Architecture;

/// <summary>
/// A single discrete voxel entry within a structure blueprint.
/// Holds relative coordinate offsets and physical material identity.
/// </summary>
public readonly struct BlueprintVoxel
{
    public readonly int RelX;
    public readonly int RelY;
    public readonly int RelZ;
    public readonly MaterialId Material;

    public BlueprintVoxel(int relX, int relY, int relZ, MaterialId material)
    {
        RelX = relX;
        RelY = relY;
        RelZ = relZ;
        Material = material;
    }
}

/// <summary>
/// Canonical structure blueprint definition for Commander Mode construction and architectural planning.
/// Adheres strictly to Law IV (Voxel Primacy): Every structure consists of real discrete voxels with
/// authentic physical materials. Zero hollow Godot BoxMesh mockups.
/// Pure C# model with zero presentation references.
/// </summary>
public sealed class StructureBlueprint
{
    public string Id { get; }
    public string DisplayName { get; }
    public string Category { get; }
    public int SizeX { get; }
    public int SizeY { get; }
    public int SizeZ { get; }
    public string Description { get; }
    public string ProvenanceLore { get; }
    public IReadOnlyList<BlueprintVoxel> Voxels { get; }

    public StructureBlueprint(
        string id,
        string displayName,
        string category,
        int sizeX,
        int sizeY,
        int sizeZ,
        string description,
        string provenanceLore,
        IReadOnlyList<BlueprintVoxel> voxels)
    {
        Id = id ?? throw new ArgumentNullException(nameof(id));
        DisplayName = displayName ?? throw new ArgumentNullException(nameof(displayName));
        Category = category ?? "Dwarven Architecture";
        SizeX = sizeX;
        SizeY = sizeY;
        SizeZ = sizeZ;
        Description = description ?? "";
        ProvenanceLore = provenanceLore ?? "";
        Voxels = voxels ?? Array.Empty<BlueprintVoxel>();
    }

    /// <summary>
    /// Computes bounding dimensions given rotation steps (0 = 0°, 1 = 90°, 2 = 180°, 3 = 270°).
    /// </summary>
    public (int DimX, int DimY, int DimZ) GetRotatedDimensions(int rotationSteps)
    {
        int normRot = (rotationSteps % 4 + 4) % 4;
        return (normRot % 2 == 1) ? (SizeZ, SizeY, SizeX) : (SizeX, SizeY, SizeZ);
    }

    /// <summary>
    /// Resolves world coordinate for a relative blueprint voxel under rotation.
    /// </summary>
    public (int WorldX, int WorldY, int WorldZ) TransformVoxel(
        int relX, int relY, int relZ,
        int originX, int originY, int originZ,
        int rotationSteps)
    {
        int normRot = (rotationSteps % 4 + 4) % 4;
        int rx, rz;

        switch (normRot)
        {
            case 1: // 90° CW
                rx = SizeZ - 1 - relZ;
                rz = relX;
                break;
            case 2: // 180° CW
                rx = SizeX - 1 - relX;
                rz = SizeZ - 1 - relZ;
                break;
            case 3: // 270° CW
                rx = relZ;
                rz = SizeX - 1 - relX;
                break;
            default: // 0°
                rx = relX;
                rz = relZ;
                break;
        }

        return (originX + rx, originY + relY, originZ + rz);
    }

    /// <summary>
    /// Stamps all blueprint voxels into the target voxel world.
    /// Air entries clear voxels; solid entries place architectural voxels; water and magma entries place fluid voxels.
    /// </summary>
    public int StampToWorld(VoxelWorld world, int originX, int originY, int originZ, int rotationSteps = 0)
    {
        ArgumentNullException.ThrowIfNull(world);

        int placedCount = 0;
        for (int i = 0; i < Voxels.Count; i++)
        {
            var bv = Voxels[i];
            var (wx, wy, wz) = TransformVoxel(bv.RelX, bv.RelY, bv.RelZ, originX, originY, originZ, rotationSteps);

            // One voxel-writing rule for stamps and construction sites: architectural solids, real fluids, air for doorways.
            var step = new BlueprintBuildStep(wx, wy, wz, bv.Material, BlueprintLayout.ClassifyAction(bv.Material));
            BlueprintConstructionSite.ApplyStep(world, in step);
            placedCount++;
        }

        return placedCount;
    }
}
