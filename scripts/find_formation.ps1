# scripts/find_formation.ps1
# CLI utility for agents across Project Chimera to locate geological formations for test scenarios
[CmdletBinding()]
param(
    [Parameter(Position=0)]
    [string]$Type = "All", # Lake, Canyon, Spire, Aquifer, Cave, All

    [Parameter(Position=1)]
    [string]$Seed = "1337",

    [Parameter()]
    [int]$Radius = 16,

    [Parameter()]
    [float]$MinRelief = 0.0,

    [Parameter()]
    [string]$Near = "", # "X,Z" (e.g. "0,0")

    [Parameter()]
    [switch]$Json
)

$env:Path = [Environment]::GetEnvironmentVariable("Path","Machine") + ";" + [Environment]::GetEnvironmentVariable("Path","User");
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8;
$OutputEncoding = [System.Text.Encoding]::UTF8;

$tempJson = [System.IO.Path]::Combine([System.IO.Path]::GetTempPath(), "chimera_find_$([System.Guid]::NewGuid().ToString('N')).json")

try {
    # Execute Cartographer CLI
    & dotnet run --project "tools/ChimeraCartographer/ChimeraCartographer.csproj" -- --seed $Seed --radius $Radius --find $Type --json $tempJson | Out-Null
    
    if (Test-Path $tempJson) {
        $raw = Get-Content $tempJson -Raw | ConvertFrom-Json
        $formations = @($raw.formations)

        if ($MinRelief -gt 0) {
            $formations = @($formations | Where-Object { $_.verticalReliefDrop -ge $MinRelief })
        }

        if ($Near) {
            $parts = $Near.Split(",")
            $targetX = [float]$parts[0]
            $targetZ = [float]$parts[1]
            $formations = @($formations | Sort-Object { 
                $dx = $_.worldX - $targetX
                $dz = $_.worldZ - $targetZ
                ($dx * $dx) + ($dz * $dz)
            })
        }

        if ($Json) {
            $formations | ConvertTo-Json -Depth 4
        } else {
            Write-Host "`n🧭 [Chimera Formation Finder] Found $($formations.Count) formations (Seed: $Seed, Radius: $Radius chunks)" -ForegroundColor Cyan
            Write-Host "----------------------------------------------------------------------------------------------------"
            $top = $formations | Select-Object -First 10
            foreach ($f in $top) {
                Write-Host "[$($f.type)] $($f.subType) at ($($f.worldX), $($f.worldY), $($f.worldZ))" -ForegroundColor Yellow
                Write-Host "  -> Godot Spawn: new Vector3($($f.worldX), $($f.worldY), $($f.worldZ))" -ForegroundColor Green
                Write-Host "  -> Relief Drop: $($f.verticalReliefDrop)m | Water: $($f.waterVolume) m³ | Cantilever: $($f.cantileverOverhangRatio)" -ForegroundColor Gray
                Write-Host "  -> Details: $($f.description)`n" -ForegroundColor DarkGray
            }
        }
    }
}
finally {
    if (Test-Path $tempJson) { Remove-Item $tempJson -Force }
}
