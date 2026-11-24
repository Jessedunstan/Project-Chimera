// ============================================================================
// Project Chimera: Emergent Voxel Sandbox & Simulation Engine
// Subsystem: Chimera.Tests
// File: CavernLizardEcologyEngineTests.cs
// Purpose: Unit and invariant tests for Rain World Cavern Lizard Ecology Engine:
//          Struct size, 0-byte steady-state GC delta, Verlet drag constraints,
//          and trophic predation rules.
// ============================================================================

using System;
using System.Numerics;
using System.Runtime.InteropServices;
using Chimera.Core.Ecology;
using Xunit;

namespace Chimera.Tests
{
    public sealed class CavernLizardEcologyEngineTests
    {
        [Fact]
        public void CavernLizardState_MustBeUnmanagedBlittable_AndExact64Bytes()
        {
            int size = Marshal.SizeOf<CavernLizardState>();
            Assert.Equal(64, size);
        }

        [Fact]
        public void CavernLizardState_CreateDefault_InitializesAccurateBiteForces()
        {
            var red = CavernLizardEcologyEngine.CreateLizard(101, CavernLizardKind.RedApex, Vector3.Zero);
            var green = CavernLizardEcologyEngine.CreateLizard(102, CavernLizardKind.GreenArmored, Vector3.Zero);
            var pink = CavernLizardEcologyEngine.CreateLizard(103, CavernLizardKind.PinkClimber, Vector3.Zero);

            Assert.Equal(1250.0f, red.JawBiteForceNewtons);
            Assert.Equal(650.0f, green.JawBiteForceNewtons);
            Assert.Equal(380.0f, pink.JawBiteForceNewtons);
            Assert.True(red.IsApexPredator);
            Assert.False(green.IsApexPredator);
        }

        [Fact]
        public void CavernLizard_PinkClimber_ActivatesWallClimbing_WhenTargetIsElevatedNearWall()
        {
            var pink = CavernLizardEcologyEngine.CreateLizard(103, CavernLizardKind.PinkClimber, new Vector3(10, 5, 10));
            Vector3 elevatedPrey = new Vector3(10, 8, 11);

            CavernLizardEcologyEngine.StepLizardMicroTick(
                ref pink,
                in elevatedPrey,
                hasValidPreyTarget: true,
                isNearVerticalWall: true);

            Assert.Equal((byte)1, pink.IsWallClimbing);
            Assert.Equal(CavernLizardBehavior.VerticalClimbing, pink.Behavior);
            Assert.True(pink.Velocity.Y > 0.0f);
        }

        [Fact]
        public void CavernLizard_BiteLatchAndDrag_ClampsPreyViaVerletConstraint()
        {
            var red = CavernLizardEcologyEngine.CreateLizard(101, CavernLizardKind.RedApex, new Vector3(0, 0, 0));
            Vector3 prey = new Vector3(0.5f, 0, 0.5f);

            // Step tick when close enough to latch
            CavernLizardEcologyEngine.StepLizardMicroTick(
                ref red,
                in prey,
                hasValidPreyTarget: true,
                isNearVerticalWall: false);

            Assert.Equal((byte)1, red.IsBiteLatched);
            Assert.Equal(CavernLizardBehavior.BiteLatchedDrag, red.Behavior);

            // Now move lizard far away, verify Verlet solver pulls carcass within constraint
            Vector3 distantMouth = new Vector3(10, 0, 0);
            Vector3 carcass = new Vector3(0, 0, 0);

            CavernLizardEcologyEngine.SolveVerletDragConstraint(
                ref carcass,
                in distantMouth,
                CavernLizardEcologyEngine.MaxDragConstraintLength,
                1.0f / 60.0f);

            float distance = Vector3.Distance(distantMouth, carcass);
            Assert.True(distance <= CavernLizardEcologyEngine.MaxDragConstraintLength + 0.1f,
                $"Carcass distance {distance} exceeded constraint tolerance {CavernLizardEcologyEngine.MaxDragConstraintLength}");
        }

        [Fact]
        public void CavernLizard_TrophicPredationHierarchy_ResolvesCorrectly()
        {
            Assert.True(CavernLizardEcologyEngine.CanPredate(CavernLizardKind.RedApex, CavernLizardKind.GreenArmored));
            Assert.True(CavernLizardEcologyEngine.CanPredate(CavernLizardKind.RedApex, CavernLizardKind.PinkClimber));
            Assert.False(CavernLizardEcologyEngine.CanPredate(CavernLizardKind.PinkClimber, CavernLizardKind.RedApex));
            Assert.False(CavernLizardEcologyEngine.CanPredate(CavernLizardKind.GreenArmored, CavernLizardKind.RedApex));
        }

        [Fact]
        public void CavernLizardEcologyEngine_MustHaveZeroHeapAllocations_Across1000Ticks()
        {
            var red = CavernLizardEcologyEngine.CreateLizard(101, CavernLizardKind.RedApex, new Vector3(5, 10, 5));
            Vector3 prey = new Vector3(8, 10, 8);

            // Warm up JIT
            for (int i = 0; i < 50; i++)
            {
                CavernLizardEcologyEngine.StepLizardMicroTick(ref red, in prey, true, false);
            }

            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();

            long beforeAlloc = GC.GetAllocatedBytesForCurrentThread();

            for (int i = 0; i < 1000; i++)
            {
                CavernLizardEcologyEngine.StepLizardMicroTick(ref red, in prey, true, (i % 2 == 0));
            }

            long afterAlloc = GC.GetAllocatedBytesForCurrentThread();
            long delta = afterAlloc - beforeAlloc;

            Assert.Equal(0, delta);
        }
    }
}
