using System;
using System.Numerics;
using Chimera.Core.Voxels;

namespace Chimera.Staging.RainWorldEcology.Perception;

/// <summary>
/// 3D Voxel Sensory Perception Engine.
/// Simulates visual cones with 3D line-of-sight occlusion and acoustic vibration sensing with solid voxel damping.
/// Zero steady-state heap allocations.
/// </summary>
public static class VoxelSensoryPerceptionEngine
{
    private const float Epsilon = 1e-5f;

    /// <summary>
    /// Evaluates whether an observer can see a target position through 3D voxel terrain.
    /// Evaluates Euclidean distance, field-of-view angle threshold, and 3D DDA voxel occlusion.
    /// </summary>
    public static bool CanSeeTarget(
        IVoxelVolume volume,
        Vector3 eyePosition,
        Vector3 eyeForward,
        Vector3 targetPosition,
        float visionConeAngleDegrees = 110.0f,
        float maxVisionDistance = 25.0f)
    {
        ArgumentNullException.ThrowIfNull(volume);

        Vector3 toTarget = targetPosition - eyePosition;
        float distSq = toTarget.LengthSquared();
        if (distSq > maxVisionDistance * maxVisionDistance || distSq < Epsilon)
        {
            return distSq < Epsilon; // If co-located, immediately visible
        }

        float distance = MathF.Sqrt(distSq);
        Vector3 direction = toTarget / distance;

        // Vision cone angle check
        float halfAngleRad = (visionConeAngleDegrees * 0.5f) * (MathF.PI / 180.0f);
        float minDot = MathF.Cos(halfAngleRad);

        Vector3 forwardNorm = Vector3.Normalize(eyeForward);
        if (float.IsNaN(forwardNorm.X)) forwardNorm = Vector3.UnitZ;

        float dot = Vector3.Dot(forwardNorm, direction);
        if (dot < minDot)
        {
            return false; // Outside field of view
        }

        // 3D DDA Line of sight check
        if (VoxelRaycast.Cast(volume, eyePosition, direction, distance, out var hit))
        {
            // If the ray hits a solid voxel BEFORE reaching the target, sight is occluded
            if (hit.HasHit && hit.Distance < (distance - 0.4f))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Evaluates whether an observer can hear a sound or tremor produced at <paramref name="soundOrigin"/>.
    /// Sound intensity decays with distance and is damped by solid voxel walls.
    /// </summary>
    public static bool CanHearSound(
        IVoxelVolume volume,
        Vector3 earPosition,
        Vector3 soundOrigin,
        float soundLoudness = 1.0f,
        float hearingThreshold = 0.05f,
        float dampingPerVoxel = 0.35f)
    {
        ArgumentNullException.ThrowIfNull(volume);

        Vector3 diff = soundOrigin - earPosition;
        float distance = diff.Length();
        if (distance < 0.1f) return true;

        // Inverse square distance falloff
        float distanceAttenuation = 1.0f / (1.0f + (distance * 0.5f));
        float intensity = soundLoudness * distanceAttenuation;

        // Approximate voxel acoustic damping using stepped samples
        Vector3 dir = diff / distance;
        int sampleSteps = Math.Min(16, (int)MathF.Ceiling(distance));
        float stepSize = distance / sampleSteps;

        int solidVoxelsPenetrated = 0;
        for (int i = 1; i < sampleSteps; i++)
        {
            Vector3 samplePoint = earPosition + (dir * (i * stepSize));
            int bx = (int)MathF.Floor(samplePoint.X);
            int by = (int)MathF.Floor(samplePoint.Y);
            int bz = (int)MathF.Floor(samplePoint.Z);

            if (volume.GetVoxel(bx, by, bz).IsSolid)
            {
                solidVoxelsPenetrated++;
            }
        }

        // Apply exponential acoustic damping per solid voxel penetrated
        if (solidVoxelsPenetrated > 0)
        {
            intensity *= MathF.Pow(1.0f - Math.Clamp(dampingPerVoxel, 0.05f, 0.9f), solidVoxelsPenetrated);
        }

        return intensity >= hearingThreshold;
    }
}
