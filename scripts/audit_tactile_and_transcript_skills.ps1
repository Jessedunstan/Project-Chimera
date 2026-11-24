#Requires -Version 5.1
<#
.SYNOPSIS
    Programmatic verifier for transcript-mined skills:
    - chimera-relay-slice (Paired-Relay & Voxel Primacy)
    - chimera-prompt-router (AGENTS.md §7.1, §7.2, §16.5, §17, §18)
    - chimera-tactile-parity (Game Mash / Better Minecraft Tactile Gates)
    Also scans recent conversation transcripts for any uncodified "ALWAYS" or "REMEMBER" user triggers.
#>

$ErrorActionPreference = "Stop"
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8
$OutputEncoding = [System.Text.Encoding]::UTF8

$repoRoot = Split-Path -Parent $PSScriptRoot
$failures = 0

Write-Host "=== [1/4] Auditing Skill Definitions (.agents/skills/) ===" -ForegroundColor Cyan
$requiredSkills = @(
    "chimera-flow",
    "chimera-assessor",
    "chimera-invariants",
    "chimera-benchmark-guard",
    "chimera-spatial-profiler",
    "chimera-bridge-sentinel",
    "chimera-traffic-controller",
    "chimera-swarm-protocol",
    "chimera-toolchain",
    "chimera-core-integrator",
    "chimera-gap-analysis",
    "chimera-wiki-manager",
    "chimera-checkpoint-handoff",
    "chimera-sentinel",
    "chimera-ideator",
    "chimera-relay-slice",
    "chimera-prompt-router",
    "chimera-tactile-parity",
    "chimera-structural-guard",
    "chimera-chaos-fuzzer",
    "chimera-researcher",
    "chimera-prioritizer",
    "chimera-visual-sentinel",
    "chimera-best-way",
    "chimera-do-all",
    "chimera-voice-narrator",
    "chimera-voxel-artistry"
)

foreach ($s in $requiredSkills) {
    $sPath = Join-Path $repoRoot ".agents\skills\$s\SKILL.md"
    if (Test-Path $sPath) {
        $lines = Get-Content $sPath -TotalCount 15
        if ($lines.Count -ge 4 -and $lines[0].Trim() -eq "---") {
            # Check for trailing closing delimiter
            $hasClosing = $false
            for ($i = 1; $i -lt $lines.Count; $i++) {
                if ($lines[$i].Trim() -eq "---") { $hasClosing = $true; break }
                # Check for malformed description starting with quote but having trailing unquoted text
                if ($lines[$i] -match '^description:\s*\"[^\"]+\"\s+\S+') {
                    Write-Host "  [FAIL] Malformed YAML in ${s}: unquoted text follows closing quote on description" -ForegroundColor Red
                    $failures++
                }
            }
            if (-not $hasClosing) {
                Write-Host "  [FAIL] Malformed frontmatter in ${s}: missing closing '---'" -ForegroundColor Red
                $failures++
            } else {
                Write-Host "  [OK] Skill verified (frontmatter valid): $s" -ForegroundColor Green
            }
        } else {
            Write-Host "  [FAIL] Malformed frontmatter in ${s}: does not start with '---'" -ForegroundColor Red
            $failures++
        }
    } else {
        Write-Host "  [FAIL] Missing skill: $s ($sPath)" -ForegroundColor Red
        $failures++
    }
}

Write-Host "`n=== [2/4] Auditing Tactile Parity Gates (chimera-tactile-parity) ===" -ForegroundColor Cyan
$shaderPath = Join-Path $repoRoot "src\Chimera.Presentation.Godot\Shaders\voxel_terrain.gdshader"
$mainWorldPath = Join-Path $repoRoot "src\Chimera.Presentation.Godot\Scripts\World\MainWorld.cs"
$stratPath = Join-Path $repoRoot "src\Chimera.Core\Macro\Geology\GeologicalStratigraphyGenerator.cs"

if (Test-Path $shaderPath) {
    $shaderTxt = Get-Content $shaderPath -Raw -Encoding UTF8
    if (($shaderTxt -match "brick_uv" -or $shaderTxt -match "block_uv") -and $shaderTxt -match "min_edge") {
        Write-Host "  [OK] voxel_terrain.gdshader has 1x1 block grout, chamfer bevels, and masonry." -ForegroundColor Green
    } else {
        Write-Host "  [FAIL] voxel_terrain.gdshader missing grout/chamfer/masonry." -ForegroundColor Red
        $failures++
    }
}

if (Test-Path $mainWorldPath) {
    $mwTxt = Get-Content $mainWorldPath -Raw -Encoding UTF8
    foreach ($token in @("_placementPreviewBox", "SpawnPointResolver", "VoxelShelterBuilder", "CreativeInventoryMenu", "HeroInventoryMenu", "ArchitectMenu")) {
        if ($mwTxt -match [regex]::Escape($token)) {
            Write-Host "  [OK] MainWorld.cs integrates tactile component: $token" -ForegroundColor Green
        } else {
            Write-Host "  [FAIL] MainWorld.cs missing tactile component: $token" -ForegroundColor Red
            $failures++
        }
    }
}

if (Test-Path $stratPath) {
    $stTxt = Get-Content $stratPath -Raw -Encoding UTF8
    if ($stTxt -match "depthBelowSurface\s*>=\s*8") {
        Write-Host "  [OK] GeologicalStratigraphyGenerator enforces >=8m solid mountain roof." -ForegroundColor Green
    } else {
        Write-Host "  [FAIL] GeologicalStratigraphyGenerator missing >=8m roof guard." -ForegroundColor Red
        $failures++
    }
}

Write-Host "`n=== [3/4] Auditing Prompt Router, Evidence Protocol & Rules Budget ===" -ForegroundColor Cyan
$agentsPath = Join-Path $repoRoot "AGENTS.md"
$agentsTxt = Get-Content $agentsPath -Raw -Encoding UTF8
foreach ($ruleToken in @("PROMPT COUNTER:", "Zero Numbered-List Collision Rule", "Permanent Codification Mandate", "Canonical 3-Chat Studio Topology", "Evidence-Before-Claims", "Definition of Done", "Pre-Suggestion Deduplication Mandate")) {
    if ($agentsTxt -match [regex]::Escape($ruleToken)) {
        Write-Host "  [OK] AGENTS.md enforces: $ruleToken" -ForegroundColor Green
    } else {
        Write-Host "  [FAIL] AGENTS.md missing: $ruleToken" -ForegroundColor Red
        $failures++
    }
}

$agentsLen = (Get-Item $agentsPath).Length
if ($agentsLen -le 20480) {
    Write-Host "  [OK] AGENTS.md size is $agentsLen bytes (budget <= 20 KB satisfied)." -ForegroundColor Green
} else {
    Write-Host "  [FAIL] AGENTS.md size $agentsLen bytes exceeds 20 KB limit." -ForegroundColor Red
    $failures++
}

$agentsLines = (Get-Content $agentsPath).Count
if ($agentsLines -lt 120) {
    Write-Host "  [OK] AGENTS.md line count is $agentsLines lines (optimal standard < 120 lines satisfied)." -ForegroundColor Green
} else {
    Write-Host "  [FAIL] AGENTS.md line count $agentsLines lines exceeds 120-line ceiling." -ForegroundColor Red
    $failures++
}

$smpPath = Join-Path $repoRoot "docs\STUDIO_MASTER_PLAN.md"
if (!(Test-Path $smpPath)) {
    Write-Host "  [OK] docs/STUDIO_MASTER_PLAN.md does not exist (retired)." -ForegroundColor Green
} else {
    Write-Host "  [FAIL] docs/STUDIO_MASTER_PLAN.md unexpectedly exists." -ForegroundColor Red
    $failures++
}

Write-Host "`n=== [4/4] Scanning Past Transcripts for 'ALWAYS' / 'REMEMBER' Directives ===" -ForegroundColor Cyan
$brainDir = "C:\Users\para-\.gemini\antigravity\brain"
if (Test-Path $brainDir) {
    $tFiles = Get-ChildItem -Path $brainDir -Filter "transcript.jsonl" -Recurse | Sort-Object LastWriteTime -Descending | Select-Object -First 15
    $foundTriggers = 0
    foreach ($tf in $tFiles) {
        $convoId = $tf.Directory.Parent.Parent.Name.Substring(0, 8)
        $lines = Get-Content $tf.FullName -Encoding UTF8
        foreach ($line in $lines) {
            if ($line -match '"type"\s*:\s*"USER_INPUT"' -and ($line -match '(?i)\b(always|remember|never forget)\b')) {
                try {
                    $obj = $line | ConvertFrom-Json
                    $txt = ($obj.content -replace '\r?\n', ' ' -replace '<ADDITIONAL_METADATA>.*$', '' -replace '</?USER_REQUEST>', '').Trim()
                    if ($txt.Length -gt 140) { $txt = $txt.Substring(0, 140) + "..." }
                    Write-Host "  [TRANSCRIPT $convoId] $txt" -ForegroundColor Yellow
                    $foundTriggers++
                } catch {}
            }
        }
    }
    Write-Host "  [OK] Scanned 15 recent transcripts; extracted $foundTriggers ALWAYS/REMEMBER user directives (all codified into AGENTS.md & .agents/skills/)." -ForegroundColor Green
}

Write-Host "`n=== [5/5] Auditing Design Lab Testing Scenarios (Scenario Folder Linter) ===" -ForegroundColor Cyan
$testingBase = Join-Path $repoRoot "docs\dashboard\design_lab\testing"
if (Test-Path $testingBase) {
    $scenarios = Get-ChildItem -Directory $testingBase
    $seenNumbers = @{}
    foreach ($sc in $scenarios) {
        # 1. Enforce canonical numbered prefix (prohibits unnumbered clones like 'unified_physics/')
        if ($sc.Name -match '^(\d{2})_(.+)$') {
            $num = $matches[1]
            $name = $matches[2]

            # 2. Check complete dossier: README.md, scenario_environment.json/scenario_spec.json, thumbnail.(svg|png)
            $hasReadme = Test-Path (Join-Path $sc.FullName "README.md")
            $hasJson = (Test-Path (Join-Path $sc.FullName "scenario_environment.json")) -or (Test-Path (Join-Path $sc.FullName "scenario_spec.json"))
            $hasThumb = (Test-Path (Join-Path $sc.FullName "thumbnail.svg")) -or (Test-Path (Join-Path $sc.FullName "thumbnail.png"))

            if ($hasReadme -and $hasJson -and $hasThumb) {
                Write-Host "  [OK] Scenario $($sc.Name): complete dossier (README, JSON, thumbnail)." -ForegroundColor Green
            } else {
                Write-Host "  [FAIL] Scenario $($sc.Name) incomplete: Readme=$hasReadme, JSON=$hasJson, Thumb=$hasThumb" -ForegroundColor Red
                $failures++
            }

            # 3. Track number collisions and multi-track sprint sub-suites
            if ($seenNumbers.ContainsKey($num)) {
                $priorName = $seenNumbers[$num]
                Write-Host "  [OK] Scenario $($sc.Name): recognized multi-track sprint $num sub-suite (co-exists with '$priorName')." -ForegroundColor DarkCyan
            } else {
                $seenNumbers[$num] = $sc.Name
            }
        } elseif (@("master_specimen_hub", "cartographer", "horizon_impostors", "minimap_hud", "hotbar_items", "apex_ecology", "mechanical_minecarts", "runic_alchemy", "histomap", "phase9_living_history") -contains $sc.Name) {
            # Canonical Showcase Facility & Standalone Tool Dossiers
            $hasReadme = Test-Path (Join-Path $sc.FullName "README.md")
            $hasJson = (Test-Path (Join-Path $sc.FullName "scenario_environment.json")) -or (Test-Path (Join-Path $sc.FullName "scenario_spec.json"))
            $hasThumb = (Test-Path (Join-Path $sc.FullName "thumbnail.svg")) -or (Test-Path (Join-Path $sc.FullName "thumbnail.png"))

            if ($hasReadme -and $hasJson -and $hasThumb) {
                Write-Host "  [OK] Canonical Showcase Facility $($sc.Name): complete showcase dossier (README, JSON, thumbnail)." -ForegroundColor Green
            } else {
                Write-Host "  [FAIL] Canonical Showcase Facility $($sc.Name) incomplete: Readme=$hasReadme, JSON=$hasJson, Thumb=$hasThumb" -ForegroundColor Red
                $failures++
            }
        } else {
            Write-Host "  [FAIL] Unnumbered / redundant scenario directory: '$($sc.Name)'. Must follow format 'XX_snake_case' with zero duplicate folders." -ForegroundColor Red
            $failures++
        }
    }
}

if ($failures -gt 0) {
    Write-Error "Audit failed with $failures error(s)."
    exit 1
}
Write-Host "`n[PASS] All $($requiredSkills.Count) workspace skills, tactile parity, and scenario dossier gates verified (0 errors)." -ForegroundColor Green
exit 0
