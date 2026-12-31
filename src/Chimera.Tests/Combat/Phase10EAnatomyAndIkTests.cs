using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Chimera.Core.Combat;
using Chimera.Core.Macro.Anatomy;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Micro.Anatomy;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests.Combat;

/// <summary>
/// Independent Invariant VI test suite for Phase 10E:
/// <see cref="HeroShieldingIkState"/>, <see cref="HeroShieldingIkSolver"/>, and <see cref="AnatomicalGrasperSeverance"/>.
/// Exercises real <see cref="VoxelWorld"/> geometry, zero-allocation steady-state loops, severance suppression,
/// foot grounding gait mechanics, and adversarial non-finite input guards.
/// </summary>
public sealed class Phase10EAnatomyAndIkTests
{
    private const float EyeHeightMeters = 1.6f;
    private const float ReachRadiusMeters = 0.85f;

    private static VoxelWorld CreateFloorAndOptionalLeftWallWorld(
        bool withLeftWall,
        int wallX = -1,
        int minX = -6,
        int maxX = 24,
        int minZ = -6,
        int maxZ = 6,
        int floorY = 0)
    {
        var world = new VoxelWorld();
        Voxel solid = Voxel.CreateSolid(MaterialId.RockGranite);

        for (int x = minX; x <= maxX; x++)
        {
            for (int z = minZ; z <= maxZ; z++)
            {
                world.SetVoxel(x, floorY, z, solid);
            }
        }

        if (withLeftWall)
        {
            // Wall spans Y=1..3 at x=wallX so its +X face sits cleanly at x=(wallX + 1.0f).
            for (int y = floorY + 1; y <= floorY + 3; y++)
            {
                for (int z = -3; z <= 3; z++)
                {
                    world.SetVoxel(wallX, y, z, solid);
                }
            }
        }

        return world;
    }

    private static void AssertAllStateFieldsFiniteAndNormalized(in HeroShieldingIkState state)
    {
        AssertVectorFinite(state.LeftHandOffset);
        AssertVectorFinite(state.LeftHandWallNormal);
        AssertVectorFinite(state.LeftFootOffset);
        AssertVectorFinite(state.RightFootOffset);

        Assert.True(float.IsFinite(state.WallProximity));
        Assert.InRange(state.WallProximity, 0.0f, 1.0f);

        Assert.True(float.IsFinite(state.LeftHandBraceAngle));
        Assert.InRange(state.LeftHandBraceAngle, 0.0f, MathF.PI);

        Assert.True(float.IsFinite(state.StridePhase));
        Assert.InRange(state.StridePhase, 0.0f, MathF.Tau);

        Assert.True(state.IsWallShielding is 0 or 1);
        Assert.True(state.LeftFootGrounded is 0 or 1);
        Assert.True(state.RightFootGrounded is 0 or 1);
        Assert.True(state.LeftHandSevered is 0 or 1);
        Assert.True(state.RightHandSevered is 0 or 1);
        Assert.True(state.SeveredFingerMaskLeft <= AnatomicalGrasperSeverance.AllFingersMask);
        Assert.True(state.SeveredFingerMaskRight <= AnatomicalGrasperSeverance.AllFingersMask);
    }

    private static void AssertVectorFinite(in Vector3 v)
    {
        Assert.True(float.IsFinite(v.X), $"Expected finite X, got {v.X}");
        Assert.True(float.IsFinite(v.Y), $"Expected finite Y, got {v.Y}");
        Assert.True(float.IsFinite(v.Z), $"Expected finite Z, got {v.Z}");
    }

    [Fact]
    public void HeroShieldingIkState_IsUnmanagedAndBlittable()
    {
        Assert.False(RuntimeHelpers.IsReferenceOrContainsReferences<HeroShieldingIkState>());
        Assert.True(Marshal.SizeOf<HeroShieldingIkState>() > 0);
    }

    [Fact]
    public void HeroShieldingIkSolver_SteadyState1000Ticks_ZeroHeapAllocation()
    {
        VoxelWorld world = CreateFloorAndOptionalLeftWallWorld(withLeftWall: true, wallX: -1);
        HeroShieldingIkState state = default;

        Vector3 forward = -Vector3.UnitZ;
        Vector3 right = Vector3.UnitX;
        Vector3 velocity = new(0.0f, 0.0f, -2.5f);
        Vector3 feetPos = new(0.42f, 1.0f, 0.5f);

        // Warm up JIT, raycast loops, and severance helpers prior to measurement.
        for (ulong tick = 1UL; tick <= 30UL; tick++)
        {
            HeroShieldingIkSolver.Step(
                ref state,
                world,
                feetPos,
                forward,
                right,
                velocity,
                EyeHeightMeters,
                ReachRadiusMeters,
                tick);
        }

        Span<DfBodyPartAnatomy> scratchParts = stackalloc DfBodyPartAnatomy[2];
        scratchParts[0] = DfBodyPartAnatomy.CreateStandardHumanoidLimb((byte)AnatomicalPartId.LeftIndex, (byte)AnatomicalPartId.LeftHand);
        scratchParts[1] = DfBodyPartAnatomy.CreateStandardHumanoidLimb((byte)AnatomicalPartId.LeftRing, (byte)AnatomicalPartId.LeftHand);
        scratchParts[0].IsAmputated = true;
        _ = AnatomicalGrasperSeverance.ComputeSeveredFingerMask((ReadOnlySpan<DfBodyPartAnatomy>)scratchParts, isLeftHand: true);
        _ = AnatomicalGrasperSeverance.CanGripWithHand(0, 0x02);
        _ = AnatomicalGrasperSeverance.ComputeGripStrengthFactor(0, 0x02);
        AnatomicalGrasperSeverance.SyncSeveranceToIk(ref state, 0, 0, 0x02, 0x00);

        long allocBefore = GC.GetAllocatedBytesForCurrentThread();

        for (ulong tick = 31UL; tick <= 1030UL; tick++)
        {
            // Keep hero walking parallel to the wall at Z = 0..2 while staying within wall reach.
            float zPingPong = 1.5f * MathF.Sin(tick * 0.05f);
            Vector3 currentPos = new(0.42f, 1.0f, zPingPong);
            HeroShieldingIkSolver.Step(
                ref state,
                world,
                currentPos,
                forward,
                right,
                velocity,
                EyeHeightMeters,
                ReachRadiusMeters,
                tick);
        }

        long allocAfter = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0L, allocAfter - allocBefore);
        AssertAllStateFieldsFiniteAndNormalized(in state);
    }

    [Fact]
    public void WallShieldingIk_DetectsNearbyLeftWall_AndReleasesWhenMovingAway()
    {
        // Wall blocks occupy x = -1 (surface at x = 0.0).
        // Hero faces -Z so heroLeft = -right = -X.
        // At feetPos.X = 0.45f, shoulder origin is at x = 0.45 - 0.22 = 0.23m from the wall face.
        VoxelWorld world = CreateFloorAndOptionalLeftWallWorld(withLeftWall: true, wallX: -1);
        HeroShieldingIkState state = default;

        Vector3 forward = -Vector3.UnitZ;
        Vector3 right = Vector3.UnitX;
        Vector3 nearWallFeet = new(0.45f, 1.0f, 0.5f);

        for (ulong tick = 1UL; tick <= 60UL; tick++)
        {
            HeroShieldingIkSolver.Step(
                ref state,
                world,
                nearWallFeet,
                forward,
                right,
                Vector3.Zero,
                EyeHeightMeters,
                ReachRadiusMeters,
                tick);
        }

        Assert.Equal((byte)1, state.IsWallShielding);
        Assert.True(state.WallProximity > 0.5f, $"Expected WallProximity > 0.5f near wall, got {state.WallProximity}");
        Assert.True(state.LeftHandBraceAngle > 0.0f);
        AssertVectorFinite(state.LeftHandWallNormal);
        float normalLen = state.LeftHandWallNormal.Length();
        Assert.InRange(normalLen, 0.99f, 1.01f);
        // Wall is on -X, so surface normal pointing away from the wall toward the hero has +X (+right).
        Assert.True(
            Vector3.Dot(state.LeftHandWallNormal, right) > 0.5f,
            $"Expected LeftHandWallNormal to point away from -X wall (+right), got {state.LeftHandWallNormal}");

        // Move hero well clear of the wall and step 60 ticks.
        Vector3 openSpaceFeet = new(6.5f, 1.0f, 0.5f);
        for (ulong tick = 61UL; tick <= 120UL; tick++)
        {
            HeroShieldingIkSolver.Step(
                ref state,
                world,
                openSpaceFeet,
                forward,
                right,
                Vector3.Zero,
                EyeHeightMeters,
                ReachRadiusMeters,
                tick);
        }

        Assert.Equal((byte)0, state.IsWallShielding);
        Assert.True(state.WallProximity < 0.05f, $"Expected WallProximity to decay toward 0f, got {state.WallProximity}");
        Assert.Equal(0.0f, state.LeftHandBraceAngle);
        Assert.Equal(Vector3.Zero, state.LeftHandWallNormal);
    }

    [Fact]
    public void Severance_SuppressesWallShielding_AndDegradesFingerMasksAndGrip()
    {
        VoxelWorld world = CreateFloorAndOptionalLeftWallWorld(withLeftWall: true, wallX: -1);
        HeroShieldingIkState state = default;

        Vector3 forward = -Vector3.UnitZ;
        Vector3 right = Vector3.UnitX;
        Vector3 nearWallFeet = new(0.45f, 1.0f, 0.5f);

        // Establish active wall shielding first.
        for (ulong tick = 1UL; tick <= 30UL; tick++)
        {
            HeroShieldingIkSolver.Step(
                ref state,
                world,
                nearWallFeet,
                forward,
                right,
                Vector3.Zero,
                EyeHeightMeters,
                ReachRadiusMeters,
                tick);
        }

        Assert.Equal((byte)1, state.IsWallShielding);
        Assert.True(state.WallProximity > 0.5f);

        // Sever left hand and synchronize into IK state.
        AnatomicalGrasperSeverance.SyncSeveranceToIk(
            ref state,
            leftHandSevered: 1,
            rightHandSevered: 0,
            leftFingerMask: AnatomicalGrasperSeverance.AllFingersMask,
            rightFingerMask: 0x00);

        Assert.Equal((byte)1, state.LeftHandSevered);
        Assert.Equal(AnatomicalGrasperSeverance.AllFingersMask, state.SeveredFingerMaskLeft);
        Assert.Equal((byte)0, state.IsWallShielding);
        Assert.Equal(0.0f, state.WallProximity);

        // Even while still pressed against the solid wall, subsequent Solver steps must keep shielding cleared.
        for (ulong tick = 31UL; tick <= 90UL; tick++)
        {
            HeroShieldingIkSolver.Step(
                ref state,
                world,
                nearWallFeet,
                forward,
                right,
                Vector3.Zero,
                EyeHeightMeters,
                ReachRadiusMeters,
                tick);
        }

        Assert.Equal((byte)0, state.IsWallShielding);
        Assert.Equal(0.0f, state.WallProximity);
        Assert.Equal(Vector3.Zero, state.LeftHandOffset);
        Assert.Equal(Vector3.Zero, state.LeftHandWallNormal);
        Assert.Equal(0.0f, state.LeftHandBraceAngle);

        // Verify DfBodyPartAnatomy finger mask computation and hand isolation.
        DfBodyPartAnatomy intactThumb = DfBodyPartAnatomy.CreateStandardHumanoidLimb((byte)AnatomicalPartId.LeftThumb, (byte)AnatomicalPartId.LeftHand);
        Assert.Equal((byte)0, AnatomicalGrasperSeverance.ComputeSeveredFingerMask(in intactThumb, isLeftHand: true));

        DfBodyPartAnatomy severedLeftThumb = intactThumb;
        severedLeftThumb.IsAmputated = true;
        Assert.Equal((byte)(1 << (int)DigitId.Thumb), AnatomicalGrasperSeverance.ComputeSeveredFingerMask(in severedLeftThumb, isLeftHand: true));
        Assert.Equal((byte)0, AnatomicalGrasperSeverance.ComputeSeveredFingerMask(in severedLeftThumb, isLeftHand: false));

        DfBodyPartAnatomy severedLeftRing = DfBodyPartAnatomy.CreateStandardHumanoidLimb((byte)AnatomicalPartId.LeftRing, (byte)AnatomicalPartId.LeftHand);
        severedLeftRing.IsAmputated = true;
        Assert.Equal((byte)(1 << (int)DigitId.Ring), AnatomicalGrasperSeverance.ComputeSeveredFingerMask(in severedLeftRing, isLeftHand: true));

        DfBodyPartAnatomy severedLeftHand = DfBodyPartAnatomy.CreateStandardHumanoidLimb((byte)AnatomicalPartId.LeftHand, (byte)AnatomicalPartId.LeftForearm);
        severedLeftHand.IsAmputated = true;
        Assert.Equal(AnatomicalGrasperSeverance.AllFingersMask, AnatomicalGrasperSeverance.ComputeSeveredFingerMask(in severedLeftHand, isLeftHand: true));
        Assert.Equal((byte)0, AnatomicalGrasperSeverance.ComputeSeveredFingerMask(in severedLeftHand, isLeftHand: false));

        // Verify Span aggregation across multiple amputated digits.
        ReadOnlySpan<DfBodyPartAnatomy> leftDigits = stackalloc DfBodyPartAnatomy[] { severedLeftThumb, severedLeftRing };
        Assert.Equal((byte)((1 << (int)DigitId.Thumb) | (1 << (int)DigitId.Ring)), AnatomicalGrasperSeverance.ComputeSeveredFingerMask(leftDigits, isLeftHand: true));

        // Verify HumanoidHandRig finger mask computation.
        var handRig = new HumanoidHandRig(isRight: false);
        Assert.Equal((byte)0, AnatomicalGrasperSeverance.ComputeSeveredFingerMask(in handRig));

        handRig.Thumb.IsAmputated = true;
        handRig.Middle.IsAmputated = true;
        Assert.Equal((byte)((1 << (int)DigitId.Thumb) | (1 << (int)DigitId.Middle)), AnatomicalGrasperSeverance.ComputeSeveredFingerMask(in handRig));

        handRig.Index.IsAmputated = true;
        handRig.Ring.IsAmputated = true;
        handRig.Little.IsAmputated = true;
        Assert.Equal(AnatomicalGrasperSeverance.AllFingersMask, AnatomicalGrasperSeverance.ComputeSeveredFingerMask(in handRig));

        // Verify CanGripWithHand rules.
        Assert.True(AnatomicalGrasperSeverance.CanGripWithHand(handSevered: 0, severedFingerMask: 0x00));
        Assert.True(AnatomicalGrasperSeverance.CanGripWithHand(handSevered: 0, severedFingerMask: 0x01)); // Thumb only
        Assert.True(AnatomicalGrasperSeverance.CanGripWithHand(handSevered: 0, severedFingerMask: 0x02)); // Index only
        Assert.True(AnatomicalGrasperSeverance.CanGripWithHand(handSevered: 0, severedFingerMask: 0x0C)); // Middle + Ring
        Assert.False(AnatomicalGrasperSeverance.CanGripWithHand(handSevered: 0, severedFingerMask: 0x03)); // Thumb + Index
        Assert.False(AnatomicalGrasperSeverance.CanGripWithHand(handSevered: 0, severedFingerMask: 0x1C)); // 3 fingers (Middle+Ring+Little)
        Assert.False(AnatomicalGrasperSeverance.CanGripWithHand(handSevered: 0, severedFingerMask: 0x1F)); // All 5 fingers
        Assert.False(AnatomicalGrasperSeverance.CanGripWithHand(handSevered: 1, severedFingerMask: 0x00)); // Whole hand severed

        // Verify ComputeGripStrengthFactor monotonic degradation from 1.0f down to 0.0f.
        float s0 = AnatomicalGrasperSeverance.ComputeGripStrengthFactor(0, 0x00); // intact
        float s1 = AnatomicalGrasperSeverance.ComputeGripStrengthFactor(0, 0x10); // -Little
        float s2 = AnatomicalGrasperSeverance.ComputeGripStrengthFactor(0, 0x18); // -Ring,Little
        float s3 = AnatomicalGrasperSeverance.ComputeGripStrengthFactor(0, 0x1C); // -Middle,Ring,Little
        float s4 = AnatomicalGrasperSeverance.ComputeGripStrengthFactor(0, 0x1E); // -Index..Little
        float s5 = AnatomicalGrasperSeverance.ComputeGripStrengthFactor(0, 0x1F); // all fingers severed
        float sWholeHand = AnatomicalGrasperSeverance.ComputeGripStrengthFactor(1, 0x00);

        Assert.Equal(1.0f, s0);
        Assert.True(s0 > s1 && s1 > s2 && s2 > s3 && s3 > s4 && s4 > s5);
        Assert.Equal(0.0f, s5);
        Assert.Equal(0.0f, sWholeHand);

        // Verify thumb loss degrades grip more than little finger loss.
        float sThumbOnly = AnatomicalGrasperSeverance.ComputeGripStrengthFactor(0, 0x01);
        Assert.True(sThumbOnly < s1);
    }

    [Fact]
    public void FootGroundingAndAlternatingGait_WalkAlongSolidFloor120Ticks()
    {
        VoxelWorld worldA = CreateFloorAndOptionalLeftWallWorld(withLeftWall: false, minX: -4, maxX: 24, minZ: -4, maxZ: 4, floorY: 0);
        VoxelWorld worldB = CreateFloorAndOptionalLeftWallWorld(withLeftWall: false, minX: -4, maxX: 24, minZ: -4, maxZ: 4, floorY: 0);

        HeroShieldingIkState stateA = default;
        HeroShieldingIkState stateB = default;

        Vector3 forward = Vector3.UnitX;
        Vector3 right = Vector3.UnitZ;
        Vector3 velocity = new(3.0f, 0.0f, 0.0f);
        Vector3 feetPos = new(0.5f, 1.0f, 0.5f);

        int leftGroundedTicks = 0;
        int rightGroundedTicks = 0;
        int distinctFootOffsetTicks = 0;
        int alternatingGroundTicks = 0;
        int phaseChangedTicks = 0;

        float prevPhase = stateA.StridePhase;

        for (ulong tick = 1UL; tick <= 120UL; tick++)
        {
            feetPos += velocity * HeroShieldingIkSolver.FixedDt;

            HeroShieldingIkSolver.Step(ref stateA, worldA, feetPos, forward, right, velocity, EyeHeightMeters, ReachRadiusMeters, tick);
            HeroShieldingIkSolver.Step(ref stateB, worldB, feetPos, forward, right, velocity, EyeHeightMeters, ReachRadiusMeters, tick);

            // Deterministic lockstep parity between two independent runs.
            Assert.Equal(stateA.StridePhase, stateB.StridePhase);
            Assert.Equal(stateA.LeftFootOffset, stateB.LeftFootOffset);
            Assert.Equal(stateA.RightFootOffset, stateB.RightFootOffset);
            Assert.Equal(stateA.LeftFootGrounded, stateB.LeftFootGrounded);
            Assert.Equal(stateA.RightFootGrounded, stateB.RightFootGrounded);

            AssertAllStateFieldsFiniteAndNormalized(in stateA);

            if (MathF.Abs(stateA.StridePhase - prevPhase) > 1e-5f)
            {
                phaseChangedTicks++;
            }
            prevPhase = stateA.StridePhase;

            if (stateA.LeftFootGrounded == 1) leftGroundedTicks++;
            if (stateA.RightFootGrounded == 1) rightGroundedTicks++;
            if (stateA.LeftFootGrounded != stateA.RightFootGrounded) alternatingGroundTicks++;

            if (Vector3.DistanceSquared(stateA.LeftFootOffset, stateA.RightFootOffset) > 1e-4f)
            {
                distinctFootOffsetTicks++;
            }
        }

        Assert.True(phaseChangedTicks > 100, $"Expected StridePhase to advance deterministically across ticks, changed on {phaseChangedTicks}/120 ticks");
        Assert.True(leftGroundedTicks > 15, $"Expected left foot to ground on solid floor repeatedly, got {leftGroundedTicks}");
        Assert.True(rightGroundedTicks > 15, $"Expected right foot to ground on solid floor repeatedly, got {rightGroundedTicks}");
        Assert.True(alternatingGroundTicks > 10, $"Expected alternating stance/swing phases, got {alternatingGroundTicks}");
        Assert.True(distinctFootOffsetTicks > 100, $"Expected distinct left/right foot offsets mid-stride, got {distinctFootOffsetTicks}");

        // Standing still on the solid floor should ground both feet.
        for (ulong tick = 121UL; tick <= 150UL; tick++)
        {
            HeroShieldingIkSolver.Step(ref stateA, worldA, feetPos, forward, right, Vector3.Zero, EyeHeightMeters, ReachRadiusMeters, tick);
        }

        Assert.Equal((byte)1, stateA.LeftFootGrounded);
        Assert.Equal((byte)1, stateA.RightFootGrounded);
    }

    [Fact]
    public void ExtremeAndAdversarialInputs_NeverProduceNaNOrInfinity()
    {
        VoxelWorld world = CreateFloorAndOptionalLeftWallWorld(withLeftWall: true, wallX: -1);

        // Pre-poison state with NaN, Infinity, and out-of-range flag/mask bytes.
        var state = new HeroShieldingIkState
        {
            LeftHandOffset = new Vector3(float.NaN, float.PositiveInfinity, float.NegativeInfinity),
            LeftHandWallNormal = new Vector3(float.NaN, float.NaN, float.NaN),
            WallProximity = float.NaN,
            IsWallShielding = 250,
            LeftHandBraceAngle = float.PositiveInfinity,
            LeftFootOffset = new Vector3(float.NegativeInfinity, float.NaN, 1e20f),
            RightFootOffset = new Vector3(float.NaN, float.PositiveInfinity, float.NaN),
            StridePhase = float.NaN,
            LeftFootGrounded = 99,
            RightFootGrounded = 77,
            SeveredFingerMaskLeft = 0xFF,
            SeveredFingerMaskRight = 0xAA,
            LeftHandSevered = 0,
            RightHandSevered = 42,
            LastMicroTick = 0UL
        };

        // Feed extreme velocities, zero forward/right vectors, and NaN eyeHeight / infinite reach.
        for (ulong tick = 1UL; tick <= 10UL; tick++)
        {
            HeroShieldingIkSolver.Step(
                ref state,
                world,
                heroFeetPos: new Vector3(0.45f, 1.0f, 0.5f),
                heroForward: Vector3.Zero,
                heroRight: Vector3.Zero,
                heroVelocity: new Vector3(1e9f, -1e9f, float.PositiveInfinity),
                eyeHeight: float.NaN,
                reachRadius: float.PositiveInfinity,
                microTickIndex: tick);

            AssertAllStateFieldsFiniteAndNormalized(in state);
        }

        // Also guard non-finite feetPos and NaN forward/right vectors.
        HeroShieldingIkSolver.Step(
            ref state,
            world,
            heroFeetPos: new Vector3(float.NaN, float.PositiveInfinity, float.NegativeInfinity),
            heroForward: new Vector3(float.NaN, 0.0f, float.NegativeInfinity),
            heroRight: new Vector3(float.PositiveInfinity, float.NaN, 0.0f),
            heroVelocity: new Vector3(float.NaN, float.NaN, float.NaN),
            eyeHeight: -50.0f,
            reachRadius: float.NaN,
            microTickIndex: 11UL);

        AssertAllStateFieldsFiniteAndNormalized(in state);
    }
}
