# Scenario 43: Continuous Physics-Coupled Slider Spellcrafting Engine & Arcane Hotbar Matrix

## 1. Overview & Architectural Grounding
In Project Chimera, magic is not governed by rigid D&D spell slots or hardcoded scripts; it operates as a **Universal Physics Tensor Manipulator** coupled directly to continuous mathematical sliders ($0.0 \dots 1.0$), authentic Dwarf Fortress voxel thermodynamics, and discrete 60Hz fluid/mass conservation loops.
Chimera strictly bifurcates mundane containers from arcane crucibles: standard handheld buckets hold discrete physical fluid volumes ($12\text{L}$), while arcane spells manipulate mass flow ($\dot{m} = 0.1 \dots 100\text{ kg/s}$), ballistic muzzle velocity ($v = 1.0 \dots 65.0\text{ m/s}$), thermal enthalpy ($150\text{K} \dots 2000\text{K}$), area of effect ($0.5\text{m} \dots 16.0\text{m}$), and local voxel yield tensors.

## 2. Invariants & Physics Formalisms
- **Pure C# Core Engine (`src/Staging/MagicSliders/ContinuousMagicSliderEngine.cs`):** Zero references to Godot; relies purely on `System.Numerics`.
- **Classical Fluid & Ballistic Tensor Evaluation:**
  - Instantaneous Thrust: $F = \dot{m} \cdot v$ (Newtons)
  - Kinetic Power: $P = \frac{1}{2} \dot{m} \cdot v^2$ (Watts)
  - Specific Enthalpy & Phase Determination:
    - $T < 273.15\text{K}$: Flash-freezes water into jagged crystalline ice needles (latent heat of fusion $334\text{ kJ/kg}$) with near-zero surface friction ($\mu \le 0.02$).
    - $273.15\text{K} \le T \le 373.15\text{K}$: Liquid hydro-jet dousing fires and eroding silt ($c_p = 4,184\text{ J/(kg}\cdot\text{K)}$).
    - $373.15\text{K} < T \le 1100\text{K}$: Superheated steam expansion ($1:1600$ volumetric expansion, latent heat $2,260\text{ kJ/kg}$) exerting hydrostatic pressure.
    - $T \ge 1100\text{K}$: Molten basalt magma ($1450\text{K}$, $c_p = 1,250\text{ J/(kg}\cdot\text{K)}$); upon contact with ambient moisture, instantly vitrifies into conchoidal obsidian with conchoidal scalpel sharpness ($4.2\text{nm}$).
- **Experiential Mastery Bounds (`SpellMasteryTracker.cs`):**
  - Novice ($0.0$ mastery): AoE capped at $1.5\text{m}$, thermal range $280\text{K} \dots 320\text{K}$, velocity $15\text{ m/s}$.
  - Archmage ($1.0$ mastery): AoE expandable to $16.0\text{m}$, thermal range $150\text{K} \dots 2000\text{K}$, velocity $65\text{ m/s}$.
- **Voxel Invariant Slider Modulation:**
  - Modulates granite shear yield strength from $4,800\text{ kPa}$ down to $200\text{ kPa}$ via continuous brittleness tensors.
  - Modulates local gravity vector factor ($-1.0g \dots +2.0g$).
  - Modulates acoustic shockwave propagation down to zero for silent stealth mining.
- **Discrete 60Hz Steady-State Simulation:** Verified $0$-byte GC delta across 10,000 tick evaluations in discrete 60Hz loops (`Span<T>` stack buffers and unmanaged blittable structs).

## 3. Presentation & Controls Integration
- **Standard Controls Integration (`ArcaneHotbarController.cs`):**
  - Standard **[Q]** key toggles between Mundane Physical Hotbar (Pickaxe, Shovel, Torch, Anvil, Flask) and Arcane Spell Matrix (Active Spells 1–9).
  - First-person runic viewmodel hand rig with elemental color synthesis (cyan water, red-orange magma, white steam, amber lightning, deep violet void).
- **Interactive Spellcrafting Matrix UI (`SpellcraftingMatrixModal.cs`):**
  - Interactive slider lattice sandbox with live GPU SubViewport 3D proof.
  - Real-time in-UI physical telemetry HUD and 1-click inscription into active hotbar slots.
