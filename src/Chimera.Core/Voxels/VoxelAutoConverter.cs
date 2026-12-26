using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Physics.Destruction;
using Chimera.Core.Physics.Vehicles;

namespace Chimera.Core.Voxels;

/// <summary>
/// Semantic bone slot auto-discovered from PCA principal axes and limb extrema of a voxelized 3D mesh.
/// </summary>
public enum RigBoneKind : byte
{
    Root = 0,
    Spine = 1,
    Head = 2,
    LeftArmOrWing = 3,
    RightArmOrWing = 4,
    LeftLegOrThruster = 5,
    RightLegOrThruster = 6
}

/// <summary>
/// Compact unmanaged voxel cell produced by <see cref="VoxelAutoConverter"/>.
/// Compatible with <see cref="ObbVehicleHullGrid"/> and <see cref="DynamicVoxelCluster"/>.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public struct VoxelBlueprintCell
{
    public short X;
    public short Y;
    public short Z;
    public MaterialId Material;
    public byte BoneIndex;
    public byte Flags; // bit 0 = surface shell, bit 1 = joint anchor cell
}

/// <summary>
/// Auto-generated skeletal bone node with attachment snap anchor and recommended physics joint.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public struct RigBoneNode
{
    public RigBoneKind Kind;
    public sbyte ParentIndex;
    public Vector3 PositionLocal;
    public Vector3 AxisLocal;
    public Vector3 SnapAnchorLocal;
    public float LengthMeters;
    public float RadiusMeters;
    public int AssignedVoxelCount;
    public PhysicsJointType RecommendedJoint;
}

/// <summary>
/// Fixed 7-bone unmanaged skeleton produced by <see cref="VoxelAutoConverter.AutoRigVoxelVolume"/>.
/// Zero heap allocations.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public struct VoxelAutoRigSkeleton
{
    public RigBoneNode Root;
    public RigBoneNode Spine;
    public RigBoneNode Head;
    public RigBoneNode LeftArmOrWing;
    public RigBoneNode RightArmOrWing;
    public RigBoneNode LeftLegOrThruster;
    public RigBoneNode RightLegOrThruster;
    public Vector3 PrincipalUp;
    public Vector3 PrincipalRight;
    public Vector3 PrincipalForward;
    public Vector3 CenterOfMassLocal;
    public float VoxelSizeMeters;
    public int TotalVoxels;
    public bool IsValid;

    public const int BoneCount = 7;

    public readonly RigBoneNode GetBone(int index) => index switch
    {
        0 => Root,
        1 => Spine,
        2 => Head,
        3 => LeftArmOrWing,
        4 => RightArmOrWing,
        5 => LeftLegOrThruster,
        6 => RightLegOrThruster,
        _ => Root
    };

    public void SetBone(int index, in RigBoneNode node)
    {
        switch (index)
        {
            case 0: Root = node; break;
            case 1: Spine = node; break;
            case 2: Head = node; break;
            case 3: LeftArmOrWing = node; break;
            case 4: RightArmOrWing = node; break;
            case 5: LeftLegOrThruster = node; break;
            case 6: RightLegOrThruster = node; break;
        }
    }
}

/// <summary>
/// Reusable voxel blueprint container output from <see cref="VoxelAutoConverter.ConvertMeshToVoxelBlueprint"/>.
/// Exposes direct <see cref="ObbVehicleHullGrid"/> bounds and conversion helpers.
/// </summary>
public sealed class VoxelBlueprintVolume
{
    public int SizeX { get; internal set; }
    public int SizeY { get; internal set; }
    public int SizeZ { get; internal set; }
    public float VoxelSizeMeters { get; internal set; }
    public Vector3 BoundsMin { get; internal set; }
    public Vector3 BoundsMax { get; internal set; }
    public int ActiveCellCount { get; internal set; }

    public MaterialId[] GridMaterials { get; private set; } = Array.Empty<MaterialId>();
    public VoxelBlueprintCell[] Cells { get; private set; } = Array.Empty<VoxelBlueprintCell>();

    public ReadOnlySpan<VoxelBlueprintCell> ActiveCells => Cells.AsSpan(0, ActiveCellCount);

    internal void EnsureCapacity(int gridSize, int maxCells)
    {
        if (GridMaterials.Length < gridSize)
        {
            GridMaterials = new MaterialId[gridSize];
        }
        Array.Clear(GridMaterials, 0, gridSize);

        if (Cells.Length < maxCells)
        {
            Cells = new VoxelBlueprintCell[maxCells];
        }
        ActiveCellCount = 0;
    }

    public void GetObbBounds(out Vector3 center, out Vector3 halfExtents)
    {
        center = (BoundsMin + BoundsMax) * 0.5f;
        halfExtents = Vector3.Max(new Vector3(0.25f), (BoundsMax - BoundsMin) * 0.5f);
    }

    /// <summary>
    /// Converts this blueprint into an <see cref="ObbVehicleHullGrid"/> (clamped to OBB hull grid max dimensions).
    /// </summary>
    public ObbVehicleHullGrid ToObbVehicleHullGrid(MaterialId fallbackMaterial = MaterialId.WoodOak)
    {
        var hull = new ObbVehicleHullGrid(SizeX, SizeY, SizeZ, fallbackMaterial);
        PopulateObbVehicleHullGrid(hull);
        return hull;
    }

    public void PopulateObbVehicleHullGrid(ObbVehicleHullGrid hull)
    {
        ArgumentNullException.ThrowIfNull(hull);
        Array.Clear(hull.Cells, 0, hull.Cells.Length);
        for (int i = 0; i < ActiveCellCount; i++)
        {
            ref readonly VoxelBlueprintCell cell = ref Cells[i];
            int hx = Math.Clamp((int)MathF.Floor(cell.X * (hull.SizeX / (float)Math.Max(1, SizeX))), 0, hull.SizeX - 1);
            int hy = Math.Clamp((int)MathF.Floor(cell.Y * (hull.SizeY / (float)Math.Max(1, SizeY))), 0, hull.SizeY - 1);
            int hz = Math.Clamp((int)MathF.Floor(cell.Z * (hull.SizeZ / (float)Math.Max(1, SizeZ))), 0, hull.SizeZ - 1);
            hull.Cells[hull.Index(hx, hy, hz)] = cell.Material;
        }
    }
}

/// <summary>
/// Pure C# Stormforge 3D Mesh Auto-Converter &amp; PCA Auto-Rigger:
/// - Voxelizes arbitrary 3D triangle meshes via exact 13-axis Triangle-AABB SAT overlap + scanline fill.
/// - Computes 3x3 covariance eigenvectors via Jacobi iteration to auto-rig Root, Spine, Head,
///   Left/Right Arm-or-Wing, and Left/Right Leg-or-Thruster bones with snap anchors.
/// Zero Godot references; zero steady-state allocations when using reusable buffers.
/// </summary>
public static class VoxelAutoConverter
{
    public const int MinResolution = 4;
    public const int MaxResolution = 48;

    public static VoxelBlueprintVolume ConvertMeshToVoxelBlueprint(
        ReadOnlySpan<Vector3> vertices,
        ReadOnlySpan<int> triangleIndices,
        MaterialId defaultMaterial,
        int targetResolution = 16,
        bool fillInterior = true,
        VoxelBlueprintVolume? reuseVolume = null)
    {
        VoxelBlueprintVolume volume = reuseVolume ?? new VoxelBlueprintVolume();
        if (vertices.IsEmpty || triangleIndices.Length < 3)
        {
            volume.SizeX = 0;
            volume.SizeY = 0;
            volume.SizeZ = 0;
            volume.ActiveCellCount = 0;
            return volume;
        }

        int res = Math.Clamp(targetResolution, MinResolution, MaxResolution);
        ComputeBounds(vertices, out Vector3 min, out Vector3 max);
        Vector3 extents = Vector3.Max(new Vector3(0.05f), max - min);
        float maxExtent = MathF.Max(extents.X, MathF.Max(extents.Y, extents.Z));
        float voxelSize = maxExtent / res;

        int sx = Math.Clamp((int)MathF.Ceiling(extents.X / voxelSize), 2, res);
        int sy = Math.Clamp((int)MathF.Ceiling(extents.Y / voxelSize), 2, res);
        int sz = Math.Clamp((int)MathF.Ceiling(extents.Z / voxelSize), 2, res);

        int totalCells = sx * sy * sz;
        volume.EnsureCapacity(totalCells, totalCells);
        volume.SizeX = sx;
        volume.SizeY = sy;
        volume.SizeZ = sz;
        volume.VoxelSizeMeters = voxelSize;
        volume.BoundsMin = min;
        volume.BoundsMax = min + new Vector3(sx, sy, sz) * voxelSize;

        ConvertMeshIntoGridSpan(
            vertices,
            triangleIndices,
            defaultMaterial,
            min,
            voxelSize,
            sx,
            sy,
            sz,
            fillInterior,
            volume.GridMaterials.AsSpan(0, totalCells));

        int written = 0;
        for (int y = 0; y < sy; y++)
        {
            for (int z = 0; z < sz; z++)
            {
                for (int x = 0; x < sx; x++)
                {
                    int idx = (y * sz + z) * sx + x;
                    MaterialId mat = volume.GridMaterials[idx];
                    if (mat == MaterialId.None) continue;

                    bool isShell =
                        x == 0 || x == sx - 1 ||
                        y == 0 || y == sy - 1 ||
                        z == 0 || z == sz - 1 ||
                        volume.GridMaterials[idx - 1] == MaterialId.None ||
                        volume.GridMaterials[idx + 1] == MaterialId.None ||
                        volume.GridMaterials[idx - sx] == MaterialId.None ||
                        volume.GridMaterials[idx + sx] == MaterialId.None ||
                        volume.GridMaterials[idx - sx * sz] == MaterialId.None ||
                        volume.GridMaterials[idx + sx * sz] == MaterialId.None;

                    volume.Cells[written++] = new VoxelBlueprintCell
                    {
                        X = (short)x,
                        Y = (short)y,
                        Z = (short)z,
                        Material = mat,
                        BoneIndex = 0,
                        Flags = (byte)(isShell ? 1 : 0)
                    };
                }
            }
        }

        volume.ActiveCellCount = written;
        return volume;
    }

    /// <summary>
    /// Zero-allocation voxelizer writing directly into caller-provided <paramref name="outGrid"/>.
    /// </summary>
    public static int ConvertMeshToVoxelBlueprint(
        ReadOnlySpan<Vector3> vertices,
        ReadOnlySpan<int> triangleIndices,
        MaterialId defaultMaterial,
        int targetResolution,
        Span<MaterialId> outGrid,
        out int sizeX,
        out int sizeY,
        out int sizeZ,
        out Vector3 boundsMin,
        out Vector3 boundsMax,
        out float voxelSize,
        bool fillInterior = true)
    {
        sizeX = sizeY = sizeZ = 0;
        boundsMin = boundsMax = Vector3.Zero;
        voxelSize = 1.0f;

        if (vertices.IsEmpty || triangleIndices.Length < 3) return 0;

        int res = Math.Clamp(targetResolution, MinResolution, MaxResolution);
        ComputeBounds(vertices, out boundsMin, out Vector3 max);
        Vector3 extents = Vector3.Max(new Vector3(0.05f), max - boundsMin);
        float maxExtent = MathF.Max(extents.X, MathF.Max(extents.Y, extents.Z));
        voxelSize = maxExtent / res;

        sizeX = Math.Clamp((int)MathF.Ceiling(extents.X / voxelSize), 2, res);
        sizeY = Math.Clamp((int)MathF.Ceiling(extents.Y / voxelSize), 2, res);
        sizeZ = Math.Clamp((int)MathF.Ceiling(extents.Z / voxelSize), 2, res);
        boundsMax = boundsMin + new Vector3(sizeX, sizeY, sizeZ) * voxelSize;

        int total = sizeX * sizeY * sizeZ;
        if (outGrid.Length < total) return 0;

        Span<MaterialId> target = outGrid.Slice(0, total);
        target.Clear();
        ConvertMeshIntoGridSpan(vertices, triangleIndices, defaultMaterial, boundsMin, voxelSize, sizeX, sizeY, sizeZ, fillInterior, target);

        int count = 0;
        for (int i = 0; i < total; i++)
        {
            if (target[i] != MaterialId.None) count++;
        }
        return count;
    }

    /// <summary>
    /// Computes PCA principal axes via 3x3 symmetric covariance Jacobi eigensolver and limb extrema
    /// to auto-rig a voxelized blueprint into a 7-bone <see cref="VoxelAutoRigSkeleton"/> with snap anchors.
    /// Zero heap allocations.
    /// </summary>
    public static VoxelAutoRigSkeleton AutoRigVoxelVolume(VoxelBlueprintVolume volume)
    {
        ArgumentNullException.ThrowIfNull(volume);
        Span<VoxelBlueprintCell> cells = volume.Cells.AsSpan(0, volume.ActiveCellCount);
        return AutoRigVoxelVolume(cells, volume.VoxelSizeMeters);
    }

    /// <summary>
    /// Span-based zero-allocation auto-rigger that assigns each <see cref="VoxelBlueprintCell.BoneIndex"/>
    /// and outputs a complete <see cref="VoxelAutoRigSkeleton"/> with snap/joint anchors.
    /// </summary>
    public static VoxelAutoRigSkeleton AutoRigVoxelVolume(Span<VoxelBlueprintCell> cells, float voxelSizeMeters = 1.0f)
    {
        VoxelAutoRigSkeleton skel = default;
        if (cells.IsEmpty) return skel;

        float vs = MathF.Max(0.05f, voxelSizeMeters);
        Vector3 sum = Vector3.Zero;
        for (int i = 0; i < cells.Length; i++)
        {
            sum += new Vector3(cells[i].X + 0.5f, cells[i].Y + 0.5f, cells[i].Z + 0.5f) * vs;
        }
        Vector3 centroid = sum / cells.Length;

        // 1. Build 3x3 symmetric covariance matrix
        float cxx = 0, cyy = 0, czz = 0, cxy = 0, cxz = 0, cyz = 0;
        for (int i = 0; i < cells.Length; i++)
        {
            Vector3 d = new Vector3(cells[i].X + 0.5f, cells[i].Y + 0.5f, cells[i].Z + 0.5f) * vs - centroid;
            cxx += d.X * d.X;
            cyy += d.Y * d.Y;
            czz += d.Z * d.Z;
            cxy += d.X * d.Y;
            cxz += d.X * d.Z;
            cyz += d.Y * d.Z;
        }
        float invN = 1.0f / cells.Length;
        cxx *= invN; cyy *= invN; czz *= invN;
        cxy *= invN; cxz *= invN; cyz *= invN;

        SolveSymmetric3x3Jacobi(cxx, cyy, czz, cxy, cxz, cyz,
            out Vector3 axis0, out float eval0,
            out Vector3 axis1, out float eval1,
            out Vector3 axis2, out float eval2);

        // Identify vertical/spine axis (highest alignment with world +Y, weighted by variance)
        Vector3 upAxis = PickAlignedAxis(Vector3.UnitY, axis0, axis1, axis2);
        Vector3 rightAxis = PickBestOrthogonalAxis(Vector3.UnitX, upAxis, axis0, axis1, axis2);
        Vector3 fwdAxis = Vector3.Normalize(Vector3.Cross(rightAxis, upAxis));
        rightAxis = Vector3.Normalize(Vector3.Cross(upAxis, fwdAxis));

        // 2. Measure projections along PCA frame to locate extrema
        float minU = float.MaxValue, maxU = float.MinValue;
        float minR = float.MaxValue, maxR = float.MinValue;
        for (int i = 0; i < cells.Length; i++)
        {
            Vector3 rel = new Vector3(cells[i].X + 0.5f, cells[i].Y + 0.5f, cells[i].Z + 0.5f) * vs - centroid;
            float pu = Vector3.Dot(rel, upAxis);
            float pr = Vector3.Dot(rel, rightAxis);
            if (pu < minU) minU = pu;
            if (pu > maxU) maxU = pu;
            if (pr < minR) minR = pr;
            if (pr > maxR) maxR = pr;
        }

        float heightSpan = MathF.Max(vs, maxU - minU);
        float widthSpan = MathF.Max(vs, maxR - minR);

        // 3. Place canonical 7 bone nodes & joint snap anchors in PCA frame
        Vector3 rootPos = centroid + upAxis * (minU + heightSpan * 0.42f);
        Vector3 spinePos = centroid + upAxis * (minU + heightSpan * 0.65f);
        Vector3 headPos = centroid + upAxis * (minU + heightSpan * 0.88f);
        Vector3 leftArmPos = spinePos - rightAxis * (widthSpan * 0.40f);
        Vector3 rightArmPos = spinePos + rightAxis * (widthSpan * 0.40f);
        Vector3 leftLegPos = rootPos - rightAxis * (widthSpan * 0.22f) - upAxis * (heightSpan * 0.28f);
        Vector3 rightLegPos = rootPos + rightAxis * (widthSpan * 0.22f) - upAxis * (heightSpan * 0.28f);

        skel.PrincipalUp = upAxis;
        skel.PrincipalRight = rightAxis;
        skel.PrincipalForward = fwdAxis;
        skel.CenterOfMassLocal = centroid;
        skel.VoxelSizeMeters = vs;
        skel.TotalVoxels = cells.Length;
        skel.IsValid = true;

        skel.Root = new RigBoneNode
        {
            Kind = RigBoneKind.Root,
            ParentIndex = -1,
            PositionLocal = rootPos,
            AxisLocal = upAxis,
            SnapAnchorLocal = rootPos,
            LengthMeters = heightSpan * 0.25f,
            RadiusMeters = MathF.Max(vs, MathF.Sqrt(eval1 + eval2) * 0.6f),
            RecommendedJoint = PhysicsJointType.WeldAnchor
        };
        skel.Spine = new RigBoneNode
        {
            Kind = RigBoneKind.Spine,
            ParentIndex = 0,
            PositionLocal = spinePos,
            AxisLocal = upAxis,
            SnapAnchorLocal = (rootPos + spinePos) * 0.5f,
            LengthMeters = heightSpan * 0.30f,
            RadiusMeters = MathF.Max(vs, widthSpan * 0.25f),
            RecommendedJoint = PhysicsJointType.Hinge
        };
        skel.Head = new RigBoneNode
        {
            Kind = RigBoneKind.Head,
            ParentIndex = 1,
            PositionLocal = headPos,
            AxisLocal = fwdAxis,
            SnapAnchorLocal = spinePos + upAxis * (heightSpan * 0.14f),
            LengthMeters = heightSpan * 0.18f,
            RadiusMeters = MathF.Max(vs, widthSpan * 0.18f),
            RecommendedJoint = PhysicsJointType.Hinge
        };
        skel.LeftArmOrWing = new RigBoneNode
        {
            Kind = RigBoneKind.LeftArmOrWing,
            ParentIndex = 1,
            PositionLocal = leftArmPos,
            AxisLocal = fwdAxis,
            SnapAnchorLocal = spinePos - rightAxis * (widthSpan * 0.18f),
            LengthMeters = widthSpan * 0.35f,
            RadiusMeters = MathF.Max(vs, heightSpan * 0.10f),
            RecommendedJoint = PhysicsJointType.Hinge
        };
        skel.RightArmOrWing = new RigBoneNode
        {
            Kind = RigBoneKind.RightArmOrWing,
            ParentIndex = 1,
            PositionLocal = rightArmPos,
            AxisLocal = fwdAxis,
            SnapAnchorLocal = spinePos + rightAxis * (widthSpan * 0.18f),
            LengthMeters = widthSpan * 0.35f,
            RadiusMeters = MathF.Max(vs, heightSpan * 0.10f),
            RecommendedJoint = PhysicsJointType.Hinge
        };
        skel.LeftLegOrThruster = new RigBoneNode
        {
            Kind = RigBoneKind.LeftLegOrThruster,
            ParentIndex = 0,
            PositionLocal = leftLegPos,
            AxisLocal = rightAxis,
            SnapAnchorLocal = rootPos - rightAxis * (widthSpan * 0.16f) - upAxis * (heightSpan * 0.08f),
            LengthMeters = heightSpan * 0.38f,
            RadiusMeters = MathF.Max(vs, widthSpan * 0.12f),
            RecommendedJoint = PhysicsJointType.Axle
        };
        skel.RightLegOrThruster = new RigBoneNode
        {
            Kind = RigBoneKind.RightLegOrThruster,
            ParentIndex = 0,
            PositionLocal = rightLegPos,
            AxisLocal = rightAxis,
            SnapAnchorLocal = rootPos + rightAxis * (widthSpan * 0.16f) - upAxis * (heightSpan * 0.08f),
            LengthMeters = heightSpan * 0.38f,
            RadiusMeters = MathF.Max(vs, widthSpan * 0.12f),
            RecommendedJoint = PhysicsJointType.Axle
        };

        // 4. Assign each voxel cell to its nearest bone & refine bone positions by assigned centroids
        for (int i = 0; i < cells.Length; i++)
        {
            Vector3 p = new Vector3(cells[i].X + 0.5f, cells[i].Y + 0.5f, cells[i].Z + 0.5f) * vs;
            byte bestBone = 0;
            float bestDistSq = float.MaxValue;
            for (int b = 0; b < VoxelAutoRigSkeleton.BoneCount; b++)
            {
                float dSq = Vector3.DistanceSquared(p, skel.GetBone(b).PositionLocal);
                if (dSq < bestDistSq)
                {
                    bestDistSq = dSq;
                    bestBone = (byte)b;
                }
            }

            cells[i].BoneIndex = bestBone;
            RigBoneNode node = skel.GetBone(bestBone);
            node.AssignedVoxelCount++;
            if (Vector3.DistanceSquared(p, node.SnapAnchorLocal) <= vs * vs * 1.5f)
            {
                cells[i].Flags |= 2; // mark joint anchor voxel
            }
            skel.SetBone(bestBone, in node);
        }

        return skel;
    }

    private static void ConvertMeshIntoGridSpan(
        ReadOnlySpan<Vector3> vertices,
        ReadOnlySpan<int> indices,
        MaterialId material,
        Vector3 boundsMin,
        float voxelSize,
        int sx,
        int sy,
        int sz,
        bool fillInterior,
        Span<MaterialId> grid)
    {
        Vector3 halfBox = new(voxelSize * 0.5f);
        int triCount = indices.Length / 3;

        for (int t = 0; t < triCount; t++)
        {
            int i0 = indices[t * 3];
            int i1 = indices[t * 3 + 1];
            int i2 = indices[t * 3 + 2];
            if ((uint)i0 >= (uint)vertices.Length || (uint)i1 >= (uint)vertices.Length || (uint)i2 >= (uint)vertices.Length)
                continue;

            Vector3 v0 = vertices[i0];
            Vector3 v1 = vertices[i1];
            Vector3 v2 = vertices[i2];

            Vector3 triMin = Vector3.Min(v0, Vector3.Min(v1, v2)) - boundsMin;
            Vector3 triMax = Vector3.Max(v0, Vector3.Max(v1, v2)) - boundsMin;

            int minX = Math.Clamp((int)MathF.Floor(triMin.X / voxelSize), 0, sx - 1);
            int maxX = Math.Clamp((int)MathF.Floor(triMax.X / voxelSize), 0, sx - 1);
            int minY = Math.Clamp((int)MathF.Floor(triMin.Y / voxelSize), 0, sy - 1);
            int maxY = Math.Clamp((int)MathF.Floor(triMax.Y / voxelSize), 0, sy - 1);
            int minZ = Math.Clamp((int)MathF.Floor(triMin.Z / voxelSize), 0, sz - 1);
            int maxZ = Math.Clamp((int)MathF.Floor(triMax.Z / voxelSize), 0, sz - 1);

            for (int y = minY; y <= maxY; y++)
            {
                for (int z = minZ; z <= maxZ; z++)
                {
                    for (int x = minX; x <= maxX; x++)
                    {
                        Vector3 boxCenter = boundsMin + new Vector3(x + 0.5f, y + 0.5f, z + 0.5f) * voxelSize;
                        if (TriangleIntersectsAabb(v0, v1, v2, boxCenter, halfBox))
                        {
                            grid[(y * sz + z) * sx + x] = material;
                        }
                    }
                }
            }
        }

        if (!fillInterior) return;

        // Scanline interior fill along Z for each (X, Y) column between outermost surface hits
        for (int y = 0; y < sy; y++)
        {
            for (int x = 0; x < sx; x++)
            {
                int firstZ = -1;
                int lastZ = -1;
                for (int z = 0; z < sz; z++)
                {
                    if (grid[(y * sz + z) * sx + x] != MaterialId.None)
                    {
                        if (firstZ < 0) firstZ = z;
                        lastZ = z;
                    }
                }
                if (firstZ >= 0 && lastZ > firstZ + 1)
                {
                    for (int z = firstZ + 1; z < lastZ; z++)
                    {
                        int idx = (y * sz + z) * sx + x;
                        if (grid[idx] == MaterialId.None) grid[idx] = material;
                    }
                }
            }
        }
    }

    /// <summary>
    /// Exact Akenine-Möller 13-axis Separating Axis Theorem (SAT) Triangle-AABB intersection test.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool TriangleIntersectsAabb(Vector3 v0, Vector3 v1, Vector3 v2, Vector3 boxCenter, Vector3 half)
    {
        Vector3 a = v0 - boxCenter;
        Vector3 b = v1 - boxCenter;
        Vector3 c = v2 - boxCenter;

        // 3 box face normals
        if (MathF.Min(a.X, MathF.Min(b.X, c.X)) > half.X || MathF.Max(a.X, MathF.Max(b.X, c.X)) < -half.X) return false;
        if (MathF.Min(a.Y, MathF.Min(b.Y, c.Y)) > half.Y || MathF.Max(a.Y, MathF.Max(b.Y, c.Y)) < -half.Y) return false;
        if (MathF.Min(a.Z, MathF.Min(b.Z, c.Z)) > half.Z || MathF.Max(a.Z, MathF.Max(b.Z, c.Z)) < -half.Z) return false;

        Vector3 f0 = b - a;
        Vector3 f1 = c - b;
        Vector3 f2 = a - c;

        // 9 cross-product axes (edge x cardinal axes)
        if (!TestEdgeAxis(f0.Z, -f0.Y, a.Y, a.Z, b.Y, b.Z, c.Y, c.Z, half.Y, half.Z)) return false;
        if (!TestEdgeAxis(f1.Z, -f1.Y, a.Y, a.Z, b.Y, b.Z, c.Y, c.Z, half.Y, half.Z)) return false;
        if (!TestEdgeAxis(f2.Z, -f2.Y, a.Y, a.Z, b.Y, b.Z, c.Y, c.Z, half.Y, half.Z)) return false;

        if (!TestEdgeAxis(-f0.Z, f0.X, a.X, a.Z, b.X, b.Z, c.X, c.Z, half.X, half.Z)) return false;
        if (!TestEdgeAxis(-f1.Z, f1.X, a.X, a.Z, b.X, b.Z, c.X, c.Z, half.X, half.Z)) return false;
        if (!TestEdgeAxis(-f2.Z, f2.X, a.X, a.Z, b.X, b.Z, c.X, c.Z, half.X, half.Z)) return false;

        if (!TestEdgeAxis(f0.Y, -f0.X, a.X, a.Y, b.X, b.Y, c.X, c.Y, half.X, half.Y)) return false;
        if (!TestEdgeAxis(f1.Y, -f1.X, a.X, a.Y, b.X, b.Y, c.X, c.Y, half.X, half.Y)) return false;
        if (!TestEdgeAxis(f2.Y, -f2.X, a.X, a.Y, b.X, b.Y, c.X, c.Y, half.X, half.Y)) return false;

        // Triangle plane normal
        Vector3 normal = Vector3.Cross(f0, f1);
        float r = half.X * MathF.Abs(normal.X) + half.Y * MathF.Abs(normal.Y) + half.Z * MathF.Abs(normal.Z);
        float s = Vector3.Dot(normal, a);
        return MathF.Abs(s) <= r;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool TestEdgeAxis(float u, float v, float a0, float a1, float b0, float b1, float c0, float c1, float h0, float h1)
    {
        float p0 = u * a0 + v * a1;
        float p1 = u * b0 + v * b1;
        float p2 = u * c0 + v * c1;
        float min = MathF.Min(p0, MathF.Min(p1, p2));
        float max = MathF.Max(p0, MathF.Max(p1, p2));
        float rad = MathF.Abs(u) * h0 + MathF.Abs(v) * h1;
        return !(min > rad || max < -rad);
    }

    private static void ComputeBounds(ReadOnlySpan<Vector3> vertices, out Vector3 min, out Vector3 max)
    {
        min = new Vector3(float.MaxValue);
        max = new Vector3(float.MinValue);
        for (int i = 0; i < vertices.Length; i++)
        {
            min = Vector3.Min(min, vertices[i]);
            max = Vector3.Max(max, vertices[i]);
        }
    }

    private static void SolveSymmetric3x3Jacobi(
        float a00, float a11, float a22, float a01, float a02, float a12,
        out Vector3 e0, out float l0,
        out Vector3 e1, out float l1,
        out Vector3 e2, out float l2)
    {
        float m00 = a00, m11 = a11, m22 = a22, m01 = a01, m02 = a02, m12 = a12;
        Vector3 v0 = Vector3.UnitX;
        Vector3 v1 = Vector3.UnitY;
        Vector3 v2 = Vector3.UnitZ;

        for (int iter = 0; iter < 12; iter++)
        {
            float abs01 = MathF.Abs(m01);
            float abs02 = MathF.Abs(m02);
            float abs12 = MathF.Abs(m12);

            if (abs01 >= abs02 && abs01 >= abs12)
            {
                if (abs01 < 1e-6f) break;
                JacobiRotate(ref m00, ref m11, ref m01, ref m02, ref m12, ref v0, ref v1);
            }
            else if (abs02 >= abs12)
            {
                if (abs02 < 1e-6f) break;
                JacobiRotate(ref m00, ref m22, ref m02, ref m01, ref m12, ref v0, ref v2);
            }
            else
            {
                if (abs12 < 1e-6f) break;
                JacobiRotate(ref m11, ref m22, ref m12, ref m01, ref m02, ref v1, ref v2);
            }
        }

        e0 = Vector3.Normalize(v0); l0 = m00;
        e1 = Vector3.Normalize(v1); l1 = m11;
        e2 = Vector3.Normalize(v2); l2 = m22;
    }

    private static void JacobiRotate(ref float app, ref float aqq, ref float apq, ref float apr, ref float aqr, ref Vector3 vp, ref Vector3 vq)
    {
        float tau = (aqq - app) / (2.0f * apq);
        float t = tau >= 0.0f
            ? 1.0f / (tau + MathF.Sqrt(1.0f + tau * tau))
            : -1.0f / (-tau + MathF.Sqrt(1.0f + tau * tau));
        float c = 1.0f / MathF.Sqrt(1.0f + t * t);
        float s = t * c;

        float appNew = app - t * apq;
        float aqqNew = aqq + t * apq;
        float aprNew = c * apr - s * aqr;
        float aqrNew = s * apr + c * aqr;

        app = appNew;
        aqq = aqqNew;
        apq = 0.0f;
        apr = aprNew;
        aqr = aqrNew;

        Vector3 vpNew = c * vp - s * vq;
        Vector3 vqNew = s * vp + c * vq;
        vp = vpNew;
        vq = vqNew;
    }

    private static Vector3 PickAlignedAxis(Vector3 target, Vector3 a0, Vector3 a1, Vector3 a2)
    {
        float d0 = MathF.Abs(Vector3.Dot(a0, target));
        float d1 = MathF.Abs(Vector3.Dot(a1, target));
        float d2 = MathF.Abs(Vector3.Dot(a2, target));
        Vector3 best = d0 >= d1 && d0 >= d2 ? a0 : (d1 >= d2 ? a1 : a2);
        return Vector3.Dot(best, target) < 0.0f ? -best : best;
    }

    private static Vector3 PickBestOrthogonalAxis(Vector3 target, Vector3 exclude, Vector3 a0, Vector3 a1, Vector3 a2)
    {
        Vector3 best = target;
        float bestScore = -1.0f;
        Span<Vector3> candidates = stackalloc Vector3[3] { a0, a1, a2 };
        for (int i = 0; i < 3; i++)
        {
            if (MathF.Abs(Vector3.Dot(candidates[i], exclude)) > 0.85f) continue;
            float score = MathF.Abs(Vector3.Dot(candidates[i], target));
            if (score > bestScore)
            {
                bestScore = score;
                best = candidates[i];
            }
        }
        best = Vector3.Normalize(best - exclude * Vector3.Dot(best, exclude));
        return Vector3.Dot(best, target) < 0.0f ? -best : best;
    }
}
