<#
.SYNOPSIS
    Chimera Seed Cartographer & Geological Formation Finder ("Chunkbase / Amidst" standard for Project Chimera).
.DESCRIPTION
    Invokes the high-performance pure C# ChimeraCartographer CLI/GUI tool to locate specific emergent geological features:
    - Lakes & Reservoirs (water volume, relief drop, coordinates)
    - Canyons & Chasms (vertical relief drop >= 6m, cantilever overhang ratio)
    - Spires (Alpine peaks, mythic underworld adamantine spires, kimberlite pipes)
    - Aquifers (Cavern 2 Sunken Sea subterranean water tables)
    - Caves (Cavern 1 Spore Forest, Cavern 2, Cavern 3 chambers with ceiling cantilever stress)
.PARAMETER Seed
    World seed number or alphanumeric text (default: 1337)
.PARAMETER Radius
    Radius in 16x16 chunk coordinates to scan around origin (default: 16 -> 32x32 chunks, 512m x 512m)
.PARAMETER Find
    Specific formations to find: "all", "lakes", "canyons", "spires", "aquifers", "caves"
.PARAMETER Json
    Optional JSON file path to export results
.PARAMETER Html
    Optional HTML file path to export Chunkbase/Amidst parity interactive map
.PARAMETER Gui
    Switch to launch interactive HTML5 map in default web browser
#>

param(
    [string]$Seed = "1337",
    [int]$Radius = 16,
    [string]$Find = "all",
    [string]$Json = "",
    [string]$Html = "",
    [switch]$Gui
)

$ErrorActionPreference = "Stop"
$env:Path = [Environment]::GetEnvironmentVariable("Path","Machine") + ";" + [Environment]::GetEnvironmentVariable("Path","User");
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8;
$OutputEncoding = [System.Text.Encoding]::UTF8;

$toolProj = Join-Path $PSScriptRoot "..\tools\ChimeraCartographer\ChimeraCartographer.csproj"
$argsList = @("--seed", $Seed, "--radius", $Radius, "--find", $Find)
if ($Json -ne "") { $argsList += @("--json", $Json) }
if ($Html -ne "") { $argsList += @("--html", $Html) }
if ($Gui) { $argsList += @("--gui") }

dotnet run --project $toolProj -- $argsList
