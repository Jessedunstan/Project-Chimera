# Rain World Autonomous Ecosystem Sub-Wiki Hub
**Project Chimera — Living Architectural Sub-Wiki**  
**Directory:** `wiki/rain_world/`  
**System Owner:** `rainworld-ecosystem` (Rain World Autonomous Ecosystem Specialist)  
**Maintained For:** `Chimera.Core` & `Chimera.Core-Integrator` (PRINCIPLE SKINNER)

---

## 1. Executive Purpose & Sub-System Interconnectivity

In Project Chimera, the **Rain World** layer provides our game's living, breathing autonomous ecology. Unlike traditional games where creatures are static spawn triggers waiting in proximity to the player, creatures in Rain World live active, continuous lives: hunting, foraging, fleeing, defending territory, remembering specific individuals, and moving across macro room topologies off-screen.

### Strategic Scope Realignment & Anti-Den Mandate
Per Chimera's design directives, **not all elements of Rain World are directly copied into Chimera**:
- **Anti-Den Mandate & Exclusion of Cyclic Rain Clocks:** In Rain World, shelter den hibernation and crushing rain cycles form a rigid, arcade gameplay clock. In Project Chimera, **the den mechanic is strictly excluded**—there is no constant cyclic rain apocalypse.
- **Occasional Natural Disasters & Environmental Hazard Sensing:** The simulation experiences occasional, emergent natural disasters (subterranean flood surges, volcanic magma rises, structural cave-ins). Rather than pathfinding into artificial den lock-ins, creatures possess dynamic **disaster sensing**:
  - *Rising Floods ($P_{\text{fluid}} > 0$):* Flee along upward elevation gradients ($\nabla Y$) toward high ground.
  - *Seismic Acoustic Tremors:* Evacuate unsupported cavern ceilings and cantilever overhangs toward solid grounded bedrock columns.
- **Universal Slider Math:** Hardcoded discrete rules and scripts from Rain World are translated into continuous mathematical curves (`SliderId : ushort`), allometric power laws (Kleiber's Law), and zero-allocation Data-Oriented Design (DoD).

### Master Interconnectivity Architecture

```mermaid
flowchart TD
    subgraph Slider_Engine ["Universal Continuous Slider Engine (SliderId : ushort)"]
        S_Mass["Body Size & Mass (BioBodySize)"]
        S_Met["Metabolic Rate (BioMetabolicRate)"]
        S_Fear["Base Fear Slider (EcologyFearScore)"]
        S_Agg["Base Aggression Slider (EcologyAggressionScore)"]
        S_Dom["Territory Dominance (EcologyTerritorialDominance)"]
        S_Agi["Locomotion Agility & Spring Stiffness"]
        S_Flex["Spine Flexibility & Segment Count"]
        S_Bio["Trophic Biomass Density"]
    end

    subgraph Physical_Anatomy ["1. 3D Segmented Creature Anatomy"]
        Chunks["Multi-Segment 3D BodyChunks (Mass, Radius, CoM)"]
        Springs["Distance Constraints & Angular Spring Dampers"]
        LimbIK["Procedural 3D Limb IK & Foot Contact Raycasting"]
        VoxelModel["Segmented 3D Voxel/Compound Bounding Mesh"]
    end

    subgraph Dynamic_AI ["2. Dynamic AI & Continuous Memory"]
        Matrix["Contiguous O(1) Relationship Table"]
        Memory["Unmanaged Memory Tensor (Trauma, Provocation, Decay)"]
        Intent["Dynamic Threat Evaluator (Afraid, Eats, Attacks, Ignores)"]
        Perception["3D Sensory Cone & Acoustic Raycast Perception"]
    end

    subgraph Spatial_Territory ["3. 3D Territorial Dynamics"]
        ScentGrid["3D Voxel Scent / Pheromone Grid"]
        Patrol["Territorial Patrol Nodes & Marking Behavior"]
        Dispute["Dominance Contest & Right-of-Way Resolution"]
    end

    subgraph Macro_FoodWeb ["4. Autonomous Off-Screen Food Web"]
        RoomGraph["Macro Topological Room Graph & Conduits"]
        TrophicTiers["5-Tier Trophic Biomass (Producers -> Apex)"]
        Energy["Lindeman Energy Transfer Efficiency (η = 0.10)"]
        Lineage["Deterministic Lineage Replacement Engine"]
    end

    subgraph Voxel_Presentation ["5. 3D Voxel Engine Presentation"]
        DDA["3D DDA Raycast Clearance & Ground Checks"]
        Pathfinder["3D Voxel A* Pathfinder (Zero-Alloc Stepper)"]
        MeshGen["Procedural 3D Segmented Mesh & Surface Shaders"]
    end

    %% Interconnection Links
    S_Mass --> Chunks
    S_Flex --> Springs
    S_Agi --> LimbIK
    S_Fear --> Intent
    S_Agg --> Intent
    S_Dom --> Patrol
    S_Bio --> TrophicTiers

    Chunks --> Springs
    Springs --> LimbIK
    Chunks --> VoxelModel

    Matrix --> Intent
    Memory --> Intent
    Perception --> Intent
    Intent --> LimbIK

    Patrol --> ScentGrid
    Intent --> Dispute
    ScentGrid --> Dispute

    RoomGraph --> TrophicTiers
    TrophicTiers --> Energy
    Energy --> Lineage
    Lineage --> Chunks

    DDA --> LimbIK
    Pathfinder --> Intent
    VoxelModel --> MeshGen
```

---

## 2. Sub-Wiki Article Index

Explore the specialized deep-dive articles for every facet of the Rain World autonomous ecosystem:

1. [**Creature Anatomy, Physical Ragdolls & Procedural Animation**](creature_anatomy_and_physics.md)  
   Technical teardown of how Rain World creatures are constructed: BodyChunks, distance spring joints, Verlet integration, procedural inverse kinematics (IK), dynamic triangle mesh deformation, and 32-color palette textures.

2. [**Dynamic AI, Relationship Matrices & Unmanaged Memory**](dynamic_ai_and_relationship_matrices.md)  
   Static species-level relationship tables (`Ignores`, `Eats`, `Attacks`, `Afraid`, `StayOutOfWay`), continuous allometric dynamic threat evaluation, persistent unmanaged memory buffers, and community reputation tracking.

3. [**Autonomous Off-Screen Food Webs, Trophic Energy & Lineage**](trophic_food_webs_and_spawning.md)  
   Macro topological room graphs, discrete 1 Hz off-screen simulation, Lindeman energy transfer cascades ($\eta = 0.10$), Kleiber metabolic scaling, starvation culling, and categorical lineage evolution.

4. [**3D Voxel Adaptation: Representing & Moving Creatures in 3D**](3d_voxel_adaptation_and_presentation.md)  
   Technical architectural blueprint for translating 2D physics into a 3D Minecraft-like voxel sandbox: multi-segment 3D bounding volumes, swept AABB physics, 3D DDA voxel foot-contact raycasting, compound voxel block representations, and future procedural skinned mesh polishing.

5. [**Universal Slider Mapping & Chimera Core Integration**](slider_mapping_and_chimera_core.md)  
   Complete mapping of all Rain World creature attributes and ecological rates into continuous sliders (`SliderId : ushort`), mathematical formulas, and zero-allocation Data-Oriented Design (DoD) in `Chimera.Core`.

6. [**Aquatic Undulation, Overhead Ceiling Crawling & 3D Voxel Compound Kinematics**](aquatic_and_vertical_kinematics.md)  
   Archimedean buoyancy, hydrodynamic viscous drag, anguilliform wave undulation, overhead ceiling adhesion, dynamic surface-normal foot raycasting, and Minecraft/Blockbench compound voxel rigs (`SegmentedCreatureVoxelRigNode`).

7. [**Dropbug Ambush Dynamics & Centipede Electrocution Kinematics**](dropbug_and_centipede_kinematics.md)  
   3D parabolic lead intercept trajectories, free-fall drop dynamics, mandibular clamp grappling, reversible bi-directional locomotion, carapace plate armor deflection, and allometric bio-electric discharge physics.

8. [**Vultures, King Harpoons & Scavenger Tribal Economics**](vultures_and_scavenger_tribes.md)  
   Gas sac levitation, rhythmic 1.5Hz flapping aerodynamics, detachable bone mask fracture mechanics, pneumatic harpoon winches, unmanaged scavenger tool inventories, muscle ballistic spear throws, and tribal karma webs.
