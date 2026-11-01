# Subterranean Flora, Fungal Forests & Spore Ecosystem
**Project Chimera — Living Sub-Wiki**  
**Category:** Dwarf Fortress Simulation | Subterranean Ecology  
**Source Implementation:** [`src/Staging/DwarfFortress/Ecology/`](../../src/Staging/DwarfFortress/Ecology/)

---

## 1. Subterranean Spore Ecology Overview

Unlike surface biomes that rely on sunlight and photosynthesis, Dwarf Fortress subterranean ecosystems operate entirely on **spore chemosynthesis and geothermal nutrient cycling**:

```mermaid
flowchart TD
    CavernBreach["Cavern Breach: Ambient Spore Clouds Inoculate Tunnels"] --> Mud["Requires Mud Silt Deposit (MudLevel >= 1)"]
    Mud --> Crops["Subterranean Agriculture (Plump Helmets, Pig Tails, Cave Wheat)"]
    Mud --> Trees["Giant Fungal Spore Trees (Tower Caps, Goblin Caps, Nether Caps)"]
    Trees --> Wood["Subterranean Lumber for Forges, Beds & Bins"]
    Trees --> Nether["Nether-Cap Fixed Freezing Physics (T = 10,000 Urist)"]
```

---

## 2. Subterranean Domestic Crops

Dwarf subterranean agriculture thrives strictly in subterranean darkness on muddy rock or soil floors:

| Subterranean Crop | Growth Duration | Light Tolerance | Industrial / Culinary Products |
|---|---|---|---|
| **Plump Helmet** | 25 days (1500 ticks) | Underground only | Edible raw, brewable into Dwarven Wine |
| **Pig Tail** | 35 days (2100 ticks) | Underground only | Spun into Dwarven Silk thread, brewed into Dwarven Ale |
| **Cave Wheat** | 40 days (2400 ticks) | Underground only | Ground at millstones into flour, brewed into Dwarven Beer |
| **Sweet Pod** | 35 days (2100 ticks) | Underground only | Processed into Dwarven Sugar, brewed into Dwarven Rum |
| **Dimple Cup** | 30 days (1800 ticks) | Underground only | Milled into Midnight Blue dye for textile trade |
| **Quarry Bush** | 45 days (2700 ticks) | Underground only | Leaves cooked into rich meals, rock nuts pressed for oil |

---

## 3. Giant Subterranean Spore Trees

In the 3 deep cavern layers, fungal spores grow into colossal tree-sized organisms:

### 3.1 Species Classification
1. **Tower Cap (`CapWhite`):**
   - Abundant in Cavern 1. White mushroom wood with high elasticity.
   - Primary timber source for deep subterranean fortresses.
2. **Goblin Cap (`CapCrimson`):**
   - Found in Caverns 1 and 2. Deep crimson fibrous trunk.
   - Produces vibrant red wooden furniture and weapon handles.
3. **Nether Cap (`CapCold`):**
   - **The Thermodynamic Anomaly:** In Dwarf Fortress raws, Nether Cap has a fixed physical temperature of **$10,000\text{ Urist}$ ($0^\circ\text{C}$)**!
   - Because its temperature cannot rise, it is **100% immune to magma and fire**!
   - Constructing screw pump pipes or floodgates from Nether Cap creates heat-impervious infrastructure that continuously absorbs thermal energy from surrounding magma.
4. **Bloodthorn (`CapDense`):**
   - Grows exclusively in the abyss of Cavern 3.
   - Extremely dense and heavy ($1,400\text{ kg/m}^3$), sinking in water. Superior for blunt training weapons and fortress barricades.
5. **Fungiwood (`CapPale`):**
   - Feather-light buoyant timber ($400\text{ kg/m}^3$), ideal for lightweight barrels and crated cargo.

---

## 4. Spore Inoculation & VoxelWorld Mud Silt Integration

1. **Pre-Breach Dormancy:** Prior to excavating into Cavern Layer 1, subterranean fortress tunnels are sterile. No fungi can sprout.
2. **Cavern Inoculation Event:** The exact micro-tick an excavation tile breaches a cavern wall, a global flag `CavernsInoculated = true` is set.
3. **Spore Drift & VoxelWorld Growth:**
   - [`DfSubterraneanEcosystemEngine.StepGrowth`](../../src/Chimera.Core/Macro/Flora/DfSubterraneanEcosystemEngine.cs) queries the 3D voxel world directly via [`VoxelWorld.GetVoxelMudSilt`](../../src/Chimera.Core/Voxels/VoxelWorld.cs).
   - Flora checks the floor voxel directly beneath it (`wy - 1`) for `MudSiltDepth >= LightDust` or native Soil (`MaterialCategory.Soil`).
   - Clean bedrock (`CleanBedrock = 0`) remains completely sterile, requiring dwarves to irrigate tunnels and drain water to deposit mud silt.
4. **Stress-Corrosion Cracking & Kinetic Silt Dispersal:**
   - **Stress Corrosion:** In [`UniversalKineticStrikerEngine`](../../src/Chimera.Core/Macro/Materials/UniversalKineticStrikerEngine.cs), rock covered in `MoistSilt` or `ArableSporeSoil` undergoes moisture-induced stress corrosion, lowering effective shear fracture stress by 10% to 15%.
   - **Kinetic Dispersal:** Heavy blunt impacts (transferred momentum $p \ge 0.5\text{ N}\cdot\text{s}$) physically chip and blast away 1 level of mud silt from floor voxels while accumulating plastic strain in bits 0..5.
5. **Procedural Meshing & Silt Patinas:**
   - [`GreedyVoxelMesher`](../../src/Chimera.Core/Voxels/GreedyVoxelMesher.cs) and [`VoxelColorPalette`](../../src/Chimera.Core/Voxels/VoxelColorPalette.cs) unpack `MudSiltLevel` on upward-facing floor quads, blending dark earthy silt and fungal spore patinas directly into vertex colors without extra draw calls.

---

## 5. Continuous Slider Hooks

- `FungalGrowthRateSliderId` ($274$): Scales mushroom and spore tree maturation speed ($0.1\times$ to $3.0\times$).
- `NetherCapChillFactorSliderId` ($275$): Controls thermal absorption rate of Nether Cap wood when in contact with hot fluids.
- `SporeDispersalRadiusSliderId` ($276$): Tunes transmission distance of cavern spore clouds.
