# ==============================================================================
# Project Chimera -- Isolated Lab Presentation Sandbox Sync & Build Script
# Enforces Mini Design Lab isolation: compile and run proving ground scenes
# inside src/Staging/_LabPresentationSandbox/ without modifying src/Chimera.Presentation.Godot/
# ==============================================================================
[CmdletBinding()]
param(
    [Parameter(Mandatory = $false)]
    [switch]$Build,

    [Parameter(Mandatory = $false)]
    [switch]$Launch,

    [Parameter(Mandatory = $false)]
    [string]$Scene = "ContinuousVoxelSlidersProvingGround.tscn",

    [Parameter(Mandatory = $false)]
    [string]$AdditionalArgs = ""
)

$ErrorActionPreference = "Stop"
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8
$OutputEncoding = [System.Text.Encoding]::UTF8

$repoRoot = (Resolve-Path "$PSScriptRoot\..").Path
$sandboxDir = Join-Path $repoRoot "src\Staging\_LabPresentationSandbox"
$stagingDir = Join-Path $repoRoot "src\Staging"
$mainPresDir = Join-Path $repoRoot "src\Chimera.Presentation.Godot"
$toolsDir = "C:\Users\para-\chimera_tools"
$godotExe = Join-Path $toolsDir "godot\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64.exe"

Write-Host "===================================================================" -ForegroundColor Cyan
Write-Host "  PROJECT CHIMERA -- LAB PRESENTATION SANDBOX SYNC" -ForegroundColor Cyan
Write-Host "===================================================================" -ForegroundColor Cyan
Write-Host "Sandbox Root: $sandboxDir" -ForegroundColor White

# 1. Ensure Sandbox Directory Structure
$subDirs = @("Scenes", "Scripts", "Scripts\Scenes", "Scripts\Camera", "Scripts\Voxel", "Shaders")
foreach ($d in $subDirs) {
    $p = Join-Path $sandboxDir $d
    if (-not (Test-Path $p)) {
        New-Item -ItemType Directory -Path $p -Force | Out-Null
    }
}

# 2. Write project.godot if not exists or if main scene changed
$projectGodotPath = Join-Path $sandboxDir "project.godot"
$projectGodotContent = @"
; Engine configuration file.
; Project Chimera - Isolated Lab Presentation Sandbox
config_version=5

[application]

config/name="Project Chimera - Lab Presentation Sandbox"
run/main_scene="res://Scenes/$Scene"
config/features=PackedStringArray("4.7", "C#", "Forward Plus")

[dotnet]

project/assembly_name="Chimera.LabSandbox"
"@
[System.IO.File]::WriteAllText($projectGodotPath, $projectGodotContent.Trim() + "`r`n", [System.Text.Encoding]::UTF8)
Write-Host "  [OK] Synced: project.godot (Main Scene: res://Scenes/$Scene)" -ForegroundColor Green

# 3. Discover all Staging C# Projects
$stagingCsprojs = Get-ChildItem -Path $stagingDir -Recurse -Filter "*.csproj" | Where-Object {
    $_.FullName -notmatch "_LabPresentationSandbox"
}

# 4. Generate Chimera.LabSandbox.csproj
$csprojPath = Join-Path $sandboxDir "Chimera.LabSandbox.csproj"
$sb = New-Object System.Text.StringBuilder
[void]$sb.AppendLine('<Project Sdk="Godot.NET.Sdk/4.7.2">')
[void]$sb.AppendLine('  <PropertyGroup>')
[void]$sb.AppendLine('    <TargetFramework>net8.0</TargetFramework>')
[void]$sb.AppendLine('    <EnableDynamicLoading>true</EnableDynamicLoading>')
[void]$sb.AppendLine('    <Nullable>enable</Nullable>')
[void]$sb.AppendLine('    <ImplicitUsings>enable</ImplicitUsings>')
[void]$sb.AppendLine('    <AllowUnsafeBlocks>true</AllowUnsafeBlocks>')
[void]$sb.AppendLine('    <PlatformTarget>x64</PlatformTarget>')
[void]$sb.AppendLine('  </PropertyGroup>')
[void]$sb.AppendLine('')
[void]$sb.AppendLine('  <ItemGroup>')
[void]$sb.AppendLine('    <ProjectReference Include="..\..\Chimera.Core\Chimera.Core.csproj" />')
[void]$sb.AppendLine('    <ProjectReference Include="..\..\Chimera.Narrative\Chimera.Narrative.csproj" />')

function Get-RelativePathCompat([string]$fromDir, [string]$toPath) {
    $fromUri = New-Object System.Uri("$($fromDir.TrimEnd('\'))\")
    $toUri = New-Object System.Uri($toPath)
    $rel = $fromUri.MakeRelativeUri($toUri).ToString()
    return [System.Uri]::UnescapeDataString($rel).Replace('/', '\')
}

foreach ($proj in $stagingCsprojs) {
    $rel = Get-RelativePathCompat $sandboxDir $proj.FullName
    [void]$sb.AppendLine("    <ProjectReference Include=""$rel"" />")
}

[void]$sb.AppendLine('  </ItemGroup>')
[void]$sb.AppendLine('</Project>')

[System.IO.File]::WriteAllText($csprojPath, $sb.ToString(), [System.Text.Encoding]::UTF8)
Write-Host "  [OK] Generated Chimera.LabSandbox.csproj with $($stagingCsprojs.Count) staging references" -ForegroundColor Green

# 5. Sync Shared Presentation Shaders
$mainShaders = Join-Path $mainPresDir "Shaders"
$sandboxShaders = Join-Path $sandboxDir "Shaders"
if (Test-Path $mainShaders) {
    Get-ChildItem -Path $mainShaders -Filter "*.gdshader" | ForEach-Object {
        Copy-Item -Path $_.FullName -Destination (Join-Path $sandboxShaders $_.Name) -Force
    }
}

# Also sync any shaders from Staging directories
Get-ChildItem -Path $stagingDir -Recurse -Filter "*.gdshader" | Where-Object {
    $_.FullName -notmatch "_LabPresentationSandbox"
} | ForEach-Object {
    Copy-Item -Path $_.FullName -Destination (Join-Path $sandboxShaders $_.Name) -Force
}
Write-Host "  [OK] Synced presentation and staging shaders" -ForegroundColor Green

# 6. Sync Proving Ground & Viewer Scenes and Scripts from Staging
$sceneScriptFilters = @("*ProvingGround.cs", "*AssetViewer.cs", "*Viewer.cs")
foreach ($filter in $sceneScriptFilters) {
    Get-ChildItem -Path $stagingDir -Recurse -Filter $filter | Where-Object {
        $_.FullName -notmatch "_LabPresentationSandbox" -and $_.Name -notmatch "MacroGeometryProvingGround|MicroSeismicAcousticsProvingGround"
    } | ForEach-Object {
        Copy-Item -Path $_.FullName -Destination (Join-Path $sandboxDir "Scripts\Scenes\$($_.Name)") -Force
    }
}

$sceneTscnFilters = @("*ProvingGround.tscn", "*AssetViewer.tscn", "*Viewer.tscn")
foreach ($filter in $sceneTscnFilters) {
    Get-ChildItem -Path $stagingDir -Recurse -Filter $filter | Where-Object {
        $_.FullName -notmatch "_LabPresentationSandbox" -and $_.Name -notmatch "MacroGeometryProvingGround|MicroSeismicAcousticsProvingGround"
    } | ForEach-Object {
        Copy-Item -Path $_.FullName -Destination (Join-Path $sandboxDir "Scenes\$($_.Name)") -Force
    }
}

# Also sync MinecraftCommandChat.cs and PixelArtToolIconGenerator.cs from Presentation UI
$mainChat = Join-Path $mainPresDir "Scripts\UI\MinecraftCommandChat.cs"
$mainIconGen = Join-Path $mainPresDir "Scripts\UI\PixelArtToolIconGenerator.cs"
$sandboxUI = Join-Path $sandboxDir "Scripts\UI"
if (-not (Test-Path $sandboxUI)) { New-Item -ItemType Directory -Path $sandboxUI -Force | Out-Null }
if (Test-Path $mainChat) {
    Copy-Item -Path $mainChat -Destination (Join-Path $sandboxUI "MinecraftCommandChat.cs") -Force
}
if (Test-Path $mainIconGen) {
    Copy-Item -Path $mainIconGen -Destination (Join-Path $sandboxUI "PixelArtToolIconGenerator.cs") -Force
}
Write-Host "  [OK] Synced staging scenes, MinecraftCommandChat and ProvingGround/Viewer scripts" -ForegroundColor Green

# 7. Build if requested
if ($Build) {
    Write-Host "`nBuilding Chimera.LabSandbox..." -ForegroundColor Cyan
    $env:Path = [Environment]::GetEnvironmentVariable("Path","Machine") + ";" + [Environment]::GetEnvironmentVariable("Path","User") + ";$toolsDir\dotnet;$toolsDir\godot\Godot_v4.7.2-stable_mono_win64"
    dotnet build $csprojPath --no-incremental
    if ($LASTEXITCODE -ne 0) {
        Write-Error "Chimera.LabSandbox build failed!"
        exit $LASTEXITCODE
    }
    Write-Host "  [SUCCESS] Chimera.LabSandbox built cleanly!" -ForegroundColor Green
}

# 8. Launch if requested
if ($Launch) {
    Write-Host "`nLaunching Godot Lab Presentation Sandbox with scene: $Scene..." -ForegroundColor Cyan
    $targetScenePath = "res://Scenes/$Scene"
    $allArgs = @("--path", $sandboxDir, $targetScenePath)
    if (-not [string]::IsNullOrWhiteSpace($AdditionalArgs)) {
        $allArgs += $AdditionalArgs -split '\s+'
    }
    Start-Process -FilePath $godotExe -ArgumentList $allArgs
}
