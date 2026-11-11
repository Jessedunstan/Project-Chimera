# Tactile Radar Mini-Map HUD Overlay

## Overview
Tactile in-game circular radar mini-map HUD node for Project Chimera. Delivers real-time situational awareness by procedurally sampling local geological stratigraphy within a 32m, 64m, or 128m radius around the avatar.

## Architectural Guarantees
- **Model-View Invariance (Law I):** Pure C# `MiniMapElevationSampler` in `Chimera.Core` with zero Godot engine references. Presentation consumes via pre-allocated RGBA span buffer.
- **Zero Steady-State Heap Allocation (Law I):** Updates texture buffer directly without re-allocating heap memory in `_Process`. Re-samples only on spatial translation > 2.0m.
- **Controls & Kinematics (Law VIII):** Press `[M]` to toggle mini-map visibility. Press `[N]` to cycle zoom radius (32m -> 64m -> 128m).
- **Pixel-Art & Contrast (Law X):** Beveled slate bezel, radar reticle rings, cardinal directions (N, S, E, W), dynamic player heading chevron, and real-time coordinate badge.

## Visual Verification Proof
- `screenshot_minimap_hud.png` captured via automated headless run.
