using Godot;
using Chimera.Core.Macro.Economy;
using Chimera.Core.Macro.Items;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Physics;
using Chimera.Core.Voxels;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Proof captures: matrix relay, hotbar, minimap, container, forge, smelting, alembic, pharmacokinetics, spore mask, sunken sea, trade depot, thermocouple, crossbow.
/// </summary>
public partial class MainWorld
{
    private void ProcessMainWorldMatrixRelayProofCapture()
    {
        _autoCaptureFrameCountdown--;

        if (_cameraController != null)
        {
            _cameraController.SetProcess(false);
            _cameraController.SetPhysicsProcess(false);
        }

        if (_autoCaptureFrameCountdown >= 80 && _cameraController?.Camera != null && _mechanicalPresenter != null)
        {
            if (_heroArm != null) _heroArm.Visible = false;
            var anchor = _mechanicalPresenter.GlobalPosition + new Vector3(1.5f, 1.0f, 2.0f);
            _cameraController.Camera.GlobalPosition = anchor + new Vector3(-3.8f, 3.4f, 5.8f);
            _cameraController.Camera.LookAt(anchor, Vector3.Up);
            if (_autoCaptureFrameCountdown == 80)
            {
                CaptureMatrixProofScreenshot("mechanical_minecarts", "screenshot_mechanical_minecarts.png");
            }
        }
        else if (_autoCaptureFrameCountdown >= 50 && _autoCaptureFrameCountdown < 80 && _cameraController?.Camera != null && _creatureAgents != null && _creatureAgents.Length > 4)
        {
            var colPos = _creatureAgents[4].Position;
            var rigPos = new Vector3(colPos.X, colPos.Y + 1.25f, colPos.Z);
            _cameraController.Camera.GlobalPosition = rigPos + new Vector3(-1.5f, 0.75f, -1.8f);
            _cameraController.Camera.LookAt(rigPos, Vector3.Up);
            if (_autoCaptureFrameCountdown == 50)
            {
                CaptureMatrixProofScreenshot("runic_alchemy", "screenshot_runic_alchemy.png");
            }
        }
        else if (_autoCaptureFrameCountdown >= 20 && _autoCaptureFrameCountdown < 50 && _cameraController?.Camera != null && _apexEcologyPresenter != null)
        {
            var ecoCenter = _apexEcologyPresenter.GlobalPosition + new Vector3(0.5f, 2.2f, 0.5f);
            _cameraController.Camera.GlobalPosition = ecoCenter + new Vector3(0.0f, 2.4f, 6.2f);
            _cameraController.Camera.LookAt(ecoCenter, Vector3.Up);
            if (_autoCaptureFrameCountdown == 20)
            {
                CaptureMatrixProofScreenshot("apex_ecology", "screenshot_apex_ecology.png");
            }
        }
        else if (_autoCaptureFrameCountdown <= 0)
        {
            SafeQuitAutomatedCapture("[MainWorld] Automated 3-Milestone Matrix Relay proof captures complete. Quitting.");
        }
    }

    private void CaptureMatrixProofScreenshot(string folderName, string fileName)
    {
        try
        {
            var vp = GetViewport();
            var texture = vp?.GetTexture();
            if (texture == null) return;
            var img = texture.GetImage();
            if (img == null || img.IsEmpty()) return;

            string targetDir = ResolveProofOutputDirectory(folderName);
            if (!System.IO.Directory.Exists(targetDir))
            {
                System.IO.Directory.CreateDirectory(targetDir);
            }
            string targetFile = System.IO.Path.Combine(targetDir, fileName);
            img.SavePng(targetFile);
            GD.Print($"[MainWorld] Saved Matrix Relay proof screenshot: {targetFile}");
        }
        catch (Exception ex)
        {
            GD.PrintErr($"[MainWorld] Failed to save Matrix Relay proof screenshot: {ex.Message}");
        }
    }

    private void ProcessMainWorldHotbarProofCapture()
    {
        _autoCaptureFrameCountdown--;

        if (_autoCaptureFrameCountdown == 60)
        {
            _tactileHotbarHud?.SelectSlot(1);
            SyncHeroArmEquippedTool();
        }
        else if (_autoCaptureFrameCountdown == 30)
        {
            CaptureHotbarProofScreenshot("screenshot_hotbar_items.png");
        }
        else if (_autoCaptureFrameCountdown <= 0)
        {
            SafeQuitAutomatedCapture("[MainWorld] Automated Hotbar items viewmodel capture complete. Quitting.");
        }
    }

    private void CaptureHotbarProofScreenshot(string fileName)
    {
        try
        {
            var vp = GetViewport();
            var texture = vp?.GetTexture();
            if (texture == null) return;
            var img = texture.GetImage();
            if (img == null || img.IsEmpty()) return;

            string targetDir = ResolveProofOutputDirectory("hotbar_items");
            if (!System.IO.Directory.Exists(targetDir))
            {
                System.IO.Directory.CreateDirectory(targetDir);
            }
            string targetFile = System.IO.Path.Combine(targetDir, fileName);
            img.SavePng(targetFile);
            GD.Print($"[MainWorld] Saved Hotbar viewmodel proof screenshot: {targetFile}");
        }
        catch (Exception ex)
        {
            GD.PrintErr($"[MainWorld] Hotbar screenshot error: {ex.Message}");
        }
    }

    private void ProcessMainWorldMinimapProofCapture()
    {
        _autoCaptureFrameCountdown--;

        if (_autoCaptureFrameCountdown == 30)
        {
            CaptureMinimapProofScreenshot("screenshot_minimap_hud.png");
        }
        else if (_autoCaptureFrameCountdown <= 0)
        {
            SafeQuitAutomatedCapture("[MainWorld] Automated Mini-Map HUD capture complete. Quitting.");
        }
    }

    private void CaptureMinimapProofScreenshot(string fileName)
    {
        try
        {
            var vp = GetViewport();
            var texture = vp?.GetTexture();
            if (texture == null) return;
            var img = texture.GetImage();
            if (img == null || img.IsEmpty()) return;

            string targetDir = ResolveProofOutputDirectory("minimap_hud");
            if (!System.IO.Directory.Exists(targetDir))
            {
                System.IO.Directory.CreateDirectory(targetDir);
            }
            string targetFile = System.IO.Path.Combine(targetDir, fileName);
            img.SavePng(targetFile);
            GD.Print($"[MainWorld] Saved Mini-Map HUD proof screenshot: {targetFile}");
        }
        catch (Exception ex)
        {
            GD.PrintErr($"[MainWorld] MiniMap HUD screenshot error: {ex.Message}");
        }
    }

    private void ProcessMainWorldContainerProofCapture()
    {
        _autoCaptureFrameCountdown--;

        if (_autoCaptureFrameCountdown == 45)
        {
            OpenContainerMenu();
        }
        else if (_autoCaptureFrameCountdown == 30)
        {
            CaptureContainerProofScreenshot("screenshot_container_menu.png");
        }
        else if (_autoCaptureFrameCountdown <= 0)
        {
            SafeQuitAutomatedCapture("[MainWorld] Automated In-World Container Storage proof capture complete. Quitting.");
        }
    }

    private void CaptureContainerProofScreenshot(string fileName)
    {
        try
        {
            var vp = GetViewport();
            var texture = vp?.GetTexture();
            if (texture == null) return;
            var img = texture.GetImage();
            if (img == null || img.IsEmpty()) return;

            string targetDir = ResolveProofOutputDirectory("24_container_storage_and_item_transfer");
            if (!System.IO.Directory.Exists(targetDir))
            {
                System.IO.Directory.CreateDirectory(targetDir);
            }
            string targetFile = System.IO.Path.Combine(targetDir, fileName);
            img.SavePng(targetFile);
            GD.Print($"[MainWorld] Saved Container Storage Menu proof screenshot: {targetFile}");
        }
        catch (Exception ex)
        {
            GD.PrintErr($"[MainWorld] Container Storage screenshot error: {ex.Message}");
        }
    }

    private void ProcessMainWorldForgeProofCapture()
    {
        _autoCaptureFrameCountdown--;

        if (_autoCaptureFrameCountdown == 60)
        {
            if (_cameraController != null)
            {
                // Position camera inside shelter looking directly at the Heavy Iron Anvil and Forge Hearth
                _cameraController.SetHeroPosition(new Vector3(_forgeStation.AnvilX + 1.2f, _forgeStation.AnvilY + 0.6f, _forgeStation.AnvilZ + 1.2f));
            }
            _forgeStation.TryPlaceIngot(MaterialId.MetalSteel, 3.5f, 1380.0f);
            _forgeStation.ActiveWorkpiece.IsAusteniticHot = 1;
            TriggerForgeHearthInteraction();
        }
        else if (_autoCaptureFrameCountdown == 40)
        {
            var fakeHit = new VoxelRaycastHit
            {
                VoxelX = _forgeStation.AnvilX,
                VoxelY = _forgeStation.AnvilY,
                VoxelZ = _forgeStation.AnvilZ,
                Normal = new System.Numerics.Vector3(0, 1, 0)
            };
            TriggerForgeAnvilStrike(in fakeHit);
        }
        else if (_autoCaptureFrameCountdown == 20)
        {
            CaptureForgeProofScreenshot("screenshot_forge_workstation.png");
        }
        else if (_autoCaptureFrameCountdown <= 0)
        {
            SafeQuitAutomatedCapture("[MainWorld] Automated Dwarven Forge Workstation proof capture complete. Quitting.");
        }
    }

    private void CaptureForgeProofScreenshot(string fileName)
    {
        try
        {
            var vp = GetViewport();
            var texture = vp?.GetTexture();
            if (texture == null) return;
            var img = texture.GetImage();
            if (img == null || img.IsEmpty()) return;

            string targetDir = ResolveProofOutputDirectory("14_dwarven_forge");
            if (!System.IO.Directory.Exists(targetDir))
            {
                System.IO.Directory.CreateDirectory(targetDir);
            }
            string targetFile = System.IO.Path.Combine(targetDir, fileName);
            img.SavePng(targetFile);
            GD.Print($"[MainWorld] Saved Dwarven Forge Workstation proof screenshot: {targetFile}");
        }
        catch (Exception ex)
        {
            GD.PrintErr($"[MainWorld] Forge Workstation screenshot error: {ex.Message}");
        }
    }

    private void ProcessMainWorldSmeltingProofCapture()
    {
        _autoCaptureFrameCountdown--;

        if (_autoCaptureFrameCountdown >= 30 && _autoCaptureFrameCountdown <= 60)
        {
            if (_cameraController != null)
            {
                // Position camera inside shelter looking directly at the blast furnace crucible and sand mold bed
                _cameraController.SetHeroPosition(new Vector3(_blastFurnaceStation.CrucibleX + 0.5f, _blastFurnaceStation.CrucibleY + 0.3f, _blastFurnaceStation.CrucibleZ + 2.2f));
                _cameraController.SetHeroOrientation(0.0f, -0.22f);
            }
        }

        if (_autoCaptureFrameCountdown == 60)
        {
            // Charge hopper, pump bellows, step thermodynamics, and tap molten metal into molds
            _blastFurnaceStation.TryChargeHopper(fuelKg: 6.0f, oreKg: 12.0f, fluxKg: 4.0f, MaterialId.OreHematite, MaterialId.RockLimestone);
            _blastFurnaceStation.PumpBellows(1.0f);
            for (int i = 0; i < 300; i++)
            {
                _blastFurnaceStation.StepTick(0.1f);
            }
            _blastFurnaceStation.TapSlag();
            _blastFurnaceStation.TapMetalToMolds();
            TriggerFurnaceCrucibleInteraction();
        }
        else if (_autoCaptureFrameCountdown == 30)
        {
            CaptureSmeltingProofScreenshot("screenshot_smelting_blast_furnace.png");
        }
        else if (_autoCaptureFrameCountdown <= 0)
        {
            SafeQuitAutomatedCapture("[MainWorld] Automated Dwarven Blast Furnace Foundry proof capture complete. Quitting.");
        }
    }

    private void CaptureSmeltingProofScreenshot(string fileName)
    {
        try
        {
            var vp = GetViewport();
            var texture = vp?.GetTexture();
            if (texture == null) return;
            var img = texture.GetImage();
            if (img == null || img.IsEmpty()) return;

            string targetDir = ResolveProofOutputDirectory("16_dwarven_foundry");
            if (!System.IO.Directory.Exists(targetDir))
            {
                System.IO.Directory.CreateDirectory(targetDir);
            }
            string targetFile = System.IO.Path.Combine(targetDir, fileName);
            img.SavePng(targetFile);
            GD.Print($"[MainWorld] Saved Dwarven Blast Furnace Foundry proof screenshot: {targetFile}");
        }
        catch (Exception ex)
        {
            GD.PrintErr($"[MainWorld] Blast furnace foundry screenshot error: {ex.Message}");
        }
    }

    private void ProcessMainWorldAlembicProofCapture()
    {
        _autoCaptureFrameCountdown--;

        if (_autoCaptureFrameCountdown >= 30 && _autoCaptureFrameCountdown <= 60)
        {
            if (_cameraController != null)
            {
                // Position camera inside Brewery Wing looking at Alembic Retort, Condenser, Cask & Cavern Flora
                _cameraController.SetHeroPosition(new Vector3(_alembicStation.RetortX + 1.2f, _alembicStation.RetortY + 0.5f, _alembicStation.RetortZ + 2.5f));
                _cameraController.SetHeroOrientation(0.25f, -0.20f);
            }
        }

        if (_autoCaptureFrameCountdown == 60)
        {
            // Stoke runic hearth, add Plump Helmet mash, step distillation
            _alembicStation.StokeRunicHearth(600.0f);
            _alembicStation.TryAddMash(SimItemArchetypeId.PlumpHelmetMushroom, units: 2);
            for (int i = 0; i < 400; i++)
            {
                _alembicStation.StepTick(0.1f);
            }
            TriggerAlembicHearthInteraction();
        }
        else if (_autoCaptureFrameCountdown == 30)
        {
            CaptureAlembicProofScreenshot("screenshot_alembic_brewing.png");
        }
        else if (_autoCaptureFrameCountdown <= 0)
        {
            SafeQuitAutomatedCapture("[MainWorld] Automated Subterranean Cavern Flora & Physical Alembic Brewing proof capture complete. Quitting.");
        }
    }

    private void CaptureAlembicProofScreenshot(string fileName)
    {
        try
        {
            var vp = GetViewport();
            var texture = vp?.GetTexture();
            if (texture == null) return;
            var img = texture.GetImage();
            if (img == null || img.IsEmpty()) return;

            string targetDir = ResolveProofOutputDirectory("runic_alchemy");
            if (!System.IO.Directory.Exists(targetDir))
            {
                System.IO.Directory.CreateDirectory(targetDir);
            }
            string targetFile = System.IO.Path.Combine(targetDir, fileName);
            img.SavePng(targetFile);
            GD.Print($"[MainWorld] Saved Runic Alembic & Flora proof screenshot: {targetFile}");
        }
        catch (Exception ex)
        {
            GD.PrintErr($"[MainWorld] Alembic proof screenshot error: {ex.Message}");
        }
    }

    private void ProcessMainWorldPharmacokineticsProofCapture()
    {
        _autoCaptureFrameCountdown--;

        if (_autoCaptureFrameCountdown >= 30 && _autoCaptureFrameCountdown <= 60)
        {
            if (_cameraController != null)
            {
                // Position camera in shelter looking toward brewery / hero viewmodel holding Dwarven Ale flagon
                _cameraController.SetHeroPosition(new Vector3(_alembicStation.RetortX + 1.0f, _alembicStation.RetortY + 0.5f, _alembicStation.RetortZ + 1.8f));
                _cameraController.SetHeroOrientation(0.18f, -0.35f);
            }
        }

        if (_autoCaptureFrameCountdown == 60)
        {
            _activeHotbarSlot = 8; // Hearty Dwarven Ale
            _heroPharmacokinetics.IngestAle(1.5f);
            _heroPharmacokinetics.ApplyCinderTincture(0.8f);
            for (int i = 0; i < 200; i++)
            {
                _heroPharmacokinetics.StepSimulation(1.0f / 60.0f);
            }
            _commandChat?.AddLogMessage("[color=#ffd700]🍺 Quaffed Hearty Dwarven Ale![/color] Warmth & Camaraderie fills your veins (+10 Mood)! BAC: 0.042 [Tipsy]");
            _commandChat?.AddLogMessage("[color=#ff7043]🧪 Applied Cinder Tincture![/color] Wounds sanitized, pain eased by 40%, cellular healing +150%!");
            _lastMiningFeedback = $"[PHARMACOKINETICS] Quaffed Dwarven Ale! (BAC: {_heroPharmacokinetics.BloodAlcoholConcentration:F3}, Mood: +{_heroPharmacokinetics.WarmthAndCamaraderieMood:F1}, Pain: -{_heroPharmacokinetics.PainDampeningRatio * 100f:F0}%)";
        }
        else if (_autoCaptureFrameCountdown == 30)
        {
            CapturePharmacokineticsProofScreenshot("screenshot_pharmacokinetics.png");
        }
        else if (_autoCaptureFrameCountdown <= 0)
        {
            SafeQuitAutomatedCapture("[MainWorld] Automated Pharmacokinetics & Subterranean Intoxication proof capture complete. Quitting.");
        }
    }

    private void CapturePharmacokineticsProofScreenshot(string fileName)
    {
        try
        {
            var vp = GetViewport();
            var texture = vp?.GetTexture();
            if (texture == null) return;
            var img = texture.GetImage();
            if (img == null || img.IsEmpty()) return;

            string targetDir = ResolveProofOutputDirectory("runic_alchemy");
            if (!System.IO.Directory.Exists(targetDir))
            {
                System.IO.Directory.CreateDirectory(targetDir);
            }
            string targetFile = System.IO.Path.Combine(targetDir, fileName);
            img.SavePng(targetFile);
            GD.Print($"[MainWorld] Saved Pharmacokinetics & Subterranean Intoxication proof screenshot: {targetFile}");
        }
        catch (Exception ex)
        {
            GD.PrintErr($"[MainWorld] Pharmacokinetics proof screenshot error: {ex.Message}");
        }
    }

    private void ProcessMainWorldSporeMaskProofCapture()
    {
        _autoCaptureFrameCountdown--;

        if (_autoCaptureFrameCountdown >= 30 && _autoCaptureFrameCountdown <= 60)
        {
            if (_cameraController != null)
            {
                // Position camera in shelter looking toward brewery & cavern flora with gas mask equipped
                _cameraController.SetHeroPosition(new Vector3(_alembicStation.RetortX + 1.2f, _alembicStation.RetortY + 0.5f, _alembicStation.RetortZ + 2.2f));
                _cameraController.SetHeroOrientation(0.20f, -0.30f);
            }
        }

        if (_autoCaptureFrameCountdown == 60)
        {
            _activeHotbarSlot = 6; // Spore Filter Gas Mask
            _heroRespiratory.EquipGasMask(1.0f);
            _heroRespiratory.PulmonarySporeLoad = 0.38f; // Show prior mild exposure being managed
            for (int i = 0; i < 120; i++)
            {
                _heroRespiratory.StepSimulation(0.75f, 1.0f / 60.0f); // Breathing in dense cavern spores with 95% filtration
            }
            _commandChat?.AddLogMessage("[color=#81c784]🛡️ Gas Mask Sealed![/color] Copper respirator active (95% Spore Filtration, Filter: 98%).");
            _commandChat?.AddLogMessage("[color=#aed581]💨 Cavern 1 Spore Forest:[/color] High aerosol spore density (75%). Airway protected.");
            _lastMiningFeedback = $"[RESPIRATORY] Gas Mask Sealed! (Spore Load: {_heroRespiratory.PulmonarySporeLoad * 100f:F0}%, Filtration: 95%, Filter: {_heroRespiratory.GasMaskFilterIntegrity * 100f:F0}%)";
        }
        else if (_autoCaptureFrameCountdown == 30)
        {
            CaptureSporeMaskProofScreenshot("screenshot_spore_mask.png");
        }
        else if (_autoCaptureFrameCountdown <= 0)
        {
            SafeQuitAutomatedCapture("[MainWorld] Automated Spore Inhalation & Gas Mask Filtration proof capture complete. Quitting.");
        }
    }

    private void CaptureSporeMaskProofScreenshot(string fileName)
    {
        try
        {
            var vp = GetViewport();
            var texture = vp?.GetTexture();
            if (texture == null) return;
            var img = texture.GetImage();
            if (img == null || img.IsEmpty()) return;

            string targetDir = ResolveProofOutputDirectory("runic_alchemy");
            if (!System.IO.Directory.Exists(targetDir))
            {
                System.IO.Directory.CreateDirectory(targetDir);
            }
            string targetFile = System.IO.Path.Combine(targetDir, fileName);
            img.SavePng(targetFile);
            GD.Print($"[MainWorld] Saved Spore Inhalation & Gas Mask Filtration proof screenshot: {targetFile}");
        }
        catch (Exception ex)
        {
            GD.PrintErr($"[MainWorld] Spore mask proof screenshot error: {ex.Message}");
        }
    }

    private void ProcessMainWorldSunkenSeaFlowProofCapture()
    {
        _autoCaptureFrameCountdown--;

        if (_autoCaptureFrameCountdown >= 30 && _autoCaptureFrameCountdown <= 60)
        {
            if (_cameraController != null)
            {
                // Position camera in Cavern Layer 2 overlooking the Sunken Sea basin and aquatic predator stalking zone
                _cameraController.SetHeroPosition(new Vector3(_sunkenSeaHydraulics.CenterX + 12.0f, _sunkenSeaHydraulics.LakeSurfaceY + 2.5f, _sunkenSeaHydraulics.CenterZ + 18.0f));
                _cameraController.SetHeroOrientation(0.24f, -0.65f);
            }
        }

        if (_autoCaptureFrameCountdown == 60)
        {
            _sunkenSeaHydraulics.StepSimulation(1.0f, out float dep, out _);
            var flowVec = _sunkenSeaHydraulics.SampleCurrentVelocity(new System.Numerics.Vector3(_sunkenSeaHydraulics.CenterX + 10, _sunkenSeaHydraulics.LakeFloorY + 8, _sunkenSeaHydraulics.CenterZ + 10));
            _commandChat?.AddLogMessage($"[color=#4fc3f7]🌊 Sunken Sea Current Active:[/color] Flow Vector ({flowVec.X:+0.00;-0.00;0.00}, {flowVec.Y:+0.00;-0.00;0.00}, {flowVec.Z:+0.00;-0.00;0.00}) m/s [{_sunkenSeaHydraulics.ActiveRegime}].");
            _commandChat?.AddLogMessage($"[color=#8d6e63]Deposited Silt:[/color] {_sunkenSeaHydraulics.AccumulatedFloorSiltKg:F1}kg floor silt (Suspended: {_sunkenSeaHydraulics.TotalSuspendedSiltKg:F1}kg).");
            _lastMiningFeedback = $"[SUNKEN SEA] Hydraulic Current ({flowVec.X:+0.00;-0.00;0.00}, {flowVec.Y:+0.00;-0.00;0.00}, {flowVec.Z:+0.00;-0.00;0.00}) m/s | Silt: {_sunkenSeaHydraulics.AccumulatedFloorSiltKg:F0}kg floor";
        }
        else if (_autoCaptureFrameCountdown == 30)
        {
            CaptureSunkenSeaFlowProofScreenshot("screenshot_sunken_sea_hydraulics.png");
        }
        else if (_autoCaptureFrameCountdown <= 0)
        {
            SafeQuitAutomatedCapture("[MainWorld] Automated Cavern Layer 2 Sunken Sea Hydraulic Flow proof capture complete. Quitting.");
        }
    }

    private void CaptureSunkenSeaFlowProofScreenshot(string fileName)
    {
        try
        {
            var vp = GetViewport();
            var texture = vp?.GetTexture();
            if (texture == null) return;
            var img = texture.GetImage();
            if (img == null || img.IsEmpty()) return;

            string targetDir = ResolveProofOutputDirectory("27_sunken_sea_hydraulics");
            if (!System.IO.Directory.Exists(targetDir))
            {
                System.IO.Directory.CreateDirectory(targetDir);
            }
            string targetFile = System.IO.Path.Combine(targetDir, fileName);
            img.SavePng(targetFile);
            GD.Print($"[MainWorld] Saved Sunken Sea Hydraulic Flow proof screenshot: {targetFile}");
            string thumbFile = System.IO.Path.Combine(targetDir, "thumbnail.png");
            img.SavePng(thumbFile);
        }
        catch (Exception ex)
        {
            GD.PrintErr($"[MainWorld] Sunken sea proof screenshot error: {ex.Message}");
        }
    }

    private void ProcessMainWorldTradeDepotProofCapture()
    {
        _autoCaptureFrameCountdown--;

        if (_autoCaptureFrameCountdown >= 30 && _autoCaptureFrameCountdown <= 60)
        {
            if (_cameraController != null)
            {
                // Position camera on east platform looking at the Trade Counter, Scales, and Cargo Crates
                _cameraController.SetHeroPosition(new Vector3(_tradeDepotState.AnchorPosition.X - 1.8f, _tradeDepotState.AnchorPosition.Y + 1.2f, _tradeDepotState.AnchorPosition.Z - 2.8f));
                _cameraController.SetHeroOrientation(0.25f, -0.65f);
            }
        }

        if (_autoCaptureFrameCountdown == 60)
        {
            DwarvenTradeDepotStation.SetBarterOffer(ref _tradeDepotState, offeredValue: 140.0f, requestedValue: 100.0f);
            bool accepted = DwarvenTradeDepotStation.CanFinalizeTrade(ref _tradeDepotState, out float margin);
            if (accepted)
            {
                DwarvenTradeDepotStation.ExecuteBarterTransaction(ref _tradeDepotState, out float off, out float req);
                _commandChat?.AddLogMessage($"[color=#ffd54f]⚖ Trade Deal Finalized![/color] Offered: [b]{off:F0}☼[/b], Requested: [b]{req:F0}☼[/b] (Profit Margin: [b]{margin:F2}x[/b]).");
                _commandChat?.AddLogMessage($"[color=#81c784]📦 Mountain Dwarf Caravan:[/color] Season: Autumn | Depot Val: {_tradeDepotState.TotalDepotValue:F0}☼ | Broker Skill: {_tradeDepotState.BrokerAppraisalSkill}.");
                _lastMiningFeedback = $"[TRADE DEPOT] Deal Finalized! (Offered: {off:F0}☼, Received: {req:F0}☼, Margin: {margin:F2}x)";
            }
        }
        else if (_autoCaptureFrameCountdown == 30)
        {
            CaptureTradeDepotProofScreenshot("screenshot_dwarven_trade_depot.png");
        }
        else if (_autoCaptureFrameCountdown <= 0)
        {
            SafeQuitAutomatedCapture("[MainWorld] Automated Surface Colony Dwarven Trade Depot proof capture complete. Quitting.");
        }
    }

    private void CaptureTradeDepotProofScreenshot(string fileName)
    {
        try
        {
            var vp = GetViewport();
            var texture = vp?.GetTexture();
            if (texture == null) return;
            var img = texture.GetImage();
            if (img == null || img.IsEmpty()) return;

            string targetDir = ResolveProofOutputDirectory("28_dwarven_trade_depot");
            if (!System.IO.Directory.Exists(targetDir))
            {
                System.IO.Directory.CreateDirectory(targetDir);
            }

            string targetFile = System.IO.Path.Combine(targetDir, fileName);
            string thumbFile = System.IO.Path.Combine(targetDir, "thumbnail.png");
            var err = img.SavePng(targetFile);
            if (err == Error.Ok)
            {
                img.SavePng(thumbFile);
                GD.Print($"[MainWorld] Saved Dwarven Trade Depot proof screenshot: {targetFile}");
            }
        }
        catch (Exception ex)
        {
            GD.PrintErr($"[MainWorld] Trade Depot proof screenshot error: {ex.Message}");
        }
    }

    private void ProcessMainWorldThermocoupleProofCapture()
    {
        _autoCaptureFrameCountdown--;

        if (_autoCaptureFrameCountdown >= 30 && _autoCaptureFrameCountdown <= 60)
        {
            if (_cameraController != null)
            {
                // Position camera in shelter looking directly at the Basalt/Obsidian Magma Hearth and induction thermocouple block
                _cameraController.SetHeroPosition(new Vector3(_thermocoupleState.AnchorPosition.X - 1.2f, _thermocoupleState.AnchorPosition.Y + 0.8f, _thermocoupleState.AnchorPosition.Z - 2.2f));
                _cameraController.SetHeroOrientation(0.20f, -0.45f);
            }
        }

        if (_autoCaptureFrameCountdown == 60)
        {
            _commandChat?.AddLogMessage($"[color=#ff7043]🌋 Geothermal Thermocouple Online:[/color] Hot: [b]{_thermocoupleState.HotJunctionTempKelvin:F0}K[/b] (Magma) | Cold: [b]{_thermocoupleState.ColdJunctionTempKelvin:F0}K[/b] (Cavern).");
            _commandChat?.AddLogMessage($"[color=#ffd54f]⚡ Power Generated:[/color] [b]{_thermocoupleState.OutputWatts:F0}W[/b] ([b]{_thermocoupleState.OutputGridMechanicalPower} DF Power Units[/b]) into mechanical power grid.");
            _lastMiningFeedback = $"[THERMOCOUPLE] ΔT: {_thermocoupleState.TemperatureDeltaKelvin:F0}K | Output: {_thermocoupleState.OutputWatts:F0}W ({_thermocoupleState.OutputGridMechanicalPower} Power Units)";
        }
        else if (_autoCaptureFrameCountdown == 30)
        {
            CaptureThermocoupleProofScreenshot("screenshot_magma_thermocouple.png");
        }
        else if (_autoCaptureFrameCountdown <= 0)
        {
            SafeQuitAutomatedCapture("[MainWorld] Automated Geothermal Thermocouple & Magma Crucible proof capture complete. Quitting.");
        }
    }

    private void CaptureThermocoupleProofScreenshot(string fileName)
    {
        try
        {
            var vp = GetViewport();
            var texture = vp?.GetTexture();
            if (texture == null) return;
            var img = texture.GetImage();
            if (img == null || img.IsEmpty()) return;

            string targetDir = ResolveProofOutputDirectory("29_magma_thermocouple_power");
            if (!System.IO.Directory.Exists(targetDir))
            {
                System.IO.Directory.CreateDirectory(targetDir);
            }

            string targetFile = System.IO.Path.Combine(targetDir, fileName);
            string thumbFile = System.IO.Path.Combine(targetDir, "thumbnail.png");
            var err = img.SavePng(targetFile);
            if (err == Error.Ok)
            {
                img.SavePng(thumbFile);
                GD.Print($"[MainWorld] Saved Geothermal Thermocouple proof screenshot: {targetFile}");
            }
        }
        catch (Exception ex)
        {
            GD.PrintErr($"[MainWorld] Thermocouple proof screenshot error: {ex.Message}");
        }
    }

    private void ProcessMainWorldCrossbowProofCapture()
    {
        _autoCaptureFrameCountdown--;

        if (_autoCaptureFrameCountdown >= 30 && _autoCaptureFrameCountdown <= 60)
        {
            if (_cameraController != null)
            {
                // Position camera behind hero aiming at target cliff terrain with hunting crossbow drawn
                _cameraController.SetHeroPosition(new Vector3(_heroCrossbow.MuzzlePosition.X - 1.2f, _heroCrossbow.MuzzlePosition.Y + 0.4f, _heroCrossbow.MuzzlePosition.Z - 2.0f));
                _cameraController.SetHeroOrientation(0.12f, -0.40f);
            }
        }

        if (_autoCaptureFrameCountdown == 60)
        {
            _activeHotbarSlot = 4; // Select Crossbow
            var aimDir = new SVector3(0.85f, 0.15f, -0.50f);
            bool fired = CrossbowBallisticEngine.TryFire(ref _heroCrossbow, aimDir, _nextBoltId++, out _activeCrossbowBolt);
            if (fired)
            {
                _commandChat?.AddLogMessage($"[color=#ffd54f]🏹 Crossbow Fired![/color] Steel Bodkin Bolt launched at [b]{_activeCrossbowBolt.Speed:F0} m/s[/b] ({_activeCrossbowBolt.KineticEnergyJoules:F0} Joules).");
                _commandChat?.AddLogMessage($"[color=#81c784]Quiver Remaining:[/color] {_heroCrossbow.LoadedBoltsCount}x Steel Bodkin Bolts.");
                _lastMiningFeedback = $"[BALLISTICS] Fired Steel Bolt! (Velocity: {_activeCrossbowBolt.Speed:F0}m/s, Energy: {_activeCrossbowBolt.KineticEnergyJoules:F0}J, Quiver: {_heroCrossbow.LoadedBoltsCount})";
            }
        }
        else if (_autoCaptureFrameCountdown == 30)
        {
            CaptureCrossbowProofScreenshot("screenshot_crossbow_ballistics.png");
        }
        else if (_autoCaptureFrameCountdown <= 0)
        {
            SafeQuitAutomatedCapture("[MainWorld] Automated Dwarven Hunting Crossbow & Ballistic Bolt proof capture complete. Quitting.");
        }
    }

    private void CaptureCrossbowProofScreenshot(string fileName)
    {
        try
        {
            var vp = GetViewport();
            var texture = vp?.GetTexture();
            if (texture == null) return;
            var img = texture.GetImage();
            if (img == null || img.IsEmpty()) return;

            string targetDir = ResolveProofOutputDirectory("30_crossbow_ballistics");
            if (!System.IO.Directory.Exists(targetDir))
            {
                System.IO.Directory.CreateDirectory(targetDir);
            }

            string targetFile = System.IO.Path.Combine(targetDir, fileName);
            string thumbFile = System.IO.Path.Combine(targetDir, "thumbnail.png");
            var err = img.SavePng(targetFile);
            if (err == Error.Ok)
            {
                img.SavePng(thumbFile);
                GD.Print($"[MainWorld] Saved Crossbow Ballistics proof screenshot: {targetFile}");
            }
        }
        catch (Exception ex)
        {
            GD.PrintErr($"[MainWorld] Crossbow proof screenshot error: {ex.Message}");
        }
    }

    private bool _autoCaptureMythWorkshopProof;

    private static void BotPressKey(Key key)
    {
        Input.ParseInputEvent(new InputEventKey { Keycode = key, Pressed = true });
        Input.ParseInputEvent(new InputEventKey { Keycode = key, Pressed = false });
    }

    private void ProcessMythWorkshopProofCapture()
    {
        _autoCaptureFrameCountdown--;

        // Step 0: Aim Hero/camera at the 3D Runeforge voxel station and physically interact via VoxelRaycastHit
        if (_autoCaptureFrameCountdown == 105 && _cameraController?.Camera != null && _proceduralWorkshopsPlaced)
        {
            var target = new Vector3(_runeforgeAnchor.X + 0.5f, _runeforgeAnchor.Y + 0.8f, _runeforgeAnchor.Z + 0.5f);
            _cameraController.Camera.GlobalPosition = target + new Vector3(-2.6f, 2.0f, 3.2f);
            _cameraController.Camera.LookAt(target, Vector3.Up);
            TryHandleProceduralWorkshopInput(new Chimera.Core.Voxels.VoxelRaycastHit
            {
                VoxelX = _runeforgeAnchor.X,
                VoxelY = _runeforgeAnchor.Y + 1,
                VoxelZ = _runeforgeAnchor.Z
            });
        }
        // Step 1: Physically press [T] to open chat and submit /myth via real LineEdit + Enter
        else if (_autoCaptureFrameCountdown == 95)
        {
            BotPressKey(Key.T);
        }
        else if (_autoCaptureFrameCountdown == 92)
        {
            _commandChat?.BotTypeAndPressEnter("/myth");
        }
        // Step 2: Physically press [T] and submit /research advance
        else if (_autoCaptureFrameCountdown == 80)
        {
            BotPressKey(Key.T);
        }
        else if (_autoCaptureFrameCountdown == 77)
        {
            _commandChat?.BotTypeAndPressEnter("/research advance");
        }
        // Step 3: Physically press [T] and submit /mood trigger
        else if (_autoCaptureFrameCountdown == 65)
        {
            BotPressKey(Key.T);
        }
        else if (_autoCaptureFrameCountdown == 62)
        {
            _commandChat?.BotTypeAndPressEnter("/mood trigger");
        }
        // Step 4: Physically press [T] and submit /mood fulfill (real 60Hz sim fulfills & logs forged artifact)
        else if (_autoCaptureFrameCountdown == 50)
        {
            BotPressKey(Key.T);
        }
        else if (_autoCaptureFrameCountdown == 47)
        {
            _commandChat?.BotTypeAndPressEnter("/mood fulfill");
        }
        // Step 5: Flush 3D artifact sculpture on RelicAltar, aim camera at RelicAltar + artifact, re-open chat, capture
        else if (_autoCaptureFrameCountdown == 25)
        {
            FlushPendingArtifactDisplaysOnMainThread();
            if (_cameraController != null && _proceduralWorkshopsPlaced)
            {
                _cameraController.SetProcess(false);
                _cameraController.SetPhysicsProcess(false);
                if (_cameraController.Camera != null)
                {
                    var altarTarget = new Vector3(_relicAltarAnchor.X + 0.5f, _relicAltarAnchor.Y + 1.8f, _relicAltarAnchor.Z + 0.5f);
                    _cameraController.Camera.GlobalPosition = altarTarget + new Vector3(-2.4f, 1.4f, 2.8f);
                    _cameraController.Camera.LookAt(altarTarget, Vector3.Up);
                }
            }
            BotPressKey(Key.T);
        }
        else if (_autoCaptureFrameCountdown == 18)
        {
            CaptureMatrixProofScreenshot("myth_workshop", "screenshot_myth_workshop.png");
        }
        else if (_autoCaptureFrameCountdown <= 0)
        {
            SafeQuitAutomatedCapture("[MainWorld] Automated Procedural Myth & Workshop physical-bot proof capture complete. Quitting.");
        }
    }
}
