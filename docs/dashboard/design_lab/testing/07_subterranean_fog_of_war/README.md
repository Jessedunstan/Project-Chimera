# Scenario 07: 3D Subterranean Fog of War & Anti-Cheat Occlusion

## Overview
A dedicated 3D Proving Ground for pure C# 3D Subterranean Fog of War, line-of-sight (LOS) raycasting with solid rock occlusion, anti-cheat Z-slice cutaway pitch-black stone (`#08080A`), and multi-benefit greedy mesh culling that skips 100% undiscovered chunks to eliminate GPU memory overhead.

## Core Systems & Innovations

### 1. Pure C# 3D Line-of-Sight Raycaster (`SubterraneanFogOfWarEngine.cs`)
- Consumes `Chimera.Core.Voxels.ChunkDiscoveryMask` (2 bits per cell):
  - `0 = Undiscovered`: Pitch-black cutaway stone (`#08080A`), completely occluded from player vision.
  - `1 = ExploredFog`: Muted desaturated stone patina, persistent memory of discovered cavern terrain.
  - `2 = ActiveLineOfSight`: Full vibrant vertex colors, natural rock strata striations, tactile chamfers, and live dynamic lighting.
- Fast 3D Bresenham/DDA line-of-sight raycaster originating from pawns/torches (radius 12–14m), stepping at 10Hz with 0 GC allocations.
- Stops ray propagation upon encountering solid rock to maintain strict subterranean anti-cheat occlusion.

### 2. Multi-Benefit Synergy: Zero-VRAM Greedy Mesher Cull
- `ShouldMeshChunk(ChunkCoord coord)` filter:
  - If a chunk's discovery mask is 100% undiscovered (`IsEntirelyUndiscovered == true`), the mesher completely skips quad generation and GPU upload.
  - Eliminates VRAM allocation for deep underground caverns, magma pools, and unmined mountain interiors until the player actually tunnels toward them.

### 3. Anti-Cheat Cutaway Shader (`subterranean_fog_of_war.gdshader`)
- Undiscovered voxels render as deep pitch-black cutaway stone (`#08080A`), completely preventing players from using Q/E Z-slicing to peek into mountains to scout hidden caverns and ore deposits.
- Explored fog renders with a muted desaturated stone patina (`mix(patina, base_color, 0.22) * 0.45`).
- Active LOS renders with full vertex colors, Planckian thermal glow, and bioluminescent emission.

### 4. Stationary Torches & Pickaxe Tunneling
- Player can excavate tunnels through solid granite/basalt mountain rock with [LMB].
- As soon as the tunnel breaches into the hidden chamber, LOS rays illuminate the ancient cavern, revealing Gold Ore and Adamantine veins.
- Placing stationary torches with [F] permanently anchors illuminated vision bubbles in explored chambers.

## Controls
- **[LMB]:** Mine targeted voxel block / excavate tunnel into mountain
- **[RMB]:** Place selected block from hotbar
- **[1..6]:** Select building material (Granite, Limestone, Basalt, Gold, Adamantine, Loam)
- **[F]:** Place stationary torch on targeted surface
- **[Q / E]:** Lower / raise Z-Slice cutaway plane (Anti-Cheat verification)
- **[T]:** Toggle Debug Full Reveal mode (inspect what the mountain is hiding)
- **[R]:** Reset mountain terrain and clear fog of war
- **[F12]:** Capture instant proof screenshot
- **[ESC]:** Toggle first-person mouse capture

## Launching
Run the 1-click batch launcher from repo root:
```cmd
Launch_DesignLab_Scenario_07_FogOfWar.bat
```
