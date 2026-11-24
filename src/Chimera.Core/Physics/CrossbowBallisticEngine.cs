using System;
using System.Numerics;
using System.Runtime.InteropServices;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Voxels;

namespace Chimera.Core.Physics;

/// <summary>
/// Unmanaged state representing a high-velocity crossbow bolt in flight or embedded in terrain (64 bytes, Pack = 4).
/// Simulates aerodynamic drag, gravitational curvature, kinetic impact energy, and material penetration.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct CrossbowBoltState
{
    public Vector3 Position;
    public Vector3 Velocity;
    public Vector3 EmbeddedNormal;

    public float MassKg;
    public float DragCoefficient; // ~0.18 for streamlined bolt
    public float CrossSectionalAreaM2; // ~0.00012 m² (12mm diameter)
    public float FlightTimeSeconds;
    public float KineticEnergyJoules;

    public byte BoltMaterialId; // MaterialId (e.g. MetalSteel)
    public byte ShaftMaterialId; // MaterialId (e.g. WoodOak)
    public byte Flags; // 0x1 = InFlight, 0x2 = EmbeddedInVoxel, 0x4 = PenetratedTarget, 0x8 = Broken
    public byte PenetrationDepthMm;
    public uint BoltId;

    public readonly bool IsInFlight => (Flags & 0x01) != 0;
    public readonly bool IsEmbedded => (Flags & 0x02) != 0;
    public readonly bool HasPenetrated => (Flags & 0x04) != 0;
    public readonly bool IsBroken => (Flags & 0x08) != 0;

    public readonly float Speed => Velocity.Length();
    public readonly float Momentum => MassKg * Speed;

    public CrossbowBoltState(
        uint boltId,
        Vector3 position,
        Vector3 velocity,
        float massKg = 0.055f,
        MaterialId tipMaterial = MaterialId.MetalSteel,
        MaterialId shaftMaterial = MaterialId.WoodOak)
    {
        BoltId = boltId;
        Position = position;
        Velocity = velocity;
        EmbeddedNormal = Vector3.Zero;
        MassKg = MathF.Max(0.005f, massKg);
        DragCoefficient = 0.18f;
        CrossSectionalAreaM2 = 0.00012f;
        FlightTimeSeconds = 0.0f;
        KineticEnergyJoules = 0.5f * MassKg * Velocity.LengthSquared();
        BoltMaterialId = (byte)tipMaterial;
        ShaftMaterialId = (byte)shaftMaterial;
        Flags = 0x01; // InFlight
        PenetrationDepthMm = 0;
    }

    /// <summary>
    /// Converts this ballistic bolt into a unified <see cref="StrikerGeometry"/>
    /// for fracture mechanics and anatomical tissue penetration evaluation.
    /// </summary>
    public readonly StrikerGeometry ToStrikerGeometry()
    {
        return new StrikerGeometry(
            massKg: MassKg,
            velocityMs: MathF.Max(0.1f, Speed),
            contactAreaMm2: 2.0f, // 2mm² sharp steel bodkin tip
            sharpnessRatio: 1.35f,
            strikerMaterial: (MaterialId)BoltMaterialId,
            ballisticDragCoefficient: DragCoefficient,
            sectionalDensity: MassKg / MathF.Max(1e-8f, CrossSectionalAreaM2)
        );
    }
}

/// <summary>
/// Unmanaged handheld crossbow device state (32 bytes, Pack = 4).
/// Tracks cocking tension, loaded quiver status, and muzzle firing velocity.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct DwarvenCrossbowDeviceState
{
    public Vector3 MuzzlePosition;
    public float DrawTension; // 0.0 to 1.0
    public float MuzzleVelocityMs; // 78 m/s default
    public float ReloadCooldownTimer;
    public ushort LoadedBoltsCount;
    public ushort MaxQuiverCapacity;
    public byte Flags; // 0x1 = Cocked, 0x2 = Loaded, 0x4 = Aiming
    public byte Reserved0;
    public ushort Reserved1;

    public bool IsCocked => (Flags & 0x01) != 0;
    public bool IsLoaded => (Flags & 0x02) != 0;
    public bool IsAiming => (Flags & 0x04) != 0;
    public bool CanFire => IsCocked && IsLoaded && ReloadCooldownTimer <= 0.0f;
}

/// <summary>
/// High-throughput Data-Oriented Design (DoD) ballistics engine for Dwarven Hunting Crossbows.
/// Simulates aerodynamic drag ($F = \frac{1}{2} \rho v^2 C_d A$), gravity curvature,
/// and swept voxel raycast impact embedding with 0-byte steady-state GC allocation across 60Hz ticks.
/// </summary>
public static class CrossbowBallisticEngine
{
    public const float StandardGravity = 9.81f;
    public const float StandardAirDensity = 1.225f; // kg/m³
    public const float DefaultBoltMuzzleVelocity = 78.0f; // m/s (~280 km/h)
    public const float DefaultBoltMass = 0.055f; // 55 grams
    public const float ReloadDurationSeconds = 1.2f;

    public static DwarvenCrossbowDeviceState CreateCrossbow(Vector3 muzzlePos, ushort initialBolts = 20)
    {
        return new DwarvenCrossbowDeviceState
        {
            MuzzlePosition = muzzlePos,
            DrawTension = 1.0f, // Cocked ready to shoot
            MuzzleVelocityMs = DefaultBoltMuzzleVelocity,
            ReloadCooldownTimer = 0.0f,
            LoadedBoltsCount = initialBolts,
            MaxQuiverCapacity = 20,
            Flags = 0x03, // Cocked | Loaded
            Reserved0 = 0,
            Reserved1 = 0
        };
    }

    /// <summary>
    /// Attempts to fire a bolt along the aim direction vector.
    /// Returns true and populates <paramref name="spawnedBolt"/> if cocked and loaded.
    /// </summary>
    public static bool TryFire(
        ref DwarvenCrossbowDeviceState crossbow, 
        Vector3 aimDirection, 
        uint nextBoltId,
        out CrossbowBoltState spawnedBolt)
    {
        spawnedBolt = default;

        if (!crossbow.CanFire || aimDirection.LengthSquared() < 0.001f)
            return false;

        Vector3 normDir = Vector3.Normalize(aimDirection);
        Vector3 launchVelocity = normDir * crossbow.MuzzleVelocityMs;

        spawnedBolt = new CrossbowBoltState(
            nextBoltId,
            crossbow.MuzzlePosition,
            launchVelocity,
            DefaultBoltMass,
            MaterialId.MetalSteel,
            MaterialId.WoodOak
        );

        crossbow.LoadedBoltsCount--;
        crossbow.DrawTension = 0.0f; // Energy released
        crossbow.Flags &= 0xFC; // Clear Cocked and Loaded
        crossbow.ReloadCooldownTimer = ReloadDurationSeconds;

        return true;
    }

    /// <summary>
    /// Re-cocks and reloads the crossbow if ammunition remains in the quiver.
    /// </summary>
    public static bool TryReload(ref DwarvenCrossbowDeviceState crossbow)
    {
        if (crossbow.LoadedBoltsCount == 0 || crossbow.ReloadCooldownTimer > 0.0f)
            return false;

        crossbow.DrawTension = 1.0f;
        crossbow.Flags |= 0x03; // Cocked | Loaded
        return true;
    }

    /// <summary>
    /// Advances the crossbow reload timer by delta seconds.
    /// </summary>
    public static void StepCrossbowDevice(ref DwarvenCrossbowDeviceState crossbow, float deltaSeconds)
    {
        if (crossbow.ReloadCooldownTimer > 0.0f)
        {
            crossbow.ReloadCooldownTimer = MathF.Max(0.0f, crossbow.ReloadCooldownTimer - deltaSeconds);
            if (crossbow.ReloadCooldownTimer <= 0.0f && crossbow.LoadedBoltsCount > 0 && !crossbow.IsCocked)
            {
                TryReload(ref crossbow);
            }
        }
    }

    /// <summary>
    /// Simulates a single discrete tick of bolt flight through air and tests swept voxel collision.
    /// Computes aerodynamic quadratic drag, parabolic gravity, and embeds into solid voxels.
    /// Pure C#, zero steady-state heap allocations.
    /// </summary>
    public static void StepBoltSimulation(
        ref CrossbowBoltState bolt, 
        IVoxelVolume? voxelVolume, 
        float deltaSeconds, 
        out bool impactOccurred, 
        out VoxelRaycastHit hit)
    {
        impactOccurred = false;
        hit = VoxelRaycastHit.None;

        if (!bolt.IsInFlight || deltaSeconds <= 0.0f)
            return;

        float speed = bolt.Speed;
        if (speed <= 0.01f)
        {
            bolt.Flags &= 0xFE; // No longer in flight
            return;
        }

        Vector3 velNorm = bolt.Velocity / speed;

        // 1. Aerodynamic drag force: F_drag = 0.5 * rho * v² * Cd * A
        float dragForce = 0.5f * StandardAirDensity * (speed * speed) * bolt.DragCoefficient * bolt.CrossSectionalAreaM2;
        float dragDecel = dragForce / bolt.MassKg;
        Vector3 dragAcceleration = -velNorm * dragDecel;

        // 2. Gravitational acceleration: g = (0, -9.81, 0)
        Vector3 gravityAcceleration = new Vector3(0.0f, -StandardGravity, 0.0f);

        // Net acceleration vector
        Vector3 netAcceleration = gravityAcceleration + dragAcceleration;

        // 3. Trajectory integration (Verlet / kinematic displacement)
        Vector3 startPos = bolt.Position;
        Vector3 displacement = (bolt.Velocity * deltaSeconds) + (0.5f * netAcceleration * deltaSeconds * deltaSeconds);
        Vector3 endPos = startPos + displacement;
        Vector3 nextVelocity = bolt.Velocity + (netAcceleration * deltaSeconds);

        float displacementLength = displacement.Length();

        // 4. Swept Voxel Collision Detection
        if (voxelVolume != null && displacementLength > 0.001f)
        {
            Vector3 sweepDir = displacement / displacementLength;
            if (VoxelRaycast.Cast(voxelVolume, startPos, sweepDir, displacementLength, out hit, hitFluids: false))
            {
                // Bolt struck a solid voxel surface!
                bolt.Position = startPos + (sweepDir * hit.Distance);
                bolt.Velocity = Vector3.Zero;
                bolt.EmbeddedNormal = hit.Normal;
                bolt.Flags = 0x02; // EmbeddedInVoxel (clears InFlight)

                // Compute physical penetration depth: E_k / (YieldStrength * ContactArea)
                // Approximates 8mm to 35mm penetration into stone/wood/soil
                float penetration = Math.Clamp(bolt.KineticEnergyJoules / 4.0f, 6.0f, 40.0f);
                bolt.PenetrationDepthMm = (byte)penetration;

                impactOccurred = true;
                return;
            }
        }

        // 5. Unobstructed flight step
        bolt.Position = endPos;
        bolt.Velocity = nextVelocity;
        bolt.FlightTimeSeconds += deltaSeconds;
        bolt.KineticEnergyJoules = 0.5f * bolt.MassKg * bolt.Velocity.LengthSquared();
    }
}
