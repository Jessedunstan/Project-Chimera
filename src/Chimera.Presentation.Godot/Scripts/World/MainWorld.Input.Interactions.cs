using Godot;
using Chimera.Core.Macro.Items;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Voxels;
using Chimera.Staging.MagicSliders;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Right-click input hooks of _UnhandledInput: spell cast, entities, items, stations.
/// </summary>
public partial class MainWorld
{
    /// <summary>Right click with the Arcane hotbar active: cast the active spell. True: the event is consumed.</summary>
    private bool TryHandleArcaneSpellCastInput(SVector3 origin, SVector3 dir)
    {
        // Arcane Spellcasting Priority: When Arcane Hotbar is active, Right-Click evaluates continuous spell physics & voxel impact
        if (_arcaneHotbarController != null && _arcaneHotbarController.IsArcaneModeActive)
        {
            ref readonly var activeSpell = ref _arcaneHotbarController.ActiveSpellTensor;
            ContinuousMagicSliderEngine.CalculateResourceCosts(in activeSpell, out float manaCost, out float stamCost);

            if (_heroManaCurrent < manaCost * 0.15f)
            {
                _lastMiningFeedback = $"[MANA DEPLETED] Required: {manaCost:F1} | Current: {_heroManaCurrent:F1}";
                TriggerAlertBanner($"⚡ Insufficient Mana ({_heroManaCurrent:F0}/{_heroManaMax:F0}) to cast {activeSpell.SubstanceCore}!", 1.5f, new Color(1.0f, 0.35f, 0.35f));
                GetViewport().SetInputAsHandled();
                return true;
            }

            // Deduct Authoritative Mana & Stamina
            _heroManaCurrent = Math.Max(0.0f, _heroManaCurrent - manaCost * 0.20f);
            _heroStaminaCurrent = Math.Max(0.0f, _heroStaminaCurrent - stamCost * 0.15f);

            // Record Experiential Mastery Ladder
            _spellMasteryRecord.RecordChanneledTick(activeSpell.SubstanceCore, activeSpell.MassFlowRateKgPerSec);
            _spellMasteryRecord.TotalSpellsCast++;

            float ambientTemp = 293.15f;
            float ambientHum = 0.75f;
            var tel = _arcaneHotbarController.CastActiveSpell(ambientTemp, ambientHum, 1.0f / 60.0f);
            EnqueueHeroArcaneSpellProjectile(origin, dir, in activeSpell);

            _lastMiningFeedback = $"[CAST {activeSpell.SubstanceCore}] Thrust: {tel.KineticThrustNewtons:F1}N | Phase: {tel.PhaseState} | Exp: {tel.ThermalExpansionRatio:F1}x | Mass: {tel.TotalMassManifestedKg:F2}kg";
            _placementAudioPlayer?.Play();
            GetViewport().SetInputAsHandled();
            return true;
        }
        return false;
    }

    private readonly record struct HeroFoodRequest(SimItemArchetypeId Item, float StaminaGain, string Feedback);
    private readonly System.Collections.Concurrent.ConcurrentQueue<HeroFoodRequest> _pendingHeroFoodRequests = new(); // main thread -> simulation worker
    private readonly System.Collections.Concurrent.ConcurrentQueue<HeroFoodRequest> _pendingHeroFoodEaten = new();    // simulation worker -> main thread

    /// <summary>Simulation worker: the Hero eats only an item that the backpack holds; one unit leaves the backpack.</summary>
    private void StepHeroFoodRequests()
    {
        while (_pendingHeroFoodRequests.TryDequeue(out var food))
        {
            bool taken = TryTakeFromHeroBackpack(food.Item);
            GD.Print($"[MainWorld] Eat {food.Item}: {(taken ? "one item taken from the backpack" : "refused, the backpack holds none")} (items now {_heroBackpack?.ItemCount ?? -1}).");
            if (taken) _pendingHeroFoodEaten.Enqueue(food);
            else _commandChat?.AddLogMessage($"[color=#ffcc80]🍄 Eat:[/color] Your backpack holds no {food.Item}. Nothing to eat.");
        }
    }

    /// <summary>Main thread, each frame: the stamina of the food that the worker took from the backpack.</summary>
    private void ApplyEatenHeroFood()
    {
        while (_pendingHeroFoodEaten.TryDequeue(out var food))
        {
            _heroStaminaCurrent = Math.Min(_heroStaminaMax, _heroStaminaCurrent + food.StaminaGain);
            TriggerAlertBanner(food.Feedback, 2.5f, new Color(0.4f, 0.9f, 0.4f));
            _commandChat?.AddLogMessage($"[color=#a5d6a7]🍄 You eat {food.Item}.[/color] One leaves your backpack. Stamina +{food.StaminaGain:F0}.");
        }
    }

    /// <summary>Right click on a colonist or troglodyte, an open-air item use, a minecart, a gear clutch, or a Phase E2 mobile mount. True: the event is consumed.</summary>
    private bool TryHandleEntityAndItemTargetInput(bool isTroglodyte, SimItemArchetypeId heldArchetype, SVector3 origin, SVector3 dir, float maxDist, Vector3 camPos, Vector3 camFwd)
    {
        VoxelRaycastHit worldHit = VoxelRaycastHit.None;
        bool isTargetingWorldBlock = _voxelWorld != null && VoxelRaycast.Cast(_voxelWorld, origin, dir, maxDistance: maxDist, out worldHit);

        if ((_targetedEntityIsPawn || isTroglodyte) && _targetedEntityId != 0 && _targetedEntityDistance <= 4.0f &&
            (!isTargetingWorldBlock || worldHit.Distance + 0.15f >= _targetedEntityDistance))
        {
            var entityAction = SimItemActionDispatcher.EvaluateEntityTargetAction(heldArchetype, isTroglodyte);
            if (entityAction.Handled)
            {
                switch (entityAction.Outcome)
                {
                    case SimItemActionDispatcher.ItemActionOutcomeKind.BarterOffer:
                        TriggerTroglodyteBarter(_targetedEntityId);
                        return true;
                    case SimItemActionDispatcher.ItemActionOutcomeKind.ColonistHeal:
                        if (heldArchetype == SimItemArchetypeId.SporeFilterGasMask) { TriggerGiveGasMaskToColonist(); return true; }
                        if (heldArchetype == SimItemArchetypeId.HeartyDwarvenAle) { TriggerShareAleWithColonist(); return true; }
                        if (heldArchetype == SimItemArchetypeId.CinderTincture) { TriggerTreatColonistWithTincture(); return true; }
                        break; // no handler for this item (for example a Plump Helmet): talk to the colonist
                }
            }
            TriggerColonistDialogue(_targetedEntityId);
            return true;
        }

        // Self-Consumption / Equipment Priority via Unmanaged Dispatcher into open air (not targeting a world block)
        if (!isTargetingWorldBlock)
        {
            var openAirAction = SimItemActionDispatcher.EvaluateOpenAirAction(heldArchetype, in _heroWaterBucketState);
            if (openAirAction.Handled)
            {
                switch (openAirAction.Outcome)
                {
                    case SimItemActionDispatcher.ItemActionOutcomeKind.EquipApparel:
                        TriggerToggleGasMask();
                        return true;
                    case SimItemActionDispatcher.ItemActionOutcomeKind.ConsumeIngest:
                        if (heldArchetype == SimItemArchetypeId.HeartyDwarvenAle ||
                            heldArchetype == SimItemArchetypeId.DwarvenWine ||
                            heldArchetype == SimItemArchetypeId.DwarvenBeer ||
                            heldArchetype == SimItemArchetypeId.DwarvenRum)
                        {
                            TriggerHeroDrinkAle(heldArchetype);
                        }
                        else if (heldArchetype == SimItemArchetypeId.CinderTincture) TriggerHeroApplyTincture();
                        else
                        {
                            // The simulation worker takes one item from the backpack first (it also puts mined drops in).
                            _pendingHeroFoodRequests.Enqueue(new HeroFoodRequest(heldArchetype, openAirAction.StatDelta, openAirAction.FeedbackMessage));
                        }
                        return true;
                    case SimItemActionDispatcher.ItemActionOutcomeKind.FluidHandle:
                        TriggerAlertBanner(openAirAction.FeedbackMessage, 2.5f, new Color(0.4f, 0.8f, 1.0f));
                        _commandChat?.AddLogMessage($"[color=#4fc3f7]💧 Fluid Telemetry:[/color] {openAirAction.FeedbackMessage}");
                        return true;
                }
            }
        }

        // In-World Dwarven Minecart Mounting & Kinetic Riding Priority (Law IV, VIII, IX) with VoxelRaycast occlusion check
        if (_mechanicalPresenter != null && _mechanicalPresenter.IsTargetingMinecart(camPos, camFwd, maxDist, out var cartPos) &&
            (!isTargetingWorldBlock || worldHit.Distance + 0.35f >= camPos.DistanceTo(cartPos)))
        {
            TriggerToggleMinecartRide();
            return true;
        }

        // In-World Mechanical Power Grid Gear Clutch Priority (Law IV, VIII, IX) with VoxelRaycast occlusion check
        if (IsTargetingGearClutch(camPos, camFwd, maxDist, out var clutchPos) &&
            (!isTargetingWorldBlock || worldHit.Distance + 0.35f >= camPos.DistanceTo(clutchPos)))
        {
            TriggerToggleGearClutch();
            return true;
        }

        // Phase E2 Mobile Crab Carapace placement & Flying Mount riding via VoxelRaycast.Cast + AabbVoxelCollider
        if (TryHandlePhaseEMobileMountsInteraction(origin, dir, maxDist, heldArchetype))
        {
            return true;
        }
        return false;
    }

    /// <summary>Right click on a crafting station, depot, sluice, waterwheel, crop soil or crate. True: the event is consumed.</summary>
    private bool TryHandleStationInteractionInput(VoxelRaycastHit hit)
    {
        if (TryHandleFaithAltarInput(hit)) return true;

        // In-World Dark Slab Reading Priority (Law IV & XI)
        if (IsTargetingNecromancerDeathSlab(hit.VoxelX, hit.VoxelY, hit.VoxelZ, out var matchedSpire))
        {
            TriggerReadDarkSlab(in matchedSpire);
            return true;
        }

        // In-World Physical Crafting Stations Priority (Law IV, VIII, IX & Tactile Parity)
        if (_forgeStation.IsTargetingHearth(hit.VoxelX, hit.VoxelY, hit.VoxelZ))
        {
            TriggerForgeHearthInteraction();
            return true;
        }
        if (_forgeStation.IsTargetingTrough(hit.VoxelX, hit.VoxelY, hit.VoxelZ))
        {
            TriggerForgeQuenchInteraction();
            return true;
        }
        if (_forgeStation.IsTargetingAnvil(hit.VoxelX, hit.VoxelY, hit.VoxelZ))
        {
            TriggerAnvilReforge();
            return true;
        }
        if (_forgeStation.IsTargetingGrindstone(hit.VoxelX, hit.VoxelY, hit.VoxelZ))
        {
            TriggerGrindstoneHoning();
            return true;
        }
        if (_blastFurnaceStation.IsTargetingCrucible(hit.VoxelX, hit.VoxelY, hit.VoxelZ))
        {
            TriggerFurnaceCrucibleInteraction();
            return true;
        }
        if (_blastFurnaceStation.IsTargetingBellows(hit.VoxelX, hit.VoxelY, hit.VoxelZ))
        {
            TriggerFurnaceBellowsInteraction();
            return true;
        }
        if (_blastFurnaceStation.IsTargetingTapHole(hit.VoxelX, hit.VoxelY, hit.VoxelZ))
        {
            TriggerFurnaceTapInteraction();
            return true;
        }
        if (_blastFurnaceStation.IsTargetingMoldBed(hit.VoxelX, hit.VoxelY, hit.VoxelZ))
        {
            TriggerFurnaceMoldBedInteraction();
            return true;
        }
        if (_alembicStation.IsTargetingRetort(hit.VoxelX, hit.VoxelY, hit.VoxelZ))
        {
            TriggerAlembicRetortInteraction();
            return true;
        }
        if (_alembicStation.IsTargetingCondenser(hit.VoxelX, hit.VoxelY, hit.VoxelZ))
        {
            TriggerAlembicCondenserInteraction();
            return true;
        }
        if (_alembicStation.IsTargetingFermentVat(hit.VoxelX, hit.VoxelY, hit.VoxelZ))
        {
            TriggerAlembicVatInteraction();
            return true;
        }
        if (_alembicStation.IsTargetingHearth(hit.VoxelX, hit.VoxelY, hit.VoxelZ))
        {
            TriggerAlembicHearthInteraction();
            return true;
        }
        if (TryHandleProceduralWorkshopInput(hit))
        {
            return true;
        }
        if (MathF.Abs(hit.VoxelX - _tradeDepotState.AnchorPosition.X) <= 2 && MathF.Abs(hit.VoxelZ - _tradeDepotState.AnchorPosition.Z) <= 2 && hit.VoxelY >= _tradeDepotState.AnchorPosition.Y - 1 && hit.VoxelY <= _tradeDepotState.AnchorPosition.Y + 2)
        {
            TriggerTradeDepotInteraction();
            return true;
        }
        if (MathF.Abs(hit.VoxelX - _sluiceGateState.Position.X) <= 1 && MathF.Abs(hit.VoxelZ - _sluiceGateState.Position.Z) <= 1 && hit.VoxelY >= _sluiceGateState.Position.Y - 1 && hit.VoxelY <= _sluiceGateState.Position.Y + 2)
        {
            TriggerSluiceGateInteraction();
            return true;
        }
        if ((MathF.Abs(hit.VoxelX - _waterwheelState.Position.X) <= 1 && MathF.Abs(hit.VoxelZ - _waterwheelState.Position.Z) <= 1 && hit.VoxelY >= _waterwheelState.Position.Y - 1 && hit.VoxelY <= _waterwheelState.Position.Y + 2) ||
            (hit.VoxelX == (int)_waterwheelState.Position.X && hit.VoxelY >= (int)_waterwheelState.Position.Y - 1 && hit.VoxelY <= (int)_waterwheelState.Position.Y + 1 && hit.VoxelZ >= (int)_waterwheelState.Position.Z - 5 && hit.VoxelZ <= (int)_waterwheelState.Position.Z))
        {
            TriggerWaterwheelClutchInteraction();
            return true;
        }
        var targetStationVoxel = _voxelWorld.GetVoxel(hit.VoxelX, hit.VoxelY, hit.VoxelZ);
        if (targetStationVoxel.Material == MaterialId.SoilSilt)
        {
            TriggerCropPlantingInteraction(in hit);
            return true;
        }
        if (targetStationVoxel.Material == MaterialId.MetalIron)
        {
            TriggerAnvilReforge();
            return true;
        }
        if (targetStationVoxel.Material == MaterialId.RockSandstone)
        {
            TriggerGrindstoneHoning();
            return true;
        }
        if (IsTargetingStorageCrate(hit.VoxelX, hit.VoxelY, hit.VoxelZ))
        {
            OpenContainerMenu();
            return true;
        }
        return false;
    }
}
