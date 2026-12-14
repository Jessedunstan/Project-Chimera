<#
.SYNOPSIS  Print the full body (signature + braces) of a C# symbol, with file:line. Replaces whole-file read_file.
.EXAMPLE   powershell -ExecutionPolicy Bypass -File scripts/read_symbol.ps1 -Name Step -File src/Chimera.Core/Physics/AabbVoxelCollider.cs
#>
param([Parameter(Mandatory)][string]$Name,[string]$File="",[string]$Root="src",[int]$MaxLines=150,[int]$MaxHits=3)
$repo=Split-Path -Parent $PSScriptRoot; Set-Location $repo
$files = if($File){ ,(Get-Item -LiteralPath $File) } else { Get-ChildItem $Root -Recurse -Filter *.cs -File | ? { $_.FullName -notmatch '\\(bin|obj|Staging)\\' } }
$decl='^\s{0,12}(?:\[[^\]]+\]\s*)*(?:(?:public|internal|private|protected|static|sealed|abstract|partial|readonly|unsafe|override|virtual|async|new|ref)\s+)*(?:(?:class|struct|interface|enum|record)\s+'+[regex]::Escape($Name)+'\b|[\w<>\[\],\.\?\s]+?\s'+[regex]::Escape($Name)+'\s*(?:<[^>]*>)?\s*\()'
$hits=0
foreach($f in $files){
  $lines=[IO.File]::ReadAllLines($f.FullName)
  for($i=0;$i -lt $lines.Length -and $hits -lt $MaxHits;$i++){
    if(($lines[$i] -notmatch $decl) -or ($lines[$i] -match '^\s*(return|new|if|while|for|foreach|else)\b') -or (($lines[$i] -match ';\s*$') -and ($lines[$i] -notmatch '=>') -and ($lines[$i] -notmatch '\)\s*;\s*$' -eq $false))){continue}
    $depth=0;$seen=$false;$end=$i
    for($j=$i;$j -lt $lines.Length;$j++){
      foreach($c in $lines[$j].ToCharArray()){ if($c -eq '{'){$depth++;$seen=$true} elseif($c -eq '}'){$depth--} }
      $end=$j
      if(($seen -and $depth -le 0) -or (-not $seen -and $lines[$j] -match ';\s*$')){break}
    }
    $hits++
    $rel=$f.FullName.Replace($repo+'\','')
    $n=$end-$i+1; $cut=[Math]::Min($end,$i+$MaxLines-1)
    "[SYMBOL] $rel`:$($i+1)-$($end+1) ($n lines)"
    for($k=$i;$k -le $cut;$k++){ "{0,5}: {1}" -f ($k+1),$lines[$k] }
    if($cut -lt $end){"  ... truncated; use read_file StartLine=$($cut+2) EndLine=$($end+1)"}
    $i=$end
  }
}
if($hits -eq 0){"[SYMBOL] no declaration found for '$Name' (try chimera_symbol_map.ps1 -Name $Name)"; exit 2}