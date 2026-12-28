namespace Chimera.Observatory;

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Text;
using System.Text.Json;
using Chimera.Core.Ecology;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Micro.Perception;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using Chimera.Core.Simulation;

public static class Program
{
    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = false
    };

    private static readonly ConcurrentQueue<Action<ChimeraObservatoryEngine>> CommandQueue = new();
    private static readonly object StateLock = new();

    private static double _actualTicksPerSecond;
    private static long _lastBurstGcBytes;
    private static int _pendingSingleSteps;
    private static volatile bool _running = true;

    public static async Task<int> Main(string[] args)
    {
        int port = 7777;
        ulong seed = ChimeraObservatoryEngine.DefaultTestSeed;
        int initialBots = 10;

        for (int i = 0; i < args.Length; i++)
        {
            if (args[i] == "--port" && i + 1 < args.Length && int.TryParse(args[i + 1], out int p)) port = p;
            else if (args[i] == "--bots" && i + 1 < args.Length && int.TryParse(args[i + 1], out int b)) initialBots = b;
            else if (args[i] == "--seed" && i + 1 < args.Length)
            {
                string raw = args[i + 1].Replace("0x", "", StringComparison.OrdinalIgnoreCase);
                if (ulong.TryParse(raw, System.Globalization.NumberStyles.HexNumber, null, out ulong parsed)) seed = parsed;
            }
        }

        Console.ForegroundColor = ConsoleColor.Cyan;
        Console.WriteLine("========================================================================");
        Console.WriteLine(" CHIMERA OBSERVATORY DAEMON — ALWAYS-ON HEADLESS SIM & CONTROL CENTER");
        Console.WriteLine("========================================================================");
        Console.ResetColor();
        Console.WriteLine($"Initializing TEST SEED 0x{seed:X16} with {initialBots} SimBots...");

        var engine = new ChimeraObservatoryEngine(seed, anchorX: 16, anchorZ: 16, initialBots: initialBots);
        string persistentStatePath = GetPersistentStatePath(seed);
        TryImportPersistentState(engine, persistentStatePath);

        string? repoRoot = ResolveRepoRoot();
        string wwwrootDir = ResolveWwwrootDirectory(repoRoot);
        string wwwrootPath = Path.Combine(wwwrootDir, "index.html");
        Console.WriteLine($"[Observatory] RepoRoot: {repoRoot ?? "(not found)"} | wwwroot: {wwwrootDir}");

        var listener = new HttpListener();
        string prefix = $"http://localhost:{port}/";
        listener.Prefixes.Add(prefix);
        listener.Start();

        Console.ForegroundColor = ConsoleColor.Green;
        Console.WriteLine($"[Observatory] Control Center online at {prefix}");
        Console.WriteLine($"[Observatory] Headless Sim Thread active (60 Hz base, up to 1000x tick warp, 0-byte GC).");
        Console.WriteLine("[Observatory] Press Ctrl+C to stop cleanly.");
        Console.ResetColor();

        Console.CancelKeyPress += (_, e) =>
        {
            e.Cancel = true;
            _running = false;
            try { listener.Stop(); } catch { }
        };

        // Dedicated high-precision headless simulation loop
        var simThread = new Thread(() => RunSimulationLoop(engine, persistentStatePath))
        {
            Name = "Chimera.Observatory.SimThread",
            IsBackground = true
        };
        simThread.Start();

        // HTTP server loop
        while (_running)
        {
            HttpListenerContext ctx;
            try
            {
                ctx = await listener.GetContextAsync();
            }
            catch
            {
                break;
            }

            _ = Task.Run(() => HandleRequest(ctx, engine, wwwrootPath, repoRoot));
        }

        _running = false;
        simThread.Join(1500);
        lock (StateLock)
        {
            TryExportPersistentState(engine, persistentStatePath);
        }
        return 0;
    }

    private static void RunSimulationLoop(ChimeraObservatoryEngine engine, string persistentStatePath)
    {
        var sw = Stopwatch.StartNew();
        double lastSec = sw.Elapsed.TotalSeconds;
        double accumulator = 0.0;
        long ticksThisSecond = 0;
        double metricWindowStart = lastSec;
        double lastPersistSaveSec = lastSec;

        while (_running)
        {
            double now = sw.Elapsed.TotalSeconds;
            double dt = Math.Min(0.05, Math.Max(0.0, now - lastSec));
            lastSec = now;

            // Drain control commands atomically under StateLock
            if (!CommandQueue.IsEmpty)
            {
                lock (StateLock)
                {
                    while (CommandQueue.TryDequeue(out var cmd))
                    {
                        cmd(engine);
                    }
                }
            }

            float scale = engine.TimeScale;
            int stepsToRun = 0;

            int manualSteps = Interlocked.Exchange(ref _pendingSingleSteps, 0);
            if (manualSteps > 0)
            {
                stepsToRun = manualSteps;
            }
            else if (scale > 0.0f)
            {
                accumulator += dt * 60.0 * scale;
                // Cap per-slice batch so HTTP telemetry snapshots stay ultra-responsive even at 1000x
                int maxBatch = scale >= 100.0f ? 240 : (scale >= 10.0f ? 32 : 4);
                stepsToRun = Math.Min(maxBatch, (int)accumulator);
                accumulator -= stepsToRun;
                if (accumulator > maxBatch * 2) accumulator = 0.0;
            }

            if (stepsToRun > 0)
            {
                long gcBefore = GC.GetAllocatedBytesForCurrentThread();
                lock (StateLock)
                {
                    engine.StepTicks(stepsToRun);
                }
                _lastBurstGcBytes = GC.GetAllocatedBytesForCurrentThread() - gcBefore;
                ticksThisSecond += stepsToRun;
            }
            else
            {
                Thread.Sleep(4);
            }

            if (now - metricWindowStart >= 0.5)
            {
                _actualTicksPerSecond = ticksThisSecond / (now - metricWindowStart);
                ticksThisSecond = 0;
                metricWindowStart = now;
            }

            if (now - lastPersistSaveSec >= 30.0)
            {
                lock (StateLock)
                {
                    TryExportPersistentState(engine, persistentStatePath);
                }
                lastPersistSaveSec = now;
            }
        }
    }

    private static void HandleRequest(HttpListenerContext ctx, ChimeraObservatoryEngine engine, string indexPath, string? repoRoot)
    {
        var req = ctx.Request;
        var res = ctx.Response;
        res.Headers.Add("Access-Control-Allow-Origin", "*");
        res.Headers.Add("Access-Control-Allow-Methods", "GET, POST, OPTIONS");
        res.Headers.Add("Access-Control-Allow-Headers", "Content-Type");

        try
        {
            if (req.HttpMethod == "OPTIONS")
            {
                res.StatusCode = 204;
                res.Close();
                return;
            }

            string path = req.Url?.AbsolutePath ?? "/";
            if (path.Length > 1) path = path.TrimEnd('/');

            if (path == "/" || path == "/index.html")
            {
                string? htmlPath = ResolveWwwrootFile(indexPath, repoRoot, "index.html");
                if (htmlPath != null)
                {
                    WriteBytes(res, File.ReadAllBytes(htmlPath), "text/html; charset=utf-8", 200);
                }
                else
                {
                    WriteBytes(res, Encoding.UTF8.GetBytes("<h1>Chimera Observatory: index.html not found</h1>"), "text/html; charset=utf-8", 404);
                }
                return;
            }

            if (path == "/lattice" || path == "/lattice.html")
            {
                string? latticeHtmlPath = ResolveWwwrootFile(indexPath, repoRoot, "lattice.html");
                if (latticeHtmlPath != null)
                {
                    WriteBytes(res, File.ReadAllBytes(latticeHtmlPath), "text/html; charset=utf-8", 200);
                }
                else
                {
                    WriteBytes(res, Encoding.UTF8.GetBytes("<h1>Chimera Observatory: lattice.html not found</h1>"), "text/html; charset=utf-8", 404);
                }
                return;
            }

            if (path == "/roadmap" || path == "/roadmap.html")
            {
                string? roadmapHtmlPath = ResolveWwwrootFile(indexPath, repoRoot, "roadmap.html");
                if (roadmapHtmlPath != null)
                {
                    WriteBytes(res, File.ReadAllBytes(roadmapHtmlPath), "text/html; charset=utf-8", 200);
                }
                else
                {
                    WriteBytes(res, Encoding.UTF8.GetBytes("<h1>Chimera Observatory: roadmap.html not found</h1>"), "text/html; charset=utf-8", 404);
                }
                return;
            }

            if (path == "/bestiary" || path == "/bestiary.html")
            {
                string? bestiaryHtmlPath = ResolveWwwrootFile(indexPath, repoRoot, "bestiary.html");
                if (bestiaryHtmlPath != null)
                {
                    WriteBytes(res, File.ReadAllBytes(bestiaryHtmlPath), "text/html; charset=utf-8", 200);
                }
                else
                {
                    WriteBytes(res, Encoding.UTF8.GetBytes("<h1>Chimera Observatory: bestiary.html not found</h1>"), "text/html; charset=utf-8", 404);
                }
                return;
            }

            if (path == "/api/bestiary")
            {
                WriteJson(res, BuildBestiaryAnd3DAssetsPayload());
                return;
            }

            if (path == "/api/roadmap")
            {
                string? boardPath = ResolveArchitectureFile(repoRoot, "BRANCH_ROADMAP_BOARD.json");
                if (boardPath != null)
                    WriteBytes(res, File.ReadAllBytes(boardPath), "application/json; charset=utf-8", 200);
                else
                    WriteBytes(res, Encoding.UTF8.GetBytes("{\"error\":\"BRANCH_ROADMAP_BOARD.json not found\"}"), "application/json; charset=utf-8", 404);
                return;
            }

            if (path == "/api/lattice")
            {
                string? latticeJsonPath = ResolveArchitectureFile(repoRoot, "causal_lattice.json");
                if (latticeJsonPath != null)
                    WriteBytes(res, File.ReadAllBytes(latticeJsonPath), "application/json; charset=utf-8", 200);
                else
                    WriteBytes(res, Encoding.UTF8.GetBytes("{\"error\":\"causal_lattice.json not found\"}"), "application/json; charset=utf-8", 404);
                return;
            }

            if (path == "/api/lattice/live")
            {
                int slot = 0;
                string? botParam = req.QueryString["bot"];
                if (!string.IsNullOrEmpty(botParam) && int.TryParse(botParam, out int parsedSlot))
                    slot = parsedSlot;

                object payload;
                lock (StateLock)
                {
                    bool ok = engine.TryGetBotBrainSnapshot(slot, out var b, out var g);
                    engine.TryGetBotVitalsSnapshot(slot, out var vitals);
                    Span<float> act = stackalloc float[ChimeraObservatoryEngine.NeuronTrackCount];
                    Span<float> ages = stackalloc float[ChimeraObservatoryEngine.NeuronTrackCount];
                    engine.CopyBotNeuronHeatmap(slot, act, ages);

                    var neuronDict = new Dictionary<string, object>(ChimeraObservatoryEngine.NeuronTrackCount);
                    for (int n = 0; n < ChimeraObservatoryEngine.NeuronTrackCount; n++)
                    {
                        neuronDict[ChimeraObservatoryEngine.TrackedNeuronIds[n]] = new
                        {
                            val = act[n],
                            ageSec = ages[n]
                        };
                    }

                    var cfSpan = engine.GetCounterfactualFailures();
                    var cfList = new List<object>(cfSpan.Length);
                    for (int c = 0; c < cfSpan.Length; c++)
                    {
                        cfList.Add(new
                        {
                            botId = cfSpan[c].BotId,
                            deathTick = cfSpan[c].DeathTick,
                            cause = cfSpan[c].Cause,
                            failedWant = cfSpan[c].FailedDominantWant,
                            lesson = cfSpan[c].CounterfactualLesson
                        });
                    }

                    var conceptBuf = new ConceptLiveStatus[64];
                    int conceptCount = engine.CopyLiveConceptStatuses(slot, conceptBuf);
                    var conceptsList = new List<object>(Math.Max(0, conceptCount));
                    for (int c = 0; c < conceptCount && c < conceptBuf.Length; c++)
                    {
                        var cs = conceptBuf[c];
                        conceptsList.Add(new
                        {
                            kind = cs.Kind.ToString(),
                            confidence = MathF.Round(cs.Confidence01, 4),
                            lockedDataPoints = cs.LockedDataPoints,
                            totalDataPoints = cs.TotalDataPoints,
                            isLocked = cs.IsLocked,
                            isInferred = cs.IsInferred
                        });
                    }

                    payload = new
                    {
                        tick = engine.CurrentTick,
                        botCount = engine.ActiveBotCount,
                        slot,
                        valid = ok,
                        dominantWant = b.DominantWant.ToString(),
                        vitals = new
                        {
                            health = vitals.Health,
                            alive = vitals.Alive,
                            heat01 = vitals.Heat01,
                            pressure01 = vitals.Pressure01,
                            sleepingInBed = vitals.SleepingInBed,
                            night01 = vitals.NightFactor01,
                            playerOpinion = vitals.PlayerOpinion,
                            peerOpinion = vitals.AveragePeerOpinion
                        },
                        neurons = neuronDict,
                        counterfactuals = cfList,
                        concepts = conceptsList,
                        refinerSummary = new
                        {
                            lockedScripts = engine.TotalLockedConceptScripts,
                            totalScripts = engine.TotalConceptScripts
                        },
                        memorySummary = new
                        {
                            persistentMemories = engine.PersistentMemoryCount,
                            distilledPolicies = engine.DistilledPolicyCount
                        },
                        genes = new
                        {
                            metabolicRate = g.MetabolicRate,
                            painSensitivity = g.PainSensitivity,
                            dopamineSensitivity = g.DopamineSensitivity,
                            empathy = g.Empathy,
                            neuroticism = g.Neuroticism,
                            curiosity = g.Curiosity,
                            conformity = g.ConformityWeight
                        },
                        values = new Dictionary<string, float>
                        {
                            ["brain_hunger"] = b.Hunger01,
                            ["brain_want_eat"] = b.WantEat01,
                            ["brain_fatigue"] = b.Fatigue01,
                            ["brain_want_sleep"] = b.WantSleep01,
                            ["brain_fear"] = b.Fear01,
                            ["brain_want_safety"] = b.WantSafety01,
                            ["brain_empathy"] = b.EmpathyDistress01,
                            ["brain_want_bond_help"] = b.WantBondHelp01,
                            ["brain_curiosity"] = b.CuriosityDrive01,
                            ["brain_want_explore"] = b.WantExplore01,
                            ["brain_beauty_comfort"] = b.Discomfort01,
                            ["brain_want_comfort"] = b.WantComfort01,
                            ["brain_pain"] = b.Pain01,
                            ["brain_want_heal"] = b.WantHeal01,
                            ["brain_want_ritual"] = b.WantRitual01,
                            ["brain_dopamine_reward"] = b.DopamineLevel01,
                            ["brain_mood"] = b.Mood01,
                            ["brain_triadic_senate"] = b.InnerSenate.CognitiveStability
                        }
                    };
                }
                WriteJson(res, payload);
                return;
            }

            if (path == "/api/terrain")
            {
                object payload;
                lock (StateLock)
                {
                    payload = new
                    {
                        seed = $"0x{engine.Seed:X16}",
                        anchorX = engine.AnchorX,
                        anchorZ = engine.AnchorZ,
                        mapSize = ChimeraObservatoryEngine.MapSize,
                        barnX = engine.BarnOrigin.X,
                        barnZ = engine.BarnOrigin.Z,
                        deckX = engine.PlankDeckOrigin.X,
                        deckZ = engine.PlankDeckOrigin.Z,
                        elevations = engine.GetSurfaceElevations().ToArray(),
                        materials = engine.GetSurfaceMaterials().ToArray()
                    };
                }
                WriteJson(res, payload);
                return;
            }

            if (path == "/api/state")
            {
                object payload;
                lock (StateLock)
                {
                    var botBuf = new ObservatoryBotSnapshot[engine.ActiveBotCount];
                    int n = engine.CopyBotSnapshots(botBuf);
                    var botsOut = new object[n];
                    for (int i = 0; i < n; i++)
                    {
                        var b = botBuf[i];
                        botsOut[i] = new
                        {
                            id = b.BotId,
                            archetype = ChimeraObservatoryEngine.GetArchetypeName(b.ArchetypeId),
                            archetypeId = b.ArchetypeId,
                            x = MathF.Round(b.Position.X, 2),
                            y = MathF.Round(b.Position.Y, 2),
                            z = MathF.Round(b.Position.Z, 2),
                            vx = MathF.Round(b.Velocity.X, 2),
                            vz = MathF.Round(b.Velocity.Z, 2),
                            dist = MathF.Round(b.TotalDistanceMeters, 1),
                            waypoints = b.WaypointsReached,
                            jumps = b.JumpCount,
                            stuck = b.StuckEvents,
                            seams = b.SeamViolations,
                            normals = b.NormalsSampled,
                            grounded = b.IsGrounded,
                            inFluid = b.InFluid
                        };
                    }

                    var heatSpan = engine.GetHeatmapGrid();
                    var activeHeat = new List<object>();
                    for (int i = 0; i < heatSpan.Length; i++)
                    {
                        if (heatSpan[i].TotalHeat > 0)
                        {
                            activeHeat.Add(new
                            {
                                x = heatSpan[i].CellX,
                                z = heatSpan[i].CellZ,
                                stuck = heatSpan[i].StuckCount,
                                hazard = heatSpan[i].HazardCount,
                                seam = heatSpan[i].SeamCount,
                                destruction = heatSpan[i].DestructionCount,
                                heat = heatSpan[i].TotalHeat
                            });
                        }
                    }

                    var evList = new List<ObservatoryEvent>();
                    engine.CopyRecentEvents(evList);
                    evList.Reverse(); // Newest first

                    payload = new
                    {
                        tick = engine.CurrentTick,
                        simSeconds = Math.Round(engine.CurrentTick / 60.0, 1),
                        timeScale = engine.TimeScale,
                        actualTps = Math.Round(_actualTicksPerSecond, 0),
                        gcBytesLastBurst = _lastBurstGcBytes,
                        weatherMoisture = Math.Round(engine.AmbientWeatherMoisture01, 2),
                        anomalies = engine.TotalAnomaliesLogged,
                        craters = engine.TotalCratersCarved,
                        floods = engine.TotalFloodsInjected,
                        tornado = new
                        {
                            active = engine.Detonate.IsTornadoActive,
                            x = MathF.Round(engine.Detonate.TornadoPosition.X, 2),
                            z = MathF.Round(engine.Detonate.TornadoPosition.Z, 2),
                            radius = engine.Detonate.TornadoCoreRadiusM
                        },
                        detonate = new
                        {
                            bodies = engine.Detonate.BodyCount,
                            brokenJoints = engine.Detonate.BrokenJointCount,
                            intactPlanksLifted = engine.Detonate.IntactPlanksDetachedCount,
                            flexSplits = engine.Detonate.CenterFlexSplitCount,
                            worldWoodDetached = engine.Detonate.WorldWoodBlocksDetachedCount,
                            voxelsCarved = engine.Detonate.TotalMicroVoxelsCarved
                        },
                        bots = botsOut,
                        heatmap = activeHeat,
                        events = evList.Count > 24 ? evList.GetRange(0, 24) : evList
                    };
                }
                WriteJson(res, payload);
                return;
            }

            if (path == "/api/control" && req.HttpMethod == "POST")
            {
                using var reader = new StreamReader(req.InputStream, Encoding.UTF8);
                string body = reader.ReadToEnd();
                using var doc = JsonDocument.Parse(string.IsNullOrWhiteSpace(body) ? "{}" : body);
                var root = doc.RootElement;
                string action = root.TryGetProperty("action", out var a) ? (a.GetString() ?? "") : "";
                float defaultAnchorX, defaultAnchorZ;
                ulong currentSeed;
                lock (StateLock)
                {
                    defaultAnchorX = engine.AnchorX;
                    defaultAnchorZ = engine.AnchorZ;
                    currentSeed = engine.Seed;
                }
                float wx = root.TryGetProperty("x", out var px) ? px.GetSingle() : defaultAnchorX;
                float wz = root.TryGetProperty("z", out var pz) ? pz.GetSingle() : defaultAnchorZ;

                switch (action)
                {
                    case "timescale":
                        float ts = root.TryGetProperty("value", out var tv) ? tv.GetSingle() : 1.0f;
                        CommandQueue.Enqueue(e => e.TimeScale = Math.Clamp(ts, 0.0f, 1000.0f));
                        break;
                    case "step":
                        int nSteps = root.TryGetProperty("count", out var cv) ? Math.Clamp(cv.GetInt32(), 1, 600) : 1;
                        CommandQueue.Enqueue(e => e.TimeScale = 0.0f);
                        Interlocked.Add(ref _pendingSingleSteps, nSteps);
                        break;
                    case "moisture":
                        float m = root.TryGetProperty("value", out var mv) ? mv.GetSingle() : 0.25f;
                        CommandQueue.Enqueue(e => e.AmbientWeatherMoisture01 = Math.Clamp(m, 0.0f, 1.0f));
                        break;
                    case "spawn_bot":
                        int arch = root.TryGetProperty("archetypeId", out var av) ? av.GetInt32() : 0;
                        CommandQueue.Enqueue(e => e.SpawnBot(wx, wz, arch));
                        break;
                    case "tornado":
                        CommandQueue.Enqueue(e => e.TriggerTornado(wx, wz));
                        break;
                    case "blast":
                        CommandQueue.Enqueue(e => e.TriggerBlast(wx, wz));
                        break;
                    case "crater":
                        CommandQueue.Enqueue(e => e.ExcavateCrater((int)MathF.Round(wx), (int)MathF.Round(wz), 4));
                        break;
                    case "flood":
                        CommandQueue.Enqueue(e => e.InjectFlood((int)MathF.Round(wx), (int)MathF.Round(wz), 4));
                        break;
                    case "reset":
                        CommandQueue.Enqueue(e => e.ResetWorld(e.Seed, e.AnchorX, e.AnchorZ, initialBots: 10));
                        break;
                    case "launch_godot":
                        int followBot = root.TryGetProperty("bot", out var bv) ? bv.GetInt32() : -1;
                        TryLaunchGodotSpectate(currentSeed, followBot);
                        break;
                }

                WriteJson(res, new { ok = true, action });
                return;
            }

            res.StatusCode = 404;
            res.Close();
        }
        catch (Exception ex)
        {
            res.StatusCode = 500;
            WriteJson(res, new { ok = false, error = ex.Message });
        }
    }

    private static object BuildBestiaryAnd3DAssetsPayload()
    {
        var organic = new List<object>();
        foreach (CreatureSpeciesId id in Enum.GetValues<CreatureSpeciesId>())
        {
            if (id == CreatureSpeciesId.None) continue;
            var p = CreatureEmbodimentProfile.Resolve(id);
            organic.Add(new
            {
                id = id.ToString(),
                name = id.ToString(),
                kind = "organic",
                category = p.Category.ToString(),
                locomotion = p.Locomotion.ToString(),
                pathfinding = p.Pathfinding.ToString(),
                massKg = Math.Round(p.BaseMassKg, 1),
                statureM = Math.Round(p.AdultStatureMeters, 2),
                moveSpeedMs = Math.Round(p.MoveSpeedMs, 1),
                joints = p.SkeletalJointCount,
                armor = p.NaturalArmorDensity,
                thermalComfortK = p.ThermalComfortK,
                activeRagdoll = p.UsesActiveRagdoll,
                canBreakTrees = p.CanBreakTreesByWalking,
                treeAffordance = HabitatAffordanceEngine.EvaluateAffordance(p.HabitatKind, WorldFeatureKind.Tree, p.BaseMassKg).ToString(),
                bedAffordance = HabitatAffordanceEngine.EvaluateAffordance(p.HabitatKind, WorldFeatureKind.Bed, p.BaseMassKg).ToString(),
                waterAffordance = HabitatAffordanceEngine.EvaluateAffordance(p.HabitatKind, WorldFeatureKind.WaterBasin, p.BaseMassKg).ToString(),
                brain = new
                {
                    metabolicRate = Math.Round(p.DefaultBrainTraits.MetabolicRate, 2),
                    painSens = Math.Round(p.DefaultBrainTraits.PainSensitivity, 2),
                    empathy = Math.Round(p.DefaultBrainTraits.Empathy, 2),
                    curiosity = Math.Round(p.DefaultBrainTraits.Curiosity, 2)
                }
            });
        }

        (string Id, string Name, float MassKg, float HeightM, string Role)[] plants =
        {
            ("oak_tree", "Oak Tree (WoodOak)", 1800f, 7.5f, "Timber for Dwarf Houses; Canopy Shelter/Food for Birds & Lizards; Toppled by Giant Crabs"),
            ("pine_tree", "Pine Tree (WoodPine)", 1400f, 9.0f, "Timber & Resin; High-Altitude Canopy Cover; Toppled by Megafauna"),
            ("redwood_tree", "Redwood / Yggdrasil (WoodRedwood)", 8500f, 24.0f, "Massive Timber & Multi-Species Habitat"),
            ("tower_cap", "Subterranean Tower Cap (WoodTowerCap)", 950f, 6.0f, "Underground Timber & Cavern Fauna Shelter"),
            ("plump_helmet", "Plump Helmet (FloraPlumpHelmet)", 2.5f, 0.45f, "Edible Fungal Crop & Dwarven Brewing"),
            ("cave_wheat", "Cave Wheat (FloraCaveWheat)", 1.2f, 0.65f, "Subterranean Grain Crop for Flour & Beer"),
            ("biolum_fungus", "Bioluminescent Fungus", 1.8f, 0.50f, "Cavern Light Source & Grazer Forage")
        };
        foreach (var pl in plants)
        {
            organic.Add(new
            {
                id = pl.Id,
                name = pl.Name,
                kind = "organic",
                category = "Plant",
                locomotion = CreatureLocomotionKind.StaticRootedFlora.ToString(),
                pathfinding = CreaturePathfindingKind.NoneRooted.ToString(),
                massKg = pl.MassKg,
                statureM = pl.HeightM,
                moveSpeedMs = 0.0,
                joints = 0,
                armor = 12,
                thermalComfortK = 293,
                activeRagdoll = false,
                canBreakTrees = false,
                treeAffordance = pl.Role,
                bedAffordance = "None",
                waterAffordance = "SoilMoistureUptake",
                brain = new { metabolicRate = 0.2, painSens = 0.0, empathy = 0.0, curiosity = 0.0 }
            });
        }

        var modeled = new List<object>();
        const string forgeRoot = @"C:\Users\para-\Documents\antigravity\ChimeraForge\workspace\assets";
        if (Directory.Exists(forgeRoot))
        {
            foreach (string dir in Directory.GetDirectories(forgeRoot))
            {
                string folder = Path.GetFileName(dir);
                string[] glbs = Directory.GetFiles(dir, "*.glb", SearchOption.AllDirectories);
                if (glbs.Length == 0) continue;

                string cat = Classify3DAssetCategory(folder);
                bool hasGodot = Directory.Exists(Path.Combine(dir, "export", "godot")) && Directory.GetFiles(Path.Combine(dir, "export", "godot"), "*.glb").Length > 0;
                bool hasRigged = Directory.Exists(Path.Combine(dir, "export", "rigged")) && Directory.GetFiles(Path.Combine(dir, "export", "rigged"), "*.glb").Length > 0;
                string primaryGlb = glbs[0];

                modeled.Add(new
                {
                    id = folder,
                    name = folder.Replace('_', ' '),
                    kind = "modeled_3d",
                    category = cat,
                    glbCount = glbs.Length,
                    hasGodotExport = hasGodot,
                    hasRiggedExport = hasRigged,
                    primaryGlbPath = primaryGlb,
                    affordance = Infer3DAssetAffordance(folder)
                });
            }
        }

        return new { organicLife = organic, modeledAssets = modeled };
    }

    private static string Classify3DAssetCategory(string name)
    {
        string l = name.ToLowerInvariant();
        if (l.StartsWith("cre_") || l.Contains("wyvern")) return "3D Creatures & Rigs";
        if (l.Contains("blade") || l.Contains("sword") || l.Contains("axe") || l.Contains("hammer") || l.Contains("dagger")
            || l.Contains("pickaxe") || l.Contains("shovel") || l.Contains("spear") || l.Contains("crossbow") || l.Contains("shield")
            || l.Contains("buckler") || l.Contains("mace") || l.Contains("pike") || l.Contains("halberd") || l.Contains("scalpel"))
            return "3D Weapons & Tools";
        if (l.Contains("bed") || l.Contains("chair") || l.Contains("table") || l.Contains("anvil") || l.Contains("desk")
            || l.Contains("barrel") || l.Contains("cabinet") || l.Contains("chest") || l.Contains("crucible") || l.Contains("cauldron")
            || l.Contains("loom") || l.Contains("sawmill") || l.Contains("quern") || l.Contains("throne") || l.Contains("bench"))
            return "3D Furniture & Stations";
        return "3D Architecture & Props";
    }

    private static string Infer3DAssetAffordance(string name)
    {
        string l = name.ToLowerInvariant();
        if (l.Contains("bed")) return "SleepAndRecover (Dwarf Bed)";
        if (l.Contains("table") || l.Contains("chair")) return "EatAtTable / Comfort";
        if (l.Contains("brazier") || l.Contains("crucible") || l.Contains("forge")) return "WarmthAndMorale / Smelting";
        if (l.Contains("anvil") || l.Contains("sawmill") || l.Contains("loom")) return "CraftGoods (Workshop Station)";
        if (l.Contains("tree")) return "HarvestTimberForHouse / CanopyHideAndForage";
        if (l.StartsWith("cre_") || l.Contains("wyvern")) return "Embodied Creature Rig (.glb)";
        return "World Prop / Structural Architecture";
    }

    private static void TryLaunchGodotSpectate(ulong seed, int followBotSlot = -1)
    {
        const string godotExe = @"C:\Users\para-\chimera_tools\godot\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64.exe";
        const string projDir = @"C:\Users\para-\Documents\antigravity\Project Chimera\src\Chimera.Presentation.Godot";
        string seedArg = seed == ChimeraObservatoryEngine.DefaultTestSeed ? "3249654f4f44954" : seed.ToString("x");
        string followArg = followBotSlot >= 0 ? $" --follow-bot {followBotSlot}" : "";
        if (File.Exists(godotExe) && Directory.Exists(projDir))
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = godotExe,
                Arguments = $"--path \"{projDir}\" -- --seed {seedArg}{followArg}",
                UseShellExecute = true
            });
        }
    }

    private static string GetPersistentStatePath(ulong seed)
    {
        string dir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "ChimeraObservatory");
        return Path.Combine(dir, $"observatory_state_0x{seed:X16}.dat");
    }

    private static void TryImportPersistentState(ChimeraObservatoryEngine engine, string statePath)
    {
        try
        {
            if (!File.Exists(statePath)) return;
            MethodInfo? importMethod = typeof(ChimeraObservatoryEngine).GetMethod(
                "ImportPersistentState",
                BindingFlags.Public | BindingFlags.Instance);
            if (importMethod == null) return;

            var parameters = importMethod.GetParameters();
            if (parameters.Length != 1) return;

            object? arg = null;
            if (parameters[0].ParameterType == typeof(byte[]))
            {
                arg = File.ReadAllBytes(statePath);
            }
            else if (parameters[0].ParameterType == typeof(string))
            {
                arg = File.ReadAllText(statePath, Encoding.UTF8);
            }

            if (arg != null)
            {
                importMethod.Invoke(engine, new[] { arg });
                Console.WriteLine($"[Observatory] Restored persistent state from {statePath}");
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[Observatory] Persistent state load skipped: {ex.Message}");
        }
    }

    private static void TryExportPersistentState(ChimeraObservatoryEngine engine, string statePath)
    {
        try
        {
            MethodInfo? exportMethod = typeof(ChimeraObservatoryEngine).GetMethod(
                "ExportPersistentState",
                BindingFlags.Public | BindingFlags.Instance,
                binder: null,
                types: Type.EmptyTypes,
                modifiers: null);
            if (exportMethod == null) return;

            object? result = exportMethod.Invoke(engine, null);
            if (result == null) return;

            string? dir = Path.GetDirectoryName(statePath);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            string tmpPath = statePath + ".tmp";

            if (result is byte[] bytes)
            {
                File.WriteAllBytes(tmpPath, bytes);
                File.Move(tmpPath, statePath, overwrite: true);
            }
            else if (result is string text)
            {
                File.WriteAllText(tmpPath, text, Encoding.UTF8);
                File.Move(tmpPath, statePath, overwrite: true);
            }
        }
        catch
        {
            // Non-fatal: periodic save best-effort
        }
    }

    private static string? ResolveRepoRoot()
    {
        foreach (string? seed in new[] { Directory.GetCurrentDirectory(), AppContext.BaseDirectory })
        {
            if (string.IsNullOrWhiteSpace(seed)) continue;
            DirectoryInfo? dir = new DirectoryInfo(Path.GetFullPath(seed));
            while (dir != null)
            {
                string candidate = Path.Combine(dir.FullName, "docs", "architecture", "BRANCH_ROADMAP_BOARD.json");
                if (File.Exists(candidate))
                    return dir.FullName;
                dir = dir.Parent;
            }
        }
        return null;
    }

    private static string ResolveWwwrootDirectory(string? repoRoot)
    {
        if (!string.IsNullOrEmpty(repoRoot))
        {
            string sourceWwwroot = Path.Combine(repoRoot, "tools", "Chimera.Observatory", "wwwroot");
            if (Directory.Exists(sourceWwwroot) && File.Exists(Path.Combine(sourceWwwroot, "index.html")))
                return sourceWwwroot;
        }

        string appWwwroot = Path.Combine(AppContext.BaseDirectory, "wwwroot");
        if (Directory.Exists(appWwwroot) && File.Exists(Path.Combine(appWwwroot, "index.html")))
            return appWwwroot;

        string cwdWwwroot = Path.Combine(Directory.GetCurrentDirectory(), "tools", "Chimera.Observatory", "wwwroot");
        if (Directory.Exists(cwdWwwroot) && File.Exists(Path.Combine(cwdWwwroot, "index.html")))
            return cwdWwwroot;

        DirectoryInfo? dir = new DirectoryInfo(Path.GetFullPath(AppContext.BaseDirectory));
        while (dir != null)
        {
            string direct = Path.Combine(dir.FullName, "wwwroot");
            if (Directory.Exists(direct) && File.Exists(Path.Combine(direct, "index.html")))
                return direct;

            string nested = Path.Combine(dir.FullName, "tools", "Chimera.Observatory", "wwwroot");
            if (Directory.Exists(nested) && File.Exists(Path.Combine(nested, "index.html")))
                return nested;

            dir = dir.Parent;
        }

        return appWwwroot;
    }

    private static string? ResolveWwwrootFile(string indexPath, string? repoRoot, string fileName)
    {
        string? indexDir = Path.GetDirectoryName(indexPath);
        if (!string.IsNullOrEmpty(indexDir))
        {
            string besideIndex = Path.Combine(indexDir, fileName);
            if (File.Exists(besideIndex)) return besideIndex;
        }

        if (!string.IsNullOrEmpty(repoRoot))
        {
            string fromRepo = Path.Combine(repoRoot, "tools", "Chimera.Observatory", "wwwroot", fileName);
            if (File.Exists(fromRepo)) return fromRepo;
        }

        string fromAppBase = Path.Combine(AppContext.BaseDirectory, "wwwroot", fileName);
        if (File.Exists(fromAppBase)) return fromAppBase;

        string fromCwd = Path.Combine(Directory.GetCurrentDirectory(), "tools", "Chimera.Observatory", "wwwroot", fileName);
        if (File.Exists(fromCwd)) return fromCwd;

        return null;
    }

    private static string? ResolveArchitectureFile(string? repoRoot, string fileName)
    {
        string? effectiveRoot = repoRoot ?? ResolveRepoRoot();
        if (!string.IsNullOrEmpty(effectiveRoot))
        {
            string fromRoot = Path.Combine(effectiveRoot, "docs", "architecture", fileName);
            if (File.Exists(fromRoot)) return fromRoot;
        }

        string fromCwd = Path.Combine(Directory.GetCurrentDirectory(), "docs", "architecture", fileName);
        if (File.Exists(fromCwd)) return fromCwd;

        return null;
    }

    private static void WriteJson(HttpListenerResponse res, object payload)
    {
        byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(payload, JsonOpts);
        WriteBytes(res, bytes, "application/json; charset=utf-8", 200);
    }

    private static void WriteBytes(HttpListenerResponse res, byte[] data, string contentType, int statusCode = 200)
    {
        res.StatusCode = statusCode;
        res.ContentType = contentType;
        res.ContentLength64 = data.Length;
        res.OutputStream.Write(data, 0, data.Length);
        res.OutputStream.Close();
    }
}
