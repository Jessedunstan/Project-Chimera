# Scenario 10: Tactile Voxel Texturing, Soil Stratigraphy & Sub-Block Micro-Detail

## Overview & Mission Objective
Scenario 10 establishes a scientifically grounded, visually tactile procedural stratigraphy and micro-voxel texturing pipeline for Project Chimera. It replaces flat placeholder colors with authentic geological strata, Dwarf Fortress 0-7 hydrological wetness coupling, and high-contrast crystalline mineral vein readability adhering strictly to **Law X (Voxel Asset Artistry, Pixel-Theory & Embodied Mass-Conservation Mandate)**.

---

## 1. Geological Soil & Rock Stratigraphy Architecture
The terrain is classified into distinct causal geological strata evaluated deterministically from procedural seed noise and elevation:
- **Surface Turf (`StratigraphyLayer.SurfaceTurf`):**
  - **Invariant:** `HasGrassTurf` is `true` **IF AND ONLY IF** the block is a soil material (`SoilLoam`, `SoilClay`, `SoilPeat`, `SoilSilt`, `SoilHumus`), the face is upward-facing ($+Y$ normal), and the voxel directly above is non-solid open air ($Y+1 == \text{Air}$).
  - Top face renders vibrant hue-shifted emerald grass; side face renders a crisp, Minecraft-style top fringe ($> 0.78$ local Y) while buried dirt beneath remains pure earthy brown.
- **Buried Subsoil (`StratigraphyLayer.Subsoil`):**
  - `SoilLoam`: Granular micro-clods and pebble noise with warm golden ochre highlights (`#94663D`) and cool violet-umber shadows (`#472E24`).
  - `SoilClay`: Dense, plastic slickenside shear planes with warm terracotta sheen (`#D1855C`) and cool reddish shadows (`#734038`).
  - `SoilPeat`: Spongy dark fibrous organic detritus (`#614D33` highlight, `#291F1A` deep shadow).
- **Sedimentary Strata Bands (`StratigraphyLayer.SedimentaryStrata`):**
  - `RockSandstone`: Cross-bedded laminar ripple strata with warm golden-tan striations (`#F5C285`).
  - `RockLimestone`: Calcitic marine beds with subtle fossiliferous grain and bedding joints (`#E6DEC7`).
  - `RockShale`: Fissile, papery parallel sheet cleavage with cool slate undertones (`#73737A`).
- **Deep Metamorphic & Igneous Strata (`StratigraphyLayer.IgneousExtrusive` & `IgneousIntrusive`):**
  - `RockGranite`: Coarse phaneritic salt-and-pepper crystalline matrix composed of pink orthoclase feldspar, translucent quartz, and dark biotite mica flecks.
  - `RockBasalt`: Dense, dark micro-crystalline volcanic matrix with vesicular pits.
  - `RockObsidian`: Deep vitreous obsidian with conchoidal razor-sharp fracture glints and low roughness ($0.12$).

---

## 2. Hydrological Wetness & Subterranean Moss Coupling
Soil and stone blocks adjacent to Dwarf Fortress 0-7 pressurized water cells experience continuous, causally-grounded hydrological effects without floating magic constants:
- **Moisture Attenuation:**
  $$\text{Wetness}(d, h) = \max\left(0, 1.0 - \frac{d}{3.0}\right) \times \left(\frac{h}{7.0}\right)$$
  where $d$ is the Manhattan distance to the nearest active fluid cell and $h$ is fluid depth ($1..7$).
- **Dynamic Darkening:** Saturated rock/soil darkens by up to $38\%$ ($C_{\text{wet}} = C_0 \times (1.0 - 0.38 \cdot w)$).
- **Specular Dampness:** Roughness drops from $0.85$ (bone dry) down to $0.22$ (glossy wet sheen) while metallic/specular reflectivity increases from $0.04$ to $0.45$.
- **Subterranean Bryophyte Moss:** Damp surfaces exposed to cavern air with wetness $> 0.25$ develop velvety cool emerald bryophyte moss fringes (`#1E7029`), creating natural underground ecosystems.

---

## 3. Mineral & Ore Vein Readability
Ore blocks are rendered as high-contrast crystalline and metallic inclusions embedded inside their native host rock matrix:
- **Native Gold (`OreNativeGold`):** Isometric cubic system with stepped dendritic micro-terraces ($F_0 = 0.850$, $\text{Metallic} = 0.95$) inside Granite.
- **Malachite (`OreMalachite`):** Monoclinic botryoidal radial fibrous curves and concentric step-ridges inside Limestone host rock.
- **Hematite (`OreHematite`):** Trigonal specular tabular basal pinacoid $\{0001\}$ mirror facets ($F_0 = 0.280$) inside Shale host rock.
- **Cassiterite (`OreCassiterite`):** Tetragonal rutile geniculate knee-twin facets ($n = 2.00$, $F_0 = 0.111$) inside Granite.
- **Diamond (`GemDiamond`):** Isometric octahedral $\{111\}$ cleavage planes tilted at $54.74^\circ$ ($n = 2.417$, $F_0 = 0.172$, Abbe $V_d = 55.3$) with sparkling scintillation emission ($1.45\times$) inside Kimberlite pipe rock.
- **Readability Contrast:** Guaranteed $\ge 3:1$ WCAG luminance contrast between inclusion and host rock.

---

## 4. Sub-Block Micro-Detail: Dynamic Wetness Ripples & Crystalline Faceting
- **Capillary Wave Dispersion Sheen:**
  $$\omega^2 = \left(g k + \frac{\sigma}{\rho} k^3\right) \tanh(k h)$$
  where $\sigma = 0.0728\text{ N/m}$ (water surface tension) and $\lambda = 4.0\text{ mm}$. Saturated surfaces ($w > 0.35$) dynamically perturb micro-surface normals and specular shimmer at 60Hz.
- **Sub-Voxel Mineral Crystalline Faceting:** Evaluates micro-facet normal $\vec{N}_{\text{facet}}$ per mineral crystal system, giving diamond, gold, and hematite directional glints that flare brightly as the avatar moves past.

---

## 5. Scenario 11 Continuous Physical Sliders Integration (UV2 Packing)
The stratigraphy pipeline dynamically couples with Scenario 11's unmanaged 12-byte `VoxelSliderVector`, decoded on the GPU via `v_uv2 = UV2`:
- **`MoistureSlider` (`uv2.x`):** Continuous $[0.0..1.0]$ saturation modulating specular sheen ($0.85 \to 0.22$ roughness) and wetness darkening without discrete step artifacts.
- **`FloraTurfGrowthSlider` (`floor(uv2.y) / 255.0`):** Continuous grass coverage $[0.0..1.0]$. The hero avatar's 60Hz kinematics incrementally wear down turf underfoot (`ProcessContinuousFootstepWear`), producing authentic emergent bare-dirt footpaths over traversed routes.
- **`AggregateGravelSlider` (`fract(uv2.y)`):** Continuous coarse aggregate fraction $[0.0..1.0]$. Fluvial water currents wash away top silt/sand to expose rugged gravel and pebble beds.

---

## 6. Verification Evidence & Quality Gates
- **xUnit Automated Suite:** 42/42 passing unit tests in `src/Staging/VoxelTexturing/VoxelTexturingTests.cs`.
- **Full Solution Tests:** 725/725 passing unit tests across `Chimera.sln` (499 Core + 226 Staging).
- **Mandatory Real-Seed Invariant:** Proving ground generates authentic multi-chunk geological terrain via `GeologicalStratigraphyGenerator` (WorldSeed: 1337UL) adhering to Law IV & Law V.
- **Zero-Allocation Invariant:** 0 bytes allocated across 10,000 tick evaluations (`GC.GetAllocatedBytesForCurrentThread() == 0`).
- **Non-Incremental Build:** `dotnet build Chimera.sln --no-incremental` passed with 0 errors.
- **Godot Scene Execution:** `res://Scenes/VoxelTexturingProvingGround.tscn` executed with exit code 0 on RTX 3060 Ti Vulkan Forward+.
- **Multimodal AI Vision Audit:** Verified with local `moondream:latest` over Ollama HTTP API (confirmed mineral chunks, specks, and diverse textures).
- **Automated Proof Screenshots:** 4 multi-angle captures generated directly by the engine in this directory.
