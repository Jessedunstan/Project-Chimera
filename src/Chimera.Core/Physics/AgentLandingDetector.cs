using System;

namespace Chimera.Core.Physics;

/// <summary>
/// Tells when an agent stands again at a new height after <see cref="AgentGravityGrounding.Step"/>: a step up,
/// a step down, or the landing after a fall. The height change is measured from the last grounded height
/// (the take-off), not from the previous tick, because the landing tick snaps the feet to the floor and moves
/// only the rest of the last fall step. A path from before the change is then stale.
/// </summary>
public sealed class AgentLandingDetector
{
    private const float HeightTolerance = 0.05f; // m: below this the agent stands at the same height (float noise)

    private float _takeoffY = float.NaN;

    /// <summary>
    /// Call once each tick after the grounding step. <paramref name="previousY"/> is the feet Y before the step.
    /// Returns true on the tick when the agent is grounded again at a height that differs from its take-off height.
    /// </summary>
    public bool StandsAtNewHeight(bool grounded, float previousY, float currentY)
    {
        if (!grounded)
        {
            if (float.IsNaN(_takeoffY)) _takeoffY = previousY;
            return false;
        }

        float startY = float.IsNaN(_takeoffY) ? previousY : _takeoffY;
        _takeoffY = float.NaN;
        return MathF.Abs(currentY - startY) > HeightTolerance;
    }
}
