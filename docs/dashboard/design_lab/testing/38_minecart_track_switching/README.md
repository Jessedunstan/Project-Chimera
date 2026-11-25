# Scenario 38: Subterranean Minecart Track Switching & Gravitational Kinetic Braking

## 1. Overview & Architectural Grounding
In Project Chimera, subterranean rail logistics mirror authentic Dwarf Fortress and industrial railway dynamics. Minecarts traveling through deep cavern haulage networks encounter physical track turnout switches (tangent vs. divergent lines) and mechanical friction retarders/brake rails. Rather than instant stopping or magical trajectory snapping, switching conserves scalar kinetic energy while redirecting momentum vectors, and brake rails dissipate kinetic energy ($E_k = \frac{1}{2}mv^2$) through cast-iron shoe friction into dissipated thermal energy ($\Delta Q = m_{shoe} c_p \Delta T$).

## 2. Invariants & Physics Formalisms
- **Pure C# Core Engine (`Chimera.Core.Macro.Minecarts.MinecartTrackSwitchingEngine`):** Zero references to Godot; relies purely on `System.Numerics.Vector3`.
- **Momentum Conservation Across Turnouts:**
  - Divergent curved switches preserve linear velocity magnitude while altering heading direction.
  - Tangent pass-through routes maintain undisturbed linear travel vectors.
- **Dynamic Frictional Retarder Rails:**
  - Friction brake modes: `Light` (25% reduction), `Medium` (50% reduction), `Heavy` (80% reduction), `EmergencyClamping` (complete halt, high thermal dump).
  - Kinetic dissipation converts into measurable thermal load ($4,335\text{ J}$ dissipated during heavy braking).
- **Zero Steady-State Allocations:** Verified $0$-byte GC delta across 1,000 tick evaluations in discrete 60Hz loops.

## 3. Visual Verification Proof
![Subterranean Minecart Track Switching & Kinetic Braking](screenshot_minecart_switch.png)
- **Engine:** Godot 4.7.2 Mono (Forward+ Vulkan Hardware Renderer).
- **Seed:** `1337` (`0x0000000000000539`).
- **Telemetry Verified:** TURNOUT: DIVERGENT | Brake Rail Mode: FrictionBrakeHeavy | Dissipated Energy: 4335 J | Brake Shoe Temp: 294.0 K.
