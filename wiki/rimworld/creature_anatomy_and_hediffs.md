---
title: "RimWorld Creature Anatomy, Hediffs & 3D Voxel Rig Adaptation"
category: "sub-wiki"
status: "active"
last_updated: "2026-10-27"
owner_role: "rimworld-psychology"
depends_on:
  - "wiki/rimworld/README.md"
  - "wiki/presentation/godot_voxel_rendering.md"
---

# RimWorld Creature Anatomy, Hediffs & 3D Voxel Rig Adaptation

[Wiki Home](../README.md) > [RimWorld Sub-Wiki](README.md) > Creature Anatomy & 3D Voxel Rig

---

## 1. How Creatures in RimWorld Are Made: The 2D Sprite Stack

In vanilla RimWorld, creatures (pawns) are **not** 3D polygon meshes or voxels. They are 2D composite textured quads rendered within Unity's 2D/3D space using an orthographic camera.

### 1.1 The Multi-Layer Sprite Compositor (`PawnRenderer` & `PawnRenderNode`)
A pawn's visual appearance is assembled on the fly by compositing a sorted stack of 2D sprites along the camera depth plane ($Z$-ordering):

```mermaid
flowchart TD
    subgraph SpriteStack["Layer Compositing Order (Back to Front)"]
        L1["1. Body Sprite (Male/Female/Hulk/Thin/Fat)"]
        L2["2. Head Sprite (Average/Narrow/Wide) + Skin Color Tint"]
        L3["3. Apparel: OnSkin Layer (Pants, T-shirt)"]
        L4["4. Apparel: Middle Layer (Flak Vest, Button-down)"]
        L5["5. Apparel: Shell Layer (Parka, Duster, Cape)"]
        L6["6. Facial Hair / Tattoos / Scars"]
        L7["7. Hair Sprite + Hair Color Tint"]
        L8["8. Apparel: Overhead Layer (Helmet, Cowboy Hat)"]
        L9["9. Equipment / Held Weapons"]
        L10["10. Status Overlays (Missing ear, eye patch, bandages)"]
        L1 --> L2 --> L3 --> L4 --> L5 --> L6 --> L7 --> L8 --> L9 --> L10
    end
```

### 1.2 Animation & Facing
- **Zero Bone Rigging:** RimWorld pawns contain no skeletal rigs, bone hierarchies, or skin weights.
- **Procedural Wobble / Bobbing:** Walking is simulated through mathematical sine-wave translation and slight angular rotation ("wobble" and footstep bobbing) applied to the root quad.
- **Discrete Cardinal Facings:** Only 4 directional sprites are used: North (back), South (front), East (side), West (mirrored East).

---

## 2. Logical Anatomy: The BodyDef Tree & Hediff System

While visually a flat composite sprite, RimWorld's **simulation anatomy is remarkably deep, hierarchical, and data-driven**.

### 2.1 The `BodyDef` Hierarchical Tree
Every pawn species possesses an immutable tree of `BodyPartRecord` nodes:

```mermaid
graph TD
    Torso --> Neck
    Neck --> Head
    Head --> Skull
    Skull --> Brain
    Head --> LeftEye["Left Eye"]
    Head --> RightEye["Right Eye"]
    Head --> LeftEar["Left Ear"]
    Head --> RightEar["Right Ear"]
    Head --> Nose
    Head --> Jaw
    Jaw --> Tongue

    Torso --> Spine
    Torso --> Ribcage
    Torso --> Heart
    Torso --> LeftLung["Left Lung"]
    Torso --> RightLung["Right Lung"]
    Torso --> Liver
    Torso --> Stomach
    Torso --> LeftKidney["Left Kidney"]
    Torso --> RightKidney["Right Kidney"]

    Torso --> LeftClavicle["Left Clavicle"] --> LeftArm["Left Arm"] --> LeftHand["Left Hand"] --> LeftFingers["Left Fingers (5)"]
    Torso --> RightClavicle["Right Clavicle"] --> RightArm["Right Arm"] --> RightHand["Right Hand"] --> RightFingers["Right Fingers (5)"]

    Torso --> Pelvis
    Pelvis --> LeftLeg["Left Leg"] --> LeftFoot["Left Foot"] --> LeftToes["Left Toes (5)"]
    Pelvis --> RightLeg["Right Leg"] --> RightFoot["Right Foot"] --> RightToes["Right Toes (5)"]
```

### 2.2 Hediffs (Health Differentials)
Every injury, disease, or implant is a `Hediff` targeting either a specific `BodyPartRecord` or the whole pawn:
- **Mechanical Damage:** `Cut`, `Stab`, `BluntTrauma`, `Bite`, `Gunshot`, `Burn`, `Frostbite`.
- **Destruction / Amputation:** If a part's current HP drops to $0$, it suffers `MissingBodyPart`. All child parts in the hierarchy are instantly destroyed or severed! (e.g. Severing the Left Shoulder destroys the Arm, Hand, and all 5 Fingers).
- **Systemic Conditions:** `BloodLoss` (scales smoothly from minor to fatal shock), `Infection`, `Hypothermia`, `Heatstroke`, `ToxicBuildup`.
- **Prosthetics & Runic Grafts:** Peg legs, wooden feet, clockwork arms, dragon-eye jewels that replace the natural part and override its efficiency.

### 2.3 Continuous Pawn Capacities (`PawnCapacityDef`)
Body parts roll up into continuous, multiplicative physical capacities $[0.0, 1.0+]$:

$$\text{Capacity}_{\text{Moving}} = \left(\frac{\text{Eff}_{\text{LegL}} + \text{Eff}_{\text{LegR}}}{2}\right) \times \text{Eff}_{\text{Spine}} \times \text{Eff}_{\text{Consciousness}}$$

$$\text{Capacity}_{\text{Manipulation}} = \left(\frac{\text{Eff}_{\text{ArmL}} + \text{Eff}_{\text{ArmR}}}{2}\right) \times \text{Eff}_{\text{Sight}}^{0.5} \times \text{Eff}_{\text{Consciousness}}$$

$$\text{Capacity}_{\text{Consciousness}} = \text{Eff}_{\text{Brain}} \times \text{Eff}_{\text{Heart}} \times \text{Eff}_{\text{Breathing}} \times (1.0 - \text{BloodLoss}) \times (1.0 - \text{Pain} \times 0.4)$$

If **Consciousness hits 0%**, the creature dies instantly. If **Moving hits 0%**, the creature collapses into the `Downed` (incapacitated) state.

---

## 3. Adapting RimWorld Creatures into 3D Minecraft-Style Voxels

In Project Chimera's 3D voxel world, we do not need to settle for 2D flat billboards. We can achieve **complete 3D spatial fidelity while preserving 100% of RimWorld's deep simulation anatomy**.

### 3.1 The Hierarchical Voxel Bone Rig (Blockbench Paradigm)
Similar to Minecraft's Steve, Zombie, or Pig model, a Chimera pawn is structured as a **hierarchical compound AABB voxel rig**:

```
                       [Head: 8x8x8 Voxels] (0.5 x 0.5 x 0.5m)
                                |
                   [Torso: 8x12x4 Voxels] (0.5 x 0.75 x 0.25m)
                    /          |           \
[L. Arm: 4x12x4] --/           |            \-- [R. Arm: 4x12x4]
                         [Pelvis: Root]
                         /            \
             [L. Leg: 4x12x4]      [R. Leg: 4x12x4]
```

Each major `BodyPartRecord` corresponds to a **3D Sub-AABB** in the pawn's local coordinate space:

| Voxel Bone | Sub-AABB Dimensions (m) | Micro-Voxel Grid | Encapsulated Organs / Parts |
|---|---|---|---|
| **Head** | $0.50 \times 0.50 \times 0.50$ | $8 \times 8 \times 8$ | Skull, Brain, Eyes, Ears, Nose, Jaw, Tongue |
| **Torso** | $0.50 \times 0.75 \times 0.25$ | $8 \times 12 \times 4$ | Spine, Ribs, Heart, Lungs, Liver, Stomach, Kidneys |
| **Left Arm** | $0.25 \times 0.75 \times 0.25$ | $4 \times 12 \times 4$ | Clavicle, Arm, Hand, Fingers |
| **Right Arm** | $0.25 \times 0.75 \times 0.25$ | $4 \times 12 \times 4$ | Clavicle, Arm, Hand, Fingers |
| **Left Leg** | $0.25 \times 0.75 \times 0.25$ | $4 \times 12 \times 4$ | Pelvis link, Leg, Foot, Toes |
| **Right Leg** | $0.25 \times 0.75 \times 0.25$ | $4 \times 12 \times 4$ | Pelvis link, Leg, Foot, Toes |

### 3.2 Surgical 3D Raycast Hit-Testing (Combat & Trauma)
In conventional voxel games, an entity has a single bounding box. In Chimera:
1. **Primary Navigation/Physics:** Swept AABB ($0.6 \times 1.8 \times 0.6\text{ m}$) handles terrain collisions and 60Hz kinematics.
2. **Combat Projectile Intersection:** When a bullet, arrow, or animal claw intersects the primary AABB, the raycast is evaluated against each **Sub-AABB** in order of hit distance:
   - Ray hits **Head Sub-AABB** $\rightarrow$ Rolls hit depth against Skull and Brain!
   - Ray hits **Torso Sub-AABB** $\rightarrow$ Rolls hit depth against Ribs, Lungs, and Heart!
   - Ray hits **Right Arm Sub-AABB** $\rightarrow$ Damages arm; if severed, the arm bone disappears!

### 3.3 Procedural Voxel Amputation & Apparel Shells
- **Missing Parts:** When `PawnHealthSet` records `MissingBodyPart` on a limb, the render projector simply zeroes the scale or disables the quad mesh for that Sub-AABB. A pawn missing a leg visually walks on one leg or a wooden peg!
- **Apparel Layers:** Modeled as an extruded secondary voxel box ($+1$ micro-voxel offset, exactly like Minecraft armor/hat layers). A flak vest wraps around the Torso; a helmet covers the Head. Damaged apparel renders with cracked or missing voxels.

---

## 4. Roadmap to Polished 3D Interface Presentation

As development advances from headless Core simulation to high-end presentation (`Chimera.Presentation.Godot`):

```mermaid
flowchart LR
    PhaseA["1. Current Baseline\n(Blockbench Compound AABBs & Bounding Boxes)"]
    PhaseB["2. Micro-Greedy Meshing\n(Procedural Voxel Mesh per Bone with Color Palettes)"]
    PhaseC["3. Skeletal IK & Locomotion\n(Walking Swing, Terrain Step Foot Planting)"]
    PhaseD["4. Expressive Facial Voxel Emotes\n(Dynamic Eye/Mouth Voxels Driven by Mood Sliders)"]
    PhaseA --> PhaseB --> PhaseC --> PhaseD
```

1. **Micro-Greedy Meshing:** Each bone is meshed using Chimera's greedy quad generator, utilizing palettes for skin tones, hair colors, and armor materials.
2. **Inverse Kinematics (IK):** Legs plant accurately on 1-block voxel stairs and uneven terrain. Arms dynamically aim held weapons toward target 3D coordinates.
3. **Continuous Mood Expressions:** Facial texture uniforms or micro-voxel eye quads adjust smoothly based on `CurrentMood`:
   - High Mood ($> 0.80$): Content smile, relaxed stance.
   - Low Mood ($< 0.35$): Furrowed brow, slouching posture.
   - Berserk Mental Break: Red emissive eye glow with erratic attack animations.
   - Sleeping / Downed: Posture rotation matrix tilts the entity flat on bed or ground voxels.
