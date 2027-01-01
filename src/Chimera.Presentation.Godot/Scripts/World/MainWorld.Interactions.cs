using Godot;
using Chimera.Core.Macro.Brewing;
using Chimera.Core.Macro.Diplomacy;
using Chimera.Core.Macro.Economy;
using Chimera.Core.Macro.History;
using Chimera.Core.Macro.Hydrology;
using Chimera.Core.Macro.Items;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Macro.Minecarts;
using Chimera.Core.Voxels;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Hero interactions with stations and objects: forge, furnace, alembic, trade depot, sluice, crops, ale, gas mask, tincture, containers, gears, hoist, minecart, dark slab.
/// </summary>
public partial class MainWorld
{
    private bool IsTargetingNecromancerDeathSlab(int vx, int vy, int vz, out NecromancerSpireRecord matchedSpire)
    {
        var spires = _chronicleGenerator.Spires;
        for (int i = 0; i < spires.Length; i++)
        {
            ref readonly var s = ref spires[i];
            // Lectern/pedestal is located at (LocationX, LocationY + 10, LocationZ)
            if (Math.Abs(vx - s.LocationX) <= 1 &&
                Math.Abs(vy - (s.LocationY + 10)) <= 1 &&
                Math.Abs(vz - s.LocationZ) <= 1)
            {
                matchedSpire = s;
                return true;
            }
        }
        matchedSpire = default;
        return false;
    }

    private void TriggerReadDarkSlab(in NecromancerSpireRecord spire)
    {
        _heroArm?.TriggerSwing(0.25f);
        _lastMiningFeedback = $"Deciphered Necromantic Slab: '{spire.DeathSlabName}'";
        _commandChat?.AddLogMessage($"[color=#e040fb]📖 You read the dark obsidian slab: '{spire.DeathSlabName}'[/color]");
        _commandChat?.AddLogMessage($"[color=#ea80fc]Inscribed in Year {spire.YearErected} by {spire.NecromancerName} at {spire.TowerName}:[/color]");
        _commandChat?.AddLogMessage($"[color=#b388ff]\"He who deciphers the obsidian cipher shall command the pale vessels of bone, transcending mortality.\"[/color]");
        PlaySpeechAudioForBubble($"You decipher the dark obsidian slab titled {spire.DeathSlabName}, penned by {spire.NecromancerName}.", "Insult");
    }

    private void TriggerForgeHearthInteraction()
    {
        _cameraController.TriggerHeroActionSwing();
        _heroArm?.TriggerSwing(0.20f);
        _placementAudioPlayer?.Play();

        if (_forgeStation.HasActiveWorkpiece == 0)
        {
            _forgeStation.TryPlaceIngot(MaterialId.MetalSteel, massKg: 3.5f, initialTempK: 293.15f);
            _lastMiningFeedback = "[FORGE] Placed Steel Ingot into Glowing Hearth (Heating towards 1,420K)...";
            _commandChat?.AddLogMessage("[color=#ff7043]🔥 Placed Steel Ingot into Forge Hearth![/color] Heating to austenitic malleable state (>1,150K).");
        }
        else
        {
            _forgeStation.HeatWorkpiece(dt: 2.5f);
            string malState = _forgeStation.ActiveWorkpiece.IsMalleable ? "Austenitic Malleable (>1150K)" : "Warming up";
            _lastMiningFeedback = $"[FORGE] Heated Workpiece to {_forgeStation.ActiveWorkpiece.TemperatureKelvin:F0}K ({malState})";
            _commandChat?.AddLogMessage($"[color=#ffa726]🔥 Hearth Heat:[/color] {_forgeStation.ActiveWorkpiece.TemperatureKelvin:F0}K ({malState}). Ready for anvil.");
        }
    }

    private void TriggerForgeQuenchInteraction()
    {
        _cameraController.TriggerHeroActionSwing();
        _heroArm?.TriggerSwing(0.20f);
        _placementAudioPlayer?.Play();

        if (_forgeStation.HasActiveWorkpiece != 0)
        {
            float steamKg = _forgeStation.QuenchWorkpiece();
            _lastMiningFeedback = $"[FORGE] Quenched workpiece in Water Trough! Vaporized {steamKg * 1000f:F1}g steam. Hardness: {_forgeStation.ActiveWorkpiece.HardnessRockwellC:F0} HRC.";
            _commandChat?.AddLogMessage($"[color=#4fc3f7]💧 Water Quench![/color] Vaporized {steamKg * 1000f:F1}g steam plume. Hardened to [b]{_forgeStation.ActiveWorkpiece.HardnessRockwellC:F0} HRC Martensite[/b]!");
        }
        else
        {
            _lastMiningFeedback = "[FORGE] Quench trough is ready (Cool mountain water). No workpiece to quench.";
            _commandChat?.AddLogMessage("[color=#81d4fa]💧 Quench Trough:[/color] Ready with cool water. Shape a blank on anvil first.");
        }
    }

    private void TriggerForgeAnvilStrike(in VoxelRaycastHit hit)
    {
        _cameraController.TriggerHeroActionSwing();
        _heroArm?.TriggerSwing(0.24f);

        HeroHealthView().CalculateCapacities(out float cons, out _, out float manip, out _, out _, out _, out _, out _);
        float workSpeed = GetHeroWorkSpeedMultiplier();
        var (_, toolStriker, _, _, _, _) = GetActiveStriker(workSpeed);

        var hitNormal = new Vector3(hit.Normal.X, hit.Normal.Y, hit.Normal.Z);

        if (_forgeStation.HasActiveWorkpiece == 0)
        {
            _lastMiningFeedback = "Anvil is empty! Place a heated steel ingot from the Forge Hearth onto the anvil.";
            _commandChat?.AddLogMessage("[color=#ffb74d]⚒ Anvil is empty![/color] Heat a steel ingot at the Forge Hearth first.");
            _miningOverlay?.TriggerStrike(hit.VoxelX, hit.VoxelY, hit.VoxelZ, hitNormal, MaterialId.MetalIron, 0.0f, 63, DfStrikeResultType.Deflected);
            _placementAudioPlayer?.Play();
            _heroStrikeCooldownTimer = 0.25f;
            return;
        }

        bool struck = _forgeStation.StrikeWorkpiece(in toolStriker, WorkpieceShape.PickaxeHeadBlank, out bool shaped);
        _miningOverlay?.TriggerStrike(hit.VoxelX, hit.VoxelY, hit.VoxelZ, hitNormal, MaterialId.MetalIron, _forgeStation.ActiveWorkpiece.PlasticDeformationProgress, 63, struck ? DfStrikeResultType.PlasticDeformation : DfStrikeResultType.Deflected);
        _placementAudioPlayer?.Play();

        if (struck)
        {
            if (shaped)
            {
                _lastMiningFeedback = "FORGED! Finished shaping Pickaxe Head Blank! Now quench in bronze water trough to harden.";
                _commandChat?.AddLogMessage("[color=#ffd700]⚒ SHAPING COMPLETE![/color] Forged raw ingot into [b]Pickaxe Head Blank[/b]! Quench in bronze water trough.");
            }
            else
            {
                _lastMiningFeedback = $"Hammer struck hot metal! Shaping progress: {_forgeStation.ActiveWorkpiece.PlasticDeformationProgress * 100:F0}% (Temp: {_forgeStation.ActiveWorkpiece.TemperatureKelvin:F0}K)";
                _commandChat?.AddLogMessage($"[color=#ff9800]⚒ Hammer strike:[/color] {_forgeStation.ActiveWorkpiece.PlasticDeformationProgress * 100:F0}% plastic deformation.");
            }
        }
        else
        {
            _lastMiningFeedback = $"Hammer deflected! Metal is too cold to deform ({_forgeStation.ActiveWorkpiece.TemperatureKelvin:F0}K < 1,150K). Reheat at forge hearth.";
            _commandChat?.AddLogMessage($"[color=#ef5350]⚠ Hammer deflected![/color] Metal too cold ({_forgeStation.ActiveWorkpiece.TemperatureKelvin:F0}K). Heat at hearth.");
        }

        _heroStrikeCooldownTimer = 0.22f;
    }

    private void TriggerAnvilReforge()
    {
        _cameraController.TriggerHeroActionSwing();
        _heroArm?.TriggerSwing(0.24f);

        int idx = Math.Clamp(_activeHotbarSlot - 1, 0, 3);
        lock (_hotbarLock)
        {
            if (_metalIngotInventory > 0)
            {
                if (_hotbarSlots[idx].CurrentGeometry.MassKg < _hotbarSlots[idx].PristineGeometry.MassKg - 0.0001f)
                {
                    _metalIngotInventory--;
                    float priorMass = _hotbarSlots[idx].CurrentGeometry.MassKg;
                    _hotbarSlots[idx].ReforgeAtAnvil();
                    _lastMiningFeedback = $"Reforged [{_activeHotbarSlot}] {_hotbarSlots[idx].Name} at In-World Anvil! Mass restored ({priorMass:F3}kg -> {_hotbarSlots[idx].PristineGeometry.MassKg:F2}kg). Ingots remaining: {_metalIngotInventory}";
                    _miningOverlay?.TriggerStrike(0, 0, 0, Vector3.Up, MaterialId.MetalIron, 0.0f, 63, DfStrikeResultType.PlasticDeformation);
                    _commandChat?.AddLogMessage($"[color=#ffd700]⚒ Reforged {_hotbarSlots[idx].Name} at In-World Anvil![/color] Consumed 1 metal ingot. Remaining: {_metalIngotInventory}");
                    GD.Print($"[Chimera.Metallurgy] Reforged {_hotbarSlots[idx].Name} at Anvil. 1 ingot consumed. Remaining: {_metalIngotInventory}");
                }
                else
                {
                    _lastMiningFeedback = $"In-World Anvil: [{_activeHotbarSlot}] {_hotbarSlots[idx].Name} is already at full pristine mass ({_hotbarSlots[idx].PristineGeometry.MassKg:F2}kg).";
                    _commandChat?.AddLogMessage($"[color=#90caf9]ℹ Anvil check:[/color] {_hotbarSlots[idx].Name} is pristine.");
                }
            }
            else
            {
                _lastMiningFeedback = "In-World Anvil Reforge failed: No refined metal ingots available! Smelt ore or trade with caravans.";
                _commandChat?.AddLogMessage($"[color=#ff5252]⚠ Anvil Reforge failed:[/color] No metal ingots in inventory!");
            }
        }
    }

    private void TriggerGrindstoneHoning()
    {
        if (TryInteractPhase4Workstation(_forgeStation.GrindstoneX, _forgeStation.GrindstoneY, _forgeStation.GrindstoneZ)) return;
        _cameraController.TriggerHeroActionSwing();
        _heroArm?.TriggerSwing(0.20f);

        if (_forgeStation.HasActiveWorkpiece != 0 && _forgeStation.ActiveWorkpiece.IsQuenched != 0)
        {
            bool finished = false;
            for (int i = 0; i < 60; i++)
            {
                _forgeStation.HoneWorkpiece(1.0f / 60.0f, out finished);
            }
            _miningOverlay?.TriggerStrike(0, 0, 0, Vector3.Up, MaterialId.RockSandstone, 0.0f, 63, DfStrikeResultType.PlasticDeformation);
            _placementAudioPlayer?.Play();

            if (finished)
            {
                _lastMiningFeedback = $"[FORGE] HONING COMPLETE! Finished Dwarven Pickaxe! (Contact Area: {_forgeStation.ActiveWorkpiece.ContactAreaMm2:F1}mm², Sharpness: {_forgeStation.ActiveWorkpiece.SharpnessRatio:F2})";
                _commandChat?.AddLogMessage($"[color=#ffd700]✨ MASTERWORK FORGED![/color] Finished [b]Dwarven Pickaxe[/b] honed to razor sharpness ({_forgeStation.ActiveWorkpiece.SharpnessRatio:F2})!");
            }
            else
            {
                _lastMiningFeedback = $"[FORGE] Honing workpiece edge on grindstone (Area: {_forgeStation.ActiveWorkpiece.ContactAreaMm2:F1}mm², Sharpness: {_forgeStation.ActiveWorkpiece.SharpnessRatio:F2})";
                _commandChat?.AddLogMessage($"[color=#81d4fa]🔪 Honing:[/color] Tip area narrowed to {_forgeStation.ActiveWorkpiece.ContactAreaMm2:F1}mm².");
            }
            return;
        }

        int idx = Math.Clamp(_activeHotbarSlot - 1, 0, 3);
        lock (_hotbarLock)
        {
            float massLostGrams = _hotbarSlots[idx].HoneSharpness();
            float massPct = (_hotbarSlots[idx].CurrentGeometry.MassKg / _hotbarSlots[idx].PristineGeometry.MassKg) * 100.0f;
            _lastMiningFeedback = $"Honed [{_activeHotbarSlot}] {_hotbarSlots[idx].Name} on In-World Grindstone! Edge restored (S={_hotbarSlots[idx].PristineGeometry.SharpnessRatio:F2}), head eroded by -{massLostGrams:F2}g (Mass: {massPct:F1}%)";
            _miningOverlay?.TriggerStrike(0, 0, 0, Vector3.Up, MaterialId.RockSandstone, 0.0f, 63, DfStrikeResultType.PlasticDeformation);
            _commandChat?.AddLogMessage($"[color=#81d4fa]🔪 Honed {_hotbarSlots[idx].Name} on Grindstone![/color] Sharpness restored (S={_hotbarSlots[idx].PristineGeometry.SharpnessRatio:F2}). Mass: {massPct:F1}%.");
        }
        GD.Print($"[Chimera.Tool] Honed {_hotbarSlots[idx].Name} on Grindstone. Mass is now {_hotbarSlots[idx].CurrentGeometry.MassKg:F4} kg (Sharpness: {_hotbarSlots[idx].CurrentGeometry.SharpnessRatio:F2}).");
    }

    private void TriggerFurnaceCrucibleInteraction()
    {
        if (TryInteractPhase4Workstation(_blastFurnaceStation.CrucibleX, _blastFurnaceStation.CrucibleY, _blastFurnaceStation.CrucibleZ)) return;
        _cameraController.TriggerHeroActionSwing();
        _heroArm?.TriggerSwing(0.20f);
        _placementAudioPlayer?.Play();

        bool charged = _blastFurnaceStation.TryChargeHopper(fuelKg: 6.0f, oreKg: 12.0f, fluxKg: 4.0f, MaterialId.OreHematite, MaterialId.RockLimestone);
        if (charged)
        {
            _lastMiningFeedback = "[BLAST FURNACE] Charged hopper with 12kg Hematite Ore, 6kg Coal & 4kg Limestone Flux!";
            _commandChat?.AddLogMessage("[color=#ff7043]🌋 Blast Furnace Charged![/color] Loaded 12kg Hematite, 6kg Coal & 4kg Limestone. Pump bellows to ignite blast!");
        }
        else
        {
            var s = _blastFurnaceStation.State;
            _lastMiningFeedback = $"[BLAST FURNACE] Crucible burning at {s.TemperatureKelvin:F0}K ({s.Stage}). Molten metal: {s.MoltenMetalMassKg:F1}kg.";
            _commandChat?.AddLogMessage($"[color=#ffa726]🔥 Blast Furnace Status:[/color] Temp {s.TemperatureKelvin:F0}K, Stage: {s.Stage}, Molten metal: {s.MoltenMetalMassKg:F1}kg ({s.CarbonPercentage:F2}% C).");
        }
    }

    private void TriggerFurnaceBellowsInteraction()
    {
        _cameraController.TriggerHeroActionSwing();
        _heroArm?.TriggerSwing(0.18f);
        _placementAudioPlayer?.Play();

        _blastFurnaceStation.PumpBellows(effort: 1.0f);
        var s = _blastFurnaceStation.State;
        _lastMiningFeedback = $"[BELLOWS] Pumped forced air blast! Airflow: {s.BellowsAirflowM3S:F2} m³/s | Temp: {s.TemperatureKelvin:F0}K";
        _commandChat?.AddLogMessage($"[color=#81d4fa]💨 Forced Air Blast![/color] Bellows pumped ({s.BellowsAirflowM3S:F2} m³/s). Core temperature rising to [b]{s.TemperatureKelvin:F0}K[/b]!");
    }

    private void TriggerFurnaceTapInteraction()
    {
        _cameraController.TriggerHeroActionSwing();
        _heroArm?.TriggerSwing(0.22f);
        _placementAudioPlayer?.Play();

        if (_blastFurnaceStation.State.MoltenSlagMassKg > 0.5f && _blastFurnaceStation.State.SlagTapped == 0)
        {
            float slag = _blastFurnaceStation.TapSlag();
            _lastMiningFeedback = $"[TAP-HOLE] Tapped upper slag notch! Drained {slag:F1}kg glassy calcium silicate slag.";
            _commandChat?.AddLogMessage($"[color=#a1887f]🪨 Slag Tapped![/color] Drained {slag:F1}kg molten calcium silicate slag.");
            return;
        }

        int cast = _blastFurnaceStation.TapMetalToMolds();
        if (cast > 0)
        {
            _lastMiningFeedback = $"[TAP-HOLE] Tapped {cast}x cast metal ingots ({_blastFurnaceStation.CastIngotMetal}) into sand molds!";
            _commandChat?.AddLogMessage($"[color=#ffd700]✨ Tapped Molten Metal![/color] Poured {cast}x cast [b]{_blastFurnaceStation.CastIngotMetal}[/b] ingots into sand molds!");
        }
        else
        {
            _lastMiningFeedback = $"[TAP-HOLE] Crucible has {_blastFurnaceStation.State.MoltenMetalMassKg:F1}kg molten metal (needs >= 3.0kg to tap an ingot).";
            _commandChat?.AddLogMessage($"[color=#ef5350]⚠ Tap failed:[/color] Insufficient molten metal ({_blastFurnaceStation.State.MoltenMetalMassKg:F1}kg). Pump bellows to melt more ore!");
        }
    }

    private void TriggerFurnaceMoldBedInteraction()
    {
        _cameraController.TriggerHeroActionSwing();
        _heroArm?.TriggerSwing(0.20f);
        _placementAudioPlayer?.Play();

        if (_blastFurnaceStation.TryCollectCastIngot(out MaterialId metal))
        {
            _metalIngotInventory++;
            _lastMiningFeedback = $"[SAND MOLDS] Harvested cast {metal} ingot! Total ingots: {_metalIngotInventory}";
            _commandChat?.AddLogMessage($"[color=#69f0ae]📦 Harvested Ingot![/color] Collected solid cast [b]{metal}[/b] ingot. Inventory: {_metalIngotInventory} ingots.");
        }
        else
        {
            _lastMiningFeedback = "[SAND MOLDS] Sand ingot casting bed is empty. Tap molten metal from furnace first.";
            _commandChat?.AddLogMessage("[color=#90caf9]ℹ Sand Molds:[/color] No cast ingots available to collect.");
        }
    }

    private void TriggerAlembicRetortInteraction()
    {
        _cameraController.TriggerHeroActionSwing();
        _heroArm?.TriggerSwing(0.20f);
        _placementAudioPlayer?.Play();

        // The main thread owns the alembic: check it first, so no crop leaves the backpack for a busy retort.
        if (_alembicStation.Stage != AlembicStage.Idle && _alembicStation.Stage != AlembicStage.ReadyToDraw)
        {
            ShowAlembicBusy();
            return;
        }
        // The worker owns the backpack: it takes the first Plump Helmet or Cave Wheat; ContinueAlembicRetortLoad goes on.
        if (!_heroInventoryCommands.EnqueueTakeFirstOf(InventoryTagAlembicRetortCrop, SimItemArchetypeId.PlumpHelmetMushroom, SimItemArchetypeId.CaveWheatSheaf))
        {
            ShowHeroInventoryBusy();
        }
    }

    private void ShowAlembicBusy()
    {
        _lastMiningFeedback = $"[ALEMBIC RETORT] Retort currently active ({_alembicStation.Stage}). Progress: {(_alembicStation.Stage == AlembicStage.Distilling ? _alembicStation.DistillationProgress : _alembicStation.FermentationProgress) * 100f:F0}%.";
        _commandChat?.AddLogMessage($"[color=#90caf9]ℹ Alembic Status:[/color] Stage: {_alembicStation.Stage}, Temp: {_alembicStation.TemperatureUrist:F0}°U.");
    }

    /// <summary>Main thread: the second half of <see cref="TriggerAlembicRetortInteraction"/>, when the take result arrives.</summary>
    private void ContinueAlembicRetortLoad(in HeroInventoryResult take)
    {
        SimItemArchetypeId cropToBrew = take.Done ? take.Item.Archetype : SimItemArchetypeId.None;
        if (cropToBrew == SimItemArchetypeId.None)
        {
            _lastMiningFeedback = "[ALEMBIC RETORT] No brewable crop in backpack! Harvest Plump Helmets or Cave Wheat first.";
            _commandChat?.AddLogMessage("[color=#ffab40]🏺 Alembic Empty:[/color] Gather Plump Helmets or Cave Wheat into your backpack before loading the retort.");
            return;
        }

        bool loaded = _alembicStation.TryAddMash(cropToBrew, units: 2);
        if (loaded)
        {
            string brewTarget = _alembicStation.OutputDrink.ToString();
            _lastMiningFeedback = $"[ALEMBIC RETORT] Loaded 2x {cropToBrew} mash into retort! Brewing target: {brewTarget}.";
            _commandChat?.AddLogMessage($"[color=#ce93d8]🏺 Alembic Loaded![/color] Added 2x [b]{cropToBrew}[/b] mash into copper retort. Fermenting into [b]{brewTarget}[/b]!");
        }
        else
        {
            // Last resort (the stage is checked before the take): give the crop back. A refused return says "lost".
            if (!_heroInventoryCommands.EnqueueInsert(InventoryTagCropReturned, take.Item))
                _commandChat?.AddLogMessage($"[color=#ffab40]🎒 Backpack busy:[/color] {take.Item.Archetype} could not go back and is lost.");
            ShowAlembicBusy();
        }
    }

    private void TriggerAlembicHearthInteraction()
    {
        _cameraController.TriggerHeroActionSwing();
        _heroArm?.TriggerSwing(0.18f);
        _placementAudioPlayer?.Play();

        _alembicStation.StokeRunicHearth(fuelSeconds: 600.0f);
        _lastMiningFeedback = $"[RUNIC HEARTH] Stoked runic thermal embers! Temp: {_alembicStation.TemperatureUrist:F0}°U (Distillation Target: {DwarvenAlembicStation.DistillationTempUrist:F0}°U).";
        _commandChat?.AddLogMessage($"[color=#ffab40]🔥 Runic Hearth Stoked![/color] Thermal power rising to [b]{_alembicStation.TemperatureUrist:F0}°U[/b]. Distillation empowered!");
    }

    private void TriggerAlembicCondenserInteraction()
    {
        _cameraController.TriggerHeroActionSwing();
        _heroArm?.TriggerSwing(0.15f);
        _placementAudioPlayer?.Play();

        float eff = Math.Clamp((_alembicStation.TemperatureUrist - 10200.0f) / 200.0f, 0.1f, 1.5f);
        _lastMiningFeedback = $"[CONDENSER COIL] Granite cooling basin chilling vapor! Distillation efficiency: {eff * 100f:F0}%.";
        _commandChat?.AddLogMessage($"[color=#80deea]❄ Condenser Coil:[/color] Distillation progress: {_alembicStation.DistillationProgress * 100f:F0}%. Vapor liquefying into collection cask.");
    }

    private void TriggerAlembicVatInteraction()
    {
        _cameraController.TriggerHeroActionSwing();
        _heroArm?.TriggerSwing(0.20f);
        _placementAudioPlayer?.Play();

        if (_alembicStation.Stage == AlembicStage.ReadyToDraw && !_heroInventoryCommands.HasRoomFor(_alembicStation.OutputDrinkUnits))
        {
            ShowHeroInventoryBusy(); // the cask keeps its drinks
            return;
        }
        if (_alembicStation.TryDrawDrink(out var drink, out int drinkUnits, out int seedUnits))
        {
            for (int i = 0; i < drinkUnits; i++)
            {
                var drinkItem = SimItemOwnershipEngine.CreateInstance(drink, quality: SimItemQuality.Standard);
                _heroInventoryCommands.EnqueueInsert(InventoryTagAlembicDrink, in drinkItem); // the worker owns the backpack
            }

            _lastMiningFeedback = $"[AGING CASK] Drew {drinkUnits}x {drink} ({seedUnits} spent seeds composted)!";
            _commandChat?.AddLogMessage($"[color=#ffd700]🍺 Brew Harvested![/color] Poured {drinkUnits}x [b]{drink}[/b] into flagons!");
        }
        else
        {
            string progressStr = _alembicStation.Stage switch
            {
                AlembicStage.Fermenting => $"Fermenting ({_alembicStation.FermentationProgress * 100f:F0}%)",
                AlembicStage.Distilling => $"Distilling ({_alembicStation.DistillationProgress * 100f:F0}%)",
                _ => _alembicStation.Stage.ToString()
            };
            _lastMiningFeedback = $"[AGING CASK] Fermentation in progress ({progressStr}). Add mash or stoke hearth!";
            _commandChat?.AddLogMessage($"[color=#90caf9]ℹ Aging Cask:[/color] Brewing in progress ({progressStr}). Needs to reach 100% to draw.");
        }
    }

    private readonly System.Collections.Concurrent.ConcurrentQueue<SimItemArchetypeId> _pendingTradeOffers = new();      // main thread -> worker: take one from the backpack
    private readonly System.Collections.Concurrent.ConcurrentQueue<SimItemInstanceRecord> _pendingTradeOffersTaken = new(); // worker -> main thread: the item left the backpack
    private readonly System.Collections.Concurrent.ConcurrentQueue<SimItemInstanceRecord> _pendingBackpackReturns = new();  // main thread -> worker: a refused offer goes back

    /// <summary>
    /// Main thread: right click on the depot (<paramref name="offeredOnPurpose"/> false) or /trade offer (true).
    /// A taboo item is offered only on purpose. The worker takes the item from the backpack; then the trade runs here.
    /// </summary>
    private void TriggerTradeDepotInteraction(bool offeredOnPurpose = false)
    {
        var held = GetActiveHeldSimItemArchetype();
        ShowDepotMarketBoard();
        if (!offeredOnPurpose && MarketGoods.TryFromArchetype(held, out var marketGood))
        {
            _pendingMarketTrades.Enqueue(new MarketTradeRequest(_depotMarket, marketGood, 1, Buy: false)); // the held good is sold to the colony market
            return;
        }
        if (held != SimItemArchetypeId.None)
        {
            DwarvenTradeDepotStation.ResolveCommodityFromArchetype(held, out _, out _, out bool isWood);
            if (DfTradeAndDiplomacyEngine.ShouldWarnInsteadOfOffering(_activeMerchantEthics, isWood, offeredOnPurpose))
            {
                _commandChat?.AddLogMessage($"[color=#ffb74d]⚠ Taboo:[/color] This caravan holds nature sacred, and [b]{held}[/b] is wood. Offering it offends them. To offer it on purpose, type [b]/trade offer[/b].");
                _lastMiningFeedback = $"[TRADE] {held} is taboo for this caravan. /trade offer to offer it anyway.";
                return;
            }
            _pendingTradeOffers.Enqueue(held);
        }
        _commandChat?.AddLogMessage($"[color=#ffd54f]⚖ Dwarven Trade Depot:[/color] Caravan: [b]{_tradeDepotState.CaravanStatus}[/b] ({_tradeDepotState.ActiveSeason}) | Depot: [b]{_tradeDepotState.TotalDepotValue:F0}☼[/b] | Elven Friction: [b]{_elvenDiplomaticFriction:F1}/100[/b].");
        _lastMiningFeedback = $"[TRADE DEPOT] Caravan: {_tradeDepotState.CaravanStatus} | Depot: {_tradeDepotState.TotalDepotValue:F0}☼ | Friction: {_elvenDiplomaticFriction:F1}";
    }

    /// <summary>Simulation worker: takes each offered item from the backpack (none: the offer is refused) and puts refused offers back.</summary>
    private void StepHeroTradeRequests()
    {
        while (_pendingTradeOffers.TryDequeue(out var offered))
        {
            if (_heroBackpack != null && _heroBackpack.TryExtractFirstOf(offered, out var taken)) _pendingTradeOffersTaken.Enqueue(taken);
            else _commandChat?.AddLogMessage($"[color=#ffcc80]⚖ Trade:[/color] Your backpack holds no {offered}. Nothing to trade.");
        }
        while (_pendingBackpackReturns.TryDequeue(out var returned))
        {
            if (_heroBackpack == null || !_heroBackpack.TryInsertItem(ref returned, out _))
            {
                _commandChat?.AddLogMessage($"[color=#ffcc80]⚖ Trade:[/color] The caravan gives {returned.Archetype} back, but your backpack is full. It stays at the depot.");
            }
        }
    }

    /// <summary>Main thread, each frame: the trade of each item that the worker took from the backpack.</summary>
    private void ApplyTakenTradeOffers()
    {
        while (_pendingTradeOffersTaken.TryDequeue(out var item))
        {
            var held = item.Archetype;
            var kind = DwarvenTradeDepotStation.ResolveCommodityFromArchetype(held, out float baseVal, out float weightKg, out bool isWood);
            bool ok = DfTradeAndDiplomacyEngine.TryExecuteTrade(ref _activeCaravan, ref _activeTradeAgreement, _activeMerchantEthics, baseVal, weightKg, 1, isWood);
            if (ok)
            {
                DwarvenTradeDepotStation.DepositItem(ref _tradeDepotState, (ushort)kind, 1, baseVal, weightKg);
                if (_tradeDepotState.ActiveSeason == DfCaravanSeason.SpringElves && _elvenEngine != null)
                {
                    float demandMult = _activeTradeAgreement.ValueMultiplier > 0.0f ? _activeTradeAgreement.ValueMultiplier : 1.0f;
                    float batchVal = DfTradeAndDiplomacyEngine.CalculateCommodityPrice(baseVal, 1.0f, demandMult);
                    _pendingElvenCaravanOutcomes.Enqueue(new PendingElvenCaravanOutcome(Accepted: true, Offended: false, TradeValue: batchVal));
                    if (!DfTradeAndDiplomacyEngine.IsStateOfWar(_elvenDiplomaticFriction))
                    {
                        _elvenDiplomaticFriction = MathF.Max(0.0f, _elvenDiplomaticFriction - MathF.Min(5.0f, batchVal * 0.02f));
                    }
                }
                _commandChat?.AddLogMessage($"[color=#81c784]⚖ Traded {held}:[/color] +{baseVal:F0}☼ ({kind}) | Agreement: {_activeTradeAgreement.DeliveredUnits}/{_activeTradeAgreement.QuotaTargetUnits}. It left your backpack.");
                continue;
            }
            _pendingBackpackReturns.Enqueue(item); // the caravan does not take it
            if (_activeCaravan.IsOffended && isWood)
            {
                _elvenDiplomaticFriction += 45.0f;
                if (_tradeDepotState.ActiveSeason == DfCaravanSeason.SpringElves && _elvenEngine != null)
                {
                    _pendingElvenCaravanOutcomes.Enqueue(new PendingElvenCaravanOutcome(Accepted: false, Offended: true, TradeValue: 0.0f));
                }
                DwarvenTradeDepotStation.SyncWithDiplomacy(ref _tradeDepotState, in _activeCaravan, in _activeTradeAgreement, _elvenDiplomaticFriction);
                _commandChat?.AddLogMessage($"[color=#ff5252]⚠ TABOO VIOLATION![/color] Offered wooden item [b]{held}[/b] to Nature-Sacred caravan! Friction: [b]{_elvenDiplomaticFriction:F0}[/b].");
                _lastMiningFeedback = $"[TRADE TABOO] Caravan offended by wooden {held}! Friction: {_elvenDiplomaticFriction:F0}";
            }
            else
            {
                _commandChat?.AddLogMessage($"[color=#ffcc80]⚖ Trade:[/color] The caravan does not take {held} now (no caravan, offended, or the wagon is full). It goes back to your backpack.");
            }
        }
    }

    private void TriggerSluiceGateInteraction()
    {
        _sluiceTargetAperture = _sluiceTargetAperture <= 0.01f ? 1.0f : 0.0f;
        _flumeEngineState.ApertureFraction = _sluiceTargetAperture;
        AquiferDrainageEngine.StepSluiceGateMechanics(ref _sluiceGateState, _sluiceTargetAperture, 1.0f);
        float dischargeQ = TorricelliSluiceFlumeEngine.CalculateVolumetricDischarge(
            _sluiceTargetAperture,
            _flumeEngineState.GateWidthMeters,
            _flumeEngineState.GateHeightMeters,
            _flumeEngineState.ReservoirHeadMeters,
            _flumeEngineState.DischargeCoefficient);

        var waterworks = ShelterWaterworks; // one copy of the layout: VoxelShelterBuilder.ComputeWaterworksLayout
        int damX = waterworks.DamX;
        int surfaceY = waterworks.SurfaceY;
        int damZ = waterworks.DamZ;
        int farmX = waterworks.FarmX;
        int farmZ = waterworks.FarmZ;

        TorricelliSluiceFlumeEngine.StepFlumeHydraulics(ref _flumeEngineState, _flumeSegments, 1.0f / 60.0f);
        RequestFlumeVoxelUpdate(damX, surfaceY, damZ, farmX, farmZ); // the worker writes the voxels
        _lastFlumeBladeLifted = _flumeEngineState.IsBladeLifted;

        float aquiferQ = AquiferDrainageEngine.ComputeOrificeDischargeFlowRate(_sluiceGateState, 4.5f, 0.5f);
        _commandChat?.AddLogMessage($"[color=#80deea]🌊 Sluice Gate Actuated:[/color] Blade [b]{(_sluiceTargetAperture > 0.5f ? "RAISED (Open)" : "LOWERED (Closed)")}[/b] (Target: {_sluiceTargetAperture * 100:F0}%).");
        _commandChat?.AddLogMessage($"[color=#ffb74d]Torricelli Hydraulic Flume:[/color] Efflux Jet: [b]{_flumeEngineState.JetEffluxVelocity:F1} m/s[/b] | Flux: [b]{dischargeQ:F1} m³/s ({dischargeQ * 1000f:F0} L/s)[/b] | Head: [b]{_flumeEngineState.ReservoirHeadMeters:F2}m[/b].");
        _lastMiningFeedback = $"[SLUICE FLUME] Gate: {(_sluiceTargetAperture > 0.5f ? "OPEN" : "CLOSED")} | Jet: {_flumeEngineState.JetEffluxVelocity:F1} m/s | Flux: {dischargeQ:F1} m³/s | Alluvial Farm: Irrigated";
        _placementAudioPlayer?.Play();
    }

    private void TriggerWaterwheelClutchInteraction()
    {
        _mechanicalPresenter?.ToggleGearClutch();
        bool disengaged = _mechanicalPresenter?.IsClutchDisengaged ?? false;
        _commandChat?.AddLogMessage($"[color=#ffd54f]⚙ Mechanical Axle Line Clutch:[/color] Workshop Drive Clutch [b]{(disengaged ? "DISENGAGED (Idling)" : "ENGAGED (Driving Millstone)")}[/b].");
        _lastMiningFeedback = $"[AXLE CLUTCH] Waterwheel: {_waterwheelState.AngularVelocityRadS * 9.5493f:F1} RPM ({_waterwheelState.DfMechanicalPowerUnits} DF) | Clutch: {(disengaged ? "DISENGAGED" : "ENGAGED")}";
        _placementAudioPlayer?.Play();
    }

    private void TriggerCropPlantingInteraction(in VoxelRaycastHit hit)
    {
        if (_voxelWorld.GetVoxel(hit.PlaceX, hit.PlaceY, hit.PlaceZ).IsAir)
        {
            // Silt bed sowing via 60Hz CavernFloraSimEngine: the worker owns the engine (MainWorld.HeroFlora.cs).
            _pendingHeroFloraRequests.Enqueue(new HeroFloraRequest(IsHarvest: false, hit.PlaceX, hit.PlaceY, hit.PlaceZ));
        }
    }

    private void TriggerHeroDrinkAle(SimItemArchetypeId drink = SimItemArchetypeId.HeartyDwarvenAle)
    {
        _cameraController.TriggerHeroActionSwing();
        _heroArm?.TriggerSwing(0.25f);
        _placementAudioPlayer?.Play();

        float dose = drink == SimItemArchetypeId.DwarvenRum ? 1.4f : (drink == SimItemArchetypeId.DwarvenWine ? 1.1f : 1.0f);
        _heroPharmacokinetics.IngestAle(dose);
        _heroSecondsSinceLastDrink = 0.0f;
        float workMod = DfBrewingEngine.CalculateDwarvenWorkModifier(_heroPharmacokinetics.BloodAlcoholConcentration, _heroSecondsSinceLastDrink);
        _lastMiningFeedback = $"[CONSUMABLE] Quaffed {drink}! (BAC: {_heroPharmacokinetics.BloodAlcoholConcentration:F3}, WorkMod: {workMod:F2}x, Stage: {_heroPharmacokinetics.IntoxicationStage})";
        _commandChat?.AddLogMessage($"[color=#ffd700]🍺 Quaffed {drink}![/color] Warmth & Camaraderie fills your veins! Work speed modifier: [b]{workMod:F2}x[/b] (BAC: {_heroPharmacokinetics.BloodAlcoholConcentration:F3})");
    }

    private void TriggerToggleGasMask()
    {
        _cameraController.TriggerHeroActionSwing();
        _heroArm?.TriggerSwing(0.20f);
        _placementAudioPlayer?.Play();

        _heroRespiratory.IsGasMaskEquipped = !_heroRespiratory.IsGasMaskEquipped;
        if (_heroRespiratory.IsGasMaskEquipped)
        {
            _lastMiningFeedback = $"[EQUIPMENT] Sealed Spore Filter Gas Mask! ({_heroRespiratory.GasMaskFilterIntegrity * 95f:F0}% Spore Filtration)";
            _commandChat?.AddLogMessage($"[color=#81c784]🛡️ Gas Mask Sealed![/color] Copper respirator & charcoal canister equipped. 95% of airborne spores filtered.");
        }
        else
        {
            _lastMiningFeedback = "[EQUIPMENT] Removed Gas Mask! Airway exposed to ambient cavern atmosphere.";
            _commandChat?.AddLogMessage("[color=#ffb74d]🛡️ Gas Mask Removed![/color] Airway unsealed.");
        }
    }

    private void TriggerGiveGasMaskToColonist()
    {
        _cameraController.TriggerHeroActionSwing();
        _heroArm?.TriggerSwing(0.20f);
        _placementAudioPlayer?.Play();

        _colonistRespiratory.EquipGasMask(1.0f);
        ref var rel = ref _colonistSocialMatrix.GetOrCreateRecord(1);
        rel.BaseOpinion = Math.Clamp(rel.BaseOpinion + 15.0f, -100.0f, 100.0f);
        _colonistOpinionOfHero = _colonistSocialMatrix.EvaluateOpinion(1, (long)_currentSimMicroTick, _colonistMemoryPool, in _colonistProfile);
        _colonistVisualThought.OpinionOfHero = _colonistOpinionOfHero;
        _lastMiningFeedback = $"[SOCIAL] Equipped colonist with Spore Filter Gas Mask! (+15 Opinion, Airway protected)";
        _commandChat?.AddLogMessage($"[color=#81c784]🛡️ Gas Mask Gifted![/color] Handed a sealed gas mask to the colonist. \"By the ancestors, I can breathe without hacking! My thanks, Commander.\" (+15 Opinion)");
    }

    private void TriggerHeroApplyTincture()
    {
        _cameraController.TriggerHeroActionSwing();
        _heroArm?.TriggerSwing(0.20f);
        _placementAudioPlayer?.Play();

        _heroPharmacokinetics.ApplyCinderTincture(1.0f);
        _heroRespiratory.ApplyAntisepticCleansing(0.80f);
        _lastMiningFeedback = $"[MEDICAL] Applied Cinder Tincture! (Active: {_heroPharmacokinetics.ActiveTinctureAntisepticLevel * 100f:F0}%, Pain: -{_heroPharmacokinetics.PainDampeningRatio * 100f:F0}%, Cleansed Spores: {_heroRespiratory.PulmonarySporeLoad:F2})";
        _commandChat?.AddLogMessage($"[color=#ff7043]🧪 Applied Cinder Tincture![/color] Topical analgesic & antiseptic wash applied. Bronchial tract cleansed, pain reduced by {_heroPharmacokinetics.PainDampeningRatio * 100f:F0}%.");
    }

    private void TriggerShareAleWithColonist()
    {
        _cameraController.TriggerHeroActionSwing();
        _heroArm?.TriggerSwing(0.22f);
        _placementAudioPlayer?.Play();

        _colonistPharmacokinetics.IngestAle(1.0f);
        ref var rel = ref _colonistSocialMatrix.GetOrCreateRecord(1);
        rel.BaseOpinion = Math.Clamp(rel.BaseOpinion + 15.0f, -100.0f, 100.0f);
        _colonistOpinionOfHero = _colonistSocialMatrix.EvaluateOpinion(1, (long)_currentSimMicroTick, _colonistMemoryPool, in _colonistProfile);
        _colonistVisualThought.OpinionOfHero = _colonistOpinionOfHero;
        _lastMiningFeedback = $"[SOCIAL] Shared a flagon of Hearty Dwarven Ale with Colonist! (+15 Opinion, Colonist BAC: {_colonistPharmacokinetics.BloodAlcoholConcentration:F3})";
        _commandChat?.AddLogMessage($"[color=#ffd700]🍺 Ale Shared![/color] Poured a drink for the colonist. \"Ah, subterranean liquid gold! To the mountain home!\" (+15 Opinion)");
    }

    private void TriggerTreatColonistWithTincture()
    {
        _cameraController.TriggerHeroActionSwing();
        _heroArm?.TriggerSwing(0.20f);
        _placementAudioPlayer?.Play();

        _colonistPharmacokinetics.ApplyCinderTincture(1.0f);
        _colonistRespiratory.ApplyAntisepticCleansing(0.80f);
        ref var rel = ref _colonistSocialMatrix.GetOrCreateRecord(1);
        rel.BaseOpinion = Math.Clamp(rel.BaseOpinion + 20.0f, -100.0f, 100.0f);
        _colonistOpinionOfHero = _colonistSocialMatrix.EvaluateOpinion(1, (long)_currentSimMicroTick, _colonistMemoryPool, in _colonistProfile);
        _colonistVisualThought.OpinionOfHero = _colonistOpinionOfHero;
        _colonistHealth.StepPharmacokinetics(in _colonistPharmacokinetics, 2.0f); // Immediate acute relief
        _lastMiningFeedback = $"[MEDICAL] Treated colonist with Cinder Tincture! (+20 Opinion, Pain: {_colonistHealth.Pain:F2}, Antiseptic: {_colonistPharmacokinetics.ActiveTinctureAntisepticLevel * 100f:F0}%, Spores: {_colonistRespiratory.PulmonarySporeLoad:F2})";
        _commandChat?.AddLogMessage($"[color=#ff7043]🧪 Wounds & Lungs Treated![/color] Applied Cinder Tincture to colonist. \"The fire burns clean! The agony is gone, and my lungs are clear!\" (+20 Opinion)");
    }

    private bool IsTargetingStorageCrate(int vx, int vy, int vz)
    {
        return _shelterStorageCrate != null &&
               _shelterStorageCrate.VoxelX == vx &&
               _shelterStorageCrate.VoxelY == vy &&
               _shelterStorageCrate.VoxelZ == vz;
    }

    private void OpenContainerMenu()
    {
        if (_containerStorageMenu != null && _shelterStorageCrate != null && _heroBackpack != null)
        {
            if (_cameraController != null)
            {
                _cameraController.IsUiModalOpen = true;
                Input.MouseMode = Input.MouseModeEnum.Visible;
            }
            _containerStorageMenu.Open(_shelterStorageCrate, _heroBackpack, _shelterCrateView!, _heroBackpackView!, _heroInventoryCommands);
            _lastMiningFeedback = $"[CONTAINER] Opened {_shelterStorageCrate.Name} ({_shelterCrateView!.ItemCount}/{_shelterStorageCrate.Capacity} Slots)";
            _commandChat?.AddLogMessage($"[color=#66bb6a]📦 Opened {_shelterStorageCrate.Name}[/color] Click items to transfer. [E/Esc] to close.");
            _placementAudioPlayer?.Play();
        }
    }

    private bool IsTargetingGearClutch(Vector3 rayOrigin, Vector3 rayDir, float maxDist, out Vector3 clutchPos)
    {
        clutchPos = Vector3.Zero;
        if (_mechanicalPresenter == null) return false;

        // Gear assembly is at local (2.0, 0.5, 0.0) relative to presenter
        var gearCenter = _mechanicalPresenter.GlobalPosition + new Vector3(2.0f, 0.5f, 0.0f);
        var toGear = gearCenter - rayOrigin;
        float proj = toGear.Dot(rayDir);
        if (proj > 0.0f && proj <= maxDist)
        {
            var closest = rayOrigin + rayDir * proj;
            if (closest.DistanceTo(gearCenter) <= 1.5f)
            {
                clutchPos = gearCenter;
                return true;
            }
        }
        return false;
    }

    private void TriggerToggleGearClutch()
    {
        if (_mechanicalPresenter == null) return;
        _cameraController.TriggerHeroActionSwing();
        _heroArm?.TriggerSwing(0.22f);

        _mechanicalPresenter.ToggleGearClutch();
        bool disengaged = _mechanicalPresenter.IsClutchDisengaged;
        string statusStr = disengaged ? "DISENGAGED (Power Train Halted)" : "ENGAGED (Power Train Spinning)";
        _lastMiningFeedback = $"Toggled Gear Clutch: {statusStr}";
        _miningOverlay?.TriggerStrike(0, 0, 0, Vector3.Up, MaterialId.MetalBrass, 0.0f, 63, DfStrikeResultType.PlasticDeformation);
        _commandChat?.AddLogMessage($"[color=#ffd700]⚙ Gear Clutch {statusStr}[/color] (Grid: {_mechanicalPresenter.PowerGrid.TotalPowerGenerated} Power Produced / {_mechanicalPresenter.PowerGrid.TotalPowerLoad} Load)");
        GD.Print($"[Chimera.Mechanisms] Player toggled Gear Assembly Clutch -> {statusStr}");
    }

    private void ToggleCableHoistWinch()
    {
        _cameraController?.TriggerHeroActionSwing();
        _heroArm?.TriggerSwing(0.20f);

        if (_shelterCableHoistState.BrakeState == HoistBrakeState.Disengaged)
        {
            _shelterCableHoistState.BrakeState = HoistBrakeState.ServiceBraking;
            _shelterCableHoistState.CurrentSpeedMps = 0.0f;
            _shelterCableHoistState.MechanicalBrakeTorqueNm = 600.0f;
            _shelterCableHoistState.MotorDriveTorqueNm = 0.0f;
        }
        else
        {
            _shelterCableHoistState.BrakeState = HoistBrakeState.Disengaged;
            _shelterCableHoistState.MechanicalBrakeTorqueNm = 0.0f;
            _shelterCableHoistState.MotorDriveTorqueNm = 450.0f;
            _shelterCableHoistState.CurrentSpeedMps = _shelterCableHoistState.CurrentSpeedMps <= 0.0f ? 1.5f : -1.5f;
        }

        string modeStr = _shelterCableHoistState.BrakeState == HoistBrakeState.ServiceBraking ? "BRAKED (Holding Position)" : (_shelterCableHoistState.CurrentSpeedMps > 0 ? "LOWERING" : "RAISING");
        _lastMiningFeedback = $"Cable Hoist Winch: {modeStr}";
        _commandChat?.AddLogMessage($"[color=#80cbc4]🏗️ Cable Winch:[/color] Mode: [b]{modeStr}[/b] (Spool: {_shelterCableHoistState.ActiveCableLengthMeters:F1}m, Tension: {_shelterCableHoistState.CableTensionNewtons:F0} N)");
        GD.Print($"[Chimera.CableHoist] Player toggled winch -> {modeStr}");
    }

    private void TriggerToggleMinecartRide()
    {
        if (_mechanicalPresenter == null) return;
        _cameraController.TriggerHeroActionSwing();
        _heroArm?.TriggerSwing(0.20f);

        bool riding = _mechanicalPresenter.ToggleRideState();
        _isHeroRidingMinecart = riding;

        if (!riding)
        {
            // Dismount: nudge hero slightly to the side of the track
            var currentPos = _cameraController.HeroPosition;
            _cameraController.SetHeroPosition(new Vector3(currentPos.X + 1.2f, currentPos.Y + 0.2f, currentPos.Z));
        }

        string statusStr = riding ? "MOUNTED (Riding Minecart on Track Circuit)" : "DISMOUNTED";
        _lastMiningFeedback = $"Minecart: {statusStr}";
        _commandChat?.AddLogMessage($"[color=#ffd700]🛒 Minecart {statusStr}[/color] (Speed: {_mechanicalPresenter.GetCartSpeed():F1} m/s)");
        GD.Print($"[Chimera.Minecart] Player {statusStr}");
    }

    private bool TryCollectNearestBigChunkWithFeedback(float maxReachMeters = 4.2f)
    {
        if (_cameraController == null) return false;
        var heroPos = new System.Numerics.Vector3(
            _cameraController.HeroPosition.X,
            _cameraController.HeroPosition.Y + 0.7f,
            _cameraController.HeroPosition.Z);
        int bodyId = _detonateEngine.FindNearestBigChunk(heroPos, maxReachMeters, out _, out _);
        if (bodyId < 0) return false;

        bool collected;
        MaterialId collectedMaterial;
        int depositedUnits;
        long totalUnits;
        lock (_materialBagReadLock)
        {
            collected = _detonateEngine.TryCollectBigChunkToBag(
                bodyId,
                heroPos,
                maxReachMeters,
                _materialBagOfHolding,
                out collectedMaterial,
                out depositedUnits);
            totalUnits = _materialBagOfHolding.TotalMaterialUnits;
        }
        if (!collected) return false;

        _heroArm?.TriggerSwing(0.16f);
        _placementAudioPlayer?.Play();
        _detonatePresenter?.SyncFromEngine(_detonateEngine);
        _lastMiningFeedback = $"Collected big {collectedMaterial} chunk (+{depositedUnits} units -> Material Bag | Total: {totalUnits:N0})";
        _commandChat?.AddLogMessage($"[color=#80cbc4]⛏️ Big Chunk Collected:[/color] +{depositedUnits} [b]{collectedMaterial}[/b] stored in Material Bag (strike with Pickaxe instead to shatter for Orb pickup).");
        TriggerAlertBanner($"⛏️ +{depositedUnits} {collectedMaterial} -> Material Bag", 1.8f, new Color(0.45f, 0.92f, 0.78f));
        return true;
    }
}
