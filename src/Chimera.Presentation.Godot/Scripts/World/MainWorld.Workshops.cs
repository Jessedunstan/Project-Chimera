using System;
using Godot;
using Chimera.Core.Macro.Brewing;
using Chimera.Core.Macro.Crafting;
using Chimera.Core.Macro.Economy;
using Chimera.Core.Macro.History;
using Chimera.Core.Macro.Items;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Micro.Mental;
using Chimera.Core.Voxels;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Brewing, procedural workshop discovery, creation myths, and artifact workshops.
/// </summary>
public partial class MainWorld
{
    private WorldCreationMyth _worldCreationMyth;
    private bool _mythAndWorkshopsInitialized;
    private readonly ProceduralWorkshopReaction[] _proceduralReactions =
        new ProceduralWorkshopReaction[ProceduralWorkshopDiscoveryEngine.DefaultReactionCount];

    private bool _proceduralWorkshopsPlaced;
    private Vector3I _runeforgeAnchor;
    private Vector3I _artisanBenchAnchor;
    private Vector3I _relicAltarAnchor;
    private readonly System.Collections.Concurrent.ConcurrentQueue<DfArtifactRecord> _pendingArtifactDisplays = new();
    private Node3D? _forgedArtifactDisplayNode;

    private void EnsureWorldMythAndWorkshopsInitialized()
    {
        if (_mythAndWorkshopsInitialized) return;
        ulong seed = _config.Seed != 0 ? _config.Seed : 0x3249654F4F44954UL;
        _worldCreationMyth = ProceduralCreationMythEngine.Generate(seed);
        ProceduralWorkshopDiscoveryEngine.GenerateKnowledgeWeb(in _worldCreationMyth, _proceduralReactions);
        _mythAndWorkshopsInitialized = true;
    }

    /// <summary>
    /// Places physical 3D multi-material VoxelWorld stations for Runeforge, ArtisanBench, and RelicAltar
    /// near the starting shrine so Hero/NPCs have real collision and raycast interaction (Law III/IV/IX).
    /// </summary>
    private void SetupProceduralWorkshops()
    {
        EnsureWorldMythAndWorkshopsInitialized();
        if (_voxelWorld == null || _stratigraphy == null || _proceduralWorkshopsPlaced) return;

        int baseX = Mathf.FloorToInt(_shrinePos.X);
        int baseZ = Mathf.FloorToInt(_shrinePos.Z);

        // 1. Runeforge Station (offset +4, +2 from shrine)
        _runeforgeAnchor = PlaceWorkshopCluster(baseX + 4, baseZ + 2, MaterialId.RockBasalt, MaterialId.MetalAdamantine, MaterialId.GemSapphire);
        // 2. ArtisanBench Station (offset +4, -2 from shrine)
        _artisanBenchAnchor = PlaceWorkshopCluster(baseX + 4, baseZ - 2, MaterialId.WoodOak, MaterialId.MetalSteel, MaterialId.GemDiamond);
        // 3. RelicAltar Station (offset -4, +2 from shrine)
        _relicAltarAnchor = PlaceWorkshopCluster(baseX - 4, baseZ + 2, MaterialId.RockObsidian, _worldCreationMyth.SacredMaterial, MaterialId.GemSapphire);

        _proceduralWorkshopsPlaced = true;
        _needsRemesh = true;
        GD.Print($"[MainWorld] Procedural Workshops placed: Runeforge={_runeforgeAnchor}, ArtisanBench={_artisanBenchAnchor}, RelicAltar={_relicAltarAnchor}");
    }

    private Vector3I PlaceWorkshopCluster(int cx, int cz, MaterialId baseMat, MaterialId coreMat, MaterialId accentMat)
    {
        int surfY = _stratigraphy!.GetSurfaceElevation(cx, cz) + 1;
        for (int dx = -1; dx <= 1; dx++)
        {
            PlaceWorkshopVoxel(cx + dx, surfY, cz, baseMat);
        }
        PlaceWorkshopVoxel(cx, surfY + 1, cz, coreMat);
        PlaceWorkshopVoxel(cx + 1, surfY + 1, cz, accentMat);
        return new Vector3I(cx, surfY, cz);
    }

    private void PlaceWorkshopVoxel(int x, int y, int z, MaterialId mat)
    {
        if (_voxelWorld != null && _voxelWorld.GetVoxel(x, y, z).IsAir)
        {
            _voxelWorld.SetVoxel(x, y, z, Chimera.Core.Voxels.Voxel.CreateArchitectural(mat));
        }
    }

    private bool TryHandleProceduralWorkshopInput(VoxelRaycastHit hit)
    {
        if (!_proceduralWorkshopsPlaced) return false;

        ProceduralWorkshopKind? kind = null;
        if (IsNearWorkshopAnchor(hit, _runeforgeAnchor)) kind = ProceduralWorkshopKind.Runeforge;
        else if (IsNearWorkshopAnchor(hit, _artisanBenchAnchor)) kind = ProceduralWorkshopKind.ArtisanBench;
        else if (IsNearWorkshopAnchor(hit, _relicAltarAnchor)) kind = ProceduralWorkshopKind.RelicAltar;

        if (!kind.HasValue) return false;

        EnsureWorldMythAndWorkshopsInitialized();
        float resonanceBonus = ComputeStationVoxelResonance(kind.Value switch
        {
            ProceduralWorkshopKind.Runeforge => _runeforgeAnchor,
            ProceduralWorkshopKind.ArtisanBench => _artisanBenchAnchor,
            _ => _relicAltarAnchor
        });
        int unlocked = ProceduralWorkshopDiscoveryEngine.StepResearch(
            _proceduralReactions, in _worldCreationMyth, researchRatePerSecond: 30.0f * resonanceBonus, dt: 1.0f, filterKind: kind.Value);
        if (unlocked >= 0)
        {
            ref readonly var rx = ref _proceduralReactions[unlocked];
            _lastMiningFeedback = $"[{kind.Value}] Discovered '{rx.Name}' (Voxel Resonance x{resonanceBonus:F2})!";
            _commandChat?.AddLogMessage($"[color=#ffd700]⚒️ [{kind.Value}] Discovered:[/color] [b]{rx.Name}[/b] ({rx.InputPrimary}+{rx.InputCatalyst}->{rx.OutputMaterial}) [Resonance x{resonanceBonus:F2}]");
        }
        else
        {
            _lastMiningFeedback = $"[{kind.Value}] Conducted runic workshop study (Resonance x{resonanceBonus:F2}).";
            _commandChat?.AddLogMessage($"[color=#80deea]⚒️ [{kind.Value}]:[/color] Advanced workshop research (Voxel Resonance x{resonanceBonus:F2}).");
        }
        return true;
    }

    private float ComputeStationVoxelResonance(Vector3I anchor)
    {
        if (_voxelWorld == null) return 1.0f;
        int sacred = 0, thermal = 0, gem = 0;
        for (int dx = -2; dx <= 2; dx++)
        {
            for (int dy = -1; dy <= 2; dy++)
            {
                for (int dz = -2; dz <= 2; dz++)
                {
                    var mat = _voxelWorld.GetVoxel(anchor.X + dx, anchor.Y + dy, anchor.Z + dz).Material;
                    if (mat == _worldCreationMyth.SacredMaterial) sacred++;
                    if (mat is MaterialId.RockObsidian or MaterialId.LiquidMagma) thermal++;
                    if (mat is MaterialId.GemSapphire or MaterialId.GemDiamond) gem++;
                }
            }
        }
        return ProceduralWorkshopDiscoveryEngine.ComputeVoxelResonanceBonus(in _worldCreationMyth, sacred, thermal, gem);
    }

    private static bool IsNearWorkshopAnchor(VoxelRaycastHit hit, Vector3I anchor) =>
        Math.Abs(hit.VoxelX - anchor.X) <= 1 && Math.Abs(hit.VoxelZ - anchor.Z) <= 1 && hit.VoxelY >= anchor.Y - 1 && hit.VoxelY <= anchor.Y + 2;

    private void StepBrewingAndArtifactWorkshops(ulong microTick)
    {
        EnsureWorldMythAndWorkshopsInitialized();
        const float dt = 1.0f / 60.0f;
        _heroSecondsSinceLastDrink += dt;

        // Couple fermentation vats to real Alembic / ambient cavern temperature
        float tempUrist = _alembicStation.TemperatureUrist > 9000f
            ? _alembicStation.TemperatureUrist
            : DfBrewingEngine.OptimalFermentTempUrist;

        for (int i = 0; i < _dfBrewingVats.Length; i++)
        {
            _dfBrewingVats[i].CurrentTemperatureUrist = tempUrist;
            DfBrewingEngine.StepVat(ref _dfBrewingVats[i], dt);
        }

        // Advance procedural workshop knowledge web when Alembic/Runeforge is active
        if (_alembicStation.TemperatureUrist > 9000f)
        {
            int discoveredIdx = ProceduralWorkshopDiscoveryEngine.StepResearch(
                _proceduralReactions, in _worldCreationMyth, researchRatePerSecond: 0.45f, dt: dt);
            if (discoveredIdx >= 0)
            {
                ref readonly var rx = ref _proceduralReactions[discoveredIdx];
                _lastMiningFeedback = $"WORKSHOP DISCOVERY! Unlocked '{rx.Name}' ({rx.InputPrimary} + {rx.InputCatalyst} -> {rx.OutputMaterial})";
            }
        }

        int prevCount = _craftedArtifactCount;
        DfArtifactWorkshopEngine.StepWithMyth(_strangeMoods, _craftedArtifacts, ref _craftedArtifactCount, microTick, in _worldCreationMyth);
        if (_craftedArtifactCount > prevCount)
        {
            ref readonly var art = ref _craftedArtifacts[_craftedArtifactCount - 1];
            var artItem = SimItemOwnershipEngine.CreateInstance(SimItemArchetypeId.CraftedArtifact, quality: SimItemQuality.Artifact);
            _heroBackpack?.TryInsertItem(ref artItem, out _);
            DwarvenTradeDepotStation.DepositItem(ref _tradeDepotState, (ushort)TradeCommodityKind.MasterworkArtifact, 1, art.TotalValue, 3.2f);
            float faithSurge = ProceduralWorkshopDiscoveryEngine.ComputeArtifactFaithSurge(in _worldCreationMyth, in art);
            int faithIdx = (int)_worldCreationMyth.DominantFaith;
            if (faithIdx >= 0 && faithIdx < _faithReservoirs.Length)
            {
                _faithReservoirs[faithIdx].Power += faithSurge;
            }
            _lastMiningFeedback = $"STRANGE MOOD ARTIFACT! Forged '{art.Name}' (Value: {art.TotalValue:F0}☼, Faith +{faithSurge:F1})";
            _commandChat?.AddLogMessage($"[color=#ffd700]⚒️ STRANGE MOOD ARTIFACT FORGED:[/color] [b]{art.Name}[/b] (Value: {art.TotalValue:F0}☼ | {_worldCreationMyth.DominantFaith} Faith +{faithSurge:F1})");
            _pendingArtifactDisplays.Enqueue(art);
        }

        for (int m = 0; m < _strangeMoods.Length; m++)
        {
            ref var mood = ref _strangeMoods[m];
            if (mood.InsanityResult != DfInsanityType.None && _colonistMental != null && !_colonistMental.IsInMentalBreak)
            {
                var tier = mood.InsanityResult == DfInsanityType.Berserk ? StagedBreakTier.Extreme : StagedBreakTier.Major;
                _colonistMental.TriggerMentalBreak(tier, (long)microTick, in _colonistProfile);
                if (_creatureAgents.Length > 4)
                {
                    _pendingSpeechBubbles.Enqueue(new SpeechBubbleEvent(_creatureAgents[4].EntityId, $"😵 \"{mood.InsanityResult}! The artifact demands drove me mad!\"", "Insult", 4.0f));
                }
            }
        }
    }

    private void HandleBrewCommand(string[] parts)
    {
        string sub = parts.Length >= 2 ? parts[1].ToLowerInvariant() : "status";
        if (sub == "draw")
        {
            int drawnTotal = 0;
            for (int i = 0; i < _dfBrewingVats.Length; i++)
            {
                if (_dfBrewingVats[i].IsCompleted)
                {
                    if (!_heroInventoryCommands.HasRoomFor(_dfBrewingVats[i].OutputDrinkUnits))
                    {
                        ShowHeroInventoryBusy(); // the vat keeps its drinks
                        break;
                    }
                    var arch = DfBrewingEngine.MapBeverageToArchetype(_dfBrewingVats[i].BeverageType);
                    for (int u = 0; u < _dfBrewingVats[i].OutputDrinkUnits; u++)
                    {
                        var item = SimItemOwnershipEngine.CreateInstance(arch, quality: SimItemQuality.Standard);
                        _heroInventoryCommands.EnqueueInsert(InventoryTagBrewDraw, in item); // the worker owns the backpack
                    }
                    drawnTotal += _dfBrewingVats[i].OutputDrinkUnits;
                    _dfBrewingVats[i] = DfBrewingEngine.CreateVat((uint)(i + 1), _dfBrewingVats[i].BeverageType, DfBrewingEngine.OptimalFermentTempUrist, inputCrops: 2);
                }
            }
            _commandChat?.AddLogMessage($"[color=#ffd700]🍺 /brew draw:[/color] Bottled {drawnTotal} dwarven drinks into backpack!");
            return;
        }
        if (sub is "wine" or "beer" or "ale" or "rum")
        {
            var bev = sub switch
            {
                "wine" => DfBeverageType.DwarvenWine,
                "beer" => DfBeverageType.DwarvenBeer,
                "rum" => DfBeverageType.DwarvenRum,
                _ => DfBeverageType.DwarvenAle
            };
            int idx = (int)bev % _dfBrewingVats.Length;
            _dfBrewingVats[idx] = DfBrewingEngine.CreateVat((uint)(idx + 1), bev, DfBrewingEngine.OptimalFermentTempUrist, inputCrops: 2);
            _commandChat?.AddLogMessage($"[color=#ffd700]🍺 /brew {sub}:[/color] Started fermenting {bev} in Vat #{idx + 1}.");
            return;
        }

        for (int i = 0; i < _dfBrewingVats.Length; i++)
        {
            ref readonly var v = ref _dfBrewingVats[i];
            _commandChat?.AddLogMessage($"[color=#ffd54f]Vat #{v.VatId}:[/color] {v.BeverageType} | Progress: {v.FermentationProgress * 100f:F0}% | Done: {v.IsCompleted} | Temp: {v.CurrentTemperatureUrist:F0}°U");
        }
        _commandChat?.AddLogMessage("[color=#b0bec5]Usage: /brew <wine|beer|ale|rum|draw>[/color]");
    }

    private void HandleMoodCommand(string[] parts)
    {
        string sub = parts.Length >= 2 ? parts[1].ToLowerInvariant() : "status";
        if (sub == "trigger")
        {
            _strangeMoods[0] = new DfStrangeMoodState(
                crafterEntityId: (uint)(_creatureAgents.Length > 4 ? _creatureAgents[4].EntityId : 201u),
                moodType: DfStrangeMoodType.Fey,
                demandsRequired: DfCraftingDemandFlags.MetalBars | DfCraftingDemandFlags.CutGems,
                startMicroTick: _currentSimMicroTick,
                timeoutTicks: 18000);
            _commandChat?.AddLogMessage("[color=#ce93d8]✨ /mood trigger:[/color] Artisan entered a [b]Fey Strange Mood[/b]! Demands: MetalBars + CutGems.");
            return;
        }
        if (sub == "fulfill")
        {
            _strangeMoods[0].DemandsSatisfied = _strangeMoods[0].DemandsRequired;
            _commandChat?.AddLogMessage("[color=#ffd700]✨ /mood fulfill:[/color] Workshop demands satisfied! Artifact forging imminent.");
            return;
        }

        ref readonly var m = ref _strangeMoods[0];
        _commandChat?.AddLogMessage($"[color=#ce93d8]Strange Mood:[/color] {m.MoodType} | Demands: {m.DemandsSatisfied}/{m.DemandsRequired} | Completed: {m.IsCompleted} | Artifacts Forged: {_craftedArtifactCount}");
        _commandChat?.AddLogMessage("[color=#b0bec5]Usage: /mood <trigger|fulfill|status>[/color]");
    }

    private void HandleMythCommand(string[] parts)
    {
        EnsureWorldMythAndWorkshopsInitialized();
        Span<char> summaryBuf = stackalloc char[160];
        int len = ProceduralCreationMythEngine.FormatOriginSummary(in _worldCreationMyth, summaryBuf);
        string summary = new string(summaryBuf.Slice(0, len));

        _commandChat?.AddLogMessage($"[color=#ffd54f]📜 Creation Myth (Seed {_worldCreationMyth.WorldSeed:X}):[/color] {summary}");
        _commandChat?.AddLogMessage($"[color=#80deea]Spheres:[/color] {_worldCreationMyth.DominantSphere} / {_worldCreationMyth.SecondarySphere} | Sacred: {_worldCreationMyth.SacredMaterial} | Faith: {_worldCreationMyth.DominantFaith}");
        _commandChat?.AddLogMessage($"[color=#a5d6a7]World Modifiers:[/color] Runic x{_worldCreationMyth.RunicResonanceMultiplier:F2} | Artifact x{_worldCreationMyth.ArtifactQualityBias:F2} | Faith x{_worldCreationMyth.FaithPowerMultiplier:F2}");

        for (int i = 0; i < _worldCreationMyth.DeityCount; i++)
        {
            var d = _worldCreationMyth.GetDeity(i);
            _commandChat?.AddLogMessage($"  • [b]{d.Name}[/b] ({d.Epithet}) — {d.PrimarySphere}/{d.SecondarySphere} (Influence: {d.WorldInfluenceWeight:F2})");
        }
    }

    private void HandleResearchCommand(string[] parts)
    {
        EnsureWorldMythAndWorkshopsInitialized();
        string sub = parts.Length >= 2 ? parts[1].ToLowerInvariant() : "status";
        if (sub is "advance" or "study" or "step")
        {
            int unlocked = ProceduralWorkshopDiscoveryEngine.StepResearch(
                _proceduralReactions, in _worldCreationMyth, researchRatePerSecond: 25.0f, dt: 1.0f);
            if (unlocked >= 0)
            {
                ref readonly var rx = ref _proceduralReactions[unlocked];
                _commandChat?.AddLogMessage($"[color=#ffd700]⚗️ /research unlocked:[/color] [b]{rx.Name}[/b] ({rx.WorkshopKind}: {rx.InputPrimary} + {rx.InputCatalyst} -> {rx.OutputMaterial}, Quality x{rx.QualityBonus:F2})");
                return;
            }
            _commandChat?.AddLogMessage("[color=#80deea]⚗️ /research:[/color] Advanced active workshop study.");
        }

        int discovered = ProceduralWorkshopDiscoveryEngine.CountDiscovered(_proceduralReactions);
        _commandChat?.AddLogMessage($"[color=#ce93d8]⚗️ Procedural Workshop Knowledge Web ({discovered}/{_proceduralReactions.Length} discovered):[/color]");
        for (int i = 0; i < _proceduralReactions.Length; i++)
        {
            ref readonly var rx = ref _proceduralReactions[i];
            if (rx.ReactionId == 0) continue;
            string state = rx.IsDiscovered ? "[color=#81c784]DISCOVERED[/color]" : $"[color=#b0bec5]{rx.ResearchProgress:F0}/{rx.ResearchRequired:F0}[/color]";
            _commandChat?.AddLogMessage($"  #{rx.ReactionId} [{rx.WorkshopKind}] [b]{rx.Name}[/b] ({rx.AffinitySphere}) — {state} | {rx.InputPrimary}+{rx.InputCatalyst}->{rx.OutputMaterial}");
        }
        _commandChat?.AddLogMessage("[color=#b0bec5]Usage: /research <status|advance>[/color]");
    }

    /// <summary>
    /// Main-thread consumer: dequeues newly forged Strange Mood artifacts and builds a discrete
    /// micro-voxel 3D sculpture on the RelicAltar pedestal (zero BoxMesh/SphereMesh mockups).
    /// </summary>
    private void FlushPendingArtifactDisplaysOnMainThread()
    {
        while (_pendingArtifactDisplays.TryDequeue(out var art))
        {
            SpawnForgedArtifact3DDisplay(in art);
        }
    }

    private void SpawnForgedArtifact3DDisplay(in DfArtifactRecord art)
    {
        if (!_proceduralWorkshopsPlaced) return;
        if (_forgedArtifactDisplayNode != null && IsInstanceValid(_forgedArtifactDisplayNode))
        {
            _forgedArtifactDisplayNode.QueueFree();
        }

        var root = new Node3D { Name = "ForgedMythicArtifact3D" };
        root.Position = new Vector3(_relicAltarAnchor.X + 0.5f, _relicAltarAnchor.Y + 2.25f, _relicAltarAnchor.Z + 0.5f);

        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        string artName = art.Name.ToString();
        const float v = 0.065f; // 6.5cm micro-voxel cell

        // Sculpt distinct 3D micro-voxel silhouette from procedural artifact form
        if (artName.Contains("Sunblade", StringComparison.OrdinalIgnoreCase) || artName.Contains("Cleaver", StringComparison.OrdinalIgnoreCase))
        {
            for (int y = -3; y <= -1; y++) AddMicroVoxelCell(st, 0, y, 0, v); // Hilt
            for (int x = -2; x <= 2; x++) AddMicroVoxelCell(st, x, 0, 0, v);  // Crossguard
            for (int y = 1; y <= 7; y++) AddMicroVoxelCell(st, 0, y, 0, v);   // Blade spine
        }
        else if (artName.Contains("Crown", StringComparison.OrdinalIgnoreCase))
        {
            for (int x = -2; x <= 2; x++)
            {
                AddMicroVoxelCell(st, x, 0, -2, v);
                AddMicroVoxelCell(st, x, 0, 2, v);
            }
            for (int z = -1; z <= 1; z++)
            {
                AddMicroVoxelCell(st, -2, 0, z, v);
                AddMicroVoxelCell(st, 2, 0, z, v);
            }
            AddMicroVoxelCell(st, -2, 1, -2, v); AddMicroVoxelCell(st, 2, 1, -2, v);
            AddMicroVoxelCell(st, -2, 1, 2, v); AddMicroVoxelCell(st, 2, 1, 2, v);
            AddMicroVoxelCell(st, 0, 2, -2, v); AddMicroVoxelCell(st, 0, 2, 2, v);
        }
        else if (artName.Contains("Aegis", StringComparison.OrdinalIgnoreCase))
        {
            for (int y = -2; y <= 2; y++)
                for (int x = -2; x <= 2; x++)
                    if (Math.Abs(x) + Math.Abs(y) <= 3) AddMicroVoxelCell(st, x, y, 0, v);
            AddMicroVoxelCell(st, 0, 0, 1, v);
        }
        else
        {
            // Scepter / Reliquary / Chalice / Astrolabe
            for (int y = -3; y <= 3; y++) AddMicroVoxelCell(st, 0, y, 0, v);
            for (int x = -1; x <= 1; x++)
                for (int z = -1; z <= 1; z++)
                    AddMicroVoxelCell(st, x, 4, z, v);
            AddMicroVoxelCell(st, 0, 5, 0, v);
        }

        st.GenerateNormals();
        var mesh = st.Commit();

        Color matColor = (MaterialId)art.PrimaryMaterialId switch
        {
            MaterialId.MetalAdamantine => new Color(0.28f, 0.92f, 0.88f),
            MaterialId.GemSapphire => new Color(0.22f, 0.48f, 0.98f),
            MaterialId.RockObsidian => new Color(0.18f, 0.14f, 0.24f),
            MaterialId.MetalElectrum => new Color(0.95f, 0.82f, 0.35f),
            _ => new Color(0.82f, 0.85f, 0.90f)
        };

        var mat = new StandardMaterial3D
        {
            AlbedoColor = matColor,
            Metallic = 0.72f,
            Roughness = 0.24f,
            EmissionEnabled = true,
            Emission = matColor * 0.45f
        };

        var meshInst = new MeshInstance3D { Mesh = mesh, MaterialOverride = mat };
        root.AddChild(meshInst);

        var label = new Label3D
        {
            Text = $"{artName}\n({art.TotalValue:F0}☼)",
            Position = new Vector3(0, 0.72f, 0),
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            FontSize = 26,
            Modulate = new Color(1.0f, 0.92f, 0.45f)
        };
        root.AddChild(label);

        AddChild(root);
        _forgedArtifactDisplayNode = root;
    }

    private static void AddMicroVoxelCell(SurfaceTool st, int gx, int gy, int gz, float s)
    {
        float x0 = gx * s - s * 0.5f, x1 = x0 + s;
        float y0 = gy * s - s * 0.5f, y1 = y0 + s;
        float z0 = gz * s - s * 0.5f, z1 = z0 + s;

        var p000 = new Vector3(x0, y0, z0); var p100 = new Vector3(x1, y0, z0);
        var p110 = new Vector3(x1, y1, z0); var p010 = new Vector3(x0, y1, z0);
        var p001 = new Vector3(x0, y0, z1); var p101 = new Vector3(x1, y0, z1);
        var p111 = new Vector3(x1, y1, z1); var p011 = new Vector3(x0, y1, z1);

        // Godot CW front-facing winding
        AddQuadCw(st, p001, p011, p111, p101); // +Z
        AddQuadCw(st, p100, p110, p010, p000); // -Z
        AddQuadCw(st, p101, p111, p110, p100); // +X
        AddQuadCw(st, p000, p010, p011, p001); // -X
        AddQuadCw(st, p011, p010, p110, p111); // +Y
        AddQuadCw(st, p000, p001, p101, p100); // -Y
    }

    private static void AddQuadCw(SurfaceTool st, Vector3 a, Vector3 b, Vector3 c, Vector3 d)
    {
        st.AddVertex(a); st.AddVertex(b); st.AddVertex(c);
        st.AddVertex(a); st.AddVertex(c); st.AddVertex(d);
    }
}
