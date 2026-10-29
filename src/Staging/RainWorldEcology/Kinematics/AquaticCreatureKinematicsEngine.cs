using System;
using System.Numerics;
using Chimera.Core.Voxels;

namespace Chimera.Staging.RainWorldEcology.Kinematics;

/// <summary>
/// 3D Aquatic Hydrodynamics and Undulatory Locomotion Engine.
/// Direct 3D adaptation of Rain World's aquatic creature swimming physics (Salamanders, Jetfish, Leviathans).
/// Simulates Archimedean buoyancy, viscous fluid drag, and anguilliform/carangiform sinusoidal wave thrust.
/// Discrete 60Hz micro-ticks with ZERO heap allocations.
/// </summary>
public sealed class AquaticCreatureKinematicsEngine
{
    public const float WaterDensityKgM3 = 1000.0f;
    public const float DefaultDragCoefficient = 0.47f; // Sphere/blunt drag

    public float PropulsionForceMultiplier { get; set; } = 1.0f;
    public float BuoyancyFactor { get; set; } = 1.0f; // 1.0 = Neutral buoyancy, >1.0 = Floats, <1.0 = Sinks
    public float UndulationFrequencyHz { get; set; } = 2.0f; // Wave cycles per second
    public float UndulationAmplitudeRad { get; set; } = 0.45f; // Lateral sway angle

    public float SubmergedFraction { get; private set; }
    public bool IsSubmerged => SubmergedFraction > 0.3f;

    /// <summary>
    /// Evaluates 60Hz aquatic hydrodynamics and undulation for a chain of body chunks.
    /// Accumulates gravity, buoyancy, viscous drag, and undulatory thrust in a single discrete Verlet step.
    /// </summary>
    public void StepAquaticSimulation(
        Span<SegmentedBodyChunk3D> chunks,
        Vector3 swimDirection,
        ulong microTickIndex,
        float waterSurfaceY,
        IVoxelVolume? voxelVolume = null,
        float gravity = -9.81f)
    {
        if (chunks.Length < 2) return;

        float dt = 1.0f / 60.0f;
        int submergedChunks = 0;

        // 1. Calculate submersion status per chunk
        for (int i = 0; i < chunks.Length; i++)
        {
            ref var chunk = ref chunks[i];
            bool inWater = chunk.Position.Y <= waterSurfaceY;

            if (voxelVolume != null)
            {
                int bx = (int)MathF.Floor(chunk.Position.X);
                int by = (int)MathF.Floor(chunk.Position.Y);
                int bz = (int)MathF.Floor(chunk.Position.Z);
                Voxel voxel = voxelVolume.GetVoxel(bx, by, bz);
                if (voxel.IsFluid) inWater = true;
            }

            if (inWater)
            {
                submergedChunks++;
            }
        }

        SubmergedFraction = (float)submergedChunks / chunks.Length;

        // 2. Undulation and thrust force vectors
        float timeSec = microTickIndex * dt;
        float omega = 2.0f * MathF.PI * UndulationFrequencyHz;
        Vector3 forward = swimDirection.LengthSquared() > 0.001f ? Vector3.Normalize(swimDirection) : Vector3.Zero;
        Vector3 lateral = forward.LengthSquared() > 0.001f ? Vector3.Normalize(Vector3.Cross(forward, Vector3.UnitY)) : Vector3.UnitX;
        if (float.IsNaN(lateral.X)) lateral = Vector3.UnitX;

        float thrustMagnitude = 30.0f * (omega * omega * 0.05f) * (UndulationAmplitudeRad * UndulationAmplitudeRad) * PropulsionForceMultiplier;
        Vector3 thrustForce = forward * thrustMagnitude;

        // 3. Accumulate all forces and execute a single Verlet integration step per chunk
        for (int i = 0; i < chunks.Length; i++)
        {
            ref var chunk = ref chunks[i];
            bool inWater = chunk.Position.Y <= waterSurfaceY;
            float fluidDepthFraction = 1.0f;

            if (voxelVolume != null)
            {
                int bx = (int)MathF.Floor(chunk.Position.X);
                int by = (int)MathF.Floor(chunk.Position.Y);
                int bz = (int)MathF.Floor(chunk.Position.Z);
                Voxel v = voxelVolume.GetVoxel(bx, by, bz);
                if (v.IsFluid)
                {
                    inWater = true;
                    fluidDepthFraction = v.CustomData > 0 ? Math.Clamp(v.CustomData / 7.0f, 0.1f, 1.0f) : 1.0f;
                }
            }

            // Downward gravitational force: W = M * g
            Vector3 totalForce = new Vector3(0, chunk.MassKg * gravity, 0);

            if (inWater)
            {
                // Archimedean Buoyancy: F_b = M * (-g) * BuoyancyFactor * fluidDepthFraction
                // Perfectly counters gravity when BuoyancyFactor = 1.0 (neutral buoyancy)
                float buoyancyN = chunk.MassKg * (-gravity) * BuoyancyFactor * fluidDepthFraction;
                totalForce += new Vector3(0, buoyancyN, 0);

                // Hydrodynamic Viscous Drag: F_d = -0.5 * rho * Cd * A * v * |v|
                float speed = chunk.Velocity.Length();
                if (speed > 0.001f)
                {
                    float radius = chunk.Radius;
                    float crossSectionArea = MathF.PI * radius * radius;
                    float effectiveDensity = WaterDensityKgM3 * fluidDepthFraction;
                    float dragMag = 0.5f * effectiveDensity * DefaultDragCoefficient * crossSectionArea * (speed * speed);
                    totalForce -= Vector3.Normalize(chunk.Velocity) * dragMag;
                }
            }

            if (IsSubmerged && forward.LengthSquared() > 0.001f)
            {
                if (i == 0)
                {
                    totalForce += thrustForce;
                }
                else
                {
                    float segmentT = (float)i / chunks.Length;
                    float phase = omega * timeSec - (segmentT * MathF.PI * 2.0f);
                    float waveOffset = MathF.Sin(phase) * UndulationAmplitudeRad * segmentT * 0.35f;
                    totalForce += (lateral * (waveOffset * 50.0f)) + (thrustForce * 0.3f);
                }
            }

            chunk.StepVerlet(totalForce, dt);
        }
    }
}
