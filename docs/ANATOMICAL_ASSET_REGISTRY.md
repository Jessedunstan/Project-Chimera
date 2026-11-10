# Project Chimera — Master Anatomical Asset & Rigging Registry
**Authoritative Architectural Specification for Micro-Voxel Anatomy, Dynamic Rigging & Neural Visual Synthesis**
*Status: Living Specification | Owner: `4 - ASSET STUDIO & 3D DESIGN` | Baseline: Godot 4.7.2 Mono + Pure C# Core (.NET 8)*

---

## 1. Executive Summary & Foundational Invariants

Project Chimera models living creatures with physical realism spanning code, simulation, and presentation. Anatomical entities are neither static mesh skins nor floating skeletal bones:
1. **Model-View Separation (Law I):** Every anatomical part, organ, finger, severed gib, and wearable container has an authoritative unmanaged state in `Chimera.Core` (`DfBodyPartAnatomy`, `BodyPartInfo`, `SeveredVoxelGibEntity`). Presentation reads simulation state via double-buffered snapshots. Sockets are rigid physical transforms pinned to authoritative skeleton nodes.
2. **Discrete Micro-Voxel Sculpting & Pixel Theory (Law X):** All anatomical geometries are built on a discrete micro-voxel grid ($1\text{ mv} = 5.0\text{ mm}$ humanoid scale). Visual textures adhere strictly to hue-shifted color ramps (warm $+H$ highlights, cool $-H$ ambient shadows) with guaranteed $\ge 3:1$ edge-to-plane luminance contrast. Zero primitive placeholder boxes.
3. **Continuous Slider-Driven Biological Morphing (Law V):** Parts are never hardcoded to monolithic species archetypes. All features (ears, noses, fingers, jaws, limb girth) are modeled as canonical base micro-voxel rigs deformed continuously by `SliderId` morph tensors (e.g. `EarLength`, `EarFlare`, `Melanin`, `Adiposity`, `MuscleBulk`).
4. **Gaussian Anchor Schema (SplattingAvatar / Scaffold Compatibility):** Every external micro-voxel surface face is an explicit planar quad. Gaussian anchor points are parametrically registered to quads using normalized $(u, v)$ surface coordinates, signed normal offsets $d_n$, local scale ellipsoids $(s_x, s_y, s_z)$, rotation quaternions $q$, and spherical harmonics color coefficients. As micro-voxel quads deform under slider morphs and skeletal kinematics, Gaussian splats deform deterministically at 300+ FPS with zero neural hallucination or topological tearing.
5. **Causal Mass Conservation & Severed Gib Mechanics (Law IX, X):** Baseline mass is derived from micro-voxel count $\times$ material density ($m = \sum V_i \rho_i$). Kinetic weapon strikes exceeding shear fracture thresholds decouple anatomical subtrees into unmanaged physical gibs with authentic voxel fracture cross-sections, arterial bleed rates, and ballistic trajectories.

---

## 2. Anatomical Hierarchy & Body Def Matrix

The canonical humanoid anatomy combines Dwarf Fortress concentric tissue stacks (`Skin`, `Fat`, `Muscle`, `Bone/Cartilage`) with RimWorld hierarchical part indices and Chimera discrete micro-voxel rigging.

### 2.1 Complete Simulated Part Matrix

| Part ID | Part Name | Parent Part | DF Tissue Layers | Micro-Voxel Bounds ($X \times Y \times Z$ mv) | Base Mass ($g$) | Vital / Function | Wearable Sockets / Gib Type |
|---|---|---|---|---|---|---|---|
| **0** | `Torso` | *Root* (-1) | Skin, Fat, Muscle, Spine/Ribs | $64 \times 80 \times 32$ | 28,000 | Core Hub | Chest Armor, Tunic, Backpack Harness |
| **1** | `Spine` | `Torso` (0) | Muscle, Cartilage, Bone, Nerve | $12 \times 72 \times 12$ | 1,850 | Locomotion Hub | Gib: Spinal Column Segment |
| **2** | `Ribcage` | `Torso` (0) | Cartilage, Bone | $56 \times 48 \times 28$ | 3,200 | Organ Shield | Gib: Shattered Rib Splinters |
| **3** | `Neck` | `Torso` (0) | Skin, Fat, Muscle, Cervical Bone | $24 \times 18 \times 24$ | 1,600 | Vital Arterial | Gorget, Scarf, Decapitation Gib |
| **4** | `Head` | `Neck` (3) | Skin, Fat, Muscle, Cranium | $36 \times 44 \times 40$ | 4,200 | Vital Sensory | Helmet, Mask, Eyewear |
| **5** | `Skull` | `Head` (4) | Compact Bone, Spongy Bone | $32 \times 38 \times 36$ | 1,100 | Brain Shield | Gib: Cranial Fragment |
| **6** | `Brain` | `Skull` (5) | Gray Matter, White Matter | $24 \times 24 \times 28$ | 1,400 | Vital Cognition | Gib: Brain Matter Mash |
| **7** | `LeftEye` | `Head` (4) | Cornea, Sclera, Vitreous | $6 \times 6 \times 6$ | 14 | Sight Sensory | Gib: Enucleated Globe |
| **8** | `RightEye` | `Head` (4) | Cornea, Sclera, Vitreous | $6 \times 6 \times 6$ | 14 | Sight Sensory | Gib: Enucleated Globe |
| **9** | `LeftEyelid` | `Head` (4) | Skin, Muscle, Cilia | $8 \times 3 \times 2$ | 4 | Eye Protection | Dynamic Blink Rig |
| **10** | `RightEyelid` | `Head` (4) | Skin, Muscle, Cilia | $8 \times 3 \times 2$ | 4 | Eye Protection | Dynamic Blink Rig |
| **11** | `LeftEar` | `Head` (4) | Skin, Cartilage | $6 \times 16 \times 6$ | 28 | Auditory Sensory | Earring Socket, Severed Ear Gib |
| **12** | `RightEar` | `Head` (4) | Skin, Cartilage | $6 \times 16 \times 6$ | 28 | Auditory Sensory | Earring Socket, Severed Ear Gib |
| **13** | `Nose` | `Head` (4) | Skin, Cartilage, Bone Bridge | $8 \times 14 \times 10$ | 32 | Olfactory Sensory | Severed Nose Gib |
| **14** | `Jaw` | `Head` (4) | Skin, Muscle, Mandible Bone | $30 \times 16 \times 26$ | 650 | Mastication / Speech | Beard Anchor, Dislocated Jaw Gib |
| **15** | `Tongue` | `Jaw` (14) | Mucosa, Muscle | $6 \times 4 \times 14$ | 65 | Speech / Taste | Gib: Severed Tongue |
| **16** | `UpperTeeth` | `Head` (4) | Enamel, Dentin, Pulp | $24 \times 4 \times 18$ | 35 | Mastication Striker | Gib: Extracted Tooth Micro-Voxel |
| **17** | `LowerTeeth` | `Jaw` (14) | Enamel, Dentin, Pulp | $22 \times 4 \times 16$ | 32 | Mastication Striker | Gib: Extracted Tooth Micro-Voxel |
| **18** | `Heart` | `Torso` (0) | Pericardium, Myocardium, Valve | $16 \times 18 \times 16$ | 310 | Vital Hemodynamic | Gib: Severed Heart Core |
| **19** | `LeftLung` | `Torso` (0) | Pleura, Alveolar Parenchyma | $18 \times 32 \times 16$ | 480 | Vital Respiration | Pneumothorax Gib |
| **20** | `RightLung` | `Torso` (0) | Pleura, Alveolar Parenchyma | $20 \times 32 \times 18$ | 540 | Vital Respiration | Pneumothorax Gib |
| **21** | `Liver` | `Torso` (0) | Capsule, Hepatic Tissue | $22 \times 18 \times 18$ | 1,450 | Vital Metabolic | Gib: Hepatic Lobe Fragment |
| **22** | `Stomach` | `Torso` (0) | Mucosa, Muscle, Serosa | $18 \times 20 \times 14$ | 240 | Digestive | Acid Leak / Ruptured Organ Gib |
| **23** | `Guts` | `Torso` (0) | Mesentery, Intestinal Loops | $28 \times 26 \times 20$ | 1,800 | Digestive / Septic | Eviscerated Intestine Coils |
| **24** | `LeftClavicle` | `Torso` (0) | Muscle, Clavicular Bone | $20 \times 8 \times 10$ | 420 | Shoulder Articulation | Pauldron / Shoulder Armor Socket |
| **25** | `LeftUpperArm` | `LeftClavicle` (24) | Skin, Fat, Muscle, Humerus | $18 \times 44 \times 18$ | 2,100 | Arm Locomotion | Armband / Bicep Sleeve |
| **26** | `LeftForearm` | `LeftUpperArm` (25) | Skin, Fat, Muscle, Radius/Ulna | $14 \times 40 \times 14$ | 1,550 | Arm Articulation | Bracer / Vambrace Socket |
| **27** | `LeftHand` | `LeftForearm` (26) | Skin, Tendon, Metacarpal Bone | $16 \times 18 \times 8$ | 420 | Grasper Hub | Glove Socket, Severed Hand Gib |
| **28** | `LeftThumb` | `LeftHand` (27) | Skin, Tendon, 2 Phalanges | $4 \times 8 \times 4$ | 24 | Grasp Manipulation | Severed Phalanx Gib |
| **29** | `LeftIndex` | `LeftHand` (27) | Skin, Tendon, 3 Phalanges | $3 \times 12 \times 3$ | 18 | Precision Grasper | Severed Phalanx Gib |
| **30** | `LeftMiddle` | `LeftHand` (27) | Skin, Tendon, 3 Phalanges | $3 \times 14 \times 3$ | 22 | Primary Lever Grasper | Severed Phalanx Gib |
| **31** | `LeftRing` | `LeftHand` (27) | Skin, Tendon, 3 Phalanges | $3 \times 12 \times 3$ | 17 | Grip Stabilizer | Ring Socket, Severed Phalanx Gib |
| **32** | `LeftLittle` | `LeftHand` (27) | Skin, Tendon, 3 Phalanges | $3 \times 10 \times 3$ | 12 | Edge Grip | Severed Phalanx Gib |
| **33** | `RightClavicle`| `Torso` (0) | Muscle, Clavicular Bone | $20 \times 8 \times 10$ | 420 | Shoulder Articulation | Pauldron / Shoulder Armor Socket |
| **34** | `RightUpperArm`| `RightClavicle` (33)| Skin, Fat, Muscle, Humerus | $18 \times 44 \times 18$ | 2,100 | Arm Locomotion | Armband / Bicep Sleeve |
| **35** | `RightForearm` | `RightUpperArm` (34)| Skin, Fat, Muscle, Radius/Ulna | $14 \times 40 \times 14$ | 1,550 | Arm Articulation | Bracer / Vambrace Socket |
| **36** | `RightHand` | `RightForearm` (35)| Skin, Tendon, Metacarpal Bone | $16 \times 18 \times 8$ | 420 | Grasper Hub | Glove Socket, Primary Tool Socket |
| **37** | `RightThumb` | `RightHand` (36) | Skin, Tendon, 2 Phalanges | $4 \times 8 \times 4$ | 24 | Grasp Manipulation | Severed Phalanx Gib |
| **38** | `RightIndex` | `RightHand` (36) | Skin, Tendon, 3 Phalanges | $3 \times 12 \times 3$ | 18 | Precision Grasper | Severed Phalanx Gib |
| **39** | `RightMiddle` | `RightHand` (36) | Skin, Tendon, 3 Phalanges | $3 \times 14 \times 3$ | 22 | Primary Lever Grasper | Severed Phalanx Gib |
| **40** | `RightRing` | `RightHand` (36) | Skin, Tendon, 3 Phalanges | $3 \times 12 \times 3$ | 17 | Grip Stabilizer | Ring Socket, Severed Phalanx Gib |
| **41** | `RightLittle` | `RightHand` (36) | Skin, Tendon, 3 Phalanges | $3 \times 10 \times 3$ | 12 | Edge Grip | Severed Phalanx Gib |
| **42** | `Pelvis` | `Torso` (0) | Muscle, Ilia/Ischium Bone | $48 \times 24 \times 30$ | 4,200 | Weight Bearing Hub | Trouser Waist, Belt Rig Socket |
| **43** | `LeftUpperLeg` | `Pelvis` (42) | Skin, Fat, Muscle, Femur Bone | $22 \times 60 \times 22$ | 7,400 | Bipedal Locomotion | Cuisses / Trouser Thigh Socket |
| **44** | `LeftLowerLeg` | `LeftUpperLeg` (43)| Skin, Muscle, Tibia/Fibula | $18 \times 56 \times 18$ | 3,800 | Bipedal Locomotion | Greave / Boot Upper Socket |
| **45** | `LeftFoot` | `LeftLowerLeg` (44)| Skin, Tendon, Tarsal/Metatarsal| $16 \times 10 \times 34$ | 1,150 | Base Support / Tread | Boot Socket, Severed Foot Gib |
| **46** | `LeftToes` (1-5)| `LeftFoot` (45) | Skin, Cartilage, Phalanges | $14 \times 4 \times 10$ | 85 | Balance / Push-off | Severed Toe Cluster Gib |
| **47** | `RightUpperLeg`| `Pelvis` (42) | Skin, Fat, Muscle, Femur Bone | $22 \times 60 \times 22$ | 7,400 | Bipedal Locomotion | Cuisses / Trouser Thigh Socket |
| **48** | `RightLowerLeg`| `RightUpperLeg` (47)| Skin, Muscle, Tibia/Fibula | $18 \times 56 \times 18$ | 3,800 | Bipedal Locomotion | Greave / Boot Upper Socket |
| **49** | `RightFoot` | `RightLowerLeg` (48)| Skin, Tendon, Tarsal/Metatarsal| $16 \times 10 \times 34$ | 1,150 | Base Support / Tread | Boot Socket, Severed Foot Gib |
| **50** | `RightToes` (1-5)| `RightFoot` (49) | Skin, Cartilage, Phalanges | $14 \times 4 \times 10$ | 85 | Balance / Push-off | Severed Toe Cluster Gib |

---

## 3. Wearable Item Containers & Rigid Transform Sockets

In accordance with Law I and Law IX, wearable containers and weapon sheaths are **embodied spatial volumes** possessing explicit volume capacities ($cm^3$), mass, and local bounding boxes pinned to skeleton bone sockets.

### 3.1 Container Socket Registry

| Socket ID | Parent Body Part | Local Translation $(X,Y,Z)$ m | Orientation Euler $(P,Y,R)$ deg | Volume Capacity ($cm^3$) | Item Slot Class | Physical Presentation |
|---|---|---|---|---|---|---|
| `Socket_TrouserPocket_L` | `LeftUpperLeg` (43) | $(-0.12, 0.20, 0.04)$ | $(0, 0, -5)$ | 1,200 | Small Items / Seeds / Coins | Integrated pocket pouch with flap deformation |
| `Socket_TrouserPocket_R` | `RightUpperLeg` (47)| $(0.12, 0.20, 0.04)$ | $(0, 0, 5)$ | 1,200 | Small Items / Flint / Key | Integrated pocket pouch with flap deformation |
| `Socket_BeltPouch` | `Pelvis` (42) | $(0.16, 0.04, 0.12)$ | $(0, 30, 0)$ | 2,500 | Medium Gear / Potions | Rigid molded leather pouch with bronze buckle |
| `Socket_ScabbardSheath` | `Pelvis` (42) | $(-0.18, -0.05, 0.02)$| $(15, 0, -25)$ | 4,000 | Bladed Weapons / Swords | Canted wood/leather scabbard with retention strap |
| `Socket_Backpack` | `Torso` (0) | $(0.00, 0.10, -0.16)$ | $(0, 0, 0)$ | 32,000 | Bulk Inventory / Rations / Ores | Rigid framed rucksack with bedroll tie-downs |
| `Socket_ToolRightHand` | `RightHand` (36) | $(0.02, -0.06, 0.04)$ | $(35, -45, 15)$ | N/A | Active Striker / Pickaxe / Hoe | Ergonomic canted grip with kinetic alignment |
| `Socket_ToolLeftHand` | `LeftHand` (27) | $(-0.02, -0.06, 0.04)$| $(35, 45, -15)$ | N/A | Shield / Torch / Secondary | Ergonomic canted grip with kinetic alignment |

---

## 4. Continuous Biological Slider Morph Tensors

To satisfy Law V (Zero Hardcoding) and Law X, anatomical assets are sculpted as canonical base micro-voxel volumes deformed by continuous float parameters in $[0.0, 1.0]$. The deformation is computed in pure C# or via vertex shader displacement tensors.

### 4.1 Anatomical Morph Parameters

```csharp
public enum AnatomicalSliderId : ushort
{
    // Craniofacial
    EarLength = 1001,        // 0.0 = Round human, 0.5 = Dwarf lobe, 1.0 = High Elf tip (upward elongation)
    EarFlare = 1002,         // Lateral divergence angle (0.0 = flush to skull, 1.0 = prominent flare)
    EarPointedness = 1003,   // 0.0 = Curved helix, 1.0 = Sharp lancet point
    NoseBridgeHeight = 1004, // Dorsal nasal bone projection
    NoseTipWidth = 1005,     // Alar cartilage flare and bulbousness
    NoseAquilineHook = 1006, // Downward curve of the nasal septum
    JawWidth = 1007,         // Mandibular angle expansion (broad dwarf jaw vs gracile elf)
    JawPrognathism = 1008,   // Anterior/posterior chin projection
    EyeEpicanthicFold = 1009,// Superior palpebral skin fold coverage
    EyeAlmondTilt = 1010,    // Lateral canthus vertical elevation

    // Somatotype & Bulk
    MuscleBulk = 1020,       // Radial expansion of muscle tissue layers (biceps, quads, pectoral)
    Adiposity = 1021,        // Gravitational sag and expansion of subcutaneous fat tissue
    Melanin = 1022,          // Skin base pigmentation and UV darkening factor
    HeightScale = 1023,      // Global vertical limb bone elongation ratio
    LimbGirth = 1024,        // Radial bone/muscle thickness multiplier
    SexualDimorphism = 1025  // Pelvic breadth, shoulder breadth, and thoracic contour balance
}
```

### 4.2 Deformation Math: Continuous Morph Tensor

For each vertex $v_i = (x, y, z)$ on a micro-voxel quad belonging to body part $P$:
$$v_i' = v_i + \sum_{k} \left( S_k - S_{k, \text{default}} \right) \cdot \mathbf{D}_{k}(v_i)$$
Where:
- $S_k \in [0, 1]$ is the active continuous slider value.
- $\mathbf{D}_k(v_i) \in \mathbb{R}^3$ is the precomputed displacement vector stored in the deformation tensor buffer.
- Volume is conserved across concentric layers: an increase in `Adiposity` expands layer 1 (`Fat`) outwards while bone core transforms remain rigid.

---

## 5. Gaussian Anchor Schema (Real-Time Neural Visual Synthesis)

To bridge discrete micro-voxel topology with next-generation photorealistic rendering, Project Chimera establishes the **Gaussian Anchor Schema** (inspired by *SplattingAvatar* and *ScaffoldAvatar*).

```
         +-----------------------------------------------+
         |             Micro-Voxel Quad Face             |
         |  v0 +-----------------------------------+ v1  |
         |     |        (u, v) Quad Surface        |     |
         |     |                 * Anchor Point    |     |
         |     |                /|                 |     |
         |     |      d_n * N  / | Normal Offset   |     |
         |     |              v  |                 |     |
         |     |           (o) Gaussian Ellipsoid  |     |
         |     |               (Scale s, Rot q,    |     |
         |     |                SH Color, Opacity) |     |
         |  v3 +-----------------------------------+ v2  |
         +-----------------------------------------------+
```

### 5.1 Unmanaged Gaussian Anchor Struct (`GaussianAnchorRecord`)

```csharp
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct GaussianAnchorRecord
{
    public ushort QuadIndex;       // Index of parent micro-voxel quad
    public byte PartId;           // Anatomical BodyPartId for skeletal skinning
    public byte Flags;            // Bit 0 = IsOccluded, Bit 1 = IsSubsurfaceScattering

    public float U;               // Normalized parametric quad coordinate U [0.0, 1.0]
    public float V;               // Normalized parametric quad coordinate V [0.0, 1.0]
    public float NormalOffsetMm;  // Signed displacement along quad surface normal (-2.0mm to +5.0mm)

    public Vector3 ScaleEllipsoid;// Gaussian 3D radii (sx, sy, sz in millimeters)
    public Quaternion Rotation;   // Local orientation offset relative to quad Tangent/Bitangent/Normal
    public float Opacity;         // Alpha density [0.0, 1.0]

    // Spherical Harmonics Degree 1 (4 coefficients: DC + L1 RGB bands)
    public Vector3 ShDcRgb;       // Base diffuse color in linear sRGB
    public Vector3 ShL1_0;        // L1 spherical harmonic band 0
    public Vector3 ShL1_1;        // L1 spherical harmonic band 1
    public Vector3 ShL1_2;        // L1 spherical harmonic band 2
}
```

### 5.2 Real-Time Kinematic Evaluation
1. **Zero Hallucination:** Splat positions are physically anchored to micro-voxel quads:
   $$\mathbf{p}_{\text{anchor}} = (1-u)(1-v)\mathbf{v}_0 + u(1-v)\mathbf{v}_1 + uv\mathbf{v}_2 + (1-u)v\mathbf{v}_3 + d_n \mathbf{n}_{\text{quad}}$$
2. **Deterministic Kinematics:** When bones rotate and sliders morph, the quad vertices $\mathbf{v}_k$ transform authoritative positions in 60 Hz simulation. The anchored Gaussians inherit these rigid and elastic transforms without spatial drift.
3. **Sub-millisecond Forward Rasterization:** Headless and GPU passes render micro-voxel quads for depth and occlusion culling, while the Gaussian rasterizer paints organic soft tissue (skin pores, ear cartilage translucency, hair fringe) at 300+ FPS.

---

## 6. Color Theory & Palette Ramp Standards (Law X)

Anatomical micro-voxels must never look like flat plastic cubes. Every tissue and skin tone utilizes an **authoritative 5-step hue-shifted ramp**:
- **Warm Highlight ($+5^\circ$ to $+12^\circ$ Hue Shift):** Sunlight/torchlight scattering warms the peaks.
- **Cool Ambient Shadow ($-8^\circ$ to $-18^\circ$ Hue Shift):** Sky ambient and subsurface venous absorption cools cavity recesses.
- **3:1 Minimum Luminance Ratio:** Quad boundary edges maintain $\ge 3:1$ WCAG contrast against interior faces to ensure unmistakable readability even in deep unlit caverns.

### 6.1 Standard Tissue Hue-Shift Ramps

```
[Melanin Tier 1 — Fair / Alabaster]
Highlight (+8° H, -12% S, +15% V): #FFF3E8 (H: 28°, S: 9%, V: 100%)
Mid-Tone (Base):                   #ECC8B2 (H: 23°, S: 24%, V: 92%)
Core Flesh:                        #D4A286 (H: 21°, S: 37%, V: 83%)
Deep Crevice (-12° H, +15% S, -25% V): #9C584E (H: 8°,  S: 50%, V: 61%)
Boundary Edge Outline:             #63322E (H: 4°,  S: 53%, V: 39%)

[Melanin Tier 4 — Umber / Deep Earth]
Highlight (+10° H, -8% S, +18% V): #7A533E (H: 21°, S: 49%, V: 48%)
Mid-Tone (Base):                   #4E2E20 (H: 19°, S: 59%, V: 31%)
Core Flesh:                        #3A1E14 (H: 16°, S: 65%, V: 23%)
Deep Crevice (-10° H, +12% S, -20% V): #240E0A (H: 9°,  S: 72%, V: 14%)
Boundary Edge Outline:             #120504 (H: 5°,  S: 78%, V: 7%)

[Internal Organ Tissue — Fresh Oxygenated Blood / Myocardium]
Highlight:                         #FF5E63 (H: 358°, S: 63%, V: 100%)
Mid-Tone (Muscle Red):             #C41E24 (H: 358°, S: 85%, V: 77%)
Deep Venous Cavity:                #660912 (H: 354°, S: 91%, V: 40%)
Bone Core (Aged Ivory):            #EBE2CD (H: 41°,  S: 13%, V: 92%)
Bone Shadow:                       #A89879 (H: 40°,  S: 28%, V: 66%)
```

---

## 7. Next Actions & Studio Roadmap

1. **Dispatch Mini Design Lab:** `LAB: Humanoid Anatomical Suite` (`src/Staging/AssetStudio/`) with pure C# data models, micro-voxel Blockbench JSONs, socket rigs, and continuous slider deformation tests.
2. **Implement Unmanaged Core Structs:** Establish `GaussianAnchorRecord` and `AnatomicalRigDefinition` in `src/Staging/AssetStudio/`.
3. **Verify Zero Allocation & Green Tests:** Run `dotnet test Chimera.sln` to guarantee 0-byte steady-state GC allocation across 1,000 tick evaluations.
