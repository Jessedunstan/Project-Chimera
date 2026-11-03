# ==============================================================================
# Project Chimera — Cross-Conversation File Lock & Traffic Controller
# ==============================================================================
# Usage:
#   .\scripts\manage_locks.ps1 -Action Acquire -Resource "core" -Owner "Chat-Skinner" -Intent "Graduating module"
#   .\scripts\manage_locks.ps1 -Action Release -Resource "core" -Owner "Chat-Skinner"
#   .\scripts\manage_locks.ps1 -Action Status
# ==============================================================================

[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [ValidateSet("Acquire", "Release", "Status", "ForceClear")]
    [string]$Action,

    [Parameter(Mandatory = $false)]
    [string]$Resource = "core",

    [Parameter(Mandatory = $false)]
    [string]$Owner = "UnknownChat",

    [Parameter(Mandatory = $false)]
    [string]$Intent = "Editing shared code",

    [Parameter(Mandatory = $false)]
    [int]$LeaseMinutes = 15,

    [Parameter(Mandatory = $false)]
    [switch]$IgnoreDirty = $false
)

$ErrorActionPreference = "Stop"
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8

$lockDir = Join-Path (Get-Location) ".agents\locks"
if (-not (Test-Path $lockDir)) {
    New-Item -ItemType Directory -Path $lockDir -Force | Out-Null
}

$lockFile = Join-Path $lockDir "$Resource.lock"

function Read-LockFile {
    param([string]$Path)
    if (-not (Test-Path $Path)) { return $null }
    try {
        $raw = Get-Content -Path $Path -Raw -Encoding UTF8
        return ConvertFrom-Json $raw
    } catch {
        return $null
    }
}

switch ($Action) {
    "Status" {
        $existing = Read-LockFile -Path $lockFile
        if ($null -eq $existing) {
            Write-Host "[STATUS] Resource '$Resource' is FREE (no active lock)." -ForegroundColor Green
            exit 0
        }

        $tsString = if ($existing.Timestamp) { $existing.Timestamp } elseif ($existing.AcquiredAtUtc) { $existing.AcquiredAtUtc } else { "2000-01-01T00:00:00Z" }
        $leaseMin = if ($existing.LeaseMinutes) { [int]$existing.LeaseMinutes } else { 15 }
        $acquiredTime = [DateTime]::Parse($tsString)
        $elapsed = (Get-Date) - $acquiredTime
        $isExpired = $elapsed.TotalMinutes -ge $leaseMin

        if ($isExpired) {
            Write-Host "[STATUS] Resource '$Resource' has an EXPIRED lock held by '$($existing.Owner)' ($([math]::Round($elapsed.TotalMinutes, 1))m ago). Can be acquired safely." -ForegroundColor Yellow
        } else {
            Write-Host "[STATUS] Resource '$Resource' is LOCKED by '$($existing.Owner)'." -ForegroundColor Red
            Write-Host "         Intent: $($existing.Intent)" -ForegroundColor Red
            Write-Host "         Held for: $([math]::Round($elapsed.TotalMinutes, 1))m / $($existing.LeaseMinutes)m lease" -ForegroundColor Red
        }
        exit 0
    }

    "Acquire" {
        # 1. Programmatic Dirty-Tree Pre-Flight Gate (AGENTS.md §16)
        if (-not $IgnoreDirty) {
            try {
                $statusOutput = git status --porcelain 2>$null
                if ($statusOutput) {
                    $dirtyCoreFiles = @()
                    foreach ($line in $statusOutput) {
                        $trimmed = $line.Trim()
                        if ($trimmed.Length -gt 3) {
                            $filePath = $trimmed.Substring(3).Trim()
                            if ($filePath -like "src/Chimera.Core/*" -or $filePath -like "src\Chimera.Core\*" -or
                                $filePath -like "src/Chimera.Presentation.Godot/*" -or $filePath -like "src\Chimera.Presentation.Godot\*") {
                                $dirtyCoreFiles += $filePath
                            }
                        }
                    }

                    if ($dirtyCoreFiles.Count -gt 0) {
                        Write-Host "[BLOCKED] Dirty-Tree Pre-Flight Invariant Triggered!" -ForegroundColor Red
                        Write-Host "          Target resource '$Resource' contains $(($dirtyCoreFiles.Count)) uncommitted files in git status:" -ForegroundColor Red
                        foreach ($df in $dirtyCoreFiles | Select-Object -First 5) {
                            Write-Host "            - $df" -ForegroundColor Yellow
                        }
                        if ($dirtyCoreFiles.Count -gt 5) {
                            Write-Host "            ... and $(($dirtyCoreFiles.Count - 5)) more." -ForegroundColor Yellow
                        }
                        Write-Host "          Direct editing is forbidden per AGENTS.md §16 to prevent clobbering another active session." -ForegroundColor Red
                        Write-Host "          Remedy: Divert work to src\Staging\<Module>\ or pass upgraded blueprint prompt to the owning chat." -ForegroundColor Cyan
                        exit 1
                    }
                }
            } catch {
                # Fall through if git command is unavailable
            }
        }

        # 2. Existing Lock Check
        $existing = Read-LockFile -Path $lockFile
        if ($null -ne $existing) {
            $tsString = if ($existing.Timestamp) { $existing.Timestamp } elseif ($existing.AcquiredAtUtc) { $existing.AcquiredAtUtc } else { "2000-01-01T00:00:00Z" }
            $leaseMin = if ($existing.LeaseMinutes) { [int]$existing.LeaseMinutes } else { 15 }
            $acquiredTime = [DateTime]::Parse($tsString)
            $elapsed = (Get-Date) - $acquiredTime
            $isExpired = $elapsed.TotalMinutes -ge $leaseMin

            if (-not $isExpired -and ($existing.Owner -ne $Owner)) {
                Write-Host "[BLOCKED] Cannot acquire lock on '$Resource'!" -ForegroundColor Red
                Write-Host "          Currently held by: $($existing.Owner)" -ForegroundColor Red
                Write-Host "          Intent: $($existing.Intent)" -ForegroundColor Red
                Write-Host "          Time remaining: $([math]::Round($existing.LeaseMinutes - $elapsed.TotalMinutes, 1)) minutes." -ForegroundColor Red
                Write-Host "          Recommendation: Keep work inside src\Staging\<Module>\ or wait for owner to finish." -ForegroundColor Yellow
                exit 1
            }
        }

        $lockData = @{
            Resource     = $Resource
            Owner        = $Owner
            Intent       = $Intent
            Timestamp    = (Get-Date).ToString("o")
            LeaseMinutes = $LeaseMinutes
        }

        $json = ConvertTo-Json $lockData -Compress
        [System.IO.File]::WriteAllText($lockFile, $json, [System.Text.Encoding]::UTF8)
        Write-Host "[ACQUIRED] Lock on '$Resource' granted to '$Owner' (Lease: ${LeaseMinutes}m)." -ForegroundColor Green
        exit 0
    }

    "Release" {
        $existing = Read-LockFile -Path $lockFile
        if ($null -eq $existing) {
            Write-Host "[INFO] No lock found on '$Resource'." -ForegroundColor DarkGray
            exit 0
        }

        if ($existing.Owner -ne $Owner -and $Owner -ne "Force") {
            Write-Host "[WARN] Cannot release lock on '$Resource': owned by '$($existing.Owner)', requested by '$Owner'." -ForegroundColor Yellow
            exit 1
        }

        Remove-Item -Path $lockFile -Force
        Write-Host "[RELEASED] Lock on '$Resource' successfully released." -ForegroundColor Green
        exit 0
    }

    "ForceClear" {
        if (Test-Path $lockFile) {
            Remove-Item -Path $lockFile -Force
            Write-Host "[CLEARED] Force-cleared lock on '$Resource'." -ForegroundColor Yellow
        } else {
            Write-Host "[INFO] No lock found on '$Resource'." -ForegroundColor DarkGray
        }
        exit 0
    }
}
