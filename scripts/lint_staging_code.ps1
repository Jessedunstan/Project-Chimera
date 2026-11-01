# ==============================================================================
# Project Chimera — Automated Staging C# DoD Linter & Invariant Gate
# ==============================================================================
# Usage:
#   powershell -ExecutionPolicy Bypass -File .\scripts\lint_staging_code.ps1 [-TargetDir "src\Staging"]
# ==============================================================================

[CmdletBinding()]
param(
    [Parameter(Mandatory = $false)]
    [string]$TargetDir = "src\Staging"
)

$ErrorActionPreference = "Stop"
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8

Write-Host "==========================================================" -ForegroundColor Cyan
Write-Host " [CHIMERA DOD LINTER] Scanning $TargetDir for Invariants" -ForegroundColor Cyan
Write-Host "==========================================================" -ForegroundColor Cyan

$root = Get-Location
$scanPath = Join-Path $root $TargetDir

if (-not (Test-Path $scanPath)) {
    Write-Error "Target directory does not exist: $scanPath"
}

$csFiles = Get-ChildItem -Path $scanPath -Filter *.cs -Recurse | Where-Object { $_.FullName -notmatch "\\obj\\" -and $_.FullName -notmatch "\\bin\\" }

Write-Host "-> Found $($csFiles.Count) C# source files to audit." -ForegroundColor Yellow

$violations = @()

foreach ($file in $csFiles) {
    $relativePath = $file.FullName.Substring($root.Path.Length + 1)
    $lines = Get-Content -Path $file.FullName -Encoding UTF8

    $lineNum = 0
    foreach ($line in $lines) {
        $lineNum++

        # Ignore comments
        $trimmed = $line.Trim()
        if ($trimmed.StartsWith("//") -or $trimmed.StartsWith("/*") -or $trimmed.StartsWith("*")) {
            continue
        }

        # Check 1: Invariant 1 - Zero Godot References in Simulation/Staging Core
        if ($line -match "\busing\s+Godot\b") {
            $violations += [PSCustomObject]@{
                File     = $relativePath
                Line     = $lineNum
                Rule     = "Invariant 1: Zero Godot References"
                Severity = "CRITICAL"
                Message  = "Found forbidden engine dependency: '$trimmed'"
            }
        }

        # Check 2: Invariant 2 - Zero Variable Float deltaTime in Core Step signatures
        if ($line -match "\bvoid\s+Step\w*\s*\([^)]*float\s+deltaTime\b") {
            $violations += [PSCustomObject]@{
                File     = $relativePath
                Line     = $lineNum
                Rule     = "Invariant 2: Discrete Micro-Tick Determinism"
                Severity = "CRITICAL"
                Message  = "Found variable float deltaTime in Step method: '$trimmed' (Must use discrete ulong microTickIndex or fixed 60Hz constant)"
            }
        }

        # Check 3: Invariant 3 - Forbidden LINQ in hot loops / simulation namespaces
        if ($line -match "\busing\s+System\.Linq\b" -and ($relativePath -notmatch "Tests")) {
            $violations += [PSCustomObject]@{
                File     = $relativePath
                Line     = $lineNum
                Rule     = "Invariant 3: Zero-Allocation DoD"
                Severity = "WARNING"
                Message  = "Avoid System.Linq in simulation code due to closure and iterator heap allocations: '$trimmed'"
            }
        }

        # Check 4: Invariant 3 - Heap allocations in inner Step loops
        if ($line -match "\bnew\s+(List|Dictionary|HashSet)<" -and ($relativePath -notmatch "Tests")) {
            $violations += [PSCustomObject]@{
                File     = $relativePath
                Line     = $lineNum
                Rule     = "Invariant 3: Zero-Allocation DoD"
                Severity = "WARNING"
                Message  = "Direct collection allocation detected: '$trimmed' (Use pre-allocated ContiguousBuffer or Span<T> in steady-state)"
            }
        }

        # Check 5: Struct Packing / Readonly struct preference for unmanaged data
        if ($line -match "^\s*public\s+struct\s+\w+" -and ($line -notmatch "readonly\s+struct") -and ($line -notmatch "ref\s+struct")) {
            $violations += [PSCustomObject]@{
                File     = $relativePath
                Line     = $lineNum
                Rule     = "DoD Best Practice: Immutable Structs"
                Severity = "INFO"
                Message  = "Consider using 'readonly struct' to prevent defensive struct copying: '$trimmed'"
            }
        }
    }
}

Write-Host "`n----------------------------------------------------------" -ForegroundColor DarkGray
Write-Host " [AUDIT RESULTS] Scanned $($csFiles.Count) files" -ForegroundColor Cyan
Write-Host "----------------------------------------------------------" -ForegroundColor DarkGray

$criticals = $violations | Where-Object { $_.Severity -eq "CRITICAL" }
$warnings = $violations | Where-Object { $_.Severity -eq "WARNING" }
$infos = $violations | Where-Object { $_.Severity -eq "INFO" }

Write-Host "Critical Invariant Violations : $($criticals.Count)" -ForegroundColor $(if ($criticals.Count -eq 0) { "Green" } else { "Red" })
Write-Host "Allocation / DoD Warnings     : $($warnings.Count)" -ForegroundColor $(if ($warnings.Count -eq 0) { "Green" } else { "Yellow" })
Write-Host "Ergonomic / Style Notices     : $($infos.Count)" -ForegroundColor Cyan

if ($criticals.Count -gt 0) {
    Write-Host "`n[FAIL] Critical Invariant Violations Found:" -ForegroundColor Red
    foreach ($v in $criticals) {
        Write-Host "   $($v.File):$($v.Line) [$($v.Rule)]" -ForegroundColor Red
        Write-Host "   --> $($v.Message)" -ForegroundColor DarkRed
    }
    exit 1
}

if ($warnings.Count -gt 0) {
    Write-Host "`n[ADVISORY] Allocation Warnings:" -ForegroundColor Yellow
    foreach ($w in $warnings | Select-Object -First 10) {
        Write-Host "   $($w.File):$($w.Line) [$($w.Rule)]" -ForegroundColor Yellow
        Write-Host "   --> $($w.Message)" -ForegroundColor DarkYellow
    }
    if ($warnings.Count -gt 10) {
        Write-Host "   ... and $($warnings.Count - 10) more warnings." -ForegroundColor DarkYellow
    }
}

Write-Host "==========================================================" -ForegroundColor Green
Write-Host " [SUCCESS] Zero critical invariant violations in $TargetDir!" -ForegroundColor Green
Write-Host "==========================================================" -ForegroundColor Green
exit 0
