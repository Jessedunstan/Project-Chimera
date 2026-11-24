// ============================================================================
// Project Chimera: Emergent Voxel Sandbox & Simulation Engine
// Subsystem: Chimera.Tests
// File: ColonistVisualThoughtEngineTests.cs
// Purpose: Unit and invariant test suite for Colonist 3D Thought Bubbles,
//          Dynamic Social Webs & Mental Break Cascades (RimWorld Micro-Psychology).
// ============================================================================

using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Chimera.Core.Micro.Mental;
using Chimera.Core.Micro.Needs;
using Chimera.Core.Micro.Psychology;
using Xunit;

namespace Chimera.Tests
{
    public class ColonistVisualThoughtEngineTests
    {
        [Fact]
        public void StructLayout_ColonistVisualThoughtState_IsUnmanagedBlittable_WithExactExpectedPacking()
        {
            Assert.True(RuntimeHelpers.IsReferenceOrContainsReferences<ColonistVisualThoughtState>() == false,
                "ColonistVisualThoughtState must be a pure unmanaged blittable struct with zero managed references.");

            int structSize = Marshal.SizeOf<ColonistVisualThoughtState>();
            Assert.Equal(32, structSize);
        }

        [Fact]
        public void StructLayout_SocialInteractionEvent_IsUnmanagedBlittable_WithExactExpectedPacking()
        {
            Assert.True(RuntimeHelpers.IsReferenceOrContainsReferences<SocialInteractionEvent>() == false,
                "SocialInteractionEvent must be a pure unmanaged blittable struct with zero managed references.");

            int structSize = Marshal.SizeOf<SocialInteractionEvent>();
            Assert.Equal(32, structSize);
        }

        [Fact]
        public void VisualThought_EmergesFromLowestNeed_HungerAndExhaustion()
        {
            var state = ColonistVisualThoughtEngine.CreateDefault(1, new Vector3(0f, 1.8f, 0f));
            state.DisplayTimerSeconds = 0.0f; // force refresh

            var starvingNeeds = new PawnNeedTracker(1UL)
            {
                FoodSaturation = 0.15f,
                RestEnergy = 0.80f,
                JoyLevel = 0.80f
            };

            ColonistVisualThoughtEngine.UpdateVisualThoughtState(
                ref state,
                new Vector3(0f, 1.8f, 0f),
                starvingNeeds,
                currentMoodNormalized: 0.35f,
                StagedBreakKind.None);

            Assert.Equal(VisualThoughtIconKind.HungerPangs, state.ActiveIcon);
            Assert.True(state.ThoughtIntensity < 0.0f);

            // Now test exhaustion
            state.DisplayTimerSeconds = 0.0f; // force refresh
            var exhaustedNeeds = new PawnNeedTracker(1UL)
            {
                FoodSaturation = 0.90f,
                RestEnergy = 0.10f,
                JoyLevel = 0.80f
            };

            ColonistVisualThoughtEngine.UpdateVisualThoughtState(
                ref state,
                new Vector3(0f, 1.8f, 0f),
                exhaustedNeeds,
                currentMoodNormalized: 0.30f,
                StagedBreakKind.None);

            Assert.Equal(VisualThoughtIconKind.ExhaustionSleep, state.ActiveIcon);
        }

        [Fact]
        public void VisualThought_MentalBreak_OverridesAllOtherNeedsWithAgitation()
        {
            var state = ColonistVisualThoughtEngine.CreateDefault(1, new Vector3(0f, 1.8f, 0f));

            var satisfiedNeeds = new PawnNeedTracker(1UL)
            {
                FoodSaturation = 0.90f,
                RestEnergy = 0.90f,
                JoyLevel = 0.90f
            };

            ColonistVisualThoughtEngine.UpdateVisualThoughtState(
                ref state,
                new Vector3(0f, 1.8f, 0f),
                satisfiedNeeds,
                currentMoodNormalized: 0.10f,
                StagedBreakKind.Berserk);

            Assert.Equal(VisualThoughtIconKind.MentalBreakAgitation, state.ActiveIcon);
            Assert.Equal(StagedBreakKind.Berserk, state.BreakState);
            Assert.True(state.IsDistressed);
        }

        [Fact]
        public void SocialInteraction_SharedAleToast_YieldsHighCamaraderieOpinionBonus()
        {
            var posA = new Vector3(10f, 1f, 10f);
            var posB = new Vector3(12f, 1f, 10f); // 2m distance

            bool occurred = ColonistVisualThoughtEngine.TryEvaluateSocialExchange(
                initiatorId: 101,
                recipientId: 102,
                posA,
                posB,
                opinionOfOther: 25.0f,
                hasDwarvenAle: true,
                currentTimestampSec: 120.0f,
                out var socialEvent);

            Assert.True(occurred);
            Assert.Equal(SocialInteractionKind.SharedAleToast, socialEvent.Kind);
            Assert.True(socialEvent.WasAccepted != 0);
            Assert.Equal(12.0f, socialEvent.OpinionDelta);
            Assert.InRange(socialEvent.DistanceMeters, 1.9f, 2.1f);
        }

        [Fact]
        public void ColonistVisualThoughtEngine_ZeroSteadyStateHeapAllocation_Across1000Ticks()
        {
            var state = ColonistVisualThoughtEngine.CreateDefault(1, Vector3.Zero);
            var needs = new PawnNeedTracker(1UL) { FoodSaturation = 0.8f, RestEnergy = 0.8f, JoyLevel = 0.8f };
            var headPos = new Vector3(5f, 1.8f, 5f);
            var posB = new Vector3(6f, 1.8f, 5f);

            // Warm up
            ColonistVisualThoughtEngine.UpdateVisualThoughtState(ref state, headPos, needs, 0.7f, StagedBreakKind.None);
            ColonistVisualThoughtEngine.TryEvaluateSocialExchange(1, 2, headPos, posB, 30f, true, 1f, out _);

            long startAlloc = GC.GetAllocatedBytesForCurrentThread();

            for (int i = 0; i < 1000; i++)
            {
                ColonistVisualThoughtEngine.UpdateVisualThoughtState(ref state, headPos, needs, 0.7f, StagedBreakKind.None);
                ColonistVisualThoughtEngine.TryEvaluateSocialExchange(1, 2, headPos, posB, 30f, (i % 2 == 0), i * 0.016f, out _);
            }

            long deltaAlloc = GC.GetAllocatedBytesForCurrentThread() - startAlloc;
            Assert.Equal(0, deltaAlloc);
        }
    }
}
