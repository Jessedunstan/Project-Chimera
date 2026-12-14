<#
.SYNOPSIS  Run any command with output capped for the agent context. Full log goes to scratch/logs/.
.EXAMPLE   powershell -ExecutionPolicy Bypass -File scripts/run_capped.ps1 -Cmd "dotnet build Chimera.sln --no-incremental"
#>
param([Parameter(Mandatory)][string]$Cmd,[int]$Tail=15,[int]$MaxChars=2000,[string]$Pattern='error|fail|exception|warning CS|FAILED|Unhandled|ERROR')
$repo=Split-Path -Parent $PSScriptRoot; Set-Location $repo
$dir=Join-Path $repo 'scratch\logs'; New-Item -ItemType Directory -Force $dir | Out-Null
$log=Join-Path $dir ((Get-Date -Format 'yyyyMMdd_HHmmss')+'.log')
$sw=[Diagnostics.Stopwatch]::StartNew()
& powershell -NoProfile -Command $Cmd *>&1 | Out-File -Encoding utf8 $log
$code=$LASTEXITCODE; $sw.Stop()
$all=@(Get-Content $log)
$errs=@($all | Select-String -Pattern $Pattern -CaseSensitive:$false | Select-Object -Unique -First 10 | % { $_.Line.Trim() })
$out=@("[CAPPED] exit=$code lines=$($all.Count) secs=$([int]$sw.Elapsed.TotalSeconds) log=$($log.Replace($repo+'\',''))")
if($errs.Count){$out+='-- first matches --';$out+=$errs}
$out+='-- tail --';$out+=($all | Select-Object -Last $Tail)
$s=($out -join "`n"); if($s.Length -gt $MaxChars){$s=$s.Substring(0,$MaxChars)+"`n...[cut; full log in file]"}
$s; exit $code