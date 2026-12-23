using System;
using System.Runtime.CompilerServices;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Physics.Granular;
using Chimera.Core.Voxels;
using Chimera.Core.Voxels.DualContouring;

namespace Chimera.Core.Physics;

/// <summary>
/// Bridge adapting an unmanaged 3D <see cref="GranularContinuumGrid"/> to <see cref="IVoxelVolume"/>,
/// enabling Dual Contouring polygon meshing via Core <see cref="DualContourMesher"/> with zero steady-state heap allocations.
/// Translates granular continuum attributes (boulder diameter, packing fraction, shear strain)
/// into continuous <see cref="VoxelSliderVector"/> physical states.
/// </summary>
public sealed class GranularMeshBridge : IVoxelVolume
{
    private readonly GranularContinuumGrid _grid;
    private readonly VoxelChunk _proxyChunk = new(new ChunkCoord(0, 0, 0));

    public int SizeX => _grid.DimX;
    public int SizeY => _grid.DimY;
    public int SizeZ => _grid.DimZ;

    public GranularMeshBridge(GranularContinuumGrid grid)
    {
        _grid = grid ?? throw new ArgumentNullException(nameof(grid));
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Voxel GetVoxel(int x, int y, int z)
    {
        GranularCellState cell = _grid.GetCell(x, y, z);
        if (cell.IsAir)
        {
            return Voxel.Air;
        }

        if (cell.IsLiquefied)
        {
            return new Voxel(
                material: (MaterialId)cell.MaterialId,
                temperatureK: 293,
                bioluminescence: 0,
                flags: VoxelFlags.Fluid,
                lightLevel: 15,
                fluidVolume: cell.GrainPackingFraction,
                sliders: new VoxelSliderVector(moisture01: 0.95f, floraGrowth01: 0f, aggregateGravel01: 0.2f));
        }

        float gravel01 = Math.Clamp(cell.MeanGrainDiameterMm / 400.0f, 0.0f, 1.0f);
        float strain01 = Math.Clamp(cell.ShearStrainRate * 0.1f, 0.0f, 1.0f);
        float moisture01 = Math.Clamp(cell.CohesionKPa / 12.0f, 0.0f, 1.0f);

        var sliders = new VoxelSliderVector(
            moisture01: moisture01,
            floraGrowth01: 0.0f,
            aggregateGravel01: gravel01,
            strain01: strain01);

        return new Voxel(
            material: (MaterialId)cell.MaterialId,
            temperatureK: 293,
            bioluminescence: 0,
            flags: VoxelFlags.Solid,
            lightLevel: 15,
            fluidVolume: 0,
            sliders: sliders);
    }

    /// <summary>
    /// Generates a smooth Dual Contouring mesh directly from the granular continuum grid into <paramref name="outputMesh"/>
    /// with zero steady-state heap allocations.
    /// </summary>
    public void GenerateMesh(DualContourMesher mesher, ChunkMeshData outputMesh)
    {
        ArgumentNullException.ThrowIfNull(mesher);
        ArgumentNullException.ThrowIfNull(outputMesh);
        mesher.GenerateMesh(_proxyChunk, outputMesh, this);
    }

    /// <summary>
    /// Generates a smooth Dual Contouring mesh anchored at <paramref name="anchorChunk"/> into <paramref name="outputMesh"/>.
    /// </summary>
    public void GenerateMesh(DualContourMesher mesher, VoxelChunk anchorChunk, ChunkMeshData outputMesh)
    {
        ArgumentNullException.ThrowIfNull(mesher);
        ArgumentNullException.ThrowIfNull(anchorChunk);
        ArgumentNullException.ThrowIfNull(outputMesh);
        mesher.GenerateMesh(anchorChunk, outputMesh, this);
    }
}
