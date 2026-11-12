using System;
using System.Numerics;
using System.Runtime.InteropServices;
using Chimera.Core.Ecology.Kinematics;

namespace Chimera.Core.Ecology.Behavior;

/// <summary>
/// Unmanaged state of a Rain World Scavenger Toll Outpost &amp; Pearl Treasury.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct ScavengerTollOutpostState
{
    public Vector3 OutpostOrigin;
    public float TollPassageRadiusMeters;
    public int TreasuryPearlCount;
    public int StockpiledSpearCount;
    public int StockpiledBombCount;
    public bool IsPassagePaidForCurrentCycle;
    public bool IsKillSquadDispatched;
}

/// <summary>
/// Pure C# Engine for Deep Cavern Scavenger Toll Outposts, Data Pearl Bartering,
/// and King Vulture Pneumatic Harpoon Tether Severing. Zero steady-state heap allocations.
/// </summary>
public sealed class ScavengerTollOutpostAndHarpoonCombatEngine
{
    public ScavengerTollOutpostState Outpost;
    public int TotalPearlTradesCompleted { get; private set; }
    public int TotalHarpoonCablesSevered { get; private set; }

    public ScavengerTollOutpostAndHarpoonCombatEngine(
        Vector3 outpostOrigin,
        float tollRadius = 6.0f,
        int initialPearls = 3,
        int initialSpears = 6,
        int initialBombs = 3)
    {
        Outpost = new ScavengerTollOutpostState
        {
            OutpostOrigin = outpostOrigin,
            TollPassageRadiusMeters = MathF.Max(1.5f, tollRadius),
            TreasuryPearlCount = Math.Max(0, initialPearls),
            StockpiledSpearCount = Math.Max(0, initialSpears),
            StockpiledBombCount = Math.Max(0, initialBombs),
            IsPassagePaidForCurrentCycle = false,
            IsKillSquadDispatched = false
        };
    }

    /// <summary>
    /// Barters a Data Pearl at the Scavenger Toll Outpost:
    /// - Increases TribalKarmaScore by +25.
    /// - Marks passage paid for the current cycle and cancels any active Kill-Squad alert.
    /// - Awards an Explosive Bomb or Rebar Spear from the outpost stockpile.
    /// </summary>
    public bool TryBarterPearlForTool(
        ScavengerTribeAndBallisticsEngine tribe,
        bool requestExplosiveBomb,
        out ScavengerTool awardedTool)
    {
        awardedTool = default;
        if (tribe == null) return false;

        tribe.ReceiveGift(ScavengerTool.CreatePearl());
        Outpost.TreasuryPearlCount++;
        Outpost.IsPassagePaidForCurrentCycle = true;
        Outpost.IsKillSquadDispatched = false;
        TotalPearlTradesCompleted++;

        if (requestExplosiveBomb && Outpost.StockpiledBombCount > 0)
        {
            Outpost.StockpiledBombCount--;
            awardedTool = ScavengerTool.CreateExplosiveBomb();
            return true;
        }

        if (Outpost.StockpiledSpearCount > 0)
        {
            Outpost.StockpiledSpearCount--;
            awardedTool = ScavengerTool.CreateSpear();
            return true;
        }

        awardedTool = ScavengerTool.CreateSpear();
        return true;
    }

    /// <summary>
    /// Evaluates whether a traveler crossing the Scavenger Toll boundary triggers a toll breach &amp; Kill-Squad.
    /// </summary>
    public ScavengerSocialStance EvaluateTollBoundaryPassage(
        ScavengerTribeAndBallisticsEngine tribe,
        Vector3 travelerPosition)
    {
        float dist = Vector3.Distance(Outpost.OutpostOrigin, travelerPosition);
        var stance = tribe.EvaluateStance();

        if (dist <= Outpost.TollPassageRadiusMeters)
        {
            if (Outpost.IsPassagePaidForCurrentCycle || stance == ScavengerSocialStance.TollAllowedAndTrade || stance == ScavengerSocialStance.ChieftainEscort)
            {
                Outpost.IsPassagePaidForCurrentCycle = true;
                return stance;
            }

            // Trespassing through the toll without paying a pearl!
            tribe.RegisterTransgression(isLethalHarm: false);
            Outpost.IsKillSquadDispatched = true;
            return tribe.EvaluateStance();
        }

        return stance;
    }

    /// <summary>
    /// Attempts to sever an embedded King Vulture pneumatic harpoon cable using an edged weapon.
    /// Requires a blade sharpness ratio &gt;= 1.1f.
    /// </summary>
    public bool TrySeverHarpoonCable(
        ref VultureHarpoon harpoon,
        float bladeSharpnessRatio,
        float strikeVelocityMs = 12.0f)
    {
        if (!harpoon.IsFired) return false;
        if (bladeSharpnessRatio < 1.1f || strikeVelocityMs < 3.0f) return false;

        harpoon.IsFired = false;
        harpoon.IsEmbedded = false;
        harpoon.TetheredEntityId = 0;
        harpoon.CableLength = 0.0f;
        harpoon.Velocity = Vector3.Zero;
        TotalHarpoonCablesSevered++;
        return true;
    }
}
