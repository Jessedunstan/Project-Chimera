# Creature Anatomy, Physical Ragdolls & Procedural Animation
**Project Chimera — Living Architectural Sub-Wiki (`wiki/rain_world/`)**  
**System Owner:** `rainworld-ecosystem`  
**Reference Sources:** Rain World C# Engine Decompilation (`BodyChunk.cs`, `BodyChunkConnection.cs`, `ComplexGraphicsModule.cs`, `LizardGraphics.cs`, `PlayerGraphics.cs`)

---

## 1. Executive Summary: What Rain World Creatures Consist Of

A fundamental innovation of Rain World is that **creatures do NOT use pre-baked keyframe sprite sheets, skeletal bone rigs, or 3D voxel models**. Every creature in Rain World is an active, simulated **physical ragdoll governed by procedural animation, Verlet integration, and dynamic triangle meshes**.

Creature construction consists of four distinct architectural layers:

```mermaid
flowchart TD
    subgraph Layer1 ["Layer 1: Physical Skeleton (BodyChunks & Joints)"]
        Chunks["BodyChunk Spheres (Mass, Radius, Pos, Vel)"]
        Joints["BodyChunkConnections (Distance Springs & Push/Pull Limits)"]
    end

    subgraph Layer2 ["Layer 2: Procedural Locomotion (Inverse Kinematics & Forces)"]
        IK["Foot Stepping IK & Contact Raycasting"]
        Muscles["Target Attraction Vectors & Spring Dampers"]
    end

    subgraph Layer3 ["Layer 3: Deformable Mesh Geometry (TriangleMesh)"]
        Spine["Hermite / Bezier Spine Interpolation Curve"]
        TriMesh["Procedural TriangleMesh Quad Strip (Skinning)"]
    end

    subgraph Layer4 ["Layer 4: Sprite Details & Palette Shader"]
        Sprites["2D Sprite Elements (Eyes, Scales, Spikes, Claws)"]
        Palette["32-Color Procedural Palette Texture Lookup Shader"]
    end

    Chunks --> Joints
    Joints --> IK
    IK --> Muscles
    Muscles --> Chunks

    Chunks --> Spine
    Spine --> TriMesh
    TriMesh --> Sprites
    Sprites --> Palette
```

---

## 2. Layer 1: The Physical Skeleton (`BodyChunk`)

At the simulation core, a creature is an ensemble of overlapping, spherical mass points called **`BodyChunk`**:
- **Chunk Parameters:**
  - `Vector2 pos`, `Vector2 lastPos`, `Vector2 vel`
  - `float rad` (collision radius)
  - `float mass` (physical inertia and kinetic transfer)
  - `float slope` (ground friction factor)
- **Examples across species:**
  - **Slugcat:** 2 main body chunks (Head/Chest chunk + Hips chunk).
  - **Green / Pink Lizard:** 3 main body chunks (Head chunk, Middle body chunk, Tail base chunk) + a multi-jointed tail chain (typically 4 to 8 tail points).
  - **Vulture:** Central heavy torso chunk + head chunk + 2 wing hinge chunks + 2 claw chunks.
  - **Centipede:** 6 to 18 identical chained body chunks connected in series.

### BodyChunk Connections (`BodyChunkConnection`)
Chunks are held together by structural distance constraints:
- `chunk1`, `chunk2`
- `float distance`: Rest distance between chunk centers.
- `ConnectionType`:
  - `Normal`: Rigid or semi-elastic distance rod. Prevents chunks from separating or collapsing together.
  - `Push`: Only pushes chunks apart if closer than rest distance (allows accordion compression).
  - `Pull`: Only pulls chunks together if farther than rest distance (flexible rope/chain).

---

## 3. Layer 2: Procedural Animation & Inverse Kinematics (IK)

Rain World creatures have **zero keyframed walk animations**. When a creature moves:
1. **Target Desired Vector:** The AI or player determines a desired movement direction vector $\vec{D}$.
2. **Muscle Forces:** Internal physical forces push the lead chunk (e.g. Head/Chest) toward $\vec{D}$.
3. **Foot Placement & Terrain Raycasting:**
   - Limbs (e.g. lizard legs, slugcat feet) calculate ideal step targets on nearby terrain tiles using 2D raycasts.
   - If the creature's foot distance from its planted position exceeds a stride threshold, the foot unpins, arcs through the air via cubic Hermite interpolation, and plants on a new solid surface.
4. **Counter-Torque & Balance:**
   - Planted feet exert reactionary forces on the body chunk, pushing the body forward and counteracting gravity.
   - When stunned, dead, or falling, muscle forces drop to zero, and the creature collapses into a limp physical ragdoll.

---

## 4. Layer 3: Deformable Mesh Geometry (`TriangleMesh`)

How does a collection of 2 or 3 circles look like a continuous, organic reptilian lizard or fluid slugcat?
1. **Dynamic Spine Curve:**
   - The engine fits a smooth spline (Catmull-Rom or Bezier curve) through the positions of the body chunks and tail points.
2. **Procedural Triangle Quads (`TriangleMesh`):**
   - Along the spine curve, the engine generates perpendicular normal vectors at regular intervals.
   - Vertex pairs are projected outward to the left and right by the creature's local body radius $R(t)$.
   - Consecutive vertex pairs are stitched into a continuous triangle strip (mesh quads) that bends, twists, and stretches organically as the physical chunks tumble.

---

## 5. Layer 4: Procedural Detail Sprites & Color Palettes

1. **Parametric Attachment of Features:**
   - Individual decorative sprites (scales, dorsal spines, whiskers, horns, eyes, claws) are anchored to the mesh using parametric UV coordinates along the spine:
     $$\text{Position}(u, v) = \text{Spine}(u) + \vec{N}(u) \cdot v \cdot R(u)$$
   - When a lizard turns its neck or whips its tail, all scales and spikes rotate dynamically according to the local spine tangent.
2. **32-Color Procedural Palette Shaders:**
   - Rain World does not use pre-painted RGB textures. Instead, sprites use indexed grayscale channels.
   - A custom fragment shader maps these grayscale values to a 32-color room palette texture (capturing ambient fog, darkness, water depth, and creature individuality).

---

## 6. Advanced Specialized Mechanics (Re-Engineered in Staging)

1. **3D Wall-Climbing & Surface Adherence (`GripFactor`):**
   - Blue and White Lizards scale vertical cliffs and cave ceilings.
   - In 3D voxel space, when `GripFactor > 0.5f`, collision checks test all 6 adjacent voxel faces (+X, -X, +Z, -Z, +Y, -Y).
   - Upon contact with a vertical wall, the creature's `SurfaceNormal` reorients to the wall face (e.g. $\vec{N} = (-1, 0, 0)$ for a wall at $+X$).
   - Wall adherence force cancels the downward gravity vector ($g \cdot (1 - \text{GripFactor})$), allowing the creature to crawl vertically (+Y) or laterally across the wall face.

2. **3D Kinetic Tongue & Jaw Grasp Engine:**
   - White Lizards project a high-velocity sticky tongue ($24\text{ m/s}$) up to $8\text{m}$.
   - Upon latching onto prey, an unmanaged tensile spring force ($350\text{ to }500\text{ N}$) accelerates the victim toward the predator's mouth.
   - If the prey is reeled within jaw contact ($<0.8\text{m}$), an automatic crushing bite is delivered with kinetic impulse transfer. Solid voxel obstacles sever the tongue line.

3. **Continuous 3D Chromatic Camouflage:**
   - Samples underlying/adjacent voxel material IDs (`RockLimestone`, `RockGranite`, `RockBasalt`, `SoilLoam`, `RockObsidian`).
   - Smoothly shifts skin tint toward background color using exponential smoothing.
   - Stillness duration compounds into a `CamouflageStealthFactor` ($0.0 \to 1.0$), which dynamically dampens observers' visual perception distance.

4. **Explosive Directional Jet Leap (Cyan Lizard):**
   - Crouch anticipation charges energy for $15\text{ ticks}$ ($0.25\text{ s}$), damping velocity.
   - At peak charge, an explosive kinetic impulse ($14\text{ to }16\text{ m/s}$) launches the creature in an upward arc, enabling acrobatic leaping across 3D chasms.

---

## 7. Synthesis: Adapting to Chimera's 3D Voxel World

| Feature in Rain World (2D) | Direct Mechanism in Rain World | Equivalent Adaptation in Project Chimera (3D) |
|---|---|---|
| **Body Representation** | 2D circle chunks (`BodyChunk`) | 3D bounding spheres / swept AABBs (`SegmentedBodyChunk3D`) |
| **Skeleton Constraints** | 2D distance constraint rods | 3D unmanaged distance springs + angular dampers |
| **Locomotion** | 2D tile raycasts & spring forces | 3D Amanatides-Woo Fast DDA raycasts, wall adherence (`GripFactor`), & 3D voxel step-up |
| **Wall Climbing** | 2D tile surface grip | 3D multi-face normal alignment & gravity cancellation |
| **Visual Geometry** | 2D `TriangleMesh` ribbon strip | **Phase 1:** Multi-part cubic voxel compound blocks.<br>**Phase 2:** Procedural 3D tube mesh skinned over 3D Verlet spine |
| **Coloring / Shading** | 2D 32-color texture palette | Continuous 3D material sampling (`VoxelChromaticCamouflageEngine`) & Godot 4 shaders |

---

## 8. Subterranean Cavern Lizards & Verlet Drag Kinematics (`CavernLizardEcologyEngine.cs`)

Located in [`src/Chimera.Core/Ecology/`](../../src/Chimera.Core/Ecology/):
- **Unmanaged Blittable Morphology:** `CavernLizardState` is a 64-byte unmanaged struct (`LayoutKind.Sequential, Pack = 4`) holding spatial transforms, velocity vectors, target vectors, bite timers, and physical state flags.
- **Trophic Hierarchy & Species Specialization:**
  - **Red Apex Lizard:** Cavern Layer 2 apex predator ($1250\text{ N}$ bite force, $4.8\text{ m/s}$ sprint speed). Aggressively hunts troglodytes and pink lizards; clamps jaws and drags carcass backward.
  - **Pink Climber Lizard:** Cavern Layer 1 wall-scaling stalker ($180\text{ N}$ bite force, $6.2\text{ m/s}$ vertical climb speed). Scales vertical granite and limestone cavern walls to ambush prey from high ceilings.
  - **Green Armored Lizard:** Cavern Layer 1 heavy tank ($850\text{ N}$ bite force, heavy armored skull deflection). Immune to frontal bites; vulnerable from rear flank.
- **Stiff Verlet Distance Constraint Carcass Drag:**
  When a lizard bites and kills prey, prey entity coordinates are coupled to the predator jaws via unmanaged distance relaxation:
  $$\Delta \vec{X} = (\vec{X}_{\text{prey}} - \vec{X}_{\text{jaws}}), \quad d = |\Delta \vec{X}|$$
  $$\vec{X}_{\text{prey}} \leftarrow \vec{X}_{\text{jaws}} + \frac{\Delta \vec{X}}{d} \cdot L_{\text{tether}} \quad \text{for } d > L_{\text{tether}}$$
  Eliminates spring oscillation rubber-banding and models genuine mass friction during backward carcass dragging.
- **0-Byte Steady-State GC Allocation:** Discrete 60Hz tick evaluation operates entirely over stack spans and unmanaged pointer buffers with zero allocations.

