using System;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using Godot;
using Chimera.Core.Logistics;
using Chimera.Core.Macro.Economy;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Micro.Social;
using Chimera.Core.Presentation;
using Chimera.Narrative;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Unmanaged 60 Hz telemetry snapshot for Phase 4 (Refined Materials, Minimal Workstations,
/// Spiral Market Bubbles, and Legendary Masters).
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct Phase4Snapshot
{
    public ulong MicroTickIndex;
    public int StationCount;
    public int ActiveProcessingCount;
    public int ReadyOutputCount;
    public int BubbleCount;
    public int MasterCount;
    public int DiscoveredMasterCount;
    public int LearnedMasterCount;
    public int ActiveColonistCrafters;
    public ulong UnlockedRecipeMask;
    public float AverageBubblePriceFactor;
}

/// <summary>
/// Phase 4 end-to-end integration in MainWorld: Refined Material Pipeline, Spiral Market Bubbles,
/// and Town Rumors / Legendary Masters with 0B steady-state worker GC and lock-free snapshot handoff.
/// </summary>
public partial class MainWorld
{
    private sealed class Phase4SnapshotPacket
    {
        public Phase4Snapshot Data;
    }

    private readonly object _phase4Lock = new();
    private readonly InWorldWorkstationManager _inWorldWorkstationManager = new();
    private readonly RefinedWorkstationEngine _refinedWorkstationEngine = new();
    private readonly SpiralMarketBubbleEngine _spiralMarketBubbleEngine = new();
    private readonly LegendaryMasterRumorEngine _legendaryMasterRumorEngine = new();
    private ulong _heroUnlockedMasterRecipes;

    private readonly Phase4SnapshotPacket[] _phase4SnapshotPackets =
    {
        new Phase4SnapshotPacket(),
        new Phase4SnapshotPacket()
    };
    private int _phase4SnapshotBufIdx;
    private DoubleBufferedSnapshot<Phase4SnapshotPacket>? _phase4SnapshotBuffer;
    private int _lastPhase4ReadyCount;
    private int _phase4FurnaceStationId = -1;
    private int _phase4GrinderStationId = -1;

    /// <summary>Initializes Phase 4 minimal workstations, spiral market bubbles, and grounded Legendary Masters.</summary>
    private void InitPhase4RefinedMarkets()
    {
        _phase4SnapshotBuffer ??= new DoubleBufferedSnapshot<Phase4SnapshotPacket>(_phase4SnapshotPackets[0]);

        lock (_phase4Lock)
        {
            _inWorldWorkstationManager.RegisterStation(
                _blastFurnaceStation.CrucibleX,
                _blastFurnaceStation.CrucibleY,
                _blastFurnaceStation.CrucibleZ,
                WorkstationType.ForgeHearth,
                MaterialId.RockBasalt,
                operatingTempK: 1420.0f);
            int furnacePhysIdx = _inWorldWorkstationManager.FindStationIndex(
                _blastFurnaceStation.CrucibleX,
                _blastFurnaceStation.CrucibleY,
                _blastFurnaceStation.CrucibleZ);

            _inWorldWorkstationManager.RegisterStation(
                _forgeStation.GrindstoneX,
                _forgeStation.GrindstoneY,
                _forgeStation.GrindstoneZ,
                WorkstationType.Grindstone,
                MaterialId.RockSandstone,
                operatingTempK: 293.15f,
                rpm: 60.0f);
            int grinderPhysIdx = _inWorldWorkstationManager.FindStationIndex(
                _forgeStation.GrindstoneX,
                _forgeStation.GrindstoneY,
                _forgeStation.GrindstoneZ);

            _phase4FurnaceStationId = _refinedWorkstationEngine.RegisterWorkstation(
                MinimalWorkstationKind.Furnace,
                _blastFurnaceStation.CrucibleX,
                _blastFurnaceStation.CrucibleY,
                _blastFurnaceStation.CrucibleZ,
                furnacePhysIdx);

            _phase4GrinderStationId = _refinedWorkstationEngine.RegisterWorkstation(
                MinimalWorkstationKind.GrinderWorkbench,
                _forgeStation.GrindstoneX,
                _forgeStation.GrindstoneY,
                _forgeStation.GrindstoneZ,
                grinderPhysIdx);

            if (_marketWorld != null)
            {
                lock (_economyLock)
                {
                    _spiralMarketBubbleEngine.PartitionSettlementsIntoSpiralBubbles(_config.Seed, _marketWorld);
                }
            }
            else
            {
                Span<SpiralSettlementInput> fallback = stackalloc SpiralSettlementInput[1];
                fallback[0] = new SpiralSettlementInput(
                    settlementId: 0,
                    civId: 1,
                    worldX: _shelterCenterPos.X,
                    worldZ: _shelterCenterPos.Z,
                    workstationCount: 2,
                    commodityPressure: 1.0f);
                _spiralMarketBubbleEngine.PartitionSettlementsIntoSpiralBubbles(_config.Seed, fallback);
            }

            _legendaryMasterRumorEngine.SeedRegionalMasters(
                _config.Seed,
                _spiralMarketBubbleEngine.Bubbles,
                (wx, wz) => _stratigraphy != null
                    ? _stratigraphy.GetSurfaceElevation((int)MathF.Floor(wx), (int)MathF.Floor(wz))
                    : _shelterCenterPos.Y);

            PublishPhase4SnapshotLocked(0UL, activeCrafters: 0);
        }

        GD.Print($"[Chimera.Phase4] Initialized {_refinedWorkstationEngine.SlotCount} workstations, {_spiralMarketBubbleEngine.BubbleCount} spiral bubbles, {_legendaryMasterRumorEngine.MasterCount} Legendary Masters.");
    }

    /// <summary>Simulation worker (60 Hz): steps Phase 4 engines with 0B steady-state GC and publishes snapshot.</summary>
    private void StepPhase4RefinedMarkets(ulong microTickIndex)
    {
        if (_phase4SnapshotBuffer == null) return;

        int activeCrafters = 0;
        if ((microTickIndex % 60UL) == 0UL && _colonistSnapshotBuffers != null)
        {
            var colBuf = _colonistSnapshotBuffers[_colonistSnapshotBufIdx];
            for (int i = 0; i < colBuf.Length; i++)
            {
                if (colBuf[i].ActiveAction == (byte)ColonistUtilityAction.CraftAtWorkshop)
                    activeCrafters++;
            }
        }

        MarketEconomy? economyRef = null;
        bool tookEconomyLock = false;
        if ((microTickIndex % 60UL) == 0UL && _marketWorld != null && Monitor.TryEnter(_economyLock))
        {
            tookEconomyLock = true;
            economyRef = _marketWorld.Economy;
        }

        try
        {
            lock (_phase4Lock)
            {
                _inWorldWorkstationManager.StepSimulationTick();
                _refinedWorkstationEngine.Step60Hz(microTickIndex, _inWorldWorkstationManager);
                _spiralMarketBubbleEngine.Step60Hz(microTickIndex, economyRef);
                PublishPhase4SnapshotLocked(microTickIndex, activeCrafters);
            }
        }
        finally
        {
            if (tookEconomyLock)
                Monitor.Exit(_economyLock);
        }
    }

    private void PublishPhase4SnapshotLocked(ulong microTickIndex, int activeCrafters)
    {
        var slots = _refinedWorkstationEngine.Slots;
        int processing = 0;
        int ready = 0;
        for (int i = 0; i < slots.Length; i++)
        {
            if (slots[i].State == MinimalWorkstationState.Processing) processing++;
            else if (slots[i].State == MinimalWorkstationState.ReadyToRetrieve) ready++;
        }

        var bubbles = _spiralMarketBubbleEngine.Bubbles;
        float factorSum = 0.0f;
        for (int i = 0; i < bubbles.Length; i++)
            factorSum += bubbles[i].BubblePriceFactor;
        float avgPriceFactor = bubbles.Length > 0 ? factorSum / bubbles.Length : 1.0f;

        var masters = _legendaryMasterRumorEngine.Masters;
        int discovered = 0;
        int learned = 0;
        for (int i = 0; i < masters.Length; i++)
        {
            if (masters[i].Discovered != 0) discovered++;
            if (masters[i].Learned != 0) learned++;
        }

        _phase4SnapshotBufIdx ^= 1;
        var packet = _phase4SnapshotPackets[_phase4SnapshotBufIdx];
        packet.Data = new Phase4Snapshot
        {
            MicroTickIndex = microTickIndex,
            StationCount = slots.Length,
            ActiveProcessingCount = processing,
            ReadyOutputCount = ready,
            BubbleCount = bubbles.Length,
            MasterCount = masters.Length,
            DiscoveredMasterCount = discovered,
            LearnedMasterCount = learned,
            ActiveColonistCrafters = activeCrafters,
            UnlockedRecipeMask = _heroUnlockedMasterRecipes,
            AverageBubblePriceFactor = avgPriceFactor
        };
        _phase4SnapshotBuffer!.Publish(packet);
    }

    /// <summary>Main thread (_Process): consumes Phase4Snapshot without blocking simulation worker.</summary>
    private void UpdatePhase4RefinedMarketsPresentation()
    {
        if (_phase4SnapshotBuffer == null) return;
        ref readonly var snap = ref _phase4SnapshotBuffer.Current.Data;
        if (snap.ReadyOutputCount > _lastPhase4ReadyCount)
        {
            TriggerAlertBanner($"Refined workstation output ready ({snap.ReadyOutputCount} station(s)) — right-click or /refine retrieve", 3.0f, new Color(0.45f, 0.95f, 0.65f));
        }
        _lastPhase4ReadyCount = snap.ReadyOutputCount;
    }

    /// <summary>Command Chat handler for /refine, /bubbles, /rumor, /masters, and /master.</summary>
    private bool TryHandlePhase4Command(string verb, string[] parts)
    {
        switch (verb)
        {
            case "/refine":
            case "refine":
                HandleRefineCommand(parts);
                return true;

            case "/bubbles":
            case "bubbles":
                HandleBubblesCommand();
                return true;

            case "/rumor":
            case "rumor":
                HandleRumorCommand();
                return true;

            case "/masters":
            case "masters":
                HandleMastersCommand();
                return true;

            case "/master":
            case "master":
                HandleMasterCommand(parts);
                return true;

            default:
                return false;
        }
    }

    private void HandleRefineCommand(string[] parts)
    {
        string sub = parts.Length >= 2 ? parts[1].ToLowerInvariant() : "status";
        lock (_phase4Lock)
        {
            switch (sub)
            {
                case "select":
                {
                    if (parts.Length < 4 || !int.TryParse(parts[2], out int stationId) || !byte.TryParse(parts[3], out byte recipeId))
                    {
                        _commandChat?.AddLogMessage("[color=#ffcc80]Usage:[/color] /refine select <stationId> <recipeId>");
                        return;
                    }
                    bool ok = _refinedWorkstationEngine.TrySelectOutput(stationId, recipeId, _heroUnlockedMasterRecipes);
                    if (ok && RefinedRecipeCatalog.TryGetRecipe(recipeId, out var spec))
                    {
                        _commandChat?.AddLogMessage($"[color=#81c784]⚙ Station #{stationId}:[/color] Selected #{recipeId} {spec.OutputKind} ({spec.InputUnits}x {spec.InputMaterial} -> {spec.OutputUnits}x {spec.OutputKind}, {spec.Dimensions.WidthMm}x{spec.Dimensions.HeightMm}x{spec.Dimensions.ThicknessMm}mm).");
                    }
                    else
                    {
                        _commandChat?.AddLogMessage($"[color=#ff5252]⚠ Cannot select recipe #{recipeId} on station #{stationId}[/color] (check station idle/kind match or Legendary Master unlock).");
                    }
                    return;
                }
                case "insert":
                {
                    if (parts.Length < 5 ||
                        !int.TryParse(parts[2], out int stationId) ||
                        !TryParseMaterialId(parts[3], out var mat) ||
                        !int.TryParse(parts[4], out int qty))
                    {
                        _commandChat?.AddLogMessage("[color=#ffcc80]Usage:[/color] /refine insert <stationId> <material> <qty>");
                        return;
                    }
                    bool ok = _refinedWorkstationEngine.TryInsertRawInput(stationId, mat, qty);
                    if (ok && _refinedWorkstationEngine.TryGetSlot(stationId, out var slot))
                    {
                        int bubbleId = _spiralMarketBubbleEngine.FindNearestBubbleId(slot.VoxelX, slot.VoxelZ);
                        _spiralMarketBubbleEngine.RecordWorkstationOrder(bubbleId, slot.Kind, slot.OutputKind, slot.OutputCount);
                        _commandChat?.AddLogMessage($"[color=#81c784]🔥 Inserted {qty}x {mat}[/color] into station #{stationId} -> crafting {slot.OutputCount}x {slot.OutputKind} ({slot.RemainingTicks} ticks).");
                    }
                    else
                    {
                        _commandChat?.AddLogMessage($"[color=#ff5252]⚠ Insert failed[/color] on station #{stationId} for {qty}x {mat}.");
                    }
                    return;
                }
                case "retrieve":
                {
                    if (parts.Length < 3 || !int.TryParse(parts[2], out int stationId))
                    {
                        _commandChat?.AddLogMessage("[color=#ffcc80]Usage:[/color] /refine retrieve <stationId>");
                        return;
                    }
                    if (_refinedWorkstationEngine.TryGetSlot(stationId, out var beforeSlot) &&
                        _refinedWorkstationEngine.TryRetrieveRefinedOutput(stationId, out var kind, out int units, out var dims))
                    {
                        int bubbleId = _spiralMarketBubbleEngine.FindNearestBubbleId(beforeSlot.VoxelX, beforeSlot.VoxelZ);
                        _spiralMarketBubbleEngine.RecordRefinedProduction(bubbleId, kind, units);
                        _commandChat?.AddLogMessage($"[color=#ffd700]📦 Retrieved {units}x {kind}[/color] ({dims.WidthMm}x{dims.HeightMm}x{dims.ThicknessMm}mm, wall {dims.WallThicknessMm}mm, {dims.VolumeCm3}cm³) -> logged to Bubble #{bubbleId}.");
                    }
                    else
                    {
                        _commandChat?.AddLogMessage($"[color=#ffcc80]ℹ Station #{stationId}[/color] has no completed output to retrieve yet.");
                    }
                    return;
                }
                default:
                {
                    var sb = new StringBuilder();
                    var slots = _refinedWorkstationEngine.Slots;
                    sb.Append($"[color=#80deea]⚙ Minimal Workstations ({slots.Length}):[/color] UnlockMask=0x{_heroUnlockedMasterRecipes:X}");
                    for (int i = 0; i < slots.Length; i++)
                    {
                        ref readonly var s = ref slots[i];
                        sb.Append($"\n  #{s.StationId} {s.Kind} @({s.VoxelX},{s.VoxelY},{s.VoxelZ}) State={s.State} Recipe=#{s.SelectedRecipeId} Output={s.OutputKind}x{s.OutputCount} Rem={s.RemainingTicks}");
                    }
                    sb.Append("\n  Recipes:");
                    var recipes = RefinedRecipeCatalog.All;
                    for (int i = 0; i < recipes.Length; i++)
                    {
                        ref readonly var r = ref recipes[i];
                        string lockTag = r.RequiresMasterUnlock != 0
                            ? ((_heroUnlockedMasterRecipes & (1UL << r.RecipeId)) != 0 ? " [unlocked]" : " [MASTER-LOCKED]")
                            : "";
                        sb.Append($" #{r.RecipeId}:{r.OutputKind}({r.RequiredStation},{r.InputUnits}x{r.InputMaterial}){lockTag};");
                    }
                    _commandChat?.AddLogMessage(sb.ToString());
                    return;
                }
            }
        }
    }

    private void HandleBubblesCommand()
    {
        lock (_phase4Lock)
        {
            var bubbles = _spiralMarketBubbleEngine.Bubbles;
            var profs = _spiralMarketBubbleEngine.ProfessionDemands;
            var sb = new StringBuilder($"[color=#ffd54f]🌀 Spiral Market Bubbles ({bubbles.Length}):[/color]");
            for (int i = 0; i < bubbles.Length; i++)
            {
                ref readonly var b = ref bubbles[i];
                sb.Append($"\n  Bubble #{b.BubbleId} (ring {b.SpiralRingIndex}) center=({b.CenterX:F0},{b.CenterZ:F0}) r={b.RadiusMeters:F0}m civs={b.CivCount}/{SpiralMarketBubbleEngine.MaxCivsPerBubble} stations={b.WorkstationCount} sup/dem={b.RefinedSupplyUnits}/{b.RefinedDemandUnits} priceFactor={b.BubblePriceFactor:F2}x");
            }
            if (profs.Length > 0)
            {
                sb.Append("\n  Professions (sample):");
                int limit = Math.Min(10, profs.Length);
                for (int i = 0; i < limit; i++)
                {
                    ref readonly var p = ref profs[i];
                    sb.Append($" [B{p.BubbleId}:{p.Profession}->{p.OutputKind} {p.FulfilledUnits}/{p.DemandUnits} @{p.UnitPriceCopper}cp]");
                }
            }
            _commandChat?.AddLogMessage(sb.ToString());
        }
    }

    private void HandleRumorCommand()
    {
        var heroPos = _cameraController?.HeroPosition ?? _shelterCenterPos;
        lock (_phase4Lock)
        {
            int bubbleId = _spiralMarketBubbleEngine.FindNearestBubbleId(heroPos.X, heroPos.Z);
            ulong tick = _phase4SnapshotBuffer?.Current.Data.MicroTickIndex ?? (ulong)_currentSimMicroTick;
            if (_legendaryMasterRumorEngine.TryGetLocationGroundedRumor(bubbleId, heroPos.X, heroPos.Z, tick, out var rumor))
            {
                string line = LegendaryMasterRumorEngine.FormatRumorLine(in rumor);
                _commandChat?.AddLogMessage($"[color=#ce93d8]🗣 Town Rumor:[/color] {line}");
                _lastMiningFeedback = $"[RUMOR] {line}";
            }
            else
            {
                _commandChat?.AddLogMessage("[color=#ffcc80]🗣 Town Rumor:[/color] No regional masters are seeded yet.");
            }
        }
    }

    private void HandleMastersCommand()
    {
        var heroPos = _cameraController?.HeroPosition ?? _shelterCenterPos;
        lock (_phase4Lock)
        {
            var masters = _legendaryMasterRumorEngine.Masters;
            var sb = new StringBuilder($"[color=#ffd700]✨ Legendary Masters ({masters.Length}):[/color]");
            for (int i = 0; i < masters.Length; i++)
            {
                ref readonly var m = ref masters[i];
                float dist = new Vector3(m.WorldX - heroPos.X, m.WorldY - heroPos.Y, m.WorldZ - heroPos.Z).Length();
                sb.Append($"\n  #{m.MasterId} {m.Profession} (Bubble #{m.BubbleId}) @({m.WorldX:F0},{m.WorldY:F0},{m.WorldZ:F0}) dist={dist:F0}m Recipe=#{m.UnlockRecipeId} Discovered={m.Discovered} Learned={m.Learned}");
            }
            _commandChat?.AddLogMessage(sb.ToString());
        }
    }

    private void HandleMasterCommand(string[] parts)
    {
        if (parts.Length >= 3 && parts[1].Equals("learn", StringComparison.OrdinalIgnoreCase) && int.TryParse(parts[2], out int masterId))
        {
            var heroPos = _cameraController?.HeroPosition ?? _shelterCenterPos;
            lock (_phase4Lock)
            {
                if (_legendaryMasterRumorEngine.TryLearnFromMaster(
                    masterId,
                    heroPos.X,
                    heroPos.Y,
                    heroPos.Z,
                    maxInteractDistMeters: 12.0f,
                    ref _heroUnlockedMasterRecipes,
                    out byte unlockedRecipeId))
                {
                    _commandChat?.AddLogMessage($"[color=#ffd700]📜 Master Teaching Learned![/color] Master #{masterId} imparted recipe #{unlockedRecipeId}. UnlockMask=0x{_heroUnlockedMasterRecipes:X}");
                    _lastMiningFeedback = $"[MASTER] Unlocked refined recipe #{unlockedRecipeId} from Master #{masterId}!";
                }
                else if (_legendaryMasterRumorEngine.TryGetMaster(masterId, out var m))
                {
                    float dist = new Vector3(m.WorldX - heroPos.X, m.WorldY - heroPos.Y, m.WorldZ - heroPos.Z).Length();
                    _commandChat?.AddLogMessage($"[color=#ffcc80]⚠ Too far from Master #{masterId}[/color] ({m.Profession}, {dist:F1}m away; approach within 12m of ({m.WorldX:F0},{m.WorldY:F0},{m.WorldZ:F0})).");
                }
                else
                {
                    _commandChat?.AddLogMessage($"[color=#ff5252]⚠ Master #{masterId} not found.[/color] Type /masters to list.");
                }
            }
            return;
        }
        HandleMastersCommand();
    }

    /// <summary>In-world interaction hook for Phase 4 minimal workstations (Furnace / GrinderWorkbench).</summary>
    private bool TryInteractPhase4Workstation(int vx, int vy, int vz)
    {
        lock (_phase4Lock)
        {
            var slots = _refinedWorkstationEngine.Slots;
            for (int i = 0; i < slots.Length; i++)
            {
                ref readonly var s = ref slots[i];
                if (Math.Abs(s.VoxelX - vx) > 1 || Math.Abs(s.VoxelY - vy) > 1 || Math.Abs(s.VoxelZ - vz) > 1)
                    continue;

                if (s.State == MinimalWorkstationState.ReadyToRetrieve &&
                    _refinedWorkstationEngine.TryRetrieveRefinedOutput(s.StationId, out var kind, out int units, out var dims))
                {
                    int bubbleId = _spiralMarketBubbleEngine.FindNearestBubbleId(vx, vz);
                    _spiralMarketBubbleEngine.RecordRefinedProduction(bubbleId, kind, units);
                    _cameraController?.TriggerHeroActionSwing();
                    _heroArm?.TriggerSwing(0.20f);
                    _placementAudioPlayer?.Play();
                    _lastMiningFeedback = $"[REFINED] Collected {units}x {kind} ({dims.WidthMm}x{dims.HeightMm}x{dims.ThicknessMm}mm)";
                    _commandChat?.AddLogMessage($"[color=#ffd700]📦 Refined Output Collected:[/color] {units}x [b]{kind}[/b] ({dims.WidthMm}x{dims.HeightMm}x{dims.ThicknessMm}mm, wall {dims.WallThicknessMm}mm).");
                    return true;
                }

                if (s.State == MinimalWorkstationState.Processing)
                {
                    _lastMiningFeedback = $"[REFINING] {s.Kind} #{s.StationId} crafting {s.OutputKind} ({s.RemainingTicks} ticks left)";
                    _commandChat?.AddLogMessage($"[color=#80deea]⚙ Station #{s.StationId} ({s.Kind}):[/color] Crafting {s.OutputCount}x {s.OutputKind}, {s.RemainingTicks} ticks remaining.");
                    return true;
                }
            }
        }
        return false;
    }

    /// <summary>Townsfolk dialogue hook answering rumor/master inquiries using AdventureSocialDialogueEngine + LegendaryMasterRumorEngine.</summary>
    private bool TryComposePhase4RumorReply(string sentence, ulong npcEntityId, string npcName)
    {
        if (!IsPhase4RumorQuery(sentence))
            return false;

        var heroPos = _cameraController?.HeroPosition ?? _shelterCenterPos;
        ulong tick = _phase4SnapshotBuffer?.Current.Data.MicroTickIndex ?? (ulong)_currentSimMicroTick;

        TownRumorRecord rumor;
        bool hasRumor;
        DialogueInteractionResult result;

        lock (_phase4Lock)
        {
            int bubbleId = _spiralMarketBubbleEngine.FindNearestBubbleId(heroPos.X, heroPos.Z);
            var ctx = new DialogueEvaluationContext(
                heroId: 1,
                npcId: npcEntityId,
                topic: DialogueTopicKind.InquireRumors,
                heroCharisma: 0.75f,
                npcOpinionOfHero: _colonistOpinionOfHero,
                ideologicalCompatibility: 0.40f,
                romanceAttraction: 0.10f,
                currentTick: (long)tick);

            result = AdventureSocialDialogueEngine.EvaluateDialogueWithRumor(
                in ctx,
                in _colonistProfile,
                _legendaryMasterRumorEngine,
                bubbleId,
                heroPos.X,
                heroPos.Z,
                out rumor,
                out hasRumor);
        }

        string line = hasRumor
            ? LegendaryMasterRumorEngine.FormatRumorLine(in rumor)
            : "I have heard no word of distant masters today.";

        _commandChat?.AddLogMessage($"[color=#ffcc80]💬 {ChatMarkup.EscapeBbcode(npcName)} ({result.ResponseTone}):[/color] \"{ChatMarkup.EscapeBbcode(line)}\"");
        _pendingSpeechBubbles.Enqueue(new SpeechBubbleEvent(npcEntityId, $"💬 \"{line}\"", result.ResponseTone.ToString(), ColonistAnswerBubbleSeconds));
        _lastMiningFeedback = $"[RUMOR] {line}";
        return true;
    }

    private static bool IsPhase4RumorQuery(string sentence)
    {
        if (string.IsNullOrWhiteSpace(sentence)) return false;
        return ContainsWord(sentence, "rumor") ||
               ContainsWord(sentence, "rumors") ||
               ContainsWord(sentence, "rumour") ||
               ContainsWord(sentence, "rumours") ||
               ContainsWord(sentence, "master") ||
               ContainsWord(sentence, "masters") ||
               ContainsWord(sentence, "legendary") ||
               ContainsWord(sentence, "recipe") ||
               ContainsWord(sentence, "recipes");
    }

    private static bool TryParseMaterialId(string token, out MaterialId material)
    {
        if (Enum.TryParse(token, ignoreCase: true, out material) && material != MaterialId.None)
            return true;
        return MaterialRegistry.TryGetIdByName(token, out material) && material != MaterialId.None;
    }
}
