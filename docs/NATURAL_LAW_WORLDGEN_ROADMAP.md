# Project Chimera — Natural-Law Worldgen Roadmap & Iconic Biomes Catalog

**Status:** Active Blueprint (Option 3 -> Option 2 Sprints 1–3 Executed)  
**Governing Law:** Law XIII (*Sim-First Visual Goal & Presentation-Sim Sync Law*) — every visual landmark, biome, ocean basin, mountain range, river, lake, and cavern feature MUST originate in `Chimera.Core` and be represented accurately in `Chimera.Presentation.Godot`.  
**Strict Constraints:** Pure C# Core (`0` `using Godot`), 60Hz determinism, `0 B` steady-state GC in inner loops, infinite chunk streaming, zero hardcoded coordinates, and independent read-only Hostile Specialist audits (Invariant VI).

---

## 1. Current 43-Biome Audit (Unwired & Palette-Swap Gaps)

`BiomeId.cs` defines and `BiomeRegistry.cs` registers **43** non-`None` biomes (stale XML comment says 24). Previously, `ContinuousBiomeBlender.CalculateContinuousSurfaceElevation` ignored `BiomeDefinition` (`BaseElevationOffset`, `RoughnessScale`, `DominantRockMaterial`), and `GeologicalStratigraphyGenerator.PickSoilMaterial` read only `SurfaceSoilMaterial`.

### 7 Unwired Subterranean Biomes (Excluded from `SurfaceBiomes`; single uniform noise cave)
1. `BiomeId.DeepDark` — **"Subterranean Deep Dark"**
2. `BiomeId.DfTowerCapForest` — **"DF Cavern Layer 1 Spore Forest"**
3. `BiomeId.DfSunkenSea` — **"DF Cavern Layer 2 Sunken Sea"**
4. `BiomeId.DfMagmaSea` — **"DF Cavern Layer 3 Magma Sea"**
5. `BiomeId.SubterraneanCrystalGrotto` — **"Subterranean Crystal Grotto"**
6. `BiomeId.SubterraneanLushCaves` — **"Subterranean Lush Caves"**
7. `BiomeId.SubterraneanDripstoneCaverns` — **"Subterranean Dripstone Caverns"**

### 6 Featureless Surface Palette-Swaps (Missing Signature 3D Geometry / Hydrology)
1. `BiomeId.IceSpikes` — **"Ice Spikes Plains"** (missing towering ice spires / penitentes)
2. `BiomeId.DfVolcanicCaldera` — **"DF Volcanic Caldera"** (missing crater bowl, rim escarpment, fumarole vents)
3. `BiomeId.MushroomFields` — **"Mycelial Spore Island"** (missing giant mycelial shelf caps & stalks)
4. `BiomeId.MangroveSwamp` — **"Tidal Mangrove Bayou"** (missing tidal channels & stilt-root architecture)
5. `BiomeId.DeepOcean` — **"Abyssal Deep Ocean"** (missing deep bathymetry, subduction trenches, kelp/reef shelves)
6. `BiomeId.PandoraFloatingIslands` — **"Pandora Sky Islands"** (`IsFloatingIslandCell` exists in `ContinuousBiomeBlender.cs`, but `SampleVoxel` deferred to an unwired `SkyArchipelagoGenerator`)

---

## 2. Iconic & Beautiful Game Biomes Master Catalog (Natural-Law Emergence Rules)

Every biome below is added to Project Chimera's backlog to emerge **naturally from random seeds** via plate tectonics, elevation, temperature, moisture, hydrology, rock chemistry, and depth — zero hardcoded world coordinates:

| Inspiration | Biome / Feature | Natural-Law Emergence Trigger (Law XIII Sim-First) |
|---|---|---|
| **Subnautica** | Safe Shallows & Sunlit Coral Reefs | Continental shelf (`Y = SeaLevel - 18 .. -2`), warm/moderate `Temp`, high sunlight |
| **Subnautica** | Kelp Forest Shelves | Cool-to-temperate continental shelf (`Y = SeaLevel - 28 .. -4`) with rocky substrate |
| **Subnautica** | Lost River Brine & Bioluminescent Cavern | Deep subterranean karst basin intersecting saline/mineral aquifer (`Y < 10`) |
| **Subnautica** | Hydrothermal Black-Smoker Vents | Deep ocean (`crust < -0.5`) intersecting divergent/volcanic rift (`BoundaryProximity > 0.7`) |
| **Elden Ring** | Siofra River Starry Subterranean Cosmos | Vast high-ceiling subterranean vault over underground river + mineral luminescence |
| **Elden Ring** | Liurnia Misty Flooded Basin | Graben-faulted subsided lowland + high `Moisture` + slow-draining alluvial basin |
| **Elden Ring** | Caelid Volcanic-Scarlet Wasteland | High `Temp` + arid volcanic caldera/iron-rich `RockBasalt`/`OreHematite` ash plain |
| **Elden Ring** | Cerulean Coast | Cool coastal headland shelf + mineral-rich chalk/limestone terraces |
| **Hollow Knight** | Greenpath Acidic Lush Caverns | Shallow wet limestone cavern with karst skylights & moss/vine overgrowth |
| **Hollow Knight** | City of Tears Subterranean Rain Basin | Aquifer-ceiling cavern beneath ocean/lake table with continuous percolation rain |
| **Hollow Knight** | Crystal Peak Hollow Geodes | Metamorphic `RockQuartzite` high-pressure shear zone + hollow `GemCrystal` pockets |
| **Hollow Knight** | Fungal Wastes | High-humidity subterranean peat/silt shelves + layered giant bioluminescent fungi |
| **Ori** | Inkwater Marsh | Floodplain wetland + high `Moisture` + slow-meandering dark `SoilPeat` channels |
| **Ori** | Silent Woods | Rain-shadowed cold-temperate ash/petrified timber basin |
| **Ori** | Baur's Reach Frozen Peaks | High-altitude convergent alpine range (`Y >= SeaLevel + 150m`) + windward snowfall |
| **Ghost of Tsushima** | Golden Ginkgo & Autumn Maple Forests | Temperate mid-elevation foothills + seasonal/soil-pH leaf pigment variation |
| **Ghost of Tsushima** | Red Spider-Lily Fields | Rich `SoilHumus`/`SoilSilt` alluvial clearings adjacent to river floodplains |
| **Ghost of Tsushima** | Wind-Swept Bamboo Groves | Warm humid `BambooJungle` slopes with dense culm stands & eroded footpaths |
| **Valheim** | Black Forest | Dense cool-temperate `WoodPine` uplands over granite boulders & ore veins |
| **Valheim** | Mistlands Crag-Fog | Jagged convergent rocky spires + coastal moisture condensation mist |
| **Valheim** | Ashlands Basalt Fumaroles | Active volcanic/convergent plate boundary + cooling-joint basalt & sulfur fissures |
| **Made in Abyss** | Vertical Pressure-Tiered Abyssal Shafts | Deep karst dissolution shafts (`> 50m` drop) stacking distinct pressure/ecology strata |
| **Breath of the Wild** | Zora Travertine Cascades | Soluble `RockLimestone`/`RockDolomite` + spring gradient -> stepped tufa rimstone pools |
| **No Man's Sky** | Hex-Basalt Columns | Extrusive `RockBasalt` cooling-joint Voronoi prisms along rifts and volcanic coasts |
| **Skyrim** | Blackreach Glowing Cavern | Deep subterranean super-cavern with geode spires, waterfalls, and fungal light |

---

## 3. Physics & Natural-Law Requirements (3 Researchers' Synthesis)

### Pillar A — Plate Tectonics, Bimodal Oceans & Tall Mountain Orogeny
- Deterministic 2D jittered Voronoi plate field (`TectonicPlateField.cs`, `0 B` GC): bimodal crustal type (~46% oceanic / ~54% continental), plate velocity vectors `v_i`, boundary proximity, convergence/divergence, and leeward rain shadow.
- True bimodal ocean bathymetry: `30%–65%` ocean coverage, continental shelves (`-2..-18m`), abyssal plains (`-60..-85m` below sea level), subduction trenches (`-95..-115m`), mid-ocean ridges / volcanic island arcs.
- Vertical world scale expanded from `[16, 220]` to `[-64, 384]` (`cy = -6..24`, `Y = -96..399m`), unlocking `>= 240m` towering alpine mountain ranges above `DefaultSeaLevelY = 56`.
- **Leeward Rain Shadows:** Convergent mountain barriers attenuate `Moisture` on leeward flanks.

### Pillar B — World-Y-Anchored Lithology, Infinite Macro-Tiles & Stream Power Law
- **World-Y-Anchored Dipping Strata:** Rock layers (`Sedimentary`, `Metamorphic`, `IgneousIntrusive`) anchored to folded world-Y (independent of `surfaceY`) so hard caprock genuinely resists erosion.
- **Pooled Infinite Macro-Tile Cache (`MacroGeomorphologyTileCache.cs`):** Fixed 16-slot LRU pool (`64x64` cells, `16m` cell spacing = `1024m` tile with `768m` core + `128m` overlap apron per side), `0 B` steady-state GC after warm-up, bilinear border blending for infinite seamless terrain beyond `[-256..255]`.
- **Priority-Flood Depression Filling (Barnes 2014):** Pre-allocated binary min-heap fills pits monotonically to ocean or spillways (recording `LakeWaterY` for true spillway lakes).
- **D8 Routing & Implicit Time-Stepped Stream Power Law:**
  $$\frac{\partial z}{\partial t} = U - K(M) \cdot A^{0.5} \cdot S$$
  solved implicitly for stability, where erodibility $K(M)$ scales inversely with `MaterialRegistry.GetProperties(hostRock).ShearFracture`, plus sediment flux/deposition (`SoilSilt`/`SoilSand`).

### Pillar C — Zero-Overhead Vertical Expansion (`cy = -6..24`)
- Going from `21` vertical chunks (`-6..14`) to `31` vertical chunks (`-6..24`) would waste ~48% RAM/CPU **if** every air-only sky chunk and deep rock chunk loaded unconditionally.
- **Sparse Surface-Band Streaming (`VoxelChunkStreamer.cs`):** Using `_columnSurfaceBandMin`/`_columnSurfaceBandMax`, columns skip empty sky chunks well above the surface (`cy > colBandMax + 2 && cy > CurrentCenter.Y + 4`) and deep uncarved rock well below (`cy < colBandMin - 3 && cy < CurrentCenter.Y - 4`). Plains keep ~7–9 active chunks per column — nearly zero extra RAM or meshing cost despite a `384m` ceiling!
- **What Stops Going Even Deeper:**
  1. `VoxelWorld` `ChunkCoord` uses 32-bit ints, so coordinates technically allow millions of meters vertically; the practical limits are:
  2. **Cave & Fluid Simulation Memory** (active `FluidChunk` / `CavernRegionCarver` budgets scale with loaded vertical span).
  3. **LOD / Draw Distance & Fog** (far cliffs/trenches require matching horizon skirt depth).
  4. **Hardcoded `cy` assumptions in `MainWorld*.cs`** (e.g. `MainWorld.SimulationWorker.cs:41` checking `if (loadCoord.Y == 4)` for flora/structures — flagged as Hook Request #1 for `1 - COMMANDER`).

---

## 4. The 3 Separate Read-Only Hostile Specialist Gates (Invariant VI)

1. **`hostile-tectonic-ocean-auditor`:** Across `>= 3` seeds (`4096x4096m`): `30% <= ocean <= 65%`, max ocean depth `>= 60m` below sea level, max peak `>= 240m` above sea level, zero `220m` flat-top clamp artifacts, max 1m `|dh| <= 8.0m`, `0 B` GC, sparse surface-band sky culling active.
2. **`hostile-fluvial-erosion-auditor`:** World-Y-anchored strata independent of `surfaceY`; `>= 95%` of land cells drain monotonically via Priority-Flood; `A` strictly increases downstream; harder rock (`RockGranite`) yields steeper equilibrium slope than softer rock (`RockShale`) under equal uplift; `0 B` steady-state GC.
3. **`hostile-biome-ecology-auditor`:** Every `BiomeDefinition` field wired into Core; zero palette-only swaps; verifiable 3D structural/hydrological signatures; Law XIII Core-to-Presentation parity.

---

## 5. 7-Sprint Execution Order
- **Sprint 1 (Active):** Tectonic Plates, Bimodal Oceans, Towering Mountains (`Y = -64..384m`) & Sparse Surface-Band Streaming.
- **Sprint 2 (Active):** World-Y-Anchored Dipping Lithology & Pooled Infinite Macro-Tile Cache.
- **Sprint 3 (Active):** Priority-Flood Depression Filling & Implicit Stream Power Law Dendritic Rivers.
- **Sprint 4:** Sediment Transport, Alluvial Fans, Meanders/Oxbows & Thermal/Karst Weathering.
- **Sprint 5:** Wire Dead `BiomeDefinition` Fields & Upgrade Existing Surface Biomes (`IceSpikes`, `DfVolcanicCaldera`, `MushroomFields`, `MangroveSwamp`, `PandoraFloatingIslands`).
- **Sprint 6:** Deep Ocean & Volcanic Exotic Biomes (*Subnautica* + *Valheim* + *Elden Ring* + *NMS*).
- **Sprint 7:** True 3D Subterranean Biomes & Vertical Abyssal Shafts (*Hollow Knight* + *Made in Abyss* + *DF*).
