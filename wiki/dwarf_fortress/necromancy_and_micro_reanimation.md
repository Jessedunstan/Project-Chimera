# Subterranean Necromancy, Micro-Anatomical Reanimation & Thrall Biomechanics
**Project Chimera — Dwarf Fortress Macro-Simulation Sub-Wiki**  
**Subsystem:** `DfNecromancyEngine`  
**System Owner:** `df-simulation` (Dwarf Fortress Macro-Simulation Specialist)  
**Maintained For:** `src/Staging/DwarfFortress/Necromancy/`, `Chimera.Core.Macro` & PRINCIPLE SKINNER

---

## 1. Executive Purpose & Sub-System Interconnectivity

In Dwarf Fortress, necromancy is not a generic fantasy spell that summons full-body skeletons. Rather, it is a **micro-anatomical reanimation engine**:
1. Any severed biological tissue containing structural matrix components (bone, chitin, muscle, or skin) can be reanimated into an autonomous animated body part (e.g. severed hands, walking torsos, hair clouds, skin husks).
2. Undead creatures gain total immunity to pain, exhaustion, suffocating gas, blood loss, and morale/fear breaks.
3. They are vulnerable only to absolute structural destruction (pulverization by blunt impact, decapitation, or severing into chunks smaller than minimum reanimation volume).
4. Evil biomes emit ambient reanimation hazard fields (necromantic fog/sludge) that autonomously resurrect corpses and severed butchery waste.

In Project Chimera, this directly interfaces with our **Procedural Contact IK**, **Dynamic Dismemberment Unparenting (`SeveredVoxelLimbNode`)**, and **Continuous Material Yield Tensors**:

```mermaid
flowchart TD
    subgraph Combat ["Physical Dismemberment Engine"]
        Strike["High-Shear Edged Strike\n(UniversalKineticStrikerEngine)"] --> Sever["Severed Limb Unparented\n(DfBodyPartAnatomy.Layer3 Cut)"]
        Sever --> LimbPool["Fallen Anatomical Part Pool\n(Zero-Alloc Native Span)"]
    end

    subgraph Necromancy ["Necromantic Reanimation Vector"]
        LimbPool --> Gate{"Contains Structural Matrix?\n(Bone, Chitin, or Cartilage)"}
        Gate -- No --> Rot["Biological Rot / Mud Silt"]
        Gate -- Yes --> Pulse["Necromantic Pulse / Evil Weather\n(Ambient Radius or Spell Vector)"]
        Pulse --> Thrall["DfReanimatedThrall Generated\n(Zero Steady-State Allocations)"]
    end

    subgraph Biomechanics ["Undead Physiological Continuum"]
        Thrall --> Pain["Pain Threshold -> Infinity\n(Ignores Shock/Stun)"]
        Thrall --> Bleed["Bleeding Velocity -> 0.0\n(Vascular Flow Inactive)"]
        Thrall --> Will["Hostile Aggression Vector\n(Locks Target to Nearest Living Pawn)"]
        Thrall --> Destruction["Destruction Requirement:\nBlunt Pulverization (tau >= CompressiveFracture)"]
    end
```

---

## 2. The "Adopt, Adapt, or Reject" Gate

| DF Mechanic | Verdict | Chimera Engineering Implementation |
|---|---|---|
| **Micro-Anatomical Reanimation** (Severed hands crawling, heads biting) | **ADOPT** | Mapped directly from `DfBodyPartAnatomy` and severed limb tokens. A severed hand retains finger pinching shear stress; a severed head retains mandibular bite torque. |
| **Undead Immunity Matrix** (No pain, no bleeding, no breath, no fear) | **ADOPT** | Mapped into continuous unmanaged flags: `Pain = 0`, `BleedRate = 0`, `Stamina = Infinity`, `Morale = Immune`. |
| **Evil Weather Reanimating Clouds** | **ADOPT** | Coupled to `DfAtmosphericWeatherEngine` evil weather types (`ThrillingSludge`, `FoulFog`) that resurrect fallen parts upon contact. |
| **Slab & Book Historical Transmission** | **ADAPT** | Bound to `DfHistoricalLedger` as artifact records containing secrets of life and death, grantable to pawns with high scholarly curiosity. |
| **ASCII Text Spam & Inventory Multiplying Bugs** | **REJECT** | Eliminated. Replaced by pure contiguous unmanaged arrays of `DfReanimatedThrall` with strict memory capacity. |

---

## 3. Structural Matrix Reanimation Criteria

An anatomical body part or corpse is reanimatable if and only if:

$$\text{CanReanimate} = (\text{HasBone} \lor \text{HasChitin} \lor \text{HasCartilage}) \land (\text{StructuralDamage} < \text{PulverizationThreshold}) \land (\text{VolumeM3} \ge V_{\min})$$

Where:
- $V_{\min} = 0.0005\text{ m}^3$ ($500\text{ cm}^3$, the size of a human hand or rat).
- Parts reduced to pulverized mush ($\tau \ge \text{CompressiveFracture}$) cannot reanimate.

---

## 4. Continuous Slider Identifiers (Block 541–545)

| Slider ID | Constant Name | Description | Range |
|---|---|---|---|
| **541** | `NecromanticAuraRadiusSliderId` | Radius of ambient necromantic reanimation pulse ($m$) | $2.0\text{m} \dots 50.0\text{m}$ |
| **542** | `ReanimationSpeedMultiplierSliderId` | Velocity multiplier for reanimated undead appendages | $0.2\times \dots 3.0\times$ |
| **543** | `UndeadStructuralDurabilitySliderId` | Bonus fracture toughness modifier for reanimated bone | $0.5\times \dots 5.0\times$ |
| **544** | `SeveredPartBiteTorqueModifierSliderId` | Mandibular bite/pinch torque retained by severed parts | $0.2\times \dots 2.5\times$ |
| **545** | `EvilBiomeReanimationChanceSliderId` | Probability per minute of corpse resurrecting in evil biome | $0.0 \dots 1.0$ |
