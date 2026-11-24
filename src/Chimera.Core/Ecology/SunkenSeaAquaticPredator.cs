using System;
using System.Numerics;
using System.Runtime.InteropServices;
using Chimera.Core.Ecology.Kinematics;
using Chimera.Core.Voxels;

namespace Chimera.Core.Ecology;

/// <summary>
/// Behavioral state of subterranean aquatic predators in Cavern Layer 2 (Sunken Sea).
/// Strictly adheres to Law I (Pure C#, discrete 60Hz micro-ticks, 0-byte steady-state GC alloc),
/// Law IV (Voxel Primacy in real liquid water), and Law XI (DF Depth).
/// </summary>
public enum SunkenSeaPredatorState : byte
{
    CruisingSubmerged = 0,
    LateralLineStalking = 1,
    PredatoryLunge = 2,
    SurfacingVentilation = 3,
    RestingOnSilt = 4
}

/// <summary>
/// Authoritative unmanaged agent state for Cavern Layer 2 (Sunken Sea) Aquatic Predators (Giant Axolotl / Cave Olm).
/// Features 4-chunk segmented undulatory physics, lateral-line hydrodynamic pressure sensing, and predatory strike lunges.
/// 0-byte steady-state GC allocation across 60Hz discrete tick loops.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public struct SunkenSeaAquaticPredator
{
    public uint EntityId;
    public Vector3 Position;
    public Vector3 Velocity;
    public Vector3 TargetPosition;
    public float HeadingRadians;
    public float PitchRadians;
    public float BodyLengthMeters;
    public float BodyMassKg;
    public float OxygenReserve;
    public float StalkingTimer;
    public float TailPhase;
    public SunkenSeaPredatorState State;
    public byte IsSubmerged;
    public byte HasTarget;

    // Fixed 4-chunk segmented body chain for 3D anguilliform locomotion
    public SegmentedBodyChunk3D Chunk0;
    public SegmentedBodyChunk3D Chunk1;
    public SegmentedBodyChunk3D Chunk2;
    public SegmentedBodyChunk3D Chunk3;

    public static SunkenSeaAquaticPredator Create(uint entityId, Vector3 spawnPos, float massKg = 72.0f, float lengthM = 2.4f)
    {
        float segDist = lengthM / 4.0f;
        float chunkMass = massKg / 4.0f;

        var pred = new SunkenSeaAquaticPredator
        {
            EntityId = entityId,
            Position = spawnPos,
            Velocity = Vector3.Zero,
            TargetPosition = spawnPos + new Vector3(8.0f, 0, 0),
            HeadingRadians = 0f,
            PitchRadians = 0f,
            BodyLengthMeters = lengthM,
            BodyMassKg = massKg,
            OxygenReserve = 100.0f,
            StalkingTimer = 0f,
            TailPhase = 0f,
            State = SunkenSeaPredatorState.CruisingSubmerged,
            IsSubmerged = 1,
            HasTarget = 0,
            Chunk0 = new SegmentedBodyChunk3D(spawnPos, radius: 0.38f, massKg: chunkMass, restDistance: segDist),
            Chunk1 = new SegmentedBodyChunk3D(spawnPos - new Vector3(segDist, 0, 0), radius: 0.32f, massKg: chunkMass, restDistance: segDist),
            Chunk2 = new SegmentedBodyChunk3D(spawnPos - new Vector3(segDist * 2, 0, 0), radius: 0.25f, massKg: chunkMass, restDistance: segDist),
            Chunk3 = new SegmentedBodyChunk3D(spawnPos - new Vector3(segDist * 3, 0, 0), radius: 0.18f, massKg: chunkMass, restDistance: segDist)
        };

        return pred;
    }

    /// <summary>
    /// Steps 60Hz discrete tick swimming kinematics, lateral-line pressure sensing, and predatory AI.
    /// </summary>
    public void StepSimulation(
        IVoxelVolume world,
        AquaticCreatureKinematicsEngine kinematics,
        Vector3 preyPosition,
        bool isPreyInWater,
        ulong microTickIndex,
        float waterSurfaceY = 56.0f)
    {
        Span<SegmentedBodyChunk3D> chunks = stackalloc SegmentedBodyChunk3D[4];
        chunks[0] = Chunk0;
        chunks[1] = Chunk1;
        chunks[2] = Chunk2;
        chunks[3] = Chunk3;

        Vector3 headPos = chunks[0].Position;
        Position = headPos;

        // 1. Lateral-line hydrodynamic pressure & ripple sensing (Law XI)
        float distToPrey = Vector3.Distance(headPos, preyPosition);
        if (isPreyInWater && distToPrey < 24.0f)
        {
            HasTarget = 1;
            TargetPosition = preyPosition;

            if (distToPrey <= 3.2f)
            {
                State = SunkenSeaPredatorState.PredatoryLunge;
            }
            else
            {
                State = SunkenSeaPredatorState.LateralLineStalking;
            }
        }
        else
        {
            HasTarget = 0;
            if (State is SunkenSeaPredatorState.LateralLineStalking or SunkenSeaPredatorState.PredatoryLunge)
            {
                State = SunkenSeaPredatorState.CruisingSubmerged;
            }
        }

        // 2. Behavioral propulsion vector
        Vector3 desiredDir = TargetPosition - headPos;
        float desiredDist = desiredDir.Length();
        if (desiredDist > 0.1f)
        {
            desiredDir = Vector3.Normalize(desiredDir);
        }
        else
        {
            desiredDir = Vector3.UnitX;
        }

        switch (State)
        {
            case SunkenSeaPredatorState.PredatoryLunge:
                kinematics.PropulsionForceMultiplier = 2.8f;
                kinematics.UndulationFrequencyHz = 4.2f;
                kinematics.UndulationAmplitudeRad = 0.65f;
                break;

            case SunkenSeaPredatorState.LateralLineStalking:
                kinematics.PropulsionForceMultiplier = 1.6f;
                kinematics.UndulationFrequencyHz = 2.6f;
                kinematics.UndulationAmplitudeRad = 0.45f;
                break;

            case SunkenSeaPredatorState.CruisingSubmerged:
            default:
                kinematics.PropulsionForceMultiplier = 1.0f;
                kinematics.UndulationFrequencyHz = 1.8f;
                kinematics.UndulationAmplitudeRad = 0.35f;

                // Autonomous cruising waypoint wandering
                if (desiredDist < 2.0f)
                {
                    float angle = (microTickIndex % 360) * (MathF.PI / 180.0f);
                    TargetPosition = new Vector3(
                        headPos.X + MathF.Cos(angle) * 14.0f,
                        Math.Clamp(headPos.Y, 48.0f, waterSurfaceY - 1.0f),
                        headPos.Z + MathF.Sin(angle) * 14.0f);
                }
                break;
        }

        // 3. Step 3D aquatic hydrodynamics & anguilliform undulation
        kinematics.StepAquaticSimulation(
            chunks,
            desiredDir,
            microTickIndex,
            waterSurfaceY,
            world);

        // 4. Enforce inter-chunk distance constraints (Verlet stick relaxation)
        float segDist = BodyLengthMeters / 4.0f;
        for (int iter = 0; iter < 3; iter++)
        {
            for (int i = 0; i < 3; i++)
            {
                Vector3 delta = chunks[i + 1].Position - chunks[i].Position;
                float d = delta.Length();
                if (d > 0.001f)
                {
                    float diff = (d - segDist) / d;
                    chunks[i].Position += delta * (diff * 0.5f);
                    chunks[i + 1].Position -= delta * (diff * 0.5f);
                }
            }
        }

        Chunk0 = chunks[0];
        Chunk1 = chunks[1];
        Chunk2 = chunks[2];
        Chunk3 = chunks[3];

        Position = Chunk0.Position;
        Velocity = Chunk0.Velocity;

        if (desiredDir.LengthSquared() > 0.001f)
        {
            HeadingRadians = MathF.Atan2(desiredDir.X, desiredDir.Z);
            PitchRadians = MathF.Asin(Math.Clamp(-desiredDir.Y, -1.0f, 1.0f));
        }

        IsSubmerged = kinematics.IsSubmerged ? (byte)1 : (byte)0;
        TailPhase += kinematics.UndulationFrequencyHz * (2.0f * MathF.PI) * (1.0f / 60.0f);
    }
}
