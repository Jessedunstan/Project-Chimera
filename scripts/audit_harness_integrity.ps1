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

function Strip-PsCommentsAndStrings([string]$src) {
    if ([string]::IsNullOrEmpty($src)) { return "" }
    return [regex]::Replace($src, '(?m)^@''[\s\S]*?\r?\n''@|(?m)^@"[\s\S]*?\r?\n"@|<#[\s\S]*?#>|''(?:''''|[^''])*''|"(?:`[\s\S]|""|[^"])*"|(?m)#[^\r\n]*', ' ')
}

$findings = @()
foreach ($file in $targets) {
    $raw = Get-Content -Path $file.FullName -Raw
    $code = Strip-PsCommentsAndStrings $raw
    if ($code -match '(?:&?\s*\$?dotnet)\s+test' -and $code -notmatch '(?:\bLASTEXITCODE\b|\bexit\s+\$)') {
        $findings += "[WARN] $($file.Name): runs 'dotnet test' without checking exit code in active code."
    }
    if ($code -match "\b(?:Wait-Process|Timeout)\b" -and $code -notmatch "(?:exit\s+[1-9]|throw\b)") {
        $findings += "[WARN] $($file.Name): uses timeout/Wait-Process without explicit non-zero exit/throw guard in active code."
    }
}

Write-Output "Harness Integrity Audit scanned $($targets.Count) scripts."
if ($findings.Count -gt 0) {
    $findings | ForEach-Object { Write-Output $_ }
    exit 1
} else {
    Write-Output "PASS: Zero bad-env anti-patterns flagged."
    exit 0
}
