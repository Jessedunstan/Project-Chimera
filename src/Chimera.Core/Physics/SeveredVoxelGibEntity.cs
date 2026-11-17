using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Chimera.Core.Common;
using Chimera.Core.Voxels;

namespace Chimera.Core.Physics;

/// <summary>
/// Unmanaged 3D physical severed limb or tissue gib entity.
/// Advances at discrete 60Hz micro-ticks with swept AABB obstacle collision and floor bouncing.
/// Bleeds trail droplets onto voxels and into TerritoryGrid until settled.
/// Zero steady-state heap allocations.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct SeveredVoxelGibEntity : IEquatable<SeveredVoxelGibEntity>
{
    public ulong FormerOwnerEntityId;
    public byte PartId;
    public byte IsGrounded;
    public byte IsSettled;
    public byte Padding;

    public Vector3 Position;
    public Vector3 Velocity;
    public Vector3 AngularVelocity;
    public Vector3 HalfExtents;

    public float MassKg;
    public float Restitution;
    public float Friction;
    public float RemainingBloodMl;
    public ulong SpawnedTick;

    public Aabb BoundingBox => Aabb.FromCenterExtents(Position, HalfExtents);

    public SeveredVoxelGibEntity(
        ulong formerOwnerEntityId,
        byte partId,
        in Vector3 position,
        in Vector3 initialVelocity,
        in Vector3 halfExtents,
        float massKg = 1.5f,
        float initialBloodMl = 120.0f,
        ulong spawnedTick = 0)
    {
        FormerOwnerEntityId = formerOwnerEntityId;
        PartId = partId;
        IsGrounded = 0;
        IsSettled = 0;
        Padding = 0;

        Position = position;
        Velocity = initialVelocity;
        
        // Deterministic hash-based angular velocity (eliminating Random.Shared for 100% 60Hz replay determinism)
        ulong h = formerOwnerEntityId ^ ((ulong)partId << 16) ^ (spawnedTick * 0x9E3779B97F4A7C15UL);
        h = (h ^ (h >> 30)) * 0xBF58476D1CE4E5B9UL;
        float rx = ((h & 0xFFFF) / 65535.0f - 0.5f) * 12.0f;
        h = (h ^ (h >> 27)) * 0x94D049BB133111EBUL;
        float ry = ((h & 0xFFFF) / 65535.0f - 0.5f) * 12.0f;
        h ^= (h >> 31);
        float rz = ((h & 0xFFFF) / 65535.0f - 0.5f) * 12.0f;
        AngularVelocity = new Vector3(rx, ry, rz);
        HalfExtents = halfExtents;

        MassKg = MathF.Max(0.05f, massKg);
        Restitution = 0.35f; // Flesh/bone bounce factor
        Friction = 0.65f;
        RemainingBloodMl = MathF.Max(0.0f, initialBloodMl);
        SpawnedTick = spawnedTick;
    }

    /// <summary>
    /// Factory for an ear gib (small, light cartilage chunk).
    /// </summary>
    public static SeveredVoxelGibEntity CreateEarGib(
        ulong formerOwnerId,
        byte partId,
        in Vector3 position,
        in Vector3 initialVelocity,
        ulong spawnedTick = 0)
    {
        return new SeveredVoxelGibEntity(
            formerOwnerId,
            partId,
            position,
            initialVelocity,
            halfExtents: new Vector3(0.04f, 0.07f, 0.04f),
            massKg: 0.08f,
            initialBloodMl: 25.0f,
            spawnedTick: spawnedTick);
    }

    /// <summary>
    /// Factory for a standard humanoid limb gib (arm or leg).
    /// </summary>
    public static SeveredVoxelGibEntity CreateLimbGib(
        ulong formerOwnerId,
        byte partId,
        in Vector3 position,
        in Vector3 initialVelocity,
        ulong spawnedTick = 0)
    {
        return new SeveredVoxelGibEntity(
            formerOwnerId,
            partId,
            position,
            initialVelocity,
            halfExtents: new Vector3(0.12f, 0.35f, 0.12f),
            massKg: 3.8f,
            initialBloodMl: 350.0f,
            spawnedTick: spawnedTick);
    }

    /// <summary>
    /// Advances physical motion by one discrete 60Hz micro-tick against the voxel world.
    /// Returns the quantity of blood shed during this micro-tick (ml).
    /// </summary>
    public float StepPhysics(IVoxelVolume world, float dt = SimulationConstants.FixedMicroDeltaTime, float gravity = 28.0f)
    {
        if (IsSettled == 1)
        {
            return 0.0f;
        }

        // 1. Gravity acceleration
        Velocity.Y -= gravity * dt;

        // 2. Linear displacement attempt
        Vector3 targetPos = Position + (Velocity * dt);

        // 3. Swept collision against discrete solid voxels (Y then X then Z)
        // Check Y axis
        Vector3 nextPos = Position;
        nextPos.Y = targetPos.Y;
        Aabb sweptBoxY = Aabb.FromCenterExtents(nextPos, HalfExtents);
        if (IntersectsSolidVoxel(world, sweptBoxY))
        {
            if (Velocity.Y < 0f)
            {
                // Floor impact
                IsGrounded = 1;
                Velocity.Y = -Velocity.Y * Restitution;
                Velocity.X *= Friction;
                Velocity.Z *= Friction;
                AngularVelocity *= 0.5f;

                // Rest check
                if (MathF.Abs(Velocity.Y) < 0.25f && Velocity.LengthSquared() < 0.1f)
                {
                    Velocity = Vector3.Zero;
                    AngularVelocity = Vector3.Zero;
                    IsSettled = 1;
                }
            }
            else
            {
                // Ceiling collision
                Velocity.Y = -Velocity.Y * Restitution;
            }
        }
        else
        {
            Position.Y = nextPos.Y;
            IsGrounded = 0;
        }

        // Check X axis
        nextPos = Position;
        nextPos.X = targetPos.X;
        Aabb sweptBoxX = Aabb.FromCenterExtents(nextPos, HalfExtents);
        if (IntersectsSolidVoxel(world, sweptBoxX))
        {
            Velocity.X = -Velocity.X * Restitution;
        }
        else
        {
            Position.X = nextPos.X;
        }

        // Check Z axis
        nextPos = Position;
        nextPos.Z = targetPos.Z;
        Aabb sweptBoxZ = Aabb.FromCenterExtents(nextPos, HalfExtents);
        if (IntersectsSolidVoxel(world, sweptBoxZ))
        {
            Velocity.Z = -Velocity.Z * Restitution;
        }
        else
        {
            Position.Z = nextPos.Z;
        }

        // 4. Angular velocity damping
        AngularVelocity *= 0.98f;

        // 5. Blood discharge (sheds blood while moving or freshly resting)
        float bloodDripMl = 0.0f;
        if (RemainingBloodMl > 0.0f)
        {
            bloodDripMl = Math.Min(RemainingBloodMl, 0.25f);
            RemainingBloodMl -= bloodDripMl;
        }

        return bloodDripMl;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool IntersectsSolidVoxel(IVoxelVolume world, in Aabb box)
    {
        int minX = (int)MathF.Floor(box.Min.X);
        int maxX = (int)MathF.Floor(box.Max.X);
        int minY = (int)MathF.Floor(box.Min.Y);
        int maxY = (int)MathF.Floor(box.Max.Y);
        int minZ = (int)MathF.Floor(box.Min.Z);
        int maxZ = (int)MathF.Floor(box.Max.Z);

        for (int y = minY; y <= maxY; y++)
        {
            for (int z = minZ; z <= maxZ; z++)
            {
                for (int x = minX; x <= maxX; x++)
                {
                    if (world.GetVoxel(x, y, z).IsSolid)
                    {
                        return true;
                    }
                }
            }
        }

        return false;
    }

    public bool Equals(SeveredVoxelGibEntity other) =>
        FormerOwnerEntityId == other.FormerOwnerEntityId &&
        PartId == other.PartId &&
        Position == other.Position &&
        IsSettled == other.IsSettled;

    public override bool Equals(object? obj) => obj is SeveredVoxelGibEntity other && Equals(other);
    public override int GetHashCode() => HashCode.Combine(FormerOwnerEntityId, PartId, Position);
}
