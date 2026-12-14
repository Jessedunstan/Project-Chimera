using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using Xunit;

namespace Chimera.Tests;

/// <summary>
/// Each hotbar slot (tier 1 and tier 2) must give its real item kind through GetActiveHeldSimItemArchetype.
/// Before the fix the short hotbar keys ("torch", "feed", ...) gave the Iron Pickaxe. The test reads the source text,
/// because the hotbar and the catalog are Godot classes.
/// </summary>
public class HotbarArchetypeContractTests
{
    private static readonly Dictionary<string, string> ExpectedArchetype = new()
    {
        // Tier 1
        ["pickaxe"] = "IronPickaxe",
        ["scalpel"] = "SurgicalScalpel",
        ["scanner"] = "DiagnosticBioScanner",
        ["torch"] = "MinersSafetyTorch",
        ["feed"] = "PlumpHelmetMushroom",
        ["water_bucket"] = "IronBandedWaterBucket",
        ["magma_crucible"] = "VolcanicMagmaCrucible",
        ["granite_block"] = "GraniteVoxelBlock",
        ["basalt_block"] = "BasaltVoxelBlock",
        // Tier 2
        ["battleaxe"] = "SteelBattleaxe",
        ["crossbow"] = "HuntingCrossbow",
        ["shield"] = "RoundShield",
        ["warhammer"] = "DwarvenWarhammer",
        ["soul_lantern"] = "SoulSoilLantern",
        ["plump_helmet"] = "PlumpHelmetMushroom",
        ["silt_block"] = "None", // no silt item kind: the block placement maps the key to SoilSilt
        ["limestone_block"] = "LimestoneVoxelBlock",
        ["adamantine_wafer"] = "AdamantineWafer",
    };

    private static string ScriptPath(params string[] parts)
    {
        string solutionDir = Path.GetFullPath(Path.Combine(System.AppContext.BaseDirectory, "..", "..", "..", "..", ".."));
        var all = new List<string> { solutionDir, "src", "Chimera.Presentation.Godot", "Scripts" };
        all.AddRange(parts);
        return Path.Combine(all.ToArray());
    }

    private static string Body(string code, string signature)
    {
        int start = code.IndexOf(signature, System.StringComparison.Ordinal);
        Assert.True(start >= 0, $"'{signature}' is not in the source.");
        int end = code.IndexOf("};", start, System.StringComparison.Ordinal);
        return code.Substring(start, end - start);
    }

    [Fact]
    public void EachHotbarSlot_ResolvesToItsRealArchetype()
    {
        string hud = File.ReadAllText(ScriptPath("UI", "TactileHotbarHud.cs"));
        string catalog = File.ReadAllText(ScriptPath("Voxel", "MicroVoxelItemCatalog.cs"));

        var slotKeys = new List<string>();
        foreach (Match m in Regex.Matches(hud, "new\\(\"([a-z_]+)\", \"")) slotKeys.Add(m.Groups[1].Value);
        Assert.Equal(18, slotKeys.Count); // 9 slots x 2 tiers

        var hotbarAlias = new Dictionary<string, string>();
        foreach (Match m in Regex.Matches(Body(catalog, "ResolveHotbarArchetype(string hotbarKey)"), "\"([a-z_]+)\" => \"([a-z_]+)\"")) hotbarAlias[m.Groups[1].Value] = m.Groups[2].Value;
        var archetypeOfKey = new Dictionary<string, string>();
        foreach (Match m in Regex.Matches(Body(catalog, "ResolveArchetype(string key) =>"), "\"([a-z_]+)\" => SimItemArchetypeId\\.(\\w+)")) archetypeOfKey[m.Groups[1].Value] = m.Groups[2].Value;

        foreach (string key in slotKeys)
        {
            string itemKey = hotbarAlias.TryGetValue(key, out string? alias) ? alias : key;
            string actual = archetypeOfKey.TryGetValue(itemKey, out string? arch) ? arch : "None";
            Assert.True(ExpectedArchetype.ContainsKey(key), $"New hotbar key '{key}': add its expected archetype to this test.");
            Assert.Equal(ExpectedArchetype[key], actual);
        }
    }

    /// <summary>
    /// Wiring check (source text): the held item is the resolver result itself. A slot with no item kind gives None,
    /// not a fallback item, so the silt slot does not trade, barter or sacrifice an Iron Pickaxe.
    /// </summary>
    [Fact]
    public void WiringCheck_GetActiveHeldSimItemArchetype_ReturnsTheResolverResult_WithNoFallbackItem()
    {
        string colonists = File.ReadAllText(ScriptPath("World", "MainWorld.Colonists.cs")).Replace("\r\n", "\n");
        string signature = "private SimItemArchetypeId GetActiveHeldSimItemArchetype()";
        int start = colonists.IndexOf(signature, System.StringComparison.Ordinal);
        Assert.True(start >= 0, $"'{signature}' is not in MainWorld.Colonists.cs.");
        string method = colonists[start..colonists.IndexOf("\n    }\n", start, System.StringComparison.Ordinal)];
        Assert.Contains("return MicroVoxelItemCatalog.ResolveHotbarArchetype(_tactileHotbarHud.ActiveItem.Key);", method);
        Assert.DoesNotContain("IronPickaxe", method);
    }
}
