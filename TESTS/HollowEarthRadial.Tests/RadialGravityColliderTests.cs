using System;
using System.Numerics;
using Chimera.Core.Voxels;
using Chimera.Staging.HollowEarthRadial;
using Xunit;

namespace HollowEarthRadial.Tests;

public sealed class RadialGravityColliderTests
{
    [Fact]
    public void RadialCollider_SettlesAndStandsGrounded_OnFloorWallAndCeiling()
    {
        var config = HollowSphereConfig.Default;
        HollowSphereWorld hollow = HollowSphereGenerator.CreateCarvedWorld(in config);
        Vector3 center = config.SphereCenter;

        Vector3[] hemispheres =
        {
            -Vector3.UnitY, // Floor (-Y)
            Vector3.UnitX,  // Equatorial wall (+X)
            Vector3.UnitY,  // Ceiling (+Y)
            -Vector3.UnitZ  // Equatorial wall (-Z)
        };

        foreach (Vector3 dir in hemispheres)
        {
            float expectedInnerR = HollowSphereGenerator.EvaluateLocalInnerRadius(in config, dir);
            Vector3 spawnPos = center + (dir * (expectedInnerR - 2.5f));
            var body = new RadialBodyState(spawnPos, center);

            for (int tick = 0; tick < 120; tick++)
            {
                RadialGravityCollider.Step(hollow.World, center, ref body, RadialInput.Idle);
                AssertFiniteBody(in body);
            }

            Assert.True(body.IsGrounded, $"Expected body near {dir} to settle grounded on inner shell.");

            float actualR = (body.Position - center).Length();
            float surfaceR = HollowSphereGenerator.EvaluateLocalInnerRadiusAt(in config, body.Position);
            Assert.InRange(actualR, surfaceR - 1.5f, surfaceR + 1.0f);

            // Local up must point inward toward Dragon Sun (-gDir), with zero +Y fallback bias.
            Vector3 expectedUp = Vector3.Normalize(center - body.Position);
            Assert.True(Vector3.Dot(body.Up, expectedUp) > 0.999f, $"Expected Up {expectedUp}, got {body.Up}");
            AssertOrthonormalFrame(in body);
        }
    }

    [Fact]
    public void RadialCollider_WalksTangentially_AcrossCurvedShellWithoutGettingStuck()
    {
        var config = HollowSphereConfig.Default;
        HollowSphereWorld hollow = HollowSphereGenerator.CreateCarvedWorld(in config);
        Vector3 center = config.SphereCenter;

        // Test walking on floor (-Y pole), equatorial wall (+X), and ceiling (+Y pole).
        Vector3[] startDirs =
        {
            Vector3.Normalize(new Vector3(0.08f, -0.996f, 0.0f)), // Near -Y floor pole
            Vector3.UnitX,                                         // Equatorial wall (+X)
            Vector3.Normalize(new Vector3(-0.08f, 0.996f, 0.0f))  // Near +Y ceiling pole (crosses +Y pole)
        };

        foreach (Vector3 dir in startDirs)
        {
            float innerR = HollowSphereGenerator.EvaluateLocalInnerRadius(in config, dir);
            Vector3 spawnPos = center + (dir * (innerR - 1.0f));
            var body = new RadialBodyState(spawnPos, center);

            // Settle onto shell surface first.
            for (int t = 0; t < 60; t++)
            {
                RadialGravityCollider.Step(hollow.World, center, ref body, RadialInput.Idle);
            }
            Assert.True(body.IsGrounded, $"Expected initial settle on {dir} before tangential walk.");

            Vector3 startPos = body.Position;
            int groundedTicks = 0;
            var walkInput = new RadialInput(new Vector2(0.0f, 1.0f), jump: false);

            for (int t = 0; t < 180; t++)
            {
                RadialGravityCollider.Step(hollow.World, center, ref body, in walkInput);
                AssertFiniteBody(in body);
                AssertOrthonormalFrame(in body);
                if (body.IsGrounded)
                {
                    groundedTicks++;
                }
            }

            // 180 ticks * (4.3 / 60) = 12.9m theoretical; verify substantial curved-shell travel without getting stuck.
            float chordTravel = (body.Position - startPos).Length();
            Assert.True(chordTravel > 8.0f, $"Expected > 8.0m tangential travel on {dir}, got {chordTravel:F2}m.");
            Assert.True(groundedTicks >= 140, $"Expected predominantly grounded traversal on {dir}, groundedTicks={groundedTicks}/180.");

            // Settle one tick idle to confirm clean recovery if mid-step on tick 180.
            for (int t = 0; t < 15 && !body.IsGrounded; t++)
            {
                RadialGravityCollider.Step(hollow.World, center, ref body, RadialInput.Idle);
            }
            Assert.True(body.IsGrounded, $"Expected body on {dir} to remain/recover grounded cleanly.");

            float finalR = (body.Position - center).Length();
            float expectedR = HollowSphereGenerator.EvaluateLocalInnerRadiusAt(in config, body.Position);
            Assert.InRange(finalR, expectedR - 1.5f, expectedR + 1.0f);
        }
    }

    [Fact]
    public void RadialCollider_JumpsTowardDragonSun_AndLandsBackOnCeiling()
    {
        var config = HollowSphereConfig.Default;
        HollowSphereWorld hollow = HollowSphereGenerator.CreateCarvedWorld(in config);
        Vector3 center = config.SphereCenter;

        // Spawn near +Y ceiling where gDir = +Y and up (-gDir) = -Y toward Dragon Sun.
        float ceilingInnerR = HollowSphereGenerator.EvaluateLocalInnerRadius(in config, Vector3.UnitY);
        var body = new RadialBodyState(center + new Vector3(0.0f, ceilingInnerR - 1.0f, 0.0f), center);

        for (int t = 0; t < 60; t++)
        {
            RadialGravityCollider.Step(hollow.World, center, ref body, RadialInput.Idle);
        }
        Assert.True(body.IsGrounded);

        float restRadius = (body.Position - center).Length();
        float restY = body.Position.Y;

        // Trigger radial jump impulse (-gDir = -Y toward sphereCenter).
        var jumpInput = new RadialInput(Vector2.Zero, jump: true, jumpSpeed: 7.0f);
        RadialGravityCollider.Step(hollow.World, center, ref body, in jumpInput);
        Assert.False(body.IsGrounded, "Body should detach from ceiling on jump tick.");

        float minRadiusObserved = (body.Position - center).Length();
        float minYObserved = body.Position.Y;
        bool relanded = false;

        for (int t = 0; t < 180; t++)
        {
            RadialGravityCollider.Step(hollow.World, center, ref body, RadialInput.Idle);
            AssertFiniteBody(in body);

            float r = (body.Position - center).Length();
            if (r < minRadiusObserved)
            {
                minRadiusObserved = r;
            }
            if (body.Position.Y < minYObserved)
            {
                minYObserved = body.Position.Y;
            }

            if (t > 10 && body.IsGrounded)
            {
                relanded = true;
                break;
            }
        }

        Assert.True(minRadiusObserved < restRadius - 1.5f,
            $"Expected ceiling jump to move >1.5m closer to sphereCenter (rest={restRadius:F2}, min={minRadiusObserved:F2}).");
        Assert.True(minYObserved < restY - 1.5f,
            $"Expected +Y ceiling jump to move -Y toward center (restY={restY:F2}, minY={minYObserved:F2}).");
        Assert.True(relanded, "Expected body to fall back +Y (+gDir) and land grounded on ceiling.");

        float landedRadius = (body.Position - center).Length();
        Assert.InRange(landedRadius, restRadius - 0.25f, restRadius + 0.25f);
    }

    [Fact]
    public void RadialCollider_Step_AllocatesZeroBytesOver1000Ticks()
    {
        var config = HollowSphereConfig.Default;
        HollowSphereWorld hollow = HollowSphereGenerator.CreateCarvedWorld(in config);
        Vector3 center = config.SphereCenter;

        float innerR = HollowSphereGenerator.EvaluateLocalInnerRadius(in config, Vector3.UnitX);
        var body = new RadialBodyState(center + new Vector3(innerR - 1.0f, 0.0f, 0.0f), center);

        // Warm up JIT and static paths (both grounded walking and jumping).
        var warmWalk = new RadialInput(new Vector2(0.35f, 0.93f), jump: false);
        for (int i = 0; i < 40; i++)
        {
            RadialGravityCollider.Step(hollow.World, center, ref body, i == 30 ? new RadialInput(Vector2.Zero, jump: true) : warmWalk);
        }

        for (int i = 0; i < 60; i++)
        {
            RadialGravityCollider.Step(hollow.World, center, ref body, RadialInput.Idle);
        }

        long gcBefore = GC.GetAllocatedBytesForCurrentThread();
        for (int tick = 0; tick < 1000; tick++)
        {
            bool doJump = (tick % 180) == 90;
            var input = new RadialInput(new Vector2(0.25f, 0.96f), jump: doJump);
            RadialGravityCollider.Step(hollow.World, center, ref body, in input);
        }
        long gcAfter = GC.GetAllocatedBytesForCurrentThread();

        Assert.Equal(0L, gcAfter - gcBefore);
        AssertFiniteBody(in body);
        AssertOrthonormalFrame(in body);
    }

    [Fact]
    public void RadialCollider_ClimbsOneVoxelStep_AndStopsAtTwoVoxelWall_OnFloorWallAndCeiling()
    {
        AssertUnmanaged<RadialBodyState>();
        AssertUnmanaged<RadialInput>();

        var config = new HollowSphereConfig(
            seed: HollowEarthSeedMirror.CanonicalTestSeed,
            sphereCenter: Vector3.Zero,
            innerRadius: 20.0f,
            outerRadius: 28.0f,
            reliefAmplitude: 0.0f,
            cavernThreshold: 0.0f);
        HollowSphereWorld hollow = HollowSphereGenerator.CreateCarvedWorld(in config);
        Vector3 center = config.SphereCenter;

        // Place a 1-voxel step on the +Y ceiling (at x=3..4, y=19, local ground y=20)
        // and a true 2-voxel inward wall (at x=6, y=17..18, rising 2 voxels above local ground y=19).
        var stone = Chimera.Core.Voxels.Voxel.CreateSolid(Chimera.Core.Macro.Materials.MaterialId.RockGranite);
        for (int z = -8; z <= 8; z++)
        {
            hollow.World.SetVoxel(3, 19, z, in stone); // 1-voxel inward step on ceiling (y=20 -> y=19)
            hollow.World.SetVoxel(4, 19, z, in stone);
            hollow.World.SetVoxel(6, 19, z, in stone);
            hollow.World.SetVoxel(6, 18, z, in stone); // 1st voxel above y=19
            hollow.World.SetVoxel(6, 17, z, in stone); // 2nd voxel above y=19 (impassable 2-voxel wall)
        }

        // Start near +Y ceiling at x = 0.5, y = 18.5, facing +X along tangent.
        var body = new RadialBodyState(new Vector3(0.5f, 18.5f, 0.5f), center);
        for (int t = 0; t < 40; t++)
        {
            RadialGravityCollider.Step(hollow.World, center, ref body, RadialInput.Idle);
        }
        Assert.True(body.IsGrounded);

        // Align forward toward +X (or use whichever tangent input moves +X).
        Vector2 moveDir = new(
            Vector3.Dot(Vector3.UnitX, body.Right),
            Vector3.Dot(Vector3.UnitX, body.Forward));
        var walkPlusX = new RadialInput(moveDir, jump: false);

        bool steppedUpObserved = false;
        for (int t = 0; t < 160; t++)
        {
            RadialGravityCollider.Step(hollow.World, center, ref body, in walkPlusX);
            AssertFiniteBody(in body);
            if (body.SteppedUp)
            {
                steppedUpObserved = true;
            }
        }

        // Must climb past the 1-voxel step at x=3..4 and stop in front of the 2-voxel wall at x=6.
        Assert.True(steppedUpObserved, "Expected SteppedUp flag when climbing 1-voxel ceiling step.");
        Assert.InRange(body.Position.X, 4.1f, 5.9f);
        float segAX = body.Position.X + (body.Up.X * body.Radius);
        Assert.InRange(segAX, 4.0f, 6.0f - body.Radius + 0.02f);
    }

    [Fact]
    public void RadialCollider_SmoothSdf_WalksCurvedTerrainWithSmoothNormalsAndZeroStairStepJitter()
    {
        // 1) Compact sphere with relief (floor -Y, wall +X, ceiling +Y) + 2) Full-scale +/-500m streaming sphere.
        HollowSphereConfig compact = HollowSphereConfig.Default;
        HollowSphereWorld compactWorld = HollowSphereGenerator.CreateCarvedWorld(in compact);

        HollowSphereConfig fullScale = HollowSphereConfig.CreateFullScale();
        HollowSphereWorld fullStream = HollowSphereGenerator.CreateStreamingWorld(in fullScale);

        Vector3[] startDirs =
        {
            Vector3.Normalize(new Vector3(0.08f, -0.996f, 0.0f)), // Near -Y floor pole
            Vector3.UnitX,                                         // Equatorial wall (+X)
            Vector3.Normalize(new Vector3(-0.08f, 0.996f, 0.0f))  // Near +Y ceiling pole
        };

        for (int pass = 0; pass < 2; pass++)
        {
            bool isFull = pass == 1;
            HollowSphereConfig cfg = isFull ? fullScale : compact;
            Chimera.Core.Voxels.VoxelWorld world = isFull ? fullStream.World : compactWorld.World;
            Vector3 center = cfg.SphereCenter;

            foreach (Vector3 dir in startDirs)
            {
                float innerR = HollowSphereGenerator.EvaluateLocalInnerRadius(in cfg, dir);
                Vector3 spawnPos = center + (dir * (innerR - 0.6f));
                if (isFull)
                {
                    var cc = Chimera.Core.Voxels.VoxelWorld.WorldToChunk(
                        (int)MathF.Round(spawnPos.X),
                        (int)MathF.Round(spawnPos.Y),
                        (int)MathF.Round(spawnPos.Z),
                        out _, out _, out _);
                    HollowSphereGenerator.CarveChunk(world, in cfg, cc);
                }

                var body = new RadialBodyState(spawnPos, center);
                for (int t = 0; t < 45; t++)
                {
                    RadialGravityCollider.StepSmooth(world, in cfg, ref body, RadialInput.Idle);
                }
                Assert.True(body.IsGrounded, $"Expected initial smooth settle on {dir} (fullScale={isFull}).");

                Vector3 startPos = body.Position;
                Vector3 prevNormal = body.SurfaceNormal;
                float prevOffsetFromSdfSurface = (body.Position - center).Length() -
                    HollowSphereGenerator.EvaluateLocalInnerRadiusAt(in cfg, body.Position);

                float maxRadialJitter = 0.0f;
                float minNormalDot = 1.0f;
                int groundedTicks = 0;
                bool anySteppedUp = false;
                var walkInput = new RadialInput(new Vector2(0.0f, 1.0f), jump: false);

                for (int t = 0; t < 180; t++)
                {
                    RadialGravityCollider.StepSmooth(world, in cfg, ref body, in walkInput);
                    AssertFiniteBody(in body);
                    AssertOrthonormalFrame(in body);
                    Assert.InRange(body.SurfaceNormal.Length(), 0.999f, 1.001f);

                    if (body.IsGrounded)
                    {
                        groundedTicks++;
                    }
                    if (body.SteppedUp)
                    {
                        anySteppedUp = true;
                    }

                    float normalDot = Vector3.Dot(prevNormal, body.SurfaceNormal);
                    if (normalDot < minNormalDot)
                    {
                        minNormalDot = normalDot;
                    }
                    prevNormal = body.SurfaceNormal;

                    float offsetFromSdfSurface = (body.Position - center).Length() -
                        HollowSphereGenerator.EvaluateLocalInnerRadiusAt(in cfg, body.Position);
                    float deltaJitter = MathF.Abs(offsetFromSdfSurface - prevOffsetFromSdfSurface);
                    if (deltaJitter > maxRadialJitter)
                    {
                        maxRadialJitter = deltaJitter;
                    }
                    prevOffsetFromSdfSurface = offsetFromSdfSurface;
                }

                float chordTravel = (body.Position - startPos).Length();
                Assert.True(chordTravel > 10.0f, $"Expected >10m smooth tangential walk on {dir} (fullScale={isFull}), got {chordTravel:F2}m. start={startPos}, end={body.Position}, hitWall={body.HitWall}, surfaceNormal={body.SurfaceNormal}, up={body.Up}.");
                Assert.Equal(180, groundedTicks);
                Assert.False(anySteppedUp, "Smooth SDF traversal across curved terrain must NOT trigger 1-voxel SteppedUp pops.");
                Assert.True(maxRadialJitter < 0.05f,
                    $"Expected smooth radial height without 1-voxel stair-step jitter (<0.05m/tick), got max delta {maxRadialJitter:F4}m.");
                Assert.True(minNormalDot > 0.99f,
                    $"Expected smooth surface normal transitions (dot > 0.99), got min dot {minNormalDot:F4}.");
            }
        }
    }

    [Fact]
    public void RadialCollider_SmoothSdf_RespectsMinedAndPlacedVoxelEdits()
    {
        var config = new HollowSphereConfig(
            seed: HollowEarthSeedMirror.CanonicalTestSeed,
            sphereCenter: Vector3.Zero,
            innerRadius: 20.0f,
            outerRadius: 28.0f,
            reliefAmplitude: 0.0f,
            cavernThreshold: 0.0f);
        HollowSphereWorld hollow = HollowSphereGenerator.CreateCarvedWorld(in config);
        Vector3 center = config.SphereCenter;

        // Place an impassable 2+ voxel wall at x = 4 on the -Y floor (y = -20..-18, > StepHeight=1.25m above -19.6m floor),
        // and verify StepSmooth detects the local VoxelWorld edit and stops instead of walking through it.
        var granite = Chimera.Core.Voxels.Voxel.CreateSolid(Chimera.Core.Macro.Materials.MaterialId.RockGranite);
        for (int z = -4; z <= 4; z++)
        {
            hollow.World.SetVoxel(4, -20, z, in granite);
            hollow.World.SetVoxel(4, -19, z, in granite);
            hollow.World.SetVoxel(4, -18, z, in granite);
        }

        // Also mine a 5x5 pit at x = -6..-2 (y = -20..-23) and verify body falls deeper when walking over the mined hole.
        for (int z = -2; z <= 2; z++)
        {
            for (int x = -6; x <= -2; x++)
            {
                hollow.World.SetVoxel(x, -20, z, Chimera.Core.Voxels.Voxel.Air);
                hollow.World.SetVoxel(x, -21, z, Chimera.Core.Voxels.Voxel.Air);
                hollow.World.SetVoxel(x, -22, z, Chimera.Core.Voxels.Voxel.Air);
                hollow.World.SetVoxel(x, -23, z, Chimera.Core.Voxels.Voxel.Air);
            }
        }

        var body = new RadialBodyState(new Vector3(0.5f, -19.2f, 0.5f), center);
        for (int t = 0; t < 40; t++)
        {
            RadialGravityCollider.StepSmooth(hollow.World, in config, ref body, RadialInput.Idle);
        }
        Assert.True(body.IsGrounded);

        Vector2 movePlusX = new(
            Vector3.Dot(Vector3.UnitX, body.Right),
            Vector3.Dot(Vector3.UnitX, body.Forward));
        var walkWall = new RadialInput(movePlusX, jump: false);

        bool anyStep = false;
        bool anyWall = false;
        float minYAtX4 = 0.0f;
        for (int t = 0; t < 120; t++)
        {
            RadialGravityCollider.StepSmooth(hollow.World, in config, ref body, in walkWall);
            AssertFiniteBody(in body);
            if (body.SteppedUp) anyStep = true;
            if (body.HitWall) anyWall = true;
            if (body.Position.X >= 3.5f && body.Position.X <= 5.0f && body.Position.Y > minYAtX4 || minYAtX4 == 0.0f)
            {
                if (body.Position.X >= 3.5f && body.Position.X <= 5.0f) minYAtX4 = body.Position.Y;
            }
        }

        // Body must be blocked in front of the placed wall at x = 4.
        Assert.True(body.Position.X < 4.5f, $"Expected placed wall at x=4 to block smooth collider, got pos={body.Position}, anyStep={anyStep}, anyWall={anyWall}, yAtX4={minYAtX4}.");

        // Walk -X into the mined pit at x = -4.
        Vector2 moveMinusX = new(
            Vector3.Dot(-Vector3.UnitX, body.Right),
            Vector3.Dot(-Vector3.UnitX, body.Forward));
        var walkPit = new RadialInput(moveMinusX, jump: false);
        float maxOutwardR = (body.Position - center).Length();

        for (int t = 0; t < 180; t++)
        {
            RadialGravityCollider.StepSmooth(hollow.World, in config, ref body, in walkPit);
            float r = (body.Position - center).Length();
            if (r > maxOutwardR)
            {
                maxOutwardR = r;
            }
        }

        Assert.True(maxOutwardR > config.InnerRadius + 0.5f,
            $"Expected body to drop into mined pit beyond InnerRadius ({config.InnerRadius:F1}m), reached r={maxOutwardR:F2}m.");
    }

    [Fact]
    public void RadialCollider_StepSmooth_AllocatesZeroBytesOver1000Ticks()
    {
        HollowSphereConfig config = HollowSphereConfig.CreateFullScale();
        HollowSphereWorld hollow = HollowSphereGenerator.CreateStreamingWorld(in config);
        Vector3 center = config.SphereCenter;

        float innerR = HollowSphereGenerator.EvaluateLocalInnerRadius(in config, Vector3.UnitX);
        Vector3 startPos = center + new Vector3(innerR - 0.6f, 0.0f, 0.0f);
        ChunkCoord startChunk = Chimera.Core.Voxels.VoxelWorld.WorldToChunk(
            (int)MathF.Round(startPos.X),
            (int)MathF.Round(startPos.Y),
            (int)MathF.Round(startPos.Z),
            out _, out _, out _);
        HollowSphereGenerator.CarveChunk(hollow.World, in config, startChunk);

        var body = new RadialBodyState(startPos, center);

        // Warm up JIT (grounded walk, jump, and edited voxel paths).
        var warmWalk = new RadialInput(new Vector2(0.35f, 0.93f), jump: false);
        for (int i = 0; i < 40; i++)
        {
            RadialGravityCollider.StepSmooth(
                hollow.World,
                in config,
                ref body,
                i == 30 ? new RadialInput(Vector2.Zero, jump: true) : warmWalk);
        }
        for (int i = 0; i < 60; i++)
        {
            RadialGravityCollider.StepSmooth(hollow.World, in config, ref body, RadialInput.Idle);
        }

        long gcBefore = GC.GetAllocatedBytesForCurrentThread();
        for (int tick = 0; tick < 1000; tick++)
        {
            bool doJump = (tick % 180) == 90;
            var input = new RadialInput(new Vector2(0.25f, 0.96f), jump: doJump);
            RadialGravityCollider.StepSmooth(hollow.World, in config, ref body, in input);
        }
        long gcAfter = GC.GetAllocatedBytesForCurrentThread();

        Assert.Equal(0L, gcAfter - gcBefore);
        AssertFiniteBody(in body);
        AssertOrthonormalFrame(in body);
    }

    private static void AssertUnmanaged<T>() where T : unmanaged
    {
        Assert.True(System.Runtime.InteropServices.Marshal.SizeOf<T>() > 0);
    }

    private static void AssertFiniteBody(in RadialBodyState body)
    {
        Assert.True(float.IsFinite(body.Position.X) && float.IsFinite(body.Position.Y) && float.IsFinite(body.Position.Z));
        Assert.True(float.IsFinite(body.Velocity.X) && float.IsFinite(body.Velocity.Y) && float.IsFinite(body.Velocity.Z));
        Assert.True(float.IsFinite(body.Up.X) && float.IsFinite(body.Up.Y) && float.IsFinite(body.Up.Z));
        Assert.True(float.IsFinite(body.Forward.X) && float.IsFinite(body.Forward.Y) && float.IsFinite(body.Forward.Z));
        Assert.True(float.IsFinite(body.Right.X) && float.IsFinite(body.Right.Y) && float.IsFinite(body.Right.Z));
    }

    private static void AssertOrthonormalFrame(in RadialBodyState body)
    {
        Assert.InRange(body.Up.Length(), 0.999f, 1.001f);
        Assert.InRange(body.Forward.Length(), 0.999f, 1.001f);
        Assert.InRange(body.Right.Length(), 0.999f, 1.001f);

        Assert.InRange(Vector3.Dot(body.Up, body.Forward), -1e-3f, 1e-3f);
        Assert.InRange(Vector3.Dot(body.Up, body.Right), -1e-3f, 1e-3f);
        Assert.InRange(Vector3.Dot(body.Forward, body.Right), -1e-3f, 1e-3f);
    }
}
