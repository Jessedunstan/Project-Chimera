using Godot;
using Chimera.Core.Ecology;
using Chimera.Core.Macro.Items;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Micro.AI;
using Chimera.Core.Voxels;
using Chimera.Presentation.Godot.Camera;
using Chimera.Presentation.Godot.Game;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Right-click placement hooks of _UnhandledInput: checks, materials, bucket, crucible, crops, blocks.
/// </summary>
public partial class MainWorld
{
    /// <summary>Right click placement checks: invalid target cell or hero body overlap. True: the event is consumed (placement is blocked).</summary>
    private bool TryHandlePlacementBlockedInput(VoxelRaycastHit hit)
    {
        var verdict = VoxelPlacementRules.ValidateTarget(_voxelWorld, in hit);
        if (verdict != VoxelPlacementRules.PlacementVerdict.Valid)
        {
            _lastMiningFeedback = $"Cannot place block: target cell ({hit.PlaceX}, {hit.PlaceY}, {hit.PlaceZ}) is {verdict}.";
            return true;
        }

        var heroBounds = _snapshotBuffer.Current.HeroKinematicState.Bounds;
        if (VoxelPlacementRules.CellOverlapsBody(hit.PlaceX, hit.PlaceY, hit.PlaceZ, heroBounds.Min, heroBounds.Max))
        {
            _lastMiningFeedback = $"Cannot place block at ({hit.PlaceX}, {hit.PlaceY}, {hit.PlaceZ}): blocked by hero body!";
            return true;
        }
        return false;
    }

    /// <summary>Right click placement from the Architect menu or the Creative material. True: the event is consumed.</summary>
    private bool TryHandleArchitectOrMaterialPlacementInput(int placeX, int placeY, int placeZ)
    {
        // Check Architect Menu selection in Commander Mode first -> dispatch autonomous 3D construction job to PawnJobDriver3D
        if (_cameraController.Mode == CameraMode.CommanderOrbit &&
            _architectMenu != null &&
            _architectMenu.CurrentSelection.Material != MaterialId.None &&
            !GameManager.IsCreativeMode)
        {
            var sel = _architectMenu.CurrentSelection;
            var order = ArchitectDesignationOrder.CreateConstructStructure(placeX, placeY, placeZ, sel.Material);
            _pendingArchitectOrders.Enqueue(order);
            _lastMiningFeedback = $"Architect Construction Order: [{sel.Name}] -> Colonist building at ({placeX}, {placeY}, {placeZ})";
            return true;
        }

        // Creative Mode or direct placement
        MaterialId customMat = MaterialId.None;
        if (_architectMenu != null && _architectMenu.CurrentSelection.Material != MaterialId.None)
        {
            customMat = _architectMenu.CurrentSelection.Material;
        }
        else if (GameManager.IsCreativeMode && _creativeEquippedMaterial != MaterialId.None)
        {
            customMat = _creativeEquippedMaterial;
        }

        if (customMat != MaterialId.None)
        {
            _pendingEdits.Enqueue(new VoxelEditAction(placeX, placeY, placeZ, customMat, IsMine: false));
            _placementAudioPlayer?.Play();
            string matName = MaterialRegistry.GetMaterialName(customMat);
            _lastMiningFeedback = $"Constructed {matName} at ({placeX}, {placeY}, {placeZ}) [Placement]";
            return true;
        }
        return false;
    }

    /// <summary>Right click with a water bucket: scoop, quench magma, or pour water. True: the event is consumed.</summary>
    private bool TryHandleWaterBucketInput(VoxelRaycastHit hit, int placeX, int placeY, int placeZ, SimItemArchetypeId heldArchetype)
    {
        // Water Bucket / Runic Spring Bucket with Authentic DF Thermal Quenching (Water + Magma -> Obsidian) and 12L Mass Conservation
        if (heldArchetype == SimItemArchetypeId.IronBandedWaterBucket || heldArchetype == SimItemArchetypeId.RunicSpringBucket)
        {
            var targetV = _voxelWorld.GetVoxel(hit.VoxelX, hit.VoxelY, hit.VoxelZ);
            var placeV = _voxelWorld.GetVoxel(placeX, placeY, placeZ);

            if (targetV.Material == MaterialId.LiquidWater)
            {
                if (_heroWaterBucketState.IsFull)
                {
                    TriggerAlertBanner("💧 BUCKET FULL: 12.0L capacity reached (14.50 kg gross mass)!", 2.5f, new Color(0.4f, 0.8f, 1.0f));
                    return true;
                }

                if (_heroWaterBucketState.TryScoopFluid(MaterialId.LiquidWater, 285.0f))
                {
                    _placementAudioPlayer?.Play();
                    _lastMiningFeedback = $"💧 BUCKET FILLED: Scooped {_heroWaterBucketState.CurrentFluidVolumeLiters:F1}L spring water (Gross: {_heroWaterBucketState.TotalMassKg:F2} kg)!";
                    TriggerAlertBanner($"💧 BUCKET FILLED: {_heroWaterBucketState.CurrentFluidVolumeLiters:F1}L water (Gross: {_heroWaterBucketState.TotalMassKg:F2} kg)!", 3.0f, new Color(0.4f, 0.8f, 1.0f));
                    _commandChat?.AddLogMessage($"[color=#4fc3f7]💧 Bucket Refilled:[/color] Scooped {_heroWaterBucketState.CurrentFluidVolumeLiters:F1}L water at ({hit.VoxelX}, {hit.VoxelY}, {hit.VoxelZ}).");
                }
                return true;
            }

            if (_heroWaterBucketState.IsEmpty)
            {
                TriggerAlertBanner("💧 BUCKET EMPTY: Container holds 0.0L water! Scoop from a subterranean water pool first.", 2.5f, new Color(1.0f, 0.4f, 0.4f));
                _lastMiningFeedback = "💧 BUCKET EMPTY: Cannot pour with an empty bucket.";
                return true;
            }

            if (!_heroWaterBucketState.TryDischargeFluid(out var dischargedMat, out float dischargedLiters, out float dischargedTempK))
            {
                return true;
            }

            if (targetV.Material == MaterialId.LiquidMagma)
            {
                var magmaCell = new Chimera.Core.Macro.Thermodynamics.MagmaThermalCellState
                {
                    TemperatureKelvin = 1350.0f,
                    FluidVolumeM3 = 1.0f,
                    PhaseState = 0
                };
                Chimera.Core.Macro.Thermodynamics.MagmaObsidianQuenchingEngine.StepThermalContact(
                    ref magmaCell,
                    waterVolumeM3: dischargedLiters / 1000.0f,
                    waterTemperatureKelvin: dischargedTempK,
                    contactAreaM2: 1.0f,
                    dtSeconds: 1.0f / 60.0f,
                    out float heatJoules,
                    out float steamM3);

                MaterialId solidMat = magmaCell.SolidificationMaterial == (ushort)MaterialId.RockObsidian
                    ? MaterialId.RockObsidian
                    : MaterialId.RockBasalt;

                _voxelWorld.SetVoxel(hit.VoxelX, hit.VoxelY, hit.VoxelZ, Chimera.Core.Voxels.Voxel.CreateSolid(solidMat, 320).WithPlayerBuilt());
                _pendingEdits.Enqueue(new VoxelEditAction(hit.VoxelX, hit.VoxelY, hit.VoxelZ, solidMat, IsMine: false));
                _placementAudioPlayer?.Play();
                _arcaneParticleEmitter?.TriggerQuenchSteamBurst(new Vector3(hit.VoxelX + 0.5f, hit.VoxelY + 1.0f, hit.VoxelZ + 0.5f), steamM3);
                _lastMiningFeedback = $"🌋 RAPID THERMAL QUENCH! Magma solidified into {solidMat} ({steamM3:F1} m³ flash steam)!";
                TriggerAlertBanner($"🌋 RAPID THERMAL QUENCH! Magma solidified into {solidMat}!", 4.0f, new Color(0.85f, 0.4f, 1.0f));
                _commandChat?.AddLogMessage($"[color=#ba68c8]🌋 Rapid Thermal Quench![/color] {solidMat} formed, {steamM3:F1} m³ flash steam generated ({heatJoules / 1e6f:F1} MJ exchanged)!");
                _needsRemesh = true;
                return true;
            }
            if (placeV.Material == MaterialId.LiquidMagma)
            {
                var magmaCell = new Chimera.Core.Macro.Thermodynamics.MagmaThermalCellState
                {
                    TemperatureKelvin = 1350.0f,
                    FluidVolumeM3 = 1.0f,
                    PhaseState = 0
                };
                Chimera.Core.Macro.Thermodynamics.MagmaObsidianQuenchingEngine.StepThermalContact(
                    ref magmaCell,
                    waterVolumeM3: dischargedLiters / 1000.0f,
                    waterTemperatureKelvin: dischargedTempK,
                    contactAreaM2: 1.0f,
                    dtSeconds: 1.0f / 60.0f,
                    out float heatJoules,
                    out float steamM3);

                MaterialId solidMat = magmaCell.SolidificationMaterial == (ushort)MaterialId.RockObsidian
                    ? MaterialId.RockObsidian
                    : MaterialId.RockBasalt;

                _voxelWorld.SetVoxel(placeX, placeY, placeZ, Chimera.Core.Voxels.Voxel.CreateSolid(solidMat, 320).WithPlayerBuilt());
                _pendingEdits.Enqueue(new VoxelEditAction(placeX, placeY, placeZ, solidMat, IsMine: false));
                _placementAudioPlayer?.Play();
                _arcaneParticleEmitter?.TriggerQuenchSteamBurst(new Vector3(placeX + 0.5f, placeY + 1.0f, placeZ + 0.5f), steamM3);
                _lastMiningFeedback = $"🌋 RAPID THERMAL QUENCH! Magma solidified into {solidMat} ({steamM3:F1} m³ flash steam)!";
                TriggerAlertBanner($"🌋 RAPID THERMAL QUENCH! Magma solidified into {solidMat}!", 4.0f, new Color(0.85f, 0.4f, 1.0f));
                _commandChat?.AddLogMessage($"[color=#ba68c8]🌋 Rapid Thermal Quench![/color] {solidMat} formed, {steamM3:F1} m³ flash steam generated ({heatJoules / 1e6f:F1} MJ exchanged)!");
                _needsRemesh = true;
                return true;
            }

            // Normal Water Placement: 12L poured creates level 7 water cell
            _voxelWorld.SetVoxel(placeX, placeY, placeZ, Chimera.Core.Voxels.Voxel.CreateFluid(MaterialId.LiquidWater, 285, 7));
            _pendingEdits.Enqueue(new VoxelEditAction(placeX, placeY, placeZ, MaterialId.LiquidWater, IsMine: false));
            _placementAudioPlayer?.Play();
            _lastMiningFeedback = $"💧 Water Discharged: {dischargedLiters:F1}L subterranean water poured at ({placeX}, {placeY}, {placeZ})";
            TriggerAlertBanner($"💧 Water Discharged: {dischargedLiters:F1}L water poured!", 3.0f, new Color(0.4f, 0.8f, 1.0f));
            _commandChat?.AddLogMessage($"[color=#4fc3f7]💧 Water Discharged:[/color] {dischargedLiters:F1}L subterranean water at ({placeX}, {placeY}, {placeZ}).");
            _needsRemesh = true;
            return true;
        }
        return false;
    }

    /// <summary>Right click with a magma crucible: scoop, quench in water, or pour magma. True: the event is consumed.</summary>
    private bool TryHandleMagmaCrucibleInput(VoxelRaycastHit hit, int placeX, int placeY, int placeZ, SimItemArchetypeId heldArchetype)
    {
        // Magma Crucible with Authentic DF Thermal Quenching (Magma + Water -> Basalt) and 12L Mass Conservation
        if (heldArchetype == SimItemArchetypeId.VolcanicMagmaCrucible)
        {
            var targetV = _voxelWorld.GetVoxel(hit.VoxelX, hit.VoxelY, hit.VoxelZ);
            var placeV = _voxelWorld.GetVoxel(placeX, placeY, placeZ);

            if (targetV.Material == MaterialId.LiquidMagma)
            {
                if (_heroMagmaCrucibleState.IsFull)
                {
                    TriggerAlertBanner("🔥 CRUCIBLE FULL: 12.0L capacity reached (34.90 kg gross mass)!", 2.5f, new Color(1.0f, 0.5f, 0.2f));
                    return true;
                }

                if (_heroMagmaCrucibleState.TryScoopFluid(MaterialId.LiquidMagma, 1350.0f))
                {
                    _placementAudioPlayer?.Play();
                    _lastMiningFeedback = $"🔥 CRUCIBLE FILLED: Scooped {_heroMagmaCrucibleState.CurrentFluidVolumeLiters:F1}L molten basalt lava (Gross: {_heroMagmaCrucibleState.TotalMassKg:F2} kg)!";
                    TriggerAlertBanner($"🔥 CRUCIBLE FILLED: {_heroMagmaCrucibleState.CurrentFluidVolumeLiters:F1}L magma (Gross: {_heroMagmaCrucibleState.TotalMassKg:F2} kg)!", 3.0f, new Color(1.0f, 0.5f, 0.2f));
                    _commandChat?.AddLogMessage($"[color=#ff7043]🔥 Crucible Refilled:[/color] Scooped {_heroMagmaCrucibleState.CurrentFluidVolumeLiters:F1}L molten lava at ({hit.VoxelX}, {hit.VoxelY}, {hit.VoxelZ}).");
                }
                return true;
            }

            if (_heroMagmaCrucibleState.IsEmpty)
            {
                TriggerAlertBanner("🔥 CRUCIBLE EMPTY: Holds 0.0L magma! Scoop from a subterranean magma pool first.", 2.5f, new Color(1.0f, 0.4f, 0.4f));
                _lastMiningFeedback = "🔥 CRUCIBLE EMPTY: Cannot pour with an empty crucible.";
                return true;
            }

            if (!_heroMagmaCrucibleState.TryDischargeFluid(out var dischargedMat, out float dischargedLiters, out float dischargedTempK))
            {
                return true;
            }

            if (targetV.Material == MaterialId.LiquidWater)
            {
                var magmaCell = new Chimera.Core.Macro.Thermodynamics.MagmaThermalCellState
                {
                    TemperatureKelvin = dischargedTempK,
                    FluidVolumeM3 = dischargedLiters / 1000.0f,
                    PhaseState = 0
                };
                Chimera.Core.Macro.Thermodynamics.MagmaObsidianQuenchingEngine.StepThermalContact(
                    ref magmaCell,
                    waterVolumeM3: 1.0f,
                    waterTemperatureKelvin: 285.0f,
                    contactAreaM2: 0.8f,
                    dtSeconds: 1.0f / 60.0f,
                    out float heatJoules,
                    out float steamM3);

                MaterialId solidMat = magmaCell.SolidificationMaterial == (ushort)MaterialId.RockObsidian
                    ? MaterialId.RockObsidian
                    : MaterialId.RockBasalt;

                _voxelWorld.SetVoxel(hit.VoxelX, hit.VoxelY, hit.VoxelZ, Chimera.Core.Voxels.Voxel.CreateSolid(solidMat, 380).WithPlayerBuilt());
                _pendingEdits.Enqueue(new VoxelEditAction(hit.VoxelX, hit.VoxelY, hit.VoxelZ, solidMat, IsMine: false));
                _placementAudioPlayer?.Play();
                _arcaneParticleEmitter?.TriggerQuenchSteamBurst(new Vector3(hit.VoxelX + 0.5f, hit.VoxelY + 1.0f, hit.VoxelZ + 0.5f), steamM3);
                _lastMiningFeedback = $"🔥 RAPID THERMAL QUENCH! Molten lava met water -> {solidMat} formed ({steamM3:F1} m³ flash steam)!";
                TriggerAlertBanner($"🔥 RAPID THERMAL QUENCH! Magma met water -> {solidMat} formed!", 4.0f, new Color(1.0f, 0.5f, 0.2f));
                _commandChat?.AddLogMessage($"[color=#ff7043]🔥 Rapid Thermal Quench![/color] 1350K basalt lava met water -> {solidMat} solidified ({steamM3:F1} m³ steam produced)!");
                _needsRemesh = true;
                return true;
            }
            if (placeV.Material == MaterialId.LiquidWater)
            {
                var magmaCell = new Chimera.Core.Macro.Thermodynamics.MagmaThermalCellState
                {
                    TemperatureKelvin = dischargedTempK,
                    FluidVolumeM3 = dischargedLiters / 1000.0f,
                    PhaseState = 0
                };
                Chimera.Core.Macro.Thermodynamics.MagmaObsidianQuenchingEngine.StepThermalContact(
                    ref magmaCell,
                    waterVolumeM3: 1.0f,
                    waterTemperatureKelvin: 285.0f,
                    contactAreaM2: 0.8f,
                    dtSeconds: 1.0f / 60.0f,
                    out float heatJoules,
                    out float steamM3);

                MaterialId solidMat = magmaCell.SolidificationMaterial == (ushort)MaterialId.RockObsidian
                    ? MaterialId.RockObsidian
                    : MaterialId.RockBasalt;

                _voxelWorld.SetVoxel(placeX, placeY, placeZ, Chimera.Core.Voxels.Voxel.CreateSolid(solidMat, 380).WithPlayerBuilt());
                _pendingEdits.Enqueue(new VoxelEditAction(placeX, placeY, placeZ, solidMat, IsMine: false));
                _placementAudioPlayer?.Play();
                _arcaneParticleEmitter?.TriggerQuenchSteamBurst(new Vector3(placeX + 0.5f, placeY + 1.0f, placeZ + 0.5f), steamM3);
                _lastMiningFeedback = $"🔥 RAPID THERMAL QUENCH! Molten lava met water -> {solidMat} formed ({steamM3:F1} m³ flash steam)!";
                TriggerAlertBanner($"🔥 RAPID THERMAL QUENCH! Magma met water -> {solidMat} formed!", 4.0f, new Color(1.0f, 0.5f, 0.2f));
                _commandChat?.AddLogMessage($"[color=#ff7043]🔥 Rapid Thermal Quench![/color] 1350K basalt lava met water -> {solidMat} solidified ({steamM3:F1} m³ steam produced)!");
                _needsRemesh = true;
                return true;
            }

            // Normal Magma Placement: 12L basalt lava fluid (Level 7)
            _voxelWorld.SetVoxel(placeX, placeY, placeZ, Chimera.Core.Voxels.Voxel.CreateFluid(MaterialId.LiquidMagma, 1350, 7));
            _pendingEdits.Enqueue(new VoxelEditAction(placeX, placeY, placeZ, MaterialId.LiquidMagma, IsMine: false));
            _placementAudioPlayer?.Play();
            _lastMiningFeedback = $"🌋 Magma Poured: {dischargedLiters:F1}L basalt lava flowing at ({placeX}, {placeY}, {placeZ})";
            TriggerAlertBanner($"🌋 Magma Poured: {dischargedLiters:F1}L basalt lava flowing!", 3.0f, new Color(1.0f, 0.4f, 0.1f));
            _commandChat?.AddLogMessage($"[color=#ff5722]🌋 Magma Poured:[/color] {dischargedLiters:F1}L basalt lava placed at ({placeX}, {placeY}, {placeZ}).");
            _needsRemesh = true;
            return true;
        }
        return false;
    }

    /// <summary>Right click placement of a Plump Helmet crop or a construction block. True: the event is consumed (crop path only).</summary>
    private bool TryHandleCropOrBlockPlacementInput(int placeX, int placeY, int placeZ, SimItemArchetypeId heldArchetype, string heldKey)
    {
        if (heldArchetype == SimItemArchetypeId.PlumpHelmetMushroom) // Plump Helmet Spores
        {
            // Validate subterranean agriculture requirements:
            // Check floor voxel directly beneath placement coordinate (placeY - 1)
            var floorVoxel = _voxelWorld.GetVoxel(placeX, placeY - 1, placeZ);
            bool hasMudSilt = floorVoxel.CustomData.MudSilt >= MudSiltDepth.LightDust;
            bool isSoil = !floorVoxel.IsAir && MaterialRegistry.GetProperties(floorVoxel.Material).Category == MaterialCategory.Soil;

            if (hasMudSilt || isSoil)
            {
                _pendingEdits.Enqueue(new VoxelEditAction(placeX, placeY, placeZ, MaterialId.FloraPlumpHelmet, IsMine: false));
                _placementAudioPlayer?.Play();
                string floorDesc = hasMudSilt ? $"Mud Silt ({floorVoxel.CustomData.MudSilt})" : $"Soil ({floorVoxel.Material})";
                _lastMiningFeedback = $"Planted Plump Helmet crop at ({placeX}, {placeY}, {placeZ}) on {floorDesc} floor! [Subterranean Agriculture]";
                GD.Print($"[Chimera.Agriculture] Planted Plump Helmet at ({placeX},{placeY},{placeZ}) on {floorDesc} floor.");
            }
            else
            {
                string floorMatName = floorVoxel.IsAir ? "Air" : floorVoxel.Material.ToString();
                _lastMiningFeedback = $"Cannot plant Plump Helmet: Floor ({floorMatName}) lacks mud silt or soil! Underground crops require silt or soil.";
                GD.Print($"[Chimera.Agriculture] Planting failed at ({placeX},{placeY},{placeZ}): floor is {floorMatName} with 0 mud silt.");
            }
            return true;
        }
        else
        {
            // Select construction material from authoritative SimItemArchetypeRegistry (Law V & Law VIII)
            var def = SimItemArchetypeRegistry.GetDefinition(heldArchetype);
            MaterialId buildMat = def.Classification == SimItemClassification.SolidVoxelBlock && def.DefaultMaterial != MaterialId.None
                ? def.DefaultMaterial
                : heldKey switch
                {
                    "silt_block" => MaterialId.SoilSilt,
                    "adamantine_wafer" => MaterialId.MetalAdamantine,
                    _ => MaterialId.RockGranite
                };

            if (_mountedSkyCreatureId >= 0 && _mountedSkyCreatureId < _skyCreatureEngine.CreatureCount &&
                _skyCreatureEngine.Creatures[_mountedSkyCreatureId].Kind == SkyCreatureKind.SkyLeviathan)
            {
                float addedMassKg = Math.Max(25f, MaterialRegistry.GetProperties(buildMat).SolidDensity * 0.125f);
                _skyCreatureEngine.TryExpandNomadDeck(_mountedSkyCreatureId, addedMassKg);
                _lastMiningFeedback = $"Expanded SkyLeviathan Nomad Deck (+{addedMassKg:F0}kg {buildMat}, EqAlt: {_skyCreatureEngine.Creatures[_mountedSkyCreatureId].TargetCruiseAltitudeM:F1}m)";
            }
            else
            {
                _pendingEdits.Enqueue(new VoxelEditAction(placeX, placeY, placeZ, buildMat, IsMine: false));
                _placementAudioPlayer?.Play();
                _lastMiningFeedback = $"Constructed {buildMat} at ({placeX}, {placeY}, {placeZ}) [Fortification Construction]";
            }
        }
        return false;
    }
}
