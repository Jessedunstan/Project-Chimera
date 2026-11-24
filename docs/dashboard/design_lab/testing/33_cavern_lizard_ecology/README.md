# Scenario 33: Subterranean Cavern Lizards Dynamic Food Web & Predator Drag Kinematics

## Overview
- **Category:** Rain World Subterranean Apex Ecology & Verlet Drag Physics
- **Author:** `1 - COMMANDER (Mainline & Gameplay)`
- **Verification Date:** 2026-11-25
- **Status:** Verified

## Architectural Invariants
1. **Zero Godot References in Chimera.Core:** All predatory evaluation, scent tracking, climbing vectors, and Verlet constraint mechanics operate strictly in `System.Numerics` and pure C# within `CavernLizardEcologyEngine.cs`.
2. **0-Byte GC Allocations:** `CavernLizardEcologyEngine.StepLizardMicroTick` and `SolveVerletDragConstraint` maintain 0-byte steady-state allocations across 1,000 continuous 60Hz ticks.
3. **Rain World Trophic Hierarchy:** Red Apex possesses 1250 N clamping bite force and preys on Green/Pink/Cyan lizards and troglodytes; Pink Climbers actively climb vertical voxel surfaces when tracking elevated prey.

## Telemetry & Verification
- Red Apex Lizard: Entity #101 (Bite: 1250 N, Behavior: `StalkingScent`, Drag Constraint: Active)
- Pink Climber Lizard: Entity #104 (Bite: 380 N, Behavior: `VerticalClimbing`, WallClimbing: 1)
- Stiff Verlet Distance Constraint: `MaxDragConstraintLength = 1.40m`
- Visual Proof: `screenshot_cavern_lizard.png`
