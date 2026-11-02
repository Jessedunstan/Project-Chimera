using System;
using System.Numerics;
using Chimera.Core.Macro.Materials;

namespace Chimera.Core.Voxels;

/// <summary>
/// High-performance 3D greedy voxel mesher.
/// Merges coplanar adjacent voxel faces into optimal quads across all 3 axes,
/// reducing rendered vertex/triangle count by up to 90% while preserving exact material boundaries,
/// thermal gradients, and bioluminescent states. Zero steady-state heap allocations.
/// </summary>
public sealed class GreedyVoxelMesher
{
    private readonly struct FaceMask : IEquatable<FaceMask>
    {
        public readonly bool Exists;
        public readonly bool FacingPositive;
        public readonly bool IsFluid;
        public readonly MaterialId Material;
        public readonly ushort TemperatureK;
        public readonly byte Bioluminescence;
        public readonly byte MudSilt;

        public FaceMask(
            bool exists,
            bool facingPositive,
            MaterialId material,
            ushort temperatureK,
            byte bioluminescence,
            byte mudSilt = 0,
            bool isFluid = false)
        {
            Exists = exists;
            FacingPositive = facingPositive;
            IsFluid = isFluid;
            Material = material;
            TemperatureK = temperatureK;
            Bioluminescence = bioluminescence;
            MudSilt = mudSilt;
        }

        public bool Equals(FaceMask other)
        {
            return Exists == other.Exists &&
                   FacingPositive == other.FacingPositive &&
                   IsFluid == other.IsFluid &&
                   Material == other.Material &&
                   TemperatureK == other.TemperatureK &&
                   Bioluminescence == other.Bioluminescence &&
                   MudSilt == other.MudSilt;
        }

        public override bool Equals(object? obj) => obj is FaceMask other && Equals(other);

        public override int GetHashCode() => HashCode.Combine(Exists, FacingPositive, IsFluid, (ushort)Material, TemperatureK, Bioluminescence, MudSilt);
    }

    // Reusable 2D slice buffer (max 16x16 = 256 entries)
    private readonly FaceMask[] _mask = new FaceMask[VoxelChunk.SizeX * VoxelChunk.SizeY];

    /// <summary>
    /// Generates greedy-meshed geometry for the target chunk.
    /// Can optionally query neighbor chunks via <paramref name="volume"/> for seamless boundary culling.
    /// </summary>
    public void GenerateMesh(VoxelChunk chunk, ChunkMeshData outputMesh, IVoxelVolume? volume = null)
    {
        ArgumentNullException.ThrowIfNull(chunk);
        ArgumentNullException.ThrowIfNull(outputMesh);

        outputMesh.Reset(chunk.Coord);

        if (chunk.IsEmpty)
        {
            return;
        }

        IVoxelVolume queryVolume = volume ?? chunk;

        // Iterate through all 3 primary axes: 0 = X, 1 = Y, 2 = Z
        for (int d = 0; d < 3; d++)
        {
            int u = (d + 1) % 3;
            int v = (d + 2) % 3;

            int dimD = GetDimension(d);
            int dimU = GetDimension(u);
            int dimV = GetDimension(v);

            // Sweep through slices from -1 to dimD - 1
            for (int q = -1; q < dimD; q++)
            {
                int maskIndex = 0;

                // Step 1: Compute face mask across slice
                for (int j = 0; j < dimV; j++)
                {
                    for (int i = 0; i < dimU; i++)
                    {
                        (int ax, int ay, int az) = MapAxes(d, u, v, q, i, j);
                        (int bx, int by, int bz) = MapAxes(d, u, v, q + 1, i, j);

                        Voxel voxelA = queryVolume.GetVoxel(ax, ay, az);
                        Voxel voxelB = queryVolume.GetVoxel(bx, by, bz);

                        bool solidA = voxelA.IsSolid;
                        bool solidB = voxelB.IsSolid;
                        bool fluidA = voxelA.IsFluid;
                        bool fluidB = voxelB.IsFluid;

                        if (fluidA && fluidB)
                        {
                            // Internal fluid-to-fluid boundary -> culled
                            _mask[maskIndex++] = default;
                        }
                        else if (fluidA && !solidB)
                        {
                            // Fluid A adjacent to Air -> Render Fluid face on A pointing in +d
                            _mask[maskIndex++] = new FaceMask(
                                exists: true,
                                facingPositive: true,
                                material: voxelA.Material,
                                temperatureK: voxelA.TemperatureK,
                                bioluminescence: voxelA.Bioluminescence,
                                mudSilt: 0,
                                isFluid: true
                            );
                        }
                        else if (fluidB && !solidA)
                        {
                            // Air adjacent to Fluid B -> Render Fluid face on B pointing in -d
                            _mask[maskIndex++] = new FaceMask(
                                exists: true,
                                facingPositive: false,
                                material: voxelB.Material,
                                temperatureK: voxelB.TemperatureK,
                                bioluminescence: voxelB.Bioluminescence,
                                mudSilt: 0,
                                isFluid: true
                            );
                        }
                        else if (solidA == solidB)
                        {
                            // Both solid (internal occluded boundary) or both air -> culled
                            _mask[maskIndex++] = default;
                        }
                        else if (solidA)
                        {
                            // Solid at q, Air/Fluid at q+1 -> Face on A pointing in +d direction
                            byte silt = (d == 1) ? voxelA.CustomData.MudSiltLevel : (byte)0;
                            _mask[maskIndex++] = new FaceMask(
                                exists: true,
                                facingPositive: true,
                                material: voxelA.Material,
                                temperatureK: voxelA.TemperatureK,
                                bioluminescence: voxelA.Bioluminescence,
                                mudSilt: silt,
                                isFluid: false
                            );
                        }
                        else
                        {
                            // Air/Fluid at q, Solid at q+1 -> Face on B pointing in -d direction
                            _mask[maskIndex++] = new FaceMask(
                                exists: true,
                                facingPositive: false,
                                material: voxelB.Material,
                                temperatureK: voxelB.TemperatureK,
                                bioluminescence: voxelB.Bioluminescence,
                                mudSilt: 0,
                                isFluid: false
                            );
                        }
                    }
                }

                // Step 2: Greedy 2D quad merging over the slice mask
                maskIndex = 0;
                for (int j = 0; j < dimV; j++)
                {
                    for (int i = 0; i < dimU;)
                    {
                        FaceMask currentFace = _mask[j * dimU + i];
                        if (!currentFace.Exists)
                        {
                            i++;
                            continue;
                        }

                        // Determine width of continuous matching faces along u axis
                        int width = 1;
                        while (i + width < dimU && _mask[j * dimU + (i + width)].Equals(currentFace))
                        {
                            width++;
                        }

                        // Determine height of continuous matching rows along v axis
                        int height = 1;
                        bool rowMatches = true;

                        while (j + height < dimV)
                        {
                            for (int k = 0; k < width; k++)
                            {
                                if (!_mask[(j + height) * dimU + (i + k)].Equals(currentFace))
                                {
                                    rowMatches = false;
                                    break;
                                }
                            }

                            if (!rowMatches)
                            {
                                break;
                            }

                            height++;
                        }

                        // Clear merged cells from the mask
                        for (int dy = 0; dy < height; dy++)
                        {
                            for (int dx = 0; dx < width; dx++)
                            {
                                _mask[(j + dy) * dimU + (i + dx)] = default;
                            }
                        }

                        // Step 3: Construct 3D merged Quad
                        Vector3 normal = Vector3.Zero;
                        if (d == 0) normal = currentFace.FacingPositive ? Vector3.UnitX : -Vector3.UnitX;
                        else if (d == 1) normal = currentFace.FacingPositive ? Vector3.UnitY : -Vector3.UnitY;
                        else if (d == 2) normal = currentFace.FacingPositive ? Vector3.UnitZ : -Vector3.UnitZ;

                        bool isUpward = d == 1 && currentFace.FacingPositive;
                        Vector4 color = VoxelColorPalette.GetVoxelVertexColor(
                            currentFace.Material,
                            currentFace.TemperatureK,
                            currentFace.Bioluminescence,
                            currentFace.MudSilt,
                            isUpward);

                        // Four 3D vertices spanning the merged rectangle
                        Vector3 v0 = CreateVertex(d, u, v, q + 1, i, j);
                        Vector3 v1 = CreateVertex(d, u, v, q + 1, i + width, j);
                        Vector3 v2 = CreateVertex(d, u, v, q + 1, i + width, j + height);
                        Vector3 v3 = CreateVertex(d, u, v, q + 1, i, j + height);

                        // Adjust winding order for facing direction so normal faces outwards
                        if (currentFace.IsFluid)
                        {
                            if (currentFace.FacingPositive)
                            {
                                outputMesh.AddFluidQuad(v0, v1, v2, v3, normal, color, width, height);
                            }
                            else
                            {
                                outputMesh.AddFluidQuad(v0, v3, v2, v1, normal, color, width, height);
                            }
                        }
                        else
                        {
                            if (currentFace.FacingPositive)
                            {
                                outputMesh.AddQuad(v0, v1, v2, v3, normal, color, width, height);
                            }
                            else
                            {
                                outputMesh.AddQuad(v0, v3, v2, v1, normal, color, width, height);
                            }
                        }

                        i += width;
                    }
                }
            }
        }
    }

    private static int GetDimension(int axis) => axis switch
    {
        0 => VoxelChunk.SizeX,
        1 => VoxelChunk.SizeY,
        2 => VoxelChunk.SizeZ,
        _ => 16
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
