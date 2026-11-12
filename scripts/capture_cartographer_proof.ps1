param(
    [string]$OutputPath = "docs/dashboard/design_lab/testing/cartographer/cartographer_clean_proof.png"
)

$htmlPath = Join-Path $PSScriptRoot "..\docs\dashboard\cartographer.html"
$resolvedHtml = (Resolve-Path $htmlPath).Path
$resolvedOutput = [System.IO.Path]::GetFullPath((Join-Path $PSScriptRoot "..\$OutputPath"))

$edgePath = "C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe"
if (-not (Test-Path $edgePath)) {
    $edgePath = "C:\Program Files\Microsoft\Edge\Application\msedge.exe"
}

Write-Host "Capturing headless screenshot to: $resolvedOutput"
Start-Process $edgePath -ArgumentList "--headless=new", "--screenshot=`"$resolvedOutput`"", "--window-size=1280,800", "`"file:///$resolvedHtml`"" -Wait

if (Test-Path $resolvedOutput) {
    $len = (Get-Item $resolvedOutput).Length
    Write-Host "Screenshot captured successfully: $len bytes"
}
