# 🦁 PROJECT CHIMERA: SKILL UP & WATCHDOG ARCHITECTURAL DIRECTIVE
## Transition to Continuous Latent Action Sliders (PAWlicy / Native LAM & ABot-World)

> **Context**: We are refactoring Project Chimera's movement, interaction, and autonomous bot testing away from brittle discrete state machines (e.g., `if (isRunning) play("run")`) into **Continuous Latent Action Sliders** grounded directly in `Chimera.Core` simulation data.

---

### 1. The Core Architectural Mandate: Sim Layer Primacy
- **NO VISION / VLM OVERHEAD IN SIMULATION**: The autonomous bot exploration loop runs 100% on `Chimera.Core` unmanaged C# state vectors (`Span<T>`, bounding boxes, velocity vectors, structural yield stress tensors).
- The presentation layer (Godot C#) is strictly a passive, read-only consumer or asynchronous snapshot verifier (`--capture-proof-and-exit`). Decision-making and physical locomotion emerge continuously from numerical tensors.

---

### 2. Immediate Codebase Refactoring Tasks in `Chimera.Core`
1. **Extend `SliderId.cs` and `ISliderModifiable.cs`**:
   - Register explicit continuous physical sliders:
     - `LocomotionMass` (slider ID for inertia / weight)
     - `StrideFrequency` (continuous footfall cadence, 0.5 Hz – 4.0 Hz)
     - `GroundContactYieldTensor` (terrain compliance / normal impulse reaction)
     - `LatentPhase` (continuous cycle offset eliminating foot sliding and ghosting)
2. **Kinematic & Locomotion Integration**:
   - Audit `HeroAvatar.cs`, `KinematicBody.cs`, and `MainWorld.cs`.
   - Remove hard-switched state branches (`if-else` ladders for idle/walk/run/sprint).
   - Compute position deltas and ground reactions using smooth continuous curves (`ContinuousCurves.cs`) driven by the latent slider tensors.
3. **Decoupled Autonomous Bot Loop**:
   - Implement a lightweight `SimBot` entity inside `Chimera.Core` that probes voxel geometry and terrain yield tensors without spawning Godot visual nodes.
   - When stress testing, run the tick loop uncapped (1,000+ ticks/sec) to simulate hours of player traversal in seconds.

---

### 3. Verification & Anti-Beetle Law
- Ensure that zero-shot locomotion does not produce foot-sliding, clipped voxel penetration, or broken momentum curves.
- If a visual proof artifact is needed, pass `--capture-proof-and-exit` to Godot headlessly to dump a screenshot without loading heavy interactive UI.
