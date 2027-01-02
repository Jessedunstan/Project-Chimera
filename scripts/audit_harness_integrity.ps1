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
    ($_.Name -match "test|verify|audit|run_capped|patrol_moondream|consolidate_learning|distill_bot") -and $_.Name -ne "audit_harness_integrity.ps1"
}

function Strip-PsCommentsAndStrings([string]$src) {
    if ([string]::IsNullOrEmpty($src)) { return "" }
    return [regex]::Replace($src, '(?m)^@''[\s\S]*?\r?\n''@|(?m)^@"[\s\S]*?\r?\n"@|<#[\s\S]*?#>|''(?:''''|[^''])*''|"(?:`[\s\S]|""|[^"])*"|(?m)#[^\r\n]*', ' ')
}

function Strip-PsCommentsOnly([string]$src) {
    if ([string]::IsNullOrEmpty($src)) { return "" }
    return [regex]::Replace($src, '<#[\s\S]*?#>|(?m)#[^\r\n]*', ' ')
}

$findings = @()
foreach ($file in $targets) {
    $raw = Get-Content -Path $file.FullName -Raw -Encoding UTF8
    $code = Strip-PsCommentsAndStrings $raw
    $noComments = Strip-PsCommentsOnly $raw
    if ($code -match '(?:&?\s*\$?dotnet(?:\.exe)?)\s+test') {
        if ($code -notmatch '(?:\bLASTEXITCODE\b|\bexit\s+\$)') {
            $findings += "[WARN] $($file.Name): runs 'dotnet test' without checking exit code in active code."
        }
        if ($code -notmatch '(?:trxFiles\.Count|\$total\s*-(?:eq|le)\s*0)' -and $noComments -notmatch 'run_tests_compact\.ps1') {
            $findings += "[WARN] $($file.Name): runs 'dotnet test' without active-code TRX / 0-test guard (use run_tests_compact.ps1)."
        }
    }
    if ($code -match '\b(?:Wait-Process|Timeout|WaitForExit|TimeoutSec)\b|Start-Process\b[^\r\n]*-Wait' -and $code -notmatch '(?:exit\s+(?:[1-9]|\$LASTEXITCODE|\$code|\$\()|throw\b)') {
        $findings += "[WARN] $($file.Name): uses wait/timeout without explicit non-zero exit/throw guard in active code."
    }
    if ($noComments -match '\$ErrorActionPreference\s*=\s*["'']SilentlyContinue["'']') {
        $findings += "[WARN] $($file.Name): sets ErrorActionPreference=SilentlyContinue in verification script."
    }
}

$pyTargets = Get-ChildItem -Path $ScriptsDir -Filter "*.py" -File
foreach ($py in $pyTargets) {
    $pyRaw = Get-Content -Path $py.FullName -Raw -Encoding UTF8
    if ($pyRaw -match '(?m)^\s*except\s*:') {
        $findings += "[WARN] $($py.Name): uses bare 'except:' clause (can swallow SystemExit/KeyboardInterrupt/errors)."
    }
}

Write-Output "Harness Integrity Audit scanned $($targets.Count) ps1 + $($pyTargets.Count) py scripts."
if ($findings.Count -gt 0) {
    $findings | ForEach-Object { Write-Output $_ }
    exit 1
} else {
    Write-Output "PASS: Zero bad-env anti-patterns flagged."
    exit 0
}
