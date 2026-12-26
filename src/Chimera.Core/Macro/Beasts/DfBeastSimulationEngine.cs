using System;
using System.Numerics;
using System.Runtime.InteropServices;
using Chimera.Core.Ecology;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Voxels;

namespace Chimera.Core.Macro.Beasts;

/// <summary>
/// Unmanaged 60Hz live state for a Forgotten Beast or Titan instance.
/// 0-byte steady-state GC allocation.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct DfBeastInstance
{
    public uint EntityId;
    public DfBeastDescriptor Descriptor;
    public Vector3 Position;
    public Vector3 Velocity;
    public float HeadingRadians;
    public float StructuralIntegrity01;
    public int TissueFractureCount;
    public float AttackCooldownSeconds;
    public DfBeastAttackVector LastAttackVector;
    public byte CavernLayer; // 1, 2, or 3
    public byte IsAlive;     // 1 = alive, 0 = slain/shattered
    public byte IsSuspended; // 1 = chunk unloaded, 0 = active in resident chunk
    public CreatureEcologyVitality Vitality;

    public readonly float BoundingRadiusMeters => Math.Clamp(MathF.Cbrt(Descriptor.VolumeM3) * 0.55f, 1.1f, 3.2f);
}

[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct BeastAttackOutcome
{
    public byte Triggered;
    public DfBeastAttackVector AttackVector;
    public ushort SyndromeId;
    public float RawImpactDamage01;
    public float ThermalDeltaK;
}

/// <summary>
/// Deterministic 60Hz simulation engine for Dwarf Fortress Forgotten Beasts and Titans.
/// Handles cavern patrol/pursuit, flight hover vs terrain grounding, chunk-residency suspension,
/// contact shear-stress armor penetration, and syndrome-coupled attacks.
/// </summary>
public static class DfBeastSimulationEngine
{
    public static DfBeastInstance SpawnBeast(uint entityId, uint beastSeed, Vector3 worldPos, byte cavernLayer, float threatMultiplier = 1.0f)
    {
        var desc = DfBeastGenerator.GenerateBeast(beastSeed, threatMultiplier);
        return new DfBeastInstance
        {
            EntityId = entityId,
            Descriptor = desc,
            Position = worldPos,
            Velocity = Vector3.Zero,
            HeadingRadians = (beastSeed % 628) * 0.01f,
            StructuralIntegrity01 = 1.0f,
            TissueFractureCount = 0,
            AttackCooldownSeconds = 0.5f,
            LastAttackVector = DfBeastAttackVector.None,
            CavernLayer = cavernLayer,
            IsAlive = 1,
            IsSuspended = 0
        };
    }

    public static CreatureSpeciesId GetSpeciesId(DfBeastMorphology morphology) => morphology switch
    {
        DfBeastMorphology.Quadruped => CreatureSpeciesId.ForgottenBeastQuadruped,
        DfBeastMorphology.Serpent => CreatureSpeciesId.ForgottenBeastSerpent,
        DfBeastMorphology.Blob => CreatureSpeciesId.ForgottenBeastBlob,
        DfBeastMorphology.Arthropod => CreatureSpeciesId.ForgottenBeastArthropod,
        DfBeastMorphology.Avian => CreatureSpeciesId.ForgottenBeastAvian,
        _ => CreatureSpeciesId.ForgottenBeastHumanoid
    };

    public static Vector3 GetMaterialColorRgb(DfBeastMaterialClass matClass) => matClass switch
    {
        DfBeastMaterialClass.SolidMetal => new Vector3(0.68f, 0.72f, 0.78f),
        DfBeastMaterialClass.SolidMineral => new Vector3(0.46f, 0.44f, 0.48f),
        DfBeastMaterialClass.CrystallineGem => new Vector3(0.32f, 0.88f, 0.95f),
        DfBeastMaterialClass.EphemeralFlame => new Vector3(1.00f, 0.42f, 0.12f),
        DfBeastMaterialClass.EphemeralSteam => new Vector3(0.84f, 0.90f, 0.96f),
        DfBeastMaterialClass.EphemeralGrime => new Vector3(0.38f, 0.42f, 0.28f),
        _ => new Vector3(0.66f, 0.24f, 0.22f)
    };

    public static float GetBioluminescence(DfBeastMaterialClass matClass) => matClass switch
    {
        DfBeastMaterialClass.EphemeralFlame => 1.0f,
        DfBeastMaterialClass.CrystallineGem => 0.65f,
        DfBeastMaterialClass.EphemeralSteam => 0.25f,
        _ => 0.0f
    };

    public static void StepMicroTick(
        ref DfBeastInstance beast,
        VoxelWorld? world,
        in Vector3 heroPos,
        float dtSeconds,
        ulong microTick,
        out BeastAttackOutcome attackOutcome)
    {
        attackOutcome = default;
        if (beast.IsAlive == 0) return;

        if (beast.AttackCooldownSeconds > 0f)
        {
            beast.AttackCooldownSeconds = MathF.Max(0f, beast.AttackCooldownSeconds - dtSeconds);
        }

        // Chunk residency guard: never let a beast fall through unloaded deep chunks
        if (world != null)
        {
            int cx = (int)MathF.Floor(beast.Position.X) >> 4;
            int cy = (int)MathF.Floor(beast.Position.Y) >> 4;
            int cz = (int)MathF.Floor(beast.Position.Z) >> 4;
            if (!world.TryGetChunk(new ChunkCoord(cx, cy, cz), out _))
            {
                beast.IsSuspended = 1;
                beast.Velocity = Vector3.Zero;
                return;
            }
        }
        beast.IsSuspended = 0;

        Vector3 toHero = heroPos - beast.Position;
        float distSq = toHero.LengthSquared();
        float sensoryRangeSq = 28.0f * 28.0f;

        Vector3 desiredDir;
        float moveSpeed = beast.Descriptor.CanFly ? 4.4f : 3.1f;

        if (distSq <= sensoryRangeSq && distSq > 0.25f)
        {
            float dist = MathF.Sqrt(distSq);
            desiredDir = toHero / dist;
            beast.HeadingRadians = MathF.Atan2(desiredDir.X, desiredDir.Z);

            float attackRange = beast.Descriptor.AttackVector is DfBeastAttackVector.FireBreath
                or DfBeastAttackVector.FrostBreath
                or DfBeastAttackVector.ParalyzingBreath
                ? 7.5f
                : 3.8f;

            if (dist <= attackRange && beast.AttackCooldownSeconds <= 0f)
            {
                beast.AttackCooldownSeconds = 2.2f;
                beast.LastAttackVector = beast.Descriptor.AttackVector;
                attackOutcome = new BeastAttackOutcome
                {
                    Triggered = 1,
                    AttackVector = beast.Descriptor.AttackVector,
                    SyndromeId = beast.Descriptor.InjectedSyndromeId,
                    RawImpactDamage01 = Math.Clamp(0.06f + beast.Descriptor.NaturalSharpnessRatio * 0.05f, 0.05f, 0.25f),
                    ThermalDeltaK = beast.Descriptor.AttackVector == DfBeastAttackVector.FireBreath ? 85.0f
                        : (beast.Descriptor.AttackVector == DfBeastAttackVector.FrostBreath ? -45.0f : 0.0f)
                };
            }
        }
        else
        {
            // Deterministic cavern patrol figure-8
            float wanderAngle = ((microTick * 0.008f) + beast.EntityId * 1.7f);
            desiredDir = new Vector3(MathF.Sin(wanderAngle), 0f, MathF.Cos(wanderAngle));
            beast.HeadingRadians = MathF.Atan2(desiredDir.X, desiredDir.Z);
            moveSpeed *= 0.45f;
        }

        // Horizontal movement with solid-wall collision check
        float nextX = beast.Position.X + desiredDir.X * moveSpeed * dtSeconds;
        float nextZ = beast.Position.Z + desiredDir.Z * moveSpeed * dtSeconds;
        if (world == null || !world.GetVoxel((int)MathF.Floor(nextX), (int)MathF.Floor(beast.Position.Y + 0.8f), (int)MathF.Floor(nextZ)).IsSolid)
        {
            beast.Position.X = nextX;
            beast.Position.Z = nextZ;
            beast.Velocity.X = desiredDir.X * moveSpeed;
            beast.Velocity.Z = desiredDir.Z * moveSpeed;
        }
        else
        {
            beast.Velocity.X = 0f;
            beast.Velocity.Z = 0f;
        }

        if (beast.Descriptor.CanFly)
        {
            float hoverOffset = MathF.Sin(microTick * 0.05f + beast.EntityId) * 0.4f;
            float targetY = beast.Position.Y + (desiredDir.Y * 1.8f + hoverOffset) * dtSeconds;
            if (world == null || !world.GetVoxel((int)MathF.Floor(beast.Position.X), (int)MathF.Floor(targetY), (int)MathF.Floor(beast.Position.Z)).IsSolid)
            {
                beast.Position.Y = targetY;
            }
        }
        else if (world != null)
        {
            int bx = (int)MathF.Floor(beast.Position.X);
            int by = (int)MathF.Floor(beast.Position.Y);
            int bz = (int)MathF.Floor(beast.Position.Z);
            if (!world.GetVoxel(bx, by - 1, bz).IsSolid)
            {
                beast.Velocity.Y = MathF.Max(-14.0f, beast.Velocity.Y - 9.81f * dtSeconds);
                beast.Position.Y += beast.Velocity.Y * dtSeconds;
            }
            else
            {
                beast.Velocity.Y = 0f;
                beast.Position.Y = MathF.Max(beast.Position.Y, by);
            }
        }
    }

    public static bool ApplyKineticStrike(
        ref DfBeastInstance beast,
        float strikeForceNewtons,
        float strikerContactAreaMm2,
        float strikerSharpness,
        out float appliedShearKPa,
        out bool armorPierced)
    {
        if (beast.IsAlive == 0)
        {
            appliedShearKPa = 0f;
            armorPierced = false;
            return false;
        }

        float areaM2 = MathF.Max(1e-6f, strikerContactAreaMm2 * 1e-6f);
        float effectiveForce = MathF.Max(100.0f, strikeForceNewtons) * MathF.Max(0.25f, strikerSharpness);
        appliedShearKPa = (effectiveForce / areaM2) * 0.001f;

        float armorKPa = MathF.Max(50.0f, beast.Descriptor.NaturalArmorShearFractureKPa);
        armorPierced = appliedShearKPa >= armorKPa * 0.25f;

        float penetrationRatio = Math.Clamp(appliedShearKPa / armorKPa, 0.02f, 2.5f);
        float massScale = Math.Clamp(1200.0f / MathF.Max(200.0f, beast.Descriptor.MassKg), 0.15f, 1.5f);
        float damage = penetrationRatio * 0.18f * massScale;

        beast.StructuralIntegrity01 = MathF.Max(0f, beast.StructuralIntegrity01 - damage);
        if (armorPierced)
        {
            beast.TissueFractureCount++;
        }

        if (beast.StructuralIntegrity01 <= 0.001f)
        {
            beast.IsAlive = 0;
        }
        return true;
    }
}
