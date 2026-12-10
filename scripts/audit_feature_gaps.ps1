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
$topologyPath = Join-Path $repoRoot "docs/NEURAL_HYPERGRAPH_TOPOLOGY.json"

# Load source content excluding generated and test binaries
$coreFiles = Get-ChildItem -Path $corePath -Recurse -Filter "*.cs" | Where-Object { $_.FullName -notmatch "\\obj\\" -and $_.FullName -notmatch "\\bin\\" }
$godotFiles = Get-ChildItem -Path $godotPath -Recurse -Filter "*.cs" | Where-Object { $_.FullName -notmatch "\\obj\\" -and $_.FullName -notmatch "\\bin\\" -and $_.FullName -notmatch "\\\.godot\\" }
# MainWorld is a partial class in many files (MainWorld.cs, MainWorld.<Area>.cs): read all of them.
$mainWorldText = ((Get-ChildItem -Path (Split-Path $mainWorldPath) -Filter 'MainWorld*.cs' | Sort-Object Name | ForEach-Object { [System.IO.File]::ReadAllText($_.FullName) }) -join "`n")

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
$stagedOnly = @($moduleReports | Where-Object { $_.Tier -eq "Staging Only (Un-promoted)" }).Count
$partial = @($moduleReports | Where-Object { $_.Tier -eq "Core/Presentation Ready (Not in MainWorld)" }).Count
$live = @($moduleReports | Where-Object { $_.Tier -eq "Live in Mainline" }).Count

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

# Load Neural Hypergraph Topology Data
$topologyJson = "{}"
$hgNodesCount = 0
$hgEdgesCount = 0
$hgBridges = 0
$hgTenseGaps = 0
$hgMeanTension = 0.0

if (Test-Path $topologyPath) {
    $topologyJson = [System.IO.File]::ReadAllText($topologyPath, [System.Text.Encoding]::UTF8)
    $topologyObj = $topologyJson | ConvertFrom-Json
    if ($topologyObj.nodes) { $hgNodesCount = $topologyObj.nodes.Count }
    if ($topologyObj.hyperedges) { $hgEdgesCount = $topologyObj.hyperedges.Count }
    if ($topologyObj.summary) {
        $hgBridges = $topologyObj.summary.equilibriumBridges
        $hgTenseGaps = $topologyObj.summary.highTensionGaps
        $hgMeanTension = $topologyObj.summary.meanNetworkTension
    }
}

if ($GenerateHtml) {
    # Generate Feature Cards HTML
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

    # Pure JavaScript Logic for Canvas Force-Directed Hypergraph Visualizer
    $jsGraphLogic = @'
    // --- View Switching ---
    let currentView = 'cards';
    function switchView(view) {
      currentView = view;
      const cardsView = document.getElementById('cardsView');
      const graphView = document.getElementById('graphView');
      const btnCards = document.getElementById('viewBtnCards');
      const btnGraph = document.getElementById('viewBtnGraph');

      if (view === 'cards') {
        cardsView.style.display = 'block';
        graphView.style.display = 'none';
        btnCards.classList.add('active');
        btnGraph.classList.remove('active');
      } else {
        cardsView.style.display = 'none';
        graphView.style.display = 'block';
        btnCards.classList.remove('active');
        btnGraph.classList.add('active');
        initHypergraphOnce();
      }
    }

    // --- Cards Filtering ---
    let activeTier = 'all';
    function setFilter(tier, btn) {
      activeTier = tier;
      document.querySelectorAll('#cardsView .filter-btn').forEach(b => b.classList.remove('active'));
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

    // --- Epistemic Neural Hypergraph Visualizer ---
    let hgInitialized = false;
    let canvas, ctx;
    let graphNodes = [];
    let graphEdges = [];
    let nodeMap = {};
    let edgeMap = {};
    let selectedElement = null; // { type: 'node'|'edge', data: ... }
    let hoveredElement = null;
    let isPhysicsActive = true;
    let animFrameId = null;

    // Viewport transform
    let panX = 0, panY = 0, zoom = 1.0;
    let isDragging = false, dragStartX = 0, dragStartY = 0;
    let draggedNode = null;
    let graphFilterMode = 'all'; // 'all', 'tense', 'resolved'
    let graphSearchQuery = '';

    const categoryColors = {
      'SimulationCore': '#00e5ff',
      'PresentationGodot': '#b388ff',
      'TactileGameplay': '#00e676',
      'BiologicalEcology': '#00f59b',
      'SocialPsychology': '#ff4081',
      'ArchitecturalInvariant': '#ffab00',
      'LivingWiki': '#ffd54f'
    };

    function initHypergraphOnce() {
      if (hgInitialized) return;
      hgInitialized = true;

      canvas = document.getElementById('hypergraphCanvas');
      if (!canvas || !window.hypergraphData || !window.hypergraphData.nodes) return;
      ctx = canvas.getContext('2d');

      resizeCanvas();
      window.addEventListener('resize', resizeCanvas);

      buildGraphModel();
      setupCanvasInteractions();
      renderDefaultInspector();
      startSimulation();
    }

    function resizeCanvas() {
      if (!canvas) return;
      const rect = canvas.parentElement.getBoundingClientRect();
      const dpr = window.devicePixelRatio || 1;
      canvas.width = rect.width * dpr;
      canvas.height = rect.height * dpr;
      ctx.scale(dpr, dpr);
      canvas.style.width = rect.width + 'px';
      canvas.style.height = rect.height + 'px';
      if (!panX && !panY) {
        panX = rect.width / 2;
        panY = rect.height / 2;
      }
    }

    function buildGraphModel() {
      graphNodes = [];
      graphEdges = [];
      nodeMap = {};
      edgeMap = {};

      const rawNodes = window.hypergraphData.nodes || [];
      const rawEdges = window.hypergraphData.hyperedges || [];

      // Categorical polar distribution
      const categories = ['SimulationCore', 'PresentationGodot', 'TactileGameplay', 'BiologicalEcology', 'SocialPsychology', 'ArchitecturalInvariant', 'LivingWiki'];
      const catAngleRanges = {
        'SimulationCore': [0, Math.PI * 0.4],
        'PresentationGodot': [Math.PI * 0.4, Math.PI * 0.75],
        'TactileGameplay': [Math.PI * 0.75, Math.PI * 1.05],
        'BiologicalEcology': [Math.PI * 1.05, Math.PI * 1.4],
        'SocialPsychology': [Math.PI * 1.4, Math.PI * 1.7],
        'ArchitecturalInvariant': [Math.PI * 1.7, Math.PI * 1.85],
        'LivingWiki': [Math.PI * 1.85, Math.PI * 2.0]
      };

      const catCounts = {};
      categories.forEach(c => catCounts[c] = 0);
      rawNodes.forEach(n => { if (catCounts[n.category] !== undefined) catCounts[n.category]++; });

      const catCurIndex = {};
      categories.forEach(c => catCurIndex[c] = 0);

      rawNodes.forEach(rn => {
        const cat = rn.category || 'SimulationCore';
        const range = catAngleRanges[cat] || [0, Math.PI * 2];
        const totalInCat = Math.max(1, catCounts[cat]);
        const idx = catCurIndex[cat]++;
        const angle = range[0] + ((idx + 0.5) / totalInCat) * (range[1] - range[0]);
        const radius = 220 + (idx % 2) * 50;

        const node = {
          id: rn.id,
          label: rn.label,
          category: rn.category,
          authorityFile: rn.authorityFile,
          weight: rn.weight || 0.8,
          activationLevel: rn.activationLevel || 0.8,
          x: Math.cos(angle) * radius,
          y: Math.sin(angle) * radius,
          vx: 0,
          vy: 0,
          radius: 10 + (rn.weight || 0.8) * 8,
          color: categoryColors[rn.category] || '#00e5ff'
        };
        graphNodes.push(node);
        nodeMap[node.id] = node;
      });

      rawEdges.forEach(re => {
        const edge = {
          id: re.id,
          name: re.name,
          nodes: re.nodes || [],
          tension: re.tension !== undefined ? re.tension : 0.5,
          weight: re.weight || 0.8,
          status: re.status || 'RESOLVED_EQUILIBRIUM',
          description: re.description || '',
          gapVector: re.gapVector || { syntacticGap: 0, simGap: 0, visualGap: 0, controlGap: 0 },
          cx: 0,
          cy: 0,
          vx: 0,
          vy: 0
        };
        // Compute initial centroid
        let sumX = 0, sumY = 0, count = 0;
        edge.nodes.forEach(nid => {
          if (nodeMap[nid]) {
            sumX += nodeMap[nid].x;
            sumY += nodeMap[nid].y;
            count++;
          }
        });
        if (count > 0) {
          edge.cx = sumX / count;
          edge.cy = sumY / count;
        }
        graphEdges.push(edge);
        edgeMap[edge.id] = edge;
      });
    }

    function startSimulation() {
      if (animFrameId) cancelAnimationFrame(animFrameId);
      function loop() {
        if (isPhysicsActive) {
          updatePhysics();
        }
        renderGraph();
        animFrameId = requestAnimationFrame(loop);
      }
      animFrameId = requestAnimationFrame(loop);
    }

    function updatePhysics() {
      const kRepel = 2400;
      const kCentroidPull = 0.04;
      const kCentroidRepel = 3200;
      const damping = 0.84;

      // 1. Repulsion between all nodes
      for (let i = 0; i < graphNodes.length; i++) {
        for (let j = i + 1; j < graphNodes.length; j++) {
          const a = graphNodes[i];
          const b = graphNodes[j];
          const dx = a.x - b.x;
          const dy = a.y - b.y;
          const distSq = dx * dx + dy * dy + 1;
          const dist = Math.sqrt(distSq);
          if (dist < 400) {
            const force = kRepel / distSq;
            const fx = (dx / dist) * force;
            const fy = (dy / dist) * force;
            a.vx += fx;
            a.vy += fy;
            b.vx -= fx;
            b.vy -= fy;
          }
        }
      }

      // 2. Centroid spring pull to member nodes
      graphEdges.forEach(e => {
        let memberCount = 0;
        let sumX = 0, sumY = 0;

        e.nodes.forEach(nid => {
          const n = nodeMap[nid];
          if (n) {
            memberCount++;
            sumX += n.x;
            sumY += n.y;
            const dx = e.cx - n.x;
            const dy = e.cy - n.y;
            const dist = Math.sqrt(dx * dx + dy * dy);
            const targetDist = 90 + (1.0 - e.tension) * 40;
            const springForce = (dist - targetDist) * kCentroidPull;
            const fx = (dx / (dist || 1)) * springForce;
            const fy = (dy / (dist || 1)) * springForce;
            n.vx += fx;
            n.vy += fy;
            e.vx -= fx * 0.4;
            e.vy -= fy * 0.4;
          }
        });
      });

      // 3. Centroids repel each other
      for (let i = 0; i < graphEdges.length; i++) {
        for (let j = i + 1; j < graphEdges.length; j++) {
          const a = graphEdges[i];
          const b = graphEdges[j];
          const dx = a.cx - b.cx;
          const dy = a.cy - b.cy;
          const distSq = dx * dx + dy * dy + 1;
          const dist = Math.sqrt(distSq);
          if (dist < 320) {
            const force = kCentroidRepel / distSq;
            const fx = (dx / dist) * force;
            const fy = (dy / dist) * force;
            a.vx += fx;
            a.vy += fy;
            b.vx -= fx;
            b.vy -= fy;
          }
        }
      }

      // 4. Center gravitation & integration
      graphNodes.forEach(n => {
        if (n === draggedNode) return;
        n.vx -= n.x * 0.002;
        n.vy -= n.y * 0.002;
        n.vx *= damping;
        n.vy *= damping;
        n.x += n.vx;
        n.y += n.vy;
      });

      graphEdges.forEach(e => {
        e.vx -= e.cx * 0.003;
        e.vy -= e.cy * 0.003;
        e.vx *= damping;
        e.vy *= damping;
        e.cx += e.vx;
        e.cy += e.vy;
      });
    }

    function renderGraph() {
      if (!ctx || !canvas) return;
      const w = canvas.clientWidth;
      const h = canvas.clientHeight;

      ctx.save();
      ctx.clearRect(0, 0, w, h);

      // Background subtle grid
      ctx.translate(panX, panY);
      ctx.scale(zoom, zoom);

      // Draw active hyperedges
      graphEdges.forEach(e => {
        const isMatchFilter = checkEdgeFilter(e);
        const isSelected = selectedElement && selectedElement.type === 'edge' && selectedElement.data.id === e.id;
        const isNodeSelected = selectedElement && selectedElement.type === 'node' && e.nodes.includes(selectedElement.data.id);
        const isHovered = hoveredElement && hoveredElement.type === 'edge' && hoveredElement.data.id === e.id;

        const isDimmed = selectedElement && !isSelected && !isNodeSelected;
        const opacity = isDimmed ? 0.12 : (isMatchFilter ? 1.0 : 0.15);

        ctx.save();
        ctx.globalAlpha = opacity;

        const isTense = e.tension > 0.25;
        const strokeColor = isTense ? '#ff1744' : '#00e676';

        // Draw connections to nodes
        e.nodes.forEach(nid => {
          const n = nodeMap[nid];
          if (n) {
            ctx.beginPath();
            ctx.moveTo(n.x, n.y);
            // Subtle curve towards centroid
            const midX = (n.x + e.cx) / 2;
            const midY = (n.y + e.cy) / 2;
            ctx.quadraticCurveTo(midX, midY, e.cx, e.cy);

            ctx.lineWidth = (isSelected || isNodeSelected || isHovered) ? 3.5 : (1.5 + e.weight * 1.5);
            ctx.strokeStyle = strokeColor;
            if (isTense) {
              ctx.setLineDash([6, 4]);
            } else {
              ctx.setLineDash([]);
            }
            ctx.stroke();
          }
        });

        // Draw centroid hub
        const cRadius = (isSelected || isHovered) ? 14 : (8 + e.tension * 5);
        ctx.beginPath();
        ctx.arc(e.cx, e.cy, cRadius, 0, Math.PI * 2);
        ctx.fillStyle = isTense ? 'rgba(255, 23, 68, 0.25)' : 'rgba(0, 230, 118, 0.25)';
        ctx.fill();
        ctx.lineWidth = (isSelected || isHovered) ? 3 : 2;
        ctx.strokeStyle = strokeColor;
        ctx.setLineDash([]);
        ctx.stroke();

        // Centroid tension label
        ctx.font = '10px "JetBrains Mono", Consolas, monospace';
        ctx.fillStyle = '#fff';
        ctx.textAlign = 'center';
        ctx.textBaseline = 'middle';
        ctx.fillText(e.tension.toFixed(2), e.cx, e.cy);

        ctx.restore();
      });

      // Draw nodes
      graphNodes.forEach(n => {
        const isSelected = selectedElement && selectedElement.type === 'node' && selectedElement.data.id === n.id;
        const isHovered = hoveredElement && hoveredElement.type === 'node' && hoveredElement.data.id === n.id;
        const isConnectedToSelectedEdge = selectedElement && selectedElement.type === 'edge' && selectedElement.data.nodes.includes(n.id);

        const isDimmed = selectedElement && !isSelected && !isConnectedToSelectedEdge;
        const opacity = isDimmed ? 0.2 : 1.0;

        ctx.save();
        ctx.globalAlpha = opacity;

        // Glowing outer halo if active
        if (isSelected || isHovered || isConnectedToSelectedEdge) {
          ctx.beginPath();
          ctx.arc(n.x, n.y, n.radius + 8, 0, Math.PI * 2);
          ctx.fillStyle = n.color;
          ctx.globalAlpha = 0.25;
          ctx.fill();
          ctx.globalAlpha = opacity;
        }

        // Main node circle
        ctx.beginPath();
        ctx.arc(n.x, n.y, n.radius, 0, Math.PI * 2);
        ctx.fillStyle = '#0e1420';
        ctx.fill();
        ctx.lineWidth = (isSelected || isHovered) ? 3.5 : 2;
        ctx.strokeStyle = n.color;
        ctx.stroke();

        // Inner core
        ctx.beginPath();
        ctx.arc(n.x, n.y, n.radius * 0.45, 0, Math.PI * 2);
        ctx.fillStyle = n.color;
        ctx.fill();

        // Label
        ctx.font = (isSelected || isHovered) ? 'bold 12px sans-serif' : '11px sans-serif';
        ctx.textAlign = 'center';
        ctx.textBaseline = 'top';

        const labelY = n.y + n.radius + 5;
        // Shadow halo
        ctx.strokeStyle = 'rgba(7, 10, 16, 0.9)';
        ctx.lineWidth = 3;
        ctx.strokeText(n.label, n.x, labelY);

        ctx.fillStyle = (isSelected || isHovered) ? '#ffffff' : '#cbd5e1';
        ctx.fillText(n.label, n.x, labelY);

        ctx.restore();
      });

      ctx.restore();
    }

    function checkEdgeFilter(edge) {
      if (graphFilterMode === 'tense' && edge.tension <= 0.25) return false;
      if (graphFilterMode === 'resolved' && edge.tension > 0.25) return false;
      if (graphSearchQuery) {
        const q = graphSearchQuery.toLowerCase();
        const matchName = edge.name.toLowerCase().includes(q);
        const matchNodes = edge.nodes.some(nid => (nodeMap[nid] ? nodeMap[nid].label.toLowerCase().includes(q) : false));
        return matchName || matchNodes;
      }
      return true;
    }

    // --- Interactive Mouse Handlers ---
    function setupCanvasInteractions() {
      canvas.addEventListener('mousedown', e => {
        const mouse = screenToWorld(e.offsetX, e.offsetY);
        const hit = findHitElement(mouse.x, mouse.y);

        if (hit && hit.type === 'node') {
          draggedNode = hit.data;
          isPhysicsActive = true;
        } else {
          isDragging = true;
          dragStartX = e.clientX - panX;
          dragStartY = e.clientY - panY;
        }
      });

      window.addEventListener('mousemove', e => {
        const rect = canvas.getBoundingClientRect();
        const mx = e.clientX - rect.left;
        const my = e.clientY - rect.top;

        if (draggedNode) {
          const world = screenToWorld(mx, my);
          draggedNode.x = world.x;
          draggedNode.y = world.y;
          draggedNode.vx = 0;
          draggedNode.vy = 0;
        } else if (isDragging) {
          panX = e.clientX - dragStartX;
          panY = e.clientY - dragStartY;
        } else if (mx >= 0 && mx <= rect.width && my >= 0 && my <= rect.height) {
          const world = screenToWorld(mx, my);
          hoveredElement = findHitElement(world.x, world.y);
          canvas.style.cursor = hoveredElement ? 'pointer' : 'grab';
        }
      });

      window.addEventListener('mouseup', () => {
        isDragging = false;
        draggedNode = null;
      });

      canvas.addEventListener('wheel', e => {
        e.preventDefault();
        const zoomFactor = e.deltaY < 0 ? 1.12 : 0.89;
        const newZoom = Math.max(0.35, Math.min(3.0, zoom * zoomFactor));

        const rect = canvas.getBoundingClientRect();
        const mouseX = e.clientX - rect.left;
        const mouseY = e.clientY - rect.top;

        panX = mouseX - (mouseX - panX) * (newZoom / zoom);
        panY = mouseY - (mouseY - panY) * (newZoom / zoom);
        zoom = newZoom;
      }, { passive: false });

      canvas.addEventListener('click', e => {
        const mouse = screenToWorld(e.offsetX, e.offsetY);
        const hit = findHitElement(mouse.x, mouse.y);
        selectElement(hit);
      });
    }

    function screenToWorld(sx, sy) {
      return {
        x: (sx - panX) / zoom,
        y: (sy - panY) / zoom
      };
    }

    function findHitElement(wx, wy) {
      // 1. Check nodes first
      for (let i = graphNodes.length - 1; i >= 0; i--) {
        const n = graphNodes[i];
        const dx = wx - n.x;
        const dy = wy - n.y;
        if (Math.sqrt(dx * dx + dy * dy) <= n.radius + 6) {
          return { type: 'node', data: n };
        }
      }
      // 2. Check edge centroids
      for (let i = graphEdges.length - 1; i >= 0; i--) {
        const e = graphEdges[i];
        const dx = wx - e.cx;
        const dy = wy - e.cy;
        const cRadius = 14;
        if (Math.sqrt(dx * dx + dy * dy) <= cRadius) {
          return { type: 'edge', data: e };
        }
      }
      return null;
    }

    function selectElement(hit) {
      selectedElement = hit;
      if (!hit) {
        renderDefaultInspector();
      } else if (hit.type === 'node') {
        renderNodeInspector(hit.data);
      } else if (hit.type === 'edge') {
        renderEdgeInspector(hit.data);
      }
    }

    // --- Side Inspector Renderers ---
    function renderDefaultInspector() {
      const panel = document.getElementById('graphSidePanel');
      if (!panel) return;
      panel.innerHTML = `
        <div class="card-header">
          <div class="card-title-group">
            <h3 class="card-title">&#128302; Epistemic Inspector</h3>
            <span class="card-subtitle">Differential Cognition &amp; Tension Engine</span>
          </div>
        </div>
        <p class="card-desc">
          Click any <strong>Subsystem Node</strong> or <strong>Hyperedge Centroid (&tau;)</strong> to inspect dynamic multi-dimensional gap vectors and relational weights.
        </p>
        <div style="background: rgba(0,0,0,0.3); border-radius: 8px; padding: 1rem; border: 1px solid var(--border);">
          <div style="font-size: 0.75rem; font-family: var(--font-mono); color: var(--accent-cyan); margin-bottom: 0.5rem;">
            MATHEMATICAL FORMALISM:
          </div>
          <div style="font-size: 0.72rem; font-family: var(--font-mono); color: var(--text-muted); line-height: 1.5;">
            &bull; &Delta;(A,B) = D_code + &lambda;1*D_sim + &lambda;2*D_vis + &lambda;3*D_ctrl<br>
            &bull; &tau; = clamp(0.25*&Sigma;D_i, 0.0, 1.0)<br>
            &bull; W(t+1) = (1-&gamma;)*W(t) + &eta;*exp(-&tau;&sup2;/2&sigma;&sup2;)
          </div>
        </div>
        <div style="font-size: 0.72rem; color: var(--text-muted); font-family: var(--font-mono); line-height: 1.4;">
          <strong>Equilibrium Bridges:</strong> Green filaments connect verified Core simulation contracts to Godot Forward+ shaders and tactile hero controls.<br><br>
          <strong>High-Tension Gaps:</strong> Pulsing crimson dashed lines flag un-promoted staging algorithms awaiting Commander merge.
        </div>
      `;
    }

    function renderNodeInspector(node) {
      const panel = document.getElementById('graphSidePanel');
      if (!panel) return;

      const connectedEdges = graphEdges.filter(e => e.nodes.includes(node.id));
      let edgesHtml = '';
      connectedEdges.forEach(e => {
        const isTense = e.tension > 0.25;
        const color = isTense ? 'var(--accent-red)' : 'var(--accent-green)';
        edgesHtml += `
          <div style="padding: 0.5rem; background: rgba(0,0,0,0.25); border-radius: 6px; margin-bottom: 0.4rem; cursor: pointer; border-left: 3px solid ${color};" onclick="selectEdgeById('${e.id}')">
            <div style="font-size: 0.78rem; font-weight: 700; color: #fff;">${e.name}</div>
            <div style="font-size: 0.70rem; font-family: var(--font-mono); color: var(--text-muted);">Tension &tau;: <strong style="color: ${color}">${e.tension.toFixed(3)}</strong> | ${e.status}</div>
          </div>
        `;
      });

      panel.innerHTML = `
        <div class="card-header">
          <div class="card-title-group">
            <h3 class="card-title" style="color:${node.color}">${node.label}</h3>
            <span class="card-subtitle">${node.category}</span>
          </div>
          <span class="badge" style="background: rgba(0,229,255,0.15); color: var(--accent-cyan); border: 1px solid var(--accent-cyan);">NODE</span>
        </div>

        <div style="font-size: 0.72rem; font-family: var(--font-mono); background: rgba(0,0,0,0.3); padding: 0.5rem; border-radius: 6px; word-break: break-all;">
          <span style="color: var(--text-muted);">Authority File:</span><br>
          <code style="color: #cbd5e1;">${node.authorityFile}</code>
        </div>

        <div class="gap-bar-container">
          <div class="gap-bar-row">
            <div style="display: flex; justify-content: space-between;">
              <span class="meta-label">Relational Weight (W):</span>
              <span class="meta-val">${(node.weight * 100).toFixed(0)}%</span>
            </div>
            <div class="gap-bar-track">
              <div class="gap-bar-fill" style="width: ${(node.weight * 100)}%; background: ${node.color}"></div>
            </div>
          </div>
          <div class="gap-bar-row">
            <div style="display: flex; justify-content: space-between;">
              <span class="meta-label">Activation Level:</span>
              <span class="meta-val">${(node.activationLevel * 100).toFixed(0)}%</span>
            </div>
            <div class="gap-bar-track">
              <div class="gap-bar-fill" style="width: ${(node.activationLevel * 100)}%; background: var(--accent-purple)"></div>
            </div>
          </div>
        </div>

        <div>
          <div style="font-size: 0.75rem; font-weight: 700; color: var(--accent-cyan); margin-bottom: 0.5rem; text-transform: uppercase;">
            Connected Hyperedges (${connectedEdges.length}):
          </div>
          ${edgesHtml}
        </div>
      `;
    }

    function renderEdgeInspector(edge) {
      const panel = document.getElementById('graphSidePanel');
      if (!panel) return;

      const isTense = edge.tension > 0.25;
      const statusBadge = isTense 
        ? '<span class="badge status-staged">TENSE GAP</span>'
        : '<span class="badge status-live">EQUILIBRIUM</span>';

      const tensionColor = isTense ? 'var(--accent-red)' : 'var(--accent-green)';
      const gv = edge.gapVector || { syntacticGap: 0, simGap: 0, visualGap: 0, controlGap: 0 };

      let memberNodesHtml = '';
      edge.nodes.forEach(nid => {
        const n = nodeMap[nid];
        if (n) {
          memberNodesHtml += `
            <span class="legend-pill" style="cursor: pointer; padding: 2px 6px; background: rgba(0,0,0,0.3); border-radius: 4px; margin: 2px;" onclick="selectNodeById('${n.id}')">
              <span class="legend-dot" style="background:${n.color}"></span>${n.label.split('(')[0].trim()}
            </span>
          `;
        }
      });

      panel.innerHTML = `
        <div class="card-header">
          <div class="card-title-group">
            <h3 class="card-title">${edge.name}</h3>
            <span class="card-subtitle">Hyperedge ID: ${edge.id}</span>
          </div>
          ${statusBadge}
        </div>

        <p class="card-desc">${edge.description}</p>

        <div class="gap-bar-container">
          <div class="gap-bar-row">
            <div style="display: flex; justify-content: space-between;">
              <span class="meta-label">Differential Tension (&tau;):</span>
              <span class="meta-val" style="color: ${tensionColor}">${edge.tension.toFixed(3)}</span>
            </div>
            <div class="gap-bar-track">
              <div class="gap-bar-fill" style="width: ${(edge.tension * 100)}%; background: ${tensionColor}"></div>
            </div>
          </div>
          <div class="gap-bar-row">
            <div style="display: flex; justify-content: space-between;">
              <span class="meta-label">Hebbian Synaptic Weight (W):</span>
              <span class="meta-val">${edge.weight.toFixed(3)}</span>
            </div>
            <div class="gap-bar-track">
              <div class="gap-bar-fill" style="width: ${(edge.weight * 100)}%; background: var(--accent-cyan)"></div>
            </div>
          </div>
        </div>

        <div style="background: rgba(0,0,0,0.3); border-radius: 8px; padding: 0.85rem; border: 1px solid var(--border);">
          <div style="font-size: 0.72rem; font-family: var(--font-mono); color: var(--accent-cyan); margin-bottom: 0.6rem; text-transform: uppercase;">
            4-Way Differential Gap Vector:
          </div>
          
          <div class="gap-bar-row" style="margin-bottom: 0.4rem;">
            <div style="display:flex; justify-content:space-between;">
              <span class="meta-label">D_Code (Syntactic/Core):</span>
              <span class="meta-val">${(gv.syntacticGap * 100).toFixed(0)}%</span>
            </div>
            <div class="gap-bar-track"><div class="gap-bar-fill" style="width:${gv.syntacticGap * 100}%; background:var(--accent-amber)"></div></div>
          </div>

          <div class="gap-bar-row" style="margin-bottom: 0.4rem;">
            <div style="display:flex; justify-content:space-between;">
              <span class="meta-label">D_Sim (60Hz Unit Tests):</span>
              <span class="meta-val">${(gv.simGap * 100).toFixed(0)}%</span>
            </div>
            <div class="gap-bar-track"><div class="gap-bar-fill" style="width:${gv.simGap * 100}%; background:var(--accent-blue)"></div></div>
          </div>

          <div class="gap-bar-row" style="margin-bottom: 0.4rem;">
            <div style="display:flex; justify-content:space-between;">
              <span class="meta-label">D_Visual (Godot Shader):</span>
              <span class="meta-val">${(gv.visualGap * 100).toFixed(0)}%</span>
            </div>
            <div class="gap-bar-track"><div class="gap-bar-fill" style="width:${gv.visualGap * 100}%; background:var(--accent-purple)"></div></div>
          </div>

          <div class="gap-bar-row">
            <div style="display:flex; justify-content:space-between;">
              <span class="meta-label">D_Control (Tactile / MainWorld):</span>
              <span class="meta-val">${(gv.controlGap * 100).toFixed(0)}%</span>
            </div>
            <div class="gap-bar-track"><div class="gap-bar-fill" style="width:${gv.controlGap * 100}%; background:var(--accent-green)"></div></div>
          </div>
        </div>

        <div>
          <div style="font-size: 0.72rem; font-weight: 700; color: var(--accent-cyan); margin-bottom: 0.4rem; text-transform: uppercase;">
            Member Subsystems (${edge.nodes.length}):
          </div>
          <div style="display: flex; flex-wrap: wrap;">
            ${memberNodesHtml}
          </div>
        </div>
      `;
    }

    function selectNodeById(id) {
      const n = nodeMap[id];
      if (n) selectElement({ type: 'node', data: n });
    }

    function selectEdgeById(id) {
      const e = edgeMap[id];
      if (e) selectElement({ type: 'edge', data: e });
    }

    // --- Graph Filter Controls ---
    function setGraphFilter(mode, btn) {
      graphFilterMode = mode;
      document.querySelectorAll('#graphView .filter-btn').forEach(b => {
        if (b.id !== 'togglePhysicsBtn' && !b.innerText.includes('Reset')) {
          b.classList.remove('active');
        }
      });
      btn.classList.add('active');
    }

    function filterGraph() {
      graphSearchQuery = document.getElementById('graphSearchInput').value;
    }

    function resetGraphView() {
      panX = canvas.clientWidth / 2;
      panY = canvas.clientHeight / 2;
      zoom = 1.0;
      selectedElement = null;
      renderDefaultInspector();
    }

    function togglePhysics() {
      isPhysicsActive = !isPhysicsActive;
      const btn = document.getElementById('togglePhysicsBtn');
      if (btn) {
        btn.innerText = isPhysicsActive ? 'Pause Dynamics' : 'Resume Dynamics';
        if (isPhysicsActive) btn.classList.add('active');
        else btn.classList.remove('active');
      }
    }
'@

    $html = @"
<!DOCTYPE html>
<html lang="en">
<head>
  <meta charset="UTF-8">
  <meta name="viewport" content="width=device-width, initial-scale=1.0">
  <title>Project Chimera — Live Feature Gap &amp; Epistemic Hypergraph Radar</title>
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

    /* View Switcher */
    .view-switcher-bar {
      display: flex;
      gap: 0.5rem;
      margin-bottom: 1.5rem;
      background: var(--bg-surface);
      padding: 0.35rem;
      border-radius: 10px;
      border: 1px solid var(--border);
      width: fit-content;
    }
    .view-switch-btn {
      background: transparent;
      border: none;
      color: var(--text-muted);
      font-family: var(--font-mono);
      font-size: 0.85rem;
      padding: 0.5rem 1.25rem;
      border-radius: 6px;
      cursor: pointer;
      transition: all 0.2s;
    }
    .view-switch-btn:hover { color: #fff; }
    .view-switch-btn.active {
      background: var(--border-bright);
      color: var(--accent-cyan);
      box-shadow: 0 0 10px rgba(0, 229, 255, 0.2);
    }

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

    /* Graph Section Styles */
    .graph-container {
      display: grid;
      grid-template-columns: 1fr 380px;
      gap: 1.5rem;
      height: 720px;
    }
    .canvas-wrapper {
      position: relative;
      background: var(--bg-surface);
      border: 1px solid var(--border);
      border-radius: 12px;
      overflow: hidden;
      box-shadow: inset 0 0 40px rgba(0,0,0,0.7);
    }
    #hypergraphCanvas {
      width: 100%;
      height: 100%;
      cursor: grab;
      display: block;
    }
    #hypergraphCanvas:active { cursor: grabbing; }
    .graph-side-panel {
      background: var(--bg-card);
      border: 1px solid var(--border);
      border-radius: 12px;
      padding: 1.35rem;
      display: flex;
      flex-direction: column;
      gap: 1.1rem;
      overflow-y: auto;
    }
    .graph-legend {
      position: absolute;
      top: 14px;
      left: 16px;
      display: flex;
      flex-wrap: wrap;
      gap: 0.75rem;
      background: rgba(14, 20, 32, 0.85);
      backdrop-filter: blur(8px);
      padding: 0.45rem 0.85rem;
      border-radius: 8px;
      border: 1px solid var(--border);
      pointer-events: none;
    }
    .legend-pill {
      display: inline-flex;
      align-items: center;
      gap: 0.35rem;
      font-size: 0.72rem;
      font-family: var(--font-mono);
      color: var(--text-muted);
    }
    .legend-dot { width: 8px; height: 8px; border-radius: 50%; }
    .legend-line { width: 16px; height: 3px; border-radius: 1px; }
    .legend-line.dashed { border-top: 2px dashed #ff1744; height: 0; }
    .graph-overlay-hint {
      position: absolute;
      bottom: 12px;
      left: 16px;
      font-size: 0.72rem;
      font-family: var(--font-mono);
      color: var(--text-muted);
      background: rgba(7, 10, 16, 0.85);
      padding: 4px 12px;
      border-radius: 6px;
      border: 1px solid var(--border);
      pointer-events: none;
    }
    .gap-bar-container { display: flex; flex-direction: column; gap: 0.5rem; }
    .gap-bar-row { display: flex; flex-direction: column; gap: 0.2rem; font-size: 0.75rem; font-family: var(--font-mono); }
    .gap-bar-track { height: 6px; background: rgba(255,255,255,0.08); border-radius: 3px; overflow: hidden; }
    .gap-bar-fill { height: 100%; border-radius: 3px; transition: width 0.3s ease; }

    footer { border-top: 1px solid var(--border); padding: 1.5rem 2rem; text-align: center; font-size: 0.75rem; color: var(--text-muted); font-family: var(--font-mono); }
  </style>
</head>
<body>
  <header>
    <div class="brand">
      <div class="brand-logo">&#x26A0;</div>
      <div>
        <div class="brand-title">Project Chimera &#8212; Feature Gap &amp; Epistemic Hypergraph Radar</div>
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
    <div class="view-switcher-bar">
      <button id="viewBtnCards" class="view-switch-btn active" onclick="switchView('cards')">&#128202; Feature Modules ($($moduleReports.Count))</button>
      <button id="viewBtnGraph" class="view-switch-btn" onclick="switchView('graph')">&#127760; Epistemic Neural Hypergraph ($hgNodesCount Nodes / $hgEdgesCount Edges)</button>
    </div>

    <!-- 1. Feature Cards View -->
    <div id="cardsView">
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
    </div>

    <!-- 2. Epistemic Neural Hypergraph View -->
    <div id="graphView" style="display: none;">
      <section class="summary-strip">
        <div class="metric-card">
          <span class="metric-val val-cyan">$hgNodesCount</span>
          <span class="metric-label">Subsystem Nodes</span>
        </div>
        <div class="metric-card">
          <span class="metric-val val-purple">$hgEdgesCount</span>
          <span class="metric-label">Cognitive Hyperedges</span>
        </div>
        <div class="metric-card">
          <span class="metric-val val-green">$hgBridges</span>
          <span class="metric-label">Resolved Bridges (&tau; &le; 0.25)</span>
        </div>
        <div class="metric-card">
          <span class="metric-val val-amber">$hgTenseGaps</span>
          <span class="metric-label">Active High-Tension Gaps</span>
        </div>
        <div class="metric-card">
          <span class="metric-val val-purple">$hgMeanTension</span>
          <span class="metric-label">Mean Network Tension</span>
        </div>
      </section>

      <div class="controls">
        <input type="text" id="graphSearchInput" class="search-input" placeholder="Filter nodes or edges (e.g. avalanche, magma, shader)..." oninput="filterGraph()">
        <button class="filter-btn active" onclick="setGraphFilter('all', this)">All Hyperedges ($hgEdgesCount)</button>
        <button class="filter-btn" onclick="setGraphFilter('tense', this)">High-Tension Gaps ($hgTenseGaps)</button>
        <button class="filter-btn" onclick="setGraphFilter('resolved', this)">Resolved Bridges ($hgBridges)</button>
        <button class="filter-btn" onclick="resetGraphView()">Reset View &bull; Center</button>
        <button class="filter-btn" id="togglePhysicsBtn" onclick="togglePhysics()">Pause Dynamics</button>
      </div>

      <div class="graph-container">
        <div class="canvas-wrapper">
          <canvas id="hypergraphCanvas"></canvas>
          <div class="graph-legend">
            <span class="legend-pill"><span class="legend-dot" style="background:#00e5ff"></span>Core Sim</span>
            <span class="legend-pill"><span class="legend-dot" style="background:#b388ff"></span>Godot Presentation</span>
            <span class="legend-pill"><span class="legend-dot" style="background:#00e676"></span>Tactile Gameplay</span>
            <span class="legend-pill"><span class="legend-dot" style="background:#00f59b"></span>Biological Ecology</span>
            <span class="legend-pill"><span class="legend-dot" style="background:#ff4081"></span>Social Psychology</span>
            <span class="legend-pill"><span class="legend-dot" style="background:#ffab00"></span>Architectural Invariant</span>
            <span class="legend-pill"><span class="legend-dot" style="background:#ffd54f"></span>Living Wiki</span>
            <span class="legend-pill"><span class="legend-line" style="background:#00e676"></span>Resolved Bridge</span>
            <span class="legend-pill"><span class="legend-line dashed"></span>Tense Gap</span>
          </div>
          <div class="graph-overlay-hint">
            Click node or edge centroid to inspect &bull; Drag nodes &bull; Scroll to zoom &bull; Drag canvas to pan
          </div>
        </div>

        <aside id="graphSidePanel" class="graph-side-panel">
          <!-- Populated dynamically via JS -->
        </aside>
      </div>
    </div>
  </main>

  <footer>
    Project Chimera &#8226; Generated by <code>scripts/audit_feature_gaps.ps1</code> &#8226; Epistemic Neural Hypergraph Enabled
  </footer>

  <script>
    window.hypergraphData = $topologyJson;
  </script>
  <script>
$jsGraphLogic
  </script>
</body>
</html>
"@

    [System.IO.File]::WriteAllText($htmlOutputPath, $html, [System.Text.Encoding]::UTF8)
    Write-Host "Generated live Feature Gap & Epistemic Hypergraph Radar: $htmlOutputPath"
}
