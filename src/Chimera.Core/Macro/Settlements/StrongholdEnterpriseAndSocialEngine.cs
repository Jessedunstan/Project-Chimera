using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Chimera.Core.Macro.Settlements;

public enum EnterpriseKind : byte
{
    Restaurant = 0,
    TailorShop = 1,
    Forge = 2,
}

[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct StrongholdEnterpriseState
{
    public int EnterpriseId;
    public EnterpriseKind Kind;
    public float RoomBeauty01;
    public float RoomWarmthK;
    public int IngredientStockUnits;
    public float RenownStars; // 1.0 .. 5.0
    public float TotalRevenueGold;
    public byte IsOpen;
}

[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct SocialBondRecord
{
    public ulong EntityA;
    public ulong EntityB;
    public float Affinity01;
    public int SharedEventsCount;
    public byte IsCourting;
    public byte IsMarried;
}

/// <summary>
/// Pure C# Stronghold Renovation, Zero-Fake Enterprise Supply Chain &amp; Social/Romance Engine (Pillar 7D / CD-10).
/// Businesses require real ingredient/material stock and room beauty/warmth scoring.
/// Zero Godot references; zero steady-state GC allocations.
/// </summary>
public static class StrongholdEnterpriseAndSocialEngine
{
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float FulfillCustomerOrder(
        ref StrongholdEnterpriseState shop,
        int ingredientsRequired,
        float craftQuality01)
    {
        if (shop.IsOpen == 0 || ingredientsRequired <= 0 || shop.IngredientStockUnits < ingredientsRequired)
        {
            return 0.0f;
        }

        shop.IngredientStockUnits -= ingredientsRequired;

        float warmthScore = Math.Clamp((shop.RoomWarmthK - 275.0f) / 25.0f, 0.0f, 1.0f);
        float quality = Math.Clamp(craftQuality01, 0.0f, 1.0f);
        float beauty = Math.Clamp(shop.RoomBeauty01, 0.0f, 1.0f);

        float composite = (beauty * 0.35f) + (warmthScore * 0.25f) + (quality * 0.40f);
        shop.RenownStars = Math.Clamp(1.0f + composite * 4.0f, 1.0f, 5.0f);

        float revenue = (12.0f + ingredientsRequired * 6.5f) * (0.6f + shop.RenownStars * 0.25f);
        shop.TotalRevenueGold += revenue;
        return revenue;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void StepSocialInteraction(
        ref SocialBondRecord bond,
        float affinityDelta01,
        bool weddingCeremonyPerformed = false)
    {
        bond.Affinity01 = Math.Clamp(bond.Affinity01 + affinityDelta01, 0.0f, 1.0f);
        bond.SharedEventsCount++;

        if (bond.Affinity01 >= 0.65f)
        {
            bond.IsCourting = 1;
        }

        if (weddingCeremonyPerformed && bond.IsCourting != 0 && bond.Affinity01 >= 0.85f)
        {
            bond.IsMarried = 1;
        }
    }
}
