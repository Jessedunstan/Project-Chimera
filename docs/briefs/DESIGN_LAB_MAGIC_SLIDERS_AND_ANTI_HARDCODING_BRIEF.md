# Project Chimera — Design Lab Deep-Sim Brief
## Physics-Coupled Slider Spellcrafting Engine, Anti-Hardcoding System Audit & Arcane Hotbar Matrix

> **Target Workspace:** `src/Staging/MagicSliders/` & Secondary Chat `DESIGN LAB: Magic Sliders & Anti-Hardcoding Audit`  
> **Applicable Laws:** Law I (Pure C# Core), Law IV (Voxel Primacy), Law V (Zero Hardcoding), Law VIII (Standard Controls & [Q] Toggle), Law IX (Embodied Grounding), Law XI (DF Simulation Depth)

---

## 1. Executive Summary & Forensic Audit
### 1.1 The Incident: Why Was Slot 6 Hardcoded to `TriggerToggleGasMask`?
- **Forensic Breakdown:** During early prototype iteration of the toxic spore hazard, an engineer implemented a quick presentation shortcut:
  ```csharp
  if (_activeHotbarSlot == 6) { TriggerToggleGasMask(); return; }
  ```
  When the full 9-slot `TactileHotbarHud` was integrated, Slot 6 was assigned to the **Water Bucket**, Slot 7 to the **Magma Crucible**, Slot 8 to **Granite Block**, and Slot 9 to **Basalt Block**. Because numeric slot checking preceded voxel raycasting and item catalog lookups, selecting Slot 6 permanently hijacked the user's right-clicks, toggling the respirator instead of pouring water or quenching obsidian.
- **The Systematic Anti-Hardcoding Mandate:**
  - Hardcoded numeric slot branches (`_activeHotbarSlot == N`) violate **Law V (Zero Hardcoding)** and **Law VIII (Anti-Fake-Control Mandate)**.
  - All gameplay interactions MUST evaluate the authoritative item state: `_tactileHotbarHud.ActiveItem.Key` or `SimItemArchetypeId`.
  - The secondary chat must execute a full codebase audit across `src/Chimera.Presentation.Godot/` to eliminate any remaining raw slot number checks, converting them to data-driven archetype records.
  - A permanent AST-based architecture regression test must be added to `ContractsAndArchitectureTests.cs` ensuring `_activeHotbarSlot == [0-9]` never appears in action dispatch methods.

---

## 2. Dwarf Fortress Magic Invariant: Conservation of Mass vs. Arcane Spells
### 2.1 The Absurdity of the 1000L Handheld Bucket
- A physical iron bucket has a volume of $V \approx 12\text{L}$ and mass of $\approx 14\text{kg}$ when full.
- Discharging 1,000 liters (1 metric ton / $1\text{m}^3$) of water from a standard handheld bucket violates the physical conservation of mass. If a bucket automatically refills indefinitely, it is NOT a bucket—it is an **Inscribed Runic Artifact** or a **Conjuration Spell**.
- Chimera will strictly bifurcate these two domains:
  1. **Mundane Buckets / Containers:** Strictly hold discrete physical fluid units ($12\text{L}$), filled by right-clicking an authentic in-world water block and emptied into a basin.
  2. **Arcane Slider Spells & Runic Crucibles:** Draw ambient mass/energy from the environment or elemental planes according to continuous physical sliders.

---

## 3. The Continuous Physics-Coupled Slider Spellcrafting Engine
Rather than rigid D&D spell slots or hardcoded "Fireball" scripts, Chimera's magic operates as a **Universal Physics Tensor Manipulator** governed by continuous mathematical sliders ($0.0 \dots 1.0$).

### 3.1 Primary Arcane Discipline Sliders
1. **Manifestation & Source Slider ($S_{\text{source}}$):**
   - **0.0 (Ambient Environmental Extraction):** Pulls moisture, heat, or minerals directly from surrounding air and voxels. In a dry desert, water spells fail or cost extreme stamina; in a humid cavern, water condensates effortlessly.
   - **0.5 (Transmutation):** Converts an existing substrate into another (e.g., transmuting stone dust into muddy silt, or water into basalt).
   - **1.0 (Planar Conjuration):** Taps raw unmanaged mana to manifest matter directly into the world.
2. **Kinetic & Telekinetic Vector Sliders ($S_{\text{vector}}$):**
   - **Mass Flow Rate ($\dot{m}$):** $0.1\text{ kg/s} \dots 100\text{ kg/s}$ (gentle trickle to cutting industrial hydro-jet).
   - **Muzzle Velocity ($v$):** $1\text{ m/s} \dots 65\text{ m/s}$ (gravity drip to armor-piercing ballistic blast).
   - **Dispersion & Stream Shape:** Tightly collimated linear ray $\rightarrow$ coherent spherical orb $\rightarrow$ wide conical mist.
3. **Enthalpy & Thermodynamic Slider ($S_{\text{thermal}}$):**
   - Modulates Kelvin temperature ($150\text{K} \dots 2000\text{K}$):
     - $150\text{K} \dots 273\text{K}$: Flash-freezes water into jagged crystalline ice projectiles that fracture bone.
     - $285\text{K} \dots 370\text{K}$: Liquid water jet that douses fires and quenches magma into obsidian.
     - $373\text{K} \dots 600\text{K}$: Scalding steam explosion that cooks flesh and exerts Pascal hydrostatic pressure.
     - $1200\text{K} \dots 2000\text{K}$: Basalt lava jet that melts rock and ignites combustible timber.
4. **Physical World Invariant Slider Modulation:**
   Spells can directly manipulate the `Voxel.Sliders` unmanaged struct across an area of effect:
   - **Friction / Slipperiness Slider:** Zeroes surface shear resistance (creates frictionless ice surfaces where actors slide uncontrollably).
   - **Shear Fracture / Brittleness Slider:** Lowers granite yield strength from $4,800\text{ kPa}$ down to $200\text{ kPa}$, allowing bare hands to crumble massive vaults.
   - **Gravity Tensor ($\vec{g}$):** Inverts or dampens local gravitational acceleration across an AoE sphere.
   - **Acoustic Dampening:** Eliminates sound propagation for stealth mining.
   - **Bioluminescence & Optical Refraction:** Controls light emission and visibility.

### 3.2 Experiential Progression: The Unmanaged Mastery Sliders
- Every microtick of spell casting tracks experiential wear in an unmanaged `SpellcraftingMasteryRecord`.
- As a dwarf or hero casts telekinetic water jets, their **Hydromancy Mastery Slider** smoothly climbs from $0.00 \rightarrow 1.00$.
- Higher mastery unlocks wider slider thresholds:
  - *Novice:* Area of effect capped at $1.5\text{m}$, thermal range $280\text{K} \dots 320\text{K}$.
  - *Archmage:* Area of effect expandable to $16.0\text{m}$, thermal range $150\text{K} \dots 2000\text{K}$, dual-discipline fusion unlocked.

---

## 4. Presentation & Control Integration
### 4.1 The [Q] Hotbar Swap Key
- **Standard Controls Integration:**
  - Pressing **[Q]** instantly toggles the bottom hotbar between **Mundane Physical Tools** (Pickaxe, Shovel, Torch, Anvil, Flask) and **Arcane Spell Matrix** (Active Custom Spells 1–9).
  - Mouse wheel and keys `1-9` cycle spells seamlessly.
  - First-person viewmodel canted arm shifts from holding steel tools to glowing runic hand gestures with elemental particle emission.

### 4.2 Interactive Spellcrafting Matrix UI (Better than PoE2)
- Unlike Path of Exile 2's pre-baked static passive tree, Chimera's Spellcrafting Matrix is an **Interactive Vector-Lattice Sandbox**:
  1. **Source Node:** Choose Conjuration vs. Ambient Extraction.
  2. **Substance Core:** Select Matter (Water, Magma, Granite, Steam, Lightning, Void).
  3. **Continuous Physical Sliders:** Interactive dials for AoE, Compression, Thermal Enthalpy, Velocity, and Duration.
  4. **Live In-UI Simulation Canvas:** A real-time GPU sub-viewport showing the exact physical projectile/fluid beam interacting with test blocks before saving to hotbar slot!

---

## 5. Secondary Chat Action Plan & Deliverables
The secondary chat (`DESIGN LAB: Magic Sliders & Anti-Hardcoding Audit`) must deliver:
1. **`src/Chimera.Core/Magic/`**:
   - `ContinuousMagicSliderEngine.cs` (pure C#, unmanaged structs, 0-byte GC alloc).
   - `SpellTensorDescriptor.cs` (unmanaged struct packing source, vector, thermal, and AoE sliders).
   - `SpellMasteryTracker.cs` (continuous XP curves).
2. **`src/Chimera.Presentation.Godot/Scripts/Magic/`**:
   - `ArcaneHotbarController.cs` ([Q] hotbar swap and spellcasting hand rig).
   - `SpellcraftingMatrixModal.cs` (interactive visual slider lattice with real-time test preview).
3. **Anti-Hardcoding AST Audit**:
   - Sweep all presentation scripts and replace numeric slot branches with `HotbarItem.Key`.
   - Add AST lint test in `src/Chimera.Tests/ContractsAndArchitectureTests.cs`.
