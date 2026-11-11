# 53 Micro-Voxel Items & Hotbar Viewmodels

## Overview
Connects all 53 sculpted micro-voxel items from Scenario 14 / Asset Studio into the player's tactile 9-slot hotbar HUD (`TactileHotbarHud.cs`) and first-person viewmodel rig (`HeroFirstPersonArmNode3D.cs`) in `MainWorld.cs`.

## Architectural Guarantees
- **Voxel Primacy & Artistry (Law IV & Law X):** Zero Godot primitive `BoxMesh` or `CylinderMesh` mockups. Every item is sculpted from discrete micro-voxels with hue-shifted palettes and 3:1 contrast ratios.
- **Embodied Agency (Law IX):** Equipped items appear visibly held by the avatar's articulated fist in natural canted viewmodel grip perspective with no-clip depth priority.
- **Tactile Kinematics (Law VIII):** 1–9 hotbar slots select primary items. Rapid double-tap (<= 350ms) toggles Tier 2 secondary equipment. Mouse wheel cycles active slots.
- **Universal Kinetic Striker Integration (Law IX):** Equipping an item dynamically initializes its physical striker mass, contact area, sharpness, and yield parameters.

## Visual Verification Proof
- `screenshot_hotbar_items.png` captured via automated headless run.
