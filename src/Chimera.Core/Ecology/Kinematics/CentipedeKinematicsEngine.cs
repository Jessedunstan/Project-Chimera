using System;
using System.Numerics;
using Chimera.Core.Voxels;
using Chimera.Core.Ecology;
using Chimera.Core.Ecology.FoodWeb;
using Chimera.Core.Ecology.Sliders;

namespace Chimera.Core.Ecology.Kinematics;

/// <summary>
/// Segmented Carapace Shell Plate protecting individual centipede body segments.
/// </summary>
public struct CentipedeCarapacePlate
{
    public bool HasPlate;
    public float PlateHardness;  // Hardness rating (0.5 = chitin, 1.5 = red centipede super-armor)
    public float PlateHealth;    // HP before falling off (e.g. 50 J)

    public CentipedeCarapacePlate(float hardness, float health)
    {
        HasPlate = true;
        PlateHardness = hardness;
        PlateHealth = health;
    }
}

/// <summary>
/// 3D Centipede Bi-Directional Locomotion, Carapace Armor and Bio-Electric Electrocution Engine.
/// Direct 3D adaptation of Rain World's iconic Centipedes (Small, Medium, Big, Red, Aquapede):
/// - Reversible locomotion driver (Head segment 0 or Tail segment N-1 can lead).
/// - Discrete Verlet body chunk chains with angular constraints.
/// - Unmanaged chitinous carapace armor plates deflecting kinetic strikes.
/// - Dual-contact bio-electric shock discharge scaling with biomass (V ~ M^1.2).
/// Discrete 60Hz micro-ticks with ZERO steady-state heap allocations.
/// </summary>
public sealed class CentipedeKinematicsEngine
{
    public const int MaxSegments = 16;
    public const float BaseDischargeVoltage = 110.0f; // Volts for small centipede
    public const float InternalResistanceOhms = 25.0f;

    private readonly SegmentedBodyChunk3D[] _chunks = new SegmentedBodyChunk3D[MaxSegments];
    private readonly CentipedeCarapacePlate[] _plates = new CentipedeCarapacePlate[MaxSegments];
    private int _segmentCount;

    public int ActiveLeadSegmentIndex { get; private set; } // 0 or _segmentCount - 1
    public CreatureEcologyVitality Vitality = CreatureEcologyVitality.Create(0xCE471u, TrophicLevel.SecondaryConsumer, isNocturnal: true);
    public float BioChargeLevel01 { get; private set; } = 1.0f; // Bio-capacitor charge
    public float RechargeRatePerSecond { get; set; } = 0.2f;   // 5 seconds to full recharge
    public float BaseVoltage { get; set; } = BaseDischargeVoltage;
    public float CarapaceHardnessModifier { get; set; } = 1.0f;

    public int SegmentCount => _segmentCount;
    public ReadOnlySpan<SegmentedBodyChunk3D> Chunks => _chunks.AsSpan(0, _segmentCount);
    public ReadOnlySpan<CentipedeCarapacePlate> Plates => _plates.AsSpan(0, _segmentCount);

    public void Initialize(
        Vector3 startingPos,
        int segmentCount = 8,
        float chunkRadius = 0.3f,
        float chunkMass = 4.0f,
        float segmentSpacing = 0.45f,
        float carapaceHardness = 1.0f)
    {
        _segmentCount = Math.Clamp(segmentCount, 3, MaxSegments);
        ActiveLeadSegmentIndex = 0;
        BioChargeLevel01 = 1.0f;
        CarapaceHardnessModifier = carapaceHardness;

        for (int i = 0; i < _segmentCount; i++)
        {
            Vector3 pos = startingPos - new Vector3(0, 0, i * segmentSpacing);
            _chunks[i] = new SegmentedBodyChunk3D(pos, chunkRadius, chunkMass, segmentSpacing);
            _plates[i] = new CentipedeCarapacePlate(carapaceHardness, 50.0f * carapaceHardness);
        }
    }

    /// <summary>
    /// Inverts locomotion direction so the opposite end leads (e.g. escaping obstacles).
    /// </summary>
    public void ReverseLocomotionDirection()
    {
        ActiveLeadSegmentIndex = (ActiveLeadSegmentIndex == 0) ? _segmentCount - 1 : 0;
    }

    /// <summary>
    /// Executes a discrete 60Hz physics & locomotion tick.
    /// </summary>
    public void StepSimulation(
        Vector3 desiredMoveDirection,
        float targetSpeed,
        IVoxelVolume? voxelVolume,
        float gravity = -9.81f)
    {
        if (_segmentCount < 2) return;
        float dt = 1.0f / 60.0f;
        Vitality.Step(dt, 1.0f, desiredMoveDirection.LengthSquared() > 0.001f);

        // 1. Bio-charge replenishment
        if (BioChargeLevel01 < 1.0f)
        {
            BioChargeLevel01 = MathF.Min(1.0f, BioChargeLevel01 + RechargeRatePerSecond * dt);
        }

        // 2. Drive the active lead segment
        ref var leadChunk = ref _chunks[ActiveLeadSegmentIndex];
        Vector3 leadForce = new Vector3(0, leadChunk.MassKg * gravity, 0);

        if (desiredMoveDirection.LengthSquared() > 0.001f)
        {
            Vector3 moveDirNorm = Vector3.Normalize(desiredMoveDirection);
            Vector3 targetVel = moveDirNorm * targetSpeed;
            Vector3 velError = targetVel - leadChunk.Velocity;
            leadForce += velError * (leadChunk.MassKg * 20.0f);
        }

        leadChunk.StepVerlet(leadForce, dt);

        // 3. Step remaining segments
        int stepDir = (ActiveLeadSegmentIndex == 0) ? 1 : -1;
        int startIndex = (ActiveLeadSegmentIndex == 0) ? 1 : _segmentCount - 2;

        for (int i = 0; i < _segmentCount; i++)
        {
            if (i == ActiveLeadSegmentIndex) continue;
            Vector3 segForce = new Vector3(0, _chunks[i].MassKg * gravity, 0);
            _chunks[i].StepVerlet(segForce, dt);
        }

        // 4. Relax distance constraints sequentially from lead to tail
        for (int iter = 0; iter < 4; iter++)
        {
            for (int i = 0; i < _segmentCount - 1; i++)
            {
                ref var chunkA = ref _chunks[i];
                ref var chunkB = ref _chunks[i + 1];

                Vector3 delta = chunkB.Position - chunkA.Position;
                float dist = delta.Length();
                if (dist > 1e-4f)
                {
                    float targetDist = chunkA.RestDistanceToParent;
                    float diff = (dist - targetDist) / dist;
                    Vector3 correction = delta * (0.5f * diff);

                    if (i == ActiveLeadSegmentIndex)
                    {
                        chunkB.Position -= correction * 2.0f;
                    }
                    else if (i + 1 == ActiveLeadSegmentIndex)
                    {
                        chunkA.Position += correction * 2.0f;
                    }
                    else
                    {
                        chunkA.Position += correction;
                        chunkB.Position -= correction;
                    }
                }
            }

            if (voxelVolume != null)
            {
                for (int i = 0; i < _segmentCount; i++)
                {
                    ResolveChunkVoxelCollision(ref _chunks[i], voxelVolume);
                }
            }
        }
    }

    private static void ResolveChunkVoxelCollision(ref SegmentedBodyChunk3D chunk, IVoxelVolume voxelVolume)
    {
        float r = MathF.Max(0.15f, chunk.Radius);
        Vector3 pos = chunk.Position;

        int minX = (int)MathF.Floor(pos.X - r);
        int maxX = (int)MathF.Floor(pos.X + r);
        int minY = (int)MathF.Floor(pos.Y - r);
        int maxY = (int)MathF.Floor(pos.Y + r);
        int minZ = (int)MathF.Floor(pos.Z - r);
        int maxZ = (int)MathF.Floor(pos.Z + r);

        for (int vy = minY; vy <= maxY; vy++)
        {
            for (int vz = minZ; vz <= maxZ; vz++)
            {
                for (int vx = minX; vx <= maxX; vx++)
                {
                    if (!voxelVolume.GetVoxel(vx, vy, vz).IsSolid) continue;

                    float closestX = Math.Clamp(pos.X, vx, vx + 1.0f);
                    float closestY = Math.Clamp(pos.Y, vy, vy + 1.0f);
                    float closestZ = Math.Clamp(pos.Z, vz, vz + 1.0f);

                    Vector3 diff = pos - new Vector3(closestX, closestY, closestZ);
                    float distSq = diff.LengthSquared();
                    if (distSq >= r * r) continue;

                    if (distSq > 1e-6f)
                    {
                        float dist = MathF.Sqrt(distSq);
                        Vector3 normal = diff / dist;
                        float pen = r - dist;
                        pos += normal * pen;

                        float vn = Vector3.Dot(chunk.Velocity, normal);
                        if (vn < 0.0f)
                        {
                            chunk.Velocity -= normal * vn;
                        }
                    }
                    else
                    {
                        // Center is inside solid cell: push up onto cell top
                        pos.Y = vy + 1.0f + r;
                        if (chunk.Velocity.Y < 0.0f) chunk.Velocity.Y = 0.0f;
                    }
                }
            }
        }

        chunk.Position = pos;
    }

    /// <summary>
    /// Attempts a dual-contact bio-electric shock discharge on a target entity.
    /// Returns true if shock discharged; outputs total shock energy in Joules and peak voltage.
    /// </summary>
    public bool TryDischargeElectrocution(
        Vector3 targetPos,
        float targetRadius,
        out float shockEnergyJoules,
        out float peakVoltage,
        bool isSubmergedInFluid = false)
    {
        shockEnergyJoules = 0.0f;
        peakVoltage = 0.0f;

        if (_segmentCount < 2 || BioChargeLevel01 < 0.5f)
            return false;

        // Check if both Head (segment 0) and Tail (segment N-1) or at least two chunks touch victim
        int contactCount = 0;
        for (int i = 0; i < _segmentCount; i++)
        {
            float dist = Vector3.Distance(_chunks[i].Position, targetPos);
            if (dist <= (_chunks[i].Radius + targetRadius + 0.2f))
            {
                contactCount++;
            }
        }

        // Dual grasp required (or head + tail)
        if (contactCount >= 2)
        {
            float totalMass = 0.0f;
            for (int i = 0; i < _segmentCount; i++) totalMass += _chunks[i].MassKg;

            // Voltage scales allometrically with biomass: V = V_0 * (M / 10)^1.2
            peakVoltage = BaseVoltage * MathF.Pow(MathF.Max(0.5f, totalMass / 10.0f), 1.2f) * BioChargeLevel01;
            float pulseDurationSec = 0.25f; // 250ms shock pulse
            float effectiveResistance = isSubmergedInFluid ? 10.0f : InternalResistanceOhms;
            // E = (V^2 / R) * t in Joules
            shockEnergyJoules = ((peakVoltage * peakVoltage) / effectiveResistance) * pulseDurationSec;

            BioChargeLevel01 = 0.0f; // Drain capacitor
            return true;
        }

        return false;
    }

    /// <summary>
    /// Evaluates kinetic strike against a segment's carapace plate.
    /// Deflects damage if carapace is intact; damages carapace health.
    /// </summary>
    public bool DeflectKineticStrike(int segmentIndex, float strikeKineticEnergyJoules, out float remainingDamageJoules)
    {
        remainingDamageJoules = strikeKineticEnergyJoules;
        if (segmentIndex < 0 || segmentIndex >= _segmentCount) return false;

        ref var plate = ref _plates[segmentIndex];
        if (!plate.HasPlate) return false;

        float absorbable = plate.PlateHealth * plate.PlateHardness * 2.0f;
        if (strikeKineticEnergyJoules <= absorbable)
        {
            plate.PlateHealth -= strikeKineticEnergyJoules / (plate.PlateHardness * 2.0f);
            remainingDamageJoules = 0.0f;
            return true; // Completely deflected
        }
        else
        {
            remainingDamageJoules = strikeKineticEnergyJoules - absorbable;
            plate.HasPlate = false; // Plate shattered and dislodged
            return true;
        }
    }
}
