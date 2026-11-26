# DISPATCH DOSSIER: PROCEDURAL CONTINUOUS-SLIDER MAGIC SYSTEM & ANTI-HARDCODING PURGE
**Document Identifier:** `docs/handoffs/DISPATCH_PROCEDURAL_MAGIC_AND_ANTI_HARDCODING.md`  
**Target Chat Identity:** `LAB: Procedural Magic & Anti-Hardcoding Overhaul` (or `2 - DESIGN LAB & R&D`)  
**Target Staging Directory:** `src/Staging/ProceduralMagicSliders/`  
**Governing Laws:** Chimera Unbreakable Laws I, II, III, IV, V (Zero Hardcoding), VII, VIII, IX (Embodied Agency), X, XI (DF Authentic Sim), XII  

---

## 📋 READY-TO-PASTE PRIMARY CHAT PROMPT FOR SUCCESSOR SESSION

```markdown
Chat Identity: LAB: Procedural Magic & Anti-Hardcoding Overhaul
Core Mission: Eradicate hardcoded hotbar/item branch hacks across MainWorld.cs, ground physical water containers in strict 12L mass conservation, engineer a Dwarf Fortress-grade procedural continuous-slider magic system coupled to material yield tensors, wire Q-key hotbar layer swapping, and build a Path of Exile 2-grade visual spellcrafting matrix in src/Staging/ProceduralMagicSliders/.

Please read docs/handoffs/DISPATCH_PROCEDURAL_MAGIC_AND_ANTI_HARDCODING.md and execute the 5-phase roadmap with 100% green tests and zero steady-state GC allocations.
```

---

## 🔍 PART I: ROOT-CAUSE FORENSIC & SYSTEMATIC ANTI-HARDCODING AUDIT

### 1. Incident & Dependency Audit
- **Issue:** Slot indices and item string branches (`gas_mask`, `ale`, `tincture`) were previously hardcoded in `MainWorld.cs`.
- **Clean Architecture:** Replace with unmanaged `SimItemCapabilityFlags` (bitmask for StrikingTool, VoxelPlacer, ConsumableIngest, WearableApparel, RespiratoryApparatus, FluidContainer, ArcaneFocus). Right-click dispatch queries item capability flags rather than hardcoded slot indices.

---

## 🌊 PART II: WATER BUCKETS, RUNIC ARTIFACTS & CONSERVATION OF MASS
- **12L Iron Bucket:** $V = 12\text{L}$ ($0.012\text{m}^3$), mass $= 12.0\text{kg}$ when full. Finite capacity; no magical infinite refill.
- **RunicSpringBucket:** Engineered Dwarven artifact inscribed with `RuneOfEndlessSpring`, functioning as an atmospheric phase transducer siphoning ambient moisture using thermodynamic energy.
- **Macroscopic Streams (>1000L):** Managed via the continuous-slider magic system rather than handheld physical buckets.

---

## 🔮 PART III: PROCEDURAL CONTINUOUS-SLIDER MAGIC SYSTEM
- **7 Continuous Sliders:**
  1. `SubstanceCore` (Vacuum, Transmutation, Condensation, Groundwater).
  2. `TemperatureKelvin` ($100\text{K} - 3500\text{K}$).
  3. `KineticThrustMode` (Evaporation, Spray, High-Velocity Jet, Ballistic Orb, Beam).
  4. `DispersionAngle` & `AoERadius` ($0.05\text{m} - 16.0\text{m}$).
  5. `MaterialAlterationTensor` (Gravity scale, friction, Young's modulus, yield stress).
  6. `DischargeDurationSeconds` ($0.1\text{s} - 30.0\text{s}$).
  7. `CompressionDensity` ($0.1 - 10.0$).
- **Mana Power Formula:** $P_{\text{mana}} = \dot{m} (\frac{1}{2} v^2 + c_p |\Delta T| + g |\Delta h|) \times \Phi_{\text{entropy}}$.
- **Skill Progression:** Exercising sliders expands allowable bounds; pushing past stability limits causes thermal leakage or kinetic recoil.
- $\dot{m}$: Mass flow rate ($\text{kg/s}$).
- $v$: Ejection velocity ($\text{m/s}$).
- $c_p$: Specific heat capacity ($\text{J}/(\text{kg}\cdot\text{K})$).
- $\Delta T$: $|T_{\text{spell}} - T_{\text{ambient}}|$.
- $\Phi_{\text{entropy}}$: Efficiency penalty based on player's Skill Rank.

### 4. Skill Rank Progression & Destabilization Hazards
- Using spells exercises specific elemental and dimensional competencies (e.g. Cryomancy, Hydrology, Telekinesis, Pyromancy).
- Increasing skill rank expands allowable slider bounds (e.g., beginner capped at 350K temperature and 2m radius; master reaches 2500K and 16m).
- Pushing sliders beyond one's current skill stability margin introduces **Arcane Destabilization**:
  - Thermal leakage: Burns or freezes the caster's hands.
  - Cavitation backfire: Kinetic recoil knocks the caster backward.
  - Acoustic resonance: Generates loud Helmholtz infrasound that alerts cavern fauna or induces structural roof tremors.

---

## 🎮 PART IV: CONTROLS, HOTBAR SWAPPING & POE2-GRADE VISUAL HYPERGRAPH

### 1. Dual Hotbar Ergonomics: The `[Q]` Hotbar Layer Toggle
- **Standard State (Physical Hotbar):**
  - Slots 1–9 hold physical tools (pickaxe, shovel, hammer), weapons, building blocks, finite water buckets, and bandages.
  - Mouse wheel cycles physical items.
- **Press `[Q]` (Arcane Hotbar Toggle):**
  - Instantaneously shifts HUD hotbar to Arcane Spell Layer.
  - Slots 1–9 now hold active crafted Spell Tensors (e.g. [1] High-Pressure Water Jet, [2] Cryogenic Ice Spike, [3] Magma Siphon, [4] Acoustic Dampening Field).
  - Mouse wheel now cycles spells seamlessly.
  - Left-Click casts active spell; Right-Click sustains or channels secondary slider function.
  - Pressing `[Q]` again reverts to Physical Hotbar with zero latency.

### 2. The `[M]` Visual Spellcrafting Matrix (Path of Exile 2-Style Radial Constellation)
- Pressing `[M]` opens the full-screen interactive **Spellcrafting Matrix**:
  - **Visual Topology:** A central Elemental Core surrounded by concentric celestial rings representing Kinetic, Thermodynamic, Spatial, and Material Alteration nodes (inspired by Path of Exile 2's passive tree and Grim Dawn's Devotion constellations).
  - **Interactive Drag & Slider Handles:** Players connect constellation lines between nodes, dragging continuous sliders to sculpt the exact waveform.
  - **Real-Time 3D Particle Hologram:** An embedded SubViewport renders the live particle simulation using `UniversalArcaneParticleEmitter.cs`, showing temperature hue, velocity, and dispersion before saving.
  - **Dynamic Spell Naming Engine:** Procedurally synthesizes authentic DF-style spell names based on tensor properties (e.g., *"The Frigid Deluge of Granite Scouring"*, *"The Scalding Lance of Cavern Steam"*).
  - **Hotbar Slot Binding:** One-click assignment of the finalized spell tensor to any slot on the Arcane Hotbar.

---

## 🚀 PART V: 5-SEAT PANEL OF EXPERTS EVALUATION

1. **Physics & Kinetics Specialist:**
   - *Verdict:* APPROVED. Grounding buckets in 12L finite mass conservation while driving macroscopic fluid jets through thermodynamic energy equations ($\dot{m}(\frac{1}{2}v^2 + c_p\Delta T)$) completely eliminates the magical bucket contradiction and honors classical physics.
2. **Subterranean Geology & Fluid Dynamics Expert:**
   - *Verdict:* APPROVED. Spells interacting directly with `VoxelWorld` cell states (freezing water to ice, cooling magma to obsidian, scouring silt from stone) create authentic environmental chain reactions rather than ephemeral graphic effects.
3. **Gameplay & Ergonomics Auditor:**
   - *Verdict:* APPROVED. Mapping `[Q]` to hotbar layer swap solves keybinding clutter. Players retain standard 1–9 muscle memory without polluting movement keys, and `[M]` provides deep creative agency.
4. **Performance & Allocation Engineer:**
   - *Verdict:* APPROVED. All spell tensors (`SpellTensorDescriptor`) must be unmanaged `readonly struct` value types passed by `in` reference, ensuring 0-byte steady-state GC allocations during continuous 60Hz spellcasting.
5. **Architectural Sentinel & Principle Skinner:**
   - *Verdict:* APPROVED. Stripping hardcoded slot numbers and item strings from `MainWorld.cs` into unmanaged `SimItemCapabilityFlags` restores clean separation of concerns and guarantees compliance with Law I and Law V.

---

## 📅 PART VI: STEP-BY-STEP SPRINT EXECUTION ROADMAP

- [ ] **Sprint A (Core Contracts):** Implement unmanaged `SimItemCapabilityFlags` and generic item action dispatchers in `Chimera.Core`. Purge hardcoded slot 6/7/8 logic from `MainWorld.cs`.
- [ ] **Sprint B (Bucket Realism):** Implement finite 12L mass-conserving bucket mechanics and `RunicSpringBucket` atmospheric transducer in `Chimera.Core`.
- [ ] **Sprint C (Procedural Magic Engine):** Build `ProceduralSpellTensorEngine.cs` in `src/Staging/ProceduralMagicSliders/` with 7-slider continuous math, mana draw, and skill progression.
- [ ] **Sprint D (Hotbar [Q] Controller):** Implement `DualLayerHotbarController.cs` in Godot presentation, enabling seamless `[Q]` toggle between Physical and Arcane hotbars.
- [ ] **Sprint E (PoE2 Visual UI):** Build `SpellcraftingMatrixModal.cs` with interactive node constellation, real-time particle hologram preview, and hotbar binding.
- [ ] **Sprint F (Verification & Merge):** Run full test suite, verify 0-byte GC allocations, capture visual screenshots, and package hand-back into `HANDOFF_STATE.md`.
