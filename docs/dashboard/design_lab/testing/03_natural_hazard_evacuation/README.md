# Scenario 03: Emergent Natural Hazards & Animal Disaster Evacuation

## Overview
Implements **Frontier A (Rain World Ecology — Anti-Den Mandate)**. Replaces artificial cyclic rain timers and script-locked hibernation dens with occasional, emergent natural disasters (flash floods, seismic tremors) and dynamic animal hazard sensing.

Instead of artificial den lock-in, creatures dynamically read topographical and seismic hazard gradients directly from the 3D voxel volume:
1. **Flash Flood Inundation:** Rising floodwaters ($\Delta P_{\text{fluid}} > 0$) trigger high-ground animal steering along upward elevation gradients ($\nabla Y$ ascent vectors) toward high bluffs, trees, and safe plateaus.
2. **Seismic Acoustic Tremors:** Micro-seismic vibrations trigger dynamic evacuation from unsupported cantilever overhangs and cave ceilings toward open sky and grounded bedrock columns.

## Architecture
- **Engine:** `NaturalDisasterEngine` (pure C#, 60Hz discrete tick determinism, zero modulo timer).
- **Sensory State:** `CreatureHazardSensorState` (32-byte unmanaged struct, cache-line aligned, zero GC).
- **Sensory Evaluator:** `CreatureHazardSensor` (pure stack execution, evaluates local elevation gradients and vertical ceiling raycasts).
- **Kinematic Controller:** `AntiDenDisasterBehavior` (translates escape vectors into fleeing kinematics and jump/climb impulses).

## The Anti-Den Invariants
1. **Zero Cyclic Rain Timers:** Hazards emerge stochastically from continuous environmental noise or geological triggers, never a fixed cyclic modulo clock ($t \pmod T = 0$).
2. **Zero Scripted Hibernation Dens:** Creatures survive emergent disasters through dynamic topographical navigation and spatial reasoning, not by crowding into artificial numbered shelters.
3. **Zero Steady-State Heap Allocations:** All sensory evaluations, gradient calculations, and escape vectors execute entirely on the stack using unmanaged structs and static tables.

## Pre-Built Proving Ground Environment
The pre-built 3D test scenario features:
1. **Low Riverbed Basin ($Y = 0..2$):** Deep canyon basin subject to surge inundation during flash floods.
2. **Steep Granite Ascent Shelf ($Y = 3..7$):** Tiered ledges requiring climbing impulses to reach higher elevations.
3. **Cantilever Limestone Overhang ($Y = 6$):** 6-meter rock shelf overhanging the canyon floor. Under seismic tremor, animals beneath it immediately evacuate horizontally toward open sky.
4. **High Plateau Refuge ($Y \ge 8$):** High elevation grounded bedrock plateau representing true emergent safety from floods and rockfalls.

## Performance
- **Sensory Evaluation Budget:** $< 0.02\text{ ms}$ per creature.
- **Tick Determinism:** Strict 60 Hz discrete micro-ticks.
- **GC Allocation:** 0 bytes steady-state heap allocation across 1,000+ ticks.
