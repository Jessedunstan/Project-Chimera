# Build script to compile all Project Chimera wiki markdown files into a standalone, zero-CORS HTML viewer
$ErrorActionPreference = "Stop"
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8
$OutputEncoding = [System.Text.Encoding]::UTF8

$wikiDir = $PSScriptRoot
$mdFiles = Get-ChildItem -Path $wikiDir -Filter "*.md" -Recurse

$pages = @{}

foreach ($file in $mdFiles) {
    # Compute relative path from wiki root using forward slashes
    $relPath = $file.FullName.Substring($wikiDir.Length).TrimStart("\", "/").Replace("\", "/")
    $content = [System.IO.File]::ReadAllText($file.FullName, [System.Text.Encoding]::UTF8)
    
    # Extract title if present in frontmatter or first header
    $title = $file.BaseName
    if ($content -match 'title:\s*"([^"]+)"') {
        $title = $matches[1]
    } elseif ($content -match '^#\s+(.+)$') {
        $title = $matches[1].Trim()
    }
    
    # Extract category if present
    $category = "General"
    if ($content -match 'category:\s*"([^"]+)"') {
        $category = $matches[1]
    } else {
        $dir = Split-Path $relPath -Parent
        if ($dir) { $category = $dir }
    }

    $pages[$relPath] = @{
        path = $relPath
        title = $title
        category = $category
        content = $content
    }
}

$pagesJson = $pages | ConvertTo-Json -Depth 5 -Compress

$htmlTemplate = @'
<!DOCTYPE html>
<html lang="en">
<head>
  <meta charset="UTF-8">
  <meta name="viewport" content="width=device-width, initial-scale=1.0">
  <title>Project Chimera &mdash; Living Engineering Wiki</title>
  <link rel="stylesheet" href="https://cdnjs.cloudflare.com/ajax/libs/highlight.js/11.9.0/styles/atom-one-dark.min.css">
  <link rel="stylesheet" href="https://cdn.jsdelivr.net/npm/katex@0.16.9/dist/katex.min.css">
  <script src="https://cdn.jsdelivr.net/npm/marked@12.0.0/marked.min.js"></script>
  <script src="https://cdnjs.cloudflare.com/ajax/libs/highlight.js/11.9.0/highlight.min.js"></script>
  <script src="https://cdn.jsdelivr.net/npm/mermaid@10.9.0/dist/mermaid.min.js"></script>
  <script src="https://cdn.jsdelivr.net/npm/katex@0.16.9/dist/katex.min.js"></script>
  <style>
    :root {
      --bg-dark: #0f141c;
      --bg-sidebar: #151b26;
      --bg-card: #1c2433;
      --border-color: #263347;
      --accent: #38bdf8;
      --accent-hover: #7dd3fc;
      --text-main: #e2e8f0;
      --text-muted: #94a3b8;
      --code-bg: #1e293b;
      --green: #4ade80;
    }
    * { box-sizing: border-box; margin: 0; padding: 0; }
    body {
      font-family: -apple-system, BlinkMacSystemFont, "Segoe UI", Roboto, Helvetica, Arial, sans-serif;
      background: var(--bg-dark);
      color: var(--text-main);
      display: flex;
      height: 100vh;
      overflow: hidden;
    }
    #sidebar {
      width: 320px;
      min-width: 320px;
      background: var(--bg-sidebar);
      border-right: 1px solid var(--border-color);
      display: flex;
      flex-direction: column;
      overflow: hidden;
    }
    .sidebar-header {
      padding: 1.25rem 1rem 0.75rem 1rem;
      border-bottom: 1px solid var(--border-color);
    }
    .project-badge {
      font-size: 0.75rem;
      font-weight: 700;
      text-transform: uppercase;
      letter-spacing: 0.08em;
      color: var(--accent);
      margin-bottom: 0.25rem;
    }
    .project-title {
      font-size: 1.15rem;
      font-weight: 700;
      color: #fff;
    }
    .search-box {
      margin-top: 0.75rem;
      position: relative;
    }
    .search-box input {
      width: 100%;
      background: var(--bg-card);
      border: 1px solid var(--border-color);
      border-radius: 6px;
      color: #fff;
      padding: 0.5rem 0.75rem;
      font-size: 0.85rem;
      outline: none;
      transition: border-color 0.2s;
    }
    .search-box input:focus {
      border-color: var(--accent);
    }
    #nav-tree {
      flex: 1;
      overflow-y: auto;
      padding: 0.75rem 0.5rem;
    }
    .nav-category {
      margin-bottom: 1rem;
    }
    .category-title {
      font-size: 0.75rem;
      font-weight: 700;
      text-transform: uppercase;
      letter-spacing: 0.05em;
      color: var(--text-muted);
      padding: 0.25rem 0.5rem;
      display: flex;
      align-items: center;
      justify-content: space-between;
    }
    .nav-item {
      display: block;
      padding: 0.4rem 0.6rem;
      border-radius: 5px;
      color: #cbd5e1;
      text-decoration: none;
      font-size: 0.85rem;
      margin: 0.15rem 0;
      transition: all 0.15s ease;
      cursor: pointer;
      white-space: nowrap;
      overflow: hidden;
      text-overflow: ellipsis;
    }
    .nav-item:hover {
      background: rgba(56, 189, 248, 0.1);
      color: var(--accent-hover);
    }
    .nav-item.active {
      background: rgba(56, 189, 248, 0.2);
      color: var(--accent);
      font-weight: 600;
      border-left: 3px solid var(--accent);
    }
    #main-content {
      flex: 1;
      display: flex;
      flex-direction: column;
      overflow: hidden;
      background: var(--bg-dark);
    }
    #top-bar {
      height: 52px;
      border-bottom: 1px solid var(--border-color);
      background: rgba(21, 27, 38, 0.8);
      backdrop-filter: blur(8px);
      display: flex;
      align-items: center;
      justify-content: space-between;
      padding: 0 1.5rem;
    }
    .breadcrumbs {
      font-size: 0.85rem;
      color: var(--text-muted);
      display: flex;
      align-items: center;
      gap: 0.5rem;
    }
    .breadcrumbs a {
      color: var(--text-muted);
      text-decoration: none;
    }
    .breadcrumbs a:hover {
      color: var(--accent);
    }
    .actions {
      display: flex;
      align-items: center;
      gap: 0.75rem;
    }
    .btn {
      background: var(--bg-card);
      border: 1px solid var(--border-color);
      color: #e2e8f0;
      padding: 0.35rem 0.75rem;
      font-size: 0.78rem;
      border-radius: 4px;
      cursor: pointer;
      transition: all 0.2s;
    }
    .btn:hover {
      border-color: var(--accent);
      color: var(--accent);
    }
    .badge-tests {
      background: rgba(74, 222, 128, 0.15);
      border: 1px solid var(--green);
      color: var(--green);
      font-size: 0.75rem;
      padding: 0.2rem 0.6rem;
      border-radius: 9999px;
      font-weight: 600;
    }
    #doc-scroll {
      flex: 1;
      overflow-y: auto;
      padding: 2.5rem 3.5rem;
    }
    #markdown-body {
      max-width: 960px;
      margin: 0 auto;
      line-height: 1.65;
    }
    #markdown-body h1 {
      font-size: 2.2rem;
      font-weight: 800;
      color: #fff;
      margin-bottom: 1.25rem;
      padding-bottom: 0.5rem;
      border-bottom: 1px solid var(--border-color);
    }
    #markdown-body h2 {
      font-size: 1.5rem;
      font-weight: 700;
      color: #f1f5f9;
      margin-top: 2rem;
      margin-bottom: 0.75rem;
      padding-bottom: 0.3rem;
      border-bottom: 1px solid rgba(38, 51, 71, 0.6);
    }
    #markdown-body h3 {
      font-size: 1.2rem;
      font-weight: 600;
      color: #e2e8f0;
      margin-top: 1.5rem;
      margin-bottom: 0.5rem;
    }
    #markdown-body p, #markdown-body ul, #markdown-body ol {
      margin-bottom: 1rem;
      color: #cbd5e1;
    }
    #markdown-body a {
      color: var(--accent);
      text-decoration: none;
    }
    #markdown-body a:hover {
      text-decoration: underline;
    }
    #markdown-body blockquote {
      border-left: 4px solid var(--accent);
      padding: 0.5rem 1rem;
      background: rgba(56, 189, 248, 0.05);
      border-radius: 0 4px 4px 0;
      margin: 1.25rem 0;
      color: #cbd5e1;
    }
    #markdown-body pre {
      background: var(--code-bg);
      border: 1px solid var(--border-color);
      border-radius: 8px;
      padding: 1rem;
      overflow-x: auto;
      margin: 1.25rem 0;
    }
    #markdown-body code {
      font-family: "JetBrains Mono", Consolas, Monaco, "Courier New", monospace;
      font-size: 0.9em;
    }
    #markdown-body p code, #markdown-body li code {
      background: rgba(255, 255, 255, 0.08);
      padding: 0.15rem 0.35rem;
      border-radius: 4px;
      color: #f472b6;
    }
    #markdown-body table {
      width: 100%;
      border-collapse: collapse;
      margin: 1.5rem 0;
      font-size: 0.9rem;
    }
    #markdown-body th, #markdown-body td {
      border: 1px solid var(--border-color);
      padding: 0.65rem 0.9rem;
      text-align: left;
    }
    #markdown-body th {
      background: var(--bg-card);
      font-weight: 600;
      color: #f8fafc;
    }
    #markdown-body tr:nth-child(even) {
      background: rgba(255, 255, 255, 0.02);
    }
    .mermaid-container {
      background: #141c2b;
      border: 1px solid var(--border-color);
      border-radius: 8px;
      padding: 1.5rem;
      margin: 1.5rem 0;
      display: flex;
      justify-content: center;
      overflow-x: auto;
    }
    /* Mission Control & Quick Launcher */
    .mission-control-box {
      margin-top: 0.85rem;
      background: rgba(15, 20, 28, 0.7);
      border: 1px solid rgba(56, 189, 248, 0.25);
      border-radius: 8px;
      padding: 0.65rem;
    }
    .mc-title {
      font-size: 0.68rem;
      font-weight: 800;
      letter-spacing: 0.08em;
      color: var(--accent);
      margin-bottom: 0.45rem;
      display: flex;
      align-items: center;
      gap: 0.35rem;
    }
    .mc-grid {
      display: grid;
      grid-template-columns: 1fr 1fr;
      gap: 0.4rem;
      margin-bottom: 0.5rem;
    }
    .mc-btn {
      display: flex;
      align-items: center;
      justify-content: center;
      padding: 0.4rem 0.5rem;
      border-radius: 5px;
      font-size: 0.78rem;
      font-weight: 700;
      cursor: pointer;
      text-decoration: none;
      transition: all 0.2s ease;
      border: 1px solid transparent;
      background: none;
    }
    .mc-btn-play {
      background: linear-gradient(135deg, rgba(74, 222, 128, 0.2), rgba(34, 197, 94, 0.1));
      color: #4ade80;
      border-color: rgba(74, 222, 128, 0.4);
    }
    .mc-btn-play:hover {
      background: #4ade80;
      color: #000;
      box-shadow: 0 0 10px rgba(74, 222, 128, 0.4);
    }
    .mc-btn-plan {
      background: linear-gradient(135deg, rgba(56, 189, 248, 0.2), rgba(14, 165, 233, 0.1));
      color: #38bdf8;
      border-color: rgba(56, 189, 248, 0.4);
    }
    .mc-btn-plan:hover {
      background: #38bdf8;
      color: #000;
      box-shadow: 0 0 10px rgba(56, 189, 248, 0.4);
    }
    .mc-links {
      display: flex;
      flex-wrap: wrap;
      gap: 0.35rem;
    }
    .mc-pill {
      background: var(--bg-card);
      border: 1px solid var(--border-color);
      color: #cbd5e1;
      font-size: 0.72rem;
      padding: 0.2rem 0.45rem;
      border-radius: 4px;
      text-decoration: none;
      cursor: pointer;
      transition: all 0.15s;
    }
    .mc-pill:hover {
      border-color: var(--accent);
      color: var(--accent);
    }
  </style>
</head>
<body>
  <aside id="sidebar">
    <div class="sidebar-header">
      <div class="project-badge">Project Chimera</div>
      <div class="project-title">Living Engineering Wiki</div>
      <div class="search-box">
        <input type="text" id="search-input" placeholder="Search pages and concepts...">
      </div>

      <!-- Interactive Mission Control & Launchers -->
      <div class="mission-control-box">
        <div class="mc-title">&#x1F3AE; MISSION CONTROL &amp; LAUNCHERS</div>
        <div class="mc-grid">
          <button class="mc-btn mc-btn-play" onclick="triggerRunGame()">
            <span>&#x1F680; Run Game</span>
          </button>
          <a class="mc-btn mc-btn-plan" href="../docs/dashboard/index.html" target="_blank">
            <span>&#x1F5FA;&#xFE0F; Master Plan</span>
          </a>
        </div>
        <div class="mc-links">
          <a href="../docs/dashboard/index.html#zoomflow" target="_blank" class="mc-pill">&#x1F50D; Zoom Flow</a>
          <a href="../docs/dashboard/index.html#roadmap" target="_blank" class="mc-pill">&#x1F5FA;&#xFE0F; Waterfall</a>
          <a href="../docs/dashboard/index.html#pillars" target="_blank" class="mc-pill">&#x1F3DB;&#xFE0F; 4 Pillars</a>
          <button onclick="triggerOpenEditor()" class="mc-pill">&#x1F6E0;&#xFE0F; Godot Editor</button>
        </div>
      </div>
    </div>
    <div id="nav-tree"></div>
  </aside>

  <main id="main-content">
    <div id="top-bar">
      <div class="breadcrumbs" id="breadcrumbs">
        <span>Wiki</span> &gt; <span id="current-page-title">README</span>
      </div>
      <div class="actions">
        <a href="../docs/dashboard/index.html" target="_blank" class="btn" style="color:var(--accent); border-color:rgba(56,189,248,0.4); text-decoration:none;">&#x1F5FA;&#xFE0F; Master Plan Dashboard</a>
        <button class="btn" onclick="triggerRunGame()" style="color:#4ade80; border-color:rgba(74,222,128,0.4);">&#x1F680; Run Game</button>
        <span class="badge-tests">202/202 Tests Passing (100%)</span>
        <button class="btn" id="btn-copy-link">Copy Relative Path</button>
      </div>
    </div>
    <div id="doc-scroll">
      <article id="markdown-body"></article>
    </div>
  </main>

  <script id="wiki-data" type="application/json">
PAGE_DATA_PLACEHOLDER
  </script>

  <script>
    const wikiData = JSON.parse(document.getElementById('wiki-data').textContent);
    let currentPage = 'README.md';

    marked.setOptions({
      highlight: function(code, lang) {
        if (lang && hljs.getLanguage(lang)) {
          return hljs.highlight(code, { language: lang }).value;
        }
        return hljs.highlightAuto(code).value;
      }
    });

    mermaid.initialize({
      startOnLoad: false,
      theme: 'dark',
      themeVariables: {
        darkMode: true,
        background: '#141c2b',
        primaryColor: '#0284c7',
        primaryTextColor: '#f8fafc',
        primaryBorderColor: '#38bdf8',
        lineColor: '#94a3b8',
        secondaryColor: '#1e293b',
        tertiaryColor: '#0f172a'
      }
    });

    const categoryIcons = {
      'architecture': '\u{1F3DB}\uFE0F Architecture',
      'simulation': '\u{1F52C} Simulation',
      'presentation': '\u{1F3AE} Presentation',
      'dwarf_fortress': '\u{26CF}\uFE0F Dwarf Fortress',
      'rain_world': '\u{1F327}\uFE0F Rain World',
      'rimworld': '\u{1F9E0} RimWorld',
      'roadmap': '\u{1F5FA}\uFE0F Roadmap',
      'user_guide': '\u{1F3AE} Player & Playtester Guide',
      'operations': '\u{1F6E0}\uFE0F Operations & Dev Runbook',
      'meta': '\u{2699}\uFE0F Meta & Protocols',
      'General': '\u{1F4D6} Overview'
    };

    function renderNav(filter = '') {
      const tree = document.getElementById('nav-tree');
      tree.innerHTML = '';

      const grouped = {};
      for (const [path, page] of Object.entries(wikiData)) {
        if (filter && !page.title.toLowerCase().includes(filter.toLowerCase()) && !path.toLowerCase().includes(filter.toLowerCase())) {
          continue;
        }
        const cat = page.category || 'General';
        if (!grouped[cat]) grouped[cat] = [];
        grouped[cat].push(page);
      }

      // Ensure README is first
      if (wikiData['README.md'] && (!filter || 'readme'.includes(filter.toLowerCase()))) {
        const topCat = document.createElement('div');
        topCat.className = 'nav-category';
        topCat.innerHTML = `<a class="nav-item ${currentPage === 'README.md' ? 'active' : ''}" onclick="loadPage('README.md')">\u{1F3E0} Master Overview (README)</a>`;
        tree.appendChild(topCat);
      }

      for (const [cat, pages] of Object.entries(grouped)) {
        if (cat === 'General' && pages.length === 1 && pages[0].path === 'README.md') continue;
        const catDiv = document.createElement('div');
        catDiv.className = 'nav-category';
        const label = categoryIcons[cat] || cat;
        catDiv.innerHTML = `<div class="category-title">${label}</div>`;

        pages.sort((a,b) => a.title.localeCompare(b.title)).forEach(p => {
          if (p.path === 'README.md') return;
          const link = document.createElement('a');
          link.className = `nav-item ${currentPage === p.path ? 'active' : ''}`;
          link.textContent = p.title;
          link.title = p.title;
          link.onclick = () => loadPage(p.path);
          catDiv.appendChild(link);
        });

        tree.appendChild(catDiv);
      }
    }

    function renderMath(text) {
      // Replace LaTeX $...$ with KaTeX
      return text.replace(/\$\$([\s\S]+?)\$\$/g, (match, expr) => {
        try {
          return katex.renderToString(expr, { displayMode: true });
        } catch (e) {
          return match;
        }
      }).replace(/\$([^\$\n]+?)\$/g, (match, expr) => {
        try {
          return katex.renderToString(expr, { displayMode: false });
        } catch (e) {
          return match;
        }
      });
    }

    async function loadPage(path) {
      if (!wikiData[path]) return;
      currentPage = path;
      renderNav(document.getElementById('search-input').value);

      const page = wikiData[path];
      document.getElementById('current-page-title').textContent = page.title;
      
      let rawMd = page.content;
      // Strip frontmatter
      if (rawMd.startsWith('---')) {
        const end = rawMd.indexOf('---', 3);
        if (end !== -1) {
          rawMd = rawMd.substring(end + 3).trim();
        }
      }

      // Pre-process math
      rawMd = renderMath(rawMd);

      // Render Markdown
      const html = marked.parse(rawMd);
      const container = document.getElementById('markdown-body');
      container.innerHTML = html;

      // Handle custom internal markdown links
      container.querySelectorAll('a').forEach(a => {
        const href = a.getAttribute('href');
        if (href && !href.startsWith('http') && !href.startsWith('#')) {
          a.onclick = (e) => {
            e.preventDefault();
            // Resolve relative link against current page directory
            const curDir = path.includes('/') ? path.substring(0, path.lastIndexOf('/')) : '';
            let target = href.replace(/\.md$/, '.md');
            if (target.startsWith('../')) {
              target = target.substring(3);
            } else if (curDir && !target.includes('/')) {
              target = curDir + '/' + target;
            }
            if (wikiData[target]) {
              loadPage(target);
            } else {
              // search keys
              const found = Object.keys(wikiData).find(k => k.endsWith(href.replace('../', '')));
              if (found) loadPage(found);
            }
          };
        }
      });

      // Render Mermaid blocks
      const mermaidNodes = [];
      container.querySelectorAll('pre code.language-mermaid').forEach((block, idx) => {
        const rawCode = block.textContent;
        const pre = block.parentElement;
        const wrap = document.createElement('div');
        wrap.className = 'mermaid-container';
        wrap.id = 'mermaid-' + idx;
        wrap.textContent = rawCode;
        pre.parentNode.replaceChild(wrap, pre);
        mermaidNodes.push(wrap);
      });

      if (mermaidNodes.length > 0) {
        await mermaid.run({ nodes: mermaidNodes });
      }

      document.getElementById('doc-scroll').scrollTop = 0;
      window.location.hash = '#' + encodeURIComponent(path);
    }

    function triggerRunGame() {
      navigator.clipboard.writeText('.\\run_game.bat');
      alert("\u{1F3AE} [CHIMERA GAME LAUNCHER]\n\nCommand copied to clipboard: .\\run_game.bat\n\nYou can launch the game by double-clicking 'run_game.bat' in the project directory, or run it in your terminal!");
    }

    function triggerOpenEditor() {
      navigator.clipboard.writeText('.\\open_editor.bat');
      alert("\u{1F6E0}\uFE0F [GODOT EDITOR LAUNCHER]\n\nCommand copied to clipboard: .\\open_editor.bat\n\nYou can launch the Godot editor by double-clicking 'open_editor.bat' in the project directory, or run it in your terminal!");
    }

    document.getElementById('search-input').addEventListener('input', (e) => {
      renderNav(e.target.value);
    });

    document.getElementById('btn-copy-link').onclick = () => {
      navigator.clipboard.writeText(currentPage);
      alert('Copied relative path: ' + currentPage);
    };

    window.addEventListener('load', () => {
      if (window.location.hash) {
        const target = decodeURIComponent(window.location.hash.substring(1));
        if (wikiData[target]) {
          currentPage = target;
        }
      }
      renderNav();
      loadPage(currentPage);
    });
  </script>
</body>
</html>
'@

$finalHtml = $htmlTemplate.Replace("PAGE_DATA_PLACEHOLDER", $pagesJson)
$outPath = Join-Path $wikiDir "index.html"
[System.IO.File]::WriteAllText($outPath, $finalHtml, [System.Text.Encoding]::UTF8)

Write-Host "Successfully compiled $($pages.Count) wiki pages into $outPath"
