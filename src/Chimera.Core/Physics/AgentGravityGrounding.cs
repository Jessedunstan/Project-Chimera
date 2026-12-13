using System;
using System.Numerics;
using Chimera.Core.Common;
using Chimera.Core.Voxels;

namespace Chimera.Core.Physics;

/// <summary>
/// Discrete 60 Hz gravitational grounding for point-footed agents (creatures, colonist pawns).
/// Agents whose support voxel is removed accelerate downward at g (semi-implicit Euler) until they
/// land on the next solid voxel; agents can never float or drift upward into the sky.
/// Pure Core, zero heap allocation.
/// </summary>
public static class AgentGravityGrounding
{
    /// <summary>Standard gravity (m/s^2).</summary>
    public const float Gravity = 9.81f;

    /// <summary>Maximum automatic step-up height in voxels.</summary>
    public const float StepUpHeight = 1.0f;

    /// <summary>
    /// Advances one micro-tick. <paramref name="feet"/> is the agent's feet position; <paramref name="verticalVelocity"/>
    /// persists between ticks. Returns true if the agent is grounded after the step. While a chunk under the feet is not
    /// resident (<see cref="BodyChunkResidency"/>), the agent waits: no step and no fall, and the result is false.
    /// </summary>
    public static bool Step(IVoxelVolume world, ref Vector3 feet, ref float verticalVelocity)
    {
        ArgumentNullException.ThrowIfNull(world);
        if (BodyChunkResidency.MustWait(world, feet, Vector3.Zero)) return false;
        const float dt = SimulationConstants.FixedMicroDeltaTime;

        int x = (int)MathF.Floor(feet.X);
        int z = (int)MathF.Floor(feet.Z);
        int footCell = (int)MathF.Floor(feet.Y + 1e-3f);

        // Embedded in a solid cell (e.g. walked into a 1-block step or a voxel was placed on it): step up.
        if (world.GetVoxel(x, footCell, z).IsSolid)
        {
            int up = footCell + 1;
            if (up - feet.Y <= StepUpHeight + 1e-3f && !world.GetVoxel(x, up, z).IsSolid)
            {
                feet.Y = up;
                verticalVelocity = 0f;
                return true;
            }
        }

        bool supported = world.GetVoxel(x, footCell - 1, z).IsSolid && feet.Y - footCell <= 1e-3f;
        if (supported)
        {
            feet.Y = footCell;
            verticalVelocity = 0f;
            return true;
        }

        // Airborne: integrate gravity, then sweep downward cell-by-cell so we never tunnel through floors.
        verticalVelocity -= Gravity * dt;
        float targetY = feet.Y + verticalVelocity * dt;
        int startCell = footCell - 1;
        int endCell = (int)MathF.Floor(targetY) - 1;
        for (int y = startCell; y >= endCell; y--)
        {
            if (world.GetVoxel(x, y, z).IsSolid && y + 1 >= targetY)
            {
                feet.Y = y + 1;
                verticalVelocity = 0f;
                return true;
            }
        }

        feet.Y = targetY;
        return false;
    }
}
