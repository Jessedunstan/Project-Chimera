# Scenario 09 — Humanoid Anatomical Suite (Micro-Voxel Body Parts & Pocket Rigging)
**Design Lab Proving Ground Dossier**
*Owner: `Mini Design Lab: LAB: Humanoid Anatomical Suite` | Status: Complete & Proven | Solution: `Chimera.Staging.AssetStudio.csproj`*

---

## 1. Executive Summary
This scenario establishes the complete anatomical, rigging, and kinetic container architecture for humanoid pawns in Project Chimera. Built strictly under **Law I (Model-View Separation)**, **Law V (Zero Hardcoding)**, **Law VIII (Universal Avatar Kinematics & Standard Controls)**, and **Law X (Voxel Primacy & Pixel Theory)**, humanoid avatars are sculpted from discrete micro-voxels and deformed procedurally via continuous biological `SliderId` tensors.

---

## 2. Architectural Pillars & Core Invariants

### 2.1 Side-by-Side Phenotype Morphs
Rather than authoring separate static meshes for different races, all humanoids derive from a single canonical micro-voxel base deformed continuously along biological morph tensors:
- **Human (Baseline):** Round helical cartilage ears (`Elongation = 0.0`, `Flare = 0.2`), straight nasal bridge, balanced $0.5$ mandibular angle, Melanin Tier 1 alabaster palette.
- **High Elf (Gracile):** Lancet pointed ears swept upward and posterior (`Elongation = 1.0`, `Flare = 0.35`), slender $0.3$ mandibular jaw, elevated cheekbones, porcelain palette.
- **Dwarf (Mandibular):** Massive expanded jaw (`JawWidth = 0.95`), broad pugnacious nose (`NostrilWidth = 0.85`), dense muscular frame, Melanin Tier 3 bronze ochre palette.
- **Goblin (Slinking):** Extreme bat-winged horizontal ear flare (`Flare = 0.95`), hooked predatory beak nose (`NoseTipHook = 0.8`), prognathic jaw, viridian umber palette.

### 2.2 Articulated Extremities (5 Digits & Two-Bone Contact IK)
- Hands feature a solid palm with **5 individually articulated digits** (Thumb, Index, Middle, Ring, Little).
- Each finger models 3 independent flexion joints:
  - Metacarpophalangeal (MCP) base knuckle: $0.0$ to $1.57\text{ rad}$ ($90^\circ$).
  - Proximal interphalangeal (PIP) middle hinge: $0.0$ to $1.74\text{ rad}$ ($100^\circ$).
  - Distal interphalangeal (DIP) fingertip hinge: $0.0$ to $1.20\text{ rad}$ ($70^\circ$).
- **Two-Bone Analytical IK:** Pure unmanaged law-of-cosines solver (`TwoBoneAnalyticalIk`) calculating exact shoulder-elbow-wrist flexion with zero steady-state heap allocations.

### 2.3 Wearable Containers & Openable Flaps
- Four physical container volumes pinned to skeletal bones:
  - `TrouserPocketLeft` & `TrouserPocketRight` ($1,200\text{ cm}^3$ on lateral thighs)
  - `BeltPouch` ($2,500\text{ cm}^3$ on pelvis/iliac crest)
  - `ScabbardSheath` ($4,000\text{ cm}^3$ canted lateral scabbard)
- Animated kinematic flaps smoothly open ($0.0 \rightarrow 1.0$) when items are inserted or retrieved.

### 2.4 Surgical Strikes & Amputation Gibs
- Dwarf Fortress combat tracking: kinetic strikes or precision scalpel cuts can detach individual teeth or amputate ears.
- Severed gibs (`SeveredGibEntity`) possess physical mass ($g$), volume ($cm^3$), ballistic flight physics, and arterial hemorrhage pools that gradually coagulate.

---

## 3. Law VIII Standard Controls & Hotbar

- Locomotion: `WASD` move, `SPACE` jump, `Shift` sprint.
- Camera Toggle: `[V]` / `[F5]` toggles between First-Person Hero and Commander Orbit modes.
- Authoritative Hotbar:
  - **Slot 1 (`[1]`):** `Scalpel / Dagger` — Left-Click performs precision surgical ear severing, spawning a physical ballistic gib.
  - **Slot 2 (`[2]`):** `Mirror / Anatomy Inspector` — Toggles close-up camera focusing directly on facial features; `[Tab]` cycles between pedestals.
  - **Slot 3 (`[3]`):** `Severed Ear` — Held in hand; Right-Click on trouser pocket triggers Two-Bone IK reach and deposits the gib into the pocket, opening the flap!

---

## 4. Visual Evidence & GPU Proof Screenshots

The scenario was executed on real hardware (`NVIDIA GeForce RTX 3060 Ti` via Godot 4.7.2 Mono Vulkan Forward+), capturing 4 distinct proof angles:

1. **`screenshot_01_side_by_side_phenotypes.png`:**
   - Wide courtyard overview showing the 4 pedestals: Human, High Elf, Dwarf, and Goblin. Demonstrates side-by-side morphological differences in height, ear shape, jaw width, and skin tones.
2. **`screenshot_02_facial_sensory_morphs.png`:**
   - Close-up inspector camera capture comparing the lancet pointed ears of the High Elf against the robust jaw of the Dwarf and the bat-winged flare of the Goblin.
3. **`screenshot_03_hand_digits_and_trouser_pockets.png`:**
   - Detailed view of the 5 articulated fingers, fingernail bounds, and lateral trouser pocket flaps.
4. **`screenshot_04_first_person_scalpel_and_gibs.png`:**
   - Hero first-person perspective holding the scalpel, demonstrating in-world interaction and loose severed gibs.

---

## 5. Automated Verification & DoD Compliance

```powershell
dotnet test src/Staging/AssetStudio/Chimera.Staging.AssetStudio.csproj
```
- **Tests:** 14 / 14 passed (0 failed, 0 skipped).
- **Full Solution Tests:** 640 / 640 passed across 11 assemblies.
- **Heap Allocations:** 0 bytes steady-state delta across 1,000 tick evaluations (`GC.GetAllocatedBytesForCurrentThread() == 0`).
- **1-Click Batch Launcher:** `Launch_DesignLab_Scenario_09_Anatomy.bat` boots directly into `HumanoidAnatomyProvingGround.tscn`.
