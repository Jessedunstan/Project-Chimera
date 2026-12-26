---
name: chimera-tactile-parity
description: >-
  Tactile Gameplay & First-Principles Playability Auditor ("Better Minecraft / Game Mash" standard) mined from past transcripts. Audits progressive block-mining crack stages, first-person walkability and 2-block spawn clearance (no third-person bloat, no spawning trapped inside blocks), 3D raycast placement preview, Z-slicing (Q/E), and physical in-world crafting stations.
---

# Project Chimera — Tactile Gameplay & "Game Mash / Better Minecraft" Parity Skill (`chimera-tactile-parity`)

## 1. Origin (Mined from Past Transcripts)
Synthesized directly from recurring gameplay and feel feedback across transcripts `4428bdab`, `1cd93672`, `9e93f085`, and `14118e68`:
- *"You were supposed to extract what was useful from my last game creation, Game Mash. It used the system that MC used, the block showed damage as you mined it."*
- *"We don't need or want 3rd person... also I can't walk and seem to be trapped in the square thing."*
- *"Visual Polish, I can still see through the land... and yes we can destroy and place blocks but they look like a wall of one colour and you can't see the individual blocks, also they place right in front of the screen."*
- *"We still can't walk and the Z slice does not yet work | and can't build or mine... we still need to make a menu for the first person view so that it resembles the Minecraft one to a degree but hybridise it with the adventure menu from DF and RimWorld."*

## 2. When It Runs & Trigger Keywords
- **When It Runs:** Whenever auditing or implementing player controls, camera modes, voxel shaders, block mining/placement, spawning, or UI menus in `src/Chimera.Presentation.Godot/` and `src/Chimera.Core/Voxels/`.
- **User Trigger Keywords:** `"game mash"`, `"better minecraft"`, `"block damage"`, `"cracks"`, `"can't walk"`, `"trapped"`, `"see through the land"`, `"one colour"`, `"3rd person"`, `"z slice"`, `"first person menu"`.

## 3. The 6 Non-Negotiable Tactile Parity Gates
1. **Camera & Locomotion Discipline (No 3rd-Person Bloat):**
   - Only two camera modes exist: **Commander Orbit** (`CommanderOrbit`) and **Hero First-Person** (`HeroFirstPerson`). Third-person camera mode is permanently removed.
   - Player spawning MUST use `SpawnPointResolver` within $\pm 500\text{m}$ of origin with solid ground beneath feet and $\ge 2$ vertical air blocks of headroom so the player never spawns entombed inside geometry.
2. **Tactile Block Delineation & Progressive Mining Cracks ("Game Mash" Standard):**
   - `voxel_terrain.gdshader` MUST render 1x1 block outer grout lines, directional chamfer bevels, running-bond masonry on stone walls, and surface micro-grain so greedy-meshed walls never look like flat plastic slabs.
   - As `VoxelWorld.MineVoxelWithStriker` accumulates micro-fissure plastic strain (`bits 0..5` of `Voxel.CustomData`, $0..63$), the presentation layer must visually reflect progressive block fracture/damage stages before the block shatters.
3. **3D Raycast Placement Preview Cursor:**
   - Before placing a voxel, a translucent 1.02m wireframe/preview box (`_placementPreviewBox`) snaps to `hit.PlacementVoxel`, preventing accidental mid-air placement directly in front of the camera lens.
4. **Single-Pass Solid Mountain Mantle (Zero See-Through Terrain):**
   - `GeologicalStratigraphyGenerator.SampleVoxel` preserves a $\ge 8\text{m}$ solid surface roof above 3D caverns, preventing hollow surface holes or seeing through the ground.
5. **Instant GPU Z-Slicing (`Q` / `E`):**
   - Dynamic surface-calibrated vertical slicing via `Q` and `E` discards upper layers cleanly in the shader so players can inspect subterranean caverns and rooms in Commander mode.
6. **Hybrid Survival / Creative & Adventure UI (`E`, `Tab`, `B`, `F3`, `Esc`) & 1-Click Scenario Launch (`7d53368b` Step 232):**
   - Clean bottom hotbar HUD + central `+` crosshair by default; technical debug telemetry hidden behind `F3` toggle; hybrid Minecraft/DF/RimWorld inventory and Architect menus accessible via `E` / `Tab` / `B`.
   - Playtest scenarios MUST expose 1-click ready-by-default launch controls rather than requiring the user to type manual chat commands.
