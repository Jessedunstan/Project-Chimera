using System;
using System.Numerics;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Voxels;

namespace Chimera.Staging.ContinuousVoxelSliders;

/// <summary>
/// Unmanaged vertex data struct for continuous voxel greedy meshing. Blittable, 0 GC allocations.
/// </summary>
public struct ContinuousVoxelVertex
{
    public Vector3 Position;
    public Vector3 Normal;
    public Vector4 SliderVector; // X: Moisture, Y: TurfGrowth, Z: Gravel, W: FluidDepth

    public ContinuousVoxelVertex(Vector3 position, Vector3 normal, Vector4 sliderVector)
    {
        Position = position;
        Normal = normal;
        SliderVector = sliderVector;
    }
}

/// <summary>
/// Container for greedy meshed geometry with 0-allocation buffer reuse.
/// </summary>
public sealed class ContinuousMeshData
{
    public const int MaxVertices = 16384;
    public const int MaxIndices = 24576;

    public readonly ContinuousVoxelVertex[] Vertices = new ContinuousVoxelVertex[MaxVertices];
    public readonly int[] Indices = new int[MaxIndices];

    public int VertexCount { get; private set; }
    public int IndexCount { get; private set; }

    public void Reset()
    {
        VertexCount = 0;
        IndexCount = 0;
    }

    public void AddQuad(
        Vector3 v0, Vector3 v1, Vector3 v2, Vector3 v3,
        Vector3 normal,
        Vector4 sliders)
    {
        if (VertexCount + 4 > MaxVertices || IndexCount + 6 > MaxIndices) return;

        int baseIdx = VertexCount;
        Vertices[VertexCount++] = new ContinuousVoxelVertex(v0, normal, sliders);
        Vertices[VertexCount++] = new ContinuousVoxelVertex(v1, normal, sliders);
        Vertices[VertexCount++] = new ContinuousVoxelVertex(v2, normal, sliders);
        Vertices[VertexCount++] = new ContinuousVoxelVertex(v3, normal, sliders);

        // CCW / CW indices for two triangles
        Indices[IndexCount++] = baseIdx;
        Indices[IndexCount++] = baseIdx + 1;
        Indices[IndexCount++] = baseIdx + 2;

        Indices[IndexCount++] = baseIdx;
        Indices[IndexCount++] = baseIdx + 2;
        Indices[IndexCount++] = baseIdx + 3;
    }
}

/// <summary>
/// High-performance 3D greedy mesher for 12-byte ContinuousVoxel volumes.
/// Merges coplanar adjacent faces while preserving exact continuous slider gradients.
/// Zero steady-state heap allocations.
/// </summary>
public sealed class ContinuousGreedyMesher
{
    private readonly struct FaceMask : IEquatable<FaceMask>
    {
        public readonly bool Exists;
        public readonly bool FacingPositive;
        public readonly bool IsFluid;
        public readonly MaterialId Material;
        public readonly VoxelSliderVector Sliders;
        public readonly byte FluidVolume;

        public FaceMask(
            bool exists,
            bool facingPositive,
            bool isFluid,
            MaterialId material,
            VoxelSliderVector sliders,
            byte fluidVolume = 0)
        {
            Exists = exists;
            FacingPositive = facingPositive;
            IsFluid = isFluid;
            Material = material;
            Sliders = sliders;
            FluidVolume = fluidVolume;
        }

        public bool Equals(FaceMask other) =>
            Exists == other.Exists &&
            FacingPositive == other.FacingPositive &&
            IsFluid == other.IsFluid &&
            Material == other.Material &&
            Sliders.Equals(other.Sliders) &&
            FluidVolume == other.FluidVolume;

        public override bool Equals(object? obj) => obj is FaceMask other && Equals(other);
        public override int GetHashCode() => HashCode.Combine(Exists, FacingPositive, IsFluid, (ushort)Material, Sliders.GetHashCode(), FluidVolume);
    }

    private readonly FaceMask[] _mask = new FaceMask[24 * 24]; // Reusable slice mask

    /// <summary>
    /// Generates greedy-meshed geometry for the target volume into outputMesh.
    /// Strictly 0 steady-state heap allocations.
    /// </summary>
    public void GenerateMesh(ContinuousVoxelVolume volume, ContinuousMeshData outputMesh)
    {
        ArgumentNullException.ThrowIfNull(volume);
        ArgumentNullException.ThrowIfNull(outputMesh);

        outputMesh.Reset();

        // 3 orthogonal axes: 0 = X, 1 = Y, 2 = Z
        for (int d = 0; d < 3; d++)
        {
            int u = (d + 1) % 3;
            int v = (d + 2) % 3;

            int dimD = GetDimension(volume, d);
            int dimU = GetDimension(volume, u);
            int dimV = GetDimension(volume, v);

            // Sweep through slices along axis d
            for (int q = -1; q < dimD; q++)
            {
                int maskIndex = 0;

                // Step 1: Compute slice mask between slice q and q + 1
                for (int j = 0; j < dimV; j++)
                {
                    for (int i = 0; i < dimU; i++)
                    {
                        (int ax, int ay, int az) = MapAxes(d, u, v, q, i, j);
                        (int bx, int by, int bz) = MapAxes(d, u, v, q + 1, i, j);

                        ContinuousVoxel voxelA = volume.InBounds(ax, ay, az) ? volume.GetContinuousVoxel(ax, ay, az) : ContinuousVoxel.Air;
                        ContinuousVoxel voxelB = volume.InBounds(bx, by, bz) ? volume.GetContinuousVoxel(bx, by, bz) : ContinuousVoxel.Air;

                        bool solidA = voxelA.IsSolid;
                        bool solidB = voxelB.IsSolid;
                        bool fluidA = voxelA.IsFluid;
                        bool fluidB = voxelB.IsFluid;

                        if (solidA == solidB && fluidA == fluidB)
                        {
                            _mask[maskIndex++] = default;
                        }
                        else if (solidA && (!solidB && !fluidB))
                        {
                            // Face on A pointing +d
                            _mask[maskIndex++] = new FaceMask(true, true, false, voxelA.Material, voxelA.Sliders);
                        }
                        else if (solidB && (!solidA && !fluidA))
                        {
                            // Face on B pointing -d
                            _mask[maskIndex++] = new FaceMask(true, false, false, voxelB.Material, voxelB.Sliders);
                        }
                        else if (fluidA && (!solidB && !fluidB))
                        {
                            // Fluid face on A pointing +d
                            _mask[maskIndex++] = new FaceMask(true, true, true, voxelA.Material, voxelA.Sliders, voxelA.FluidVolume);
                        }
                        else if (fluidB && (!solidA && !fluidA))
                        {
                            // Fluid face on B pointing -d
                            _mask[maskIndex++] = new FaceMask(true, false, true, voxelB.Material, voxelB.Sliders, voxelB.FluidVolume);
                        }
                        else
                        {
                            _mask[maskIndex++] = default;
                        }
                    }
                }

                // Step 2: Greedy 2D quad merging over the slice mask
                maskIndex = 0;
                for (int j = 0; j < dimV; j++)
                {
                    for (int i = 0; i < dimU;)
                    {
                        ref readonly var currentMask = ref _mask[maskIndex];
                        if (!currentMask.Exists)
                        {
                            i++;
                            maskIndex++;
                            continue;
                        }

                        // Compute quad width along U
                        int width = 1;
                        while (i + width < dimU && _mask[maskIndex + width].Equals(currentMask))
                        {
                            width++;
                        }

                        // Compute quad height along V
                        int height = 1;
                        bool canExpand = true;
                        while (j + height < dimV && canExpand)
                        {
                            for (int k = 0; k < width; k++)
                            {
                                int nextRowIdx = maskIndex + (height * dimU) + k;
                                if (!_mask[nextRowIdx].Equals(currentMask))
                                {
                                    canExpand = false;
                                    break;
                                }
                            }
                            if (canExpand) height++;
                        }

                        // Emit the greedy quad
                        EmitGreedyQuad(outputMesh, d, u, v, q, i, j, width, height, currentMask);

                        // Clear merged cells from mask
                        for (int h = 0; h < height; h++)
                        {
                            for (int w = 0; w < width; w++)
                            {
                                _mask[maskIndex + (h * dimU) + w] = default;
                            }
                        }

                        i += width;
                        maskIndex += width;
                    }
                }
            }
        }
    }

    private void EmitGreedyQuad(
        ContinuousMeshData mesh,
        int axisD, int axisU, int axisV,
        int posD, int posU, int posV,
        int width, int height,
        in FaceMask mask)
    {
        float dOffset = mask.FacingPositive ? posD + 1f : posD + 1f;

        Vector3 normal = axisD switch
        {
            0 => mask.FacingPositive ? Vector3.UnitX : -Vector3.UnitX,
            1 => mask.FacingPositive ? Vector3.UnitY : -Vector3.UnitY,
            _ => mask.FacingPositive ? Vector3.UnitZ : -Vector3.UnitZ
        };

        Vector4 sliders = new(
            mask.Sliders.MoistureSlider,
            mask.Sliders.FloraTurfGrowthSlider,
            mask.Sliders.AggregateGravelSlider,
            mask.IsFluid ? (mask.FluidVolume / 255.0f) : mask.Sliders.StrainNormalized
        );

        Vector3 v0 = CreateVertex(axisD, axisU, axisV, dOffset, posU, posV);
        Vector3 v1 = CreateVertex(axisD, axisU, axisV, dOffset, posU + width, posV);
        Vector3 v2 = CreateVertex(axisD, axisU, axisV, dOffset, posU + width, posV + height);
        Vector3 v3 = CreateVertex(axisD, axisU, axisV, dOffset, posU, posV + height);

        if (mask.FacingPositive)
        {
            mesh.AddQuad(v0, v1, v2, v3, normal, sliders);
        }
        else
        {
            mesh.AddQuad(v0, v3, v2, v1, normal, sliders);
        }
    }

    private static int GetDimension(ContinuousVoxelVolume vol, int axis) => axis switch
    {
        0 => vol.DimX,
        1 => vol.DimY,
        _ => vol.DimZ
    };

    private static (int X, int Y, int Z) MapAxes(int axisD, int axisU, int axisV, int posD, int posU, int posV)
    {
        return axisD switch
        {
            0 => (posD, posU, posV), // D=X, U=Y, V=Z
            1 => (posV, posD, posU), // D=Y, U=Z, V=X
            _ => (posU, posV, posD)  // D=Z, U=X, V=Y
        };
    }

    private static Vector3 CreateVertex(int axisD, int axisU, int axisV, float posD, float posU, float posV)
    {
        return axisD switch
        {
            0 => new Vector3(posD, posU, posV),
            1 => new Vector3(posV, posD, posU),
            _ => new Vector3(posU, posV, posD)
        };
    }
}
