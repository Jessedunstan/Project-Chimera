using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using Xunit.Abstractions;

namespace Chimera.Tests.Telemetry;

/// <summary>
/// Honest feature telemetry. These tests replace the "36/36 LIVE" claim of scripts/audit_feature_gaps.ps1,
/// which checks only that a file name occurs as text in MainWorld*.cs.
/// The rules are in <see cref="FeatureGapHonestAudit"/>. The checked-in status is docs/FEATURE_GAP_HONEST_STATUS.json.
/// </summary>
public sealed class FeatureGapHonestAuditTests
{
    private const string HonestStatusFile = "docs/FEATURE_GAP_HONEST_STATUS.json";
    private readonly ITestOutputHelper _output;

    public FeatureGapHonestAuditTests(ITestOutputHelper output) => _output = output;

    [Fact]
    public void HonestFeatureTable_PrintsTheRealStatusOfEachManifestModule()
    {
        string root = FeatureGapHonestAudit.FindRepoRoot();
        List<HonestModuleReport> reports = FeatureGapHonestAudit.Run(root);

        Assert.Equal(FeatureGapHonestAudit.ReadManifestModuleNames(root).Count, reports.Count);

        var sb = new StringBuilder();
        sb.AppendLine("module | status | key types used by Godot | key types used by Godot and tested | Godot consumer | runtime test | missing evidence");
        foreach (HonestModuleReport r in reports)
        {
            sb.AppendLine($"{r.Name} | {FeatureGapHonestAudit.ToWire(r.Status)} | {r.ConsumedKeyTypes.Count}/{r.KeyTypes.Count} | " +
                          $"{(r.WiredAndTestedKeyTypes.Count == 0 ? "none" : string.Join(", ", r.WiredAndTestedKeyTypes))} | " +
                          $"{r.ConsumerEvidence ?? "-"} | {r.RuntimeTestEvidence ?? "-"} | {(r.MissingEvidence.Length == 0 ? "-" : r.MissingEvidence)}");
        }
        foreach (HonestStatus s in Enum.GetValues<HonestStatus>().Reverse())
        {
            sb.AppendLine($"{FeatureGapHonestAudit.ToWire(s)}: {reports.Count(r => r.Status == s)} of {reports.Count}");
        }
        sb.AppendLine();
        sb.AppendLine("JSON for " + HonestStatusFile + ":");
        sb.AppendLine(ToStatusJson(reports));
        _output.WriteLine(sb.ToString());
    }

    [Fact]
    public void Manifest_NamesEveryStagingModuleFolder_AndNoOther()
    {
        // Without this, a module deleted from the manifest and the status file together would leave the audit silently.
        string root = FeatureGapHonestAudit.FindRepoRoot();
        var manifest = FeatureGapHonestAudit.ReadManifestModuleNames(root);
        var folders = Directory.GetDirectories(Path.Combine(root, "src", "Staging"))
            .Select(Path.GetFileName).Select(n => n!).OrderBy(n => n, StringComparer.Ordinal).ToList();

        Assert.True(folders.Except(manifest).ToList() is { Count: 0 },
            $"src/Staging/ folders that docs/FEATURE_GAP_MANIFEST.json does not name: {string.Join(", ", folders.Except(manifest))}");
        Assert.True(manifest.Except(folders).ToList() is { Count: 0 },
            $"docs/FEATURE_GAP_MANIFEST.json names modules with no src/Staging/ folder: {string.Join(", ", manifest.Except(folders))}");
    }

    [Fact]
    public void HonestFeatureStatusFile_NeverClaimsMoreThanTheSourceTreeProves()
    {
        string root = FeatureGapHonestAudit.FindRepoRoot();
        string path = Path.Combine(root, HonestStatusFile);
        Assert.True(File.Exists(path), $"{HonestStatusFile} is missing. Run HonestFeatureTable_PrintsTheRealStatusOfEachManifestModule and copy its JSON into the file.");

        var claimed = new Dictionary<string, HonestStatus>(StringComparer.Ordinal);
        using (JsonDocument doc = JsonDocument.Parse(File.ReadAllText(path)))
        {
            foreach (JsonElement m in doc.RootElement.GetProperty("modules").EnumerateArray())
            {
                claimed[m.GetProperty("name").GetString()!] = FeatureGapHonestAudit.FromWire(m.GetProperty("status").GetString()!);
            }
        }

        List<HonestModuleReport> reports = FeatureGapHonestAudit.Run(root);
        var failures = new List<string>();
        foreach (HonestModuleReport r in reports)
        {
            if (!claimed.TryGetValue(r.Name, out HonestStatus fileStatus))
            {
                failures.Add($"{r.Name}: the module is in docs/FEATURE_GAP_MANIFEST.json but not in {HonestStatusFile}. " +
                             $"Add it with status \"{FeatureGapHonestAudit.ToWire(r.Status)}\".");
                continue;
            }
            if (r.Status < fileStatus)
            {
                failures.Add($"{r.Name}: {HonestStatusFile} says {FeatureGapHonestAudit.ToWire(fileStatus)}, but the source tree proves only " +
                             $"{FeatureGapHonestAudit.ToWire(r.Status)} ({r.MissingEvidence}). Add the missing evidence " +
                             "(a code use of a key type in src/Chimera.Presentation.Godot/Scripts/ and a runtime test that constructs or calls it), " +
                             $"or lower the status in the file to \"{FeatureGapHonestAudit.ToWire(r.Status)}\".");
            }
            else if (r.Status > fileStatus)
            {
                // Not a failure: the evidence is better than the file says. Ask for an update only.
                _output.WriteLine($"UPDATE ASKED: {r.Name} is now {FeatureGapHonestAudit.ToWire(r.Status)} but {HonestStatusFile} says " +
                                  $"{FeatureGapHonestAudit.ToWire(fileStatus)}. Raise the status in the file.");
            }
        }
        foreach (string name in claimed.Keys.Except(reports.Select(r => r.Name), StringComparer.Ordinal))
        {
            failures.Add($"{name}: the module is in {HonestStatusFile} but not in docs/FEATURE_GAP_MANIFEST.json. Remove it from {HonestStatusFile}.");
        }

        Assert.True(failures.Count == 0, "Honest feature status is wrong:\n" + string.Join("\n", failures));
    }

    [Fact]
    public void Tokenizer_SkipsCommentsStringsAndCharLiterals()
    {
        const string source = "// Alpha in a line comment\n" +
                              "/* Beta in a block comment */\n" +
                              "#region Gamma\n" +
                              "var a = \"Delta\" + @\"Epsilon \"\"x\"\" \" + $\"{Zeta} text\" + '\\'' + \"\"\"Eta\"\"\";\n" +
                              "var b = new Theta();";
        string identifiers = CSharpTokenizer.IdentifiersOf(source);
        Assert.Equal("var a var b new Theta", identifiers);
    }

    [Fact]
    public void RuntimeUseRule_CountsConstructionAndCalls_NotSourceTextOrLayoutChecks()
    {
        static int Use(string code) => FeatureGapHonestAudit.FindRuntimeUse(CSharpTokenizer.Tokenize(code), "Engine");

        Assert.True(Use("var e = new Engine(3);") >= 0);
        Assert.True(Use("var e = new Chimera.Core.Engine();") >= 0);
        Assert.True(Use("Engine.Step(ref state);") >= 0);
        Assert.True(Use("Engine e = Make(); e.Step(1);") >= 0);
        Assert.True(Use("Try(out Engine e); var d = e.Run<int>(2);") >= 0);
        Assert.True(Use("var r = Engine.Create<int>(4);") >= 0);

        // A bare declaration, a constant read and an array of the type do not run the type's code.
        Assert.Equal(-1, Use("Engine e = Make();"));
        Assert.Equal(-1, Use("Engine e;"));
        Assert.Equal(-1, Use("Try(out Engine e);"));
        Assert.Equal(-1, Use("var d = Engine.MaxDepth;"));
        Assert.Equal(-1, Use("var a = new Engine[4];"));

        Assert.Equal(-1, Use("Assert.Contains(\"new Engine()\", File.ReadAllText(path));"));
        Assert.Equal(-1, Use("Assert.Equal(32, Marshal.SizeOf<Chimera.Core.Engine>());"));
        Assert.Equal(-1, Use("var t = typeof(Engine); var n = nameof(Engine);"));
        Assert.Equal(-1, Use("public sealed class Engine { }"));
    }

    [Fact]
    public void RuntimeUseRule_CountsOnlyNonSkippedTestBodies_AndHelpersThatTheyCall()
    {
        static string? Where(string code) => FeatureGapHonestAudit.FindRuntimeUseInTests(CSharpTokenizer.Tokenize(code), "Engine");

        Assert.Equal("A", Where("[Fact] public void A() { var e = new Engine(); }"));
        Assert.Equal("Make (helper called by A)",
            Where("private static Engine Make() => new Engine(2);\n[Fact] public void A() { var e = Make(); }"));

        // A skipped test, an unused helper and a field initialiser are not runtime evidence.
        Assert.Null(Where("[Fact(Skip = \"broken\")] public void A() { var e = new Engine(); }\n[Fact] public void B() { var x = 1; }"));
        Assert.Null(Where("private static Engine Make() => new Engine(2);\n[Fact] public void A() { var x = 1; }"));
        Assert.Null(Where("private static readonly Engine Shared = new Engine();\n[Fact] public void A() { var x = 1; }"));
        // One helper level only: a helper of a helper does not count.
        Assert.Null(Where("static Engine Inner() => new Engine();\nstatic object Outer() => Inner();\n[Fact] public void A() { var o = Outer(); }"));
    }

    [Fact]
    public void LiveRule_NeedsOneKeyTypeThatIsBothUsedByGodotAndTested_AndSkipsSharedAliasTargets()
    {
        var reports = FeatureGapHonestAudit.Run(FeatureGapHonestAudit.FindRepoRoot());

        foreach (HonestModuleReport r in reports.Where(r => r.Status == HonestStatus.Live))
        {
            Assert.True(r.WiredAndTestedKeyTypes.Count > 0, $"{r.Name} is LIVE, but no key type is both used by Godot and tested.");
        }
        // ContinuousVoxelSliders forwards Chimera.Core.Voxels.Voxel, which many modules use: it is not a key type of one module.
        Assert.DoesNotContain("Voxel", reports.Single(r => r.Name == "ContinuousVoxelSliders").KeyTypes);
        // VoxelFracture forwards VoxelMiningCrackMath, which MinecraftVoxel also uses: it is MinecraftVoxel's evidence only.
        Assert.DoesNotContain("VoxelMiningCrackMath", reports.Single(r => r.Name == "VoxelFracture").KeyTypes);
    }

    [Fact]
    public void TestMethodRule_IgnoresSkippedTests()
    {
        const string code = "[Fact(Skip = \"broken\")] public void A() { var e = new Engine(); }\n" +
                            "[Fact] public void B() { var x = 1; }";
        var methods = FeatureGapHonestAudit.TestMethods(CSharpTokenizer.Tokenize(code)).Select(m => m.Name).ToList();
        Assert.Equal(new[] { "B" }, methods);
    }

    // Review finding 2, as text: LIVE means wired and tested, not Law III done. A full WIRED status is follow-up work.
    private const string ReadoutOnlyNote =
        "Manual scan 2026-12-10 (not enforced by a test): 4 LIVE modules have no gameplay use in Godot. VerticalShaftNavigation: a field, start-up registration and a Command Chat readout; no player movement uses the router. GpuVoxelPipeline: one start-up call of SimdGreedyVoxelMesher on test data; the real chunk mesher does not use it. ProceduralMagicSliders: a Command Chat readout and the debug overlay. VoxelTexturing: a Command Chat readout and the debug overlay. Code inside #if blocks still counts as a code use.";

    /// <summary>Names the key types that two or more LIVE modules share as evidence (the audit matches type names).</summary>
    private static List<string> SharedEvidenceNotes(List<HonestModuleReport> reports)
    {
        var live = reports.Where(r => r.Status == HonestStatus.Live).ToList();
        var shared = live.SelectMany(r => r.WiredAndTestedKeyTypes.Select(t => (Type: t, r.Name)))
            .GroupBy(x => x.Type).Where(g => g.Count() > 1)
            .Select(g => $"{g.Key} is evidence for {string.Join(" and ", g.Select(x => x.Name))}").ToList();
        var sharedTypes = new HashSet<string>(shared.Select(n => n.Split(' ')[0]));
        // A LIVE module has its own evidence when at least one of its wired-and-tested key types is not shared.
        int own = live.Count(r => r.WiredAndTestedKeyTypes.Any(t => !sharedTypes.Contains(t)));
        var notes = new List<string>
        {
            $"{own} of {live.Count} LIVE modules have a wired-and-tested key type that no other LIVE module shares; " +
            $"{live.Count - own} rest only on shared key types.",
        };
        notes.AddRange(shared);
        notes.Add(ReadoutOnlyNote);
        return notes;
    }

    private static string ToStatusJson(List<HonestModuleReport> reports)
    {
        var options = new JsonSerializerOptions { WriteIndented = true };
        var doc = new
        {
            title = "Honest feature status (evidence-based)",
            rules = "LIVE = one key type has a code use in src/Chimera.Presentation.Godot/Scripts/ and a call in a non-skipped test. " +
                    "LIVE means wired and tested; it does not mean Law III done (a player-facing control or effect): a field, " +
                    "a start-up registration, a debug overlay or a Command Chat readout is a code use too. " +
                    "CORE-ONLY = key types + runtime test, but no key type that Godot uses and a test runs. UNTESTED = no runtime test. MISSING = no key type. " +
                    "Source: FeatureGapHonestAudit in src/Chimera.Tests/Telemetry/. The test compares only the status field; " +
                    "the evidence fields are for the reader and can be old.",
            notes = SharedEvidenceNotes(reports),
            summary = Enum.GetValues<HonestStatus>().Reverse().ToDictionary(FeatureGapHonestAudit.ToWire, s => reports.Count(r => r.Status == s)),
            modules = reports.Select(r => new
            {
                name = r.Name,
                status = FeatureGapHonestAudit.ToWire(r.Status),
                keyTypesUsedByGodot = $"{r.ConsumedKeyTypes.Count}/{r.KeyTypes.Count}",
                keyTypesUsedByGodotAndTested = r.WiredAndTestedKeyTypes,
                godotConsumer = r.ConsumerEvidence,
                runtimeTest = r.RuntimeTestEvidence,
                missingEvidence = r.MissingEvidence.Length == 0 ? null : r.MissingEvidence,
            }),
        };
        return JsonSerializer.Serialize(doc, options);
    }
}
