<#
.SYNOPSIS
  Cheap code navigation: find where a C# type/member is declared (file:line) or print a file outline,
  so an agent can read_file a 40-line range instead of an 800-line file.

.EXAMPLES
  powershell -ExecutionPolicy Bypass -File scripts/chimera_symbol_map.ps1 -Name DfPressurizedHydrologyEngine
  powershell -ExecutionPolicy Bypass -File scripts/chimera_symbol_map.ps1 -Name Hydrology -Max 60
  powershell -ExecutionPolicy Bypass -File scripts/chimera_symbol_map.ps1 -Outline src/Chimera.Core/Physics/AabbVoxelCollider.cs

.NOTES
  Owner lane: 3 - SKILL UP & WATCHDOG (scripts/). This is a REGEX declaration scanner, not a compiler
  or AST: it can miss exotic declarations and can match a few non-declarations. Treat hits as a pointer,
  then confirm with a ranged read_file. Excludes bin/ and obj/; excludes src/Staging unless -IncludeStaging.
#>
param(
    [string]$Name = "",
    [string]$Outline = "",
    [string]$Root = "src",
    [int]$Max = 40,
    [switch]$IncludeStaging,
    [switch]$Regex
)

$repo = Split-Path -Parent $PSScriptRoot
Set-Location $repo

function Short([string]$s) {
    $t = $s.Trim()
    if ($t.Length -gt 110) { return $t.Substring(0, 107) + "..." }
    return $t
}

if ($Outline) {
    $p = $Outline
    if (-not [IO.Path]::IsPathRooted($p)) { $p = Join-Path $repo $Outline }
    if (-not (Test-Path -LiteralPath $p)) { Write-Output ("[SYMBOLS] file not found: " + $Outline); exit 2 }
    $mods = '(?:public|internal|private|protected|static|sealed|abstract|partial|readonly|unsafe|override|virtual|async|extern|new|ref|file)'
    $rx = '^\s{0,12}(?:\[[^\]]+\]\s*)*(?:' + $mods + '\s+)*(?:class|struct|interface|enum|record|namespace)\s+\w+' +
          '|^\s{0,12}(?:public|internal|private|protected)\s[^;=]*\(' +
          '|^\s{0,12}(?:public|internal|private|protected)\s[^;(]*\{\s*get'
    $total = [IO.File]::ReadAllLines($p).Length
    $rel = $p.Replace($repo + "\", "")
    Write-Output ("[OUTLINE] {0} ({1} lines)" -f $rel, $total)
    Select-String -LiteralPath $p -Pattern $rx | Select-Object -First 200 | ForEach-Object {
        Write-Output ("{0,5}: {1}" -f $_.LineNumber, (Short $_.Line))
    }
    exit 0
}

if (-not $Name) {
    Write-Output "[SYMBOLS] usage: -Name <type-or-member-fragment> [-Max N] [-IncludeStaging]  |  -Outline <file.cs>"
    exit 2
}

$files = Get-ChildItem -Path $Root -Recurse -Filter *.cs -File -ErrorAction SilentlyContinue |
    Where-Object { $_.FullName -notmatch '\\(bin|obj)\\' -and ($IncludeStaging -or $_.FullName -notmatch '\\Staging\\') }

# -Name is a literal fragment unless -Regex is passed (so '.' or '[' cannot silently change matching).
$n = $Name
if (-not $Regex) { $n = [regex]::Escape($Name) }
$rxType   = '\b(?:class|struct|interface|enum|record)\s+\w*(?:' + $n + ')\w*'
$rxMember = '^\s*(?:public|internal|private|protected)\b[^;=]*\b\w*(?:' + $n + ')\w*\s*[(<]'
$rxProp   = '^\s*(?:public|internal|private|protected)\b[^;(=]*\b\w*(?:' + $n + ')\w*\s*\{\s*(?:get|init)'

$all = @($files | Select-String -Pattern $rxType, $rxMember, $rxProp)
Write-Output ("[SYMBOLS] '{0}' -> {1} hit(s) in {2} scanned file(s); showing {3}" -f $Name, $all.Count, @($files).Count, [Math]::Min($Max, $all.Count))
$all | Select-Object -First $Max | ForEach-Object {
    Write-Output ("{0}:{1}: {2}" -f $_.Path.Replace($repo + "\", ""), $_.LineNumber, (Short $_.Line))
}
