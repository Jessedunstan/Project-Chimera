$ErrorActionPreference = "Continue"
$root = Split-Path -Parent $PSScriptRoot
$server = Join-Path $PSScriptRoot "chimera_visual_feedback_server.ps1"
$log = Join-Path $root "scratch\vision_hub_server.log"
New-Item -ItemType Directory -Force -Path (Split-Path $log) | Out-Null

function Test-Hub { try { (Invoke-RestMethod "http://127.0.0.1:18999/api/health" -TimeoutSec 5).ok } catch { $false } }

if (-not (Test-Hub)) {
    Start-Process powershell -WindowStyle Hidden -WorkingDirectory $root `
        -RedirectStandardOutput $log -RedirectStandardError ($log + ".err") `
        -ArgumentList @("-NoProfile", "-ExecutionPolicy", "Bypass", "-File", ('"{0}"' -f $server))
}
try { $null = Invoke-RestMethod "http://127.0.0.1:11434/api/tags" -TimeoutSec 2 } catch {
    try { Start-Process ollama -WindowStyle Hidden -ArgumentList "serve" } catch {}
}
$up = $false
for ($i = 0; $i -lt 20 -and -not $up; $i++) { Start-Sleep -Milliseconds 500; $up = Test-Hub }
if ($up) { Start-Process "http://127.0.0.1:18999/vision_review.html" }
else { Write-Host "Vision Hub failed to start. See $log" -ForegroundColor Red; Read-Host "Press Enter" }
