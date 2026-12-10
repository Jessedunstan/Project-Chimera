using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using Token = Chimera.Tests.Telemetry.CSharpTokenizer.Token;

namespace Chimera.Tests.Telemetry;

/// <summary>
/// The honest status of one staging module. Rank order: LIVE &gt; CORE-ONLY &gt; UNTESTED &gt; MISSING.
/// </summary>
internal enum HonestStatus
{
    Missing = 0,
    Untested = 1,
    CoreOnly = 2,
    Live = 3,
}

internal sealed record HonestModuleReport(
    string Name,
    HonestStatus Status,
    IReadOnlyList<string> KeyTypes,
    IReadOnlyList<string> ConsumedKeyTypes,
    IReadOnlyList<string> WiredAndTestedKeyTypes,
    string? ConsumerEvidence,
    string? RuntimeTestEvidence,
    string MissingEvidence);

/// <summary>
/// Decides the honest status of each module in docs/FEATURE_GAP_MANIFEST.json from the real source tree.
/// The old PowerShell audit (scripts/audit_feature_gaps.ps1) marks a module LIVE when a file name of the module
/// occurs as text anywhere in MainWorld*.cs. This audit asks for evidence instead:
/// (a) key types: the classes and structs that the module declares in its own non-test, non-scene source files;
/// (b) a Godot consumer: a file under src/Chimera.Presentation.Godot/Scripts/ that uses a key type in code
///     (not in a comment, not in a string, not its own declaration);
/// (c) a runtime test: a non-skipped [Fact] or [Theory] file in src/Chimera.Tests, or a compiled test file of the
///     module's own test project, whose body (or a helper that the body calls, one level) constructs a key type
///     ("new T(...)"), invokes a static member ("T.M(...)"), or declares a variable of it and invokes a member of
///     that variable. A skipped test, a field initialiser, a constant read or a name in a string does not count.
/// Status: LIVE = a + b + c for the same key type. CORE-ONLY = a + c. UNTESTED = a without c. MISSING = no key type.
/// A type-forward alias counts as a key type only when no other module declares, forwards or uses the target.
/// </summary>
internal static class FeatureGapHonestAudit
{
    private static readonly string[] DeclarationKeywords = { "class", "struct", "record", "interface", "enum", "delegate" };

    public static string FindRepoRoot()
    {
        string? dir = AppContext.BaseDirectory;
        while (dir != null && !File.Exists(Path.Combine(dir, "Chimera.sln")))
        {
            dir = Directory.GetParent(dir)?.FullName;
        }
        return dir ?? throw new DirectoryNotFoundException(
            $"Cannot find Chimera.sln above '{AppContext.BaseDirectory}'. Run the tests from inside the repository.");
    }

    /// <summary>Returns the module names from docs/FEATURE_GAP_MANIFEST.json (all three lists).</summary>
    public static List<string> ReadManifestModuleNames(string repoRoot)
    {
        string path = Path.Combine(repoRoot, "docs", "FEATURE_GAP_MANIFEST.json");
        using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(path));
        var names = new List<string>();
        foreach (string list in new[] { "liveModules", "partialGhostGaps", "stagedOnlyModules" })
        {
            if (!doc.RootElement.TryGetProperty(list, out JsonElement arr)) continue;
            foreach (JsonElement m in arr.EnumerateArray())
            {
                names.Add(m.GetProperty("name").GetString()!);
            }
        }
        names.Sort(StringComparer.Ordinal);
        return names;
    }

    public static List<HonestModuleReport> Run(string repoRoot)
    {
        var godotFiles = LoadFiles(Path.Combine(repoRoot, "src", "Chimera.Presentation.Godot", "Scripts"));
        var coreTestFiles = LoadFiles(Path.Combine(repoRoot, "src", "Chimera.Tests"))
            .Where(f => IsRunnableTestFile(f.Tokens))
            .ToList();

        // The kind (class, struct, enum ...) of each type that Chimera.Core declares, to resolve type-forward aliases.
        var coreKinds = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (SourceFile f in LoadFiles(Path.Combine(repoRoot, "src", "Chimera.Core")))
        {
            foreach ((string keyword, string name) in Declarations(f.Tokens)) coreKinds.TryAdd(name, keyword);
        }

        // The identifiers of each module's own non-test, non-scene code: an alias target that another module also
        // declares, forwards or uses is a shared type (for example Chimera.Core.Voxels.Voxel), not a key type of one module.
        var modules = ReadManifestModuleNames(repoRoot);
        var moduleIdentifiers = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        foreach (string module in modules)
        {
            string dir = Path.Combine(repoRoot, "src", "Staging", module);
            var ids = new HashSet<string>(StringComparer.Ordinal);
            if (Directory.Exists(dir))
            {
                foreach (SourceFile f in LoadFiles(dir).Where(f => !IsTestOrSceneFile(f))) ids.UnionWith(f.Identifiers);
            }
            moduleIdentifiers[module] = ids;
        }

        var reports = new List<HonestModuleReport>();
        foreach (string module in modules)
        {
            string moduleDir = Path.Combine(repoRoot, "src", "Staging", module);
            var otherModulesUse = new HashSet<string>(StringComparer.Ordinal);
            foreach ((string other, HashSet<string> ids) in moduleIdentifiers)
            {
                if (other != module) otherModulesUse.UnionWith(ids);
            }
            reports.Add(AuditModule(repoRoot, module, moduleDir, godotFiles, coreTestFiles, coreKinds, otherModulesUse));
        }
        return reports;
    }

    private static HonestModuleReport AuditModule(
        string repoRoot,
        string module,
        string moduleDir,
        List<SourceFile> godotFiles,
        List<SourceFile> coreTestFiles,
        Dictionary<string, string> coreKinds,
        HashSet<string> otherModulesUse)
    {
        var moduleFiles = Directory.Exists(moduleDir) ? LoadFiles(moduleDir) : new List<SourceFile>();

        // (a) Key types: classes, structs and records of the module's own non-test, non-scene source files.
        var keyTypes = new SortedSet<string>(StringComparer.Ordinal);
        var aliasTargets = new List<(string Namespace, string Name)>();
        foreach (SourceFile f in moduleFiles)
        {
            if (IsTestOrSceneFile(f)) continue;
            foreach ((string keyword, string name) in Declarations(f.Tokens))
            {
                if (keyword is "class" or "struct" or "record") keyTypes.Add(name);
            }
            aliasTargets.AddRange(UsingAliasTargets(f.Tokens));
        }
        // A promoted module keeps type-forward aliases ("global using X = Chimera.Core.A.X;"): follow them to Core.
        // Only the targets in the module's home namespace (the most common one) count; a forward of a shared type
        // such as Chimera.Core.Voxels.ChunkCoord is not a key type of the module.
        string? home = aliasTargets.GroupBy(t => t.Namespace).OrderByDescending(g => g.Count()).ThenBy(g => g.Key, StringComparer.Ordinal)
            .Select(g => g.Key).FirstOrDefault();
        foreach ((string ns, string target) in aliasTargets)
        {
            if (ns == home && !otherModulesUse.Contains(target) && coreKinds.TryGetValue(target, out string? kind) && kind is "class" or "struct" or "record") keyTypes.Add(target);
        }

        if (keyTypes.Count == 0)
        {
            return new HonestModuleReport(module, HonestStatus.Missing, Array.Empty<string>(), Array.Empty<string>(), Array.Empty<string>(), null, null,
                "no key type: the module folder declares no class or struct outside tests and scenes");
        }

        // (b) Godot consumer: the first file that uses each key type in code.
        var consumerOf = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (SourceFile f in godotFiles)
        {
            foreach (string type in keyTypes)
            {
                if (consumerOf.ContainsKey(type) || !f.Identifiers.Contains(type) || f.Declared.Contains(type)) continue;
                if (HasCodeReference(f.Tokens, type)) consumerOf[type] = Relative(repoRoot, f.Path);
            }
        }

        // (c) Runtime test: the first test of each key type, in Chimera.Tests first, then in the module's own compiled tests.
        var moduleTestFiles = moduleFiles
            .Where(f => IsRunnableTestFile(f.Tokens) && IsCompiledByAnXunitProject(f.Path, moduleDir))
            .ToList();
        // A staging test project can compile the source of this module with Compile Include="..\<Module>\*.cs".
        // Its tests then test this module too (example: MagicSliders compiles ProceduralMagicSliders).
        foreach (string hostDir in HostTestProjectDirs(repoRoot, module))
        {
            moduleTestFiles.AddRange(LoadFiles(hostDir).Where(f => IsRunnableTestFile(f.Tokens) && IsCompiledByAnXunitProject(f.Path, hostDir)));
        }
        var testOf = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (SourceFile f in coreTestFiles.Concat(moduleTestFiles))
        {
            foreach (string type in keyTypes)
            {
                if (testOf.ContainsKey(type) || !f.Identifiers.Contains(type) || f.Declared.Contains(type)) continue;
                string? method = FindRuntimeUseInTests(f.Tokens, type);
                if (method == null) continue;
                testOf[type] = $"{Relative(repoRoot, f.Path)}::{method}";
            }
        }

        // Evidence: LIVE needs one key type that is both used by Godot and tested at runtime (not two different types).
        var wiredAndTested = consumerOf.Keys.Where(testOf.ContainsKey).ToList();
        string? consumerType = wiredAndTested.FirstOrDefault() ?? consumerOf.Keys.FirstOrDefault();
        string? testType = wiredAndTested.FirstOrDefault() ?? testOf.Keys.FirstOrDefault();
        string? consumerEvidence = consumerType == null ? null : $"{consumerOf[consumerType]} uses {consumerType}";
        string? runtimeEvidence = testType == null ? null : $"{testOf[testType]} uses {testType}";

        HonestStatus status;
        string missing;
        if (runtimeEvidence == null)
        {
            status = HonestStatus.Untested;
            missing = consumerEvidence == null
                ? "no runtime test and no Godot consumer of any key type"
                : "no runtime test that constructs or calls a key type";
        }
        else if (consumerEvidence == null)
        {
            status = HonestStatus.CoreOnly;
            missing = "no code reference to any key type in src/Chimera.Presentation.Godot/Scripts/";
        }
        else if (wiredAndTested.Count == 0)
        {
            status = HonestStatus.CoreOnly;
            missing = "Godot uses one key type and a test runs another: no key type is both used by Godot and tested";
        }
        else
        {
            status = HonestStatus.Live;
            missing = "";
        }

        return new HonestModuleReport(module, status, keyTypes.ToList(), consumerOf.Keys.ToList(), wiredAndTested,
            consumerEvidence, runtimeEvidence, missing);
    }

    // ---------------------------------------------------------------- token rules

    /// <summary>A code reference: the identifier occurs as a token, but not as its own declaration and not in nameof(...).</summary>
    public static bool HasCodeReference(List<Token> tokens, string type)
    {
        for (int i = 0; i < tokens.Count; i++)
        {
            if (!tokens[i].IsIdentifier || tokens[i].Text != type) continue;
            if (i > 0 && Array.IndexOf(DeclarationKeywords, tokens[i - 1].Text) >= 0) continue;
            if (i > 1 && tokens[i - 1].Text == "(" && tokens[i - 2].Text == "nameof") continue;
            return true;
        }
        return false;
    }

    /// <summary>
    /// Returns where a non-skipped test uses the type at runtime: the test name, or "Helper (helper called by Test)", or null.
    /// Only the body of a non-skipped [Fact]/[Theory] counts, and the body of a method of the same file that such a
    /// test calls by name (one level: a helper of a helper does not count). Field initialisers and unused helpers do not count.
    /// </summary>
    public static string? FindRuntimeUseInTests(List<Token> tokens, string type)
    {
        var tests = TestMethods(tokens).ToList();
        foreach ((string name, int start, int end) in tests)
        {
            if (FindRuntimeUse(tokens, type, start, end) >= 0) return name;
        }
        var helpers = MethodBodies(tokens);
        foreach ((string name, int start, int end) in tests)
        {
            for (int k = start; k < end; k++)
            {
                if (!tokens[k].IsIdentifier || tokens[k + 1].Text != "(" || (k > 0 && tokens[k - 1].Text == ".")) continue;
                if (!helpers.TryGetValue(tokens[k].Text, out var spans)) continue;
                foreach ((int hs, int he) in spans)
                {
                    if (FindRuntimeUse(tokens, type, hs, he) >= 0) return $"{tokens[k].Text} (helper called by {name})";
                }
            }
        }
        return null;
    }

    /// <summary>Returns the token index of a runtime use of the type in the whole token list, or -1. See the range overload.</summary>
    public static int FindRuntimeUse(List<Token> tokens, string type) => FindRuntimeUse(tokens, type, 0, tokens.Count - 1);

    /// <summary>
    /// Returns the token index of a runtime use of the type between start and end (inclusive), or -1.
    /// Runtime use is a call: "new T(...)" or "new T { ... }", a static member invocation "T.M(...)", or a variable
    /// declared as T ("T x =", "T x;", "out T x") that the same range then invokes a member of ("x.M(...)").
    /// A bare declaration, a constant or field read ("T.Max"), an array "new T[n]", typeof(T), nameof(T) and
    /// generic arguments only (for example Marshal.SizeOf&lt;T&gt;()) are not runtime use.
    /// </summary>
    public static int FindRuntimeUse(List<Token> tokens, string type, int start, int end)
    {
        end = Math.Min(end, tokens.Count - 1);
        for (int i = Math.Max(start, 0); i <= end; i++)
        {
            if (!tokens[i].IsIdentifier || tokens[i].Text != type) continue;
            // Step back over a namespace qualifier ("new Chimera.Core.Foo.T(") to the token before the full name.
            int q = i;
            while (q > 1 && tokens[q - 1].Text == "." && tokens[q - 2].IsIdentifier) q -= 2;
            string prev = q > 0 ? tokens[q - 1].Text : "";
            if (Array.IndexOf(DeclarationKeywords, prev) >= 0) continue;
            if (prev == "(" && q > 1 && (tokens[q - 2].Text == "typeof" || tokens[q - 2].Text == "nameof")) continue;

            string next = i + 1 <= end ? tokens[i + 1].Text : "";
            if (prev == "new" && next is "(" or "{") return i;
            if (next == "." && IsInvocationAt(tokens, i + 2, end)) return i;

            int j = i + 1;
            if (next == "[" && j + 1 <= end && tokens[j + 1].Text == "]") j += 2; // T[] x
            if (j + 1 <= end && tokens[j].IsIdentifier)
            {
                string after = tokens[j + 1].Text;
                if (after is "=" or ";" || (prev == "out" && after is ")" or ","))
                {
                    string variable = tokens[j].Text;
                    for (int m = j + 2; m + 1 <= end; m++)
                    {
                        if (tokens[m].Text == variable && tokens[m - 1].Text != "." && tokens[m + 1].Text == "." && IsInvocationAt(tokens, m + 2, end)) return i;
                    }
                }
            }
        }
        return -1;
    }

    /// <summary>True when tokens[k] is a member name followed by an argument list: "M(" or "M&lt;A, B&gt;(".</summary>
    private static bool IsInvocationAt(List<Token> tokens, int k, int end)
    {
        if (k > end || !tokens[k].IsIdentifier) return false;
        k++;
        if (k <= end && tokens[k].Text == "<")
        {
            int depth = 0;
            for (; k <= end; k++)
            {
                if (tokens[k].Text == "<") depth++;
                else if (tokens[k].Text == ">" && --depth == 0) break;
                else if (tokens[k].Text is ";" or "{" or "}") return false;
            }
            k++;
        }
        return k <= end && tokens[k].Text == "(";
    }

    private static readonly HashSet<string> NotAReturnType = new(StringComparer.Ordinal)
    {
        "new", "return", "await", "throw", "yield", "in", "is", "as", "case", "when", "else", "using", "lock", "fixed", "sizeof",
    };

    /// <summary>The method bodies of a file by method name: "Type Name(...) { ... }" or "Type Name(...) => ...;".</summary>
    private static Dictionary<string, List<(int Start, int End)>> MethodBodies(List<Token> tokens)
    {
        var bodies = new Dictionary<string, List<(int Start, int End)>>(StringComparer.Ordinal);
        for (int i = 1; i + 1 < tokens.Count; i++)
        {
            if (!tokens[i].IsIdentifier || tokens[i + 1].Text != "(") continue;
            Token before = tokens[i - 1];
            if (!(before.IsIdentifier || before.Text is ">" or "]" or "?") || NotAReturnType.Contains(before.Text)) continue;
            int p = i + 1, paren = 0;
            for (; p < tokens.Count; p++)
            {
                if (tokens[p].Text == "(") paren++;
                else if (tokens[p].Text == ")" && --paren == 0) break;
            }
            int b = p + 1;
            if (b >= tokens.Count) break;
            int e = b;
            if (tokens[b].Text == "{")
            {
                int braces = 0;
                for (; e < tokens.Count; e++)
                {
                    if (tokens[e].Text == "{") braces++;
                    else if (tokens[e].Text == "}" && --braces == 0) break;
                }
            }
            else if (tokens[b].Text == "=>")
            {
                while (e < tokens.Count && tokens[e].Text != ";") e++;
            }
            else continue;
            if (!bodies.TryGetValue(tokens[i].Text, out var list)) bodies[tokens[i].Text] = list = new List<(int Start, int End)>();
            list.Add((b, Math.Min(e, tokens.Count - 1)));
        }
        return bodies;
    }

    /// <summary>Lists the non-skipped [Fact]/[Theory] methods: name and the token range of the body.</summary>
    public static IEnumerable<(string Name, int Start, int End)> TestMethods(List<Token> tokens)
    {
        for (int i = 0; i + 1 < tokens.Count; i++)
        {
            if (tokens[i].Text != "[" || !IsTestAttributeAt(tokens, i + 1)) continue;

            // Read the attribute list to its closing bracket; a "Skip" argument removes the test from the run.
            int depth = 0;
            bool skipped = false;
            int k = i;
            for (; k < tokens.Count; k++)
            {
                if (tokens[k].Text == "[") depth++;
                else if (tokens[k].Text == "]" && --depth == 0) break;
                else if (tokens[k].Text == "Skip") skipped = true;
            }
            // Further attribute lists ([InlineData(...)], [Trait(...)] ...), then the method header up to the parameter list.
            int p = k + 1;
            while (p < tokens.Count && tokens[p].Text == "[")
            {
                int d = 0;
                for (; p < tokens.Count; p++)
                {
                    if (tokens[p].Text == "[") d++;
                    else if (tokens[p].Text == "]" && --d == 0) break;
                }
                p++;
            }
            while (p < tokens.Count && tokens[p].Text != "(") p++;
            if (p >= tokens.Count) yield break;
            string name = tokens[p - 1].Text;
            // Skip the parameter list.
            int paren = 0;
            for (; p < tokens.Count; p++)
            {
                if (tokens[p].Text == "(") paren++;
                else if (tokens[p].Text == ")" && --paren == 0) break;
            }
            int bodyStart = p + 1;
            if (bodyStart >= tokens.Count) yield break;
            int bodyEnd = bodyStart;
            if (tokens[bodyStart].Text == "{")
            {
                int braces = 0;
                for (bodyEnd = bodyStart; bodyEnd < tokens.Count; bodyEnd++)
                {
                    if (tokens[bodyEnd].Text == "{") braces++;
                    else if (tokens[bodyEnd].Text == "}" && --braces == 0) break;
                }
            }
            else
            {
                while (bodyEnd < tokens.Count && tokens[bodyEnd].Text != ";") bodyEnd++;
            }
            if (!skipped) yield return (name, bodyStart, bodyEnd);
            i = bodyEnd;
        }
    }

    private static bool IsTestAttributeAt(List<Token> tokens, int i)
    {
        // [Fact], [Theory], [Xunit.Fact], [Fact(Skip = "...")]
        if (i + 2 < tokens.Count && tokens[i].Text == "Xunit" && tokens[i + 1].Text == ".") i += 2;
        return i < tokens.Count && tokens[i].Text is "Fact" or "Theory" or "FactAttribute" or "TheoryAttribute";
    }

    private static bool IsRunnableTestFile(List<Token> tokens) => TestMethods(tokens).Any();

    private static IEnumerable<(string Keyword, string Name)> Declarations(List<Token> tokens)
    {
        for (int i = 0; i + 1 < tokens.Count; i++)
        {
            string kw = tokens[i].Text;
            if (Array.IndexOf(DeclarationKeywords, kw) < 0) continue;
            int j = i + 1;
            // "record struct X", "record class X"
            if (kw == "record" && (tokens[j].Text == "struct" || tokens[j].Text == "class")) j++;
            if (j < tokens.Count && tokens[j].IsIdentifier && Array.IndexOf(DeclarationKeywords, tokens[j].Text) < 0)
            {
                // A delegate declaration names its return type first; the type name is the identifier before "(".
                if (kw == "delegate") continue;
                yield return (kw, tokens[j].Text);
            }
        }
    }

    /// <summary>Returns the namespace and the last name of each "using Alias = A.B.Target;" directive.</summary>
    private static IEnumerable<(string Namespace, string Name)> UsingAliasTargets(List<Token> tokens)
    {
        for (int i = 0; i + 3 < tokens.Count; i++)
        {
            if (tokens[i].Text != "using" || !tokens[i + 1].IsIdentifier || tokens[i + 2].Text != "=") continue;
            int j = i + 3;
            var parts = new List<string>();
            while (j < tokens.Count && tokens[j].Text != ";")
            {
                if (tokens[j].IsIdentifier) parts.Add(tokens[j].Text);
                j++;
            }
            if (parts.Count > 1) yield return (string.Join('.', parts.Take(parts.Count - 1)), parts[^1]);
            i = j;
        }
    }

    private static HashSet<string> DeclaredNames(List<Token> tokens)
        => new(Declarations(tokens).Select(d => d.Name), StringComparer.Ordinal);

    // ---------------------------------------------------------------- files and projects

    private sealed record SourceFile(string Path, List<Token> Tokens)
    {
        public HashSet<string> Identifiers { get; } = new(Tokens.Where(t => t.IsIdentifier).Select(t => t.Text), StringComparer.Ordinal);
        public HashSet<string> Declared { get; } = DeclaredNames(Tokens);
    }

    private static List<SourceFile> LoadFiles(string dir)
    {
        if (!Directory.Exists(dir)) return new List<SourceFile>();
        return Directory.EnumerateFiles(dir, "*.cs", SearchOption.AllDirectories)
            .Where(p => !IsBuildOutput(p))
            .OrderBy(p => p, StringComparer.Ordinal)
            .Select(p => new SourceFile(p, CSharpTokenizer.Tokenize(File.ReadAllText(p))))
            .ToList();
    }

    private static bool IsBuildOutput(string path)
    {
        string p = path.Replace('\\', '/');
        return p.Contains("/obj/") || p.Contains("/bin/") || p.Contains("/.godot/");
    }

    private static bool IsTestOrSceneFile(SourceFile f)
    {
        string p = f.Path.Replace('\\', '/');
        string name = Path.GetFileNameWithoutExtension(p);
        return p.Contains("/Tests/") || p.Contains("/Scenes/") || name.EndsWith("Tests", StringComparison.Ordinal)
               || name.EndsWith("ProvingGround", StringComparison.Ordinal) || IsRunnableTestFile(f.Tokens);
    }

    /// <summary>
    /// True when a .csproj in the folder of the file (or a parent folder up to the module folder) references xunit
    /// and does not exclude the file with a Compile Remove pattern.
    /// </summary>
    private static bool IsCompiledByAnXunitProject(string filePath, string moduleDir)
    {
        string? dir = Path.GetDirectoryName(filePath);
        string root = Path.GetFullPath(moduleDir);
        while (dir != null && Path.GetFullPath(dir).Length >= root.Length)
        {
            foreach (string proj in Directory.GetFiles(dir, "*.csproj"))
            {
                string xml = File.ReadAllText(proj);
                if (!xml.Contains("\"xunit\"", StringComparison.Ordinal)) continue;
                string rel = Path.GetRelativePath(dir, filePath).Replace('\\', '/');
                bool removed = Regex.Matches(xml, "Compile Remove=\"([^\"]+)\"")
                    .Any(m => GlobMatches(m.Groups[1].Value.Replace('\\', '/'), rel));
                return !removed;
            }
            dir = Path.GetDirectoryName(dir);
        }
        return false;
    }

    private static IEnumerable<string> HostTestProjectDirs(string repoRoot, string module)
    {
        string marker = $"Compile Include=\"..\\{module}\\";
        foreach (string proj in Directory.EnumerateFiles(Path.Combine(repoRoot, "src", "Staging"), "*.csproj", SearchOption.AllDirectories))
        {
            string xml = File.ReadAllText(proj).Replace('/', '\\');
            if (xml.Contains(marker, StringComparison.Ordinal) && xml.Contains("\"xunit\"", StringComparison.Ordinal))
            {
                yield return Path.GetDirectoryName(proj)!;
            }
        }
    }

    private static bool GlobMatches(string glob, string relativePath)
    {
        string pattern = "^" + Regex.Escape(glob)
            .Replace(@"\*\*/", "(.*/)?")
            .Replace(@"\*\*", ".*")
            .Replace(@"\*", "[^/]*") + "$";
        return Regex.IsMatch(relativePath, pattern);
    }

    private static string Relative(string repoRoot, string path) => Path.GetRelativePath(repoRoot, path).Replace('\\', '/');

    // ---------------------------------------------------------------- status names

    public static string ToWire(HonestStatus s) => s switch
    {
        HonestStatus.Live => "LIVE",
        HonestStatus.CoreOnly => "CORE-ONLY",
        HonestStatus.Untested => "UNTESTED",
        _ => "MISSING",
    };

    public static HonestStatus FromWire(string s) => s switch
    {
        "LIVE" => HonestStatus.Live,
        "CORE-ONLY" => HonestStatus.CoreOnly,
        "UNTESTED" => HonestStatus.Untested,
        "MISSING" => HonestStatus.Missing,
        _ => throw new FormatException($"Unknown honest status '{s}'. Use LIVE, CORE-ONLY, UNTESTED or MISSING."),
    };
}
