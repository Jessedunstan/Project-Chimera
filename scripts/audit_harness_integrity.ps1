<#
.SYNOPSIS
Audits Project Chimera verification scripts for Latent Space `bad-envs` anti-reward-hacking invariants:
1. Flags silent timeout defaults without explicit failure handling.
2. Flags test runners where 0 tests collected/executed could pass with exit code 0.
#>
param(
    [string]$ScriptsDir = (Join-Path $PSScriptRoot ".")
)

$ErrorActionPreference = "Stop"
$targets = Get-ChildItem -Path $ScriptsDir -Filter "*.ps1" -File | Where-Object {
    $_.Name -match "test|verify|audit" -and $_.Name -ne "audit_harness_integrity.ps1"
}

$findings = @()
foreach ($file in $targets) {
    $raw = Get-Content -Path $file.FullName -Raw
    if ($raw -match "dotnet\s+test" -and $raw -notmatch "Passed|Total|0\s+tests|No\s+test") {
        $findings += "[WARN] $($file.Name): runs 'dotnet test' without checking for zero-test illusion."
    }
    if ($raw -match "Wait-Process|Timeout" -and $raw -notmatch "exit\s+1|throw") {
        $findings += "[WARN] $($file.Name): uses timeout/Wait-Process without explicit non-zero exit guard."
    }
}

Write-Output "Harness Integrity Audit scanned $($targets.Count) scripts."
if ($findings.Count -gt 0) {
    $findings | ForEach-Object { Write-Output $_ }
} else {
    Write-Output "PASS: Zero bad-env anti-patterns flagged."
}
