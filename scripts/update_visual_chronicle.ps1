<#
.SYNOPSIS
    Generates the canonical Visual Evolution Chronicle & Vision Gate Hub (docs/dashboard/vision_review.html).
.DESCRIPTION
    Scans TESTS/proofs/**/*.png, TESTS/proofs/vision_critic_report.json, docs/VISION_CRITIC_RUBRIC.json,
    and recent git commits to produce a single human-readable, filterable, zero-staleness visual timeline
    and Vision Critic calibration interface. Replaces stale PROGRESS_CATALOG* and Design Lab links.
#>

param(
    [string]$ProofsDir = "TESTS/proofs",
    [string]$OutHtml = "docs/dashboard/vision_review.html",
    [string]$RubricPath = "docs/VISION_CRITIC_RUBRIC.json",
    [string]$ReportPath = "TESTS/proofs/vision_critic_report.json"
)

$ErrorActionPreference = "Stop"
$OutputEncoding = [System.Text.Encoding]::UTF8
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8

$rootDir = Split-Path -Parent $PSScriptRoot
Set-Location $rootDir

$resolvedProofs = Join-Path $rootDir $ProofsDir
$resolvedOut = Join-Path $rootDir $OutHtml
$resolvedRubric = Join-Path $rootDir $RubricPath
$resolvedReport = Join-Path $rootDir $ReportPath

# 1. Load Vision Critic Rubric (evolvable rules + training examples)
$rubricObj = $null
if (Test-Path $resolvedRubric) {
    $rubricObj = Get-Content $resolvedRubric -Raw -Encoding UTF8 | ConvertFrom-Json
}

# 2. Load latest Vision Critic Report lookup by filename/relativePath
$reportLookup = @{}
if (Test-Path $resolvedReport) {
    $rep = Get-Content $resolvedReport -Raw -Encoding UTF8 | ConvertFrom-Json
    foreach ($r in @($rep)) {
        if ($r.relativePath) { $reportLookup[$r.relativePath.Replace('\', '/')] = $r }
        if ($r.fileName -and -not $reportLookup.ContainsKey($r.fileName)) { $reportLookup[$r.fileName] = $r }
    }
}

# 3. Collect all proof PNGs sorted newest-first
$pngs = @(Get-ChildItem -Path $resolvedProofs -Recurse -Filter "*.png" -ErrorAction SilentlyContinue |
    Sort-Object LastWriteTime -Descending)

$entries = @()
foreach ($img in $pngs) {
    $relFromProofs = $img.FullName.Substring($resolvedProofs.Length).TrimStart('\', '/').Replace('\', '/')
    $relFromHtml = "../../TESTS/proofs/$relFromProofs"
    $folder = if ($relFromProofs.Contains('/')) { $relFromProofs.Split('/')[0] } else { "root" }
    $kb = [math]::Round($img.Length / 1024.0, 1)
    $verdict = "UNAUDITED"
    $notes = "Not yet audited by patrol_moondream_vision_critic.ps1."
    if ($reportLookup.ContainsKey($relFromProofs)) {
        $r = $reportLookup[$relFromProofs]
        $verdict = if ($r.verdict) { "$($r.verdict)" } else { "UNAUDITED" }
        if ($r.checks -and $r.checks.Count -gt 0) { $notes = "$($r.checks[-1])" }
    } elseif ($reportLookup.ContainsKey($img.Name)) {
        $r = $reportLookup[$img.Name]
        $verdict = if ($r.verdict) { "$($r.verdict)" } else { "UNAUDITED" }
        if ($r.checks -and $r.checks.Count -gt 0) { $notes = "$($r.checks[-1])" }
    }
    $entries += [ordered]@{
        id       = ($relFromProofs -replace '[^a-zA-Z0-9_-]', '_')
        file     = $img.Name
        relPath  = $relFromProofs
        imgSrc   = $relFromHtml
        folder   = $folder
        date     = $img.LastWriteTime.ToString("yyyy-MM-dd HH:mm")
        kb       = $kb
        verdict  = $verdict
        notes    = $notes
    }
}

# 4. Recent git milestones
$commits = @(git log -n 18 --date=short --pretty=format:"%h|%ad|%s" 2>$null | ForEach-Object {
    $parts = $_ -split '\|', 3
    if ($parts.Count -eq 3) {
        [ordered]@{ hash = $parts[0]; date = $parts[1]; msg = $parts[2] }
    }
})

$dataJson = ([ordered]@{
    generatedAt = (Get-Date).ToString("yyyy-MM-dd HH:mm:ss zzz")
    totalProofs = $entries.Count
    entries     = $entries
    commits     = $commits
    rubric      = $rubricObj
}) | ConvertTo-Json -Depth 6

$html = @"
<!DOCTYPE html>
<html lang="en">
<head>
  <meta charset="UTF-8">
  <meta name="viewport" content="width=device-width, initial-scale=1.0">
  <title>Project Chimera — Visual Evolution Chronicle &amp; Vision Gate</title>
  <style>
    :root {
      color-scheme: dark;
      --bg: #080c14;
      --surface: #111826;
      --surface-alt: #161f31;
      --border: #25324a;
      --accent: #00e5ff;
      --success: #00e676;
      --warn: #ffb300;
      --danger: #ff5252;
      --text: #e6edf3;
      --muted: #8b949e;
    }
    * { box-sizing: border-box; }
    body {
      margin: 0;
      background: var(--bg);
      color: var(--text);
      font-family: system-ui, -apple-system, Segoe UI, Roboto, sans-serif;
      line-height: 1.5;
    }
    .wrap { max-width: 1440px; margin: 0 auto; padding: 24px; }
    header.top {
      display: flex; flex-wrap: wrap; justify-content: space-between; align-items: center; gap: 16px;
      padding-bottom: 18px; border-bottom: 1px solid var(--border); margin-bottom: 20px;
    }
    h1 { margin: 0; font-size: 24px; color: var(--accent); }
    .sub { color: var(--muted); font-size: 13px; margin-top: 4px; }
    .actions { display: flex; flex-wrap: wrap; gap: 10px; align-items: center; }
    .btn {
      display: inline-flex; align-items: center; gap: 6px; padding: 9px 14px; border-radius: 6px;
      font-size: 13px; font-weight: 600; text-decoration: none; cursor: pointer;
      border: 1px solid var(--border); background: var(--surface); color: var(--text);
    }
    .btn:hover { border-color: var(--accent); }
    .btn-primary { background: #1f6feb; border-color: #1f6feb; color: #fff; }
    .btn-success { background: #1f7a38; border-color: #2ea043; color: #fff; }
    .stats {
      display: grid; grid-template-columns: repeat(auto-fit, minmax(170px, 1fr)); gap: 12px; margin-bottom: 20px;
    }
    .stat {
      background: var(--surface); border: 1px solid var(--border); border-radius: 8px; padding: 12px 16px;
    }
    .stat .k { font-size: 11px; text-transform: uppercase; color: var(--muted); letter-spacing: 0.05em; }
    .stat .v { font-size: 22px; font-weight: 700; margin-top: 2px; color: var(--accent); }
    search.toolbar {
      display: flex; flex-wrap: wrap; gap: 10px; align-items: center; margin-bottom: 20px;
      background: var(--surface); border: 1px solid var(--border); border-radius: 8px; padding: 12px;
    }
    search.toolbar input, search.toolbar select {
      background: var(--bg); color: var(--text); border: 1px solid var(--border);
      border-radius: 6px; padding: 8px 10px; font-size: 13px;
    }
    search.toolbar input { flex: 1 1 240px; }
    .layout { display: grid; grid-template-columns: minmax(0, 1fr) 360px; gap: 20px; align-items: start; }
    @media (max-width: 1080px) { .layout { grid-template-columns: 1fr; } }
    .grid {
      display: grid; grid-template-columns: repeat(auto-fill, minmax(330px, 1fr)); gap: 16px;
    }
    article.card {
      background: var(--surface); border: 1px solid var(--border); border-radius: 8px;
      overflow: hidden; display: flex; flex-direction: column;
    }
    article.card img {
      width: 100%; aspect-ratio: 16 / 9; object-fit: cover; background: #04070d; cursor: zoom-in; display: block;
    }
    article.card header {
      padding: 12px 14px 6px; display: flex; justify-content: space-between; align-items: start; gap: 8px;
    }
    article.card h2 { margin: 0; font-size: 14px; word-break: break-word; }
    .badge {
      font-size: 11px; font-weight: 700; padding: 2px 8px; border-radius: 99px; white-space: nowrap;
      border: 1px solid var(--border); background: var(--surface-alt); color: var(--muted);
    }
    .badge.PASS { color: var(--success); border-color: rgba(0,230,118,0.4); background: rgba(0,230,118,0.1); }
    .badge.FAIL, .badge.UNVERIFIED_FAIL { color: var(--danger); border-color: rgba(255,82,82,0.4); background: rgba(255,82,82,0.1); }
    .card-body { padding: 4px 14px 12px; font-size: 12px; color: var(--muted); flex: 1; }
    .card-body .meta { color: var(--text); font-family: ui-monospace, Consolas, monospace; font-size: 11px; margin-bottom: 6px; }
    .card-body .note { background: var(--bg); border: 1px solid var(--border); border-radius: 6px; padding: 8px; margin-bottom: 8px; color: var(--text); }
    .calib-row { display: flex; gap: 6px; margin-bottom: 6px; }
    .calib-row label {
      flex: 1; font-size: 11px; padding: 5px 8px; border-radius: 5px; border: 1px solid var(--border);
      background: var(--bg); cursor: pointer; display: flex; align-items: center; gap: 5px;
    }
    .calib-row label:has(:checked) { outline: 2px solid var(--accent); }
    article.card textarea {
      width: 100%; min-height: 44px; background: var(--bg); color: var(--text);
      border: 1px solid var(--border); border-radius: 6px; padding: 6px 8px; font-size: 12px; resize: vertical;
    }
    aside.rail { display: flex; flex-direction: column; gap: 16px; position: sticky; top: 16px; }
    .panel { background: var(--surface); border: 1px solid var(--border); border-radius: 8px; padding: 14px; }
    .panel h2 { margin: 0 0 10px; font-size: 15px; color: var(--accent); }
    .list-item { padding: 8px 0; border-top: 1px solid var(--border); font-size: 12px; }
    .list-item:first-of-type { border-top: none; padding-top: 0; }
    .mono { font-family: ui-monospace, Consolas, monospace; font-size: 11px; color: var(--accent); }
    dialog#lightbox {
      max-width: 94vw; max-height: 92vh; background: var(--surface); color: var(--text);
      border: 1px solid var(--border); border-radius: 10px; padding: 12px;
    }
    dialog#lightbox::backdrop { background: rgba(0, 0, 0, 0.85); }
    dialog#lightbox img { max-width: 90vw; max-height: 80vh; display: block; border-radius: 6px; }
    .toast {
      position: fixed; bottom: 20px; right: 20px; background: var(--success); color: #000;
      padding: 10px 16px; border-radius: 6px; font-weight: 700; display: none; z-index: 99;
    }
  </style>
</head>
<body>
  <div class="wrap">
    <header class="top">
      <div>
        <h1>Project Chimera — Visual Evolution Chronicle &amp; Vision Gate</h1>
        <div class="sub">Single canonical timeline of real Vulkan screenshots, Vision Critic audits, rubric training lessons &amp; git evolution.</div>
      </div>
      <div class="actions">
        <a href="index.html" class="btn">&#8592; Studio Hub</a>
        <a href="test_grounds.html" class="btn">Test Grounds</a>
        <button type="button" class="btn btn-success" id="exportBtn">&#128190; Export Critic Training Feedback</button>
      </div>
    </header>

    <section class="stats" id="statsBar"></section>

    <search class="toolbar">
      <label for="searchInput" style="font-size:12px; color:var(--muted);">Filter:</label>
      <input id="searchInput" type="search" placeholder="Search milestone folder, filename, or critic notes...">
      <select id="folderFilter" aria-label="Filter by proof folder">
        <option value="ALL">All Milestone Folders</option>
      </select>
      <select id="verdictFilter" aria-label="Filter by critic verdict">
        <option value="ALL">All Verdicts</option>
        <option value="PASS">PASS</option>
        <option value="FAIL">FAIL / UNVERIFIED_FAIL</option>
        <option value="UNAUDITED">UNAUDITED</option>
      </select>
    </search>

    <div class="layout">
      <main>
        <div class="grid" id="proofGrid"></div>
      </main>
      <aside class="rail">
        <section class="panel" id="rubricPanel">
          <h2>Evolvable Vision Rubric</h2>
          <div id="rubricContent"></div>
        </section>
        <section class="panel" id="gitPanel">
          <h2>Recent Git Evolution</h2>
          <div id="gitContent"></div>
        </section>
      </aside>
    </div>
  </div>

  <dialog id="lightbox">
    <div style="display:flex; justify-content:space-between; align-items:center; margin-bottom:8px; gap:12px;">
      <strong id="lbTitle" style="font-size:13px;"></strong>
      <button type="button" class="btn" id="lbClose">Close [Esc]</button>
    </div>
    <img id="lbImg" src="" alt="Full resolution proof screenshot">
  </dialog>

  <div class="toast" id="toast">Copied Vision Critic calibration payload to clipboard!</div>

  <script>
    const DATA = $dataJson;

    function esc(s) {
      return String(s ?? "").replace(/[&<>"']/g, c => ({ "&":"&amp;","<":"&lt;",">":"&gt;",'"':"&quot;","'":"&#39;" }[c]));
    }

    function renderStats() {
      const passCount = DATA.entries.filter(e => e.verdict === "PASS").length;
      const failCount = DATA.entries.filter(e => e.verdict === "FAIL" || e.verdict === "UNVERIFIED_FAIL").length;
      const trainCount = DATA.rubric?.trainingExamples?.length ?? 0;
      document.getElementById("statsBar").innerHTML = [
        { k: "Total Proof Captures", v: DATA.totalProofs },
        { k: "Critic PASS", v: passCount },
        { k: "Critic FAIL / Unverified", v: failCount },
        { k: "Rubric Training Cases", v: trainCount },
        { k: "Last Generated", v: DATA.generatedAt.slice(0, 16) }
      ].map(s => '<div class="stat"><div class="k">' + esc(s.k) + '</div><div class="v">' + esc(s.v) + '</div></div>').join("");
    }

    function populateFilters() {
      const folders = [...new Set(DATA.entries.map(e => e.folder))].sort();
      const sel = document.getElementById("folderFilter");
      for (const f of folders) {
        const opt = document.createElement("option");
        opt.value = f; opt.textContent = f;
        sel.appendChild(opt);
      }
    }

    function renderGrid() {
      const q = document.getElementById("searchInput").value.trim().toLowerCase();
      const f = document.getElementById("folderFilter").value;
      const v = document.getElementById("verdictFilter").value;
      const filtered = DATA.entries.filter(e => {
        if (f !== "ALL" && e.folder !== f) return false;
        if (v === "PASS" && e.verdict !== "PASS") return false;
        if (v === "FAIL" && !(e.verdict === "FAIL" || e.verdict === "UNVERIFIED_FAIL")) return false;
        if (v === "UNAUDITED" && e.verdict !== "UNAUDITED") return false;
        if (q && !(e.relPath.toLowerCase().includes(q) || e.notes.toLowerCase().includes(q))) return false;
        return true;
      });
      const grid = document.getElementById("proofGrid");
      if (filtered.length === 0) {
        grid.innerHTML = '<div class="panel">No matching screenshots found.</div>';
        return;
      }
      grid.innerHTML = filtered.map((e, idx) => {
        const loadAttr = idx < 4 ? 'fetchpriority="high"' : 'loading="lazy"';
        return '<article class="card" data-id="' + esc(e.id) + '">' +
          '<img src="' + esc(e.imgSrc) + '" alt="' + esc(e.relPath) + '" ' + loadAttr + ' data-full="' + esc(e.imgSrc) + '" data-title="' + esc(e.relPath) + '">' +
          '<header><h2>' + esc(e.file) + '</h2><span class="badge ' + esc(e.verdict) + '">' + esc(e.verdict) + '</span></header>' +
          '<div class="card-body">' +
            '<div class="meta">' + esc(e.folder) + ' &bull; ' + esc(e.date) + ' &bull; ' + esc(e.kb) + ' KB</div>' +
            '<div class="note">' + esc(e.notes) + '</div>' +
            '<div class="calib-row">' +
              '<label><input type="radio" name="fb-' + esc(e.id) + '" value="PASS"> &#9989; True Pass</label>' +
              '<label><input type="radio" name="fb-' + esc(e.id) + '" value="FAIL"> &#10060; Reject / Train</label>' +
            '</div>' +
            '<textarea id="txt-' + esc(e.id) + '" placeholder="Depiction / correction note for VISION_CRITIC_RUBRIC.json..."></textarea>' +
          '</div>' +
        '</article>';
      }).join("");
    }

    function renderRail() {
      const r = DATA.rubric;
      const rEl = document.getElementById("rubricContent");
      if (!r) {
        rEl.innerHTML = '<div class="list-item">No rubric loaded.</div>';
      } else {
        const trains = (r.trainingExamples || []).map(t =>
          '<div class="list-item"><div class="mono">' + esc(t.id) + ' (' + esc(t.expectedVerdict) + ')</div>' +
          '<div><strong>' + esc(t.image) + '</strong></div>' +
          '<div style="color:var(--muted);">' + esc(t.lesson) + '</div></div>'
        ).join("");
        rEl.innerHTML = '<div class="mono" style="margin-bottom:8px;">Rubric v' + esc(r.version) + ' &bull; Fail-Closed</div>' + trains;
      }

      document.getElementById("gitContent").innerHTML = DATA.commits.map(c =>
        '<div class="list-item"><span class="mono">' + esc(c.hash) + '</span> <span style="color:var(--muted);">' + esc(c.date) + '</span><div>' + esc(c.msg) + '</div></div>'
      ).join("");
    }

    const lb = document.getElementById("lightbox");
    document.getElementById("proofGrid").addEventListener("click", ev => {
      const img = ev.target.closest("img[data-full]");
      if (!img) return;
      document.getElementById("lbImg").src = img.dataset.full;
      document.getElementById("lbTitle").textContent = img.dataset.title;
      lb.showModal();
    });
    document.getElementById("lbClose").addEventListener("click", () => lb.close());
    lb.addEventListener("click", ev => { if (ev.target === lb) lb.close(); });

    document.getElementById("searchInput").addEventListener("input", renderGrid);
    document.getElementById("folderFilter").addEventListener("change", renderGrid);
    document.getElementById("verdictFilter").addEventListener("change", renderGrid);

    document.getElementById("exportBtn").addEventListener("click", async () => {
      const lines = ["### Vision Critic Training Feedback (from Visual Evolution Chronicle)"];
      for (const e of DATA.entries) {
        const checked = document.querySelector('input[name="fb-' + e.id + '"]:checked');
        const note = document.getElementById("txt-" + e.id)?.value.trim() || "";
        if (checked || note) {
          lines.push("- **" + e.relPath + "** | Human Verdict: `" + (checked ? checked.value : "NOTE") + "` | Note: " + (note || "(none)"));
        }
      }
      const payload = lines.length > 1 ? lines.join("\n") : "No screenshots marked yet. Select True Pass / Reject or add a note on any card.";
      try { await navigator.clipboard.writeText(payload); } catch {}
      const toast = document.getElementById("toast");
      toast.style.display = "block";
      setTimeout(() => { toast.style.display = "none"; }, 2600);
    });

    renderStats();
    populateFilters();
    renderGrid();
    renderRail();
  </script>
  <script src="chimera_visual_feedback.js" defer></script>
</body>
</html>
"@

$utf8Bom = New-Object System.Text.UTF8Encoding($true)
[System.IO.File]::WriteAllText($resolvedOut, $html, $utf8Bom)
Write-Host "[PASS] Generated Visual Evolution Chronicle: $resolvedOut ($($entries.Count) proof captures, $($commits.Count) git commits)" -ForegroundColor Green
