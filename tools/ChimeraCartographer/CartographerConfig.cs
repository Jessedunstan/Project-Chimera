using System;
using Chimera.Core.Macro.Geology;
using Chimera.Core.Voxels;

namespace Chimera.Cartographer;

public sealed class CartographerConfig
{
    public ulong Seed { get; set; } = 1337UL;
    public string SeedInput { get; set; } = "1337";
    public int RadiusChunks { get; set; } = 16; // Default 16 -> 32x32 chunk region (512m x 512m)
    public FormationType Filter { get; set; } = FormationType.All;
    public string? JsonOutputPath { get; set; }
    public string? HtmlOutputPath { get; set; }
    public bool LaunchGui { get; set; }
    public bool BenchmarkMode { get; set; }
    public bool ShowHelp { get; set; }

    public static CartographerConfig Parse(string[] args)
    {
        var config = new CartographerConfig();

        for (int i = 0; i < args.Length; i++)
        {
            string arg = args[i].Trim();

            if (arg.Equals("--help", StringComparison.OrdinalIgnoreCase) || arg.Equals("-h", StringComparison.OrdinalIgnoreCase))
            {
                config.ShowHelp = true;
                return config;
            }

            if (arg.Equals("--seed", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
            {
                string seedStr = args[++i];
                config.SeedInput = seedStr;
                config.Seed = WorldConfig.HashSeed(seedStr);
            }
            else if (arg.Equals("--radius", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
            {
                if (int.TryParse(args[++i], out int r))
                {
                    config.RadiusChunks = Math.Clamp(r, 1, 128);
                }
            }
            else if (arg.Equals("--find", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
            {
                string findStr = args[++i];
                config.Filter = ParseFormationFilter(findStr);
            }
            else if (arg.Equals("--json", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
            {
                config.JsonOutputPath = args[++i];
            }
            else if (arg.Equals("--html", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
            {
                config.HtmlOutputPath = args[++i];
            }
            else if (arg.Equals("--gui", StringComparison.OrdinalIgnoreCase))
            {
                config.LaunchGui = true;
            }
            else if (arg.Equals("--benchmark", StringComparison.OrdinalIgnoreCase))
            {
                config.BenchmarkMode = true;
            }
        }

        return config;
    }

    private static FormationType ParseFormationFilter(string filter)
    {
        if (string.IsNullOrWhiteSpace(filter) || filter.Equals("all", StringComparison.OrdinalIgnoreCase))
        {
            return FormationType.All;
        }

        FormationType result = FormationType.None;
        string[] parts = filter.Split(new[] { ',', '|', ';' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        foreach (string part in parts)
        {
            if (part.StartsWith("lake", StringComparison.OrdinalIgnoreCase))
            {
                result |= FormationType.Lake;
            }
            else if (part.StartsWith("canyon", StringComparison.OrdinalIgnoreCase) || part.StartsWith("gorge", StringComparison.OrdinalIgnoreCase))
            {
                result |= FormationType.Canyon;
            }
            else if (part.StartsWith("spire", StringComparison.OrdinalIgnoreCase) || part.StartsWith("peak", StringComparison.OrdinalIgnoreCase))
            {
                result |= FormationType.Spire;
            }
            else if (part.StartsWith("aquifer", StringComparison.OrdinalIgnoreCase) || part.StartsWith("water", StringComparison.OrdinalIgnoreCase))
            {
                result |= FormationType.Aquifer;
            }
            else if (part.StartsWith("cave", StringComparison.OrdinalIgnoreCase) || part.StartsWith("cavern", StringComparison.OrdinalIgnoreCase))
            {
                result |= FormationType.Cave;
            }
        }

        return result == FormationType.None ? FormationType.All : result;
    }
}
