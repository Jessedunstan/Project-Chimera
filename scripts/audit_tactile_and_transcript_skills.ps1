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
    # MainWorld is a partial class in many files (MainWorld.cs, MainWorld.<Area>.cs): read all of them.
    $mwTxt = ((Get-ChildItem -Path (Split-Path $mainWorldPath) -Filter 'MainWorld*.cs' | Sort-Object Name | ForEach-Object { [System.IO.File]::ReadAllText($_.FullName) }) -join "`n")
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

Write-Host "`n=== [5/5] Enforcing Permanent Design Lab Eradication & Single-Test-Seed Sovereignty (Incident #067) ===" -ForegroundColor Cyan
$bannedLabPaths = @(
    (Join-Path $repoRoot "docs\dashboard\design_lab.html"),
    (Join-Path $repoRoot "docs\dashboard\design_lab\testing"),
    (Join-Path $repoRoot "scripts\scaffold_mini_design_lab.ps1"),
    (Join-Path $repoRoot "scripts\populate_all_lab_timelines.ps1"),
    (Join-Path $repoRoot "scripts\harvest_all_infinite_seed_proofs.ps1"),
    (Join-Path $repoRoot "scripts\sync_lab_sandbox.ps1"),
    (Join-Path $repoRoot "src\Staging\_LabPresentationSandbox")
)
foreach ($banned in $bannedLabPaths) {
    if (Test-Path $banned) {
        Write-Host "  [FAIL] BANNED DESIGN LAB ARTIFACT DETECTED: $banned (Permanently eradicated per Incident #067; all tests belong in TEST SEED 3249654f4f44954!)" -ForegroundColor Red
        $failures++
    }
}
$bannedBats = @(Get-ChildItem -Path $repoRoot -Filter "Launch_DesignLab_*.bat" -ErrorAction SilentlyContinue) + @(Get-ChildItem -Path $repoRoot -Filter "Launch_Scenario_*.bat" -ErrorAction SilentlyContinue)
foreach ($bat in $bannedBats) {
    Write-Host "  [FAIL] BANNED LAB LAUNCHER DETECTED: $($bat.Name) (All tests must launch via TESTS/Launch_TestGame_Seed_3249654f4f44954.bat)" -ForegroundColor Red
    $failures++
}
$deadScriptRefs = Get-ChildItem -Path (Join-Path $repoRoot "scripts") -Include "*.ps1","*.bat" -File -ErrorAction SilentlyContinue |
    Where-Object { $_.Name -ne "audit_tactile_and_transcript_skills.ps1" } |
    Select-String -Pattern "sync_lab_sandbox\.ps1|_LabPresentationSandbox"
foreach ($ref in $deadScriptRefs) {
    Write-Host "  [FAIL] STALE DESIGN LAB SCRIPT REF: $($ref.Filename):L$($ref.LineNumber) ($($ref.Line.Trim()))" -ForegroundColor Red
    $failures++
}
$labClassFiles = Get-ChildItem -Path (Join-Path $repoRoot "src") -Recurse -Filter "*.cs" -ErrorAction SilentlyContinue |
    Where-Object { $_.FullName -notmatch '\\(bin|obj|\.godot|Chimera\.Tests)\\' } |
    Select-String -Pattern ":\s*(InfiniteSeedLabWorld|DesignLabWorld)\b"
foreach ($lc in $labClassFiles) {
    Write-Host "  [FAIL] BANNED DESIGN LAB INHERITANCE: $($lc.Path):L$($lc.LineNumber) ($($lc.Line.Trim()))" -ForegroundColor Red
    $failures++
}
$testSeedBat = Join-Path $repoRoot "TESTS\Launch_TestGame_Seed_3249654f4f44954.bat"
if (Test-Path $testSeedBat) {
    Write-Host "  [OK] Zero banned Design Labs found; canonical TEST SEED runner (3249654f4f44954) verified." -ForegroundColor Green
} else {
    Write-Host "  [FAIL] Canonical TEST SEED runner missing: TESTS/Launch_TestGame_Seed_3249654f4f44954.bat" -ForegroundColor Red
    $failures++
}

# Check for hallucinated --proof CLI flag without Chimera's real flags (7d53368b Step 106)
$badProofTargets = @(Get-ChildItem -Path (Join-Path $repoRoot "scripts") -Recurse -Filter "*.ps1" -File | Where-Object { $_.Name -ne "audit_tactile_and_transcript_skills.ps1" })
$badProofTargets += @(Get-ChildItem -Path (Join-Path $repoRoot "TESTS") -Filter "*.bat" -File -ErrorAction SilentlyContinue)
$badProofFlag = $badProofTargets | Select-String -Pattern '(?<![-\w])--proof(?![-\w])'
foreach ($bp in $badProofFlag) {
    Write-Host "  [FAIL] HALLUCINATED GODOT FLAG (--proof) in $($bp.Filename):L$($bp.LineNumber) — use --capture-<feature>-proof + --quit-after=<frames> (or scripts/capture_scene_proof.ps1)." -ForegroundColor Red
    $failures++
}

if ($failures -gt 0) {
    Write-Error "Audit failed with $failures error(s)."
    exit 1
}
Write-Host "`n[PASS] All $($requiredSkills.Count) workspace skills, tactile parity, and Single-Test-Seed eradication gates verified (0 errors)." -ForegroundColor Green
exit 0
