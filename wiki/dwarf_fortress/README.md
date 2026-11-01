# Dwarf Fortress Deep-Sim Sub-Wiki Hub
**Project Chimera — Living Architectural Sub-Wiki**  
**Directory:** `wiki/dwarf_fortress/`  
**System Owner:** `df-simulation` (Dwarf Fortress Macro-Simulation Specialist)  
**Maintained For:** `Chimera.Core` & `Chimera.Core-Integrator` (PRINCIPLE SKINNER)

---

## 1. Executive Purpose & Sub-System Interconnectivity

Dwarf Fortress is renowned as one of the most intricate, emergent physical and macro-historical simulations in computer science history. In Project Chimera, we do not copy Dwarf Fortress as ad-hoc discrete rules; instead, **we reverse-engineer its underlying physics, geology, metallurgy, hydrology, thermodynamics, and chronicle ledgers into a unified mathematical continuum governed by continuous sliders (`SliderId : ushort`) and zero-allocation Data-Oriented Design (DoD)**.

This dedicated sub-wiki provides an architectural map of how all DF systems interlock:

```mermaid
flowchart TD
    subgraph Core_Sliders ["Universal Continuous Slider Engine (SliderId : ushort)"]
        S_Geo["Geological Age & Faulting"]
        S_Hyd["Aquifer Permeability & Seepage"]
        S_Therm["Geothermal Heat Gradient"]
        S_Mat["Tensile / Shear / Impact Modifiers"]
        S_Cav["Cavern Porosity & Void Volume"]
    end

    subgraph Geology_Domain ["1. Geological Stratigraphy & Mineral Veins"]
        Strata["4-Tier Strata (Soil, Sedimentary, Metamorphic, Igneous)"]
        Veins["Tubular Mineral Veins & Kimberlite Pipes"]
        Caverns["3 Deep Cavern Biomes & Open Voids"]
        Underworld["Magma Sea, SMR Bedrock, Adamantine Spires"]
    end

    subgraph Materials_Domain ["2. Mechanical Stress Tensors & Combat"]
        Tensors["6 Stress Tensors (Yield, Fracture, Strain-at-Yield)"]
        Moduli["Elastic Moduli (Young's, Shear, Bulk, Poisson's)"]
        Combat["Edged Cut vs Blunt Trauma Kinetic Shockwave"]
    end

    subgraph Hydrology_Domain ["3. Subterranean Hydrology & Aquifers"]
        Fluids["0-7 Discrete Fluid Depths (Water & Magma)"]
        Aquifers["Light & Heavy Aquifers (Darcy Seepage)"]
        Pressure["Hydrostatic Pressure Head & Bernoulli Siphons"]
        Mud["Receding Water & Mud Silt Deposition"]
    end

    subgraph Thermodynamics_Domain ["4. Atmospheric & Geothermal Thermodynamics"]
        Urist["Degrees Urist Temperature Scale (10000 = Freezing)"]
        Fourier["Fourier Heat Conduction Between Neighbor Voxels"]
        Phase["Phase Changes: Ice <-> Water <-> Steam, Rock <-> Magma"]
        Reaction["Hydrothermal Reaction: Water + Magma -> Obsidian"]
    end

    subgraph History_Domain ["5. Historical Civilization Chronicle"]
        Ledger["Lock-Free Unmanaged Chronicle Ledger"]
        Entities["Civilizations, Sites, Historical Figures"]
        Wars["Battles, Beast Slayings, Artifact Creations"]
    end

    %% Interconnections
    S_Geo --> Strata
    S_Hyd --> Aquifers
    S_Therm --> Urist
    S_Mat --> Tensors
    S_Cav --> Caverns

    Strata --> Veins
    Strata --> Caverns
    Caverns --> Underworld

    Tensors --> Moduli
    Moduli --> Combat

    Fluids --> Aquifers
    Fluids --> Pressure
    Fluids --> Mud
    Fluids --> Reaction

    Urist --> Fourier
    Fourier --> Phase
    Phase --> Reaction

    Underworld --> Fluids
    Reaction --> Strata

    Strata --> Ledger
    Combat --> Wars
    Wars --> Ledger
```

---

## 2. Sub-Wiki Article Index

Explore the specialized deep-dive articles for every facet of the Dwarf Fortress simulation:

1. [**Material Tensors & Combat Physics**](material_tensors_and_combat.md)  
   The six mechanical deformation tensors (Impact, Compressive, Tensile, Torsion, Shear, Bending), elastic moduli derivations, edged blade penetration mechanics, blunt impact momentum transfer, and armor deflection thresholds.

2. [**Subterranean Hydrology & Aquifers**](subterranean_hydrology_and_fluids.md)  
   Light and heavy aquifers, damp stone warnings, hydrostatic pressure heads (U-tube siphons), discrete 0-7 fluid volumes, lateral puddling, and dynamic mud/silt deposition for subterranean farming.

3. [**Thermodynamics & Phase Changes**](thermodynamics_and_phase_changes.md)  
   Degrees Urist temperature scale, geothermal depth gradients, Fourier conduction between neighboring voxels, flashpoint ignition, boiling steam expansion, and hydrothermal obsidianization (water + magma).

4. [**Stratigraphy, Caverns & Mineralogy**](stratigraphy_caverns_and_mineralogy.md)  
   Deterministic 4-tier geological stratigraphy, the 3 subterranean cavern biomes, Magma Sea, Semi-Molten Rock (SMR), hollow Adamantine Spires piercing the underworld, and host-rock ore matrices.

5. [**Civilization History & Worldgen Chronicle**](civilization_history_and_worldgen.md)  
   Entity civilizations, historical figures, wars, site occupations, artifact creation, and lock-free unmanaged memory ledgers queryable without garbage collection.

6. [**Slider Mapping & Chimera Core Integration**](slider_mapping_and_core_integration.md)  
   Complete mapping of Dwarf Fortress physics parameters to `SliderId : ushort`, showing how continuous sliders dynamically scale worldgen and runtime physics in `Chimera.Core`.

7. [**Creature Tissue Layers, Wound Penetration & Severing**](tissue_layers_and_wound_penetration.md)  
   Anatomical body part trees, concentric tissue layers (Skin, Fat, Muscle, Bone), layer-by-layer kinetic energy absorption, complete limb severing physics, and vascular hemodynamics blood loss.

8. [**Mechanisms, Machine Networks & Mechanical Power**](mechanisms_and_mechanical_power.md)  
   Rotational power grids (Waterwheels, Windmills), power transmission via horizontal/vertical axles and disengageable clutch gear assemblies, and Archimedes screw pump fluid elevation.

9. [**Minecart Physics, Rail Dynamics & Ballistic Derailments**](minecart_physics_and_rail_dynamics.md)  
   Rigid body momentum on tracks, gravity down-slopes, friction retarders, powered track rollers, and centrifugal derailment ballistic collisions.

10. [**Subterranean Flora, Fungal Forests & Spore Ecosystem**](subterranean_flora_and_spore_ecosystem.md)  
    Domestic crops (Plump Helmets, Pig Tails), giant spore trees (Tower Caps, Goblin Caps), Nether-Cap perpetual freezing physics (fixed 10000 Urist), and cavern spore inoculation.

11. [**Syndromes, Venoms & Pathogens**](syndromes_venom_and_pathogens.md)  
    Transmission vectors (contact, inhaled, injected), symptom bitmasks (paralysis, necrosis, fever), 4-phase progression envelopes, and continuous metabolic clearance.

12. [**Strange Moods & Artifact Crafting**](strange_moods_and_artifact_crafting.md)  
    Fey, Secretive, Possessed, Fell, and Macabre moods, workshop claiming, demand checking, masterwork artifact generation ($120\times$ value), and psychological insanity breakdowns.

13. [**Siege Engines & Heavy Ballistics**](siege_engines_and_ballistics.md)  
    Catapult parabolic boulder arcs, high-velocity flat ballista spear flight, multi-target piercing penetration mechanics, and torsion spring tension sliders.

14. [**Evil Weather & Atmospheric Precipitation**](evil_weather_and_atmospheric_precipitation.md)  
    Degrees Urist temperature phase coupling (rain to snow/ice), dynamic mud silt farming deposition, and evil biome hazardous weather (blood rain, thrilling sludge, foul fog).

15. [**Drainage Basins & Fluvial Erosion**](drainage_basins_and_fluvial_erosion.md)  
    Worldgen fluvial hydrology, D8 steepest descent drainage routing, cumulative catchment basin accumulation, and stream power bedrock canyon incision.

16. [**Traps, Bridges & Atom-Smasher Physics**](traps_and_bridge_engineering.md)  
    Retracting and raising drawbridges, pressure plate triggers (weight & fluid), and the canonical Dwarven Atom Smasher infinite compressive crush physics.

17. [**Procedural Forgotten Beasts & Titans**](procedural_beasts_and_titans.md)  
    Combinatorial generation from physical material tensors, unmanaged anatomical morphology, mass and volume scaling, and biochemical syndrome attack vectors (rot dust, deadly webs, toxic stings).

18. [**Metallurgical Smelting & Alloy Reactions**](metallurgy_and_alloy_reactions.md)  
    Arrhenius thermal reaction kinetics, stoichiometric alloy recipes (Bronze, Bismuth Bronze, Brass, Electrum, Steel), flux stone catalysis (calcite, marble, limestone), and crucible thermal gating in Degrees Urist.

19. [**Fermentation, Brewing & Alcohol Chemistry**](fermentation_and_brewing_chemistry.md)  
    Subterranean fungal fermentation (Plump Helmet wine, Cave Wheat beer, Pig Tail ale, Sweet Pod rum), continuous enzyme kinetics, seed preservation invariants, dwarven alcohol dependency, and BAC clearance curves.

20. [**Entity Ethics, Caravan Trade & Diplomacy**](entity_ethics_and_caravan_trade.md)  
    Continuous cultural ethics vectors $[-1.0..+1.0]$ (nature sanctity, slavery, anthropophagy, mercantile honesty), seasonal merchant caravans, trade agreements, logging friction, and war escalation triggers.

21. [**Necromancy, Micro-Anatomical Reanimation & Thralls**](necromancy_and_micro_reanimation.md)  
    Subterranean necromancy, micro-anatomical reanimation (severed heads biting, severed hands crawling), undead immunity matrix (no pain, zero bleeding), and bone structural pulverization physics.

---

## 3. The 4 Chimera Core Invariants Applied to DF Simulation

All systems documented here and implemented in `src/Staging/DwarfFortress/` adhere to:
1. **Model-View Decoupling:** `0` references to Godot namespaces. All spatial coordinates and math operate via `System.Numerics`.
2. **Deterministic 60 Hz Discrete Ticks:** Time is indexed by `ulong microTickIndex`. Floating-point delta times are forbidden in simulation updates.
3. **Zero-Allocation Data-Oriented Design:** Contiguous unmanaged structs (`readonly struct`, `Span<T>`, native memory buffers). Zero GC churn during simulation hot loops.
4. **Universal Continuous Sliders:** All discrete parameters are exposed as smooth mathematical continuous functions governed by `SliderId : ushort`.

---

## 4. Emergent Multi-System Chain Reactions (Integration Tested)

Dwarf Fortress complexity is defined by multi-system chain reactions. In addition to unit tests for individual modules, 5 cross-cutting interaction pipelines are verified in `Chimera.Staging.DwarfFortress.Tests`:
1. **Hydrothermal Magma Contact & Steam Wave:** Water at 10,015 Urist meets Magma at 12,000 Urist $\to$ solidifies into Obsidian rock and emits expanding steam pressure wavefronts into adjacent air.
2. **Closed-Loop Agricultural Brewing:** Hydrostatic water recession deposits mud silt $\to$ Plump Helmet spores grow to maturity $\to$ fermented in vats into Dwarven Wine $\to$ 1:1 seed preservation invariant verified for replanting.
3. **Ballistic Minecart Collision:** A 500kg iron minecart traveling at 14 m/s collides with standing humanoid anatomy $\to$ blunt kinetic impulse penetrates skin, fat, and muscle $\to$ fractures skeletal bone.
4. **Procedural Beast Venom Puncture:** A generated beast strikes a limb $\to$ tip sharpness pierces muscle $\to$ neurotoxic syndrome inoculated into the circulatory stream $\to$ incubation ramps to peak paralysis.
5. **Nether-Cap Thermal Shielding:** A mature Nether-Cap wood cell strictly clamps temperature to 10,000 Urist against adjacent 12,000 Urist magma Fourier conduction, insulating surrounding chambers from ignition.
