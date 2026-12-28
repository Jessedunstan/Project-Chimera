using Godot;
using Chimera.Core.Ecology;
using Chimera.Core.Logistics;
using Chimera.Core.Macro.Hydrology;
using Chimera.Core.Macro.Items;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Macro.Settlements;
using Chimera.Core.Micro.Society;
using Chimera.Core.Voxels;
using Chimera.Presentation.Godot.Camera;
using Chimera.Presentation.Godot.Game;
using Chimera.Presentation.Godot.Voxel;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Block placement preview, Commander 3D Pointer reticle, and Click-to-Follow entity picking.
/// </summary>
public partial class MainWorld
{
    private enum CommanderEntityKind : byte
    {
        None = 0,
        Hero = 1,
        CreatureAgent = 2,
        Companion = 3,
        BuilderCrew = 4,
        ColonistLogistics = 5,
        Elf = 6,
        NomadGiantCrab = 7,
        PhaseE2GiantCrab = 8,
        PhaseE2FlyingMount = 9
    }

    private readonly record struct CommanderFollowTarget(
        CommanderEntityKind Kind,
        int Index,
        ulong EntityId,
        string DisplayName,
        float AimHeightOffset);

    private readonly record struct CommanderPickedEntity(
        CommanderEntityKind Kind,
        int Index,
        ulong EntityId,
        string DisplayName,
        string Detail,
        SVector3 BasePosition,
        float AimHeightOffset,
        float RingRadius,
        float RayDistance);

    private CommanderFollowTarget _commanderFollowTarget;
    private CommanderPickedEntity _hoveredCommanderEntity;
    private MeshInstance3D? _commanderPointerNode;
    private StandardMaterial3D? _commanderPointerMat;
    private Label3D? _commanderHoverWorldLabel;
    private string _lastCommanderHoverWorldText = string.Empty;
    private bool _commanderFollowHooked;

    private static readonly Color CommanderPointerIdleColor = new(0.24f, 0.90f, 1.00f, 0.88f);
    private static readonly Color CommanderPointerHoverColor = new(1.00f, 0.84f, 0.18f, 0.98f);

    private void UpdatePlacementPreview()
    {
        if (_placementPreviewBox == null || _cameraController?.Camera == null || _voxelWorld == null)
            return;

        bool modalOrProofBlocked = (_creativeMenu?.IsOpen ?? false) || (_heroInventoryMenu?.IsOpen ?? false) || _isPaused ||
            _autoCaptureVisualParityProof || _autoCaptureElvenCanopyProof || _autoCaptureCombatProof || _autoCaptureCrabProof ||
            _autoCaptureSkyIslandProof || _autoCaptureTreeFallProof || _autoCaptureTreeLeavesProof || _autoCaptureFoveaProof ||
            _autoCaptureVisualAuditProof || _autoCaptureAfterlifeHostProof || _autoCaptureRadialHollowEarthProof || _possessionFollowOn;
        bool blueprintActive = _blueprintProjector != null && _blueprintProjector.HasActiveBlueprint;
        UpdateCommanderFollowAndPointer(suppressPointer: modalOrProofBlocked || _dragStartVoxel.HasValue || blueprintActive);

        // Skip single-block preview if currently actively dragging a multi-block designation box
        if (_dragStartVoxel.HasValue)
            return;

        // Hide preview if modal menus are open
        if (modalOrProofBlocked || !HeroCanUseTools(ReadFateView())) // a dying, dead or spirit Hero cannot touch a block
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
            _placementPreviewBox.Visible = !(_cameraController.Mode == CameraMode.CommanderOrbit && _hoveredCommanderEntity.Kind != CommanderEntityKind.None);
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
        SVector3 origin;
        SVector3 dir;
        float maxDist;

        if (_cameraController.Mode == CameraMode.CommanderOrbit)
        {
            var mousePos = GetViewport().GetMousePosition();
            Vector3 rayOrigin = cam.ProjectRayOrigin(mousePos);
            Vector3 rayNormal = cam.ProjectRayNormal(mousePos);
            origin = new SVector3(rayOrigin.X, rayOrigin.Y, rayOrigin.Z);
            dir = new SVector3(rayNormal.X, rayNormal.Y, rayNormal.Z);
            maxDist = 160.0f;
        }
        else
        {
            Vector3 camPos = cam.GlobalPosition;
            Vector3 camFwd = -cam.GlobalTransform.Basis.Z;
            origin = new SVector3(camPos.X, camPos.Y, camPos.Z);
            dir = new SVector3(camFwd.X, camFwd.Y, camFwd.Z);
            maxDist = 8.0f;
        }

        // Radial entity inspection for live HUD/F3 telemetry parity
        string entityInfo = "None";
        float minEntityDist = float.PositiveInfinity;
        int inspectedEntityId = 0;
        bool hit;
        int hx, hy, hz, px, py, pz;
        Chimera.Core.Voxels.Voxel hitVoxel = default;
        byte placeFluidDepth = 0;
        float maxPressureKPa = 0.0f;
        SVector3 playerPos;

        lock (_radialHollowLock)
        {
            int count = _radialHollowSnapshot.EntityCount;
            for (int i = 0; i < count && i < _radialEntitiesSnapshot.Length; i++)
            {
                ref readonly var ent = ref _radialEntitiesSnapshot[i];
                if (ent.Alive == 0) continue;
                SVector3 toEnt = ent.Body.Position - origin;
                float proj = SVector3.Dot(toEnt, dir);
                if (proj > 0f && proj < maxDist)
                {
                    SVector3 closest = origin + dir * proj;
                    float distToRay = SVector3.Distance(ent.Body.Position, closest);
                    float hitRadius = ent.Role == Chimera.Core.HollowEarthRadial.HollowEarthEntityRole.ManaTitanGrazer ||
                                      ent.Role == Chimera.Core.HollowEarthRadial.HollowEarthEntityRole.AbyssalManaWyrm
                        ? 1.55f
                        : 1.05f;
                    if (distToRay <= hitRadius && proj < minEntityDist)
                    {
                        minEntityDist = proj;
                        inspectedEntityId = ent.Id;
                        string stateLabel = ent.IsGrazing != 0 ? "Grazing" : "Roaming";
                        entityInfo = $"{ent.Role} (ID #{ent.Id}) | Dist: {proj:F1}m | HP: {ent.Health:F0}/{ent.MaxHealth:F0} | State: [{stateLabel}]";
                    }
                }
            }

            playerPos = _radialHollowSnapshot.PlayerBody.Position;
            maxPressureKPa = _radialHollowSnapshot.Summary.MaxFluidPressureKPa;
            hit = _radialHollowLoop.RaycastSolidVoxel(origin, dir, maxDist, out hx, out hy, out hz, out px, out py, out pz);
            if (hit)
            {
                hitVoxel = _radialHollowLoop.World.GetVoxel(hx, hy, hz);
                if (_radialHollowLoop.FluidSimulator.InBounds(px, py, pz))
                {
                    placeFluidDepth = _radialHollowLoop.FluidSimulator.GetCell(px, py, pz).WaterDepth;
                }
            }
        }

        _targetedEntityTelemetry = entityInfo;
        _targetedEntityId = (ulong)Math.Max(0, inspectedEntityId);
        _targetedEntityIsPawn = false;
        _targetedEntityDistance = minEntityDist;

        if (!hit)
        {
            _placementPreviewBox.Visible = false;
            _miningOverlay?.SetSelectedBlock(0, 0, 0, hasTarget: false);
            _miningOverlay?.UpdateOverlay(0, 0, 0, 0.0f, 63, DfStrikeResultType.Deflected);
            return;
        }

        string matName = hitVoxel.IsAir ? "Air" : MaterialRegistry.GetMaterialName(hitVoxel.Material);
        string hydroSuffix = placeFluidDepth > 0
            ? $" | Hydro: Depth {placeFluidDepth}/7, MaxHead {maxPressureKPa:F1} kPa"
            : string.Empty;
        _targetedBlockTelemetry = $"({hx}, {hy}, {hz}) | Material: {matName} (ID: {(int)hitVoxel.Material}) | Solid: {hitVoxel.IsSolid} [Hollow Earth]{hydroSuffix}";

        if (_miningOverlay != null)
        {
            bool breakable = hitVoxel.IsSolid && hitVoxel.Material != MaterialId.RockSlade;
            _miningOverlay.SetSelectedBlock(hx, hy, hz, hasTarget: breakable);
            _miningOverlay.UpdateOverlay(hx, hy, hz, 0.0f, 63, DfStrikeResultType.Deflected);
        }

        SVector3 halfExt = new(CameraController.PlayerWidth * 0.5f, CameraController.PlayerHeight * 0.5f, CameraController.PlayerWidth * 0.5f);
        bool overlapsHero = VoxelPlacementRules.CellOverlapsBody(px, py, pz, playerPos - halfExt, playerPos + halfExt);
        float pulse = 0.25f + 0.15f * MathF.Sin((float)(Time.GetTicksMsec() % 1000000) * 0.005f);

        if (_cameraController.Mode == CameraMode.CommanderOrbit)
        {
            _placementPreviewBox.GlobalPosition = new Vector3(px + 0.5f, py + 0.5f, pz + 0.5f);
            _placementPreviewBox.Scale = Vector3.One;
            if (_previewMaterial != null)
            {
                _previewMaterial.AlbedoColor = overlapsHero
                    ? new Color(1.0f, 0.2f, 0.2f, pulse + 0.15f)
                    : new Color(0.2f, 0.95f, 1.0f, pulse);
            }
        }
        else
        {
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
                _previewMaterial.AlbedoColor = overlapsHero
                    ? new Color(0.90f, 0.65f, 0.40f, 0.08f)
                    : new Color(0.98f, 0.96f, 0.88f, 0.20f + 0.08f * pulse);
            }
        }
        _placementPreviewBox.Visible = true;
    }

    private void EnsureCommanderFollowHooked()
    {
        if (_commanderFollowHooked || _cameraController == null) return;
        _cameraController.CommanderFollowReleased += OnCommanderFollowReleased;
        _commanderFollowHooked = true;
    }

    private void OnCommanderFollowReleased()
    {
        _commanderFollowTarget = default;
    }

    private void SetCommanderFollowTarget(in CommanderPickedEntity picked)
    {
        EnsureCommanderFollowHooked();
        _commanderFollowTarget = new CommanderFollowTarget(
            picked.Kind,
            picked.Index,
            picked.EntityId,
            picked.DisplayName,
            picked.AimHeightOffset);
        var focusPos = new Vector3(
            picked.BasePosition.X,
            picked.BasePosition.Y + picked.AimHeightOffset,
            picked.BasePosition.Z);
        _cameraController?.SetCommanderFollowActive(true, focusPos);
        _lastMiningFeedback = $"Following: {picked.DisplayName} (WASD/Esc to release)";
    }

    private void ClearCommanderFollow(string reason)
    {
        bool hadTarget = _commanderFollowTarget.Kind != CommanderEntityKind.None ||
                         (_cameraController?.IsCommanderFollowActive ?? false);
        _commanderFollowTarget = default;
        _cameraController?.CancelCommanderFollow(notify: false);
        if (hadTarget)
        {
            _lastMiningFeedback = $"Follow released ({reason})";
        }
    }

    private void UpdateCommanderFollowAndPointer(bool suppressPointer)
    {
        EnsureCommanderFollowHooked();

        if (_cameraController == null || _cameraController.Mode != CameraMode.CommanderOrbit || _cameraController.Camera == null)
        {
            _hoveredCommanderEntity = default;
            if (_commanderPointerNode != null) _commanderPointerNode.Visible = false;
            if (_commanderHoverWorldLabel != null) _commanderHoverWorldLabel.Visible = false;
            return;
        }

        // 1. Update live follow target tracking every frame
        if (_commanderFollowTarget.Kind != CommanderEntityKind.None && _cameraController.IsCommanderFollowActive)
        {
            if (TryResolveCommanderFollowPosition(in _commanderFollowTarget, out SVector3 livePos))
            {
                _cameraController.UpdateCommanderFollowPosition(new Vector3(
                    livePos.X,
                    livePos.Y + _commanderFollowTarget.AimHeightOffset,
                    livePos.Z));
            }
            else
            {
                ClearCommanderFollow("Target unavailable");
            }
        }
        else if (_commanderFollowTarget.Kind != CommanderEntityKind.None && !_cameraController.IsCommanderFollowActive)
        {
            _commanderFollowTarget = default;
        }

        if (suppressPointer)
        {
            _hoveredCommanderEntity = default;
            if (_commanderPointerNode != null) _commanderPointerNode.Visible = false;
            if (_commanderHoverWorldLabel != null) _commanderHoverWorldLabel.Visible = false;
            return;
        }

        EnsureCommanderPointerBuilt();
        if (_commanderPointerNode == null) return;

        var cam = _cameraController.Camera;
        Vector2 mousePos = GetViewport().GetMousePosition();
        Vector3 rayOrigin = cam.ProjectRayOrigin(mousePos);
        Vector3 rayNormal = cam.ProjectRayNormal(mousePos);
        SVector3 origin = new(rayOrigin.X, rayOrigin.Y, rayOrigin.Z);
        SVector3 dir = new(rayNormal.X, rayNormal.Y, rayNormal.Z);
        const float maxDist = 160.0f;

        bool hitEntity = TryPickCommanderEntityAtRay(origin, dir, maxDist, out var picked);
        _hoveredCommanderEntity = hitEntity ? picked : default;

        bool hasPoint = false;
        Vector3 pointerPos = Vector3.Zero;
        float ringScale = 1.0f;

        if (hitEntity)
        {
            hasPoint = true;
            pointerPos = new Vector3(picked.BasePosition.X, picked.BasePosition.Y, picked.BasePosition.Z);
            ringScale = MathF.Max(0.95f, picked.RingRadius / 0.56f);
            _targetedEntityTelemetry = $"{picked.DisplayName} | {picked.Detail} | Dist: {picked.RayDistance:F1}m [LMB to Follow]";
        }
        else if (_voxelWorld != null && VoxelRaycast.Cast(_voxelWorld, origin, dir, maxDistance: maxDist, out var voxelHit))
        {
            hasPoint = true;
            SVector3 pt = origin + dir * voxelHit.Distance;
            pointerPos = new Vector3(pt.X, pt.Y, pt.Z);
        }
        else if (MathF.Abs(rayNormal.Y) > 0.0001f)
        {
            float planeY = _currentSliceY < 200.0f ? _currentSliceY : _cameraController.CommanderTarget.Y;
            float t = (planeY - rayOrigin.Y) / rayNormal.Y;
            if (t > 0.5f && t < maxDist)
            {
                hasPoint = true;
                pointerPos = rayOrigin + rayNormal * t;
            }
        }

        if (!hasPoint)
        {
            _commanderPointerNode.Visible = false;
            if (_commanderHoverWorldLabel != null) _commanderHoverWorldLabel.Visible = false;
            return;
        }

        float animSec = (Time.GetTicksMsec() % 1000000UL) * 0.001f;
        float pulse = hitEntity ? (1.0f + 0.08f * MathF.Sin(animSec * 6.5f)) : 1.0f;
        _commanderPointerNode.Visible = true;
        _commanderPointerNode.GlobalPosition = pointerPos;
        _commanderPointerNode.Rotation = new Vector3(0.0f, animSec * (hitEntity ? 1.8f : 0.7f), 0.0f);
        _commanderPointerNode.Scale = new Vector3(ringScale * pulse, 1.0f, ringScale * pulse);

        if (_commanderPointerMat != null)
        {
            _commanderPointerMat.AlbedoColor = hitEntity ? CommanderPointerHoverColor : CommanderPointerIdleColor;
        }

        if (_commanderHoverWorldLabel != null)
        {
            if (hitEntity)
            {
                _commanderHoverWorldLabel.Visible = true;
                _commanderHoverWorldLabel.GlobalPosition = new Vector3(
                    picked.BasePosition.X,
                    picked.BasePosition.Y + (picked.AimHeightOffset * 2.0f) + 0.65f,
                    picked.BasePosition.Z);
                if (!string.Equals(_lastCommanderHoverWorldText, picked.DisplayName, StringComparison.Ordinal))
                {
                    _lastCommanderHoverWorldText = picked.DisplayName;
                    _commanderHoverWorldLabel.Text = $"{picked.DisplayName}\nClick to Follow";
                }
            }
            else
            {
                _commanderHoverWorldLabel.Visible = false;
            }
        }
    }

    private bool TryResolveCommanderFollowPosition(in CommanderFollowTarget target, out SVector3 livePos)
    {
        switch (target.Kind)
        {
            case CommanderEntityKind.Hero:
                if (_cameraController != null)
                {
                    Vector3 hp = _cameraController.HeroPosition;
                    livePos = new SVector3(hp.X, hp.Y, hp.Z);
                    return true;
                }
                lock (_heroInputLock) { livePos = _heroKinematicBody.Position; }
                return true;

            case CommanderEntityKind.CreatureAgent:
                if (_creatureAgents != null &&
                    (uint)target.Index < (uint)_creatureAgents.Length &&
                    _creatureAgents[target.Index].IsAlive &&
                    _creatureAgents[target.Index].EntityId == target.EntityId)
                {
                    livePos = _creatureAgents[target.Index].Position;
                    return true;
                }
                livePos = default;
                return false;

            case CommanderEntityKind.Companion:
                if ((uint)target.Index < (uint)PledgedCompanionRoster.MaxCompanions &&
                    _companionStatus[target.Index].TryRead(out var cs))
                {
                    livePos = cs.Position;
                    return true;
                }
                livePos = default;
                return false;

            case CommanderEntityKind.BuilderCrew:
            {
                var buf = _builderCarryBuffers[_builderCarryFrontIndex];
                int count = Math.Min(_builderCarryCount, buf.Length);
                if ((uint)target.Index < (uint)count && buf[target.Index].EntityId == target.EntityId)
                {
                    livePos = buf[target.Index].Position;
                    return true;
                }
                for (int i = 0; i < count; i++)
                {
                    if (buf[i].EntityId == target.EntityId)
                    {
                        livePos = buf[i].Position;
                        return true;
                    }
                }
                livePos = default;
                return false;
            }

            case CommanderEntityKind.ColonistLogistics:
            {
                var colonists = _snapshotBuffer?.Current?.Colonists;
                if (colonists != null)
                {
                    int limit = Math.Min(colonists.Count, 24);
                    if ((uint)target.Index < (uint)limit && (ulong)colonists[target.Index].ColonistId == target.EntityId)
                    {
                        livePos = colonists[target.Index].Position;
                        return true;
                    }
                    for (int i = 0; i < limit; i++)
                    {
                        if ((ulong)colonists[i].ColonistId == target.EntityId)
                        {
                            livePos = colonists[i].Position;
                            return true;
                        }
                    }
                }
                livePos = default;
                return false;
            }

            case CommanderEntityKind.Elf:
                if (_elvenPresenter != null && _elfRenderCount > 0)
                {
                    var elfBuf = _elfRenderBuffers[_elfRenderFrontIndex];
                    int count = Math.Min(_elfRenderCount, elfBuf.Length);
                    if ((uint)target.Index < (uint)count && (ulong)elfBuf[target.Index].ElfId == target.EntityId)
                    {
                        livePos = elfBuf[target.Index].Position;
                        return true;
                    }
                    for (int i = 0; i < count; i++)
                    {
                        if ((ulong)elfBuf[i].ElfId == target.EntityId)
                        {
                            livePos = elfBuf[i].Position;
                            return true;
                        }
                    }
                }
                livePos = default;
                return false;

            case CommanderEntityKind.NomadGiantCrab:
                if (_crabDeckReplica != null && _crabLatestPose.Tick > 0)
                {
                    livePos = _crabLatestPose.BodyCenter;
                    return true;
                }
                livePos = default;
                return false;

            case CommanderEntityKind.PhaseE2GiantCrab:
                if (_phaseECrabEngine != null && TryGetPhaseECrabCarapaceBounds(out SVector3 crabCenter, out _, out _, out _))
                {
                    livePos = crabCenter;
                    return true;
                }
                livePos = default;
                return false;

            case CommanderEntityKind.PhaseE2FlyingMount:
                if (_phaseEMountsSnapshotBuffer != null)
                {
                    var packet = _phaseEMountsSnapshotBuffer.Current;
                    if (packet.Active && (uint)target.Index < (uint)Math.Min(packet.MountCount, packet.Mounts.Length))
                    {
                        livePos = packet.Mounts[target.Index].Position;
                        return true;
                    }
                }
                livePos = default;
                return false;

            default:
                livePos = default;
                return false;
        }
    }

    private bool TryPickCommanderEntityAtRay(SVector3 origin, SVector3 dir, float maxDist, out CommanderPickedEntity best)
    {
        best = default;
        float bestRayDist = maxDist;
        float bestAxisDist = float.PositiveInfinity;

        float maxOccludedDist = maxDist;
        if (_voxelWorld != null && VoxelRaycast.Cast(_voxelWorld, origin, dir, maxDistance: maxDist, out var terrainHit))
        {
            if (_currentSliceY >= 200.0f || terrainHit.VoxelY <= (int)MathF.Floor(_currentSliceY))
            {
                maxOccludedDist = terrainHit.Distance + 0.75f;
            }
        }

        // 1. Hero
        {
            SVector3 heroPos;
            if (_cameraController != null)
            {
                Vector3 hp = _cameraController.HeroPosition;
                heroPos = new SVector3(hp.X, hp.Y, hp.Z);
            }
            else
            {
                lock (_heroInputLock) { heroPos = _heroKinematicBody.Position; }
            }

            if (TryHitVerticalSegment(origin, dir, maxOccludedDist, heroPos, 1.65f, 0.80f, out float rayDist, out float axisDist))
            {
                if (IsBetterEntityPick(rayDist, axisDist, bestRayDist, bestAxisDist))
                {
                    bestRayDist = rayDist;
                    bestAxisDist = axisDist;
                    best = new CommanderPickedEntity(CommanderEntityKind.Hero, 0, 0UL, "Hero", "Player Avatar", heroPos, 0.90f, 0.65f, rayDist);
                }
            }
        }

        // 2. Pledged Companions (_companionRoster via _companionStatus)
        bool companionSlotActive = false;
        int activeCompanionMask = 0;
        for (int i = 0; i < PledgedCompanionRoster.MaxCompanions; i++)
        {
            if (!_companionStatus[i].TryRead(out var cs)) continue;
            companionSlotActive = true;
            activeCompanionMask |= (1 << i);
            if (TryHitVerticalSegment(origin, dir, maxOccludedDist, cs.Position, 1.65f, 0.80f, out float rayDist, out float axisDist))
            {
                if (IsBetterEntityPick(rayDist, axisDist, bestRayDist, bestAxisDist))
                {
                    bestRayDist = rayDist;
                    bestAxisDist = axisDist;
                    best = new CommanderPickedEntity(
                        CommanderEntityKind.Companion,
                        i,
                        (ulong)(i + 1),
                        cs.Name,
                        $"{cs.Oath} · {cs.Activity}",
                        cs.Position,
                        0.90f,
                        0.60f,
                        rayDist);
                }
            }
        }

        // 3. Builder Crew (_blueprintBuilderCrew fallback when companion status not yet published for slot)
        if (_builderCarryCount > 0)
        {
            var carryBuf = _builderCarryBuffers[_builderCarryFrontIndex];
            int carryCount = Math.Min(_builderCarryCount, carryBuf.Length);
            for (int i = 0; i < carryCount; i++)
            {
                if (companionSlotActive && i < PledgedCompanionRoster.MaxCompanions && (activeCompanionMask & (1 << i)) != 0)
                    continue;
                ref readonly var bc = ref carryBuf[i];
                if (TryHitVerticalSegment(origin, dir, maxOccludedDist, bc.Position, 1.60f, 0.80f, out float rayDist, out float axisDist))
                {
                    if (IsBetterEntityPick(rayDist, axisDist, bestRayDist, bestAxisDist))
                    {
                        bestRayDist = rayDist;
                        bestAxisDist = axisDist;
                        best = new CommanderPickedEntity(
                            CommanderEntityKind.BuilderCrew,
                            i,
                            bc.EntityId,
                            $"Builder #{bc.EntityId}",
                            bc.Activity.ToString(),
                            bc.Position,
                            0.85f,
                            0.60f,
                            rayDist);
                    }
                }
            }
        }

        // 4. Colonist Logistics (_colonistLogistics via DoubleBufferedSnapshot.Colonists)
        var colonists = _snapshotBuffer?.Current?.Colonists;
        if (colonists != null && colonists.Count > 0)
        {
            int colCount = Math.Min(colonists.Count, 24);
            for (int i = 0; i < colCount; i++)
            {
                var col = colonists[i];
                if (TryHitVerticalSegment(origin, dir, maxOccludedDist, col.Position, 1.55f, 0.78f, out float rayDist, out float axisDist))
                {
                    if (IsBetterEntityPick(rayDist, axisDist, bestRayDist, bestAxisDist))
                    {
                        bestRayDist = rayDist;
                        bestAxisDist = axisDist;
                        best = new CommanderPickedEntity(
                            CommanderEntityKind.ColonistLogistics,
                            i,
                            (ulong)col.ColonistId,
                            $"Colonist #{col.ColonistId}",
                            ((ColonistUtilityAction)col.ActiveAction).ToString(),
                            col.Position,
                            0.85f,
                            0.58f,
                            rayDist);
                    }
                }
            }
        }

        // 5. Elves (_elvenPresenter / _elfRenderBuffers)
        if (_elvenPresenter != null && _elfRenderCount > 0)
        {
            var elfBuf = _elfRenderBuffers[_elfRenderFrontIndex];
            int elfCount = Math.Min(_elfRenderCount, elfBuf.Length);
            for (int i = 0; i < elfCount; i++)
            {
                ref readonly var elf = ref elfBuf[i];
                float h = MathF.Max(1.0f, elf.StatureM);
                if (TryHitVerticalSegment(origin, dir, maxOccludedDist, elf.Position, h, 0.78f, out float rayDist, out float axisDist))
                {
                    if (IsBetterEntityPick(rayDist, axisDist, bestRayDist, bestAxisDist))
                    {
                        bestRayDist = rayDist;
                        bestAxisDist = axisDist;
                        string act = ((ElvenActivity)Math.Min((int)elf.Activity, 5)).ToString();
                        best = new CommanderPickedEntity(
                            CommanderEntityKind.Elf,
                            i,
                            (ulong)elf.ElfId,
                            $"Elf #{elf.ElfId}",
                            elf.IsChild ? $"Child · {act}" : act,
                            elf.Position,
                            h * 0.55f,
                            0.58f,
                            rayDist);
                    }
                }
            }
        }

        // 6. Creature Agents (_creatureAgents: wildlife, troglodytes, talking colonist pawn)
        if (_creatureAgents != null)
        {
            for (int i = 0; i < _creatureAgents.Length; i++)
            {
                ref readonly var agent = ref _creatureAgents[i];
                if (!agent.IsAlive) continue;
                float h = MathF.Max(0.90f, agent.BodySizeSlider * 1.15f);
                float r = MathF.Max(0.85f, agent.BodySizeSlider);
                if (TryHitVerticalSegment(origin, dir, maxOccludedDist, agent.Position, h, r, out float rayDist, out float axisDist))
                {
                    if (IsBetterEntityPick(rayDist, axisDist, bestRayDist, bestAxisDist))
                    {
                        bestRayDist = rayDist;
                        bestAxisDist = axisDist;
                        string name;
                        string detail;
                        if (agent.IsPawn)
                        {
                            name = ColonistName;
                            detail = _colonistJobDriver?.CurrentJob.ToString() ?? "Colonist";
                        }
                        else if (agent.SpeciesId == (byte)CreatureSpeciesId.SubterraneanTroglodyte)
                        {
                            name = $"Troglodyte #{agent.EntityId}";
                            detail = "Subterranean";
                        }
                        else
                        {
                            name = CreatureSpeciesCatalog.TryGetRecord((CreatureSpeciesId)agent.SpeciesId, out var specRec)
                                ? specRec.SpeciesId.ToString()
                                : $"Creature #{agent.SpeciesId}";
                            detail = agent.Fear > 0.5f ? "Fleeing" : (agent.Hunger > 0.7f ? "Hunting" : "Wild");
                        }
                        best = new CommanderPickedEntity(
                            CommanderEntityKind.CreatureAgent,
                            i,
                            agent.EntityId,
                            name,
                            detail,
                            agent.Position,
                            h * 0.50f,
                            MathF.Max(0.60f, agent.BodySizeSlider * 0.75f),
                            rayDist);
                    }
                }
            }
        }

        // 7. Nomad Giant Crab (_crabLatestPose)
        if (_crabDeckReplica != null && _crabLatestPose.Tick > 0)
        {
            SVector3 crabPos = _crabLatestPose.BodyCenter;
            float crabRad = MathF.Max(2.8f, _crabLatestPose.LegLength * 0.85f);
            if (TryHitSphere(origin, dir, maxOccludedDist, crabPos, crabRad, out float rayDist, out float axisDist))
            {
                if (IsBetterEntityPick(rayDist, axisDist, bestRayDist, bestAxisDist))
                {
                    bestRayDist = rayDist;
                    bestAxisDist = axisDist;
                    best = new CommanderPickedEntity(
                        CommanderEntityKind.NomadGiantCrab,
                        0,
                        0UL,
                        "Nomad Giant Crab",
                        _crabLatestPose.IsResting ? "Resting" : "Striding",
                        crabPos,
                        0.0f,
                        crabRad * 0.65f,
                        rayDist);
                }
            }
        }

        // 8. Phase E2 Giant Crab Platform
        if (_phaseECrabEngine != null && TryGetPhaseECrabCarapaceBounds(out SVector3 pCrabCenter, out _, out SVector3 pCrabHalf, out _))
        {
            float crabRad = MathF.Max(2.6f, MathF.Max(pCrabHalf.X, pCrabHalf.Z) + 0.65f);
            if (TryHitSphere(origin, dir, maxOccludedDist, pCrabCenter, crabRad, out float rayDist, out float axisDist))
            {
                if (IsBetterEntityPick(rayDist, axisDist, bestRayDist, bestAxisDist))
                {
                    bestRayDist = rayDist;
                    bestAxisDist = axisDist;
                    best = new CommanderPickedEntity(
                        CommanderEntityKind.PhaseE2GiantCrab,
                        0,
                        0UL,
                        "Giant Crab Platform",
                        "Mobile Fortress",
                        pCrabCenter,
                        0.0f,
                        crabRad * 0.65f,
                        rayDist);
                }
            }
        }

        // 9. Phase E2 Flying Mounts
        if (_phaseEMountsSnapshotBuffer != null)
        {
            var packet = _phaseEMountsSnapshotBuffer.Current;
            if (packet.Active)
            {
                int count = Math.Min(packet.MountCount, packet.Mounts.Length);
                for (int m = 0; m < count; m++)
                {
                    ref readonly var mount = ref packet.Mounts[m];
                    if (TryHitSphere(origin, dir, maxOccludedDist, mount.Position, 1.50f, out float rayDist, out float axisDist))
                    {
                        if (IsBetterEntityPick(rayDist, axisDist, bestRayDist, bestAxisDist))
                        {
                            bestRayDist = rayDist;
                            bestAxisDist = axisDist;
                            best = new CommanderPickedEntity(
                                CommanderEntityKind.PhaseE2FlyingMount,
                                m,
                                mount.MountId,
                                $"{mount.Kind} #{m + 1}",
                                mount.IsGrounded != 0 ? "Perched" : "Soaring",
                                mount.Position,
                                0.0f,
                                0.95f,
                                rayDist);
                        }
                    }
                }
            }
        }

        return best.Kind != CommanderEntityKind.None;
    }

    private static bool IsBetterEntityPick(float rayDist, float axisDist, float bestRayDist, float bestAxisDist)
    {
        return rayDist < bestRayDist - 0.35f || (MathF.Abs(rayDist - bestRayDist) <= 0.35f && axisDist < bestAxisDist);
    }

    private static bool TryHitVerticalSegment(
        SVector3 origin,
        SVector3 dir,
        float maxDist,
        SVector3 basePos,
        float height,
        float radius,
        out float rayDist,
        out float axisDist)
    {
        SVector3 w0 = origin - basePos;
        float b = dir.Y;
        float p = SVector3.Dot(dir, w0);
        float q = w0.Y;
        float denom = 1.0f - (b * b);

        float tSeg = denom > 1e-5f ? (q - (b * p)) / denom : q;
        tSeg = Math.Clamp(tSeg, 0.0f, height);

        float sRay = Math.Clamp((b * tSeg) - p, 0.0f, maxDist);
        tSeg = Math.Clamp(q + (sRay * b), 0.0f, height);

        SVector3 closestRay = origin + (dir * sRay);
        SVector3 closestSeg = new(basePos.X, basePos.Y + tSeg, basePos.Z);
        axisDist = SVector3.Distance(closestRay, closestSeg);
        rayDist = sRay;
        return sRay > 0.05f && sRay <= maxDist && axisDist <= radius;
    }

    private static bool TryHitSphere(
        SVector3 origin,
        SVector3 dir,
        float maxDist,
        SVector3 center,
        float radius,
        out float rayDist,
        out float axisDist)
    {
        SVector3 toCenter = center - origin;
        float proj = SVector3.Dot(toCenter, dir);
        if (proj <= 0.05f || proj > maxDist)
        {
            rayDist = float.PositiveInfinity;
            axisDist = float.PositiveInfinity;
            return false;
        }
        SVector3 closest = origin + (dir * proj);
        axisDist = SVector3.Distance(center, closest);
        rayDist = proj;
        return axisDist <= radius;
    }

    private void EnsureCommanderPointerBuilt()
    {
        if (_commanderPointerNode != null) return;

        _commanderPointerMat = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            VertexColorUseAsAlbedo = true,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            CullMode = BaseMaterial3D.CullModeEnum.Back,
            AlbedoColor = CommanderPointerIdleColor
        };

        _commanderPointerNode = new MeshInstance3D
        {
            Name = "Commander3DPointerReticle",
            Mesh = BuildCommanderPointerArrayMesh(),
            MaterialOverride = _commanderPointerMat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Visible = false
        };
        AddChild(_commanderPointerNode);

        _commanderHoverWorldLabel = new Label3D
        {
            Name = "CommanderHoverWorldLabel",
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            FixedSize = true,
            PixelSize = 0.0014f,
            NoDepthTest = true,
            FontSize = 24,
            OutlineSize = 8,
            Modulate = new Color(1.00f, 0.90f, 0.35f),
            OutlineModulate = new Color(0.03f, 0.04f, 0.07f, 0.95f),
            Visible = false
        };
        AddChild(_commanderHoverWorldLabel);
    }

    private static ArrayMesh BuildCommanderPointerArrayMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        Color ringCol = new(1.0f, 1.0f, 1.0f, 0.92f);
        Color tickCol = new(1.0f, 1.0f, 1.0f, 0.98f);
        Color needleCol = new(1.0f, 1.0f, 1.0f, 0.95f);

        // 1. Ground Ring (24-segment closed annulus prism, CW winding)
        const int segments = 24;
        const float rInner = 0.42f;
        const float rOuter = 0.56f;
        const float yBot = 0.03f;
        const float yTop = 0.09f;

        for (int i = 0; i < segments; i++)
        {
            float a0 = (i / (float)segments) * MathF.Tau;
            float a1 = ((i + 1) / (float)segments) * MathF.Tau;
            float c0 = MathF.Cos(a0), s0 = MathF.Sin(a0);
            float c1 = MathF.Cos(a1), s1 = MathF.Sin(a1);
            float cm = MathF.Cos((a0 + a1) * 0.5f), sm = MathF.Sin((a0 + a1) * 0.5f);

            Vector3 ib0 = new(c0 * rInner, yBot, s0 * rInner);
            Vector3 ob0 = new(c0 * rOuter, yBot, s0 * rOuter);
            Vector3 it0 = new(c0 * rInner, yTop, s0 * rInner);
            Vector3 ot0 = new(c0 * rOuter, yTop, s0 * rOuter);

            Vector3 ib1 = new(c1 * rInner, yBot, s1 * rInner);
            Vector3 ob1 = new(c1 * rOuter, yBot, s1 * rOuter);
            Vector3 it1 = new(c1 * rInner, yTop, s1 * rInner);
            Vector3 ot1 = new(c1 * rOuter, yTop, s1 * rOuter);

            Vector3 radialOut = new(cm, 0.0f, sm);

            // Top (+Y), Bottom (-Y), Outer (+radial), Inner (-radial)
            AddQuadCW(st, it0, ot0, ot1, it1, Vector3.Up, ringCol);
            AddQuadCW(st, ib0, ib1, ob1, ob0, Vector3.Down, ringCol);
            AddQuadCW(st, ob0, ob1, ot1, ot0, radialOut, ringCol);
            AddQuadCW(st, ib0, it0, it1, ib1, -radialOut, ringCol);
        }

        // 2. Four Cardinal Reticle Fins (closed CW rectangular prisms)
        const float finLen = 0.20f;
        const float finHalfW = 0.035f;
        AddClosedPrismCW(st, new Vector3(0.0f, yBot, -(rOuter + finLen * 0.5f)), finHalfW, (yTop - yBot) * 0.5f, finLen * 0.5f, tickCol);
        AddClosedPrismCW(st, new Vector3(0.0f, yBot, rOuter + finLen * 0.5f), finHalfW, (yTop - yBot) * 0.5f, finLen * 0.5f, tickCol);
        AddClosedPrismCW(st, new Vector3(-(rOuter + finLen * 0.5f), yBot, 0.0f), finLen * 0.5f, (yTop - yBot) * 0.5f, finHalfW, tickCol);
        AddClosedPrismCW(st, new Vector3(rOuter + finLen * 0.5f, yBot, 0.0f), finLen * 0.5f, (yTop - yBot) * 0.5f, finHalfW, tickCol);

        // 3. Subtle Vertical Needle (4-sided closed diamond obelisk, CW winding)
        Vector3 needleTipBottom = new(0.0f, 0.16f, 0.0f);
        Vector3 needleTipTop = new(0.0f, 0.96f, 0.0f);
        const float collarY = 0.30f;
        const float collarR = 0.075f;
        Vector3 cN = new(0.0f, collarY, -collarR);
        Vector3 cE = new(collarR, collarY, 0.0f);
        Vector3 cS = new(0.0f, collarY, collarR);
        Vector3 cW = new(-collarR, collarY, 0.0f);

        AddTriCW(st, needleTipTop, cN, cE, new Vector3(1.0f, 0.25f, -1.0f).Normalized(), needleCol);
        AddTriCW(st, needleTipTop, cE, cS, new Vector3(1.0f, 0.25f, 1.0f).Normalized(), needleCol);
        AddTriCW(st, needleTipTop, cS, cW, new Vector3(-1.0f, 0.25f, 1.0f).Normalized(), needleCol);
        AddTriCW(st, needleTipTop, cW, cN, new Vector3(-1.0f, 0.25f, -1.0f).Normalized(), needleCol);

        AddTriCW(st, needleTipBottom, cE, cN, new Vector3(1.0f, -0.5f, -1.0f).Normalized(), needleCol);
        AddTriCW(st, needleTipBottom, cS, cE, new Vector3(1.0f, -0.5f, 1.0f).Normalized(), needleCol);
        AddTriCW(st, needleTipBottom, cW, cS, new Vector3(-1.0f, -0.5f, 1.0f).Normalized(), needleCol);
        AddTriCW(st, needleTipBottom, cN, cW, new Vector3(-1.0f, -0.5f, -1.0f).Normalized(), needleCol);

        return st.Commit();
    }

    private static void AddClosedPrismCW(SurfaceTool st, Vector3 baseCenter, float hx, float hy, float hz, Color color)
    {
        Vector3 c = baseCenter + new Vector3(0.0f, hy, 0.0f);
        Vector3 p000 = c + new Vector3(-hx, -hy, -hz);
        Vector3 p100 = c + new Vector3(hx, -hy, -hz);
        Vector3 p101 = c + new Vector3(hx, -hy, hz);
        Vector3 p001 = c + new Vector3(-hx, -hy, hz);
        Vector3 p010 = c + new Vector3(-hx, hy, -hz);
        Vector3 p110 = c + new Vector3(hx, hy, -hz);
        Vector3 p111 = c + new Vector3(hx, hy, hz);
        Vector3 p011 = c + new Vector3(-hx, hy, hz);

        AddQuadCW(st, p011, p111, p110, p010, Vector3.Up, color);
        AddQuadCW(st, p000, p100, p101, p001, Vector3.Down, color);
        AddQuadCW(st, p001, p101, p111, p011, Vector3.Back, color);
        AddQuadCW(st, p100, p000, p010, p110, Vector3.Forward, color);
        AddQuadCW(st, p101, p100, p110, p111, Vector3.Right, color);
        AddQuadCW(st, p000, p001, p011, p010, Vector3.Left, color);
    }

    private static void AddQuadCW(SurfaceTool st, Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, Vector3 normal, Color color)
    {
        AddTriCW(st, p0, p1, p2, normal, color);
        AddTriCW(st, p0, p2, p3, normal, color);
    }

    private static void AddTriCW(SurfaceTool st, Vector3 a, Vector3 b, Vector3 c, Vector3 normal, Color color)
    {
        st.SetNormal(normal);
        st.SetColor(color);
        // Godot 4 CW front-facing: (v1 - v0) x (v2 - v0) points opposite to outward normal
        if ((b - a).Cross(c - a).Dot(normal) > 0.0f)
        {
            st.AddVertex(a);
            st.AddVertex(c);
            st.AddVertex(b);
        }
        else
        {
            st.AddVertex(a);
            st.AddVertex(b);
            st.AddVertex(c);
        }
    }
}
