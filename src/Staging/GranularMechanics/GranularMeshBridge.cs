using System;
using System.Runtime.CompilerServices;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Voxels;
using Chimera.Staging.DualContouring;

namespace Chimera.Staging.GranularMechanics;

/// <summary>
/// Bridge adapting an unmanaged 3D GranularContinuumGrid to IVoxelVolume,
/// enabling high-refresh Dual Contouring polygon meshing with zero steady-state heap allocations.
/// Translates granular continuum attributes (boulder diameter, packing fraction, shear strain)
/// into continuous VoxelSliderVector physical states for the smooth mesher and GPU shaders.
/// </summary>
public sealed class GranularMeshBridge : IVoxelVolume
{
    private readonly GranularContinuumGrid _grid;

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

        // If cell is liquefied under pore-water pressure, present as fluid slurry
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

        // Map mean grain diameter (2mm to 500mm) to normalized aggregate gravel slider [0.0..1.0]
        float gravel01 = Math.Clamp(cell.MeanGrainDiameterMm / 400.0f, 0.0f, 1.0f);

        // Map shear strain rate to plastic fissure strain
        float strain01 = Math.Clamp(cell.ShearStrainRate * 0.1f, 0.0f, 1.0f);

        // Moisture derived from capillary cohesion (peak at 12 kPa)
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
    /// Generates a smooth Dual Contouring mesh directly from the granular continuum grid.
    /// </summary>
    public DualContourMesh GenerateMesh(DualContourMesher mesher, DualContourMesh? targetMesh = null)
    {
        return mesher.GenerateMesh(this, SizeX, SizeY, SizeZ, targetMesh);
    }
}
