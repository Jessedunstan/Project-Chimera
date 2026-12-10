using System;
using System.Numerics;
using Chimera.Core.Macro.Geology;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Physics;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests.Physics;

/// <summary>
/// A body must stand on real voxels. The smooth stratigraphy surface can be up to one voxel above the real ground
/// (a column that was dug or carved lower than the noise). The body must not rest on that surface in the air.
/// </summary>
public sealed class BodyRestsOnRealVoxelsTests
{
    [Fact]
    public void Body_FallsOntoTheRealVoxels_WhenTheSmoothSurfaceIsAboveThem()
    {
        var strat = new GeologicalStratigraphyGenerator(0x03249654F4F44954UL);

        // Find a column where the smooth surface is more than half a voxel above the top of its floor voxel.
        int cx = 0, cz = 0;
        float surface = 0f;
        bool found = false;
        for (int z = 0; z < 64 && !found; z++)
        {
            for (int x = 0; x < 64 && !found; x++)
            {
                float c = strat.GetContinuousSurfaceElevation(x + 0.5f, z + 0.5f);
                if (c - MathF.Floor(c) > 0.6f && c - MathF.Floor(c) < 0.95f)
                {
                    cx = x; cz = z; surface = c; found = true;
                }
            }
        }
        Assert.True(found, "The test seed must have a column with a fractional surface above 0.6.");

        // Real ground: solid up to (floor(surface) - 1), so the top of the real voxels is floor(surface).
        int top = (int)MathF.Floor(surface);
        var world = new VoxelWorld();
        for (int z = cz - 2; z <= cz + 2; z++)
            for (int x = cx - 2; x <= cx + 2; x++)
                for (int y = top - 4; y < top; y++)
                    world.SetVoxel(x, y, z, new Voxel(MaterialId.SoilSilt));

        var body = new KinematicBodyState(new Vector3(cx + 0.5f, surface, cz + 0.5f), new Vector3(0.35f, 0.30f, 0.35f));
        body.Flags = KinematicCollisionFlags.Grounded;
        var still = new KinematicInput(Vector2.Zero, jump: false, moveSpeed: 0f, gravity: KinematicInput.DefaultGravity);
        for (int t = 0; t < 120; t++)
        {
            AabbVoxelCollider.Step(world, ref body, in still, strat, bodyDryMassKg: 22f);
        }

        Assert.True(body.Position.Y <= top + 0.5f && body.Position.Y >= top - 0.01f,
            $"The body must rest on the real voxel top at {top}, not on the smooth surface at {surface:F2} (feet at {body.Position.Y:F2}).");
        Assert.True(body.IsGrounded, "The body must be grounded on the real voxels.");
    }
}
