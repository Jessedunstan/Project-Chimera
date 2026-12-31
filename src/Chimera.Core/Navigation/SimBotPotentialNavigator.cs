using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Chimera.Core.Voxels;

namespace Chimera.Core.Navigation;

/// <summary>
/// Unmanaged configuration for Continuous Potential Field Navigation (Phase 11 SimBot Standard).
/// Movement emerges continuously from F_total = F_att + F_rep + F_hazard + F_circ.
/// Zero Godot references, zero discrete backtracking state machines, 0-byte steady-state GC allocation.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct SimBotPotentialNavigator
{
    public Vector3 GoalPosition;
    public float AttractiveGain;            // Default: 1.0f
    public float RepulsiveGain;             // Default: 2.5f
    public float ObstacleInfluenceDistance; // Default: 1.5f
    public float HazardGain;                // Default: 4.0f (fluid inundation & high-strain ceilings)
    public float CurlGain;                  // Default: 0.8f (tangential glide around concave dead-ends)
    public float SwitchDistanceMeters;      // Default: 2.0f (conic-parabolic switch threshold)

    public static SimBotPotentialNavigator CreateDefault(Vector3 goal) => new()
    {
        GoalPosition = goal,
        AttractiveGain = 1.0f,
        RepulsiveGain = 2.5f,
        ObstacleInfluenceDistance = 1.5f,
        HazardGain = 4.0f,
        CurlGain = 0.8f,
        SwitchDistanceMeters = 2.0f
    };

    /// <summary>
    /// Computes the continuous steering force F_total = F_att + F_rep + F_hazard + F_circ
    /// directly against raw voxel density, fluid volume, and structural strain tensors.
    /// Evaluates with strictly 0-byte GC allocations.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector3 ComputeSteeringForce(
        in SimBotPotentialNavigator config,
        in Vector3 botPosition,
        IVoxelVolume world)
        => ComputeSteeringForce(in config, in botPosition, world, curlSign: 1.0f);

    /// <summary>
    /// Computes the continuous steering force F_total = F_att + F_rep + F_hazard + F_circ
    /// with an explicit tangential circulation sign (<paramref name="curlSign"/>) to break saddle traps.
    /// Evaluates with strictly 0-byte GC allocations.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector3 ComputeSteeringForce(
        in SimBotPotentialNavigator config,
        in Vector3 botPosition,
        IVoxelVolume world,
        float curlSign)
    {
        // 1. Conic-Parabolic Attractive Goal Potential (-grad Phi_att)
        Vector3 delta = config.GoalPosition - botPosition;
        float dist = delta.Length();
        Vector3 fAtt = Vector3.Zero;
        if (dist > 0.001f)
        {
            float dSwitch = MathF.Max(0.25f, config.SwitchDistanceMeters);
            float mag = dist > dSwitch ? dSwitch : dist;
            fAtt = (delta / dist) * (mag * config.AttractiveGain);
        }

        // 2. Repulsive Solid Obstacle Potential & 3. Fluid/Strain Hazard Gradients
        Vector3 fRep = Vector3.Zero;
        Vector3 fHazard = Vector3.Zero;

        float influence = MathF.Max(0.5f, config.ObstacleInfluenceDistance);
        float invInfluence = 1.0f / influence;

        int minX = (int)MathF.Floor(botPosition.X - influence);
        int maxX = (int)MathF.Ceiling(botPosition.X + influence);
        int minY = (int)MathF.Floor(botPosition.Y - influence);
        int maxY = (int)MathF.Ceiling(botPosition.Y + influence);
        int minZ = (int)MathF.Floor(botPosition.Z - influence);
        int maxZ = (int)MathF.Ceiling(botPosition.Z + influence);

        for (int y = minY; y <= maxY; y++)
        {
            for (int z = minZ; z <= maxZ; z++)
            {
                for (int x = minX; x <= maxX; x++)
                {
                    Voxel voxel = world.GetVoxel(x, y, z);
                    if (voxel.IsAir) continue;

                    Vector3 voxelCenter = new(x + 0.5f, y + 0.5f, z + 0.5f);
                    Vector3 away = botPosition - voxelCenter;
                    float dSq = away.LengthSquared();
                    if (dSq >= influence * influence || dSq < 1e-6f) continue;

                    float d = MathF.Sqrt(dSq);
                    Vector3 dir = away / d;

                    if (voxel.IsSolid)
                    {
                        float factor = (1.0f / d - invInfluence) / dSq;
                        fRep += dir * (factor * config.RepulsiveGain);

                        // Cantilever/ceiling shear stress avoidance (high strain overhead pushes bot outward)
                        float strain = voxel.Sliders.StrainNormalized;
                        if (strain > 0.45f && voxelCenter.Y > botPosition.Y)
                        {
                            Vector3 horizEscape = new(dir.X, 0f, dir.Z);
                            float hLen = horizEscape.Length();
                            if (hLen > 1e-4f)
                            {
                                fHazard += (horizEscape / hLen) * (strain * config.HazardGain);
                            }
                        }
                    }
                    else if (voxel.IsFluid)
                    {
                        // Hydrostatic flood / magma hazard gradient pushes bot upward and away
                        float fluidNorm = voxel.FluidVolume / 255.0f;
                        Vector3 escapeDir = Vector3.Normalize(dir + new Vector3(0f, 1.25f, 0f));
                        fHazard += escapeDir * (fluidNorm * config.HazardGain / MathF.Max(0.35f, d));
                    }
                }
            }
        }

        // 4. Tangential Curl Circulation Field (prevents concave U-pocket local minima traps)
        Vector3 fCirc = Vector3.Zero;
        if (fRep.LengthSquared() > 0.01f)
        {
            Vector3 normalRep = Vector3.Normalize(fRep);
            fCirc = Vector3.Cross(Vector3.UnitY, normalRep) * (config.CurlGain * curlSign);
        }

        return fAtt + fRep + fHazard + fCirc;
    }
}

/// <summary>
/// Unmanaged Teleological Anti-Beetle Playtest Observer attached to autonomous SimBots.
/// Samples surface normals, chunk seam continuity, and headroom clearance across N >= 1,000
/// traversal points to detect Geometric Blindness (stair-stepping, open 16m seams, trapped spawns)
/// autonomously before human review. Zero steady-state GC allocation.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct SimBotPlaytestTelemetry
{
    public int TotalSamples;
    public int OrthogonalAxisSnappedCount;
    public int SeamCrackViolations;
    public int TrappedHeadroomViolations;
    public Vector3 RunningNormalSum;
    public Vector3 RunningNormalSqSum;

    /// <summary>Fraction of sampled terrain normals quantized strictly to orthogonal 90-degree axes.</summary>
    public readonly float OrthogonalSnapRatio => TotalSamples > 0 ? (float)OrthogonalAxisSnappedCount / TotalSamples : 0f;

    /// <summary>Trace of the surface normal covariance (variance across X, Y, Z components).</summary>
    public readonly float NormalVarianceTrace
    {
        get
        {
            if (TotalSamples < 2) return 0f;
            float invN = 1.0f / TotalSamples;
            Vector3 mean = RunningNormalSum * invN;
            Vector3 meanSq = RunningNormalSqSum * invN;
            Vector3 var = meanSq - (mean * mean);
            return MathF.Max(0f, var.X) + MathF.Max(0f, var.Y) + MathF.Max(0f, var.Z);
        }
    }

    /// <summary>
    /// Flags "Antigravity Beetle Syndrome" (Geometric Blindness) if claimed smooth natural terrain
    /// exhibits >95% orthogonal stair-stepping with near-zero normal variance or any open chunk seam crack.
    /// </summary>
    public readonly bool HasGeometricBlindnessDefect =>
        SeamCrackViolations > 0 ||
        (TotalSamples >= 1000 && OrthogonalSnapRatio > 0.95f && NormalVarianceTrace < 0.005f);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void RecordSurfaceNormal(in Vector3 normal)
    {
        TotalSamples++;
        RunningNormalSum += normal;
        RunningNormalSqSum += normal * normal;

        float ax = MathF.Abs(normal.X);
        float ay = MathF.Abs(normal.Y);
        float az = MathF.Abs(normal.Z);
        if (ax > 0.995f || ay > 0.995f || az > 0.995f)
        {
            OrthogonalAxisSnappedCount++;
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void RecordSeamViolation() => SeamCrackViolations++;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void RecordTrappedHeadroom() => TrappedHeadroomViolations++;
}
