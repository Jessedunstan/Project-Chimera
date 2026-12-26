using System;
using System.Numerics;
using Chimera.Core.Ecology;
using Chimera.Core.Ecology.FoodWeb;
using Chimera.Core.Voxels;
using Chimera.Core.Macro.Materials;

namespace Chimera.Core.Ecology.Behavior;

/// <summary>
/// State of a Dropbug ambush predator in discrete 60Hz micro-ticks.
/// </summary>
public enum DropbugState : byte
{
    CeilingStalking = 0,
    TrackingLeadIntercept = 1,
    AmbushDescent = 2,
    MandibularClamp = 3,
    FloorStunned = 4,
    WallAscent = 5
}

/// <summary>
/// 3D Dropbug Ambush Predator Engine.
/// Direct 3D adaptation of Rain World's Dropbug (Dropwig) behavior:
/// - Inverted ceiling adhesion to cavern roof voxels (GripFactor = 1.0, SurfaceNormal = -Y).
/// - 3D downward frustum detection cone with dynamic lead trajectory intercept.
/// - Gravitational free-fall drop with swept collision against prey and floor.
/// - Mandibular clamp grappling inflicting kinetic shear stress and locomotion speed debuffs.
/// Discrete 60Hz micro-ticks with ZERO steady-state heap allocations.
/// </summary>
public sealed class DropbugAmbushEngine
{
    public const float DefaultMassKg = 35.0f;
    public const float DefaultHitRadius = 0.85f;
    public const float MandibleContactAreaMm2 = 12.0f;
    public const float MandibleSharpness = 1.6f;

    public DropbugState State { get; private set; } = DropbugState.CeilingStalking;
    public CreatureEcologyVitality Vitality = CreatureEcologyVitality.Create(0xD20B6u, TrophicLevel.SecondaryConsumer, isNocturnal: true);
    public Vector3 Position { get; set; }
    public Vector3 Velocity { get; set; }
    public float MassKg { get; set; } = DefaultMassKg;
    public float GripFactor { get; private set; } = 1.0f;
    public Vector3 SurfaceNormal { get; private set; } = -Vector3.UnitY;

    public float AmbushRadius { get; set; } = 2.0f;
    public float MaxDropDistance { get; set; } = 16.0f;
    public float DownwardConeAngleRad { get; set; } = 0.61f; // ~35 degrees half-angle
    public ulong TargetEntityId { get; private set; }
    public float ClampDurationSeconds { get; private set; }
    public float StunRemainingSeconds { get; private set; }
    public float LastImpactShearStressMpa { get; private set; }

    public DropbugAmbushEngine(Vector3 initialCeilingPos, float massKg = DefaultMassKg)
    {
        Position = initialCeilingPos;
        MassKg = MathF.Max(1.0f, massKg);
        State = DropbugState.CeilingStalking;
        GripFactor = 1.0f;
        SurfaceNormal = -Vector3.UnitY;
    }

    /// <summary>
    /// Executes a discrete 60Hz micro-tick simulation step.
    /// </summary>
    public void StepSimulation(
        ulong microTickIndex,
        ReadOnlySpan<Vector3> potentialTargetPositions,
        ReadOnlySpan<Vector3> potentialTargetVelocities,
        ReadOnlySpan<ulong> potentialTargetIds,
        IVoxelVolume? voxelVolume = null,
        float gravity = 9.81f)
    {
        float dt = 1.0f / 60.0f;

        switch (State)
        {
            case DropbugState.CeilingStalking:
            case DropbugState.TrackingLeadIntercept:
                UpdateCeilingStalking(potentialTargetPositions, potentialTargetVelocities, potentialTargetIds, gravity);
                break;

            case DropbugState.AmbushDescent:
                UpdateAmbushDescent(dt, potentialTargetPositions, potentialTargetIds, voxelVolume, gravity);
                break;

            case DropbugState.MandibularClamp:
                UpdateMandibularClamp(dt);
                break;

            case DropbugState.FloorStunned:
                UpdateFloorStunned(dt);
                break;

            case DropbugState.WallAscent:
                UpdateWallAscent(dt, voxelVolume);
                break;
        }
    }

    private void UpdateCeilingStalking(
        ReadOnlySpan<Vector3> targetPositions,
        ReadOnlySpan<Vector3> targetVelocities,
        ReadOnlySpan<ulong> targetIds,
        float gravity)
    {
        GripFactor = 1.0f;
        SurfaceNormal = -Vector3.UnitY;
        Velocity = Vector3.Zero;
        State = DropbugState.CeilingStalking;
        TargetEntityId = 0;

        float bestScore = float.MaxValue;
        int bestIndex = -1;

        for (int i = 0; i < targetPositions.Length; i++)
        {
            Vector3 targetPos = targetPositions[i];
            Vector3 targetVel = i < targetVelocities.Length ? targetVelocities[i] : Vector3.Zero;

            float deltaY = Position.Y - targetPos.Y;
            if (deltaY <= 1.0f || deltaY > MaxDropDistance)
                continue;

            // Check if within downward angular cone
            Vector3 toTarget = targetPos - Position;
            Vector3 horizOffset = new Vector3(toTarget.X, 0, toTarget.Z);
            float horizDist = horizOffset.Length();
            float angle = MathF.Atan2(horizDist, deltaY);

            if (angle > DownwardConeAngleRad)
                continue;

            // Parabolic intercept trajectory: t_fall = sqrt(2 * deltaY / g)
            float tFall = MathF.Sqrt((2.0f * deltaY) / MathF.Max(0.1f, gravity));
            Vector3 predictedTargetPos = targetPos + targetVel * tFall;
            Vector3 predictedHorizOffset = new Vector3(predictedTargetPos.X - Position.X, 0, predictedTargetPos.Z - Position.Z);
            float interceptDist = predictedHorizOffset.Length();

            if (interceptDist <= AmbushRadius && interceptDist < bestScore)
            {
                bestScore = interceptDist;
                bestIndex = i;
            }
        }

        if (bestIndex >= 0)
        {
            TargetEntityId = targetIds[bestIndex];
            State = DropbugState.AmbushDescent;
            GripFactor = 0.0f; // Release ceiling grip
        }
    }

    private void UpdateAmbushDescent(
        float dt,
        ReadOnlySpan<Vector3> targetPositions,
        ReadOnlySpan<ulong> targetIds,
        IVoxelVolume? voxelVolume,
        float gravity)
    {
        // Gravitational free-fall acceleration
        Velocity = new Vector3(Velocity.X, Velocity.Y - gravity * dt, Velocity.Z);
        Position += Velocity * dt;

        // 1. Check direct collision with prey
        for (int i = 0; i < targetIds.Length; i++)
        {
            if (targetIds[i] == TargetEntityId)
            {
                Vector3 targetPos = targetPositions[i];
                float dist = Vector3.Distance(Position, targetPos);
                if (dist <= DefaultHitRadius)
                {
                    // Ambush Impact connected! Inflict kinetic shear stress
                    float speed = Velocity.Length();
                    float momentum = MassKg * speed;
                    float contactDt = 0.001f; // 1 ms contact duration
                    // tau = (p * s) / (A * dt) in MPa
                    LastImpactShearStressMpa = (momentum * MandibleSharpness) / (MandibleContactAreaMm2 * contactDt * 1e3f);

                    State = DropbugState.MandibularClamp;
                    ClampDurationSeconds = 4.0f;
                    Velocity = Vector3.Zero;
                    return;
                }
            }
        }

        // 2. Check floor voxel impact
        if (voxelVolume != null)
        {
            int bx = (int)MathF.Floor(Position.X);
            int by = (int)MathF.Floor(Position.Y - DefaultHitRadius * 0.5f);
            int bz = (int)MathF.Floor(Position.Z);
            Voxel floorVoxel = voxelVolume.GetVoxel(bx, by, bz);
            if (floorVoxel.IsSolid)
            {
                // Missed victim, impacted cavern floor! Stun recovery
                State = DropbugState.FloorStunned;
                StunRemainingSeconds = 1.5f;
                Velocity = Vector3.Zero;
                Position = new Vector3(Position.X, by + 1.0f, Position.Z);
            }
        }
    }

    private void UpdateMandibularClamp(float dt)
    {
        ClampDurationSeconds -= dt;
        if (ClampDurationSeconds <= 0)
        {
            // Release clamp and ascend back to ceiling
            State = DropbugState.WallAscent;
        }
    }

    private void UpdateFloorStunned(float dt)
    {
        StunRemainingSeconds -= dt;
        if (StunRemainingSeconds <= 0)
        {
            State = DropbugState.WallAscent;
        }
    }

    private void UpdateWallAscent(float dt, IVoxelVolume? voxelVolume)
    {
        GripFactor = 0.85f;
        SurfaceNormal = Vector3.UnitX; // Wall crawling
        // Climb upward at 3.0 m/s until reaching cavern ceiling
        float climbSpeed = 3.0f;
        Position += new Vector3(0, climbSpeed * dt, 0);

        if (voxelVolume != null)
        {
            int bx = (int)MathF.Floor(Position.X);
            int byCeil = (int)MathF.Floor(Position.Y + 0.5f);
            int bz = (int)MathF.Floor(Position.Z);
            if (voxelVolume.GetVoxel(bx, byCeil, bz).IsSolid)
            {
                // Reached ceiling! Resume stalking
                Position = new Vector3(Position.X, byCeil - 0.2f, Position.Z);
                State = DropbugState.CeilingStalking;
                GripFactor = 1.0f;
                SurfaceNormal = -Vector3.UnitY;
                Velocity = Vector3.Zero;
            }
        }
    }
}
