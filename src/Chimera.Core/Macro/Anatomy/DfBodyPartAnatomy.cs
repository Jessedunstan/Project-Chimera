using System;
using System.Runtime.InteropServices;

namespace Chimera.Core.Macro.Anatomy;

/// <summary>
/// Unmanaged anatomical body part composed of concentric tissue layers (Skin, Fat, Muscle, Bone).
/// Tracks amputation status, pain, and vascular hemorrhage rates. Zero heap allocations.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct DfBodyPartAnatomy : IEquatable<DfBodyPartAnatomy>
{
    public byte PartId;
    public byte ParentPartId;
    public byte LayerCount;
    public byte Flags; // Bit 0 = IsAmputated, Bit 1 = HasBone, Bit 2 = IsSensory, Bit 3 = IsGrasper

    public DfTissueLayer Layer0; // Skin
    public DfTissueLayer Layer1; // Fat
    public DfTissueLayer Layer2; // Muscle
    public DfTissueLayer Layer3; // Bone

    public float CurrentBleedRateMlPerTick;
    public float AccumulatedDamage;
    public float PainLevel;

    public bool IsAmputated
    {
        get => (Flags & 0x01) != 0;
        set => Flags = value ? (byte)(Flags | 0x01) : (byte)(Flags & ~0x01);
    }

    public bool HasBone
    {
        get => (Flags & 0x02) != 0;
        set => Flags = value ? (byte)(Flags | 0x02) : (byte)(Flags & ~0x02);
    }

    public DfBodyPartAnatomy(
        byte partId,
        byte parentPartId,
        in DfTissueLayer skin,
        in DfTissueLayer fat,
        in DfTissueLayer muscle,
        in DfTissueLayer bone)
    {
        PartId = partId;
        ParentPartId = parentPartId;
        LayerCount = 4;
        bool anyBone = skin.TissueType == DfTissueType.Bone || fat.TissueType == DfTissueType.Bone ||
                       muscle.TissueType == DfTissueType.Bone || bone.TissueType == DfTissueType.Bone;
        Flags = anyBone ? (byte)0x02 : (byte)0x00;

        Layer0 = skin;
        Layer1 = fat;
        Layer2 = muscle;
        Layer3 = bone;

        CurrentBleedRateMlPerTick = 0.0f;
        AccumulatedDamage = 0.0f;
        PainLevel = 0.0f;
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public readonly DfTissueLayer GetLayer(int index)
    {
        return index switch
        {
            0 => Layer0,
            1 => Layer1,
            2 => Layer2,
            3 => Layer3,
            _ => Layer0
        };
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public readonly DfTissueLayer GetLayerReadOnly(int index)
    {
        return index switch
        {
            0 => Layer0,
            1 => Layer1,
            2 => Layer2,
            3 => Layer3,
            _ => Layer0
        };
    }

    public static DfBodyPartAnatomy CreateStandardHumanoidLimb(byte partId, byte parentPartId) =>
        CreateHumanoidPart(partId, parentPartId, skinMm: 2.0f, fatMm: 4.0f, muscleMm: 12.0f, boneMm: 15.0f);

    /// <summary>A humanoid body part with skin, fat, muscle and bone of the given thicknesses (mm).</summary>
    public static DfBodyPartAnatomy CreateHumanoidPart(byte partId, byte parentPartId, float skinMm, float fatMm, float muscleMm, float boneMm)
    {
        return new DfBodyPartAnatomy(
            partId,
            parentPartId,
            skin: new DfTissueLayer(DfTissueType.Skin, thicknessMm: skinMm, vascularity: 0.1f, materialCode: 201),
            fat: new DfTissueLayer(DfTissueType.Fat, thicknessMm: fatMm, vascularity: 0.05f, materialCode: 202),
            muscle: new DfTissueLayer(DfTissueType.Muscle, thicknessMm: muscleMm, vascularity: 0.8f, materialCode: 203),
            bone: new DfTissueLayer(DfTissueType.Bone, thicknessMm: boneMm, vascularity: 0.2f, materialCode: 204)
        );
    }

    public static DfBodyPartAnatomy CreateEarOrCartilageAppendage(byte partId, byte parentPartId)
    {
        return new DfBodyPartAnatomy(
            partId,
            parentPartId,
            skin: new DfTissueLayer(DfTissueType.Skin, thicknessMm: 1.2f, vascularity: 0.15f, materialCode: 201),
            fat: new DfTissueLayer(DfTissueType.Fat, thicknessMm: 0.8f, vascularity: 0.05f, materialCode: 202),
            muscle: new DfTissueLayer(DfTissueType.Cartilage, thicknessMm: 2.5f, vascularity: 0.05f, materialCode: 205),
            bone: new DfTissueLayer(DfTissueType.Skin, thicknessMm: 1.2f, vascularity: 0.15f, materialCode: 201)
        );
    }

    public float TotalThicknessMm => Layer0.ThicknessMm + Layer1.ThicknessMm + Layer2.ThicknessMm + Layer3.ThicknessMm;

    public bool Equals(DfBodyPartAnatomy other) =>
        PartId == other.PartId &&
        ParentPartId == other.ParentPartId &&
        Flags == other.Flags &&
        MathF.Abs(CurrentBleedRateMlPerTick - other.CurrentBleedRateMlPerTick) < 0.001f;

    public override bool Equals(object? obj) => obj is DfBodyPartAnatomy other && Equals(other);
    public override int GetHashCode() => HashCode.Combine(PartId, ParentPartId, Flags);
}
