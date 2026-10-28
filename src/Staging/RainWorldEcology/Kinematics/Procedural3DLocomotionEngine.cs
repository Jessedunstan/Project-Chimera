using System;
using System.Numerics;
using Chimera.Core.Voxels;
using Chimera.Staging.RainWorldEcology.Sliders;

namespace Chimera.Staging.RainWorldEcology.Kinematics;

/// <summary>
/// 3D Procedural Locomotion and Segmented Ragdoll Engine.
/// Direct 3D adaptation of Rain World's Verlet body-chunk physics, distance constraint rods,
/// and procedural foot stepping over destructible voxel terrain.
/// Discrete 60Hz micro-ticks with ZERO steady-state heap allocations.
/// </summary>
public sealed class Procedural3DLocomotionEngine
{
    public const int MaxSegments = 16;
    public const int DefaultConstraintIterations = 4;

    private readonly SegmentedBodyChunk3D[] _chunks = new SegmentedBodyChunk3D[MaxSegments];
    private int _segmentCount;

    // Procedural 3D foot contact points (Left Foot, Right Foot)
    public Vector3 LeftFootContact;
    public Vector3 RightFootContact;
    public bool LeftFootGrounded;
    public bool RightFootGrounded;
    public float StrideLength { get; set; } = 0.8f;
    public float GripFactor { get; set; } = 0.0f; // 0.0 = Ground only, 1.0 = Full 3D wall & ceiling adhesion
    public Vector3 SurfaceNormal { get; private set; } = Vector3.UnitY;

    public bool IsClimbingWall => SurfaceNormal.Y < 0.7f && GripFactor > 0.5f;
    public int SegmentCount => _segmentCount;
    public ReadOnlySpan<SegmentedBodyChunk3D> Chunks => _chunks.AsSpan(0, _segmentCount);

    public void InitializeBody(Vector3 startingHeadPos, int segmentCount = 4, float chunkRadius = 0.35f, float chunkMass = 5.0f, float restDist = 0.5f)
    {
        _segmentCount = Math.Clamp(segmentCount, 2, MaxSegments);

        for (int i = 0; i < _segmentCount; i++)
        {
            Vector3 pos = startingHeadPos - new Vector3(0, 0, i * restDist);
            _chunks[i] = new SegmentedBodyChunk3D(pos, chunkRadius, chunkMass, restDist);
        }

        LeftFootContact = startingHeadPos + new Vector3(-0.4f, -chunkRadius, 0);
        RightFootContact = startingHeadPos + new Vector3(0.4f, -chunkRadius, 0);
        LeftFootGrounded = true;
        RightFootGrounded = true;
    }

    /// <summary>
    /// Executes a discrete 60Hz physics & locomotion tick.
    /// Evaluates muscle drive, spring distance constraints, voxel collisions, and procedural foot stepping.
    /// </summary>
    public void StepSimulation(
        Vector3 desiredMoveVelocity,
        float flexibilitySlider,
        float agilitySlider,
        IVoxelVolume? voxelVolume,
        float gravity = -9.81f,
        int constraintIterations = DefaultConstraintIterations)
    {
        if (_segmentCount < 2) return;

        float dt = 1.0f / 60.0f;
        EcologySliderDefinitions.DeriveJointSpringConstants(flexibilitySlider, agilitySlider, out float stiffnessK, out float dampingC);

        float effectiveGravity = IsClimbingWall ? gravity * (1.0f - Math.Clamp(GripFactor, 0.0f, 1.0f)) : gravity;

        // 1. Muscle Drive on Head Chunk (Chunk 0)
        Vector3 headExternalForce = new Vector3(0, effectiveGravity * _chunks[0].MassKg, 0);
        Vector3 targetVelocity = desiredMoveVelocity * agilitySlider;
        Vector3 velocityError = targetVelocity - _chunks[0].Velocity;
        headExternalForce += velocityError * (stiffnessK * 0.5f);

        _chunks[0].StepVerlet(headExternalForce, dt);

        // 2. Physical Verlet step for following segments (Gravity + Damping)
        for (int i = 1; i < _segmentCount; i++)
        {
            Vector3 segForce = new Vector3(0, effectiveGravity * _chunks[i].MassKg, 0);
            _chunks[i].StepVerlet(segForce, dt);
        }

        // 3. Relax distance constraints between consecutive chunks (Verlet constraint solver)
        for (int iter = 0; iter < constraintIterations; iter++)
        {
            for (int i = 0; i < _segmentCount - 1; i++)
            {
                ref var chunkA = ref _chunks[i];
                ref var chunkB = ref _chunks[i + 1];

                Vector3 delta = chunkB.Position - chunkA.Position;
                float currentDist = delta.Length();
                if (currentDist < 0.001f) continue;

                float targetDist = chunkB.RestDistanceToParent;
                float diff = (currentDist - targetDist) / currentDist;

                float totalMass = MathF.Max(0.001f, chunkA.MassKg + chunkB.MassKg);
                float ratioA = chunkB.MassKg / totalMass;
                float ratioB = chunkA.MassKg / totalMass;

                // Push/Pull correction
                if (chunkA.IsPinned == 0)
                {
                    chunkA.Position += delta * (diff * ratioA * 0.5f);
                }
                if (chunkB.IsPinned == 0)
                {
                    chunkB.Position -= delta * (diff * ratioB * 0.5f);
                }
            }

            // 4. Voxel collision resolution for all chunks
            if (voxelVolume != null)
            {
                for (int i = 0; i < _segmentCount; i++)
                {
                    ResolveVoxelCollision(ref _chunks[i], voxelVolume);
                }
            }
        }

        // 5. Procedural 3D Foot Placement (Chunks 0 and 1 drive left/right feet)
        StepProceduralFeet(_chunks[0].Position, _chunks[1].Position, voxelVolume);
    }

    private void ResolveVoxelCollision(ref SegmentedBodyChunk3D chunk, IVoxelVolume volume)
    {
        int bx = (int)MathF.Floor(chunk.Position.X);
        int by = (int)MathF.Floor(chunk.Position.Y);
        int bz = (int)MathF.Floor(chunk.Position.Z);

        if (volume.GetVoxel(bx, by, bz).IsSolid)
        {
            // Inside solid block; push chunk out above
            float targetY = by + 1.0f + chunk.Radius;
            chunk.Position = new Vector3(chunk.Position.X, targetY, chunk.Position.Z);
            chunk.Velocity = new Vector3(chunk.Velocity.X * 0.7f, 0.0f, chunk.Velocity.Z * 0.7f);
            chunk.IsGrounded = 1;
            SurfaceNormal = Vector3.UnitY;
            return;
        }

        // 1. Floor ground check below
        if (volume.GetVoxel(bx, by - 1, bz).IsSolid && (chunk.Position.Y - by) <= (chunk.Radius + 0.08f))
        {
            chunk.Position = new Vector3(chunk.Position.X, by + chunk.Radius, chunk.Position.Z);
            chunk.Velocity = new Vector3(chunk.Velocity.X * 0.8f, 0.0f, chunk.Velocity.Z * 0.8f);
            chunk.IsGrounded = 1;
            SurfaceNormal = Vector3.UnitY;
            return;
        }

        // 2. 3D Wall-climbing adherence if GripFactor > 0.5
        if (GripFactor > 0.5f)
        {
            // Check +X wall
            if (volume.GetVoxel(bx + 1, by, bz).IsSolid && (bx + 1.0f - chunk.Position.X) <= (chunk.Radius + 0.12f))
            {
                chunk.Position = new Vector3(bx + 1.0f - chunk.Radius, chunk.Position.Y, chunk.Position.Z);
                chunk.Velocity = new Vector3(0.0f, chunk.Velocity.Y * 0.8f, chunk.Velocity.Z * 0.8f);
                chunk.IsGrounded = 1;
                SurfaceNormal = new Vector3(-1, 0, 0);
                return;
            }
            // Check -X wall
            if (volume.GetVoxel(bx - 1, by, bz).IsSolid && (chunk.Position.X - bx) <= (chunk.Radius + 0.12f))
            {
                chunk.Position = new Vector3(bx + chunk.Radius, chunk.Position.Y, chunk.Position.Z);
                chunk.Velocity = new Vector3(0.0f, chunk.Velocity.Y * 0.8f, chunk.Velocity.Z * 0.8f);
                chunk.IsGrounded = 1;
                SurfaceNormal = new Vector3(1, 0, 0);
                return;
            }
            // Check +Z wall
            if (volume.GetVoxel(bx, by, bz + 1).IsSolid && (bz + 1.0f - chunk.Position.Z) <= (chunk.Radius + 0.12f))
            {
                chunk.Position = new Vector3(chunk.Position.X, chunk.Position.Y, bz + 1.0f - chunk.Radius);
                chunk.Velocity = new Vector3(chunk.Velocity.X * 0.8f, chunk.Velocity.Y * 0.8f, 0.0f);
                chunk.IsGrounded = 1;
                SurfaceNormal = new Vector3(0, 0, -1);
                return;
            }
            // Check -Z wall
            if (volume.GetVoxel(bx, by, bz - 1).IsSolid && (chunk.Position.Z - bz) <= (chunk.Radius + 0.12f))
            {
                chunk.Position = new Vector3(chunk.Position.X, chunk.Position.Y, bz + chunk.Radius);
                chunk.Velocity = new Vector3(chunk.Velocity.X * 0.8f, chunk.Velocity.Y * 0.8f, 0.0f);
                chunk.IsGrounded = 1;
                SurfaceNormal = new Vector3(0, 0, 1);
                return;
            }
            // Check +Y ceiling (overhang crawling)
            if (volume.GetVoxel(bx, by + 1, bz).IsSolid && ((by + 1.0f) - chunk.Position.Y) <= (chunk.Radius + 0.12f))
            {
                chunk.Position = new Vector3(chunk.Position.X, (by + 1.0f) - chunk.Radius, chunk.Position.Z);
                chunk.Velocity = new Vector3(chunk.Velocity.X * 0.8f, 0.0f, chunk.Velocity.Z * 0.8f);
                chunk.IsGrounded = 1;
                SurfaceNormal = new Vector3(0, -1, 0);
                return;
            }
        }

        chunk.IsGrounded = 0;
    }

    private void StepProceduralFeet(Vector3 headPos, Vector3 torsoPos, IVoxelVolume? volume)
    {
        Vector3 forward = Vector3.Normalize(headPos - torsoPos);
        if (float.IsNaN(forward.X) || float.IsNaN(forward.Z) || forward.LengthSquared() < 1e-4f)
        {
            forward = new Vector3(0, 0, 1);
        }

        Vector3 upAxis = IsClimbingWall ? SurfaceNormal : Vector3.UnitY;
        Vector3 right = Vector3.Cross(forward, upAxis);
        if (right.LengthSquared() < 0.001f)
        {
            right = Vector3.Cross(forward, Vector3.UnitZ);
        }
        if (right.LengthSquared() < 0.001f)
        {
            right = Vector3.UnitX;
        }
        right = Vector3.Normalize(right);

        // Desired foot anchors
        Vector3 idealLeft = torsoPos + (right * -0.4f) + (forward * 0.3f);
        Vector3 idealRight = torsoPos + (right * 0.4f) + (forward * 0.3f);

        // Step left foot if overextended
        float leftDistSq = Vector3.DistanceSquared(LeftFootContact, idealLeft);
        if (leftDistSq > StrideLength * StrideLength)
        {
            LeftFootContact = FindSurfaceVoxelContact(idealLeft, volume, SurfaceNormal);
            LeftFootGrounded = true;
        }

        // Step right foot if overextended
        float rightDistSq = Vector3.DistanceSquared(RightFootContact, idealRight);
        if (rightDistSq > StrideLength * StrideLength)
        {
            RightFootContact = FindSurfaceVoxelContact(idealRight, volume, SurfaceNormal);
            RightFootGrounded = true;
        }
    }

    private static Vector3 FindSurfaceVoxelContact(Vector3 target, IVoxelVolume? volume, Vector3 surfaceNormal)
    {
        if (volume == null) return target;

        int bx = (int)MathF.Floor(target.X);
        int by = (int)MathF.Floor(target.Y);
        int bz = (int)MathF.Floor(target.Z);

        // Ceiling contact (+Y solid above)
        if (surfaceNormal.Y < -0.5f)
        {
            for (int y = by; y <= by + 2; y++)
            {
                if (volume.GetVoxel(bx, y, bz).IsSolid)
                    return new Vector3(target.X, y - 0.2f, target.Z);
            }
        }
        // Vertical wall contact
        else if (MathF.Abs(surfaceNormal.X) > 0.5f)
        {
            int stepX = surfaceNormal.X > 0 ? -1 : 1;
            if (volume.GetVoxel(bx + stepX, by, bz).IsSolid)
                return new Vector3(bx + stepX + (surfaceNormal.X > 0 ? 1.0f : 0.0f), target.Y, target.Z);
        }
        else if (MathF.Abs(surfaceNormal.Z) > 0.5f)
        {
            int stepZ = surfaceNormal.Z > 0 ? -1 : 1;
            if (volume.GetVoxel(bx, by, bz + stepZ).IsSolid)
                return new Vector3(target.X, target.Y, bz + stepZ + (surfaceNormal.Z > 0 ? 1.0f : 0.0f));
        }

        // Default floor raycast down up to 3 blocks
        for (int y = by; y >= by - 3; y--)
        {
            if (volume.GetVoxel(bx, y, bz).IsSolid)
            {
                return new Vector3(target.X, y + 1.0f, target.Z);
            }
        }

        return target;
    }
}
