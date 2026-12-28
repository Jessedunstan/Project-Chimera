<#
.SYNOPSIS
  Unfinished & Forgotten Work Tracker for Project Chimera.
  Parses Chimera.Presentation.Godot.csproj (<ProjectReference> and <Compile Include>), extracts
  declared C# type symbols from single-pass comment/string-stripped sources, and computes a
  fixed-point transitive type-reference closure from Godot-compiled non-Staging assemblies into
  src/Chimera.Core and src/Staging. Outputs docs/UNFINISHED_WORK_TRACKER.md.

.EXAMPLE
  powershell -ExecutionPolicy Bypass -File scripts/audit_unfinished_work.ps1

.NOTES
  Owner lane: 3 - SKILL UP & WATCHDOG (scripts/, docs/).
  PowerShell 5.1 compatible, UTF-8 BOM. Honest limitation: static text-token type-reference
  closure over comment/string-stripped C# (not a Roslyn semantic call-graph); a type referenced
  only in a dead method still counts as reachable.
#>
param(
    [string]$OutDoc = "docs/UNFINISHED_WORK_TRACKER.md",
    [switch]$Strict
)

$ErrorActionPreference = "Stop"
$repo = Split-Path -Parent $PSScriptRoot
Set-Location $repo

function Get-CsFiles([string]$dir) {
    if (-not (Test-Path -LiteralPath $dir)) { return @() }
    return @(Get-ChildItem -Path $dir -Recurse -Filter *.cs -File |
        Where-Object { $_.FullName -notmatch '\\(bin|obj)\\' })
}

. (Join-Path $PSScriptRoot "lib\CsScanUtils.ps1")

function Get-DeclaredTypes([string]$cleanSrc) {
    $mods = '(?:public|internal|private|protected|static|sealed|abstract|partial|readonly|ref|unsafe|new|file)'
    $kind = '(?:record\s+(?:struct|class)|class|struct|interface|enum|record)'
    $rx = "(?:^|[\s;{}:,\]\)])(?:$mods\s+)*$kind\s+([A-Za-z_][A-Za-z0-9_]*)"
    $matches = [regex]::Matches($cleanSrc, $rx)
    $keywords = @('class','struct','record','interface','enum','where','partial','readonly','ref','in','is','as','from','into','to','let','on','equals','by','and','or','not','with','new','null','true','false','var')
    $set = New-Object 'System.Collections.Generic.HashSet[string]'
    foreach ($m in $matches) {
        $id = $m.Groups[1].Value
        if ($keywords -notcontains $id) { [void]$set.Add($id) }
    }
    return @($set)
}

# 1. Parse Chimera.Presentation.Godot.csproj for ProjectReferences and Staging Compile links
$godotDir = Join-Path $repo "src/Chimera.Presentation.Godot"
$csprojPath = Join-Path $godotDir "Chimera.Presentation.Godot.csproj"
$entryDirs = New-Object System.Collections.Generic.List[string]
$entryDirs.Add($godotDir)

$godotLinkedStagingDirs = New-Object System.Collections.Generic.List[string]
$godotCompiledStagingFiles = New-Object 'System.Collections.Generic.HashSet[string]' ([System.StringComparer]::OrdinalIgnoreCase)

if (Test-Path -LiteralPath $csprojPath) {
    [xml]$csproj = Get-Content -LiteralPath $csprojPath -Raw -Encoding UTF8
    $projRefs = @($csproj.Project.ItemGroup.ProjectReference | Where-Object { $_.Include })
    foreach ($pr in $projRefs) {
        $refFull = [IO.Path]::GetFullPath((Join-Path $godotDir ([string]$pr.Include)))
        $refDir = Split-Path -Parent $refFull
        if ($refDir -match '\\src\\Chimera\.Core($|\\)') { continue }
        if ($refDir -match '\\src\\Staging\\') {
            $godotLinkedStagingDirs.Add($refDir)
        } elseif (Test-Path -LiteralPath $refDir) {
            $entryDirs.Add($refDir)
        }
    }
    $compiles = @($csproj.Project.ItemGroup.Compile | Where-Object { $_.Include })
    foreach ($c in $compiles) {
        $inc = [string]$c.Include
        if ($inc -match 'Staging') {
            $pattern = Join-Path $godotDir $inc
            foreach ($hit in (Get-ChildItem -Path $pattern -File -ErrorAction SilentlyContinue)) {
                [void]$godotCompiledStagingFiles.Add($hit.FullName)
            }
        }
    }
}

$entryFiles = New-Object System.Collections.Generic.List[System.IO.FileInfo]
foreach ($d in ($entryDirs | Select-Object -Unique)) {
    foreach ($f in (Get-CsFiles $d)) { $entryFiles.Add($f) }
}

$coreFiles  = Get-CsFiles "src/Chimera.Core"
$toolsFiles = Get-CsFiles "tools"
$stageFiles = @(Get-CsFiles "src/Staging" | Where-Object {
    $_.Name -notmatch 'Test' -and
    $_.Name -notmatch 'ProvingGround\.cs$' -and
    $_.Name -notmatch 'Viewer\.cs$' -and
    $_.FullName -notmatch '\\(Tests|Scenes)\\'
})

$entryClean = ($entryFiles | ForEach-Object { Strip-CsCommentsAndStrings (Get-Content -LiteralPath $_.FullName -Raw) }) -join "`n"
$toolsClean = ($toolsFiles | ForEach-Object { Strip-CsCommentsAndStrings (Get-Content -LiteralPath $_.FullName -Raw) }) -join "`n"

$coreCleanByPath = @{}
$coreTypesByPath = @{}
foreach ($f in $coreFiles) {
    $clean = Strip-CsCommentsAndStrings (Get-Content -LiteralPath $f.FullName -Raw)
    $coreCleanByPath[$f.FullName] = $clean
    $coreTypesByPath[$f.FullName] = @(Get-DeclaredTypes $clean)
}

$coreTargets = @($coreFiles | Where-Object { $coreTypesByPath[$_.FullName].Count -gt 0 })

# 2. Fixed-point transitive type-reference closure from Godot + referenced non-Staging projects into Core
$reachable = New-Object 'System.Collections.Generic.HashSet[string]'
foreach ($f in $coreTargets) {
    foreach ($t in $coreTypesByPath[$f.FullName]) {
        if ($entryClean -match "\b$([regex]::Escape($t))\b") {
            [void]$reachable.Add($f.FullName)
            break
        }
    }
}

do {
    $added = 0
    $reachText = ($coreFiles | Where-Object { $reachable.Contains($_.FullName) } | ForEach-Object { $coreCleanByPath[$_.FullName] }) -join "`n"
    foreach ($f in $coreTargets) {
        if ($reachable.Contains($f.FullName)) { continue }
        foreach ($t in $coreTypesByPath[$f.FullName]) {
            if ($reachText -match "\b$([regex]::Escape($t))\b") {
                [void]$reachable.Add($f.FullName)
                $added++
                break
            }
        }
    }
} while ($added -gt 0)

$live = New-Object System.Collections.Generic.List[string]
$toolOnly = New-Object System.Collections.Generic.List[string]
$coreOrphan = New-Object System.Collections.Generic.List[string]

foreach ($f in ($coreTargets | Sort-Object FullName)) {
    $rel = $f.FullName.Replace($repo + "\", "").Replace("\", "/")
    if ($reachable.Contains($f.FullName)) {
        $live.Add($rel)
    } else {
        $inTools = $false
        foreach ($t in $coreTypesByPath[$f.FullName]) {
            if ($toolsClean -match "\b$([regex]::Escape($t))\b") { $inTools = $true; break }
        }
        if ($inTools) { $toolOnly.Add($rel) } else { $coreOrphan.Add($rel) }
    }
}

# 3. Staging audit against Godot-reachable Core + Godot entry assemblies (not dead Core orphans)
$liveCoreClean = ($coreFiles | Where-Object { $reachable.Contains($_.FullName) } | ForEach-Object { $coreCleanByPath[$_.FullName] }) -join "`n"
$stagingLinkedNoCaller = New-Object System.Collections.Generic.List[string]
$stagingOnly = New-Object System.Collections.Generic.List[string]

foreach ($f in ($stageFiles | Sort-Object FullName)) {
    $clean = Strip-CsCommentsAndStrings (Get-Content -LiteralPath $f.FullName -Raw)
    $types = @(Get-DeclaredTypes $clean)
    if ($types.Count -eq 0) { continue }
    $rel = $f.FullName.Replace($repo + "\", "").Replace("\", "/")
    $refInLiveOrGodot = $false
    foreach ($t in $types) {
        if (($liveCoreClean -match "\b$([regex]::Escape($t))\b") -or ($entryClean -match "\b$([regex]::Escape($t))\b")) {
            $refInLiveOrGodot = $true; break
        }
    }
    if (-not $refInLiveOrGodot) {
        $isLinked = $godotCompiledStagingFiles.Contains($f.FullName)
        if (-not $isLinked) {
            foreach ($ld in $godotLinkedStagingDirs) {
                if ($f.FullName.StartsWith($ld + "\", [System.StringComparison]::OrdinalIgnoreCase)) {
                    $isLinked = $true; break
                }
            }
        }
        if ($isLinked) { $stagingLinkedNoCaller.Add($rel) } else { $stagingOnly.Add($rel) }
    }
}

$now = Get-Date -Format "yyyy-MM-dd HH:mm"
$sb = New-Object System.Text.StringBuilder
[void]$sb.AppendLine("# Project Chimera - Unfinished & Forgotten Work Tracker")
[void]$sb.AppendLine("")
[void]$sb.AppendLine("> **Generated:** $now | **Generator:** ``scripts/audit_unfinished_work.ps1``")
[void]$sb.AppendLine("> **Method:** Parses ``Chimera.Presentation.Godot.csproj`` ``<ProjectReference>`` / ``<Compile Include>`` targets and computes a fixed-point transitive type-reference closure over comment/string-stripped C# sources into ``src/Chimera.Core/`` and ``src/Staging/``.")
[void]$sb.AppendLine("> **Honest Limit:** Static text-token type-reference closure (not a Roslyn semantic call-graph); dead-method references still count as reachable.")
[void]$sb.AppendLine("")
[void]$sb.AppendLine("## 1. Summary Counts")
[void]$sb.AppendLine("")
[void]$sb.AppendLine("| Bucket | Count | Meaning |")
[void]$sb.AppendLine("|---|---:|---|")
[void]$sb.AppendLine("| **Godot-Reachable Core Type Files** | $($live.Count) | Referenced by Godot/Narrative/Voice or transitively via live Core |")
[void]$sb.AppendLine("| **Tool / Runner-Only Core Type Files** | $($toolOnly.Count) | Referenced by ``tools/`` only, not Godot-reachable |")
[void]$sb.AppendLine("| **Core-Orphaned (Unwired in Game)** | $($coreOrphan.Count) | Built in ``src/Chimera.Core/`` with 0 Godot-reachable type refs |")
[void]$sb.AppendLine("| **Staging Linked Into Godot (0 Live/Godot Refs)** | $($stagingLinkedNoCaller.Count) | In ``Chimera.Presentation.Godot.csproj`` (may have internal Staging refs) with 0 Godot/Live-Core refs |")
[void]$sb.AppendLine("| **Staging-Only (Never Graduated)** | $($stagingOnly.Count) | Not linked in Godot ``.csproj`` and 0 Godot/Live-Core refs |")
[void]$sb.AppendLine("")
[void]$sb.AppendLine("## 2. Core-Orphaned Systems (Built in Core, Not Wired Into the Game)")
[void]$sb.AppendLine("")
foreach ($item in $coreOrphan) {
    [void]$sb.AppendLine("- ``$item``")
}
[void]$sb.AppendLine("")
[void]$sb.AppendLine("## 3. Tool / Runner-Only Core Type Files")
[void]$sb.AppendLine("")
foreach ($item in $toolOnly) {
    [void]$sb.AppendLine("- ``$item``")
}
[void]$sb.AppendLine("")
[void]$sb.AppendLine("## 4. Staging Linked Into Godot With 0 Godot/Live-Core Refs")
[void]$sb.AppendLine("")
foreach ($item in $stagingLinkedNoCaller) {
    [void]$sb.AppendLine("- ``$item``")
}
[void]$sb.AppendLine("")
[void]$sb.AppendLine("## 5. Staging-Only Systems (Not Linked in Godot, 0 Godot/Live-Core Refs)")
[void]$sb.AppendLine("")
foreach ($item in $stagingOnly) {
    [void]$sb.AppendLine("- ``$item``")
}
[void]$sb.AppendLine("")
[void]$sb.AppendLine("## 6. How to Use This Tracker")
[void]$sb.AppendLine("- Re-run ``powershell -ExecutionPolicy Bypass -File scripts/audit_unfinished_work.ps1`` after any sprint.")
[void]$sb.AppendLine("- Pick items from Section 2, 4, or 5 and hand them to ``1 - COMMANDER`` to wire into ``MainWorld.cs`` / ``WorldRenderSnapshot.cs`` (or delete if superseded).")

$outFull = Join-Path $repo $OutDoc
$utf8Bom = New-Object System.Text.UTF8Encoding($true)
[IO.File]::WriteAllText($outFull, $sb.ToString(), $utf8Bom)

Write-Output "[UNFINISHED] CoreTypeFiles=$($coreTargets.Count) Live=$($live.Count) ToolOnly=$($toolOnly.Count) CoreOrphan=$($coreOrphan.Count) StagingLinkedNoCaller=$($stagingLinkedNoCaller.Count) StagingOnly=$($stagingOnly.Count)"
Write-Output "[UNFINISHED] Report written to $OutDoc"

if ($Strict -and ($coreOrphan.Count -gt 0 -or $stagingLinkedNoCaller.Count -gt 0)) {
    Write-Host "[UNFINISHED] STRICT FAIL: $($coreOrphan.Count) Core-Orphaned and $($stagingLinkedNoCaller.Count) Staging-Linked-No-Caller type file(s) detected." -ForegroundColor Red
    exit 1
}
