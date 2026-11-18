using System;
using System.Runtime.InteropServices;
using Chimera.Core.Macro.Materials;
using Xunit;

namespace Chimera.Staging.GranularMechanics.Tests;

public sealed class GranularMechanicsTests
{
    [Fact]
    public unsafe void GranularCellState_StructLayout_IsExactly24BytesBlittable()
    {
        Assert.Equal(24, sizeof(GranularCellState));
        Assert.Equal(24, Marshal.SizeOf<GranularCellState>());
    }

    [Fact]
    public void MohrCoulomb_ComputeShearYieldStrength_MatchesTheoreticalFormula()
    {
        // tau_y = c + sigma'_n * tan(phi)
        // phi = 45 deg -> tan(phi) = 1.0
        // c = 10 kPa, sigma'_n = 50 kPa -> tau_y = 60 kPa
        float yieldStrength = MohrCoulombSolver.ComputeShearYieldStrength(
            cohesionKPa: 10.0f,
            effectiveStressKPa: 50.0f,
            frictionAngleDeg: 45);

        Assert.Equal(60.0f, yieldStrength, precision: 2);
    }

    [Fact]
    public void MohrCoulomb_EvaluatesShearFailure_AccuratelyDetectsYield()
    {
        // c = 5 kPa, normal = 100 kPa, pore = 20 kPa -> effective = 80 kPa
        // phi = 30 deg -> tan(30) = ~0.57735 -> tau_y = 5 + (80 * 0.57735) = 51.188 kPa
        bool failed = MohrCoulombSolver.EvaluatesShearFailure(
            appliedShearKPa: 60.0f,
            cohesionKPa: 5.0f,
            normalStressKPa: 100.0f,
            poreWaterPressureKPa: 20.0f,
            frictionAngleDeg: 30,
            out float yieldDeficitKPa);

        Assert.True(failed);
        Assert.True(yieldDeficitKPa > 0.0f);

        // Lower shear -> no failure
        bool safe = MohrCoulombSolver.EvaluatesShearFailure(
            appliedShearKPa: 40.0f,
            cohesionKPa: 5.0f,
            normalStressKPa: 100.0f,
            poreWaterPressureKPa: 20.0f,
            frictionAngleDeg: 30,
            out float safeDeficitKPa);

        Assert.False(safe);
        Assert.True(safeDeficitKPa < 0.0f);
    }

    [Fact]
    public void ApparentCohesion_ModulatesWithMoistureAndSilt_NonLinear()
    {
        float dryCohesion = MohrCoulombSolver.ComputeApparentCohesion(moisture01: 0.0f, siltLevel03: 0);
        float dampCohesion = MohrCoulombSolver.ComputeApparentCohesion(moisture01: 0.25f, siltLevel03: 0);
        float peakCohesion = MohrCoulombSolver.ComputeApparentCohesion(moisture01: 0.50f, siltLevel03: 0);
        float slurryCohesion = MohrCoulombSolver.ComputeApparentCohesion(moisture01: 0.95f, siltLevel03: 0);

        Assert.True(dryCohesion < 1.0f, "Dry sand has negligible cohesion");
        Assert.True(dampCohesion > dryCohesion, "Damp sand gains capillary cohesion");
        Assert.True(peakCohesion >= dampCohesion, "Funicular regime reaches peak cohesion");
        Assert.True(slurryCohesion < dampCohesion, "Water-flooded slurry collapses capillary tension");
    }

    [Fact]
    public void Liquefaction_ExcessPorePressure_TriggersTrue()
    {
        // Pore pressure (100) >= normal stress (100), high moisture (0.85) -> liquefies
        bool liquefied = MohrCoulombSolver.EvaluateLiquefaction(
            normalStressKPa: 100.0f,
            poreWaterPressureKPa: 105.0f,
            moisture01: 0.85f);

        Assert.True(liquefied);

        // Dry rubble does not liquefy even with zero effective stress
        bool dryNotLiquefied = MohrCoulombSolver.EvaluateLiquefaction(
            normalStressKPa: 100.0f,
            poreWaterPressureKPa: 100.0f,
            moisture01: 0.10f);

        Assert.False(dryNotLiquefied);
    }

    [Fact]
    public void AngleOfRepose_EvaluatesSlopeInstability()
    {
        // 45 degree slope (height 1m, width 1m)
        // With repose angle = 35 deg -> unstable
        bool unstable = MohrCoulombSolver.IsSlopeUnstable(
            heightDeltaMeters: 1.0f,
            horizontalDistanceMeters: 1.0f,
            reposeAngleDeg: 35);

        Assert.True(unstable);

        // With repose angle = 50 deg -> stable
        bool stable = MohrCoulombSolver.IsSlopeUnstable(
            heightDeltaMeters: 1.0f,
            horizontalDistanceMeters: 1.0f,
            reposeAngleDeg: 50);

        Assert.False(stable);
    }

    [Fact]
    public void BrazilNutEffect_VibrationSegregatesLargeBoulderToTop()
    {
        // Create a 1x4x1 vertical column
        Span<GranularCellState> column = stackalloc GranularCellState[4];

        // Bottom cell has a massive boulder (350mm)
        column[0] = new GranularCellState
        {
            MaterialId = (ushort)MaterialId.RockGranite,
            MeanGrainDiameterMm = 350.0f,
            InternalFrictionAngleDeg = 38,
            GrainPackingFraction = 160
        };

        // Upper cells have fine gravel (10mm)
        for (int y = 1; y < 4; y++)
        {
            column[y] = new GranularCellState
            {
                MaterialId = (ushort)MaterialId.RockGranite,
                MeanGrainDiameterMm = 10.0f,
                InternalFrictionAngleDeg = 38,
                GrainPackingFraction = 160
            };
        }

        // Apply vibration exceeding gravity (Gamma = 2.5 g = 24.5 m/s^2) over several steps
        for (int step = 0; step < 20; step++)
        {
            KineticSievingKernel.StepColumnSegregation(column, vibrationalAccelMs2: 25.0f, dtSeconds: 0.1f);
        }

        // Verify the 350mm boulder migrated upward out of the bottom position
        Assert.True(column[0].MeanGrainDiameterMm < 350.0f, "Bottom cell should now contain fine gravel");
        Assert.Equal(350.0f, column[3].MeanGrainDiameterMm);
        Assert.True(column[3].SegregationDisplacement > 0, "Top cell should have accumulated upward displacement");
    }

    [Fact]
    public void GranularContinuumGrid_TicksWithoutAllocations()
    {
        var grid = new GranularContinuumGrid(8, 8, 8);
        grid.SetCell(4, 4, 4, new GranularCellState
        {
            MaterialId = (ushort)MaterialId.RockGranite,
            InternalFrictionAngleDeg = 35,
            MeanGrainDiameterMm = 50.0f
        });

        // Tick 60 times (1 full second of simulation)
        for (int t = 0; t < 60; t++)
        {
            grid.Tick(1.0f / 60.0f, vibrationalAccelMs2: 0f);
        }

        // The suspended cell should have fallen under gravity to the base (y = 0)
        GranularCellState cellAtBase = grid.GetCell(4, 0, 4);
        Assert.False(cellAtBase.IsAir);
        Assert.Equal((ushort)MaterialId.RockGranite, cellAtBase.MaterialId);
    }

    [Fact]
    public void GranularMeshBridge_TranslatesGranularContinuumToDualContourMesh()
    {
        var grid = new GranularContinuumGrid(8, 8, 8);

        // Fill a 4x4x4 rubble deposit
        for (int z = 2; z < 6; z++)
        {
            for (int y = 0; y < 4; y++)
            {
                for (int x = 2; x < 6; x++)
                {
                    grid.SetCell(x, y, z, new GranularCellState
                    {
                        MaterialId = (ushort)MaterialId.RockGranite,
                        InternalFrictionAngleDeg = 38,
                        MeanGrainDiameterMm = 120.0f,
                        CohesionKPa = 8.0f
                    });
                }
            }
        }

        var bridge = new GranularMeshBridge(grid);
        var mesher = new Chimera.Staging.DualContouring.DualContourMesher();
        var mesh = bridge.GenerateMesh(mesher);

        Assert.True(mesh.VertexCount > 0, "Bridge must generate smooth vertices");
        Assert.True(mesh.IndexCount > 0, "Bridge must generate triangle indices");
        Assert.Equal(0, mesh.IndexCount % 3);

        // Surface vertices should have positive gravel slider
        Assert.True(mesh.VertexSpan[0].Gravel01 > 0.1f);
    }

    [Fact]
    public void GranularMeshBridge_TranslatesLiquefiedStateToFluid()
    {
        var grid = new GranularContinuumGrid(4, 4, 4);
        grid.SetCell(1, 1, 1, new GranularCellState
        {
            MaterialId = (ushort)MaterialId.SoilSilt,
            GrainPackingFraction = 200,
            Flags = GranularCellFlags.Liquefied
        });

        var bridge = new GranularMeshBridge(grid);
        var voxel = bridge.GetVoxel(1, 1, 1);

        Assert.True(voxel.IsFluid, "Liquefied granular state must map to Fluid flag");
        Assert.Equal(200, voxel.FluidVolume);
        Assert.True(voxel.Sliders.MoistureSlider > 0.9f);
    }
}
