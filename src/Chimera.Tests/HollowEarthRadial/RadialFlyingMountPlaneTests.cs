using System;
using System.Numerics;
using Chimera.Core.HollowEarthRadial;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests.HollowEarthRadial;

public sealed class RadialFlyingMountPlaneTests
{
    private readonly struct FlatOpenSdfEvaluator : RadialGravityCollider.IRadialSdfEvaluator
    {
        public float EvaluateSdf(Vector3 pos) => 100.0f;

        public Vector3 EvaluateSdfNormal(Vector3 pos) => Vector3.UnitY;

        public void EvaluateGravityAndUp(
            Vector3 pos,
            Vector3 fallbackUp,
            float baseGravityAccel,
            out Vector3 gravityDir,
            out Vector3 up,
            out float gravityAccel)
        {
            gravityDir = -Vector3.UnitY;
            up = Vector3.UnitY;
            gravityAccel = baseGravityAccel;
        }

        public bool EvaluateVoxelIsSolid(int vx, int vy, int vz) => false;
    }

    private static RadialFlyingMountState CreateRiddenMount(Vector3? pos = null)
    {
        return new RadialFlyingMountState
        {
            Position = pos ?? new Vector3(0.0f, 50.0f, 0.0f),
            Velocity = new Vector3(0.0f, 0.0f, -RadialFlyingMount.MinCruiseGlideSpeed),
            Forward = -Vector3.UnitZ,
            Up = Vector3.UnitY,
            Stamina = RadialFlyingMount.DefaultMaxStamina,
            WingPhase = 0.0f,
            ThrottleSpeed = RadialFlyingMount.MinCruiseGlideSpeed,
            BankAngleRad = 0.0f,
            PitchAngleRad = 0.0f,
            IsSummoned = true,
            IsRidden = true
        };
    }

    private static Vector3 MakeAim(Vector3 baseForward, Vector3 up, float yawRad, float pitchRad)
    {
        Vector3 right = Vector3.Normalize(Vector3.Cross(up, baseForward));
        Vector3 horiz = Vector3.Normalize((baseForward * MathF.Cos(yawRad)) + (right * MathF.Sin(yawRad)));
        return Vector3.Normalize((horiz * MathF.Cos(pitchRad)) + (up * MathF.Sin(pitchRad)));
    }

    [Fact]
    public void ComputeExcessPitchInput_EnforcesThirtyPercentDeadzone_AndScalesProportionally()
    {
        Assert.Equal(0.0f, RadialFlyingMount.ComputeExcessPitchInput(0.0f), 5);
        Assert.Equal(0.0f, RadialFlyingMount.ComputeExcessPitchInput(0.15f), 5);
        Assert.Equal(0.0f, RadialFlyingMount.ComputeExcessPitchInput(-0.15f), 5);
        Assert.Equal(0.0f, RadialFlyingMount.ComputeExcessPitchInput(0.30f), 5);
        Assert.Equal(0.0f, RadialFlyingMount.ComputeExcessPitchInput(-0.30f), 5);

        Assert.Equal(0.50f, RadialFlyingMount.ComputeExcessPitchInput(0.65f), 4);
        Assert.Equal(-0.50f, RadialFlyingMount.ComputeExcessPitchInput(-0.65f), 4);
        Assert.Equal(1.0f, RadialFlyingMount.ComputeExcessPitchInput(1.0f), 4);
        Assert.Equal(-1.0f, RadialFlyingMount.ComputeExcessPitchInput(-1.0f), 4);

        Assert.Equal(0.0f, RadialFlyingMount.ComputeExcessPitchInput(float.NaN), 5);
        Assert.Equal(0.0f, RadialFlyingMount.ComputeExcessPitchInput(float.PositiveInfinity), 5);
    }

    [Fact]
    public void FreeLookLeftRight_RotatesCameraAimWithoutSteeringMountHeading()
    {
        var world = new VoxelWorld();
        var eval = new FlatOpenSdfEvaluator();
        RadialFlyingMountState mount = CreateRiddenMount();
        Vector3 initialForward = mount.Forward;

        // Sweep camera yaw ±135° left/right across 120 ticks while flying forward.
        for (int t = 0; t < 120; t++)
        {
            float yaw = MathF.Sin(t * 0.08f) * 2.35f;
            Vector3 freeLookAim = MakeAim(initialForward, Vector3.UnitY, yawRad: yaw, pitchRad: 0.0f);
            RadialFlyingMount.Step(
                world,
                in eval,
                ref mount,
                moveInput: Vector2.UnitY,
                aimDirection: freeLookAim,
                jumpAscend: false,
                crouchDescend: false);
        }

        Assert.True(Vector3.Dot(mount.Forward, initialForward) > 0.9999f,
            $"Free-look L/R should not steer mount heading; Forward={mount.Forward}, initial={initialForward}");
        Assert.True(MathF.Abs(mount.BankAngleRad) < 1e-4f);
    }

    [Fact]
    public void CameraPitchInsideDeadzone_DoesNotPitchMount_WhileExcessPitchSteersUpAndDown()
    {
        var world = new VoxelWorld();
        var eval = new FlatOpenSdfEvaluator();

        // 1. Inside ±30% deadzone (±22° vs ±88° max = ±25%): mount must stay completely level.
        RadialFlyingMountState deadzoneUp = CreateRiddenMount();
        float deadzonePitchRad = 22.0f * (MathF.PI / 180.0f);
        for (int t = 0; t < 90; t++)
        {
            Vector3 aim = MakeAim(-Vector3.UnitZ, Vector3.UnitY, yawRad: 0.4f, pitchRad: deadzonePitchRad);
            RadialFlyingMount.Step(world, in eval, ref deadzoneUp, Vector2.UnitY, aim, false, false);
        }
        Assert.True(MathF.Abs(deadzoneUp.PitchAngleRad) < 1e-4f,
            $"Pitch inside ±30% deadzone should not pitch mount; got {deadzoneUp.PitchAngleRad:F4} rad");
        Assert.True(MathF.Abs(deadzoneUp.Forward.Y) < 1e-4f);

        RadialFlyingMountState deadzoneDown = CreateRiddenMount();
        for (int t = 0; t < 90; t++)
        {
            Vector3 aim = MakeAim(-Vector3.UnitZ, Vector3.UnitY, yawRad: -0.4f, pitchRad: -deadzonePitchRad);
            RadialFlyingMount.Step(world, in eval, ref deadzoneDown, Vector2.UnitY, aim, false, false);
        }
        Assert.True(MathF.Abs(deadzoneDown.PitchAngleRad) < 1e-4f);

        // 2. Beyond +30% (e.g. +48° vs +72°): both climb, and +72° pitches faster proportionally.
        RadialFlyingMountState mildClimb = CreateRiddenMount();
        RadialFlyingMountState steepClimb = CreateRiddenMount();
        float mildPitchRad = 48.0f * (MathF.PI / 180.0f);
        float steepPitchRad = 72.0f * (MathF.PI / 180.0f);
        for (int t = 0; t < 30; t++)
        {
            Vector3 mildAim = MakeAim(-Vector3.UnitZ, mildClimb.Up, yawRad: 0.0f, pitchRad: mildPitchRad);
            Vector3 steepAim = MakeAim(-Vector3.UnitZ, steepClimb.Up, yawRad: 0.0f, pitchRad: steepPitchRad);
            RadialFlyingMount.Step(world, in eval, ref mildClimb, Vector2.UnitY, mildAim, false, false);
            RadialFlyingMount.Step(world, in eval, ref steepClimb, Vector2.UnitY, steepAim, false, false);
        }
        Assert.True(mildClimb.PitchAngleRad > 0.10f && mildClimb.Forward.Y > 0.10f);
        Assert.True(steepClimb.PitchAngleRad > mildClimb.PitchAngleRad + 0.08f,
            $"Larger excess pitch should climb faster: mild={mildClimb.PitchAngleRad:F3}, steep={steepClimb.PitchAngleRad:F3}");
        Assert.True(steepClimb.Position.Y > mildClimb.Position.Y);

        // 3. Beyond -30% (-62°): mount dives downward.
        RadialFlyingMountState dive = CreateRiddenMount(new Vector3(0.0f, 120.0f, 0.0f));
        float divePitchRad = -62.0f * (MathF.PI / 180.0f);
        for (int t = 0; t < 45; t++)
        {
            Vector3 diveAim = MakeAim(-Vector3.UnitZ, dive.Up, yawRad: 0.5f, pitchRad: divePitchRad);
            RadialFlyingMount.Step(world, in eval, ref dive, Vector2.UnitY, diveAim, false, false);
        }
        Assert.True(dive.PitchAngleRad < -0.20f && dive.Forward.Y < -0.20f);
        Assert.True(dive.Position.Y < 120.0f);
    }

    [Fact]
    public void BankAndTurn_ADInputs_BankMountAndCarveCoordinatedHorizontalTurn()
    {
        var world = new VoxelWorld();
        var eval = new FlatOpenSdfEvaluator();

        // A-key (+Right in local mount frame): banks and turns toward +initialRight.
        RadialFlyingMountState turnPos = CreateRiddenMount();
        Vector3 initialRight = turnPos.Right;
        for (int t = 0; t < 20; t++)
        {
            RadialFlyingMount.Step(world, in eval, ref turnPos, new Vector2(1.0f, 1.0f), Vector3.Zero, false, false);
        }
        Assert.True(Vector3.Dot(turnPos.Up, initialRight) > 0.35f, "Up vector should bank inward into turn");
        for (int t = 20; t < 60; t++)
        {
            RadialFlyingMount.Step(world, in eval, ref turnPos, new Vector2(1.0f, 1.0f), Vector3.Zero, false, false);
        }
        Vector3 currentRightPos = Vector3.Normalize(Vector3.Cross(Vector3.UnitY, turnPos.Forward));
        Assert.True(turnPos.BankAngleRad > 0.45f, $"Expected positive bank angle, got {turnPos.BankAngleRad:F3}");
        Assert.True(Vector3.Dot(turnPos.Up, currentRightPos) > 0.45f, "Up vector should stay banked inward relative to current heading");
        Assert.True(Vector3.Dot(turnPos.Forward, initialRight) > 0.60f, "Forward should carve coordinated yaw turn");

        // D-key (-Right in local mount frame): banks and turns in opposite direction.
        RadialFlyingMountState turnNeg = CreateRiddenMount();
        for (int t = 0; t < 20; t++)
        {
            RadialFlyingMount.Step(world, in eval, ref turnNeg, new Vector2(-1.0f, 1.0f), Vector3.Zero, false, false);
        }
        Assert.True(Vector3.Dot(turnNeg.Up, -initialRight) > 0.35f);
        for (int t = 20; t < 60; t++)
        {
            RadialFlyingMount.Step(world, in eval, ref turnNeg, new Vector2(-1.0f, 1.0f), Vector3.Zero, false, false);
        }
        Vector3 currentRightNeg = Vector3.Normalize(Vector3.Cross(Vector3.UnitY, turnNeg.Forward));
        Assert.True(turnNeg.BankAngleRad < -0.45f, $"Expected negative bank angle, got {turnNeg.BankAngleRad:F3}");
        Assert.True(Vector3.Dot(turnNeg.Up, -currentRightNeg) > 0.45f);
        Assert.True(Vector3.Dot(turnNeg.Forward, -initialRight) > 0.60f);

        // Releasing A/D levels bank back toward 0.
        for (int t = 0; t < 90; t++)
        {
            RadialFlyingMount.Step(world, in eval, ref turnPos, new Vector2(0.0f, 1.0f), Vector3.Zero, false, false);
        }
        Assert.True(MathF.Abs(turnPos.BankAngleRad) < 0.05f, $"Bank should level out on release, got {turnPos.BankAngleRad:F4}");
    }

    [Fact]
    public void ThrottleWS_AndShiftSprint_AccelerateDecelerateToMinCruiseGlide_AndBoost()
    {
        var world = new VoxelWorld();
        var eval = new FlatOpenSdfEvaluator();
        RadialFlyingMountState mount = CreateRiddenMount();

        // 1. W accelerates up to DefaultFlightSpeed (24 m/s).
        for (int t = 0; t < 90; t++)
        {
            RadialFlyingMount.Step(
                world, in eval, ref mount,
                moveInput: new Vector2(0.0f, 1.0f),
                aimDirection: Vector3.Zero,
                jumpAscend: false,
                crouchDescend: false,
                requestedMoveSpeed: 4.6f);
        }
        Assert.InRange(mount.ThrottleSpeed, 23.5f, 24.1f);
        Assert.InRange(mount.Velocity.Length(), 23.0f, 24.2f);

        // 2. Shift sprint boost accelerates past 24 m/s up to SprintFlightSpeed (34 m/s).
        for (int t = 0; t < 60; t++)
        {
            RadialFlyingMount.Step(
                world, in eval, ref mount,
                moveInput: new Vector2(0.0f, 1.0f),
                aimDirection: Vector3.Zero,
                jumpAscend: false,
                crouchDescend: false,
                requestedMoveSpeed: 6.2f);
        }
        Assert.True(mount.ThrottleSpeed >= 33.0f, $"Expected sprint throttle >= 33 m/s, got {mount.ThrottleSpeed:F2}");
        Assert.True(mount.Velocity.Length() >= 32.0f, $"Expected sprint speed >= 32 m/s, got {mount.Velocity.Length():F2}");

        // 3. S decelerates smoothly down to MinCruiseGlideSpeed (6.5 m/s) without stalling to 0 or reversing.
        for (int t = 0; t < 150; t++)
        {
            RadialFlyingMount.Step(
                world, in eval, ref mount,
                moveInput: new Vector2(0.0f, -1.0f),
                aimDirection: Vector3.Zero,
                jumpAscend: false,
                crouchDescend: false,
                requestedMoveSpeed: 4.6f);
        }
        Assert.InRange(mount.ThrottleSpeed, RadialFlyingMount.MinCruiseGlideSpeed - 0.05f, RadialFlyingMount.MinCruiseGlideSpeed + 0.05f);
        Assert.InRange(mount.Velocity.Length(), RadialFlyingMount.MinCruiseGlideSpeed - 0.25f, RadialFlyingMount.MinCruiseGlideSpeed + 0.25f);
        Assert.True(Vector3.Dot(mount.Velocity, mount.Forward) > 5.0f, "Mount must keep gliding forward, never reverse.");
    }

    [Fact]
    public void PlaneFlight_SteadyState_ZeroHeapAllocations()
    {
        var loop = HollowEarthSimulationLoop.CreateWithPlanetoidsAndSpawn(
            seed: HollowEarthSeedMirror.CanonicalTestSeed,
            spawnPlanetoidIndex: -1,
            maxEntities: 16);

        Assert.True(loop.TryCastSummonFlyingMountSpell());
        Assert.True(loop.TryMountOrDismount());
        Assert.True(loop.IsRidingFlyingMount);

        // Warmup climb & JIT stabilization.
        for (ulong t = 1; t <= 40; t++)
        {
            var warmup = new HollowEarthPlayerInput(
                moveDirection: Vector2.UnitY,
                jump: true,
                moveSpeed: 6.2f);
            loop.Tick(t, in warmup);
        }

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        long gcBefore = GC.GetAllocatedBytesForCurrentThread();

        for (ulong t = 41; t <= 640; t++)
        {
            float turnX = MathF.Sin(t * 0.05f);
            float throttleY = (t % 120) < 80 ? 1.0f : -1.0f;
            float speed = (t % 90) < 45 ? 6.2f : 4.6f;
            Vector3 up = loop.PlayerBody.Up;
            Vector3 fwd = loop.PlayerBody.Forward;
            float pitchRad = MathF.Sin(t * 0.04f) * 0.65f;
            float yawRad = MathF.Cos(t * 0.07f) * 1.4f;
            Vector3 aim = MakeAim(fwd, up, yawRad, pitchRad);

            var input = new HollowEarthPlayerInput(
                moveDirection: new Vector2(turnX, throttleY),
                aimDirection: aim,
                moveSpeed: speed);
            loop.Tick(t, in input);
        }

        long gcAfter = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0L, gcAfter - gcBefore);
    }
}
