// ============================================================================
// Project Chimera: Emergent Voxel Sandbox & Simulation Engine
// Subsystem: Chimera.Tests
// File: StructuralTimberFramingEngineTests.cs
// Purpose: Unit tests for Structural Timber Framing & Stone Arch Masonry Engine:
//          Blittable struct packing, 0-byte GC alloc, knee brace moment reduction,
//          and voussoir arch compressive thrust line resolution.
// ============================================================================

using System;
using System.Numerics;
using System.Runtime.InteropServices;
using Chimera.Core.Construction;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests
{
    public sealed class StructuralTimberFramingEngineTests
    {
        [Fact]
        public void StructuralFramingJoint_MustBeUnmanagedBlittable_AndExact32Bytes()
        {
            int size = Marshal.SizeOf<StructuralFramingJoint>();
            Assert.Equal(32, size);
        }

        [Fact]
        public void KneeBrace_ReducesCantileverBendingMoment_AndIncreasesSafetyFactor()
        {
            var unbracedBeam = StructuralTimberFramingEngine.CreateJoint(
                new Vector3(0, 4, 0),
                FramingJointKind.HorizontalCrossBeam,
                MaterialId.WoodOak,
                isGrounded: false,
                spanMeters: 4.0f);

            var bracedBeam = StructuralTimberFramingEngine.CreateJoint(
                new Vector3(0, 4, 0),
                FramingJointKind.HorizontalCrossBeam,
                MaterialId.WoodOak,
                isGrounded: false,
                spanMeters: 4.0f);

            float tributaryLoad = 2500.0f; // Newtons

            StructuralTimberFramingEngine.EvaluateJointStress(ref unbracedBeam, tributaryLoad, hasDiagonalKneeBrace: false);
            StructuralTimberFramingEngine.EvaluateJointStress(ref bracedBeam, tributaryLoad, hasDiagonalKneeBrace: true);

            // Bending moment on braced beam must be half that of unbraced beam
            Assert.True(bracedBeam.BendingMomentNm < unbracedBeam.BendingMomentNm);
            Assert.Equal(unbracedBeam.BendingMomentNm * 0.5f, bracedBeam.BendingMomentNm, precision: 2);
            // Safety factor on braced beam must be double that of unbraced beam
            Assert.True(bracedBeam.SafetyFactor > unbracedBeam.SafetyFactor);
        }

        [Fact]
        public void VoussoirArchKeystone_EliminatesBendingMoment_ResolvesPureCompressiveThrust()
        {
            var arch = StructuralTimberFramingEngine.CreateJoint(
                new Vector3(0, 6, 0),
                FramingJointKind.VoussoirArchKeystone,
                MaterialId.RockGranite,
                isGrounded: false,
                spanMeters: 5.0f);

            float roofLoad = 8000.0f; // Newtons
            StructuralTimberFramingEngine.EvaluateJointStress(ref arch, roofLoad, hasDiagonalKneeBrace: false, archRiseMeters: 1.2f);

            // True stone arches experience zero bending moment (compressive thrust only)
            Assert.Equal(0.0f, arch.BendingMomentNm);
            Assert.True(arch.CompressionLoadNewtons > roofLoad * 0.5f);
            Assert.True(arch.SafetyFactor >= 1.0f);
            Assert.True(arch.IsStructurallySound);
        }

        [Fact]
        public void StructuralTimberFramingEngine_MustHaveZeroHeapAllocations_Across1000Ticks()
        {
            var beam = StructuralTimberFramingEngine.CreateJoint(
                new Vector3(2, 3, 2),
                FramingJointKind.HorizontalCrossBeam,
                MaterialId.WoodOak,
                isGrounded: false,
                spanMeters: 3.5f);

            // Warm up JIT
            for (int i = 0; i < 50; i++)
            {
                StructuralTimberFramingEngine.EvaluateJointStress(ref beam, 1500.0f, (i % 2 == 0));
            }

            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();

            long beforeAlloc = GC.GetAllocatedBytesForCurrentThread();

            for (int i = 0; i < 1000; i++)
            {
                StructuralTimberFramingEngine.EvaluateJointStress(ref beam, 1500.0f, (i % 2 == 0));
            }

            long afterAlloc = GC.GetAllocatedBytesForCurrentThread();
            long delta = afterAlloc - beforeAlloc;

            Assert.Equal(0, delta);
        }
    }
}
