namespace Chimera.Observatory;

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Text;
using System.Text.Json;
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

        string wwwrootPath = Path.Combine(AppContext.BaseDirectory, "wwwroot", "index.html");
        if (!File.Exists(wwwrootPath))
        {
            // Fallback to source tree when invoked via dotnet run
            string fallback = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "wwwroot", "index.html"));
            if (File.Exists(fallback)) wwwrootPath = fallback;
        }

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
        var simThread = new Thread(() => RunSimulationLoop(engine))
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

            _ = Task.Run(() => HandleRequest(ctx, engine, wwwrootPath));
        }

        _running = false;
        simThread.Join(1500);
        return 0;
    }

    private static void RunSimulationLoop(ChimeraObservatoryEngine engine)
    {
        var sw = Stopwatch.StartNew();
        double lastSec = sw.Elapsed.TotalSeconds;
        double accumulator = 0.0;
        long ticksThisSecond = 0;
        double metricWindowStart = lastSec;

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
        }
    }

    private static void HandleRequest(HttpListenerContext ctx, ChimeraObservatoryEngine engine, string indexPath)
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

            if (path == "/" || path == "/index.html")
            {
                string html = File.Exists(indexPath)
                    ? File.ReadAllText(indexPath)
                    : "<h1>Chimera Observatory: index.html not found</h1>";
                WriteBytes(res, Encoding.UTF8.GetBytes(html), "text/html; charset=utf-8");
                return;
            }

            if (path == "/lattice" || path == "/lattice.html")
            {
                string latticeHtmlPath = Path.Combine(Path.GetDirectoryName(indexPath) ?? ".", "lattice.html");
                if (!File.Exists(latticeHtmlPath))
                    latticeHtmlPath = Path.Combine(Directory.GetCurrentDirectory(), "tools", "Chimera.Observatory", "wwwroot", "lattice.html");
                string html = File.Exists(latticeHtmlPath)
                    ? File.ReadAllText(latticeHtmlPath)
                    : "<h1>Chimera Observatory: lattice.html not found</h1>";
                WriteBytes(res, Encoding.UTF8.GetBytes(html), "text/html; charset=utf-8");
                return;
            }

            if (path == "/roadmap" || path == "/roadmap.html")
            {
                string roadmapHtmlPath = Path.Combine(Path.GetDirectoryName(indexPath) ?? ".", "roadmap.html");
                if (!File.Exists(roadmapHtmlPath))
                    roadmapHtmlPath = Path.Combine(Directory.GetCurrentDirectory(), "tools", "Chimera.Observatory", "wwwroot", "roadmap.html");
                string html = File.Exists(roadmapHtmlPath)
                    ? File.ReadAllText(roadmapHtmlPath)
                    : "<h1>Chimera Observatory: roadmap.html not found</h1>";
                WriteBytes(res, Encoding.UTF8.GetBytes(html), "text/html; charset=utf-8");
                return;
            }

            if (path == "/api/roadmap")
            {
                string repoRoot = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(indexPath) ?? ".", "..", "..", ".."));
                string boardPath = Path.Combine(repoRoot, "docs", "architecture", "BRANCH_ROADMAP_BOARD.json");
                if (!File.Exists(boardPath))
                    boardPath = Path.Combine(Directory.GetCurrentDirectory(), "docs", "architecture", "BRANCH_ROADMAP_BOARD.json");
                if (File.Exists(boardPath))
                    WriteBytes(res, File.ReadAllBytes(boardPath), "application/json; charset=utf-8");
                else
                {
                    res.StatusCode = 404;
                    WriteBytes(res, Encoding.UTF8.GetBytes("{\"error\":\"BRANCH_ROADMAP_BOARD.json not found\"}"), "application/json; charset=utf-8");
                }
                return;
            }

            if (path == "/api/lattice")
            {
                string repoRoot = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(indexPath) ?? ".", "..", "..", ".."));
                string latticeJsonPath = Path.Combine(repoRoot, "docs", "architecture", "causal_lattice.json");
                if (!File.Exists(latticeJsonPath))
                    latticeJsonPath = Path.Combine(Directory.GetCurrentDirectory(), "docs", "architecture", "causal_lattice.json");
                if (File.Exists(latticeJsonPath))
                {
                    WriteBytes(res, File.ReadAllBytes(latticeJsonPath), "application/json; charset=utf-8");
                }
                else
                {
                    res.StatusCode = 404;
                    WriteBytes(res, Encoding.UTF8.GetBytes("{\"error\":\"causal_lattice.json not found\"}"), "application/json; charset=utf-8");
                }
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
                    payload = new
                    {
                        tick = engine.CurrentTick,
                        botCount = engine.ActiveBotCount,
                        slot,
                        valid = ok,
                        dominantWant = b.DominantWant.ToString(),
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
                        TryLaunchGodotSpectate(currentSeed);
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

    private static void TryLaunchGodotSpectate(ulong seed)
    {
        const string godotExe = @"C:\Users\para-\chimera_tools\godot\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64.exe";
        const string projDir = @"C:\Users\para-\Documents\antigravity\Project Chimera\src\Chimera.Presentation.Godot";
        string seedArg = seed == ChimeraObservatoryEngine.DefaultTestSeed ? "3249654f4f44954" : seed.ToString("x");
        if (File.Exists(godotExe) && Directory.Exists(projDir))
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = godotExe,
                Arguments = $"--path \"{projDir}\" -- --seed {seedArg}",
                UseShellExecute = true
            });
        }
    }

    private static void WriteJson(HttpListenerResponse res, object payload)
    {
        byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(payload, JsonOpts);
        WriteBytes(res, bytes, "application/json; charset=utf-8");
    }

    private static void WriteBytes(HttpListenerResponse res, byte[] data, string contentType)
    {
        res.ContentType = contentType;
        res.ContentLength64 = data.Length;
        res.OutputStream.Write(data, 0, data.Length);
        res.OutputStream.Close();
    }
}
