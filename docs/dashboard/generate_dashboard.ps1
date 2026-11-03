# Project Chimera — Executive Tooling Hub & Shortcut Launchpad Generator
# Generates a sleek, instant-access Command Center in docs/dashboard/index.html
# Designed for the User, Testers, and Developers to launch any visualizer, tool, doc, or test with 1 click.

$outputFile = Join-Path $PSScriptRoot "index.html"
Write-Host "Assembling Project Chimera Executive Tooling Hub at $outputFile..."

$html = @'
<!DOCTYPE html>
<html lang="en">
<head>
  <meta charset="UTF-8">
  <meta name="viewport" content="width=device-width, initial-scale=1.0">
  <title>Project Chimera &#8212; Executive Tooling Hub &amp; Visualizer Launchpad</title>
  <style>
    :root {
      --bg-dark: #080b11;
      --bg-card: #101622;
      --bg-card-hover: #162032;
      --border: #1a2638;
      --border-focus: #00e5ff;
      --text: #e2e8f0;
      --text-muted: #8292aa;
      --accent-blue: #2979ff;
      --accent-cyan: #00e5ff;
      --accent-green: #00e676;
      --accent-amber: #ffab00;
      --accent-purple: #d500f9;
      --accent-red: #ff1744;
      --font-mono: 'JetBrains Mono', 'Fira Code', Consolas, monospace;
      --font-sans: -apple-system, BlinkMacSystemFont, 'Segoe UI', Roboto, Helvetica, Arial, sans-serif;
    }

    * { box-sizing: border-box; margin: 0; padding: 0; }

    body {
      background: var(--bg-dark);
      color: var(--text);
      font-family: var(--font-sans);
      line-height: 1.5;
      min-height: 100vh;
      display: flex;
      flex-direction: column;
      background-image: 
        radial-gradient(rgba(41, 121, 255, 0.08) 1px, transparent 1px),
        linear-gradient(to bottom, rgba(16, 22, 34, 0.7), rgba(8, 11, 17, 0.95));
      background-size: 24px 24px, 100% 100%;
    }

    /* Top Navigation Header */
    header {
      background: rgba(16, 22, 34, 0.95);
      backdrop-filter: blur(12px);
      border-bottom: 1px solid var(--border);
      padding: 0.85rem 2rem;
      display: flex;
      justify-content: space-between;
      align-items: center;
      position: sticky;
      top: 0;
      z-index: 100;
      box-shadow: 0 4px 20px rgba(0, 0, 0, 0.5);
    }

    .brand {
      display: flex;
      align-items: center;
      gap: 0.9rem;
    }

    .brand-logo {
      width: 38px;
      height: 38px;
      background: linear-gradient(135deg, var(--accent-cyan), var(--accent-blue));
      border-radius: 8px;
      display: flex;
      align-items: center;
      justify-content: center;
      font-weight: 900;
      color: #000;
      font-family: var(--font-mono);
      font-size: 1.3rem;
      box-shadow: 0 0 16px rgba(0, 229, 255, 0.4);
    }

    .brand-title {
      font-weight: 800;
      font-size: 1.25rem;
      letter-spacing: -0.02em;
      color: #fff;
    }

    .brand-badge {
      font-size: 0.7rem;
      background: rgba(0, 229, 255, 0.12);
      border: 1px solid rgba(0, 229, 255, 0.35);
      color: var(--accent-cyan);
      padding: 2px 8px;
      border-radius: 12px;
      font-family: var(--font-mono);
      font-weight: 700;
    }

    /* Search & Filter Bar */
    .search-bar {
      display: flex;
      align-items: center;
      gap: 0.5rem;
      background: rgba(8, 11, 17, 0.8);
      border: 1px solid var(--border);
      border-radius: 8px;
      padding: 0.4rem 0.9rem;
      width: 320px;
      transition: all 0.2s;
    }

    .search-bar:focus-within {
      border-color: var(--accent-cyan);
      box-shadow: 0 0 14px rgba(0, 229, 255, 0.25);
    }

    .search-input {
      background: transparent;
      border: none;
      outline: none;
      color: #fff;
      font-size: 0.82rem;
      font-family: var(--font-mono);
      width: 100%;
    }

    .search-input::placeholder { color: var(--text-muted); }

    /* Top Telemetry Strip */
    .telemetry-strip {
      background: rgba(16, 22, 34, 0.6);
      border-bottom: 1px solid var(--border);
      padding: 0.45rem 2rem;
      display: flex;
      gap: 2rem;
      font-size: 0.78rem;
      font-family: var(--font-mono);
      color: var(--text-muted);
      flex-wrap: wrap;
    }

    .telemetry-item { display: flex; align-items: center; gap: 0.5rem; }
    .telemetry-val { font-weight: 700; color: var(--accent-cyan); }
    .status-dot {
      width: 8px; height: 8px; border-radius: 50%;
      background: var(--accent-green);
      box-shadow: 0 0 10px var(--accent-green);
    }

    /* Main Container */
    main {
      flex: 1;
      max-width: 1500px;
      margin: 0 auto;
      padding: 2rem;
      width: 100%;
    }

    /* Section Styling */
    .section-title {
      font-size: 1.15rem;
      font-weight: 800;
      color: #fff;
      margin-bottom: 1rem;
      display: flex;
      align-items: center;
      gap: 0.6rem;
      letter-spacing: -0.01em;
    }

    .section-desc {
      font-size: 0.84rem;
      color: var(--text-muted);
      margin-bottom: 1.25rem;
      margin-top: -0.5rem;
    }

    .shortcut-grid {
      display: grid;
      grid-template-columns: repeat(auto-fill, minmax(330px, 1fr));
      gap: 1.25rem;
      margin-bottom: 2.5rem;
    }

    /* Shortcut Card */
    .shortcut-card {
      background: var(--bg-card);
      border: 1px solid var(--border);
      border-radius: 10px;
      padding: 1.25rem;
      transition: all 0.22s cubic-bezier(0.16, 1, 0.3, 1);
      display: flex;
      flex-direction: column;
      justify-content: space-between;
      position: relative;
      text-decoration: none;
      color: inherit;
    }

    .shortcut-card:hover {
      border-color: var(--accent-cyan);
      background: var(--bg-card-hover);
      transform: translateY(-3px);
      box-shadow: 0 8px 24px rgba(0, 0, 0, 0.5);
    }

    .card-top {
      display: flex;
      justify-content: space-between;
      align-items: flex-start;
      margin-bottom: 0.75rem;
    }

    .card-icon-wrap {
      width: 42px;
      height: 42px;
      border-radius: 8px;
      display: flex;
      align-items: center;
      justify-content: center;
      font-size: 1.35rem;
      background: rgba(255, 255, 255, 0.04);
      border: 1px solid rgba(255, 255, 255, 0.08);
    }

    .card-badge {
      font-size: 0.68rem;
      font-family: var(--font-mono);
      font-weight: 700;
      padding: 2px 7px;
      border-radius: 4px;
      text-transform: uppercase;
    }

    .badge-live { background: rgba(0, 230, 118, 0.15); color: var(--accent-green); border: 1px solid rgba(0, 230, 118, 0.35); }
    .badge-wiki { background: rgba(0, 229, 255, 0.15); color: var(--accent-cyan); border: 1px solid rgba(0, 229, 255, 0.35); }
    .badge-tool { background: rgba(255, 171, 0, 0.15); color: var(--accent-amber); border: 1px solid rgba(255, 171, 0, 0.35); }
    .badge-core { background: rgba(213, 0, 249, 0.15); color: var(--accent-purple); border: 1px solid rgba(213, 0, 249, 0.35); }

    .card-title {
      font-size: 1.05rem;
      font-weight: 800;
      color: #fff;
      margin-bottom: 0.35rem;
    }

    .card-desc {
      font-size: 0.82rem;
      color: var(--text-muted);
      line-height: 1.45;
      margin-bottom: 1rem;
      flex: 1;
    }

    .card-action-bar {
      display: flex;
      justify-content: space-between;
      align-items: center;
      padding-top: 0.65rem;
      border-top: 1px solid rgba(255, 255, 255, 0.05);
      font-size: 0.76rem;
      font-family: var(--font-mono);
    }

    .action-btn {
      color: var(--accent-cyan);
      display: inline-flex;
      align-items: center;
      gap: 0.35rem;
      font-weight: 700;
    }

    /* CLI Shortcut Strip */
    .cli-box {
      background: #0b0f16;
      border: 1px solid var(--border);
      border-radius: 8px;
      padding: 0.85rem 1rem;
      display: flex;
      justify-content: space-between;
      align-items: center;
      margin-bottom: 0.75rem;
      font-family: var(--font-mono);
      font-size: 0.8rem;
    }

    .cli-code {
      color: #cbd5e1;
      white-space: nowrap;
      overflow: hidden;
      text-overflow: ellipsis;
      margin-right: 1rem;
    }

    .copy-btn {
      background: rgba(41, 121, 255, 0.15);
      border: 1px solid rgba(41, 121, 255, 0.4);
      color: var(--accent-cyan);
      padding: 0.35rem 0.75rem;
      border-radius: 5px;
      font-size: 0.72rem;
      cursor: pointer;
      white-space: nowrap;
      transition: all 0.2s;
    }

    .copy-btn:hover {
      background: var(--accent-blue);
      color: #fff;
      box-shadow: 0 0 10px rgba(41, 121, 255, 0.4);
    }

    /* Floating Toast */
    #toastMsg {
      position: fixed;
      bottom: 24px;
      right: 24px;
      background: var(--accent-blue);
      color: #fff;
      padding: 0.75rem 1.25rem;
      border-radius: 8px;
      font-size: 0.82rem;
      font-family: var(--font-mono);
      font-weight: 600;
      box-shadow: 0 4px 20px rgba(0, 0, 0, 0.6);
      display: none;
      z-index: 3000;
    }

    footer {
      background: rgba(16, 22, 34, 0.7);
      border-top: 1px solid var(--border);
      padding: 1.25rem 2rem;
      font-size: 0.78rem;
      color: var(--text-muted);
      text-align: center;
      font-family: var(--font-mono);
    }
  </style>
</head>
<body>

  <!-- Top Header -->
  <header>
    <div class="brand">
      <div class="brand-logo">&#967;</div>
      <div>
        <div style="display:flex; align-items:center; gap:0.5rem;">
          <span class="brand-title">PROJECT CHIMERA</span>
          <span class="brand-badge">EXECUTIVE TOOLING &amp; LAUNCHPAD</span>
        </div>
        <div style="font-size:0.72rem; color:var(--text-muted);">
          Unified Command Center for Users, Testers &amp; Developers
        </div>
      </div>
    </div>

    <!-- Quick Search -->
    <div class="search-bar">
      <span>&#128269;</span>
      <input type="text" id="searchInput" class="search-input" placeholder="Filter shortcuts (wiki, godot, test, df)..." oninput="filterShortcuts()">
    </div>
  </header>

  <!-- Telemetry Bar -->
  <div class="telemetry-strip">
    <div class="telemetry-item">
      <span class="status-dot"></span>
      <span>Build:</span>
      <span class="telemetry-val">Godot 4.7.2 Mono (.NET 8.0)</span>
    </div>
    <div class="telemetry-item">
      <span>Total Tests:</span>
      <span class="telemetry-val">462 / 462 Passing (100% Green)</span>
    </div>
    <div class="telemetry-item">
      <span>Headless Boot:</span>
      <span class="telemetry-val">Exit Code 0 (Clean Boot)</span>
    </div>
    <div class="telemetry-item">
      <span>Active Milestone:</span>
      <span class="telemetry-val">Tactile Caverns, Fluids &amp; Infinite Voxel Streaming</span>
    </div>
    <div class="telemetry-item">
      <span>Invariants:</span>
      <span class="telemetry-val">0 Godot in Core &bull; 60Hz Discrete Ticks &bull; 0 GC Alloc</span>
    </div>
  </div>

  <!-- Main Content -->
  <main>

    <!-- SECTION 1: VISUALIZERS & LIVING WIKI -->
    <div class="section-title">&#128214; Interactive Visualizers &amp; Living Wikis</div>
    <div class="section-desc">Searchable architecture specifications, living sub-wikis for each game pillar, and block diagrams.</div>
    <div class="shortcut-grid">
      
      <!-- Living Wiki Hub -->
      <a href="../../wiki/index.html" class="shortcut-card" target="_blank">
        <div class="card-top">
          <div class="card-icon-wrap" style="color:var(--accent-cyan);">&#128214;</div>
          <span class="card-badge badge-wiki">51 Articles</span>
        </div>
        <div class="card-title">Living Software Engineering Wiki</div>
        <div class="card-desc">Compiled, searchable master wiki covering C4 architecture diagrams, system block diagrams, and engineering guides.</div>
        <div class="card-action-bar">
          <span style="color:var(--text-muted);">wiki/index.html</span>
          <span class="action-btn">Open Web App &rarr;</span>
        </div>
      </a>

      <!-- Dwarf Fortress Living Sub-Wiki -->
      <a href="../../wiki/dwarf_fortress/README.md" class="shortcut-card" target="_blank">
        <div class="card-top">
          <div class="card-icon-wrap" style="color:var(--accent-amber);">&#9935;&#65039;</div>
          <span class="card-badge badge-tool">13 Subsystems</span>
        </div>
        <div class="card-title">Dwarf Fortress Deep-Sim Sub-Wiki</div>
        <div class="card-desc">Detailed physical mechanics: 6 stress tensors, 0-7 fluid hydrostatic pressure, Urist thermal scale, minecarts, syndromes.</div>
        <div class="card-action-bar">
          <span style="color:var(--text-muted);">wiki/dwarf_fortress/</span>
          <span class="action-btn">Read Sub-Wiki &rarr;</span>
        </div>
      </a>

      <!-- RimWorld Micro-Psychology Sub-Wiki -->
      <a href="../../wiki/rimworld/README.md" class="shortcut-card" target="_blank">
        <div class="card-top">
          <div class="card-icon-wrap" style="color:var(--accent-purple);">&#129504;</div>
          <span class="card-badge badge-core">11 Articles</span>
        </div>
        <div class="card-title">RimWorld Psychology &amp; Social Sub-Wiki</div>
        <div class="card-desc">Continuous mood equilibrium ODEs, MTBDays Poisson mental break FSM, 3D voxel rigs, fantasy alchemy, and runic grafts.</div>
        <div class="card-action-bar">
          <span style="color:var(--text-muted);">wiki/rimworld/</span>
          <span class="action-btn">Read Sub-Wiki &rarr;</span>
        </div>
      </a>

      <!-- Rain World Autonomous Ecology Sub-Wiki -->
      <a href="../../wiki/rain_world/README.md" class="shortcut-card" target="_blank">
        <div class="card-top">
          <div class="card-icon-wrap" style="color:var(--accent-green);">&#129422;</div>
          <span class="card-badge badge-live">7 Articles</span>
        </div>
        <div class="card-title">Rain World Autonomous Ecology Sub-Wiki</div>
        <div class="card-desc">3D Verlet ragdoll physics (SegmentedBodyChunk3D), 5-tier Lindeman trophic cascades, sensory occlusion, diluvian rain hazard.</div>
        <div class="card-action-bar">
          <span style="color:var(--text-muted);">wiki/rain_world/</span>
          <span class="action-btn">Read Sub-Wiki &rarr;</span>
        </div>
      </a>

      <!-- C4 Architecture Diagrams -->
      <a href="../../wiki/architecture/application_block_diagram.md" class="shortcut-card" target="_blank">
        <div class="card-top">
          <div class="card-icon-wrap" style="color:var(--accent-blue);">&#9881;&#65039;</div>
          <span class="card-badge badge-wiki">C4 Level 2/3</span>
        </div>
        <div class="card-title">C4 Container &amp; Component Diagrams</div>
        <div class="card-desc">Detailed architectural block diagrams mapping Chimera.Core (.NET 8.0) and Godot 4.7.2 Mono presentation boundary.</div>
        <div class="card-action-bar">
          <span style="color:var(--text-muted);">wiki/architecture/</span>
          <span class="action-btn">View Architecture &rarr;</span>
        </div>
      </a>

      <!-- Narrative & Voice Architecture -->
      <a href="../NARRATIVE_AND_VOICE_ARCHITECTURE.md" class="shortcut-card" target="_blank">
        <div class="card-top">
          <div class="card-icon-wrap" style="color:var(--accent-red);">&#127908;</div>
          <span class="card-badge badge-core">Phase 9 Spec</span>
        </div>
        <div class="card-title">Narrative Director &amp; Voice Blueprint</div>
        <div class="card-desc">Complete triad design: Local Ollama LLM director, Whisper STT voice commands, and Piper ONNX neural speech synthesis.</div>
        <div class="card-action-bar">
          <span style="color:var(--text-muted);">docs/NARRATIVE_AND_VOICE...</span>
          <span class="action-btn">Read Blueprint &rarr;</span>
        </div>
      </a>

    </div>

    <!-- SECTION 2: ONE-CLICK EXECUTABLES & RUNNERS -->
    <div class="section-title">&#127918; Game Engine, Runners &amp; Test Suite</div>
    <div class="section-desc">One-click batch launchers to boot the game, open the Godot editor, or run all tests.</div>
    <div class="shortcut-grid">

      <!-- Launch Interactive Game -->
      <a class="shortcut-card" href="../../run_game.bat" title="Click to launch run_game.bat directly">
        <div class="card-top">
          <div class="card-icon-wrap" style="color:var(--accent-green);">&#127918;</div>
          <span class="card-badge badge-live">Game Launcher</span>
        </div>
        <div class="card-title">Launch Godot 3D Sandbox</div>
        <div class="card-desc">Builds Chimera.sln and launches Godot 4.7.2 Mono interactive 3D simulation with swept hero camera, pawns, and weather.</div>
        <div style="background:rgba(0, 230, 118, 0.1); border:1px solid rgba(0, 230, 118, 0.25); border-radius:6px; padding:6px 10px; margin-bottom:0.75rem; font-size:0.75rem; color:#4ade80;">
          &#128421;&#65039; <b>Desktop Shortcut Ready:</b> You also have a 1-click icon on your Windows Desktop: <b>Play Project Chimera (3D Game)</b>
        </div>
        <div class="card-action-bar">
          <span style="color:var(--text-muted);">run_game.bat</span>
          <span class="action-btn" style="background:var(--accent-green); color:#000; font-weight:800; border-color:var(--accent-green);">&#9654; Launch Game</span>
        </div>
      </a>

      <!-- Open Godot Editor -->
      <a class="shortcut-card" href="../../open_editor.bat" title="Click to open Godot Project Editor">
        <div class="card-top">
          <div class="card-icon-wrap" style="color:var(--accent-blue);">&#128736;&#65039;</div>
          <span class="card-badge badge-tool">Godot 4 Editor</span>
        </div>
        <div class="card-title">Open Godot 4.7.2 Project Editor</div>
        <div class="card-desc">Opens the Project Chimera presentation scene tree, voxel shaders, and camera controller inside Godot 4.7.2 Mono editor.</div>
        <div class="card-action-bar">
          <span style="color:var(--text-muted);">open_editor.bat</span>
          <span class="action-btn" style="background:var(--accent-blue); color:#fff; font-weight:800; border-color:var(--accent-blue);">&#128736; Open Editor</span>
        </div>
      </a>

      <!-- Run Test Suite -->
      <a class="shortcut-card" href="../../run_tests.bat" title="Click to run full test suite">
        <div class="card-top">
          <div class="card-icon-wrap" style="color:var(--accent-cyan);">&#9889;</div>
          <span class="card-badge badge-live">462/462 Tests</span>
        </div>
        <div class="card-title">Run Full Test Suite</div>
        <div class="card-desc">Executes all 462 unit, concurrency, and architecture tests across Chimera.Tests and Chimera.Staging.DwarfFortress.Tests.</div>
        <div class="card-action-bar">
          <span style="color:var(--text-muted);">run_tests.bat</span>
          <span class="action-btn" style="background:var(--accent-cyan); color:#000; font-weight:800; border-color:var(--accent-cyan);">&#9889; Run Tests</span>
        </div>
      </a>

      <!-- Recompile Living Wiki -->
      <a class="shortcut-card" href="../../rebuild_wiki.bat" title="Click to recompile Living Wiki">
        <div class="card-top">
          <div class="card-icon-wrap" style="color:var(--accent-purple);">&#128257;</div>
          <span class="card-badge badge-wiki">Wiki Compiler</span>
        </div>
        <div class="card-title">Recompile Living Wiki</div>
        <div class="card-desc">Scans all 51 markdown articles in wiki/ and recompiles the standalone interactive wiki/index.html viewer.</div>
        <div class="card-action-bar">
          <span style="color:var(--text-muted);">rebuild_wiki.bat</span>
          <span class="action-btn" style="background:var(--accent-purple); color:#fff; font-weight:800; border-color:var(--accent-purple);">&#128257; Rebuild</span>
        </div>
      </a>

        <div class="card-action-bar">
          <span style="color:var(--text-muted);">rebuild_wiki.bat</span>
          <button class="copy-btn">Click to Copy Command</button>
        </div>
      </div>

    </div>

    <!-- SECTION 3: CORE SPECS, GAP AUDITS & PROPOSALS -->
    <div class="section-title">&#128203; Architectural SSOTs, Protocols &amp; Audits</div>
    <div class="section-desc">Single Sources of Truth governing simulation invariants, cross-chat synchronization, and test audits.</div>
    <div class="shortcut-grid">

      <!-- PRD Master -->
      <a href="../PRD_MASTER.md" class="shortcut-card" target="_blank">
        <div class="card-top">
          <div class="card-icon-wrap" style="color:var(--accent-cyan);">&#128220;</div>
          <span class="card-badge badge-core">PRD Master</span>
        </div>
        <div class="card-title">Master Product Requirements Document</div>
        <div class="card-desc">Supreme technical design document: the 4 Pillars, continuous mathematical slider engine, and simulation invariants.</div>
        <div class="card-action-bar">
          <span style="color:var(--text-muted);">docs/PRD_MASTER.md</span>
          <span class="action-btn">Read Doc &rarr;</span>
        </div>
      </a>

      <!-- Cross-Chat Sync & Proposal Bus -->
      <a href="../MASTER_PLAN_SYNC.json" class="shortcut-card" target="_blank">
        <div class="card-top">
          <div class="card-icon-wrap" style="color:var(--accent-purple);">&#128257;</div>
          <span class="card-badge badge-core">Machine JSON</span>
        </div>
        <div class="card-title">Cross-Chat Proposal Bus (JSON)</div>
        <div class="card-desc">Structured, machine-readable clearinghouse read by LLMs to track file ownership, active milestones, and approved proposals.</div>
        <div class="card-action-bar">
          <span style="color:var(--text-muted);">docs/MASTER_PLAN_SYNC.json</span>
          <span class="action-btn">View JSON &rarr;</span>
        </div>
      </a>

      <!-- Latest Gap Analysis Audit -->
      <a href="../GAP_ANALYSIS_LATEST.md" class="shortcut-card" target="_blank">
        <div class="card-top">
          <div class="card-icon-wrap" style="color:var(--accent-green);">&#128202;</div>
          <span class="card-badge badge-live">Delta Audit</span>
        </div>
        <div class="card-title">Latest Gap Analysis Report</div>
        <div class="card-desc">Comprehensive delta audit tracking implementation progress against PRD specifications, invariant compliance, and test suites.</div>
        <div class="card-action-bar">
          <span style="color:var(--text-muted);">docs/GAP_ANALYSIS_LATEST.md</span>
          <span class="action-btn">View Report &rarr;</span>
        </div>
      </a>

      <!-- Handoff State -->
      <a href="../../HANDOFF_STATE.md" class="shortcut-card" target="_blank">
        <div class="card-top">
          <div class="card-icon-wrap" style="color:var(--accent-blue);">&#129309;</div>
          <span class="card-badge badge-tool">Active Registry</span>
        </div>
        <div class="card-title">Current Handoff State Registry</div>
        <div class="card-desc">Live multi-conversation state file recording recent deliverables, verification commands, and workstream updates.</div>
        <div class="card-action-bar">
          <span style="color:var(--text-muted);">HANDOFF_STATE.md</span>
          <span class="action-btn">View Handoff &rarr;</span>
        </div>
      </a>

      <!-- Naming & Contract Dictionary -->
      <a href="../NAMING_AND_CONTRACT_DICTIONARY.md" class="shortcut-card" target="_blank">
        <div class="card-top">
          <div class="card-icon-wrap" style="color:var(--accent-cyan);">&#128218;</div>
          <span class="card-badge badge-core">Dictionary</span>
        </div>
        <div class="card-title">Universal Naming &amp; Contract Dictionary</div>
        <div class="card-desc">Canonical naming standards, struct layouts, enum definitions, and interface contracts across Core and Presentation.</div>
        <div class="card-action-bar">
          <span style="color:var(--text-muted);">docs/NAMING_AND_CONTRACT...</span>
          <span class="action-btn">View Dictionary &rarr;</span>
        </div>
      </a>

      <!-- Always-On Agent Rules & Reference -->
      <a href="../../AGENTS.md" class="shortcut-card" target="_blank">
        <div class="card-top">
          <div class="card-icon-wrap" style="color:var(--accent-amber);">&#128295;</div>
          <span class="card-badge badge-core">&le; 20 KB Budget</span>
        </div>
        <div class="card-title">Always-On Rules &amp; Reference</div>
        <div class="card-desc">Core agent rules, 4 invariants, 3-chat studio topology, and paired relay Definition of Done with full companion manual.</div>
        <div class="card-action-bar">
          <span style="color:var(--text-muted);">AGENTS.md &bull; RULES_REF</span>
          <span class="action-btn">View Rules &rarr;</span>
        </div>
      </a>

      <!-- 3-Chat Studio Handoff Hub -->
      <a href="../handoffs/README.md" class="shortcut-card" target="_blank">
        <div class="card-top">
          <div class="card-icon-wrap" style="color:var(--accent-green);">&#128172;</div>
          <span class="card-badge badge-live">3 Standing Chats</span>
        </div>
        <div class="card-title">Dedicated Chat Handoff Hub</div>
        <div class="card-desc">Short, per-chat boot and handoff state files keeping 1-COMMANDER, 2-STAGING R&amp;D, and 3-SKILL UP &amp; WATCHDOG synchronized.</div>
        <div class="card-action-bar">
          <span style="color:var(--text-muted);">docs/handoffs/</span>
          <span class="action-btn">Open Handoffs &rarr;</span>
        </div>
      </a>

      <!-- Preemptive Foresight Ledger -->
      <a href="../PREEMPTIVE_FORESIGHT_LEDGER.md" class="shortcut-card" target="_blank">
        <div class="card-top">
          <div class="card-icon-wrap" style="color:var(--accent-red);">&#128221;</div>
          <span class="card-badge badge-live">9/9 Processed</span>
        </div>
        <div class="card-title">Preemptive Foresight Ledger</div>
        <div class="card-desc">Continuous clearinghouse of user warnings, corrections, blind spot post-mortems, and enacted systemic safeguards.</div>
        <div class="card-action-bar">
          <span style="color:var(--text-muted);">docs/PREEMPTIVE_FORESIGHT...</span>
          <span class="action-btn">View Ledger &rarr;</span>
        </div>
      </a>

    </div>

    <!-- SECTION 4: QUICK CLI COPY COMMANDS -->
    <div class="section-title">&#9889; Quick CLI Commands (PowerShell / Command Prompt)</div>
    <div class="section-desc">Click any command to copy it directly to your clipboard for instant terminal execution.</div>
    
    <div class="cli-box">
      <span class="cli-code">$env:Path = [Environment]::GetEnvironmentVariable("Path","Machine") + ";" + [Environment]::GetEnvironmentVariable("Path","User"); dotnet test Chimera.sln</span>
      <button class="copy-btn" onclick="copyText(this.previousElementSibling.innerText, 'Copied dotnet test command!')">Copy Test Command</button>
    </div>

    <div class="cli-box">
      <span class="cli-code">$env:Path = [Environment]::GetEnvironmentVariable("Path","Machine") + ";" + [Environment]::GetEnvironmentVariable("Path","User"); cd src\Chimera.Presentation.Godot; godot --headless --quit --verbose</span>
      <button class="copy-btn" onclick="copyText(this.previousElementSibling.innerText, 'Copied Godot headless check command!')">Copy Headless Check</button>
    </div>

    <div class="cli-box">
      <span class="cli-code">.\run_game.bat</span>
      <button class="copy-btn" onclick="copyText(this.previousElementSibling.innerText, 'Copied run_game.bat command!')">Copy Run Game</button>
    </div>

    <div class="cli-box">
      <span class="cli-code">.\open_editor.bat</span>
      <button class="copy-btn" onclick="copyText(this.previousElementSibling.innerText, 'Copied open_editor.bat command!')">Copy Open Editor</button>
    </div>

    <div class="cli-box">
      <span class="cli-code">powershell -ExecutionPolicy Bypass -File .\wiki\build_viewer.ps1</span>
      <button class="copy-btn" onclick="copyText(this.previousElementSibling.innerText, 'Copied wiki compiler command!')">Copy Wiki Build</button>
    </div>

  </main>

  <!-- Footer -->
  <footer>
    Project Chimera &bull; Pure C# Core (.NET 8.0) + Godot 4.7.2 Mono &bull; 4 Unbreakable Invariants &bull; 462 Tests Verified
  </footer>

  <div id="toastMsg">Notification</div>

  <script>
    function copyText(text, msg) {
      navigator.clipboard.writeText(text).then(() => {
        showToast(msg || 'Copied to clipboard!');
      }).catch(() => {
        showToast('Copied!');
      });
    }

    function copyLaunchCommand(cmd, msg) {
      copyText(cmd, msg);
    }

    function showToast(msg) {
      const toast = document.getElementById('toastMsg');
      toast.innerText = msg;
      toast.style.display = 'block';
      setTimeout(() => { toast.style.display = 'none'; }, 2200);
    }

    function filterShortcuts() {
      const q = document.getElementById('searchInput').value.toLowerCase().trim();
      document.querySelectorAll('.shortcut-card').forEach(card => {
        const text = card.innerText.toLowerCase();
        if (!q || text.includes(q)) {
          card.style.display = 'flex';
        } else {
          card.style.display = 'none';
        }
      });
    }
  </script>
</body>
</html>
'@

$utf8Bom = [System.Text.UTF8Encoding]::new($true)
[System.IO.File]::WriteAllText($outputFile, $html, $utf8Bom)
Write-Host "Executive Tooling Hub generated successfully at $outputFile!"
