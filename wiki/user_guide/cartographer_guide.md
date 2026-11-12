---
title: "Chimera Seed Cartographer & Geological Formation Finder (Chunkbase / Amidst Parity)"
category: "user_guide"
status: "stable"
last_updated: "2026-11-10"
owner_role: "1 - COMMANDER"
source_files:
  - "tools/ChimeraCartographer/Program.cs"
  - "tools/ChimeraCartographer/GeologicalFormationScanner.cs"
  - "tools/ChimeraCartographer/InteractiveGuiGenerator.cs"
  - "tools/ChimeraCartographer/TerminalMapRenderer.cs"
depends_on:
  - "src/Chimera.Core/Macro/Geology/GeologicalStratigraphyGenerator.cs"
  - "src/Chimera.Core/Voxels/CavernRegionCarver.cs"
---

# Chimera Seed Cartographer & Geological Formation Finder

The **Chimera Seed Cartographer** is a pure C# high-performance CLI/GUI tool (`tools/ChimeraCartographer/`) providing Chunkbase and Amidst parity for Project Chimera world seeds.

## 1. Architectural Highlights
- **Pure C# Model-View Isolation**: Zero Godot references. Directly consumes `Chimera.Core.dll` and evaluates procedural geology via `GeologicalStratigraphyGenerator` and `CavernRegionCarver`.
- **Sub-50ms Multithreaded Scanning**: Scans a 32x32 chunk region (512m × 512m, 1,024 chunks, 262,144 surface voxels) in ~41ms (>24,000 chunks/second) using thread-stack `ReadOnlySpan<int>` buffers and deterministic 64-bit coordinate hashing.
- **5-Tier Geological Detection**:
  1. 🌊 **Lakes**: Surface depressions below sea level ($Y < 56$), calculating total water volumes ($m^3$) and relief drop.
  2. ⚡ **Canyons**: Vertical drop gorges with steep shear slopes and cantilever overhang ratios.
  3. 🏔️ **Spires**: Alpine summits, deep plutonic Raw Adamantine Underworld spires, and volcanic kimberlite diamond pipes.
  4. 💧 **Aquifers**: Subterranean Sunken Sea fluid reservoirs in Cavern Layer 2 ($Y \in [-39, -14]$).
  5. 🕳️ **Caves**: Subterranean cavern chambers (Spore Forest, Sunken Sea, Adamantine Abyss) with rock beam cantilever overhang stress ratios.

## 2. CLI Usage

```powershell
# Fast scan with default seed 1337 across 32x32 chunks
dotnet run --project tools/ChimeraCartographer/ChimeraCartographer.csproj

# Targeted formation scan with JSON export
dotnet run --project tools/ChimeraCartographer/ChimeraCartographer.csproj -- --seed 1337 --radius 16 --find lakes,canyons,spires --json output.json

# Launch interactive HTML5 Chunkbase-style web GUI
dotnet run --project tools/ChimeraCartographer/ChimeraCartographer.csproj -- --seed 1337 --radius 16 --gui
```

## 3. PowerShell & Desktop 1-Click Launchers
- Root batch launcher: `run_cartographer.bat`
- PowerShell wrapper: `.\scripts\scan_chimera_seed.ps1 -Seed 1337 -Radius 16 -Find all -Gui`
- **Agent Testbed Finder (`scripts/find_formation.ps1`)**:
  - Used by swarm chats (`COMMANDER`, `DESIGN LAB`, `SKILL UP`) to instantly locate test coordinates in any seed:
  ```powershell
  # Find 10 nearest canyons near (0, 0)
  powershell -File scripts/find_formation.ps1 -Type Canyon -Near "0,0" -Seed 1337

  # Find deep lakes with minimum relief
  powershell -File scripts/find_formation.ps1 -Type Lake -MinRelief 8 -Seed 1337

  # Find adamantine spires or mountain peaks
  powershell -File scripts/find_formation.ps1 -Type Spire -Seed 1337
  ```
  - Outputs ready-to-paste Godot spawn vectors: `new Vector3(x, y, z)` for test scenarios.

## 4. Interactive Web UI (`docs/dashboard/cartographer.html`)
- **Dynamic Seed Testing**: Type any seed in the top input and press Enter or click **"🔍 Scan"**. Click **"🎲"** for random seeds.
- **Scroll & Pan Controls**: Use WASD, Arrow keys, the on-screen Pan Pad (◀, ▶, ▲, ▼), or mouse drag to pan smoothly across the map. Mouse wheel zooms anchored to cursor.
- **Lake Clustering**: Multiple water chunks belonging to the same contiguous lake are automatically clustered into a single, prominent lake badge at the deepest basin.
- **1-Click Copy**: Click "📋 Copy Vector3" on any card to copy `new Vector3(X, Y, Z)` to clipboard. Click "🎯 Focus Map" to center the viewport on that formation.
