using System;
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using Chimera.Core.Macro.Geology;

namespace Chimera.Cartographer;

public static class Program
{
    public static int Main(string[] args)
    {
        Console.OutputEncoding = System.Text.Encoding.UTF8;

        var config = CartographerConfig.Parse(args);

        if (config.ShowHelp)
        {
            PrintHelp();
            return 0;
        }

        Console.WriteLine("\u001b[1;32m╔═══════════════════════════════════════════════════════════════════════════════╗\u001b[0m");
        Console.WriteLine("\u001b[1;32m║        CHIMERA SEED CARTOGRAPHER & GEOLOGICAL FORMATION FINDER (CLI/GUI)      ║\u001b[0m");
        Console.WriteLine("\u001b[1;32m║               (Chunkbase / Amidst Parity for Project Chimera)                 ║\u001b[0m");
        Console.WriteLine("\u001b[1;32m╚═══════════════════════════════════════════════════════════════════════════════╝\u001b[0m");

        Console.WriteLine($"\u001b[36m• Seed:\u001b[0m {config.Seed} (Raw input: \"{config.SeedInput}\")");
        Console.WriteLine($"\u001b[36m• Search Radius:\u001b[0m {config.RadiusChunks} chunks ({config.RadiusChunks * 2}x{config.RadiusChunks * 2} chunks, {config.RadiusChunks * 32}m x {config.RadiusChunks * 32}m)");
        Console.WriteLine($"\u001b[36m• Formation Filter:\u001b[0m {config.Filter}");
        Console.WriteLine("\u001b[90mEvaluating continuous procedural terrain via GeologicalStratigraphyGenerator & CavernRegionCarver...\u001b[0m\n");

        var scanner = new GeologicalFormationScanner(config.Seed);

        int minChunk = -config.RadiusChunks;
        int maxChunk = config.RadiusChunks - 1;

        var scanResult = scanner.Scan(minChunk, maxChunk, minChunk, maxChunk, config.Filter);

        Console.WriteLine($"\u001b[1;32m⚡ FAST MULTITHREADED SCAN COMPLETE:\u001b[0m");
        Console.WriteLine($"   • Total Chunks Scanned: \u001b[1m{scanResult.TotalChunksScanned:N0}\u001b[0m chunks ({scanResult.WidthMeters}m x {scanResult.LengthMeters}m)");
        Console.WriteLine($"   • Scan Latency:         \u001b[1;33m{scanResult.ElapsedMilliseconds:F2} ms\u001b[0m {(scanResult.ElapsedMilliseconds < 500.0 ? "\u001b[1;32m[PASS < 500ms]\u001b[0m" : "\u001b[1;31m[EXCEEDS 500ms]\u001b[0m")}");
        Console.WriteLine($"   • Throughput:           \u001b[1m{(scanResult.TotalChunksScanned / (scanResult.ElapsedMilliseconds / 1000.0)):N0}\u001b[0m chunks/second");
        Console.WriteLine($"   • Formations Discovered:\u001b[1;36m{scanResult.Formations.Count}\u001b[0m formations\n");

        // Print Formations Table
        Console.WriteLine("\u001b[1;37m┌───────┬──────────┬─────────────────────────┬─────────────┬──────────────┬─────────────┬────────────┐\u001b[0m");
        Console.WriteLine("\u001b[1;37m│ ID    │ Type     │ World Coords (X, Y, Z)  │ Chunk [X,Z] │ Relief Drop  │ Water Vol   │ Cantilever │\u001b[0m");
        Console.WriteLine("\u001b[1;37m├───────┼──────────┼─────────────────────────┼─────────────┼──────────────┼─────────────┼────────────┤\u001b[0m");

        foreach (var f in scanResult.Formations)
        {
            string typeColor = f.Type switch
            {
                FormationType.Lake => "\u001b[34m",
                FormationType.Canyon => "\u001b[31m",
                FormationType.Spire => "\u001b[35m",
                FormationType.Aquifer => "\u001b[36m",
                FormationType.Cave => "\u001b[33m",
                _ => "\u001b[37m"
            };

            Console.WriteLine($"│ {f.Id,-5} │ {typeColor}{f.Type,-8}\u001b[0m │ ({f.WorldX,5}, {f.WorldY,4}, {f.WorldZ,5})     │ [{f.ChunkX,3}, {f.ChunkZ,3}]   │ {f.VerticalReliefDrop,8:F1} m   │ {f.WaterVolume,7:F0} m³  │ {f.CantileverOverhangRatio,10:F2} │");
        }
        Console.WriteLine("\u001b[1;37m└───────┴──────────┴─────────────────────────┴─────────────┴──────────────┴─────────────┴────────────┘\u001b[0m");

        // Render Terminal ANSI Map
        TerminalMapRenderer.Render(scanResult, scanner);

        // Export JSON if requested
        if (!string.IsNullOrWhiteSpace(config.JsonOutputPath))
        {
            string fullJsonPath = Path.GetFullPath(config.JsonOutputPath);
            string jsonDir = Path.GetDirectoryName(fullJsonPath) ?? ".";
            if (!Directory.Exists(jsonDir)) Directory.CreateDirectory(jsonDir);

            var exportData = new
            {
                seed = scanResult.Seed,
                radiusChunks = config.RadiusChunks,
                scanRegion = new
                {
                    minChunkX = scanResult.MinChunkX,
                    maxChunkX = scanResult.MaxChunkX,
                    minChunkZ = scanResult.MinChunkZ,
                    maxChunkZ = scanResult.MaxChunkZ,
                    widthMeters = scanResult.WidthMeters,
                    lengthMeters = scanResult.LengthMeters
                },
                scanDurationMs = scanResult.ElapsedMilliseconds,
                totalChunksScanned = scanResult.TotalChunksScanned,
                formationsCount = scanResult.Formations.Count,
                formations = scanResult.Formations
            };

            string json = JsonSerializer.Serialize(exportData, new JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(fullJsonPath, json);
            Console.WriteLine($"\n\u001b[1;32m✔ JSON Exported successfully:\u001b[0m {fullJsonPath}");
        }

        // Export or Launch Interactive HTML GUI
        string? htmlPath = config.HtmlOutputPath;
        if (config.LaunchGui && string.IsNullOrWhiteSpace(htmlPath))
        {
            htmlPath = Path.Combine(AppContext.BaseDirectory, $"cartographer_seed_{config.Seed}.html");
        }

        if (!string.IsNullOrWhiteSpace(htmlPath))
        {
            string fullHtmlPath = Path.GetFullPath(htmlPath);
            string htmlDir = Path.GetDirectoryName(fullHtmlPath) ?? ".";
            if (!Directory.Exists(htmlDir)) Directory.CreateDirectory(htmlDir);

            InteractiveGuiGenerator.GenerateHtml(scanResult, scanner, fullHtmlPath);
            Console.WriteLine($"\u001b[1;32m✔ Interactive HTML GUI Map Exported:\u001b[0m {fullHtmlPath}");

            // Also keep docs/dashboard/cartographer.html synchronized automatically
            try
            {
                string dashboardCartographer = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../docs/dashboard/cartographer.html"));
                if (Directory.Exists(Path.GetDirectoryName(dashboardCartographer)) &&
                    !string.Equals(fullHtmlPath, dashboardCartographer, StringComparison.OrdinalIgnoreCase))
                {
                    InteractiveGuiGenerator.GenerateHtml(scanResult, scanner, dashboardCartographer);
                }
            }
            catch { }

            if (config.LaunchGui)
            {
                Console.WriteLine("\u001b[1;36m🚀 Launching interactive GUI map in default browser...\u001b[0m");
                try
                {
                    var psi = new ProcessStartInfo
                    {
                        FileName = fullHtmlPath,
                        UseShellExecute = true
                    };
                    Process.Start(psi);
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"\u001b[33mWarning: Could not auto-launch browser ({ex.Message}). File saved to: {fullHtmlPath}\u001b[0m");
                }
            }
        }

        return 0;
    }

    private static void PrintHelp()
    {
        Console.WriteLine("Chimera Cartographer - Seed & Geological Formation Finder CLI/GUI");
        Console.WriteLine("Usage: ChimeraCartographer [options]");
        Console.WriteLine();
        Console.WriteLine("Options:");
        Console.WriteLine("  --seed <ulong|string>   World seed number or alphanumeric text (Default: 1337)");
        Console.WriteLine("  --radius <chunks>       Scanning radius in 16x16 chunk units (Default: 16 -> 32x32 region, 512m x 512m)");
        Console.WriteLine("  --find <formations>     Comma-separated formations to detect:");
        Console.WriteLine("                          lakes, canyons, spires, aquifers, caves, or all (Default: all)");
        Console.WriteLine("  --json <path>           Export detected formations and metrics to structured JSON");
        Console.WriteLine("  --html <path>           Generate standalone interactive Chunkbase/Amidst parity HTML5 GUI map");
        Console.WriteLine("  --gui                   Generate and launch interactive HTML5 GUI map in default browser");
        Console.WriteLine("  --benchmark             Run speed benchmark on 32x32 chunk region");
        Console.WriteLine("  --help, -h              Show this help message");
        Console.WriteLine();
        Console.WriteLine("Examples:");
        Console.WriteLine("  ChimeraCartographer --seed 1337 --radius 16 --find lakes,canyons,spires --json output.json");
        Console.WriteLine("  ChimeraCartographer --seed \"DwarfFortress40d\" --radius 16 --gui");
    }
}
