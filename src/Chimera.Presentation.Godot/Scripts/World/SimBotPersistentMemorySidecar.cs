using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Chimera.Core.Navigation;
using Chimera.Core.Simulation;
using Godot;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Off-thread 3-tier persistent memory &amp; local-LLM sidecar for SimBots.
/// Persists <c>user://bot_memory/&lt;seed&gt;_&lt;bot_id&gt;.json</c> (episodes + triples)
/// and dispatches <c>scripts/bot_memory_llm_sidecar.py</c> / Ollama <c>chimera-bot-mind</c>
/// strictly off-thread with deterministic C# fallback when offline.
/// </summary>
public sealed class SimBotPersistentMemorySidecar
{
    private const int MaxEpisodes = 64;
    private const int MaxTriples = 128;
    private const ulong ReflectCooldownTicks = 600; // 10s @ 60Hz

    private static readonly System.Net.Http.HttpClient SharedHttp = new()
    {
        Timeout = TimeSpan.FromSeconds(10)
    };

    private readonly object _gate = new();
    private readonly Dictionary<string, ulong> _lastReflectTick = new();
    private readonly Dictionary<string, BotMemoryRecord> _cache = new();
    private readonly string _memoryDir;
    private readonly string _sidecarScriptPath;
    private int _reflectInFlight;

    public SimBotPersistentMemorySidecar()
    {
        _memoryDir = ProjectSettings.GlobalizePath("user://bot_memory");
        string baseDir = ProjectSettings.GlobalizePath("res://");
        _sidecarScriptPath = Path.GetFullPath(Path.Combine(baseDir, "..", "..", "scripts", "bot_memory_llm_sidecar.py"));
    }

    public sealed class BotMemoryEpisode
    {
        public string somatic_sig { get; set; } = "";
        public string action { get; set; } = "explore";
        public string material { get; set; } = "0";
        public float delta_discomfort { get; set; }
        public float importance { get; set; }
        public string created_at { get; set; } = "";
    }

    public sealed class BotMemoryTriple
    {
        public string subject { get; set; } = "";
        public string predicate { get; set; } = "";
        public string object_name { get; set; } = "";
        public float confidence { get; set; }
        public int access_count { get; set; } = 1;
        public string updated_at { get; set; } = "";
    }

    public sealed class BotMemoryRecord
    {
        public string bot_id { get; set; } = "simbot_0";
        public string seed { get; set; } = "";
        public List<BotMemoryEpisode> episodes { get; set; } = new();
        public List<BotMemoryTriple> triples { get; set; } = new();
        public string updated_at { get; set; } = "";
    }

    public void ObserveTick(string seed, string botId, ulong tick, SimBotPlaytestHarness harness)
    {
        var trigger = harness.LastReflectionTrigger;
        if (!trigger.IsTriggered) return;

        lock (_gate)
        {
            if (_lastReflectTick.TryGetValue(botId, out ulong last) && tick - last < ReflectCooldownTicks)
            {
                return;
            }
            _lastReflectTick[botId] = tick;
        }

        harness.GetHorizons(out var now, out var sec1Ago, out var min1Ago, out var hour1Ago);
        RecordEpisode(seed, botId, in now, in trigger);

        if (Interlocked.CompareExchange(ref _reflectInFlight, 1, 0) != 0) return;
        _ = Task.Run(async () =>
        {
            try
            {
                await RunReflectAsync(seed, botId, now, sec1Ago, min1Ago, hour1Ago).ConfigureAwait(false);
            }
            catch
            {
                // Never crash simulation on optional sidecar failure
            }
            finally
            {
                Volatile.Write(ref _reflectInFlight, 0);
            }
        });
    }

    public void SaveAndCompactAll(string seed, bool runSleepCompaction)
    {
        List<string> botIds;
        lock (_gate)
        {
            botIds = new List<string>(_cache.Keys);
        }

        foreach (string botId in botIds)
        {
            SaveMemorySync(seed, botId);
            if (runSleepCompaction)
            {
                CompactMemoryDeterministic(seed, botId);
            }
        }
    }

    private void RecordEpisode(string seed, string botId, in BotHorizonSnapshot now, in BotReflectionTrigger trigger)
    {
        var mem = GetOrLoad(seed, botId);
        float dDisc = trigger.DeltaDiscomfort1m;
        float importance = Math.Clamp(MathF.Abs(dDisc) + (trigger.ReasonFlags != 0 ? 0.25f : 0f), 0.1f, 1.0f);
        lock (_gate)
        {
            mem.episodes.Add(new BotMemoryEpisode
            {
                somatic_sig = $"F={now.Flow:F2},S={now.Safety:F2},N={now.Novelty:F2},E={now.Energy:F2},O={now.Openness:F2}",
                action = trigger.ReasonFlags == BotReflectionTrigger.FlagStagnation1m ? "unstuck" : "evaluate",
                material = now.MaterialUnderFeet.ToString(),
                delta_discomfort = dDisc,
                importance = importance,
                created_at = DateTimeOffset.UtcNow.ToString("O")
            });
            if (mem.episodes.Count > MaxEpisodes)
            {
                mem.episodes.Sort((a, b) => b.importance.CompareTo(a.importance));
                mem.episodes.RemoveRange(MaxEpisodes, mem.episodes.Count - MaxEpisodes);
            }
        }
    }

    private async Task RunReflectAsync(
        string seed,
        string botId,
        BotHorizonSnapshot now,
        BotHorizonSnapshot sec1Ago,
        BotHorizonSnapshot min1Ago,
        BotHorizonSnapshot hour1Ago)
    {
        string memPath = GetMemoryPath(seed, botId);
        SaveMemorySync(seed, botId);

        // Try local python sidecar if available, otherwise direct localhost Ollama, otherwise deterministic fallback
        if (File.Exists(_sidecarScriptPath))
        {
            string horizonsTmp = Path.Combine(_memoryDir, $"{seed}_{botId}_horizons.json");
            var horizonsPayload = new
            {
                now = new { pos = new[] { now.Position.X, now.Position.Y, now.Position.Z }, discomfort = now.Discomfort, safety = now.Safety, openness = now.Openness, energy = now.Energy },
                @sec1 = new { pos = new[] { sec1Ago.Position.X, sec1Ago.Position.Y, sec1Ago.Position.Z }, discomfort = sec1Ago.Discomfort },
                min1 = new { pos = new[] { min1Ago.Position.X, min1Ago.Position.Y, min1Ago.Position.Z }, discomfort = min1Ago.Discomfort },
                hour1 = new { pos = new[] { hour1Ago.Position.X, hour1Ago.Position.Y, hour1Ago.Position.Z }, discomfort = hour1Ago.Discomfort }
            };
            File.WriteAllText(horizonsTmp, JsonSerializer.Serialize(horizonsPayload), Encoding.UTF8);
            try
            {
                var psi = new ProcessStartInfo("python", $"\"{_sidecarScriptPath}\" --mode reflect --memory \"{memPath}\" --horizons \"{horizonsTmp}\"")
                {
                    CreateNoWindow = true,
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true
                };
                using var proc = Process.Start(psi);
                if (proc != null)
                {
                    await proc.WaitForExitAsync().ConfigureAwait(false);
                    if (proc.ExitCode == 0) return;
                }
            }
            catch
            {
                // Fall through to direct Ollama / deterministic fallback
            }
        }

        try
        {
            var reqBody = JsonSerializer.Serialize(new
            {
                model = "chimera-bot-mind",
                prompt = $"Reflect on bot {botId} discomfort={now.Discomfort:F2} flow={now.Flow:F2} safety={now.Safety:F2} openness={now.Openness:F2}. Return JSON {{\"goal\",\"slider_bias\",\"reason\"}}.",
                stream = false,
                format = "json",
                options = new { num_ctx = 2048, temperature = 0.1 }
            });
            using var content = new StringContent(reqBody, Encoding.UTF8, "application/json");
            using var resp = await SharedHttp.PostAsync("http://localhost:11434/api/generate", content).ConfigureAwait(false);
            if (resp.IsSuccessStatusCode) return;
        }
        catch
        {
            // Offline deterministic fallback
        }

        CompactMemoryDeterministic(seed, botId);
    }

    private void CompactMemoryDeterministic(string seed, string botId)
    {
        var mem = GetOrLoad(seed, botId);
        lock (_gate)
        {
            foreach (var ep in mem.episodes)
            {
                if (MathF.Abs(ep.delta_discomfort) < 0.20f) continue;
                string pred = ep.delta_discomfort < 0f ? "relieves_discomfort_in" : "increases_discomfort_in";
                var existing = mem.triples.Find(t => t.subject == ep.action && t.predicate == pred && t.object_name == ep.material);
                if (existing != null)
                {
                    existing.access_count++;
                    existing.updated_at = DateTimeOffset.UtcNow.ToString("O");
                }
                else if (mem.triples.Count < MaxTriples)
                {
                    mem.triples.Add(new BotMemoryTriple
                    {
                        subject = ep.action,
                        predicate = pred,
                        object_name = ep.material,
                        confidence = Math.Clamp(0.5f + MathF.Abs(ep.delta_discomfort) * 0.5f, 0f, 1f),
                        access_count = 1,
                        updated_at = DateTimeOffset.UtcNow.ToString("O")
                    });
                }
            }
        }
        SaveMemorySync(seed, botId);
    }

    private BotMemoryRecord GetOrLoad(string seed, string botId)
    {
        lock (_gate)
        {
            if (_cache.TryGetValue(botId, out var cached)) return cached;
            string path = GetMemoryPath(seed, botId);
            BotMemoryRecord rec;
            if (File.Exists(path))
            {
                try
                {
                    rec = JsonSerializer.Deserialize<BotMemoryRecord>(File.ReadAllText(path, Encoding.UTF8)) ?? new BotMemoryRecord();
                }
                catch
                {
                    rec = new BotMemoryRecord();
                }
            }
            else
            {
                rec = new BotMemoryRecord();
            }
            rec.bot_id = botId;
            rec.seed = seed;
            _cache[botId] = rec;
            return rec;
        }
    }

    private void SaveMemorySync(string seed, string botId)
    {
        var mem = GetOrLoad(seed, botId);
        string path = GetMemoryPath(seed, botId);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string json;
        lock (_gate)
        {
            mem.updated_at = DateTimeOffset.UtcNow.ToString("O");
            json = JsonSerializer.Serialize(mem, new JsonSerializerOptions { WriteIndented = true });
        }
        File.WriteAllText(path, json, Encoding.UTF8);
    }

    private string GetMemoryPath(string seed, string botId) =>
        Path.Combine(_memoryDir, $"{seed}_{botId}.json");
}
