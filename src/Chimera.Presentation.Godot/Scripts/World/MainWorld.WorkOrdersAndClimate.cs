using System;
using System.Globalization;
using Chimera.Core.Common;
using Chimera.Core.Logistics;
using Chimera.Core.Macro.Items;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Macro.Thermodynamics;
using Chimera.Core.Micro.Perception;
using Chimera.Core.Micro.Psychology;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Presentation &amp; 60Hz simulation worker bridge for Conditional Work Orders, RimWorld Labor Schedules,
/// Nested Stockpile Bins, Room HVAC Climate Zones, and Arrhenius Food Spoilage.
/// </summary>
public partial class MainWorld
{
    private readonly object _workOrderClimateSync = new();
    private ConditionalWorkOrderEngine? _conditionalWorkOrders;
    private RoomClimateAndSpoilageEngine? _roomClimateSpoilage;
    private DfThermodynamicsEngine? _workOrderDfThermo;
    private readonly WorkOrderEvaluationResult[] _workOrderEvalScratch = new WorkOrderEvaluationResult[ConditionalWorkOrderEngine.DefaultMaxRules];
    private int _activeWorkOrderCount;
    private int _shelterQuartersZoneIndex = -1;
    private int _shelterFreezerZoneIndex = -1;
    private int _freezerCoolerDeviceIndex = -1;
    private int _quartersHeaterDeviceIndex = -1;
    private int _interRoomVentDeviceIndex = -1;
    private bool _workOrdersClimateInitialized;
    private ConceptScheduler _conceptScheduler = new(ConceptScheduler.DefaultMaxConcurrentScripts);
    private ConceptGlanceResult _latestPerceptionGlance;

    private void InitializeWorkOrdersAndClimate()
    {
        lock (_workOrderClimateSync)
        {
            if (_workOrdersClimateInitialized) return;

            _conditionalWorkOrders = new ConditionalWorkOrderEngine(
                maxRules: ConditionalWorkOrderEngine.DefaultMaxRules,
                maxBins: ConditionalWorkOrderEngine.DefaultMaxBins,
                maxColonists: 256);

            int sx = (int)MathF.Floor(_shelterCenterPos.X);
            int sy = (int)MathF.Floor(_shelterCenterPos.Y);
            int sz = (int)MathF.Floor(_shelterCenterPos.Z);

            // Seed nested stockpile containers (bins & barrels) inside the colony shelter
            var toolBin = NestedContainerBin.Create(1, ContainerBinKind.Bin, MaterialId.WoodOak, maxTotalUnits: 64, sx + 1, sy, sz + 1);
            toolBin.TryDeposit(SimItemArchetypeId.IronPickaxe, MaterialId.MetalIron, 2, 0.25f);
            toolBin.TryDeposit(SimItemArchetypeId.ForgedMetalIngot, MaterialId.MetalIron, 6, 0.50f);
            _conditionalWorkOrders.TryAddOrUpdateBin(in toolBin);

            var larderBarrel = NestedContainerBin.Create(2, ContainerBinKind.Barrel, MaterialId.WoodOak, maxTotalUnits: 96, sx - 2, sy, sz + 1);
            larderBarrel.TryDeposit(SimItemArchetypeId.PlumpHelmetMushroom, MaterialId.FloraPlumpHelmet, 12, 0.25f);
            larderBarrel.TryDeposit(SimItemArchetypeId.HeartyDwarvenAle, MaterialId.FloraPlumpHelmet, 4, 0.50f);
            _conditionalWorkOrders.TryAddOrUpdateBin(in larderBarrel);

            // Seed default conditional DF Manager work orders
            _conditionalWorkOrders.TryAddOrUpdateRule(WorkOrderRule.CreateDoUntilX(
                orderId: 1,
                archetype: SimItemArchetypeId.IronPickaxe,
                targetCount: 4,
                materialFilter: MaterialId.MetalIron,
                minQuality01: 0.25f,
                jobCategory: WorkJobCategory.Smithing,
                priority: 1));

            _conditionalWorkOrders.TryAddOrUpdateRule(WorkOrderRule.CreateDoUntilX(
                orderId: 2,
                archetype: SimItemArchetypeId.CaveMushroomStew,
                targetCount: 16,
                materialFilter: MaterialId.None,
                minQuality01: 0.0f,
                jobCategory: WorkJobCategory.Cooking,
                priority: 1));

            _conditionalWorkOrders.TryAddOrUpdateRule(WorkOrderRule.CreateDoXTimes(
                orderId: 3,
                archetype: SimItemArchetypeId.HardtackDwarfBread,
                repeatCount: 5,
                materialFilter: MaterialId.FloraCaveWheat,
                minQuality01: 0.25f,
                jobCategory: WorkJobCategory.Cooking,
                priority: 2));

            // Seed RimWorld priority specializations for lead colonists
            _conditionalWorkOrders.ScheduleMatrix.SetPriority(0, WorkJobCategory.Smithing, 1);
            _conditionalWorkOrders.ScheduleMatrix.SetPriority(0, WorkJobCategory.Cooking, 2);
            _conditionalWorkOrders.ScheduleMatrix.SetPriority(1, WorkJobCategory.Cooking, 1);
            _conditionalWorkOrders.ScheduleMatrix.SetPriority(1, WorkJobCategory.Hauling, 2);

            // Couple RoomClimateAndSpoilageEngine with DfThermodynamicsEngine & SpatialEnclosureCalculator
            _workOrderDfThermo = new DfThermodynamicsEngine(16, 8, 16);
            _workOrderDfThermo.SetCell(8, 3, 8, DfMaterialManifest.MatGranite, 10080.0f);
            _workOrderDfThermo.SetCell(4, 3, 8, DfMaterialManifest.MatIce, 9985.0f);

            _roomClimateSpoilage = new RoomClimateAndSpoilageEngine();

            RoomThermalZone quartersZone = _voxelWorld != null
                ? RoomThermalZone.CreateFromEnclosureScan(
                    1,
                    SpatialEnclosureCalculator.ScanEnclosure(_voxelWorld, sx, sy, sz),
                    targetTempK: 294.15f,
                    initialTempK: 290.15f,
                    exteriorTempK: 286.15f,
                    insulationFactor01: 0.80f,
                    anchorCellX: 8,
                    anchorCellY: 3,
                    anchorCellZ: 8)
                : RoomThermalZone.Create(
                    1,
                    volumeM3: 48.0f,
                    targetTempK: 294.15f,
                    initialTempK: 290.15f,
                    exteriorTempK: 286.15f,
                    insulationFactor01: 0.80f,
                    isEnclosed: true,
                    anchorCellX: 8,
                    anchorCellY: 3,
                    anchorCellZ: 8);

            RoomThermalZone freezerZone = _voxelWorld != null
                ? RoomThermalZone.CreateFromEnclosureScan(
                    2,
                    SpatialEnclosureCalculator.ScanEnclosure(_voxelWorld, sx - 2, sy, sz + 1),
                    targetTempK: 268.15f,
                    initialTempK: 275.15f,
                    exteriorTempK: 286.15f,
                    insulationFactor01: 0.90f,
                    anchorCellX: 4,
                    anchorCellY: 3,
                    anchorCellZ: 8)
                : RoomThermalZone.Create(
                    2,
                    volumeM3: 24.0f,
                    targetTempK: 268.15f,
                    initialTempK: 275.15f,
                    exteriorTempK: 286.15f,
                    insulationFactor01: 0.90f,
                    isEnclosed: true,
                    anchorCellX: 4,
                    anchorCellY: 3,
                    anchorCellZ: 8);

            _shelterQuartersZoneIndex = _roomClimateSpoilage.AddOrUpdateZone(in quartersZone);
            _shelterFreezerZoneIndex = _roomClimateSpoilage.AddOrUpdateZone(in freezerZone);

            _freezerCoolerDeviceIndex = _roomClimateSpoilage.AddOrUpdateDevice(RoomClimateDevice.CreateCooler(
                deviceId: 1,
                sourceZoneIndex: _shelterFreezerZoneIndex,
                sinkZoneIndex: _shelterQuartersZoneIndex,
                powerWatts: 3200.0f,
                targetTempK: 268.15f,
                copEfficiency: 2.5f));

            _quartersHeaterDeviceIndex = _roomClimateSpoilage.AddOrUpdateDevice(RoomClimateDevice.CreateHeater(
                deviceId: 2,
                sourceZoneIndex: _shelterQuartersZoneIndex,
                powerWatts: 2200.0f,
                targetTempK: 294.15f));

            _interRoomVentDeviceIndex = _roomClimateSpoilage.AddOrUpdateDevice(RoomClimateDevice.CreateVent(
                deviceId: 3,
                zoneAIndex: _shelterFreezerZoneIndex,
                zoneBIndex: _shelterQuartersZoneIndex,
                ventOpen01: 0.0f, // Closed by default so freezer retains sub-zero air
                maxConductanceWatts: 1200.0f));

            _roomClimateSpoilage.AddOrUpdateFoodStack(PerishableFoodStack.Create(
                stackId: 1,
                archetype: SimItemArchetypeId.PlumpHelmetMushroom,
                zoneIndex: _shelterFreezerZoneIndex,
                unitCount: 12,
                material: MaterialId.FloraPlumpHelmet));

            _roomClimateSpoilage.AddOrUpdateFoodStack(PerishableFoodStack.Create(
                stackId: 2,
                archetype: SimItemArchetypeId.RawFleshMorsel,
                zoneIndex: _shelterQuartersZoneIndex,
                unitCount: 6,
                material: MaterialId.Bone));

            _workOrdersClimateInitialized = true;
        }
    }

    private void StepWorkOrdersAndClimate(ulong microTickIndex)
    {
        if (!_workOrdersClimateInitialized)
        {
            InitializeWorkOrdersAndClimate();
        }

        lock (_workOrderClimateSync)
        {
            if (_conditionalWorkOrders == null || _roomClimateSpoilage == null) return;

            // Every 1Hz (60 micro-ticks), re-scan voxel enclosure geometry & evaluate conditional work orders
            if (microTickIndex % SimulationConstants.MicroTicksPerSimulationTick == 0)
            {
                if (_voxelWorld != null && _shelterQuartersZoneIndex >= 0 && _shelterFreezerZoneIndex >= 0)
                {
                    int sx = (int)MathF.Floor(_shelterCenterPos.X);
                    int sy = (int)MathF.Floor(_shelterCenterPos.Y);
                    int sz = (int)MathF.Floor(_shelterCenterPos.Z);

                    var quartersScan = SpatialEnclosureCalculator.ScanEnclosure(_voxelWorld, sx, sy, sz);
                    _roomClimateSpoilage.GetZone(_shelterQuartersZoneIndex).UpdateFromEnclosureScan(in quartersScan);

                    var freezerScan = SpatialEnclosureCalculator.ScanEnclosure(_voxelWorld, sx - 2, sy, sz + 1);
                    _roomClimateSpoilage.GetZone(_shelterFreezerZoneIndex).UpdateFromEnclosureScan(in freezerScan);
                }

                // Derive deterministic 24h colony hour (1 hour = 3600 sim ticks / 60s at default timescale)
                int hour0To23 = (int)((microTickIndex / SimulationConstants.SimulationTicksPerMacroTick) % 24UL);
                int colonistCount = _colonistLogistics?.ColonistCount ?? 16;

                _conditionalWorkOrders.StepEvaluateOrders(
                    microTickIndex,
                    hour0To23,
                    _workOrderEvalScratch,
                    out _activeWorkOrderCount,
                    colonistCount);

                // Couple RimWorld schedule joy/work preference to ColonistLogisticsEngine without allocating
                var shelterObs = BuildLivePerceptionObservation(colonistCount);
                _latestPerceptionGlance = _conceptScheduler.EvaluateGlance(in shelterObs, maxDataPointsBudget: 6);
                bool perceptionHazardAlert = _latestPerceptionGlance.ThreatLevel01 >= 0.65f ||
                    _latestPerceptionGlance.HasConcept(ConceptKind.FireHazard);

                if (_colonistLogistics != null)
                {
                    int sampleCount = Math.Min(16, _colonistLogistics.ColonistCount);
                    for (int c = 0; c < sampleCount; c++)
                    {
                        var act = _conditionalWorkOrders.ScheduleMatrix.GetScheduleHour(c, hour0To23);
                        float socialBias = perceptionHazardAlert ? 0.0f : (act == ScheduleActivityKind.Joy ? 0.85f : 0.0f);
                        _colonistLogistics.SetSocialSeekBias(c, socialBias);
                    }
                }
            }

            if (_workOrderDfThermo != null && microTickIndex % 6UL == 0)
            {
                _workOrderDfThermo.Step(microTickIndex);
            }

            _roomClimateSpoilage.Step(SimulationConstants.FixedMicroDeltaTime, _workOrderDfThermo);
        }
    }

    private bool TryHandleWorkOrdersClimateCommand(string cmd)
    {
        if (string.IsNullOrWhiteSpace(cmd)) return false;
        string[] parts = cmd.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0) return false;

        string verb = parts[0].ToLowerInvariant();
        if (verb is not ("/workorder" or "/schedule" or "/climate" or "/freezer" or "/perception"))
            return false;

        if (!_workOrdersClimateInitialized)
        {
            InitializeWorkOrdersAndClimate();
        }

        lock (_workOrderClimateSync)
        {
            switch (verb)
            {
                case "/workorder":
                    HandleWorkOrderCommandLocked(parts);
                    return true;
                case "/schedule":
                    HandleScheduleCommandLocked(parts);
                    return true;
                case "/climate":
                    HandleHvacCommandLocked(parts);
                    return true;
                case "/freezer":
                    HandleFreezerCommandLocked(parts);
                    return true;
                case "/perception":
                    HandlePerceptionCommandLocked();
                    return true;
                default:
                    return false;
            }
        }
    }

    private ConceptObservationInput BuildLivePerceptionObservation(int colonistCount)
    {
        float maxTempK = 290.0f;
        bool enclosed = false;
        if (_roomClimateSpoilage != null && _shelterQuartersZoneIndex >= 0 && _shelterQuartersZoneIndex < _roomClimateSpoilage.ZoneCount)
        {
            ref readonly var qZone = ref _roomClimateSpoilage.GetZone(_shelterQuartersZoneIndex);
            maxTempK = qZone.CurrentTempK;
            enclosed = qZone.IsEnclosed != 0;
        }

        float fireSignal = Math.Clamp((maxTempK - 315.0f) / 60.0f, 0.0f, 1.0f);
        float waterSignal = _heroKinematicBody.InFluid ? 0.65f : 0.0f;
        float crowd = Math.Clamp(colonistCount / 48.0f, 0.0f, 1.0f);
        float heroSpeed = _heroKinematicBody.Velocity.Length();
        float heroDist = System.Numerics.Vector3.Distance(
            _heroKinematicBody.Position,
            new System.Numerics.Vector3(_shelterCenterPos.X, _shelterCenterPos.Y, _shelterCenterPos.Z));

        return new ConceptObservationInput
        {
            Motion01 = Math.Clamp(heroSpeed * 0.15f + (_activeWorkOrderCount > 0 ? 0.25f : 0.05f), 0.0f, 1.0f),
            BlinkRateHz = 0.35f,
            FaceVisible01 = heroDist < 24.0f ? 0.72f : 0.25f,
            SkinToneRatio = heroDist < 24.0f ? 0.45f : 0.15f,
            Verticality01 = enclosed ? 0.80f : 0.35f,
            LeafGreenRatio = enclosed ? 0.10f : 0.35f,
            WindowRect01 = enclosed ? 0.65f : 0.10f,
            HandObjectGlint01 = _activeWorkOrderCount > 0 ? 0.55f : 0.10f,
            FlameFlicker01 = fireSignal,
            WaterSpecular01 = waterSignal,
            CrowdDensity01 = crowd,
            DistanceMeters = heroDist,
            SecondsUnmoving = heroSpeed < 0.05f ? 2.0f : 0.0f
        };
    }

    private void HandlePerceptionCommandLocked()
    {
        int colonistCount = _colonistLogistics?.ColonistCount ?? 16;
        var obs = BuildLivePerceptionObservation(colonistCount);
        _latestPerceptionGlance = _conceptScheduler.EvaluateGlance(in obs, maxDataPointsBudget: 6);
        var executed = _latestPerceptionGlance.GetExecutedConcepts();
        string firstConcept = executed.Length > 0 ? executed[0].ToString() : "None";
        _commandChat?.AddLogMessage(
            $"[color=#80deea]👁 ConceptRecognizer ({ConceptRecognizerEngine.ScriptCount} scripts):[/color] " +
            $"Primary={_latestPerceptionGlance.PrimaryConcept} (First={firstConcept}) | " +
            $"Scripts={_latestPerceptionGlance.ScriptsExecutedCount} (Coarse={_latestPerceptionGlance.CoarseScriptsExecutedCount}, Zoom={_latestPerceptionGlance.ZoomScriptsExecutedCount}) | " +
            $"BodyModel={_latestPerceptionGlance.InferredBodyModel} | Threat={_latestPerceptionGlance.ThreatLevel01:P0} | Survival={_latestPerceptionGlance.SurvivalConfidence01:P0}");
    }

    private void HandleWorkOrderCommandLocked(string[] parts)
    {
        if (_conditionalWorkOrders == null) return;

        string sub = parts.Length >= 2 ? parts[1].ToLowerInvariant() : "status";
        if (sub is "perception" or "glance")
        {
            HandlePerceptionCommandLocked();
            return;
        }
        if (sub == "add" && parts.Length >= 4 &&
            Enum.TryParse<SimItemArchetypeId>(parts[2], ignoreCase: true, out var archetype) &&
            int.TryParse(parts[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out int targetCount))
        {
            WorkOrderMode mode = parts.Length >= 5 && Enum.TryParse<WorkOrderMode>(parts[4], true, out var m)
                ? m
                : WorkOrderMode.DoUntilX;
            MaterialId mat = parts.Length >= 6 && Enum.TryParse<MaterialId>(parts[5], true, out var parsedMat)
                ? parsedMat
                : MaterialId.None;
            float minQ = parts.Length >= 7 && float.TryParse(parts[6], NumberStyles.Float, CultureInfo.InvariantCulture, out float q)
                ? q
                : 0.0f;

            uint nextId = (uint)(_conditionalWorkOrders.RuleCount + 10);
            WorkOrderRule rule = mode switch
            {
                WorkOrderMode.DoXTimes => WorkOrderRule.CreateDoXTimes(nextId, archetype, targetCount, mat, minQ),
                WorkOrderMode.DoForever => WorkOrderRule.CreateDoForever(nextId, archetype, mat, minQ),
                _ => WorkOrderRule.CreateDoUntilX(nextId, archetype, targetCount, mat, minQ)
            };
            _conditionalWorkOrders.TryAddOrUpdateRule(in rule);
            _commandChat?.AddLogMessage($"[color=#80cbc4]⚙ WorkOrder #{rule.OrderId}:[/color] {rule.Mode} {rule.TargetArchetype} x{rule.TargetCount} (Mat={rule.MaterialFilter}, MinQ={rule.MinQuality01:F2}).");
            return;
        }

        if (sub == "craft" && parts.Length >= 3 &&
            uint.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out uint craftId))
        {
            bool ok = _conditionalWorkOrders.NotifyOrderUnitCrafted(craftId, MaterialId.None, 0.50f, targetBinIndex: 0);
            _commandChat?.AddLogMessage(ok
                ? $"[color=#66bb6a]🔨 Crafted 1 unit for WorkOrder #{craftId} into Bin #1.[/color]"
                : $"[color=#ef5350]⚠ WorkOrder #{craftId} not active or missing.[/color]");
            return;
        }

        if (sub == "toggle" && parts.Length >= 3 &&
            uint.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out uint toggleId))
        {
            for (int i = 0; i < _conditionalWorkOrders.RuleCount; i++)
            {
                ref var r = ref _conditionalWorkOrders.GetRuleAt(i);
                if (r.OrderId != toggleId) continue;
                r.Suspended = r.Suspended == 0 ? (byte)1 : (byte)0;
                _commandChat?.AddLogMessage($"[color=#ffd54f]⚙ WorkOrder #{toggleId}[/color] Suspended={r.IsSuspended}.");
                return;
            }
        }

        _commandChat?.AddLogMessage($"[color=#80cbc4]⚙ WorkOrders ({_conditionalWorkOrders.RuleCount} rules, {_activeWorkOrderCount} active, {_conditionalWorkOrders.BinCount} nested bins):[/color]");
        for (int i = 0; i < _conditionalWorkOrders.RuleCount; i++)
        {
            ref readonly var r = ref _conditionalWorkOrders.GetRuleAt(i);
            _commandChat?.AddLogMessage($"  #{r.OrderId} {r.TargetArchetype} [{r.Mode}] Stock={r.CurrentStockpileCount}/{r.TargetCount} Rem={r.RemainingCount} Queued={r.IsQueuedForCraft} Colonist={r.AssignedColonistIndex}");
        }
        _commandChat?.AddLogMessage("[color=#b0bec5]Usage: /workorder [status | add <Archetype> <Count> [DoUntilX|DoXTimes|DoForever] | craft <id> | toggle <id>][/color]");
    }

    private void HandleScheduleCommandLocked(string[] parts)
    {
        if (_conditionalWorkOrders == null) return;
        var matrix = _conditionalWorkOrders.ScheduleMatrix;

        string sub = parts.Length >= 2 ? parts[1].ToLowerInvariant() : "status";
        if (sub == "priority" && parts.Length >= 5 &&
            int.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out int colIdx) &&
            ColonistWorkScheduleMatrix.TryParseJobCategory(parts[3], out var cat) &&
            byte.TryParse(parts[4], NumberStyles.Integer, CultureInfo.InvariantCulture, out byte prio))
        {
            matrix.SetPriority(colIdx, cat, prio);
            _commandChat?.AddLogMessage($"[color=#ce93d8]📅 Schedule:[/color] Colonist #{colIdx} {cat} priority -> {matrix.GetPriority(colIdx, cat)}.");
            return;
        }

        if (sub == "hour" && parts.Length >= 5 &&
            int.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out int cIdx) &&
            int.TryParse(parts[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out int hr) &&
            ColonistWorkScheduleMatrix.TryParseScheduleActivity(parts[4], out var act))
        {
            matrix.SetScheduleHour(cIdx, hr, act);
            _commandChat?.AddLogMessage($"[color=#ce93d8]📅 Schedule:[/color] Colonist #{cIdx} hour {hr:D2}:00 -> {act}.");
            return;
        }

        int inspectIdx = parts.Length >= 2 && int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsedIdx)
            ? parsedIdx
            : 0;

        _commandChat?.AddLogMessage($"[color=#ce93d8]📅 Colonist #{inspectIdx} Labor Priorities:[/color] Smith={matrix.GetPriority(inspectIdx, WorkJobCategory.Smithing)} Craft={matrix.GetPriority(inspectIdx, WorkJobCategory.Crafting)} Cook={matrix.GetPriority(inspectIdx, WorkJobCategory.Cooking)} Haul={matrix.GetPriority(inspectIdx, WorkJobCategory.Hauling)} Mine={matrix.GetPriority(inspectIdx, WorkJobCategory.Mining)}");
        _commandChat?.AddLogMessage($"  00h={matrix.GetScheduleHour(inspectIdx, 0)} | 08h={matrix.GetScheduleHour(inspectIdx, 8)} | 18h={matrix.GetScheduleHour(inspectIdx, 18)} | 21h={matrix.GetScheduleHour(inspectIdx, 21)}");
        _commandChat?.AddLogMessage("[color=#b0bec5]Usage: /schedule [colonistIdx | priority <col> <Cat> <0-4> | hour <col> <0-23> <Work|Sleep|Joy|Anything>][/color]");
    }

    private void HandleHvacCommandLocked(string[] parts)
    {
        if (_roomClimateSpoilage == null) return;

        string sub = parts.Length >= 2 ? parts[1].ToLowerInvariant() : "status";
        if (sub == "set" && parts.Length >= 4 &&
            int.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out int devId) &&
            float.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out float targetC))
        {
            for (int i = 0; i < _roomClimateSpoilage.DeviceCount; i++)
            {
                ref var d = ref _roomClimateSpoilage.GetDevice(i);
                if (d.DeviceId != devId) continue;
                d.TargetTempK = SimulationConstants.CelsiusToKelvin(targetC);
                _commandChat?.AddLogMessage($"[color=#4fc3f7]❄ Climate #{devId} ({d.Kind})[/color] Target -> {targetC:F1}°C ({d.TargetTempK:F2} K).");
                return;
            }
        }

        if (sub == "vent" && parts.Length >= 4 &&
            int.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out int ventId) &&
            float.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out float open01))
        {
            for (int i = 0; i < _roomClimateSpoilage.DeviceCount; i++)
            {
                ref var d = ref _roomClimateSpoilage.GetDevice(i);
                if (d.DeviceId != ventId) continue;
                d.VentOpen01 = Math.Clamp(open01, 0.0f, 1.0f);
                _commandChat?.AddLogMessage($"[color=#4fc3f7]🌬 Vent #{ventId}[/color] VentOpen01 -> {d.VentOpen01:F2}.");
                return;
            }
        }

        _commandChat?.AddLogMessage($"[color=#4fc3f7]🌡 Room Climate ({_roomClimateSpoilage.ZoneCount} zones, {_roomClimateSpoilage.DeviceCount} devices, {_roomClimateSpoilage.FoodStackCount} food stacks):[/color]");
        for (int z = 0; z < _roomClimateSpoilage.ZoneCount; z++)
        {
            ref readonly var zone = ref _roomClimateSpoilage.GetZone(z);
            _commandChat?.AddLogMessage($"  Zone #{zone.ZoneId}: {zone.CurrentTempCelsius:F2}°C ({zone.CurrentTempK:F1}K) | Vol={zone.VolumeM3:F1}m³ | Enclosed={zone.IsEnclosed != 0} | NetHeat={zone.NetThermalPowerWatts:F0}");
        }
        for (int f = 0; f < _roomClimateSpoilage.FoodStackCount; f++)
        {
            ref readonly var stack = ref _roomClimateSpoilage.GetFoodStack(f);
            _commandChat?.AddLogMessage($"  Food #{stack.StackId} ({stack.Archetype}): Fresh={stack.Freshness01:P1} | Frozen={stack.IsFrozen != 0} | Chilled={stack.IsRefrigerated != 0} | Rot={stack.LastComputedRotRatePerSec:E2}/s");
        }
    }

    private void HandleFreezerCommandLocked(string[] parts)
    {
        if (_roomClimateSpoilage == null || _shelterFreezerZoneIndex < 0 || _freezerCoolerDeviceIndex < 0) return;

        ref var cooler = ref _roomClimateSpoilage.GetDevice(_freezerCoolerDeviceIndex);
        ref var freezer = ref _roomClimateSpoilage.GetZone(_shelterFreezerZoneIndex);

        string sub = parts.Length >= 2 ? parts[1].ToLowerInvariant() : "status";
        if (sub == "on")
        {
            cooler.Enabled = 1;
            cooler.TargetTempK = 268.15f;
            freezer.TargetTempK = 268.15f;
        }
        else if (sub == "off")
        {
            cooler.Enabled = 0;
        }
        else if (sub == "temp" && parts.Length >= 3 &&
                 float.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float targetC))
        {
            float targetK = SimulationConstants.CelsiusToKelvin(targetC);
            cooler.Enabled = 1;
            cooler.TargetTempK = targetK;
            freezer.TargetTempK = targetK;
        }

        _commandChat?.AddLogMessage($"[color=#81d4fa]🧊 Shelter Frost-Larder:[/color] Enabled={cooler.Enabled != 0} | Temp={freezer.CurrentTempCelsius:F2}°C ({freezer.CurrentTempK:F2}K) | Target={SimulationConstants.KelvinToCelsius(cooler.TargetTempK):F1}°C | Freezing={freezer.IsFreezing} | ChillFlow={cooler.ActiveThermalFlowWatts:F0}");
    }
}
