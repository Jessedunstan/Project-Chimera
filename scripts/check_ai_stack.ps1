<#
.SYNOPSIS
  Hardware gate for AI tooling decisions. Run BEFORE recommending or installing any local model or
  asset generator. Reports real GPU/RAM, installed Ollama models, which model classes fit, a context
  budget estimate for the installed coder model, and checks Project Antimatter's config against the hardware.

.EXAMPLE
  powershell -ExecutionPolicy Bypass -File scripts/check_ai_stack.ps1

.NOTES
  Owner lane: 3 - SKILL UP & WATCHDOG (scripts/). Exit code 0 = no warnings, 1 = at least one WARN.
  MEASURED: GPU name/VRAM (nvidia-smi), RAM, ollama list, Antimatter .env + client.py contents.
  ESTIMATED (third-party or arithmetic, verify on the model card): the model VRAM table and KV-cache math.
#>
param(
    [string]$AntimatterPath = "C:\Users\para-\Documents\antigravity\Antimatter",
    [double]$OverheadGB = 1.5
)

$env:Path = [Environment]::GetEnvironmentVariable("Path","Machine") + ";" + [Environment]::GetEnvironmentVariable("Path","User") + ";C:\Users\para-\chimera_tools\ollama"
$warn = 0
function Warn([string]$m) { $script:warn++; Write-Output ("[WARN] " + $m) }

# ---- MEASURED: GPU / RAM -------------------------------------------------------
$vramMB = 0; $gpuName = "none"; $usedMB = 0
$q = & nvidia-smi --query-gpu=name,memory.total,memory.used --format=csv,noheader,nounits 2>$null
if ($LASTEXITCODE -eq 0 -and $q) {
    $parts = ($q | Select-Object -First 1) -split ","
    $gpuName = $parts[0].Trim(); $vramMB = [int]$parts[1].Trim(); $usedMB = [int]$parts[2].Trim()
}
$ramGB = [Math]::Round((Get-CimInstance Win32_ComputerSystem).TotalPhysicalMemory / 1GB, 1)
$vramGB = [Math]::Round($vramMB / 1024, 1)
Write-Output ("[HW] GPU={0} VRAM={1}GB (in use now {2}MB) RAM={3}GB" -f $gpuName, $vramGB, $usedMB, $ramGB)

# ---- MEASURED: Ollama models --------------------------------------------------
$models = @()
$ol = & ollama list 2>$null
if ($LASTEXITCODE -eq 0 -and $ol) {
    $models = @($ol | Select-Object -Skip 1 | ForEach-Object { ($_ -split "\s{2,}")[0].Trim() } | Where-Object { $_ })
    Write-Output ("[OLLAMA] installed: " + ($models -join ", "))
} else {
    Write-Output "[OLLAMA] not reachable (not installed or server not running)"
}

# ---- ESTIMATED: what fits -----------------------------------------------------
# Needs are third-party published figures; confirm on each model card before relying on them.
$table = @(
    @{ N = "Qwen2.5-Coder 7B Q4 (Ollama)";            Min = 5;  Max = 6;  Note = "file 4.7GB on disk + KV cache" },
    @{ N = "TripoSR (MIT license)";                   Min = 6;  Max = 6;  Note = "shape+vertex color" },
    @{ N = "Stable Fast 3D (<1M USD revenue license)"; Min = 6;  Max = 6;  Note = "UV mesh, delit texture" },
    @{ N = "Hunyuan3D-2mini shape-only";              Min = 6;  Max = 8;  Note = "unverified range" },
    @{ N = "Hunyuan3D 2.1 shape-only";                Min = 10; Max = 10; Note = "per vendor repo figure" },
    @{ N = "TRELLIS";                                 Min = 12; Max = 16; Note = "third-party range" },
    @{ N = "Hunyuan3D 2.1 shape + PBR paint";         Min = 29; Max = 29; Note = "per vendor repo figure" }
)
$budget = $vramGB - $OverheadGB
Write-Output ("[FIT] usable VRAM budget = {0}GB (VRAM minus {1}GB desktop/driver overhead)" -f $budget, $OverheadGB)
foreach ($t in $table) {
    $verdict = "NO"
    if ($t.Max -le $budget) { $verdict = "FITS" } elseif ($t.Min -le $budget) { $verdict = "TIGHT" }
    Write-Output ("[FIT] {0,-5} {1,-42} needs {2}-{3}GB  ({4})" -f $verdict, $t.N, $t.Min, $t.Max, $t.Note)
}

# ---- ESTIMATED: context budget for Qwen2.5-Coder 7B ---------------------------
# KV bytes/token = 2 (K,V) * layers(28) * kv_heads(4) * head_dim(128) * 2 bytes (fp16) for Qwen2.5-7B.
if ($models -match "qwen2.5-coder:7b" -and $vramMB -gt 0) {
    $kvPerTok = 2 * 28 * 4 * 128 * 2
    $weightsGB = 4.7; $computeGB = 0.5
    $freeGB = $vramGB - ($usedMB / 1024.0) - $weightsGB - $computeGB
    $maxTok = [Math]::Floor(($freeGB * 1GB) / $kvPerTok)
    $rec = [Math]::Floor(($maxTok * 0.75) / 4096) * 4096
    Write-Output ("[CTX] qwen2.5-coder:7b KV={0}KB/token; free after weights ~{1:N1}GB -> theoretical max ~{2} tokens; recommended num_ctx ~{3} (75% headroom). Verify with 'ollama ps'." -f [Math]::Round($kvPerTok/1024), $freeGB, $maxTok, $rec)
}

# ---- MEASURED: Antimatter config vs hardware ----------------------------------
if (-not (Test-Path -LiteralPath $AntimatterPath)) { Warn ("Antimatter path not found: $AntimatterPath - config checks skipped, not passed.") }
$envFile = Join-Path $AntimatterPath ".env"
if (-not (Test-Path -LiteralPath $envFile)) { Warn "Antimatter .env not found - profile check could not run." }
if (Test-Path -LiteralPath $envFile) {
    $prof = (Select-String -Path $envFile -Pattern '^\s*ANTIMATTER_PROFILE\s*=\s*(\w+)' | Select-Object -First 1)
    if ($prof) {
        $have = $prof.Matches[0].Groups[1].Value.ToLower()
        $want = "cpu_only"
        if ($vramGB -gt 0) { if ($vramGB -le 12) { $want = "edge" } elseif ($vramGB -le 24) { $want = "pro" } else { $want = "workstation" } }
        if ($have -ne $want) { Warn ("Antimatter .env ANTIMATTER_PROFILE=$have but detected hardware implies '$want' ($vramGB GB VRAM).") }
        else { Write-Output ("[ANTIMATTER] profile=$have matches hardware") }
    }
}
$client = Join-Path $AntimatterPath "antimatter\brain\client.py"
if (-not (Test-Path -LiteralPath $client)) { Warn "Antimatter brain/client.py not found - Ollama payload checks could not run." }
if (Test-Path -LiteralPath $client) {
    # Comments must not satisfy the checks: drop full-line # comments before matching.
    $txt = (Get-Content -LiteralPath $client | Where-Object { $_ -notmatch '^\s*#' }) -join "`n"
    if ($txt -notmatch "num_ctx")    { Warn "Antimatter brain/client.py never sets num_ctx - Ollama default context silently truncates agent history." }
    if ($txt -notmatch "keep_alive") { Warn "Antimatter brain/client.py never sets keep_alive - model may unload between turns (cold reload latency)." }
    if ($txt -match "num_predict['""]?\s*:\s*1024") { Warn "Antimatter brain/client.py hard-caps num_predict at 1024 - long patches get cut off mid-edit." }
}

Write-Output ("[SUMMARY] warnings={0}" -f $warn)
if ($warn -gt 0) { exit 1 } else { exit 0 }
