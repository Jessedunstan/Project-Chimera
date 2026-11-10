using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Chimera.Staging.AssetStudio.HumanoidAnatomy;

public enum InternalOrganId : byte
{
    Heart = 0,
    LeftLung = 1,
    RightLung = 2,
    Liver = 3,
    Ribcage = 4,
    Count = 5
}

/// <summary>
/// Unmanaged physical state of an amputated limb or severed organ gib.
/// Follows Dwarf Fortress ballistic mechanics and arterial hemorrhage models.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct SeveredGibEntity : IEquatable<SeveredGibEntity>
{
    public uint EntityId;
    public byte PartId;           // AnatomicalPartId or InternalOrganId
    public byte SourcePawnId;
    public byte Flags;            // Bit 0 = IsOnGround, Bit 1 = InPocket, Bit 2 = HasArterialStump

    public Vector3 PositionMeters;
    public Vector3 VelocityMs;
    public Quaternion Orientation;

    public float MassGrams;
    public float VolumeCm3;
    public float ArterialBleedMlPerTick; // Hemorrhage into environment until coagulated
    public float CoagulationProgress01; // 0.0 = Fresh arterial gush, 1.0 = Clotted dried stump

    public bool IsOnGround
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => (Flags & 0x01) != 0;
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        set => Flags = value ? (byte)(Flags | 0x01) : (byte)(Flags & ~0x01);
    }

    public bool InPocket
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => (Flags & 0x02) != 0;
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        set => Flags = value ? (byte)(Flags | 0x02) : (byte)(Flags & ~0x02);
    }

    public SeveredGibEntity(
        uint entityId,
        byte partId,
        byte pawnId,
        in Vector3 origin,
        in Vector3 initialVelocity,
        float massGrams,
        float volumeCm3,
        float initialBleedRateMlPerTick)
    {
        EntityId = entityId;
        PartId = partId;
        SourcePawnId = pawnId;
        Flags = 0x04; // HasArterialStump

        PositionMeters = origin;
        VelocityMs = initialVelocity;
        Orientation = Quaternion.Identity;

        MassGrams = massGrams;
        VolumeCm3 = volumeCm3;
        ArterialBleedMlPerTick = initialBleedRateMlPerTick;
        CoagulationProgress01 = 0f;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void StepSimulationTick(float gravityMs2 = 9.81f, float groundY = 0f)
    {
        if (InPocket)
        {
            // Inside container: no flight physics, slow coagulation
            CoagulationProgress01 = Math.Min(1.0f, CoagulationProgress01 + 0.0005f);
            ArterialBleedMlPerTick = Math.Max(0f, ArterialBleedMlPerTick * (1.0f - CoagulationProgress01));
            return;
        }

        if (!IsOnGround)
        {
            // Authoritative ballistic physics
            VelocityMs.Y -= gravityMs2 * (1f / 60f);
            PositionMeters += VelocityMs * (1f / 60f);

            // Ground impact collision
            if (PositionMeters.Y <= groundY)
            {
                PositionMeters.Y = groundY;
                VelocityMs = Vector3.Zero;
                IsOnGround = true;
            }
        }

        // Environmental blood pooling and coagulation
        if (ArterialBleedMlPerTick > 0.001f)
        {
            CoagulationProgress01 = Math.Min(1.0f, CoagulationProgress01 + 0.002f);
            ArterialBleedMlPerTick = Math.Max(0f, ArterialBleedMlPerTick * 0.995f);
        }
    }

    public bool Equals(SeveredGibEntity other) =>
        EntityId == other.EntityId &&
        PartId == other.PartId &&
        Flags == other.Flags &&
        PositionMeters.Equals(other.PositionMeters);

    public override bool Equals(object? obj) => obj is SeveredGibEntity other && Equals(other);
    public override int GetHashCode() => HashCode.Combine(EntityId, PartId, Flags);
}

/// <summary>
/// Cross-sectional concentric micro-voxel tissue stump for amputations.
/// Generates authentic DF concentric layers: Skin perimeter, Fat buffer, Muscle meat, and Bone core.
/// </summary>
public static class VoxelTissueCapGenerator
{
    public const int CapRadiusVoxels = 8; // 8x8 micro-voxel disc (40mm radius)

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static byte GetTissueAtRadius(float radiusMm)
    {
        // 0 = Void, 1 = Bone, 2 = Muscle, 3 = Fat, 4 = Skin
        if (radiusMm <= 12f) return 1; // Bone core (24mm diameter)
        if (radiusMm <= 30f) return 2; // Muscle meat
        if (radiusMm <= 36f) return 3; // Subcutaneous fat
        if (radiusMm <= 40f) return 4; // Epidermal skin ring
        return 0;                      // Outside perimeter
    }
}
