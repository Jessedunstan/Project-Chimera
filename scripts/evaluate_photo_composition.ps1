# UTF-8 BOM
param(
    [Parameter(Mandatory = $true)][string]$ImagePath,
    [string]$Model = "chimera-photographer",
    [string]$Subject = "3rd-person vessel/creature/item/building"
)

$ErrorActionPreference = "Stop"
if (!(Test-Path $ImagePath)) { throw "Image not found: $ImagePath" }

$bytes = [System.IO.File]::ReadAllBytes((Resolve-Path $ImagePath))
$b64 = [Convert]::ToBase64String($bytes)

$body = @{
    model = $Model
    prompt = "Evaluate this 3rd-person screenshot of '$Subject'. Score composition (0-100), suggest collision-free move_delta [dx, dy, dz] in meters if framing can improve, and give a 1-sentence critique in strict JSON."
    images = @($b64)
    stream = $false
    format = "json"
} | ConvertTo-Json -Depth 4

$resp = Invoke-RestMethod -Uri "http://127.0.0.1:11434/api/generate" -Method Post -Body $body -ContentType "application/json" -TimeoutSec 45
Write-Output "[CHIMERA-PHOTOGRAPHER] $ImagePath -> $($resp.response)"
