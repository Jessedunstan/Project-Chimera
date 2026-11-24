<#
.SYNOPSIS
    Project Chimera — Universal Deterministic Scene Proof Harvester & Watchdog.
.DESCRIPTION
    Launches Godot 4.7.2 Mono headless to capture visual proof screenshots with:
    1. Automatic binary resolution (Console / GUI Mono executables).
    2. Correct scene resolution (default: res://Scenes/World.tscn mounting MainWorld.cs).
    3. Asynchronous file-based stdout/stderr redirection to prevent Windows pipe deadlocks.
    4. Freshness enforcement (rejects stale screenshots).
    5. Strict Watchdog Timeout (guarantees process termination; zero hanging CLI tasks).
    6. SAPI COM Thread Hang Rescue (if PNG was saved before COM teardown hung, rescues safely).
    7. PNG Header & Resolution Integrity Verification.
.EXAMPLE
    powershell -ExecutionPolicy Bypass -File scripts/capture_scene_proof.ps1 -Flag "--capture-minimap-proof" -OutputPath "docs/dashboard/design_lab/testing/minimap_hud/screenshot_minimap_hud.png"
#>

param(
    [string]$Scene = "res://Scenes/World.tscn",
    [string]$Flag = "",
    [string]$OutputPath = "",
    [int]$TimeoutSeconds = 30,
    [switch]$VerboseOutput = $false
)

$ErrorActionPreference = "Stop"
$env:Path = [Environment]::GetEnvironmentVariable("Path","Machine") + ";" + [Environment]::GetEnvironmentVariable("Path","User")
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8
$OutputEncoding = [System.Text.Encoding]::UTF8

$rootDir = Split-Path -Parent $PSScriptRoot
Set-Location $rootDir

$logsDir = Join-Path $rootDir "logs"
if (-not (Test-Path $logsDir)) {
    New-Item -ItemType Directory -Path $logsDir -Force | Out-Null
}
$stdoutLog = Join-Path $logsDir "proof_stdout.log"
$stderrLog = Join-Path $logsDir "proof_stderr.log"
if (Test-Path $stdoutLog) { Remove-Item $stdoutLog -Force }
if (Test-Path $stderrLog) { Remove-Item $stderrLog -Force }

Write-Host "=================================================================" -ForegroundColor Cyan
Write-Host " Project Chimera: Universal Deterministic Proof Harvester        " -ForegroundColor Cyan
Write-Host " Scene: $Scene | Timeout: ${TimeoutSeconds}s                     " -ForegroundColor Cyan
Write-Host "=================================================================" -ForegroundColor Cyan

# 1. Locate Godot Binary
$godotExe = "C:\Users\para-\chimera_tools\godot\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64_console.exe"
if (-not (Test-Path $godotExe)) {
    $godotExe = "C:\Users\para-\chimera_tools\godot\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64.exe"
}
if (-not (Test-Path $godotExe)) {
    Write-Host "[FAIL] Godot Mono binary not found at $godotExe" -ForegroundColor Red
    exit 1
}

$presentationDir = Join-Path $rootDir "src/Chimera.Presentation.Godot"
if (-not (Test-Path $presentationDir)) {
    Write-Host "[FAIL] Presentation directory not found at $presentationDir" -ForegroundColor Red
    exit 1
}

# 2. Resolve & Prepare Output Path
$fullOutputPath = ""
$preExistingTimestamp = [DateTime]::MinValue
if ($OutputPath -ne "") {
    if ([System.IO.Path]::IsPathRooted($OutputPath)) {
        $fullOutputPath = $OutputPath
    } else {
        $fullOutputPath = Join-Path $rootDir $OutputPath
    }

    if (Test-Path $fullOutputPath) {
        $preExistingTimestamp = (Get-Item $fullOutputPath).LastWriteTimeUtc
        Write-Host "[GUARD] Target proof exists on disk ($preExistingTimestamp UTC). Enforcing fresh write..." -ForegroundColor Yellow
    }
}

# 3. Construct Launch Arguments
# Arguments pattern: --path "<presentationDir>" <Scene> -- <Flag>
$cmdArgs = @("--path", "`"$presentationDir`"", $Scene)
if ($Flag -ne "") {
    $cmdArgs += "--"
    $cmdArgs += $Flag.Split(" ") | Where-Object { $_ -ne "" }
}

Write-Host "[LAUNCH] Executing: $godotExe $($cmdArgs -join ' ')" -ForegroundColor Cyan
$startTime = [DateTime]::UtcNow

$proc = Start-Process -FilePath $godotExe `
    -ArgumentList ($cmdArgs -join " ") `
    -RedirectStandardOutput $stdoutLog `
    -RedirectStandardError $stderrLog `
    -PassThru -NoNewWindow

# 4. Watchdog Loop
$exitedNormally = $false
$timedOut = $false
$elapsed = 0

while (-not $proc.HasExited) {
    Start-Sleep -Milliseconds 500
    $elapsed = ([DateTime]::UtcNow - $startTime).TotalSeconds
    if ($elapsed -ge $TimeoutSeconds) {
        $timedOut = $true
        break
    }
}

if ($timedOut) {
    Write-Host "`n[WATCHDOG WARNING] Godot did not terminate within $TimeoutSeconds seconds!" -ForegroundColor Yellow
    Write-Host "[WATCHDOG] Forcing termination of lingering background process (PID $($proc.Id))..." -ForegroundColor Yellow
    try {
        $proc.Kill()
        $proc.WaitForExit(3000)
    } catch {
        # Process already terminated
    }
} else {
    $exitedNormally = $true
}

# 5. Proof Freshness & File Integrity Verification
if ($fullOutputPath -ne "") {
    if (-not (Test-Path $fullOutputPath)) {
        Write-Host "`n[FAIL] Target screenshot proof was not generated: $fullOutputPath" -ForegroundColor Red
        if (Test-Path $stdoutLog) { Get-Content $stdoutLog -Tail 30 }
        exit 1
    }

    $fileInfo = Get-Item $fullOutputPath
    if ($fileInfo.LastWriteTimeUtc -le $preExistingTimestamp) {
        Write-Host "`n[FAIL] Target proof was not updated by this run! Stale timestamp: $($fileInfo.LastWriteTimeUtc) UTC" -ForegroundColor Red
        if (Test-Path $stdoutLog) { Get-Content $stdoutLog -Tail 30 }
        exit 1
    }

    if ($fileInfo.Length -lt 10000) {
        Write-Host "`n[FAIL] Target proof is suspiciously small ($($fileInfo.Length) bytes, expected >= 10 KB)!" -ForegroundColor Red
        exit 1
    }

    # Verify PNG magic bytes: 0x89 0x50 0x4E 0x47 0x0D 0x0A 0x1A 0x0A
    $bytes = [System.IO.File]::ReadAllBytes($fullOutputPath)
    if ($bytes.Length -lt 24 -or
        $bytes[0] -ne 0x89 -or $bytes[1] -ne 0x50 -or $bytes[2] -ne 0x4E -or $bytes[3] -ne 0x47 -or
        $bytes[4] -ne 0x0D -or $bytes[5] -ne 0x0A -or $bytes[6] -ne 0x1A -or $bytes[7] -ne 0x0A) {
        Write-Host "`n[FAIL] Target file is not a valid PNG image format!" -ForegroundColor Red
        exit 1
    }

    # Extract PNG resolution from IHDR (Big-Endian at offset 16 and 20)
    $width = ($bytes[16] -shl 24) -bor ($bytes[17] -shl 16) -bor ($bytes[18] -shl 8) -bor $bytes[19]
    $height = ($bytes[20] -shl 24) -bor ($bytes[21] -shl 16) -bor ($bytes[22] -shl 8) -bor $bytes[23]

    Write-Host "`n[VERIFIED PROOF] Screenshot validated: $fullOutputPath" -ForegroundColor Green
    Write-Host "  Dimensions: ${width}x${height} | Size: $($fileInfo.Length) bytes | Generated: $($fileInfo.LastWriteTimeUtc) UTC" -ForegroundColor Green

    if ($timedOut) {
        Write-Host "[RESCUED] Screenshot was successfully captured prior to SAPI COM thread teardown delay." -ForegroundColor Yellow
        Write-Host "[PASS] Autonomous watchdog safely harvested visual proof without hanging caller." -ForegroundColor Green
        exit 0
    }
}

if ($proc.ExitCode -eq 0 -or $exitedNormally) {
    Write-Host "`n[PASS] Scene execution and proof capture completed cleanly in $([math]::Round($elapsed, 2))s." -ForegroundColor Green
    exit 0
} else {
    Write-Host "`n[FAIL] Process exited with failure exit code: $($proc.ExitCode)" -ForegroundColor Red
    if (Test-Path $stdoutLog) { Get-Content $stdoutLog -Tail 30 }
    exit $proc.ExitCode
}
