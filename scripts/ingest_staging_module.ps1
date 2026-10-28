# ==============================================================================
# Project Chimera — PRINCIPLE SKINNER Automated Staging Ingestion Pipeline
# ==============================================================================
# Usage:
#   .\scripts\ingest_staging_module.ps1 -SourceDir "src\Staging\DwarfFortress\Minecarts" -TargetDir "src\Chimera.Core\Macro\Minecarts" -Namespace "Chimera.Core.Macro.Minecarts"
# ==============================================================================

[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [string]$SourceDir,

    [Parameter(Mandatory = $true)]
    [string]$TargetDir,

    [Parameter(Mandatory = $false)]
    [string]$Namespace = ""
)

$ErrorActionPreference = "Stop"
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8

Write-Host "==========================================================" -ForegroundColor Cyan
Write-Host " [PRINCIPLE SKINNER] Ingesting Module: $SourceDir" -ForegroundColor Cyan
Write-Host "==========================================================" -ForegroundColor Cyan

if (-not (Test-Path $SourceDir)) {
    Write-Error "Source directory does not exist: $SourceDir"
}

# 1. Static Invariant Scan (Gate 1: Zero Godot References in Core)
Write-Host "-> Gate 1: Scanning for illegal Godot dependencies..." -ForegroundColor Yellow
$godotViolations = Get-ChildItem -Path $SourceDir -Filter *.cs -Recurse | Select-String -Pattern "using Godot;" -SimpleMatch

if ($godotViolations) {
    Write-Host "[REJECTED] Invariant 1 Violation: Found Godot reference in staging code:" -ForegroundColor Red
    $godotViolations | ForEach-Object { Write-Host "   $($_.Path):$($_.LineNumber)" -ForegroundColor Red }
    exit 1
}
Write-Host "   PASS: Zero Godot references detected." -ForegroundColor Green

# 2. Prepare Target Directory
if (-not (Test-Path $TargetDir)) {
    New-Item -ItemType Directory -Path $TargetDir -Force | Out-Null
}

# 3. Copy files and adjust namespace if requested
Write-Host "-> Gate 2: Staging files to $TargetDir..." -ForegroundColor Yellow
$files = Get-ChildItem -Path $SourceDir -Filter *.cs -File

$stagedFiles = @()
foreach ($file in $files) {
    $destPath = Join-Path $TargetDir $file.Name
    $content = Get-Content -Path $file.FullName -Raw -Encoding UTF8

    if ($Namespace -ne "") {
        # Update namespace declaration if moving from staging into Chimera.Core
        $content = [System.Text.RegularExpressions.Regex]::Replace($content, "namespace\s+Chimera\.Staging\.[A-Za-z0-9\.]+;", "namespace $Namespace;")
    }

    [System.IO.File]::WriteAllText($destPath, $content, [System.Text.Encoding]::UTF8)
    $stagedFiles += $destPath
    Write-Host "   Staged: $($file.Name)" -ForegroundColor DarkGray
}

# 4. Compile and Run Test Suite (Gate 3: Baseline & Concurrency Verification)
Write-Host "-> Gate 3: Executing dotnet test Chimera.sln..." -ForegroundColor Yellow
$env:Path = [Environment]::GetEnvironmentVariable("Path","Machine") + ";" + [Environment]::GetEnvironmentVariable("Path","User")

$testOutput = dotnet test Chimera.sln 2>&1
$exitCode = $LASTEXITCODE

if ($exitCode -ne 0) {
    Write-Host "[REJECTED] Test suite failure during ingestion! Rolling back staged files..." -ForegroundColor Red
    Write-Host $testOutput -ForegroundColor DarkRed

    foreach ($staged in $stagedFiles) {
        if (Test-Path $staged) { Remove-Item $staged -Force }
    }
    exit $exitCode
}

Write-Host "   PASS: All unit and concurrency tests passing!" -ForegroundColor Green
Write-Host "==========================================================" -ForegroundColor Green
Write-Host " [SUCCESS] Module successfully graduated into Chimera.Core!" -ForegroundColor Green
Write-Host "==========================================================" -ForegroundColor Green
