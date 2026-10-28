# 3D Voxel Adaptation: Representing & Moving Creatures in 3D
**Project Chimera — Living Architectural Sub-Wiki (`wiki/rain_world/`)**  
**System Owner:** `rainworld-ecosystem`  
**Presentation Bridge:** `Chimera.Presentation.Godot`

---

## 1. Executive Challenge: 2D Ragdolls to 3D Voxel World

Rain World's creatures are 2D physical ragdolls composed of circular `BodyChunks` connected by distance rods and wrapped in dynamic 2D triangle quads.

Adapting this paradigm into Project Chimera's **destructible 3D voxel sandbox** presents unique spatial and algorithmic challenges:
1. **3D Collision & Geometry:** 2D circles and 2D tile raycasts must expand into 3D bounding spheres, 3D swept AABBs, and 3D Amanatides-Woo Fast DDA voxel raycasts.
2. **Terrain Destructibility:** In Minecraft-like worlds, voxels can be mined, placed, or collapsed by explosions. Creatures cannot rely on pre-baked navmeshes; they must use live 3D voxel clearance checks.
3. **Multi-Part Kinematics:** A 3-chunk lizard or multi-jointed worm in 3D needs 3D pitch, yaw, roll, and torsional constraints between segments so it does not collapse or twist unnaturally.

---

## 2. Phase 1: 3D Compound Voxel Representation (Blockbench Style)

To visualize and simulate Rain World creatures cleanly in our voxel engine right now, we use a **Multi-Segment Compound Voxel Model**:

```mermaid
flowchart LR
    Head["Head Segment\n(Cubic Voxel Box\nwith Jaw / Eye Sub-Voxels)"]
    Torso["Chest / Torso Segment\n(Main Weight Chunk\nFoot Hinges L/R)"]
    Hips["Hips / Rear Segment\n(Rear Weight Chunk\nFoot Hinges L/R)"]
    Tail1["Tail Node 1\n(Tapered Voxel Block)"]
    Tail2["Tail Node 2\n(Tip Voxel Block)"]

    Head <-->|3D Spring Damper| Torso
    Torso <-->|3D Spring Damper| Hips
    Hips <-->|3D Verlet Joint| Tail1
    Tail1 <-->|3D Verlet Joint| Tail2
```

### Visual Representation Details:
1. **Segmented Voxel Blocks:**
   - Each physical `BodyChunk3D` controls a 3D blocky segment (similar to Minecraft / Blockbench entities).
   - Segments are composed of solid, colored voxels or mini-voxel grids (e.g. 8x8x8 or 12x12x12 sub-voxels).
2. **Procedural Yaw, Pitch & Roll:**
   - Rather than static bone rotations, each segment's orientation is derived in real time from the 3D vector pointing from the current chunk to its parent/child chunk:
     $$\vec{Forward} = \text{Normalize}(\vec{P}_{\text{head}} - \vec{P}_{\text{torso}})$$
     $$\vec{Up} = \text{SurfaceNormal or WorldUp}$$
     $$\vec{Right} = \vec{Forward} \times \vec{Up}$$
3. **Procedural 3D Foot Placement:**
   - Feet are represented as small 3D voxel blocks (paws, claws).
   - Raycasts project downward into the `VoxelWorld` using 3D DDA. When a foot exceeds stride distance, it unpins, steps forward via a 3D parabolic Hermite curve, and re-pins to the solid voxel surface.

---

## 3. Phase 2: Polishing the 3D Interface (Future Graphics Upgrades)

As Project Chimera moves toward visual polish, the segmented voxel blocks can be upgraded seamlessly without changing the underlying `Chimera.Core` simulation:

```mermaid
flowchart TD
    CoreChunks["Core 3D BodyChunk3D Ragdoll\n(Simulated at 60Hz in Pure C# Core)"]
    
    subgraph Presentation_Options ["Godot Presentation Views"]
        VoxelBlock["Phase 1: Compound Voxel Entities\n(Destructible Voxel Blocks / Blockbench Rig)"]
        TubeMesh["Phase 2: Procedural Skinned Tube Mesh\n(Smooth 3D Surface over Verlet Spine)"]
        ShaderPass["Phase 3: Procedural 3D Scales & Shaders\n(Bioluminescent glow, chromatic adaptation)"]
    end

    CoreChunks -->|DoubleBufferedSnapshot| VoxelBlock
    CoreChunks -->|DoubleBufferedSnapshot| TubeMesh
    TubeMesh --> ShaderPass
```

### 1. Procedural 3D Skinned Tube Mesh:
- Instead of separate disjoint boxes, a procedural 3D tube mesh wraps around the 3D spine spline (interpolated through all `BodyChunk3D` positions).
- Radial rings of vertices (8 to 16 vertices per ring) are generated along the spine, scaled by the creature's local body radius $R(t)$.
- The resulting continuous, seamless 3D reptilian skin organically flexes, bends, and twists around voxel obstacles.

### 2. Procedural 3D Scales, Spines & Feathers:
- Procedural scales, dorsal quills, or vulture plumes are placed at parametric coordinates $(u, \theta)$ along the tube surface.
- Vertex shaders in Godot 4 offset scale tips dynamically based on velocity, wind, and water flow.

### 3. Procedural 3D Two-Bone IK Limbs:
- Analytical two-bone trigonometric IK (or FABRIK / CCD) solves the hip-to-foot joint positions in 3D, creating realistic knee and elbow articulation as lizards climb vertical voxel walls or creep along ceilings.
