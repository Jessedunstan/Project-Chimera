param(
    [switch]$GenerateHtml = $true
)

$ErrorActionPreference = "Stop"

$repoRoot = (Resolve-Path "$PSScriptRoot/..").Path
$stagingPath = Join-Path $repoRoot "src/Staging"
$corePath = Join-Path $repoRoot "src/Chimera.Core"
$godotPath = Join-Path $repoRoot "src/Chimera.Presentation.Godot"
$mainWorldPath = Join-Path $godotPath "Scripts/World/MainWorld.cs"
$htmlOutputPath = Join-Path $repoRoot "docs/dashboard/feature_gap_tracker.html"

# Load source content excluding generated and test binaries
$coreFiles = Get-ChildItem -Path $corePath -Recurse -Filter "*.cs" | Where-Object { $_.FullName -notmatch "\\obj\\" -and $_.FullName -notmatch "\\bin\\" }
$godotFiles = Get-ChildItem -Path $godotPath -Recurse -Filter "*.cs" | Where-Object { $_.FullName -notmatch "\\obj\\" -and $_.FullName -notmatch "\\bin\\" -and $_.FullName -notmatch "\\\.godot\\" }
$mainWorldText = [System.IO.File]::ReadAllText($mainWorldPath)

$allCoreText = ($coreFiles | ForEach-Object { [System.IO.File]::ReadAllText($_.FullName) }) -join " "
$allGodotText = ($godotFiles | ForEach-Object { [System.IO.File]::ReadAllText($_.FullName) }) -join " "

# 1. Audit Staging Modules
$stagingDirs = Get-ChildItem -Path $stagingPath -Directory
$moduleReports = @()

foreach ($dir in $stagingDirs) {
    $csFiles = Get-ChildItem -Path $dir.FullName -Filter "*.cs" -Recurse | Where-Object { $_.FullName -notmatch "\\obj\\" -and $_.FullName -notmatch "\\bin\\" -and $_.FullName -notmatch "\\Tests\\" }
    if ($csFiles.Count -eq 0) { continue }

    $classes = $csFiles | ForEach-Object { [System.IO.Path]::GetFileNameWithoutExtension($_.Name) }
    $inCore = 0
    $inGodot = 0
    $inMainWorld = 0
    $unhookedClasses = @()

    foreach ($cls in $classes) {
        $hasCore = $allCoreText.Contains($cls)
        $hasGodot = $allGodotText.Contains($cls)
        $hasMain = $mainWorldText.Contains($cls)

        if ($hasCore) { $inCore++ }
        if ($hasGodot) { $inGodot++ }
        if ($hasMain) { $inMainWorld++ }
        if (-not $hasCore -and -not $hasGodot) { $unhookedClasses += $cls }
    }

    $tier = "Unknown"
    $tierClass = ""
    $badgeText = ""
    $recommendation = ""

    if ($inMainWorld -gt 0) {
        $tier = "Live in Mainline"
        $tierClass = "status-live"
        $badgeText = "LIVE IN GAME"
        $recommendation = "Integrated into MainWorld.cs 60Hz tick loop or player controls."
    } elseif ($inGodot -gt 0 -or $inCore -gt 0) {
        $tier = "Core/Presentation Ready (Not in MainWorld)"
        $tierClass = "status-partial"
        $badgeText = "PARTIAL / GHOST GAP"
        $recommendation = "Contracts promoted to Core/Godot, but not wired to MainWorld player actions or 60Hz loop."
    } else {
        $tier = "Staging Only (Un-promoted)"
        $tierClass = "status-staged"
        $badgeText = "STAGING ONLY"
        $recommendation = "Awaiting Commander ingestion into src/Chimera.Core and Godot presentation bridge."
    }

    $moduleReports += [PSCustomObject]@{
        Name = $dir.Name
        TotalFiles = $csFiles.Count
        InCore = $inCore
        InGodot = $inGodot
        InMainWorld = $inMainWorld
        Tier = $tier
        TierClass = $tierClass
        BadgeText = $badgeText
        Recommendation = $recommendation
        SampleClasses = ($classes | Select-Object -First 4) -join ", "
        UnhookedSample = ($unhookedClasses | Select-Object -First 3) -join ", "
    }
}

Write-Host "Scanned $($moduleReports.Count) staging modules."
$stagedOnly = ($moduleReports | Where-Object { $_.Tier -eq "Staging Only (Un-promoted)" }).Count
$partial = ($moduleReports | Where-Object { $_.Tier -eq "Core/Presentation Ready (Not in MainWorld)" }).Count
$live = ($moduleReports | Where-Object { $_.Tier -eq "Live in Mainline" }).Count

Write-Host "Staging Only: $stagedOnly | Partial/Ghost: $partial | Live: $live"

# Export machine-readable manifest for Commander and Swarm
$manifestPath = Join-Path $repoRoot "docs/FEATURE_GAP_MANIFEST.json"
$gIndex = 1
$sIndex = 1
$ghostList = @()
$stagedList = @()
$liveList = @()

foreach ($m in ($moduleReports | Sort-Object Name)) {
    if ($m.Tier -eq "Core/Presentation Ready (Not in MainWorld)") {
        $ghostList += [ordered]@{
            id = "G$gIndex"
            name = $m.Name
            status = "PARTIAL_GHOST_GAP"
            totalFiles = $m.TotalFiles
            inCore = $m.InCore
            inGodot = $m.InGodot
            inMainWorld = $m.InMainWorld
            keyComponents = $m.SampleClasses
            actionRequired = $m.Recommendation
        }
        $gIndex++
    } elseif ($m.Tier -eq "Staging Only (Un-promoted)") {
        $stagedList += [ordered]@{
            id = "S$sIndex"
            name = $m.Name
            status = "STAGING_ONLY_UNPROMOTED"
            totalFiles = $m.TotalFiles
            inCore = $m.InCore
            inGodot = $m.InGodot
            inMainWorld = $m.InMainWorld
            keyComponents = $m.SampleClasses
            actionRequired = $m.Recommendation
        }
        $sIndex++
    } else {
        $liveList += [ordered]@{
            name = $m.Name
            status = "LIVE_IN_MAINLINE"
            totalFiles = $m.TotalFiles
            keyComponents = $m.SampleClasses
        }
    }
}

$manifestObj = [ordered]@{
    title = "Project Chimera — Automated Feature Gap & Ingestion Manifest"
    lastUpdated = (Get-Date).ToString("o")
    summary = [ordered]@{
        totalModules = $moduleReports.Count
        stagedOnlyCount = $stagedOnly
        partialGhostGapCount = $partial
        liveCount = $live
    }
    partialGhostGaps = $ghostList
    stagedOnlyModules = $stagedList
    liveModules = $liveList
}

$manifestJson = $manifestObj | ConvertTo-Json -Depth 5
[System.IO.File]::WriteAllText($manifestPath, $manifestJson, [System.Text.Encoding]::UTF8)
Write-Host "Generated machine-readable manifest: $manifestPath"

if ($GenerateHtml) {
    # Generate HTML content
    $cardsHtml = ""
    foreach ($m in ($moduleReports | Sort-Object Tier, Name)) {
        $cardsHtml += @"
      <div class="gap-card $($m.TierClass)" data-tier="$($m.Tier)" data-name="$($m.Name.ToLower())">
        <div class="card-header">
          <div class="card-title-group">
            <h3 class="card-title">$($m.Name)</h3>
            <span class="card-subtitle">$($m.TotalFiles) source file(s) &#8226; src/Staging/$($m.Name)/</span>
          </div>
          <span class="badge $($m.TierClass)">$($m.BadgeText)</span>
        </div>
        <p class="card-desc"><strong>Status Assessment:</strong> $($m.Recommendation)</p>
        <div class="card-meta">
          <div class="meta-item"><span class="meta-label">In Core:</span> <span class="meta-val">$($m.InCore)</span></div>
          <div class="meta-item"><span class="meta-label">In Godot:</span> <span class="meta-val">$($m.InGodot)</span></div>
          <div class="meta-item"><span class="meta-label">In MainWorld:</span> <span class="meta-val">$($m.InMainWorld)</span></div>
        </div>
        <div class="card-classes">
          <span class="meta-label">Key Components:</span> <code>$($m.SampleClasses)</code>
        </div>
      </div>
"@
    }

    $html = @"
<!DOCTYPE html>
<html lang="en">
<head>
  <meta charset="UTF-8">
  <meta name="viewport" content="width=device-width, initial-scale=1.0">
  <title>Project Chimera — Live Feature Gap &amp; Un-Rendered Capabilities Radar</title>
  <style>
    :root {
      --bg-dark: #070a10;
      --bg-surface: #0e1420;
      --bg-card: #131b2c;
      --bg-card-hover: #19243a;
      --border: #1e2d45;
      --border-bright: #2d4265;
      --accent-cyan: #00e5ff;
      --accent-blue: #2979ff;
      --accent-green: #00e676;
      --accent-amber: #ffab00;
      --accent-red: #ff1744;
      --accent-purple: #d500f9;
      --text: #e2e8f0;
      --text-muted: #8fa0ba;
      --font-mono: 'JetBrains Mono', 'Fira Code', Consolas, monospace;
      --font-sans: -apple-system, BlinkMacSystemFont, 'Segoe UI', Roboto, sans-serif;
    }
    * { box-sizing: border-box; margin: 0; padding: 0; }
    body {
      background: var(--bg-dark);
      color: var(--text);
      font-family: var(--font-sans);
      min-height: 100vh;
      display: flex;
      flex-direction: column;
      background-image: 
        radial-gradient(rgba(0, 229, 255, 0.05) 1px, transparent 1px),
        linear-gradient(to bottom, rgba(14, 20, 32, 0.8), rgba(7, 10, 16, 0.98));
      background-size: 24px 24px, 100% 100%;
    }
    header {
      background: rgba(14, 20, 32, 0.96);
      backdrop-filter: blur(12px);
      border-bottom: 1px solid var(--border);
      padding: 0.85rem 2rem;
      display: flex;
      justify-content: space-between;
      align-items: center;
      position: sticky;
      top: 0;
      z-index: 100;
      box-shadow: 0 4px 20px rgba(0,0,0,0.5);
    }
    .brand { display: flex; align-items: center; gap: 0.85rem; }
    .brand-logo {
      width: 36px; height: 36px;
      background: linear-gradient(135deg, var(--accent-amber), var(--accent-red));
      border-radius: 8px;
      display: flex; align-items: center; justify-content: center;
      font-weight: 900; color: #000; font-family: var(--font-mono); font-size: 1.2rem;
      box-shadow: 0 0 14px rgba(255, 171, 0, 0.4);
    }
    .brand-title { font-weight: 800; font-size: 1.15rem; color: #fff; }
    .brand-subtitle { font-size: 0.72rem; color: var(--accent-amber); font-family: var(--font-mono); }
    .nav-links { display: flex; gap: 1rem; }
    .nav-link { color: var(--text-muted); text-decoration: none; font-size: 0.82rem; font-family: var(--font-mono); padding: 0.35rem 0.75rem; border-radius: 6px; border: 1px solid transparent; transition: all 0.2s; }
    .nav-link:hover { color: var(--accent-cyan); border-color: var(--border-bright); background: rgba(0, 229, 255, 0.05); }
    main { max-width: 1400px; margin: 0 auto; padding: 2rem; width: 100%; flex: 1; }
    .summary-strip {
      display: grid;
      grid-template-columns: repeat(auto-fit, minmax(220px, 1fr));
      gap: 1.25rem;
      margin-bottom: 2rem;
    }
    .metric-card {
      background: var(--bg-card);
      border: 1px solid var(--border);
      border-radius: 10px;
      padding: 1.25rem;
      display: flex;
      flex-direction: column;
      gap: 0.4rem;
    }
    .metric-val { font-size: 2rem; font-weight: 800; font-family: var(--font-mono); }
    .metric-label { font-size: 0.78rem; color: var(--text-muted); text-transform: uppercase; letter-spacing: 0.5px; }
    .val-amber { color: var(--accent-amber); text-shadow: 0 0 10px rgba(255, 171, 0, 0.3); }
    .val-purple { color: var(--accent-purple); text-shadow: 0 0 10px rgba(213, 0, 249, 0.3); }
    .val-green { color: var(--accent-green); text-shadow: 0 0 10px rgba(0, 230, 118, 0.3); }
    .val-cyan { color: var(--accent-cyan); text-shadow: 0 0 10px rgba(0, 229, 255, 0.3); }
    .controls { display: flex; flex-wrap: wrap; gap: 1rem; align-items: center; margin-bottom: 1.75rem; }
    .search-input {
      flex: 1; min-width: 260px;
      background: var(--bg-surface);
      border: 1px solid var(--border);
      border-radius: 8px;
      padding: 0.65rem 1rem;
      color: var(--text);
      font-family: var(--font-mono);
      font-size: 0.85rem;
      outline: none;
    }
    .search-input:focus { border-color: var(--accent-cyan); box-shadow: 0 0 12px rgba(0, 229, 255, 0.2); }
    .filter-btn {
      background: var(--bg-surface);
      border: 1px solid var(--border);
      border-radius: 8px;
      color: var(--text-muted);
      padding: 0.65rem 1rem;
      font-size: 0.82rem;
      cursor: pointer;
      font-family: var(--font-mono);
      transition: all 0.2s;
    }
    .filter-btn:hover, .filter-btn.active {
      border-color: var(--accent-cyan);
      color: #fff;
      background: rgba(0, 229, 255, 0.1);
    }
    .cards-grid {
      display: grid;
      grid-template-columns: repeat(auto-fill, minmax(380px, 1fr));
      gap: 1.25rem;
    }
    .gap-card {
      background: var(--bg-card);
      border: 1px solid var(--border);
      border-radius: 10px;
      padding: 1.35rem;
      display: flex;
      flex-direction: column;
      gap: 0.85rem;
      transition: all 0.2s ease;
    }
    .gap-card:hover { transform: translateY(-3px); border-color: var(--border-bright); background: var(--bg-card-hover); }
    .card-header { display: flex; justify-content: space-between; align-items: flex-start; gap: 0.75rem; }
    .card-title { font-size: 1.05rem; font-weight: 700; color: #fff; }
    .card-subtitle { font-size: 0.72rem; color: var(--text-muted); font-family: var(--font-mono); }
    .badge {
      font-size: 0.68rem;
      font-weight: 700;
      font-family: var(--font-mono);
      padding: 0.25rem 0.6rem;
      border-radius: 6px;
      letter-spacing: 0.5px;
      text-transform: uppercase;
      white-space: nowrap;
    }
    .badge.status-staged { background: rgba(255, 171, 0, 0.15); color: var(--accent-amber); border: 1px solid rgba(255, 171, 0, 0.4); }
    .badge.status-partial { background: rgba(213, 0, 249, 0.15); color: var(--accent-purple); border: 1px solid rgba(213, 0, 249, 0.4); }
    .badge.status-live { background: rgba(0, 230, 118, 0.15); color: var(--accent-green); border: 1px solid rgba(0, 230, 118, 0.4); }
    .card-desc { font-size: 0.82rem; color: var(--text-muted); line-height: 1.45; }
    .card-meta { display: flex; gap: 1rem; font-size: 0.75rem; font-family: var(--font-mono); }
    .meta-item { display: flex; gap: 0.35rem; }
    .meta-label { color: var(--text-muted); }
    .meta-val { color: var(--accent-cyan); font-weight: 600; }
    .card-classes { font-size: 0.72rem; color: var(--text-muted); }
    .card-classes code { color: #cbd5e1; font-family: var(--font-mono); background: rgba(0,0,0,0.3); padding: 0.15rem 0.35rem; border-radius: 4px; }
    footer { border-top: 1px solid var(--border); padding: 1.5rem 2rem; text-align: center; font-size: 0.75rem; color: var(--text-muted); font-family: var(--font-mono); }
  </style>
</head>
<body>
  <header>
    <div class="brand">
      <div class="brand-logo">&#x26A0;</div>
      <div>
        <div class="brand-title">Project Chimera &#8212; Feature Gap &amp; Un-Rendered Capabilities Radar</div>
        <div class="brand-subtitle">Live Autonomous Repository Audit &#8226; Zero Token Overhead</div>
      </div>
    </div>
    <nav class="nav-links">
      <a href="index.html" class="nav-link">&#x2190; Hub Home</a>
      <a href="test_grounds.html" class="nav-link">Test Grounds</a>
      <a href="design_lab.html" class="nav-link">Design Lab</a>
      <a href="../../wiki/index.html" class="nav-link">Living Wiki</a>
    </nav>
  </header>

  <main>
    <section class="summary-strip">
      <div class="metric-card">
        <span class="metric-val val-cyan">$($moduleReports.Count)</span>
        <span class="metric-label">Total Staging Modules</span>
      </div>
      <div class="metric-card">
        <span class="metric-val val-amber">$stagedOnly</span>
        <span class="metric-label">Staging Only (Un-promoted)</span>
      </div>
      <div class="metric-card">
        <span class="metric-val val-purple">$partial</span>
        <span class="metric-label">Partial / Ghost Gaps</span>
      </div>
      <div class="metric-card">
        <span class="metric-val val-green">$live</span>
        <span class="metric-label">Live in MainWorld</span>
      </div>
    </section>

    <div class="controls">
      <input type="text" id="searchInput" class="search-input" placeholder="Filter modules or classes (e.g. acoustic, magma, minecart)..." oninput="filterCards()">
      <button class="filter-btn active" onclick="setFilter('all', this)">All ($($moduleReports.Count))</button>
      <button class="filter-btn" onclick="setFilter('status-staged', this)">Staging Only ($stagedOnly)</button>
      <button class="filter-btn" onclick="setFilter('status-partial', this)">Partial/Ghost ($partial)</button>
      <button class="filter-btn" onclick="setFilter('status-live', this)">Live in Game ($live)</button>
    </div>

    <section id="cardsGrid" class="cards-grid">
$cardsHtml
    </section>
  </main>

  <footer>
    Project Chimera &#8226; Generated by <code>scripts/audit_feature_gaps.ps1</code> &#8226; Auto-Updated on Watchdog Bootstrap &amp; Relay
  </footer>

  <script>
    let activeTier = 'all';

    function setFilter(tier, btn) {
      activeTier = tier;
      document.querySelectorAll('.filter-btn').forEach(b => b.classList.remove('active'));
      btn.classList.add('active');
      filterCards();
    }

    function filterCards() {
      const q = document.getElementById('searchInput').value.toLowerCase();
      document.querySelectorAll('.gap-card').forEach(card => {
        const matchesTier = activeTier === 'all' || card.classList.contains(activeTier);
        const text = card.innerText.toLowerCase();
        const matchesQuery = !q || text.includes(q);
        card.style.display = (matchesTier && matchesQuery) ? 'flex' : 'none';
      });
    }
  </script>
</body>
</html>
"@

    [System.IO.File]::WriteAllText($htmlOutputPath, $html, [System.Text.Encoding]::UTF8)
    Write-Host "Generated live Feature Gap Radar: $htmlOutputPath"
}
