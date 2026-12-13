using System;
using Chimera.Core.MathEngine;

namespace Chimera.Core.Macro.Economy;

public enum MarketBodyKind : byte
{
    /// <summary>A merchant at its home market, behind the counter of its voxel store.</summary>
    Storekeeper = 0,
    /// <summary>A wandering mage: at the market where it stays, or on the straight road to the next one.</summary>
    Mage = 1
}

/// <summary>Where one merchant body stands (world metres, feet), and the market it belongs to (where a trade near it goes).</summary>
public readonly record struct MarketBody(int Merchant, MarketBodyKind Kind, int Market, int Store, float X, float Y, float Z, float YawRad, bool Walking);

/// <summary>
/// The bodies of the market model in the world. A body exists only while the model puts the merchant there: a storekeeper while
/// the merchant is at its home market and its store is built (a merchant on a trip leaves the store empty); a mage while it
/// stays at a market, or on the road between its markets (a mage that walks on is gone from the old market). The caller
/// draws them; this rule only reads the model. No heap allocation.
/// </summary>
public static class MarketBodies
{
    /// <summary>
    /// Writes the bodies at economy tick <paramref name="now"/> into <paramref name="into"/> and returns the count (at most its
    /// length). <paramref name="standY"/>: the feet height of a market or road column (x, z).
    /// </summary>
    public static int Collect(MarketEconomy economy, MerchantStoreRegistry? stores, ulong now, Func<int, int, int> standY, Span<MarketBody> into)
    {
        ArgumentNullException.ThrowIfNull(economy);
        ArgumentNullException.ThrowIfNull(standY);
        int n = 0;
        var merchants = economy.Merchants;
        if (stores != null)
        {
            for (int i = 0; i < stores.Capacity && n < into.Length; i++)
            {
                if (!stores.IsActive(i) || stores.IsUnderConstruction(i)) continue;
                int k = stores.MerchantOf(i);
                var me = merchants[k];
                if (!me.Active || me.IsMage || me.Destination >= 0 || me.AtMarket != stores.MarketOf(i) || HasBody(into[..n], k)) continue;
                var p = stores.Plan(i);
                // The merchant looks toward the counter and the door.
                into[n++] = new MarketBody(k, MarketBodyKind.Storekeeper, stores.MarketOf(i), i, p.KeeperX + 0.5f, p.FloorY + 1, p.KeeperZ + 0.5f,
                    MathF.Atan2(-p.DoorOutX, -p.DoorOutZ), Walking: false);
            }
        }
        var markets = economy.Markets;
        for (int k = 0; k < merchants.Length && n < into.Length; k++)
        {
            var me = merchants[k];
            if (!me.Active || !me.IsMage) continue;
            var from = markets[me.AtMarket];
            if (me.Destination < 0)
            {
                into[n++] = new MarketBody(k, MarketBodyKind.Mage, me.AtMarket, -1, from.X + 0.5f, standY(from.X, from.Z), from.Z + 0.5f, 0f, Walking: false);
                continue;
            }
            // On the road: the share of the trip done, from the travel time of the model (distance / speed).
            var to = markets[me.Destination];
            double travel = Math.Ceiling(economy.DistanceBetween(me.AtMarket, me.Destination) / MathF.Max(0.01f, economy.Settings.MerchantTravelSpeed) * FixedTimeStep.MicroTicksPerSimulationTick);
            double left = me.ArriveTick > now ? me.ArriveTick - now : 0.0;
            float done = travel <= 0.0 ? 1f : (float)Math.Clamp(1.0 - (left / travel), 0.0, 1.0);
            float x = from.X + ((to.X - from.X) * done), z = from.Z + ((to.Z - from.Z) * done);
            into[n++] = new MarketBody(k, MarketBodyKind.Mage, me.Destination, -1, x + 0.5f, standY((int)MathF.Floor(x), (int)MathF.Floor(z)), z + 0.5f,
                MathF.Atan2(-(to.X - from.X), -(to.Z - from.Z)), Walking: true);
        }
        return n;
    }

    private static bool HasBody(ReadOnlySpan<MarketBody> bodies, int merchant)
    {
        foreach (var b in bodies) if (b.Merchant == merchant) return true;
        return false;
    }
}
