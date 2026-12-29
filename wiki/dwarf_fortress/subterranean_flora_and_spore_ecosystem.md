# Subterranean Flora, Fungal Forests & Spore Ecosystem
**Project Chimera — Living Sub-Wiki**  
**Category:** Dwarf Fortress Simulation | Subterranean Ecology  
**Source Implementation:** [`src/Chimera.Core/Macro/Flora/`](../../src/Chimera.Core/Macro/Flora/)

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

### 3.1 Landed Implementation & Voxel Architecture
- **Voxel Primacy & Discrete Mechanics:** Tower Cap trees exist as real discrete voxels in `VoxelWorld` with authentic `MaterialId` (`WoodTowerCap` = 406, `FloraSporeCap` = 407). No primitive mesh mockups.
- **Physical Woody Stem:** 3 to 4-block-tall vertical stipe of `WoodTowerCap` (`solidDensity: 420 kg/m³`, shear yield 9 kPa, pale ivory-white albedo `(0.88, 0.85, 0.78)`).
- **Luminescent Spore Canopy:** Umbrella mushroom cap disk of `FloraSporeCap` with 4 cardinal branches (`bioluminescence: 210..220`) and an elevated crown tip (`bioluminescence: 240`), emitting deep cyan-teal glow `(0.12, 0.75, 0.65)`.
- **Clustered Farming Patches:** Wild Plump Helmets (`FloraPlumpHelmet` = 405) sprout in clusters on `ArableSporeSoil` silt floors.
- **Ceiling & Wall Shelf Fungi:** `FloraBioluminescentFungus` (408) clings to natural solid bedrock ceilings and Sunken Sea shores (`bioluminescence: 220..230`), illuminating subterranean caverns in vivid emerald-cyan light.
- **Deterministic & Zero-Alloc:** Executed by `CavernRegionCarver.CarveChunk` across separated Pass 1 (void carving) and Pass 2 (flora decoration), allocating 0 bytes on the managed heap with 100% idempotence.

### 3.2 Species Classification
1. **Tower Cap (`WoodTowerCap`):**
   - Abundant in Cavern 1 (Spore Forest). White mushroom wood with high elasticity.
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

## 5. Voxel Engine Integration & Interactive Agriculture

The subterranean spore ecosystem is natively integrated into `Chimera.Core.Macro.Flora.DfSubterraneanEcosystemEngine`, `VoxelChunk`, and `MainWorld.cs`:

### 5.1 Voxel Representation & Palette
- **`MaterialId.FloraPlumpHelmet = 405`**: Strongly-typed organic material (`solidDensity = 350 kg/m³`, soft yielding fleshy yield tensor `impactYield = 500 kPa`).
- **`VoxelColorPalette`**: Deep DF purple hue `RGB(0.52, 0.16, 0.58)` with gentle spore bioluminescence emission (`alpha = 80/255 = 0.31`).
- **Floors & Silt**: Cavern floors naturally receive `MudSiltDepth.ArableSporeSoil` (Cavern 1), `MoistSilt` (Cavern 2), or `LightDust` (Cavern 3) during worldgen stratigraphy carving.

### 5.2 Interactive Player Planting (`MainWorld.cs`)
1. **Hotbar Slot [7]**: Selects *Plump Helmet Spawn*.
2. **Raycast Verification**: Target placement cell is an air voxel adjacent to the raycast hit face (`PlacementVoxel`).
3. **Soil & Mud Silt Invariant**: Checks the supporting floor cell directly beneath (`placeY - 1`). If `floorVoxel.CustomData.MudSilt >= MudSiltDepth.LightDust` OR `MaterialRegistry.GetProperties(floorVoxel.Material).Category == MaterialCategory.Soil`, planting succeeds and registers the crop into `DfSubterraneanEcosystemEngine`.
4. **Substrate Rejection**: If the floor is bare dry rock with 0 mud silt, planting is rejected with explanatory tactical HUD feedback: *"Cannot plant Plump Helmet: Floor lacks mud silt or soil! Underground crops require silt or soil."*
5. **Continuous Growth**: `DfSubterraneanEcosystemEngine.StepGrowth` advances crop growth at 1 Hz, progressing sprouts to full maturity based on floor moisture and temperature.

---

## 6. Continuous Slider Hooks

- `FungalGrowthRateSliderId` ($274$): Scales mushroom and spore tree maturation speed ($0.1\times$ to $3.0\times$).
- `NetherCapChillFactorSliderId` ($275$): Controls thermal absorption rate of Nether Cap wood when in contact with hot fluids.

---

## 7. Subterranean Respiratory Pathology & Spore-Cloth Filtration

Cavern Layer 1 spore clouds pose continuous physiological hazards to human and elven colonists:

### 7.1 Airborne Spore Diffusion & Inhalation (`SubterraneanSporeInhalationEngine.cs`)
- **60 Hz Discrete Evaluation:** `SubterraneanSporeInhalationEngine` calculates ambient fungal spore density based on proximity to mature Tower Caps and wild Plump Helmet clusters.
- **`ColonistRespiratoryState`:** Unmanaged 16-byte blittable struct tracking:
  - `AccumulatedSporeDensity`: Milligrams of active particulate per liter of lung capacity.
  - `BronchospasmSeverity`: [0.0..1.0] inducing involuntary coughing audio, reduced movement speed, and vision impairment.
  - `MaskFilterSaturation`: [0.0..1.0] representing particulate accumulation in the activated charcoal matrix.

### 7.2 Dwarven Spore-Cloth Filtration
- **Active Filtration:** Equipping a Dwarven Spore-Cloth reduces inhaled spore mass by $95\%$.
- **Dwarven Immunity Invariant:** Dwarves possess natural subterranean respiratory tolerance, experiencing $75\%$ slower spore accumulation and zero lethal bronchospasms in vaulted cavern chambers.



---

## 8. Spore Bioluminescence & Dynamic Cave Lighting (`SporeBioluminescenceEngine.cs`)

Located in [`src/Chimera.Core/Macro/Flora/`](../../src/Chimera.Core/Macro/Flora/) (Scenario 36):
- **Enzymatic Activation:** Light is suppressed at RH <= 0.40; above it f(RH) = ((RH-0.40)/0.50)^1.5, peaking at RH = 0.90.
- **Aerosol Extinction:** E(r) = I * exp(-mu r) / (1 + kappa r^2) with mu = 0.14 per m, kappa = 0.35.
- **Spectra:** Plump Helmet teal-cyan (505 nm, 6.5 Lux), Cave Wheat amber (580 nm, 2.4 Lux), Tower Cap ghost-green (525 nm, 18 Lux), Nether Cap azure (460 nm, 9.2 Lux).
- **Invariants:** 256-tick breathing cycle, 60Hz discrete ticks, 0-byte steady-state GC. Dossier: `docs/dashboard/design_lab/testing/36_spore_bioluminescence/`.