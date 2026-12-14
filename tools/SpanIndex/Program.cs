// SpanIndex: Roslyn-exact span partitioner + hostile grader for extractor scripts.
// Workers may CALL index/query/read/refs/coverage; only the Commander calls inject/grade/challenge/verify.
using System.Text;
using System.Text.Json;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

record Member(string Kind, string Name, string Container, int Start, int End);
record Rng(int start, int end);

static class P
{
    static readonly JsonSerializerOptions J = new() { WriteIndented = true };

    static int Main(string[] a)
    {
        try
        {
            if (a.Length < 2) return Usage();
            switch (a[0])
            {
                case "index": return Index(a[1]);
                case "query": return Query(a[1], Opt(a, "--ident"), Opt(a, "--name"), Opt(a, "--kind"));
                case "read": return Read(a[1], a[2]);
                case "refs": return Refs(a[1], a[2]);
                case "coverage": return Coverage(a[1], a[2]);
                case "inject": return Inject(a[1], a[2], a[3], int.Parse(a[4]), int.Parse(a[5]));
                case "grade": return Grade(a[1], a[2], a[3], Opt(a, "--ident"));
                case "challenge": return Challenge(a[1], int.Parse(a[2]), int.Parse(a[3]));
                case "verify": return Verify(a[1], a[2], int.Parse(a[3]), int.Parse(a[4]));
            }
            return Usage();
        }
        catch (Exception e) { Console.Error.WriteLine("ERROR " + e.Message); return 3; }
    }

    static int Usage()
    {
        Console.WriteLine("worker: index <f> | query <f> [--ident X] [--name REGEX] [--kind K] | read <f> <member> | refs <dir> <ident> | coverage <f> <ranges.json>");
        Console.WriteLine("commander-only: inject <f> <outCopy> <manifest> <seed> <n> | grade <copy> <manifest> <ranges.json> [--ident X] | challenge <f> <seed> <n> | verify <f> <name> <start> <end>");
        return 2;
    }

    static string? Opt(string[] a, string k) { var i = Array.IndexOf(a, k); return i >= 0 && i + 1 < a.Length ? a[i + 1] : null; }

    static (SyntaxTree tree, SourceText text) Load(string f)
    {
        var t = CSharpSyntaxTree.ParseText(File.ReadAllText(f), new CSharpParseOptions(preprocessorSymbols: Array.Empty<string>()));
        return (t, t.GetText());
    }

    static bool IsLeaf(MemberDeclarationSyntax m) =>
        m is BaseMethodDeclarationSyntax or BasePropertyDeclarationSyntax or BaseFieldDeclarationSyntax
          or EnumDeclarationSyntax or DelegateDeclarationSyntax or GlobalStatementSyntax;

    static string NameOf(MemberDeclarationSyntax m) => m switch
    {
        MethodDeclarationSyntax x => x.Identifier.Text,
        ConstructorDeclarationSyntax x => x.Identifier.Text,
        DestructorDeclarationSyntax x => "~" + x.Identifier.Text,
        PropertyDeclarationSyntax x => x.Identifier.Text,
        EventDeclarationSyntax x => x.Identifier.Text,
        IndexerDeclarationSyntax => "this[]",
        OperatorDeclarationSyntax x => "operator" + x.OperatorToken.Text,
        ConversionOperatorDeclarationSyntax x => "operator " + x.Type,
        FieldDeclarationSyntax x => string.Join(",", x.Declaration.Variables.Select(v => v.Identifier.Text)),
        EventFieldDeclarationSyntax x => string.Join(",", x.Declaration.Variables.Select(v => v.Identifier.Text)),
        EnumDeclarationSyntax x => x.Identifier.Text,
        DelegateDeclarationSyntax x => x.Identifier.Text,
        BaseTypeDeclarationSyntax x => x.Identifier.Text,
        _ => m.Kind().ToString()
    };

    // 1-based inclusive line range; blank lines from leading/trailing trivia are trimmed.
    static (int, int) Lines(SourceText txt, SyntaxNode n)
    {
        var sp = n.FullSpan;
        int s = txt.Lines.GetLineFromPosition(sp.Start).LineNumber;
        int e = txt.Lines.GetLineFromPosition(Math.Max(sp.Start, sp.End - 1)).LineNumber;
        while (s < e && string.IsNullOrWhiteSpace(txt.Lines[s].ToString())) s++;
        while (e > s && string.IsNullOrWhiteSpace(txt.Lines[e].ToString())) e--;
        return (s + 1, e + 1);
    }

    static List<(Member m, SyntaxNode? node, string text)> Members(SyntaxTree t, SourceText txt)
    {
        var res = new List<(Member, SyntaxNode?, string)>();
        void Walk(SyntaxNode parent, string container)
        {
            foreach (var m in parent.ChildNodes().OfType<MemberDeclarationSyntax>())
            {
                if (m is BaseNamespaceDeclarationSyntax ns) { Walk(ns, ns.Name.ToString()); continue; }
                if (m is TypeDeclarationSyntax td) { Walk(td, container + (container == "" ? "" : ".") + td.Identifier.Text); continue; }
                if (IsLeaf(m))
                {
                    var (s, e) = Lines(txt, m);
                    res.Add((new Member(m.Kind().ToString().Replace("Declaration", ""), NameOf(m), container, s, e), m, ""));
                }
            }
        }
        Walk(t.GetRoot(), "");
        // Inactive #if regions are invisible to the parser: surface them explicitly so nothing is silently unindexed.
        foreach (var tr in t.GetRoot().DescendantTrivia().Where(x => x.IsKind(SyntaxKind.DisabledTextTrivia)))
        {
            int s = txt.Lines.GetLineFromPosition(tr.Span.Start).LineNumber + 1;
            int e = txt.Lines.GetLineFromPosition(Math.Max(tr.Span.Start, tr.Span.End - 1)).LineNumber + 1;
            while (e > s && string.IsNullOrWhiteSpace(txt.Lines[e - 1].ToString())) e--;
            if (res.Any(r => r.Item2 != null && txt.Lines.GetLineFromPosition(r.Item2.Span.Start).LineNumber + 1 <= s && e <= txt.Lines.GetLineFromPosition(r.Item2.Span.End - 1).LineNumber + 1)) continue;
            if (s > 1 && txt.Lines[s - 2].ToString().TrimStart().StartsWith("#")) s--;
            if (e < txt.Lines.Count && txt.Lines[e].ToString().TrimStart().StartsWith("#")) e++;
            res.Add((new Member("InactiveRegion", "#if-inactive", "", s, e), null, tr.ToString()));
        }
        return res;
    }

    static int Index(string f)
    {
        var (t, txt) = Load(f);
        var ms = Members(t, txt);
        int total = txt.Lines.Count;
        var owner = new int[total + 2];
        for (int i = 0; i < ms.Count; i++) for (int l = ms[i].m.Start; l <= ms[i].m.End; l++) owner[l] = i + 1;
        var segs = new List<object>();
        int cur = -1, st = 1;
        for (int l = 1; l <= total + 1; l++)
        {
            int o = l <= total ? owner[l] : -2;
            if (o != cur && cur != -1)
            {
                if (cur == 0) segs.Add(new { kind = "structure", start = st, end = l - 1 });
                else { var m = ms[cur - 1].m; segs.Add(new { kind = m.Kind, name = m.Name, container = m.Container, start = st, end = l - 1 }); }
            }
            if (o != cur) { cur = o; st = l; }
        }
        Console.WriteLine(JsonSerializer.Serialize(new { file = f, lines = total, memberCount = ms.Count, partition = segs }, J));
        return 0;
    }

    static List<(Member m, SyntaxNode? n, string text)> Filter(string f, string? ident, string? name, string? kind)
    {
        var (t, txt) = Load(f);
        var ms = Members(t, txt).AsEnumerable();
        if (ident != null) ms = ms.Where(x => x.node != null ? x.node.DescendantTokens().Any(k => k.IsKind(SyntaxKind.IdentifierToken) && k.Text == ident) : System.Text.RegularExpressions.Regex.IsMatch(x.text, @"\b" + System.Text.RegularExpressions.Regex.Escape(ident) + @"\b"));
        if (name != null) { var rx = new System.Text.RegularExpressions.Regex(name); ms = ms.Where(x => rx.IsMatch(x.m.Name)); }
        if (kind != null) ms = ms.Where(x => x.m.Kind.Equals(kind, StringComparison.OrdinalIgnoreCase));
        return ms.ToList();
    }

    static int Query(string f, string? ident, string? name, string? kind)
    {
        var r = Filter(f, ident, name, kind);
        Console.WriteLine(JsonSerializer.Serialize(new { ranges = r.Select(x => new { start = x.m.Start, end = x.m.End, why = x.m.Container + "." + x.m.Name }) }, J));
        return 0;
    }

    static int Read(string f, string member)
    {
        var (t, txt) = Load(f);
        var hits = Members(t, txt).Where(x => x.m.Name == member).ToList();
        if (hits.Count == 0) { Console.WriteLine($"[SYMBOL] NOT FOUND {member}; run: index {f}"); return 2; }
        var lines = File.ReadAllLines(f);
        foreach (var (m, _, _) in hits)
        {
            Console.WriteLine($"[SYMBOL] {f}:{m.Start}-{m.End} {m.Container}.{m.Name} ({m.Kind})");
            for (int l = m.Start; l <= m.End; l++) Console.WriteLine($"{l,5}: {lines[l - 1]}");
        }
        return 0;
    }

    static int Refs(string dir, string ident)
    {
        foreach (var f in Directory.EnumerateFiles(dir, "*.cs", SearchOption.AllDirectories)
                     .Where(p => !p.Contains("\\obj\\") && !p.Contains("\\bin\\")))
        {
            var (t, txt) = Load(f);
            foreach (var (m, n, tx) in Filter(f, ident, null, null))
                Console.WriteLine($"{f}:{m.Start}-{m.End} {m.Container}.{m.Name}");
        }
        return 0;
    }

    static List<Rng> LoadRanges(string p)
    {
        using var d = JsonDocument.Parse(File.ReadAllText(p));
        return d.RootElement.GetProperty("ranges").EnumerateArray()
            .Select(e => new Rng(e.GetProperty("start").GetInt32(), e.GetProperty("end").GetInt32())).ToList();
    }

    static bool Covers(List<Rng> rs, int s, int e)
    {
        for (int l = s; l <= e; l++) if (!rs.Any(r => r.start <= l && l <= r.end)) return false;
        return true;
    }

    static int Coverage(string f, string rangesJson)
    {
        var (t, txt) = Load(f);
        var rs = LoadRanges(rangesJson);
        var ms = Members(t, txt);
        var un = ms.Where(x => !Covers(rs, x.m.Start, x.m.End)).Select(x => $"UNCLAIMED {x.m.Start}-{x.m.End} {x.m.Container}.{x.m.Name}").ToList();
        Console.WriteLine($"[COVERAGE] members={ms.Count} claimed={ms.Count - un.Count} unclaimed={un.Count}");
        foreach (var u in un.Take(80)) Console.WriteLine(u);
        return 0;
    }

    // ---------- Commander-only ----------
    static string[] Shapes(string id, string ident, int n) => n switch
    {
        0 => new[] { $"    internal static int Sentinel_{id}() => {ident}.GetHashCode();" },
        1 => new[] { $"    internal static string Sentinel_{id}()", "    {", $"        var {ident} = \"{{ }} {{{{ }}}} //\";", $"        return {ident};", "    }" },
        2 => new[] { $"    internal static int Sentinel_{id}()", "    {", $"        int Local_{id}(int q) {{ int {ident} = q; return {ident} + 1; }}", $"        return Local_{id}(2);", "    }" },
        3 => new[] { $"    [System.Obsolete(\"{id}\")]", $"    internal static int Sentinel_{id} {{ get {{ int {ident} = 3; return {ident}; }} }}" },
        4 => new[] { "#if NEVER_DEFINED_SYMBOL", $"    internal static int Sentinel_{id}() {{ int {ident} = 4; return {ident}; }}", "#endif" },
        _ => new[] { $"    /// <summary>doc {id}</summary>", $"    internal static string Sentinel_{id}() => $@\"{{{ident}}} \"\"quoted\"\" {{{{\";" },
    };

    static int Inject(string f, string outCopy, string manifest, int seed, int n)
    {
        var rnd = new Random(seed);
        var lines = File.ReadAllLines(f).ToList();
        var (t, txt) = Load(f);
        var type = t.GetRoot().DescendantNodes().OfType<TypeDeclarationSyntax>().OrderByDescending(x => x.Members.Count).First();
        string ident = "CANARYIDENT_" + rnd.Next(0x1000000, 0xFFFFFFF).ToString("x");
        var ids = new List<string>();
        var bounds = type.Members.Select(m => Lines(txt, m).Item2).Distinct().OrderByDescending(x => x).ToList();
        if (bounds.Count == 0) throw new Exception("type has no members to anchor on");
        for (int i = 0; i < n; i++)
        {
            var id = rnd.Next(0x100000, 0xFFFFFF).ToString("x"); ids.Add(id);
            int at = bounds[rnd.Next(bounds.Count)];
            var blk = new List<string> { "" }; blk.AddRange(Shapes(id, ident, rnd.Next(6)));
            lines.InsertRange(Math.Min(at, lines.Count), blk);
            bounds = bounds.Select(b => b > at ? b + blk.Count : b).ToList();
        }
        File.WriteAllLines(outCopy, lines);
        var (t2, txt2) = Load(outCopy);
        var found = Members(t2, txt2).Where(x => ids.Any(i => x.m.Name == "Sentinel_" + i || (x.m.Kind == "InactiveRegion" && x.text.Contains("Sentinel_" + i))))
            .Select(x => new { name = x.m.Name, start = x.m.Start, end = x.m.End }).ToList();
        // Sentinels hidden in inactive #if blocks attach to a neighbour's leading trivia; locate them textually.
        var all = File.ReadAllLines(outCopy);
        var foundList = found.Cast<object>().ToList();
        foreach (var i in ids.Where(i => !found.Any(f => f.name == "Sentinel_" + i) && !Members(t2, txt2).Any(x => x.m.Kind == "InactiveRegion" && x.text.Contains("Sentinel_" + i))))
        {
            int li = Array.FindIndex(all, l => l.Contains("Sentinel_" + i));
            if (li > 0 && all[li - 1].TrimStart().StartsWith("#if") && li + 1 < all.Length && all[li + 1].TrimStart().StartsWith("#endif"))
                found.Add(new { name = "Sentinel_" + i, start = li, end = li + 2 });
        }
        if (found.Count < n) throw new Exception($"injection produced {found.Count}/{n} parseable sentinels");
        File.WriteAllText(manifest, JsonSerializer.Serialize(new { ident, sentinels = found }, J));
        Console.WriteLine($"[INJECT] ident={ident} sentinels={n} copy={outCopy} (manifest is SECRET)");
        return 0;
    }

    static int Grade(string copy, string manifest, string rangesJson, string? ident)
    {
        using var m = JsonDocument.Parse(File.ReadAllText(manifest));
        var id = ident ?? m.RootElement.GetProperty("ident").GetString()!;
        var rs = LoadRanges(rangesJson);
        int fail = 0;
        foreach (var s in m.RootElement.GetProperty("sentinels").EnumerateArray())
        {
            int a = s.GetProperty("start").GetInt32(), b = s.GetProperty("end").GetInt32();
            bool ok = Covers(rs, a, b);
            if (!ok) fail++;
            Console.WriteLine($"{(ok ? "PASS" : "FAIL")} sentinel {s.GetProperty("name").GetString()} {a}-{b}");
        }
        var miss = Filter(copy, id, null, null).Where(x => !Covers(rs, x.m.Start, x.m.End)).ToList();
        foreach (var x in miss) Console.WriteLine($"FAIL truth-miss {x.m.Start}-{x.m.End} {x.m.Container}.{x.m.Name}");
        fail += miss.Count;
        Console.WriteLine(fail == 0 ? "[GRADE] ACCEPT" : $"[GRADE] REJECT failures={fail}");
        return fail == 0 ? 0 : 1;
    }

    static int Challenge(string f, int seed, int n)
    {
        var (t, txt) = Load(f);
        var rnd = new Random(seed);
        foreach (var x in Members(t, txt).OrderBy(_ => rnd.Next()).Take(n)) Console.WriteLine($"{x.m.Container}.{x.m.Name} ({x.m.Kind})");
        return 0;
    }

    static int Verify(string f, string name, int s, int e)
    {
        var (t, txt) = Load(f);
        var ok = Members(t, txt).Any(x => x.m.Name == name && x.m.Start == s && x.m.End == e);
        Console.WriteLine(ok ? "PASS" : "FAIL"); return ok ? 0 : 1;
    }
}




