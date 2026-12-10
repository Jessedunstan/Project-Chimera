using System;
using System.Numerics;
using Chimera.Core.Macro.Geology;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Physics;
using Chimera.Core.Voxels;
using Xunit;
using Xunit.Abstractions;

namespace Chimera.Tests.Physics;

/// <summary>
/// On intact natural terrain a body walks on the smooth stratigraphy surface. That surface can be up to one voxel
/// above the top of the real voxels (the dual-contour mesh shows it there), so a body may rest above a voxel top.
/// </summary>
public sealed class SmoothSurfaceHeroSlopeTests
{
    private readonly ITestOutputHelper _output;

    public SmoothSurfaceHeroSlopeTests(ITestOutputHelper output) => _output = output;

    [Fact]
    public void HeroSizedBody_StillWalksSmoothly_OverAnIntactNaturalSlope()
    {
        // Intact natural terrain of the test seed: solid from the stratigraphy surface down, as world generation makes it.
        var strat = new GeologicalStratigraphyGenerator(0x03249654F4F44954UL);
        var world = new VoxelWorld();
        for (int z = -8; z <= 72; z++)
        {
            for (int x = -8; x <= 72; x++)
            {
                int surfY = strat.GetSurfaceElevation(x, z);
                for (int y = Math.Max(0, surfY - 3); y <= surfY; y++)
                    world.SetVoxel(x, y, z, new Voxel(y == surfY ? MaterialId.SoilLoam : MaterialId.RockGranite, 255));
            }
        }

        float startX = 2.5f, startZ = 2.5f;
        var body = new KinematicBodyState(new Vector3(startX, strat.GetContinuousSurfaceElevation(startX, startZ) + 0.001f, startZ), new Vector3(0.3f, 0.9f, 0.3f));
        body.Flags = KinematicCollisionFlags.Grounded;
        var walk = new KinematicInput(new Vector2(1.0f, 0.6f), jump: false);
        float maxStepDy = 0f, prevY = body.Position.Y;
        for (int t = 0; t < 600; t++)
        {
            AabbVoxelCollider.Step(world, ref body, in walk, strat);
            maxStepDy = MathF.Max(maxStepDy, MathF.Abs(body.Position.Y - prevY));
            prevY = body.Position.Y;
        }
        _output.WriteLine($"Walked to ({body.Position.X:F1}, {body.Position.Y:F2}, {body.Position.Z:F1}); largest feet change in one tick {maxStepDy:F3} m.");

        Assert.True(body.Position.X > startX + 20f, "The Hero-sized body must walk forward across the slope.");
        Assert.True(maxStepDy < 0.25f, $"The feet height must change smoothly (largest change in one tick {maxStepDy:F3} m).");
    }

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    public void Body_FallsIntoAPitDugUnderTheSmoothSurface(int depth)
    {
        // Intact natural terrain of the test seed, then a 3 x 3 pit dug 'depth' voxels deep from the top voxel.
        var strat = new GeologicalStratigraphyGenerator(0x03249654F4F44954UL);
        var world = new VoxelWorld();
        for (int z = -4; z <= 12; z++)
            for (int x = -4; x <= 12; x++)
            {
                int surfY = strat.GetSurfaceElevation(x, z);
                for (int y = Math.Max(0, surfY - 6); y <= surfY; y++)
                    world.SetVoxel(x, y, z, new Voxel(MaterialId.RockGranite, 255));
            }
        const int px = 4, pz = 4;
        int top = strat.GetSurfaceElevation(px, pz);
        int pitFloorTop = top + 1 - depth; // the new top of the real voxels under the pit
        for (int z = pz - 1; z <= pz + 1; z++)
            for (int x = px - 1; x <= px + 1; x++)
                for (int y = pitFloorTop; y <= top + 3; y++)
                    world.SetVoxel(x, y, z, Voxel.Air);

        float surface = strat.GetContinuousSurfaceElevation(px + 0.5f, pz + 0.5f) + 0.001f;
        var body = new KinematicBodyState(new Vector3(px + 0.5f, surface, pz + 0.5f), new Vector3(0.35f, 0.30f, 0.35f));
        body.Flags = KinematicCollisionFlags.Grounded;
        var still = new KinematicInput(Vector2.Zero, jump: false);
        for (int t = 0; t < 180; t++) AabbVoxelCollider.Step(world, ref body, in still, strat);

        _output.WriteLine($"depth {depth}: smooth surface {surface:F2}, pit floor top {pitFloorTop}, feet {body.Position.Y:F2}");
        Assert.True(body.Position.Y <= pitFloorTop + 0.01f, $"The body must fall onto the pit floor at {pitFloorTop}; its feet are at {body.Position.Y:F2} (smooth surface {surface:F2}).");
    }
}
