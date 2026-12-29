using System;
using System.Text;
using Godot;
using Chimera.Core.Macro.Economy;
using Chimera.Core.Macro.Items;
using Chimera.Core.Macro.Materials;
using Chimera.Core.MathEngine;
using Chimera.Core.Voxels;
using CoreVoxel = Chimera.Core.Voxels.Voxel;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Wandering mage merchants and rune enchanting in the game. The mages are agents of the market model
/// (<see cref="MarketEconomy"/>, <c>MarketEconomy.Mages.cs</c>); merchants have no body in the game, so a mage shows on the
/// market board of the market where it stays or that it walks to. Chat: <c>/market mage</c> (the nearest mage, its route,
/// its stones and their price, and the <c>/teleport</c> line to its market), <c>/market buy runestone</c> (the existing buy
/// path), <c>/enchant &lt;item&gt;</c> (bladder, torch or shard: the Hero holds still for <see cref="RuneEnchantSettings.EnchantSeconds"/>
/// and sets a carried rune stone into a carried item; the worker writes the backpack). A deep-breath air bladder feeds the
/// breath rule through <see cref="RuneEnchanting.ExtraBreaths"/>, a far-light torch the Hero light range, a lodestone shard the
/// Malachor magnetic buoyancy. The rune is part of the item record: the session file saves the backpack
/// with each item's rune (<c>PlayerSessionFile</c>), so the rune lasts as long as the item.
/// </summary>
public partial class MainWorld
{
    private RuneEnchantSettings _runeSettings = RuneEnchantSettings.Default;
    private volatile float _heroBreathAids; // worker: extra breaths of the carried air bladders; the physics step reads it
    private readonly System.Collections.Concurrent.ConcurrentQueue<SimItemArchetypeId> _pendingEnchants = new();
    private int _enchantsDone; // worker increments; main thread reads it (proof waits)
    private volatile bool _lastEnchantSucceeded;

    // Main thread: the Hero's enchanting action (it holds still while it sets the rune, stepped at fixed 60Hz).
    private SimItemArchetypeId _enchantTarget = SimItemArchetypeId.None;
    private int _enchantTicksLeft;
    private int _enchantColumnX, _enchantColumnZ;

    // Real-voxel Rune Enchanting Table placed near the shrine/shelter.
    private bool _runeTablePlaced;
    private int _runeTableX, _runeTableZ, _runeTableMinY, _runeTableMaxY;
    private SVector3 _runeTableCenter;

    /// <summary>The market of a mage: where it stays, or where it walks to.</summary>
    private static int MageMarket(in MerchantRecord mage) => mage.Destination >= 0 ? mage.Destination : mage.AtMarket;

    /// <summary>
    /// The market where a mage's stones are on sale now: where it stays, or the market that it just left while that market
    /// still has a whole stone; else the market that it walks to (stones go on sale when it arrives).
    /// </summary>
    private static int MageStoneMarket(MarketEconomy e, in MerchantRecord mage) =>
        mage.Destination < 0 || (e.Markets[mage.AtMarket].Alive && e.Stock(mage.AtMarket, MarketGood.RuneStone) >= 1f) ? mage.AtMarket : mage.Destination;

    /// <summary>The active mage whose market is nearest to the Hero, or -1. Under the economy lock.</summary>
    private int NearestMageLocked()
    {
        if (_marketWorld == null) return -1;
        var e = _marketWorld.Economy;
        var hero = _cameraController?.HeroPosition ?? Vector3.Zero;
        int best = -1;
        float bestD = float.MaxValue;
        for (int k = 0; k < e.Merchants.Length; k++)
        {
            var me = e.Merchants[k];
            if (!me.Active || !me.IsMage) continue;
            var r = e.Markets[MageMarket(me)];
            float d = new Vector2(r.X - hero.X, r.Z - hero.Z).Length();
            if (d < bestD) { bestD = d; best = k; }
        }
        return best;
    }

    /// <summary>Where a mage is, what it carries and the rune stone price at its market. Under the economy lock.</summary>
    private static string DescribeMage(MarketEconomy e, int k)
    {
        var me = e.Merchants[k];
        int m = MageMarket(me);
        string where = me.Destination >= 0
            ? $"walks from {e.Markets[me.AtMarket].Name} to {e.Markets[m].Name} (arrives in {Math.Max(0.0, ((double)me.ArriveTick - e.LastTick) / FixedTimeStep.MicroTicksPerSimulationTick):F0} s)"
            : $"stays at {e.Markets[m].Name} ({e.Markets[m].Kind}) for {Math.Max(0.0, ((double)me.ArriveTick + (e.Settings.MageStaySeconds * FixedTimeStep.MicroTicksPerSimulationTick) - e.LastTick) / FixedTimeStep.MicroTicksPerSimulationTick):F0} s more";
        return $"Mage #{k} {where}; it carries {me.CargoUnits:F1} rune stones and has made {me.Trips} journeys. At {e.Markets[m].Name}: {DescribeMarketGood(e, m, MarketGood.RuneStone)}, ceiling {e.PriceCeiling(MarketGood.RuneStone):F0}; water gear stock {e.Stock(m, MarketGood.WaterGear):F0}.";
    }

    /// <summary>Market board line: the mages that stay at market <paramref name="m"/> or walk to it.</summary>
    private static string MageBoardNote(MarketEconomy e, int m)
    {
        var text = new StringBuilder();
        for (int k = 0; k < e.Merchants.Length; k++)
        {
            var me = e.Merchants[k];
            if (!me.Active || !me.IsMage || MageMarket(me) != m) continue;
            text.Append(me.Destination >= 0 ? $" 🔮 A wandering mage (#{k}) walks here with {me.CargoUnits:F0} rune stones." : $" 🔮 A wandering mage (#{k}) stays here and sells rune stones.");
        }
        return text.ToString();
    }

    /// <summary>/market mage: the nearest mage, its route and stones, and the travel line to its market.</summary>
    private void ShowNearestMage()
    {
        string line;
        lock (_economyLock)
        {
            int k = NearestMageLocked();
            if (k < 0)
            {
                var e0 = _marketWorld!.Economy;
                line = $"No wandering mage lives now ({e0.MagesOpened} came and {e0.MagesClosed} went in history). The living markets support one mage for each {e0.Settings.MagePeoplePerMage:F0} people.";
            }
            else
            {
                var e = _marketWorld!.Economy;
                var r = e.Markets[MageStoneMarket(e, e.Merchants[k])];
                var hero = _cameraController?.HeroPosition ?? Vector3.Zero;
                int y = Math.Max(_stratigraphy.GetSurfaceElevation(r.X, r.Z), (int)_config.WaterSeaLevelY) + 1;
                line = $"{DescribeMage(e, k)} Its stones are on sale at {r.Name}, {new Vector2(r.X - hero.X, r.Z - hero.Z).Length():F0} m from you: {DescribeMarketGood(e, MageStoneMarket(e, e.Merchants[k]), MarketGood.RuneStone)}. Travel: /teleport {r.X + 0.5f:F1} {y} {r.Z + 0.5f:F1}. Buy: /market buy runestone. Then: /enchant bladder.";
            }
        }
        _commandChat?.AddLogMessage($"[color=#b39ddb]🔮 Mage:[/color] {line}");
        GD.Print($"[Chimera.Mage] {line}");
    }

    /// <summary>/enchant &lt;item&gt;: the Hero starts to set a carried rune stone into a carried item (it must hold still).</summary>
    private void HandleEnchantCommand(string[] parts)
    {
        string name = parts.Length >= 2 ? parts[1].ToLowerInvariant() : "";
        var target = name is "bladder" or "airbladder" ? SimItemArchetypeId.DiverAirBladder
            : name is "torch" ? SimItemArchetypeId.MinersSafetyTorch
            : name is "shard" or "spire" ? SimItemArchetypeId.ShatteredSpireShard
            : MarketGoods.TryParse(name, out var good) ? MarketGoods.ArchetypeOf(good)
            : SimItemArchetypeRegistry.TryGetDefinition(name, out var def) ? def.ArchetypeId
            : SimItemArchetypeId.None;
        TryStartEnchant(target);
    }

    /// <summary>
    /// Startup (main thread before worker starts): builds a small real-voxel Rune Enchanting Table near the shrine/shelter
    /// out of marble, obsidian, and glowing lapis lazuli voxels (only air cells receive voxels).
    /// </summary>
    private void SetupRuneEnchantTable()
    {
        if (_runeTablePlaced || _voxelWorld == null || _stratigraphy == null) return;
        _runeTableX = Mathf.FloorToInt(_shrinePos.X) + 3;
        _runeTableZ = Mathf.FloorToInt(_shrinePos.Z);
        _runeTableMinY = int.MaxValue;
        _runeTableMaxY = int.MinValue;
        for (int dx = -1; dx <= 1; dx++)
        {
            int x = _runeTableX + dx;
            int baseY = _stratigraphy.GetSurfaceElevation(x, _runeTableZ) + 1;
            PlaceRuneTableVoxel(x, baseY, _runeTableZ, MaterialId.RockMarble, bioluminescence: 0);
            if (dx == 0)
            {
                PlaceRuneTableVoxel(x, baseY + 1, _runeTableZ, MaterialId.GemLapisLazuli, bioluminescence: 96);
            }
            else
            {
                PlaceRuneTableVoxel(x, baseY + 1, _runeTableZ, MaterialId.RockObsidian, bioluminescence: 0);
            }
        }
        _runeTablePlaced = _runeTableMaxY >= _runeTableMinY;
        if (_runeTablePlaced)
        {
            _runeTableCenter = new SVector3(_runeTableX + 0.5f, _runeTableMinY + 0.5f, _runeTableZ + 0.5f);
            _needsRemesh = true;
        }
        GD.Print($"[Chimera.Mage] Rune Enchanting Table: {(_runeTablePlaced ? "built" : "no free cell")} at ({_runeTableX}, {_runeTableMinY}..{_runeTableMaxY}, {_runeTableZ}).");
    }

    private void PlaceRuneTableVoxel(int x, int y, int z, MaterialId material, byte bioluminescence)
    {
        if (!_voxelWorld.GetVoxel(x, y, z).IsAir) return;
        _voxelWorld.SetVoxel(x, y, z, CoreVoxel.CreateArchitectural(material, bioluminescence: bioluminescence));
        _runeTableMinY = System.Math.Min(_runeTableMinY, y);
        _runeTableMaxY = System.Math.Max(_runeTableMaxY, y);
    }

    private bool IsTargetingRuneTable(int vx, int vy, int vz)
    {
        if (!_runeTablePlaced || vz != _runeTableZ || System.Math.Abs(vx - _runeTableX) > 1 || vy < _runeTableMinY || vy > _runeTableMaxY) return false;
        var material = _voxelWorld.GetVoxel(vx, vy, vz).Material;
        return material is MaterialId.RockMarble or MaterialId.RockObsidian or MaterialId.GemLapisLazuli;
    }

    /// <summary>Right click on the Rune Enchanting Table: triggers the same enchanting sequence as <c>/enchant</c>.</summary>
    private bool TryHandleRuneTableInput(VoxelRaycastHit hit)
    {
        if (!IsTargetingRuneTable(hit.VoxelX, hit.VoxelY, hit.VoxelZ)) return false;

        float distance = SVector3.Distance(_heroKinematicBody.Position, _runeTableCenter);
        if (distance > _faithSettings.AltarReachMeters)
        {
            _commandChat?.AddLogMessage($"[color=#b39ddb]🔮 Rune Table:[/color] Move closer to the Rune Enchanting Table ({distance:F1} m away, reach {_faithSettings.AltarReachMeters:F1} m).");
            return true;
        }

        SimItemArchetypeId held = GetActiveHeldSimItemArchetype();
        SimItemArchetypeId target = RuneEnchanting.EffectFor(held) != RuneEnchantment.None
            ? held
            : FindCarriedPlainEnchantableInView();

        if (target == SimItemArchetypeId.None)
        {
            string why = CountBackpackArchetype(SimItemArchetypeId.Runestone) <= 0
                ? "Carry an unenchanted item (DiverAirBladder, MinersSafetyTorch, or ShatteredSpireShard) and a Runestone (/market mage)."
                : "You carry no unenchanted DiverAirBladder, MinersSafetyTorch, or ShatteredSpireShard.";
            _commandChat?.AddLogMessage($"[color=#ffcc80]🔮 Rune Table:[/color] {why}");
            GD.Print($"[Chimera.Mage] Rune Table refused: {why}");
            return true;
        }

        TryStartEnchant(target);
        return true;
    }

    private SimItemArchetypeId FindCarriedPlainEnchantableInView()
    {
        if (HasPlainItemInView(SimItemArchetypeId.DiverAirBladder)) return SimItemArchetypeId.DiverAirBladder;
        if (HasPlainItemInView(SimItemArchetypeId.MinersSafetyTorch)) return SimItemArchetypeId.MinersSafetyTorch;
        if (HasPlainItemInView(SimItemArchetypeId.ShatteredSpireShard)) return SimItemArchetypeId.ShatteredSpireShard;
        return SimItemArchetypeId.None;
    }

    private bool TryStartEnchant(SimItemArchetypeId target)
    {
        if (RuneEnchanting.EffectFor(target) == RuneEnchantment.None)
        {
            _commandChat?.AddLogMessage("[color=#ffcc80]🔮 Enchant:[/color] Name an item that takes a rune: /enchant bladder (Diver Air Bladder: deep breath), /enchant torch (Miner's Safety Torch: far light), /enchant shard (Shattered Spire shard: lodestone).");
            return false;
        }
        if (_enchantTarget != SimItemArchetypeId.None)
        {
            _commandChat?.AddLogMessage("[color=#ffcc80]🔮 Enchant:[/color] You already set a rune. Hold still until it is done.");
            return false;
        }
        // The published backpack copy says if the Hero carries both; the worker checks again when it writes the backpack.
        bool stone = CountBackpackArchetype(SimItemArchetypeId.Runestone) > 0, item = HasPlainItemInView(target);
        if (!stone || !item)
        {
            string why = !stone ? "You carry no rune stone. Buy one where a wandering mage sells them (/market mage)." : $"You carry no {target} without a rune.";
            _commandChat?.AddLogMessage($"[color=#ffcc80]🔮 Enchant:[/color] {why}");
            GD.Print($"[Chimera.Mage] Enchant refused: {why}");
            return false;
        }
        var hero = _cameraController?.HeroPosition ?? Vector3.Zero;
        _enchantTarget = target;
        _enchantTicksLeft = Math.Max(1, (int)MathF.Ceiling(_runeSettings.EnchantSeconds * 60f));
        _enchantColumnX = (int)MathF.Floor(hero.X);
        _enchantColumnZ = (int)MathF.Floor(hero.Z);
        string start = $"You cut the rune into the {target} with the rune stone. Hold still for {_runeSettings.EnchantSeconds:F0} s.";
        _commandChat?.AddLogMessage($"[color=#b39ddb]🔮 Enchant:[/color] {start}");
        GD.Print($"[Chimera.Mage] Enchant started: {start}");
        return true;
    }

    private bool HasPlainItemInView(SimItemArchetypeId target)
    {
        var view = _heroBackpackView;
        if (view == null) return false;
        for (int i = 0; i < view.Capacity; i++)
        {
            if (view.IsSlotOccupied(i) && view.GetSlot(i).Archetype == target && view.GetSlot(i).Enchantment == RuneEnchantment.None) return true;
        }
        return false;
    }

    /// <summary>Main thread, each 60Hz physics tick: the enchanting action. A step off the voxel column where it started stops it.</summary>
    private void StepHeroEnchantingTick()
    {
        if (_enchantTarget == SimItemArchetypeId.None) return;
        var hero = _cameraController?.HeroPosition ?? Vector3.Zero;
        if ((int)MathF.Floor(hero.X) != _enchantColumnX || (int)MathF.Floor(hero.Z) != _enchantColumnZ)
        {
            _commandChat?.AddLogMessage("[color=#ffcc80]🔮 Enchant:[/color] You moved: the rune is not set. The stone is still in your backpack.");
            GD.Print("[Chimera.Mage] Enchant stopped: the Hero moved.");
            _enchantTarget = SimItemArchetypeId.None;
            return;
        }
        _enchantTicksLeft--;
        if (_enchantTicksLeft > 0) return;
        _pendingEnchants.Enqueue(_enchantTarget);
        _enchantTarget = SimItemArchetypeId.None;
    }

    /// <summary>Simulation worker: sets the rune (the stone is used up) and recounts the breath of the air bladders.</summary>
    private void StepHeroEnchants()
    {
        while (_pendingEnchants.TryDequeue(out var target))
        {
            if (_heroBackpack == null) continue;
            bool done = RuneEnchanting.TryEnchant(_heroBackpack, target, out _);
            _lastEnchantSucceeded = done;
            CountHeroAirBladders();
            string line = done
                ? $"The rune glows in the {target}: {RuneEnchanting.EffectFor(target)}. {DescribeRuneEffect(RuneEnchanting.EffectFor(target))}"
                : $"The rune is not set: the backpack has no rune stone or no {target} without a rune now.";
            _commandChat?.AddLogMessage($"[color=#b39ddb]🔮 Enchant:[/color] {line}");
            GD.Print($"[Chimera.Mage] Enchant {(done ? "done" : "failed")}: {line}");
            System.Threading.Interlocked.Increment(ref _enchantsDone);
        }
    }

    /// <summary>Simulation worker: what the new rune does, with the numbers of its rule.</summary>
    private string DescribeRuneEffect(RuneEnchantment effect) => effect switch
    {
        RuneEnchantment.DeepBreath => $"Your air bladders now hold {_heroBreathAids:F1} extra breaths (a plain bladder holds 1; this one {_runeSettings.DeepBreathFactor:F1}).",
        RuneEnchantment.FarLight => $"The light that you carry now reaches {_runeSettings.FarLightFactor:F1} times as far.",
        RuneEnchantment.Lodestone => $"Your Malachor V pulls like {RuneEnchanting.MalachorLiftKg(_heroBackpack!, _runeSettings.LodestoneFactor):F2} kg of plain shards; it still weighs {RuneEnchanting.MalachorMassKg(_heroBackpack!):F2} kg.",
        _ => ""
    };

    /// <summary>Start-up log: builds the Rune Enchanting Table and logs the mage sliders and mages of the present day.</summary>
    private void LogMagesAtStart(MarketWorld world)
    {
        SetupRuneEnchantTable();
        var e = world.Economy;
        var s = e.Settings;
        GD.Print($"[Chimera.Mage] Sliders 1124-1131: one mage for {s.MagePeoplePerMage} people, {s.MageStonesPerYear} stones a year, stay {s.MageStaySeconds} s, need {s.RuneStoneNeedPerPerson} stones per person a year, deep breath x{_runeSettings.DeepBreathFactor}, enchant {_runeSettings.EnchantSeconds} s, far light x{_runeSettings.FarLightFactor}, lodestone x{_runeSettings.LodestoneFactor}. Rune stone cost {MarketGoods.UnitCost(MarketGood.RuneStone):F1}, ceiling {e.PriceCeiling(MarketGood.RuneStone):F1}.");
        GD.Print($"[Chimera.Mage] {e.MageCount} wandering mage(s) at the present day ({e.MagesOpened} opened, {e.MagesClosed} closed in history).");
        for (int k = 0; k < e.Merchants.Length; k++)
        {
            if (e.Merchants[k].Active && e.Merchants[k].IsMage) GD.Print($"[Chimera.Mage] {DescribeMage(e, k)}");
        }
    }
}
