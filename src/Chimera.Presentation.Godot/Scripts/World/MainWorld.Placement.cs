using Godot;
using Chimera.Core.Ecology;
using Chimera.Core.Macro.Hydrology;
using Chimera.Core.Macro.Items;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Voxels;
using Chimera.Presentation.Godot.Camera;
using Chimera.Presentation.Godot.Game;
using Chimera.Presentation.Godot.Voxel;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Block placement preview in the Hero and Commander views.
/// </summary>
public partial class MainWorld
{
    private void UpdatePlacementPreview()
    {
        if (_placementPreviewBox == null || _cameraController?.Camera == null || _voxelWorld == null)
            return;

        // Skip single-block preview if currently actively dragging a multi-block designation box
        if (_dragStartVoxel.HasValue)
            return;

        // Hide preview if modal menus are open
        if ((_creativeMenu?.IsOpen ?? false) || (_heroInventoryMenu?.IsOpen ?? false) || _isPaused || _autoCaptureVisualParityProof || _autoCaptureElvenCanopyProof || _autoCaptureCombatProof || _autoCaptureCrabProof || _autoCaptureSkyIslandProof || _autoCaptureTreeFallProof || _autoCaptureTreeLeavesProof || _autoCaptureFoveaProof || _autoCaptureVisualAuditProof || _autoCaptureAfterlifeHostProof || _autoCaptureRadialHollowEarthProof || _possessionFollowOn
            || !HeroCanUseTools(ReadFateView())) // a dying, dead or spirit Hero cannot touch a block
        {
            _placementPreviewBox.Visible = false;
            _miningOverlay?.SetSelectedBlock(0, 0, 0, hasTarget: false);
            return;
        }

        if (_heroArm != null && _cameraController != null)
        {
            Vector3? radialUp = _cameraController.IsRadialFrameActive ? _cameraController.RadialUp : null;
            _heroArm.UpdateLocomotion(_cameraController.HeroVelocity, _cameraController.IsGrounded, _cameraController.IsSprinting, (float)GetProcessDeltaTime(), radialUp);
        }

        if (IsRadialHollowEarthActive)
        {
            UpdateRadialHollowEarthPlacementPreview();
            return;
        }

        var cam = _cameraController!.Camera;
        SVector3 origin;
        SVector3 dir;
        float maxDist;

        if (_cameraController.Mode == CameraMode.CommanderOrbit)
        {
            var viewport = GetViewport();
            var mousePos = viewport.GetMousePosition();
            var rayOrigin = cam.ProjectRayOrigin(mousePos);
            var rayNormal = cam.ProjectRayNormal(mousePos);
            origin = new SVector3(rayOrigin.X, rayOrigin.Y, rayOrigin.Z);
            dir = new SVector3(rayNormal.X, rayNormal.Y, rayNormal.Z);
            maxDist = 160.0f;
        }
        else
        {
            var camPos = cam.GlobalPosition;
            var camFwd = -cam.GlobalTransform.Basis.Z;
            origin = new SVector3(camPos.X, camPos.Y, camPos.Z);
            dir = new SVector3(camFwd.X, camFwd.Y, camFwd.Z);
            maxDist = 8.0f;
        }

        // 1. Live Entity Inspection for Minecraft F3 Overlay & Adventure Mode Dialogue
        string entityInfo = "None";
        float minEntityDist = float.PositiveInfinity;
        ulong foundEntityId = 0;
        bool foundEntityIsPawn = false;

        if (_creatureAgents != null)
        {
            for (int i = 0; i < _creatureAgents.Length; i++)
            {
                var agent = _creatureAgents[i];
                if (!agent.IsAlive) continue;
                var entPos = agent.Position;
                var toEnt = entPos - origin;
                float proj = SVector3.Dot(toEnt, dir);
                if (proj > 0f && proj < maxDist)
                {
                    var closestPoint = origin + dir * proj;
                    float distToRay = SVector3.Distance(entPos, closestPoint);
                    if (distToRay <= MathF.Max(0.85f, agent.BodySizeSlider))
                    {
                        if (proj < minEntityDist)
                        {
                            minEntityDist = proj;
                            foundEntityId = agent.EntityId;
                            foundEntityIsPawn = agent.IsPawn;
                            string role;
                            string agentState;
                            string interactPrompt;

                            if (agent.IsPawn)
                            {
                                role = "Colonist Pawn";
                                agentState = _colonistJobDriver?.CurrentJob.ToString() ?? "Idle";
                                interactPrompt = proj <= 4.0f ? " [Right-Click to Talk]" : "";
                            }
                            else if (agent.SpeciesId == (byte)CreatureSpeciesId.SubterraneanTroglodyte)
                            {
                                role = "Subterranean Troglodyte";
                                int trogIdx = (int)agent.EntityId - 301;
                                if (trogIdx >= 0 && trogIdx < _cavernTroglodytes.Count)
                                {
                                    var trog = _cavernTroglodytes[trogIdx];
                                    agentState = trog.Behavior.ToString();
                                    if (trog.IsInWater) agentState += $" (Swimming: {trog.SubmersionFraction * 100:F0}%)";
                                    else if (trog.IsInCanopy) agentState += $" (Canopy Perch: {trog.CanopyPerchTimer:F1}s)";
                                }
                                else
                                {
                                    agentState = "Stalking";
                                }
                                interactPrompt = proj <= 4.0f ? " [Right-Click to Barter]" : "";
                            }
                            else
                            {
                                role = CreatureSpeciesCatalog.TryGetRecord((CreatureSpeciesId)agent.SpeciesId, out var specRec)
                                    ? specRec.SpeciesId.ToString()
                                    : $"Species#{agent.SpeciesId}";
                                agentState = agent.Fear > 0.5f ? "Fleeing" : (agent.Hunger > 0.7f ? "Hunting" : "Idle");
                                interactPrompt = "";
                            }

                            entityInfo = $"{role} (ID #{agent.EntityId}) | Dist: {proj:F1}m | State: [{agentState}] | Mood: {agent.Mood * 100:F0}%{interactPrompt}";
                        }
                    }
                }
            }
        }
        _targetedEntityTelemetry = entityInfo;
        _targetedEntityId = foundEntityId;
        _targetedEntityIsPawn = foundEntityIsPawn;
        _targetedEntityDistance = minEntityDist;

        // 2. Targeted Voxel Inspection & Preview (Priority: Dynamic Structural Planks/Barn Doors/Fallen Debris)
        if (_detonateEngine.RaycastStructuralBody(origin, dir, maxDist, out int hoveredBodyId, out _, out _, out float hoveredBodyDist))
        {
            ref readonly var hb = ref _detonateEngine.Bodies[hoveredBodyId];
            string matName = MaterialRegistry.GetMaterialName(hb.Material);
            string anchorState = hb.IsStaticAnchor ? "Anchored Joist/Pillar" : (hb.IsSupportedByGraph ? "Fastened Plank/Panel" : "Loose Fallen Board");
            _targetedBlockTelemetry = $"{matName} [{anchorState}] | Integrity: {hb.MicroVoxelCount}/{hb.InitialMicroVoxelCount} ({hb.MicroGrid.DimX}x{hb.MicroGrid.DimY}x{hb.MicroGrid.DimZ} @ 12.5cm) | Moisture: {hb.Moisture01 * 100f:F0}% | Dist: {hoveredBodyDist:F1}m [Left-Click to Chop & Break]";
            return;
        }

        if (VoxelRaycast.Cast(_voxelWorld, origin, dir, maxDistance: maxDist, out var hit))
        {
            var hitVoxel = _voxelWorld.GetVoxel(hit.VoxelX, hit.VoxelY, hit.VoxelZ);
            string matName = hitVoxel.IsAir ? "Air" : MaterialRegistry.GetMaterialName(hitVoxel.Material);
            Vector3 camOrigin = new Vector3(origin.X, origin.Y, origin.Z);
            Vector3 camDirect = new Vector3(dir.X, dir.Y, dir.Z);
            if (_isHeroRidingMinecart)
            {
                float spd = _mechanicalPresenter?.GetCartSpeed() ?? 0.0f;
                _targetedBlockTelemetry = $"Riding Minecart ({spd:F1} m/s) [Space / Shift to Dismount | W: Accelerate | S: Brake]";
            }
            else if (_mechanicalPresenter != null && _mechanicalPresenter.IsTargetingMinecart(camOrigin, camDirect, maxDist, out _))
            {
                float spd = _mechanicalPresenter.GetCartSpeed();
                _targetedBlockTelemetry = $"Dwarven Minecart [Right-Click to Mount & Ride ({spd:F1} m/s)]";
            }
            else if (IsTargetingGearClutch(camOrigin, camDirect, maxDist, out _))
            {
                _targetedBlockTelemetry = $"Gear Assembly Clutch [Right-Click to Toggle (Currently {(_mechanicalPresenter?.IsClutchDisengaged == true ? "Disengaged / Halted" : "Engaged / Powered")})]";
            }
            else if (_mechanicalPresenter != null && _mechanicalPresenter.IsTargetingScrewPump(camOrigin, camDirect, maxDist, out _))
            {
                bool powered = _mechanicalPresenter.PowerGrid.IsGridOperational && !_mechanicalPresenter.IsClutchDisengaged;
                _targetedBlockTelemetry = $"Archimedes Screw Pump [Status: {(powered ? "Operational / Powered (Lifting +1Y)" : "Halted / Disengaged")}] [Power: {_mechanicalPresenter.PowerGrid.TotalPowerGenerated}/{_mechanicalPresenter.PowerGrid.TotalPowerLoad} Load]";
            }
            else if (IsTargetingNecromancerDeathSlab(hit.VoxelX, hit.VoxelY, hit.VoxelZ, out var hitSpire))
            {
                _targetedBlockTelemetry = $"({hit.VoxelX}, {hit.VoxelY}, {hit.VoxelZ}) | Inscribed Dark Slab: '{hitSpire.DeathSlabName}' [Right-Click to Read Lore]";
            }
            else if (_forgeStation.IsTargetingAnvil(hit.VoxelX, hit.VoxelY, hit.VoxelZ))
            {
                string wpStatus = _forgeStation.HasActiveWorkpiece != 0
                    ? $"{_forgeStation.ActiveWorkpiece.Shape} ({_forgeStation.ActiveWorkpiece.TemperatureKelvin:F0}K, {_forgeStation.ActiveWorkpiece.PlasticDeformationProgress * 100:F0}%)"
                    : "Empty";
                _targetedBlockTelemetry = $"({hit.VoxelX}, {hit.VoxelY}, {hit.VoxelZ}) | Heavy Iron Anvil [Workpiece: {wpStatus}] [Left-Click/Strike with Hammer to Forge]";
            }
            else if (_forgeStation.IsTargetingHearth(hit.VoxelX, hit.VoxelY, hit.VoxelZ))
            {
                string wpStatus = _forgeStation.HasActiveWorkpiece != 0
                    ? $"Workpiece: {_forgeStation.ActiveWorkpiece.TemperatureKelvin:F0}K ({(_forgeStation.ActiveWorkpiece.IsMalleable ? "Austenitic Malleable" : "Heating")})"
                    : "No Workpiece";
                _targetedBlockTelemetry = $"({hit.VoxelX}, {hit.VoxelY}, {hit.VoxelZ}) | Dwarven Forge Hearth [Hearth: {_forgeStation.HearthTemperatureKelvin:F0}K] [{wpStatus}] [Right-Click with Ingot to Heat]";
            }
            else if (_forgeStation.IsTargetingTrough(hit.VoxelX, hit.VoxelY, hit.VoxelZ))
            {
                _targetedBlockTelemetry = $"({hit.VoxelX}, {hit.VoxelY}, {hit.VoxelZ}) | Heavy Bronze Quench Trough [Right-Click to Quench Hot Workpiece (Forms Martensite 62 HRC)]";
            }
            else if (_forgeStation.IsTargetingGrindstone(hit.VoxelX, hit.VoxelY, hit.VoxelZ))
            {
                _targetedBlockTelemetry = $"({hit.VoxelX}, {hit.VoxelY}, {hit.VoxelZ}) | Sandstone Grindstone [Right-Click to Hone Tool Edge / Blank]";
            }
            else if (_blastFurnaceStation.IsTargetingCrucible(hit.VoxelX, hit.VoxelY, hit.VoxelZ))
            {
                var s = _blastFurnaceStation.State;
                _targetedBlockTelemetry = $"({hit.VoxelX}, {hit.VoxelY}, {hit.VoxelZ}) | Blast Furnace Crucible [{s.Stage}] [{s.TemperatureKelvin:F0}K] [Ore: {s.OreMassKg:F1}kg, Fuel: {s.FuelMassKg:F1}kg, Molten Metal: {s.MoltenMetalMassKg:F1}kg ({s.CarbonPercentage:F2}% C)] [Right-Click to Charge Ore & Fuel]";
            }
            else if (_blastFurnaceStation.IsTargetingBellows(hit.VoxelX, hit.VoxelY, hit.VoxelZ))
            {
                _targetedBlockTelemetry = $"({hit.VoxelX}, {hit.VoxelY}, {hit.VoxelZ}) | Leather Blast Bellows [Airflow: {_blastFurnaceStation.State.BellowsAirflowM3S:F2} m³/s] [Right-Click to Pump Blast]";
            }
            else if (_blastFurnaceStation.IsTargetingTapHole(hit.VoxelX, hit.VoxelY, hit.VoxelZ))
            {
                var s = _blastFurnaceStation.State;
                _targetedBlockTelemetry = $"({hit.VoxelX}, {hit.VoxelY}, {hit.VoxelZ}) | Furnace Tap-Hole [Molten: {s.MoltenMetalMassKg:F1}kg Metal, {s.MoltenSlagMassKg:F1}kg Slag] [Right-Click to Tap Molten Iron into Sand Molds]";
            }
            else if (_blastFurnaceStation.IsTargetingMoldBed(hit.VoxelX, hit.VoxelY, hit.VoxelZ))
            {
                string ingotStr = _blastFurnaceStation.CastIngotsAvailable > 0
                    ? $"{_blastFurnaceStation.CastIngotsAvailable}x Solidified {_blastFurnaceStation.CastIngotMetal} Ingots"
                    : "Empty Sand Molds";
                _targetedBlockTelemetry = $"({hit.VoxelX}, {hit.VoxelY}, {hit.VoxelZ}) | Sand Ingot Casting Bed [{ingotStr}] [Right-Click to Harvest Cast Ingots]";
            }
            else if (_alembicStation.IsTargetingRetort(hit.VoxelX, hit.VoxelY, hit.VoxelZ))
            {
                string metalName = (hit.VoxelX == _alembicStation.BronzeRetortX && hit.VoxelZ == _alembicStation.BronzeRetortZ) ? "Bronze" : "Copper";
                _targetedBlockTelemetry = $"({hit.VoxelX}, {hit.VoxelY}, {hit.VoxelZ}) | {metalName} Runic Alembic Workstation [{_alembicStation.Stage}] [{_alembicStation.TemperatureUrist:F0}°U] [Mash: {_alembicStation.InputCrop} ({_alembicStation.InputCropUnits} units)] [Right-Click to Load Crop Mash]";
            }
            else if (_alembicStation.IsTargetingCondenser(hit.VoxelX, hit.VoxelY, hit.VoxelZ))
            {
                _targetedBlockTelemetry = $"({hit.VoxelX}, {hit.VoxelY}, {hit.VoxelZ}) | Granite Condenser Coil [Distill Progress: {_alembicStation.DistillationProgress * 100f:F0}%] [Right-Click to Inspect Cooling]";
            }
            else if (_alembicStation.IsTargetingFermentVat(hit.VoxelX, hit.VoxelY, hit.VoxelZ))
            {
                string brewStr = _alembicStation.OutputDrinkUnits > 0
                    ? $"{_alembicStation.OutputDrinkUnits}x {_alembicStation.OutputDrink} (Seeds: {_alembicStation.OutputSeedUnits})"
                    : $"Aging Cask ({_alembicStation.Stage})";
                _targetedBlockTelemetry = $"({hit.VoxelX}, {hit.VoxelY}, {hit.VoxelZ}) | Oak Fermentation Aging Cask [{brewStr}] [Right-Click to Draw Flagons]";
            }
            else if (_alembicStation.IsTargetingHearth(hit.VoxelX, hit.VoxelY, hit.VoxelZ))
            {
                _targetedBlockTelemetry = $"({hit.VoxelX}, {hit.VoxelY}, {hit.VoxelZ}) | Obsidian Runic Heat Hearth [Fuel: {_alembicStation.FuelSecondsRemaining:F0}s | Empowered: {_alembicStation.RunicEmpowerment != 0}] [Right-Click to Stoke Runic Embers]";
            }
            else if (MathF.Abs(hit.VoxelX - _tradeDepotState.AnchorPosition.X) <= 2 && MathF.Abs(hit.VoxelZ - _tradeDepotState.AnchorPosition.Z) <= 2 && hit.VoxelY >= _tradeDepotState.AnchorPosition.Y - 1 && hit.VoxelY <= _tradeDepotState.AnchorPosition.Y + 2)
            {
                _targetedBlockTelemetry = $"({hit.VoxelX}, {hit.VoxelY}, {hit.VoxelZ}) | Dwarven Trade Depot Station [{_tradeDepotState.CaravanStatus}] [Season: {_tradeDepotState.ActiveSeason}] [Depot: {_tradeDepotState.TotalDepotValue:F0}☼ | Caravan: {_tradeDepotState.TotalCaravanValue:F0}☼] [Right-Click to Trade]";
            }
            else if (MathF.Abs(hit.VoxelX - _sluiceGateState.Position.X) <= 1 && MathF.Abs(hit.VoxelZ - _sluiceGateState.Position.Z) <= 1 && hit.VoxelY >= _sluiceGateState.Position.Y - 1 && hit.VoxelY <= _sluiceGateState.Position.Y + 2)
            {
                float dischargeQ = TorricelliSluiceFlumeEngine.CalculateVolumetricDischarge(
                    _sluiceGateState.ApertureFraction,
                    _flumeEngineState.GateWidthMeters,
                    _flumeEngineState.GateHeightMeters,
                    _flumeEngineState.ReservoirHeadMeters,
                    _flumeEngineState.DischargeCoefficient);
                _targetedBlockTelemetry = $"({hit.VoxelX}, {hit.VoxelY}, {hit.VoxelZ}) | Torricelli Sluice Dam [{_sluiceGateState.GateState}] [Aperture: {_sluiceGateState.ApertureFraction * 100:F0}%] [Jet: {_flumeEngineState.JetEffluxVelocity:F1} m/s] [Flux: {dischargeQ:F1} m³/s ({dischargeQ * 1000f:F0} L/s)] [Head: {_flumeEngineState.ReservoirHeadMeters:F2}m] [Right-Click to Actuate Valve]";
            }
            else if (MathF.Abs(hit.VoxelX - _waterwheelState.Position.X) <= 1 && MathF.Abs(hit.VoxelZ - _waterwheelState.Position.Z) <= 1 && hit.VoxelY >= _waterwheelState.Position.Y - 1 && hit.VoxelY <= _waterwheelState.Position.Y + 2)
            {
                _targetedBlockTelemetry = $"({hit.VoxelX}, {hit.VoxelY}, {hit.VoxelZ}) | Overshot Timber Waterwheel [Speed: {_waterwheelState.AngularVelocityRadS * 9.5493f:F1} RPM] [Torque: {_waterwheelState.HydrodynamicTorqueNm:F0} N·m] [Power: {_waterwheelState.DfMechanicalPowerUnits} DF Units ({_waterwheelState.MechanicalPowerWatts:F0}W)] [Status: {(_waterwheelState.IsOperational != 0 ? "DRIVING" : "STALLED")}]";
            }
            else if (hit.VoxelX == (int)_waterwheelState.Position.X && hit.VoxelY >= (int)_waterwheelState.Position.Y - 1 && hit.VoxelY <= (int)_waterwheelState.Position.Y + 1 && hit.VoxelZ >= (int)_waterwheelState.Position.Z - 5 && hit.VoxelZ < (int)_waterwheelState.Position.Z)
            {
                _targetedBlockTelemetry = $"({hit.VoxelX}, {hit.VoxelY}, {hit.VoxelZ}) | Mechanical Workshop Drive Axle & Millstone [Grid: {_waterwheelState.DfMechanicalPowerUnits} DF Units] [Clutch: {(_mechanicalPresenter != null && !_mechanicalPresenter.IsClutchDisengaged ? "ENGAGED" : "DISENGAGED")}] [Right-Click to Toggle Clutch]";
            }
            else if (MathF.Abs(hit.VoxelX - _thermocoupleState.AnchorPosition.X) <= 1 && MathF.Abs(hit.VoxelZ - _thermocoupleState.AnchorPosition.Z) <= 1 && hit.VoxelY >= _thermocoupleState.AnchorPosition.Y && hit.VoxelY <= _thermocoupleState.AnchorPosition.Y + 1)
            {
                _targetedBlockTelemetry = $"({hit.VoxelX}, {hit.VoxelY}, {hit.VoxelZ}) | Geothermal Thermocouple Generator [ΔT: {_thermocoupleState.TemperatureDeltaKelvin:F0}K] [Power: {_thermocoupleState.OutputWatts:F0}W ({_thermocoupleState.OutputGridMechanicalPower} DF Units)] [Right-Click to Inspect Grid]";
            }
            else if (hitVoxel.Material == MaterialId.FloraPlumpHelmet)
            {
                _targetedBlockTelemetry = $"({hit.VoxelX}, {hit.VoxelY}, {hit.VoxelZ}) | Subterranean Plump Helmet Fungi [Bioluminescence: {hitVoxel.Bioluminescence}] [Left-Click to Harvest Mushroom]";
            }
            else if (hitVoxel.Material == MaterialId.FloraCaveWheat)
            {
                _targetedBlockTelemetry = $"({hit.VoxelX}, {hit.VoxelY}, {hit.VoxelZ}) | Subterranean Cave Wheat Crop [Bioluminescence: {hitVoxel.Bioluminescence}] [Left-Click to Harvest Crop]";
            }
            else if (hitVoxel.Material == MaterialId.MetalIron)
            {
                _targetedBlockTelemetry = $"({hit.VoxelX}, {hit.VoxelY}, {hit.VoxelZ}) | Iron Anvil [Right-Click to Reforge Tool (Costs 1 Ingot)]";
            }
            else if (hitVoxel.Material == MaterialId.RockSandstone)
            {
                _targetedBlockTelemetry = $"({hit.VoxelX}, {hit.VoxelY}, {hit.VoxelZ}) | Sandstone Grindstone [Right-Click to Hone Tool Edge]";
            }
            else if (IsTargetingStorageCrate(hit.VoxelX, hit.VoxelY, hit.VoxelZ))
            {
                _targetedBlockTelemetry = $"({hit.VoxelX}, {hit.VoxelY}, {hit.VoxelZ}) | Colony Oak Storage Crate [Right-Click to Open Container ({_shelterCrateView?.ItemCount ?? 0}/{_shelterStorageCrate?.Capacity ?? 18} Slots)]";
            }
            else
            {
                string hydroSuffix = TrySamplePressurizedTelemetryAtWorld(hit.VoxelX, hit.VoxelY, hit.VoxelZ, out float pHead, out float wStress, out float fSpeed)
                    ? $" | Hydro: Head {pHead:F1} kPa, WallShear {wStress:F1} kPa, Flow {fSpeed:F1} m/s"
                    : string.Empty;
                _targetedBlockTelemetry = $"({hit.VoxelX}, {hit.VoxelY}, {hit.VoxelZ}) | Material: {matName} (ID: {(int)hitVoxel.Material}) | Solid: {hitVoxel.IsSolid} | Light: {hitVoxel.LightLevel}/15 | Elevation: {hit.VoxelY}m{hydroSuffix}";
            }

            // Update Mining Selection Box & Progressive Cracks
            if (_miningOverlay != null)
            {
                _miningOverlay.SetSelectedBlock(hit.VoxelX, hit.VoxelY, hit.VoxelZ, hasTarget: true);

                var key = (hit.VoxelX, hit.VoxelY, hit.VoxelZ);
                if (_accumulatedMiningDamage.ContainsKey(key))
                {
                    float pWorkSpeed = GetHeroWorkSpeedMultiplier();
                    var (_, pStriker, _, _, _, _) = GetActiveStriker(pWorkSpeed);
                    float progress = PredictMiningProgress(key, hitVoxel.Material, in pStriker, includeNextStrike: false);

                    int exposedMask = CalculateExposedFacesMask(hit.VoxelX, hit.VoxelY, hit.VoxelZ);
                    _miningOverlay.UpdateOverlay(hit.VoxelX, hit.VoxelY, hit.VoxelZ, progress, exposedMask, DfStrikeResultType.PlasticDeformation);
                }
                else
                {
                    _miningOverlay.UpdateOverlay(hit.VoxelX, hit.VoxelY, hit.VoxelZ, 0.0f, 63, DfStrikeResultType.Deflected);
                }
            }

            bool isTargetVoxelOrder = _cameraController.Mode == CameraMode.CommanderOrbit &&
                                      _architectMenu != null &&
                                      _architectMenu.CurrentSelection.IsOrder;

            float pulse = 0.35f + 0.15f * MathF.Sin((float)(Time.GetTicksMsec() % 1000000) * 0.006f);

            if (isTargetVoxelOrder)
            {
                _placementPreviewBox.GlobalPosition = new Vector3(hit.VoxelX + 0.5f, hit.VoxelY + 0.5f, hit.VoxelZ + 0.5f);
                _placementPreviewBox.Scale = Vector3.One;
                if (_previewMaterial != null)
                {
                    _previewMaterial.AlbedoColor = new Color(1.0f, 0.75f, 0.15f, pulse + 0.1f); // Amber designation highlight
                }
            }
            else
            {
                // Differentiate preview color and shape based on camera mode and placement validity
                var (px, py, pz) = hit.PlacementVoxel;
                var heroBounds = _snapshotBuffer?.Current?.HeroKinematicState.Bounds ?? default;
                bool overlapsHero = VoxelPlacementRules.CellOverlapsBody(px, py, pz, heroBounds.Min, heroBounds.Max);
                bool invalidTarget = VoxelPlacementRules.ValidateTarget(_voxelWorld, in hit) != VoxelPlacementRules.PlacementVerdict.Valid;

                string previewKey = _tactileHotbarHud != null ? _tactileHotbarHud.ActiveItem.Key : "";
                bool isSeed = previewKey == "plump_helmet" || previewKey == "feed";
                bool invalidSubstrate = false;
                if (isSeed)
                {
                    var floorVoxel = _voxelWorld.GetVoxel(px, py - 1, pz);
                    bool hasMud = floorVoxel.CustomData.MudSilt >= MudSiltDepth.LightDust;
                    bool isSoil = !floorVoxel.IsAir && MaterialRegistry.GetProperties(floorVoxel.Material).Category == MaterialCategory.Soil;
                    if (!hasMud && !isSoil) invalidSubstrate = true;
                }

                bool isFirstPerson = _cameraController.Mode == CameraMode.HeroFirstPerson;
                if (isFirstPerson)
                {
                    // Sleek, non-intrusive planar face highlight on targeted contact surface
                    Vector3 norm = new Vector3(hit.Normal.X, hit.Normal.Y, hit.Normal.Z);
                    Vector3 faceCenter = new Vector3(hit.VoxelX + 0.5f, hit.VoxelY + 0.5f, hit.VoxelZ + 0.5f) + norm * 0.505f;
                    _placementPreviewBox.GlobalPosition = faceCenter;

                    if (MathF.Abs(norm.X) > 0.5f)
                        _placementPreviewBox.Scale = new Vector3(0.015f, 0.96f, 0.96f);
                    else if (MathF.Abs(norm.Y) > 0.5f)
                        _placementPreviewBox.Scale = new Vector3(0.96f, 0.015f, 0.96f);
                    else
                        _placementPreviewBox.Scale = new Vector3(0.96f, 0.96f, 0.015f);

                    if (_previewMaterial != null)
                    {
                        if (overlapsHero || invalidTarget)
                        {
                            // Soft, non-intrusive dim tint (no harsh crimson cube)
                            _previewMaterial.AlbedoColor = new Color(0.90f, 0.65f, 0.40f, 0.08f);
                        }
                        else if (invalidSubstrate)
                        {
                            _previewMaterial.AlbedoColor = new Color(1.0f, 0.70f, 0.20f, 0.16f);
                        }
                        else
                        {
                            // Clean, pleasant soft warm ivory face highlight
                            _previewMaterial.AlbedoColor = new Color(0.98f, 0.96f, 0.88f, 0.20f + 0.08f * pulse);
                        }
                    }
                }
                else
                {
                    // Commander Orbit Mode: Full 3D schematic volume bounding box
                    _placementPreviewBox.GlobalPosition = new Vector3(px + 0.5f, py + 0.5f, pz + 0.5f);
                    _placementPreviewBox.Scale = Vector3.One;

                    if (_previewMaterial != null)
                    {
                        if (overlapsHero || invalidTarget)
                        {
                            _previewMaterial.AlbedoColor = new Color(1.0f, 0.2f, 0.2f, pulse + 0.15f);
                        }
                        else if (invalidSubstrate)
                        {
                            _previewMaterial.AlbedoColor = new Color(1.0f, 0.55f, 0.15f, pulse + 0.05f);
                        }
                        else
                        {
                            _previewMaterial.AlbedoColor = new Color(0.2f, 0.95f, 1.0f, pulse);
                        }
                    }
                }
            }
            _placementPreviewBox.Visible = true;
        }
        else
        {
            if (_isHeroRidingMinecart)
            {
                float spd = _mechanicalPresenter?.GetCartSpeed() ?? 0.0f;
                _targetedBlockTelemetry = $"Riding Minecart ({spd:F1} m/s) [Space / Shift to Dismount | W: Accelerate | S: Brake]";
            }
            else if (_mechanicalPresenter != null && _mechanicalPresenter.IsTargetingMinecart(new Vector3(origin.X, origin.Y, origin.Z), new Vector3(dir.X, dir.Y, dir.Z), maxDist, out _))
            {
                float spd = _mechanicalPresenter.GetCartSpeed();
                _targetedBlockTelemetry = $"Dwarven Minecart [Right-Click to Mount & Ride ({spd:F1} m/s)]";
            }
            _placementPreviewBox.Visible = false;
            _miningOverlay?.SetSelectedBlock(0, 0, 0, hasTarget: false);
            _miningOverlay?.UpdateOverlay(0, 0, 0, 0.0f, 63, DfStrikeResultType.Deflected);
        }
    }

    private int CalculateExposedFacesMask(int x, int y, int z)
    {
        if (_voxelWorld == null) return 63;
        int mask = 0;
        if (!_voxelWorld.GetVoxel(x + 1, y, z).IsSolid) mask |= 1;  // +X
        if (!_voxelWorld.GetVoxel(x - 1, y, z).IsSolid) mask |= 2;  // -X
        if (!_voxelWorld.GetVoxel(x, y + 1, z).IsSolid) mask |= 4;  // +Y
        if (!_voxelWorld.GetVoxel(x, y - 1, z).IsSolid) mask |= 8;  // -Y
        if (!_voxelWorld.GetVoxel(x, y, z + 1).IsSolid) mask |= 16; // +Z
        if (!_voxelWorld.GetVoxel(x, y, z - 1).IsSolid) mask |= 32; // -Z
        return mask;
    }

    private MaterialId ResolveRadialPlacementMaterial()
    {
        if (_architectMenu != null && _architectMenu.CurrentSelection.Material != MaterialId.None)
        {
            return _architectMenu.CurrentSelection.Material;
        }
        if (GameManager.IsCreativeMode && _creativeEquippedMaterial != MaterialId.None)
        {
            return _creativeEquippedMaterial;
        }
        if (_tactileHotbarHud != null)
        {
            var archetype = MicroVoxelItemCatalog.ResolveHotbarArchetype(_tactileHotbarHud.ActiveItem.Key);
            var def = SimItemArchetypeRegistry.GetDefinition(archetype);
            if (def.Classification == SimItemClassification.SolidVoxelBlock && def.DefaultMaterial != MaterialId.None)
            {
                return def.DefaultMaterial;
            }
        }
        return MaterialId.RockLimestone;
    }

    private void UpdateRadialHollowEarthPlacementPreview()
    {
        if (_placementPreviewBox == null || _cameraController?.Camera == null || _radialHollowLoop == null) return;

        var cam = _cameraController.Camera;
        Vector3 camPos = cam.GlobalPosition;
        Vector3 camFwd = -cam.GlobalTransform.Basis.Z;
        SVector3 origin = new(camPos.X, camPos.Y, camPos.Z);
        SVector3 dir = new(camFwd.X, camFwd.Y, camFwd.Z);

        bool hit;
        int hx, hy, hz, px, py, pz;
        lock (_radialHollowLock)
        {
            hit = _radialHollowLoop.RaycastSolidVoxel(origin, dir, 8.0f, out hx, out hy, out hz, out px, out py, out pz);
        }

        if (!hit)
        {
            _placementPreviewBox.Visible = false;
            _miningOverlay?.SetSelectedBlock(0, 0, 0, hasTarget: false);
            return;
        }

        Chimera.Core.Voxels.Voxel hitVoxel;
        lock (_radialHollowLock)
        {
            hitVoxel = _radialHollowLoop.World.GetVoxel(hx, hy, hz);
        }

        _miningOverlay?.SetSelectedBlock(hx, hy, hz, hasTarget: hitVoxel.IsSolid && hitVoxel.Material != MaterialId.RockSlade);
        _targetedBlockTelemetry = $"{hitVoxel.Material} at ({hx}, {hy}, {hz}) [Hollow Earth]";

        Vector3 faceNormal = new(px - hx, py - hy, pz - hz);
        if (faceNormal.LengthSquared() < 0.1f) faceNormal = Vector3.Up;
        Vector3 faceCenter = new Vector3(hx + 0.5f, hy + 0.5f, hz + 0.5f) + faceNormal * 0.505f;
        _placementPreviewBox.GlobalPosition = faceCenter;
        if (MathF.Abs(faceNormal.X) > 0.5f)
            _placementPreviewBox.Scale = new Vector3(0.015f, 0.96f, 0.96f);
        else if (MathF.Abs(faceNormal.Y) > 0.5f)
            _placementPreviewBox.Scale = new Vector3(0.96f, 0.015f, 0.96f);
        else
            _placementPreviewBox.Scale = new Vector3(0.96f, 0.96f, 0.015f);

        if (_previewMaterial != null)
        {
            float pulse = 0.25f + 0.15f * MathF.Sin((float)Time.GetTicksMsec() * 0.005f);
            _previewMaterial.AlbedoColor = new Color(0.98f, 0.96f, 0.88f, 0.20f + 0.08f * pulse);
        }
        _placementPreviewBox.Visible = true;
    }
}
