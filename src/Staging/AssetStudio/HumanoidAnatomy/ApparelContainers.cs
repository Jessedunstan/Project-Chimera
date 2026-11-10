using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Chimera.Staging.AssetStudio.HumanoidAnatomy;

public enum ApparelContainerType : byte
{
    TrouserPocketLeft = 0,
    TrouserPocketRight = 1,
    BeltPouch = 2,
    ScabbardSheath = 3,
    Count = 4
}

public enum AnatomyHotbarItem : byte
{
    Scalpel = 0,
    MirrorInspector = 1,
    SeveredEar = 2,
    Empty = 255
}

/// <summary>
/// Authoritative unmanaged wearable container state with openable flap kinematic animation.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct WearablePocketContainer : IEquatable<WearablePocketContainer>
{
    public ApparelContainerType Type;
    public byte StoredItemCount;
    public byte MaxItemCapacity;
    public byte Flags; // Bit 0 = IsFlapOpen

    public float VolumeCapacityCm3;
    public float CurrentVolumeUsedCm3;
    public float FlapOpenRatio01; // 0.0 = Tightly closed, 1.0 = Fully open flap

    public bool IsFlapOpen
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => (Flags & 0x01) != 0;
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        set => Flags = value ? (byte)(Flags | 0x01) : (byte)(Flags & ~0x01);
    }

    public WearablePocketContainer(ApparelContainerType type, float volumeCm3, byte maxItems = 4)
    {
        Type = type;
        StoredItemCount = 0;
        MaxItemCapacity = maxItems;
        Flags = 0;
        VolumeCapacityCm3 = volumeCm3;
        CurrentVolumeUsedCm3 = 0f;
        FlapOpenRatio01 = 0f;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool TryInsertItem(float itemVolumeCm3)
    {
        if (StoredItemCount >= MaxItemCapacity) return false;
        if (CurrentVolumeUsedCm3 + itemVolumeCm3 > VolumeCapacityCm3) return false;

        CurrentVolumeUsedCm3 += itemVolumeCm3;
        StoredItemCount++;
        return true;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool TryRemoveItem(float itemVolumeCm3)
    {
        if (StoredItemCount == 0) return false;

        CurrentVolumeUsedCm3 = Math.Max(0f, CurrentVolumeUsedCm3 - itemVolumeCm3);
        StoredItemCount--;
        return true;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void UpdateFlapAnimation(bool openDesired, float deltaSec, float flapSpeed = 6.0f)
    {
        if (openDesired)
        {
            FlapOpenRatio01 = Math.Min(1.0f, FlapOpenRatio01 + deltaSec * flapSpeed);
            if (FlapOpenRatio01 >= 0.95f) IsFlapOpen = true;
        }
        else
        {
            FlapOpenRatio01 = Math.Max(0.0f, FlapOpenRatio01 - deltaSec * flapSpeed);
            if (FlapOpenRatio01 <= 0.05f) IsFlapOpen = false;
        }
    }

    public bool Equals(WearablePocketContainer other) =>
        Type == other.Type &&
        StoredItemCount == other.StoredItemCount &&
        Flags == other.Flags &&
        MathF.Abs(FlapOpenRatio01 - other.FlapOpenRatio01) < 0.001f;

    public override bool Equals(object? obj) => obj is WearablePocketContainer other && Equals(other);
    public override int GetHashCode() => HashCode.Combine(Type, StoredItemCount, Flags);
}
