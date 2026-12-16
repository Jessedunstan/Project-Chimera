# Project Chimera — No Man's Sky Reference Study & Feature Adoption Bookmark Catalog

> **Document Class:** Persistent Engineering Reference, REA Synthesis & Feature Adoption Bookmark Vault  
> **Created:** 2026-12-02  
> **Reference Triggers (Verified via Live Inspection & Search):**
> - **Video 1:** *"No Man's Sky's Ocean Planets Are Terrifying."* by `Mickey TCG` (`https://www.youtube.com/watch?v=-fIM3v2VvBk`) — Deep `580u–1,205u` ocean planet dive; extreme storm swells viewed from underwater (`34.2u` depth above `581.5u` seafloor); Analysis Visor scanning pods of striped manta/stingrays; Nautilon submarine descending into near-pitch-black `262u–285u` trenches with twin volumetric cyan headlights under **Extreme Water Pressure**; glass biodome underwater base with darting silver fish & bioluminescent fauna/coral; floating Exo-Skiff riding storm swells under a double rainbow; sunken ruins & sunken freighter.
> - **Video 2:** *"Those Aren’t Mountains… They’re Waves | No Man’s Sky"* by `KingBlyTv` (`https://www.youtube.com/shorts/paSCPDNSR0Y`) — Daylight ocean planet viewed from a floating Exo-Skiff facing a **colossal, mountain-scale rogue swell** rising high above the horizon into a towering pyramidal *Interstellar* crest, framed by vivid sunlit turquoise water, bright cyan subsurface scattering, choppy foreground ripples, white crest froth, and blue-teal Rayleigh aerial haze emphasizing monumental scale.
> - **Industry Sources:** Hello Games *Worlds Part I* (v4.8) & *Worlds Part II* (v5.5) engine overhauls; Innes McKendrick GDC 2017 (*Continuous World Generation in No Man's Sky*); Grant Duncan GDC 2015 (*How I Learned to Love Procedural Art*); Martin Griffiths engine/water/lighting notes; Godot 4 Tessendorf/JONSWAP FFT & CDLOD ocean pipelines (`GodotOceanWaves`, `godot4-oceanfft`).
>
> **Status:** Bookmarked for phased evaluation & Mini Design Lab dispatch by `1 - COMMANDER`. Zero modifications made to `src/` in this research session.

---

## 1. Executive Feasibility Verdict: Can Project Chimera Do Waves, Deep Oceans, Creatures & Graphics Like No Man's Sky?

**Yes — 100% feasible in Godot 4.7.2 Mono + pure C# `Chimera.Core`, and Chimera can push deeper physically than No Man's Sky.**

### Verified Current Codebase Baseline (What Chimera Already Has vs. Exact Gaps)

| System | Verified Current State in Project Chimera | Exact Gap Blocking NMS-Grade Results |
| :--- | :--- | :--- |
| **Ocean Waves & Water Shader** | `src/Chimera.Presentation.Godot/Shaders/voxel_fluid.gdshader` has Beer-Lambert refraction, Fresnel, and magma crust, but vertex displacement is only **3.5 cm** (`wave_amplitude = 0.035`) via 3 basic sine waves. `HorizonTerrainSkirtRenderer` renders distant water as a flat plane with `0.05` normal shimmer. | No trochoidal Gerstner or FFT wave cascades, no wind/storm amplitude coupling, no crest subsurface scattering (SSS), no Jacobian foam/whitecaps, no depth shoaling, no wave-height buoyancy physics in Core, no CDLOD horizon ocean mesh. |
| **Water Body Scale & Ocean Depth** | `VoxelWorld.cs` already supports **unbounded signed negative-Y 16×16×16 chunks**. `BiomeRegistry.cs` already registers `Ocean`, `DeepOcean`, `FrozenOcean`, and `DfSunkenSea`. However, `ContinentalNoiseEngine.cs` places Sea Level at `Y = 40.0m` (vs. `WorldConfig.WaterSeaLevelY = 56`), puts the deepest `DeepOcean` knot at `Y = 16.0m` (**only 24m deep**), clamps bedrock at `Y <= 1`, and uses continentalness frequency `0.0035f` (**~300–600m inland seas**). | Need unified Sea Level, a lower-frequency tectonic ocean-basin octave (`1.5–4 km` oceans), deeper negative-Y trenches (`-150m` to `-300m` depth), and vertical oceanic biome stratification. |
| **Underwater Immersion & Optics** | `FluidImmersionPresenter.cs` renders a flat `ColorRect` alpha overlay (`WaterTint`) + breath bubble bar. `voxel_terrain.gdshader` already supports `bioluminescence_boost` and Bayer dithering. | No exponential depth-based light extinction (sunlit -> twilight -> midnight -> pitch-black abyss), no animated underwater caustics, no volumetric god rays / marine snow, no hydrostatic crush pressure physics (`P = P0 + rho * g * h`). |
| **Weather-to-Ocean Coupling** | `AtmosphericWeatherEngine.cs` already simulates 3D barometric pressure, `WindVelocity`, humidity, low-pressure fronts, and precipitation; `volumetric_clouds.gdshader` renders 3D FBM cumulus clouds with Henyey-Greenstein scattering. | `WorldRenderSnapshot.Environment` does not yet carry wind vector/storm fetch into the water surface shader or Core wave kinematics; clouds do not yet project moving shadows onto ocean swells or terrain. |
| **Creature Variety, Scale & Kinematics** | `AquaticCreatureKinematicsEngine.cs` already simulates 60Hz 0-alloc Archimedean buoyancy, viscous drag, and sinusoidal undulation on `SegmentedBodyChunk3D`. `DfBeastGenerator.cs` generates procedural titans/beasts (`8–32 m³`). `CreatureMicroVoxelSculptor.cs` sculpts micro-voxel bodies with hue-shifted ramps. However, `CreatureSpeciesCatalog.cs` currently has only **10 fixed species** (0 dedicated marine fauna), and `SegmentedCreatureVoxelRigNode.cs` still renders primitive `BoxMesh` segments (`MaxRenderSegments = 16`). | Need NMS-style **Curated Archetype Skeletons + Modular Micro-Voxel Part Grammar + Allometric Scaling (`M^0.75`)** across 5 orders of magnitude, `MultiMesh` Boids schools for tiny fauna, and aquatic species integrated into ocean depth strata and food webs. |
| **Terrain Smoothness & Horizon** | Dual Contouring with QEF minimization (`DualContourMesher`), watertight 17×17×17 stitching, Gaussian foliage splats, and `HorizonTerrainSkirtRenderer` (`±640m`) are already live. | Missing curated procedural biome color harmonies, Rayleigh/Mie aerial perspective fog, storm wetness roughness modulation, Bayer-dithered LOD crossfades, and octahedral foliage/kelp/coral impostors. |

---

## 2. Deep Architectural Blueprint: How to Achieve NMS-Grade Waves Without Breaking Chimera's Invariants

### The Core Design Challenge: Voxel Hydrology vs. 10-Meter Storm Waves
Simulating towering 6–12m storm waves across a 2 km ocean using 1m³ cellular voxel fluid updates would destroy the 16.66ms 60Hz budget and look stair-stepped. Conversely, using a purely visual disconnected water plane (like NMS) would break Chimera's Dwarf Fortress emergence (digging into the ocean floor must actually flood tunnels!).

### Sovereign Path B Solution: Dual-Tier Unified Ocean Architecture

1. **Tier 1 — Analytical / Spectral Open-Ocean Surface (`SpectralOceanField` in `Chimera.Core` + Godot Ocean Surface)**:
   - Governs open ocean bodies above/at `SeaLevelY` wherever open-sky fetch and water column depth permit wave propagation.
   - **Bathymetry & Fetch Modulation (Zero Hardcoded Borders):**
     - Wave amplitude scales smoothly with local water depth $d(x,z) = \max(0, Y_{\text{sea}} - Y_{\text{seabed}})$ and open-water fetch $F(x,z)$:
       - Underground cavern / indoor basin (`IsUnderSolidRoof` or $F < 16\text{m}$): waves attenuate to calm 2–4 cm ripples.
       - Shallow shoreline ($d < 4\text{m}$): waves steepen, slow down (shoaling dispersion $\omega^2 = g k \tanh(k d)$), break into shoreline foam, and push swash run-up.
       - Open ocean ($d > 30\text{m}, F > 200\text{m}$) during low-pressure storms from `AtmosphericWeatherEngine`: waves swell to towering 4–12m trochoidal crests!
   - **Stage A (Immediate — Shared 8-Cascade Deterministic Gerstner Field)**:
     - Pure C# unmanaged struct (`WaveSpectrumState`, `Span<GerstnerWaveComponent>`, **0-byte GC**, **<0.05ms** per 256 buoyancy queries at 60Hz).
     - Identical GLSL evaluation in `ocean_surface.gdshader` using deterministic `u_sim_time = microTickIndex / 60.0`.
     - **Why Stage A First:** Exact CPU-GPU height/normal/orbital-velocity parity with **zero GPU readback stalls**, instant player swimming/boat/leviathan wave riding, crisp peaked crests (horizontal vertex pinching), analytical Jacobian crest folding foam, and emerald backlit subsurface scattering (SSS) through wave peaks!
   - **Stage B (AAA Upgrade — Godot 4 Compute Shader 3-Cascade JONSWAP/Tessendorf FFT + CDLOD Clipmap)**:
     - GPU Compute Shaders evaluate directional JONSWAP ocean spectra (driven by `AtmosphericWeatherEngine` wind speed, direction, and fetch) across 3 seamlessly tiled cascades (`1000m` mega-swell, `120m` wind chop, `15m` capillary micro-ripples).
     - Outputs displacement + normal + Jacobian folding-foam textures sampled by a **Camera-Centered Radial CDLOD / Clipmap Ocean Mesh** spanning `2–4 km` to the horizon (replacing flat water cells in `HorizonTerrainSkirtRenderer`).
     - Core 60Hz buoyancy evaluates the top 6–8 dominant energy-carrying FFT spectral modes analytically on CPU (zero GPU stall, deterministic, tracks 95%+ of physical swell displacement).
     - **Interactive Wakes & Displacements:** Local 2D ping-pong wave-equation heightfield (`512×512` centered on camera) injects concentric ripples and wakes from wading/swimming heroes, diving leviathans, watercraft hulls, raindrop dimples, and collapsing coastal cliffs!

2. **Tier 2 — Seamless Coupling to DF Pressurized Voxel Hydrology (`DfPressurizedHydrologyEngine` / `ContinuousHydrologyEngine`)**:
   - **Breaching the Seafloor:** If a player or cave-in breaches a tunnel below `SeaLevelY` connected to an ocean voxel, the ocean boundary acts as an infinite hydrostatic pressure head ($P = \rho g (Y_{\text{sea}} - y)$), violently flooding the subterranean cavern with authentic Darcy/pressurized flow and trapping inverted U-tube siphon air pockets (Law XI).
   - **Storm Wave Overtopping:** When a crest height $Y_{\text{wave}}(x,z,t)$ exceeds a low coastal embankment or seawall, the coupler injects real water volume into coastal dry cells—creating authentic emergent coastal storm surges!

---

## 3. Master No Man's Sky Adoption Bookmark Catalog

> **Adoption Horizons:**
> - **NOW (Phase 11–12):** High-impact foundations that plug directly into existing Chimera Core & Godot pipelines.
> - **MID-TERM (Phase 13–14):** Major new biomes, creature ecosystems, vehicles, and visual pipeline upgrades.
> - **LATER (Phase 15+):** Expansive late-game exploration, deep-sea engineering, and mega-scale polish.
> - **REJECT:** NMS patterns that conflict with Project Chimera's invariants or simulation soul.

### Category A: Ocean Waves, Hydrology & Mega-Water Bodies

| ID | NMS Technique / Feature | How NMS Achieves It | Chimera Adoption Design (Core + Godot) | Horizon | Target Lane / Lab |
| :--- | :--- | :--- | :--- | :--- | :--- |
| **NMS-A1** | **Wind-Coupled Towering Storm Waves** | Weather state directly drives wave height, chop, and frequency (calm glass -> massive *Interstellar*-style swells during storms). | Drive `SpectralOceanField` wave energy, steepness, and directional spread directly from `AtmosphericWeatherEngine.WindVelocity` & `PressureHPa` via `WorldRenderSnapshot`. | **NOW** | `LAB: SpectralOceanWaves` |
| **NMS-A2** | **Trochoidal / FFT Multi-Cascade Wave Surface** | Layered directional swells + fine normal ripples + sharp peaks (Gerstner/FFT hybrid from *Light No Fire* tech). | Stage A: 8-cascade deterministic Gerstner shared CPU/GPU. Stage B: Godot 4 Compute Shader 3-cascade JONSWAP/Tessendorf FFT. | **NOW -> MID** | `LAB: SpectralOceanWaves` |
| **NMS-A3** | **Backlit Wave Crest Subsurface Scattering (SSS) & Foam** | Sunlight passing through thin wave crests glows turquoise/emerald; colliding crests & shorelines emit dynamic foam. | Compute wave crest height + Jacobian determinant ($J < 0.35$) for folding whitecaps + view-to-sun Henyey-Greenstein SSS glow in `ocean_surface.gdshader`. | **NOW** | `LAB: SpectralOceanWaves` |
| **NMS-A4** | **Horizon-Scale Ocean Mesh (CDLOD / Clipmap)** | Continuous planetary ocean plane extending seamlessly to the horizon without chunk boundaries. | Replace flat ocean quads in `HorizonTerrainSkirtRenderer` with a camera-snapped radial CDLOD ocean grid (`2–4 km` radius) sharing the exact wave shader, fading cleanly into Rayleigh sky haze. | **NOW** | `LAB: SpectralOceanWaves` |
| **NMS-A5** | **Interactive Surface Wakes, Ripples & Rain Dimples** | Ships skimming water, wading creatures, and rain droplets physically disturb the water surface with local ripples and foam wakes. | 2D ping-pong GPU wave-equation buffer (`512×512`, 64m local radius around player) stamped by swimming pawns, boats, falling rocks, leviathan breaches, and rain intensity. | **MID-TERM** | `LAB: SpectralOceanWaves` |
| **NMS-A6** | **Dynamic Buoyancy & Wave-Riding Physics** | Floating ships, exocraft, and swimming players bob, pitch, and heave physically with live wave swells. | Multi-point hull/body probe queries against `SpectralOceanField.SampleHeightAndVelocity(x, z, tick)` in `Chimera.Core` (0-alloc, 60Hz) driving `AabbVoxelCollider` & `AquaticCreatureKinematicsEngine`. | **NOW** | `LAB: SpectralOceanWaves` |
| **NMS-A7** | **Sky, Cloud & Celestial Water Reflections** | Water mirrors volumetric clouds, sunsets, starscapes, and moons dynamically. | Combine Godot SSR + analytical sky/sun specular + low-cost ray-plane reflection lookup of `volumetric_clouds.gdshader` coverage and celestial disc positions. | **MID-TERM** | `LAB: AtmosphericVisualParity` |
| **NMS-A8** | **Shoreline Shoaling & Wave Overtopping** *(Chimera Evolution)* | NMS fades foam at terrain intersections. | Attenuate wave amplitude smoothly via bathymetry depth `d`, trigger breaking surf foam at `d < 2.5m`, and inject real fluid mass into `DfPressurizedHydrologyEngine` during storm surges! | **MID-TERM** | `LAB: SpectralOceanWaves` |
| **NMS-A9** | **Mountain-Scale Rogue Waves / Soliton Swells** *(Observed in `paSCPDNSR0Y`)* | Extreme ocean worlds spawn colossal 30m–60m+ traveling peaks silhouetted in Rayleigh aerial haze like *Interstellar*'s Miller's planet. | Superpose nonlinear Korteweg–de Vries (KdV) soliton wave packets (`sech²` crest profile) on `SpectralOceanField` over deep trenches (`d > 80m`), triggered emergently by extreme cyclone fronts, subsea earthquakes (`MicroSeismicAcousticsEngine`), or giant coastal cave-ins! | **MID-TERM** | `LAB: SpectralOceanWaves` |

---

### Category B: Larger Water Bodies & Deep Abyssal Ocean Biomes

| ID | NMS Technique / Feature | How NMS Achieves It | Chimera Adoption Design (Core + Godot) | Horizon | Target Lane / Lab |
| :--- | :--- | :--- | :--- | :--- | :--- |
| **NMS-B1** | **Kilometer-Scale Ocean Basins & Sea-Level Unification** | Planetary continental noise scales create vast uninterrupted oceans separated by islands and continents. | Unify `SeaLevelY = 56m` across `WorldConfig` & `MacroGeometryVolumeGenerator`; add super-continental noise octave (`freq = 0.0004–0.0008f`) in `ContinentalNoiseEngine` producing `1.5–4 km` open oceans & archipelagos. | **NOW** | `LAB: DeepAbyssalBiomes` |
| **NMS-B2** | **Extreme Deep Ocean Trenches (200m–400m+ Depth)** | *Worlds Part II* dropped ocean floors kilometers below sea level using continuous 3D voxel/SDF density. | Lower bedrock floor (`Y = -256m` or `-384m` via unbounded `VoxelWorld` chunks) and extend `ContinentalSplineKnots` negative tail down to `Y = -220m` abyssal trenches with steep continental drop-offs. | **NOW** | `LAB: DeepAbyssalBiomes` |
| **NMS-B3** | **5-Tier Vertical Ocean Biome Stratification** | Distinct shallow coral reefs, mid-water shelves, twilight drop-offs, and pitch-black abyssal floors. | Drive continuous marine sub-biomes from `(DepthBelowSeaLevel, Temperature, HydrothermalProximity)`: Epipelagic Reef (`0–35m`), Mesopelagic Twilight (`35–100m`), Bathypelagic Midnight (`100–220m`), Abyssal Vent Trench (`220m+`), Frozen Pack-Ice Sea. | **MID-TERM** | `LAB: DeepAbyssalBiomes` |
| **NMS-B4** | **Hydrostatic Crush Pressure & Deep-Sea Survival** | Extreme water pressure in deep trenches requires reinforced Nautilon submarine or pressure-rated suit tech. | Compute real hydrostatic pressure $P = P_0 + \rho g h$ (`+101.3 kPa` per `10.3m` depth) in `FluidSubmersionState` & DF tissue/hull yield tensors! Unprotected diving triggers barotrauma, lung compression, and rapid breath depletion; craftable diving bells/submersibles resist crush based on hull alloy `ShearYieldKPa`. | **MID-TERM** | `LAB: DeepAbyssalBiomes` |
| **NMS-B5** | **Abyssal Bioluminescent Coral & Kelp Ecosystems** | Pitch-black ocean floors lit exclusively by glowing alien flora, giant kelp forests, and crystal clusters. | Extend `CavernFlora` + `VoxelSliderVector` bioluminescence for deep-sea kelp fronds (swaying with ocean currents), glowing abyssal anemones, angler bulbs, and luminous mineral nodules. | **MID-TERM** | `LAB: DeepAbyssalBiomes` |
| **NMS-B6** | **Submarine Hydrothermal Vents (Black Smokers)** | Glowing volcanic fissures, boiling mineral plumes, and extreme thermal pockets on abyssal trench floors. | Fuse existing `GeothermalGeyserEngine` + `MagmaObsidianQuenchingEngine` underwater! Superheated mineral plumes warm surrounding cold abyssal water, sustain chemosynthetic ecosystems, and deposit rich sulfide ores. | **MID-TERM** | `LAB: DeepAbyssalBiomes` |
| **NMS-B7** | **Flooded Karst Sea-Caves & Sub-Oceanic Siphons** *(Chimera Evolution)* | Underwater caves carved by 3D noise fields beneath ocean floors. | Connect `SampleKarstShaftCarve` & `DfCavernStratigraphyGenerator` beneath ocean beds—allowing brave divers/submarines to swim through underwater tunnels into air-locked subterranean crystal grottos (using authentic inverted U-tube siphon equilibrium, Law XI!). | **LATER** | `LAB: DeepAbyssalBiomes` |

---

### Category C: Massive Creature Variety, Size Ranges & Procedural Fauna

| ID | NMS Technique / Feature | How NMS Achieves It | Chimera Adoption Design (Core + Godot) | Horizon | Target Lane / Lab |
| :--- | :--- | :--- | :--- | :--- | :--- |
| **NMS-C1** | **Curated Skeletal Archetype Blueprints** | Hand-crafted biological base skeletons (quadruped, biped, hexapod, serpent/eel, ray/manta, medusa/jellyfish, crustacean, avian, leviathan) ensure believable silhouettes. | Define 10–12 pure-C# `CreatureArchetypeBlueprint` templates in `Chimera.Core.Ecology` with canonical joint hierarchies, locomotion modes (walk, climb, swim-carangiform, swim-anguilliform, jet-propulsion, glide), and anatomical sockets. | **NOW** | `LAB: ProceduralFaunaExpansion` |
| **NMS-C2** | **Modular Part-Swapping & Compatibility Grammar** | Descriptor pools snap compatible heads, jaws, fins, sails, shells, tentacles, antlers, and bioluminescent lures onto bone sockets per biome & seed. | Upgrade `CreatureMicroVoxelSculptor` from fixed species switches to a **Modular Micro-Voxel Part Library** (`HeadModule`, `TorsoModule`, `FinWingModule`, `TailModule`, `SensoryOrganModule`), assembling discrete micro-voxel anatomy with real mass conservation ($m = \sum V_i \rho_i$, Law X)! | **MID-TERM** | `LAB: ProceduralFaunaExpansion` |
| **NMS-C3** | **Allometric 5-Order-of-Magnitude Size Scaling** | Dynamic bone scaling from tiny 20cm critters to 12m+ diplodocus giants and colossal abyssal sea monsters, coupling voice pitch & gait weight. | Drive size via continuous `CreatureAllometricScale` slider (`0.05 kg` krill -> `15,000+ kg` abyssal leviathan) strictly governed by **Kleiber's Law** ($P \propto M^{0.75}$): mass automatically sets stride/tail-beat frequency, turning inertia, bite force (`UniversalKineticStrikerEngine`), caloric intake, acoustic call pitch, and wake amplitude! | **NOW** | `LAB: ProceduralFaunaExpansion` |
| **NMS-C4** | **Replace BoxMesh Creature Rigs with Micro-Voxel Articulated Rigs** | NMS skins seamless skeletal meshes with procedural skin/scale/stripe shaders. | Upgrade `SegmentedCreatureVoxelRigNode.cs` to render articulated micro-voxel bone-segment meshes (Law IV & X compliance) + procedural skin pattern/camo/bioluminescence shader uniforms driven by `VoxelChromaticCamouflageEngine` & `HypergraphGenetics`. | **NOW** | `LAB: ProceduralFaunaExpansion` |
| **NMS-C5** | **High-Density Boids Schooling (`MultiMesh` Micro-Fauna)** | Hundreds of tiny darting reef fish, glowing jellyfish swarms, and flocking sky birds create rich life density cheaply. | Implement a 0-alloc spatial-hash `BoidSchoolEngine` in `Chimera.Core.Ecology` (cohesion/alignment/separation + predator/player scatter) rendered via Godot `MultiMeshInstance3D` (1 draw call for 500–2,000 fish/birds/krill!). | **MID-TERM** | `LAB: ProceduralFaunaExpansion` |
| **NMS-C6** | **Colossal Abyssal Leviathans & Territorial Giants** | Massive shadowy silhouettes emerging from murky deep-sea darkness trigger unforgettable awe/thalassophobia. | Combine `DfBeastGenerator` + `AquaticCreatureKinematicsEngine` (12–24 segment Verlet spine) + deep-sea acoustic calls to generate rare colossal predators & gentle filter-feeding titans patrolling abyssal trenches and continental drop-offs. | **MID-TERM** | `LAB: ProceduralFaunaExpansion` |
| **NMS-C7** | **Procedural Terrain Foot-Planting & Spine-Slope IK** | Feet dynamically cast onto smooth terrain slopes and spines bend to match hill curvature. | Pair existing `VertebralSpineKinematicEngine` with 2-bone analytic leg/fin IK grounded against `VoxelWorld` surface normals so quadrupeds/crabs walk smoothly across Dual-Contoured hills and rocky seabeds without floating or clipping. | **MID-TERM** | `LAB: ProceduralFaunaExpansion` |
| **NMS-C8** | **Deep-Sea Bioluminescent Signaling & Active Camouflage** | Glowing abyssal patterns, pulsing jellyfish bells, and eerie lures in pitch-black water. | Couple `CreatureAgent` emotional/hunting state (`Fear`, `Aggression`, `Mating`, `Ambush`) to shader bioluminescent pulse frequency & octopus-style chromatic camouflage (`VoxelChromaticCamouflageEngine`). | **MID-TERM** | `LAB: ProceduralFaunaExpansion` |
| **NMS-C9** | **Creature Taming, Husbandry & Selective Breeding** | Players feed, befriend, ride, and genetically sequence companion eggs for size/color/temperament traits. | Wire RimWorld bonding + Rain World creature trust/fear memory + Chimera's existing `HypergraphGenetics` so players can tame, domesticate, ride, and selectively breed surface & aquatic mounts with real inherited genetic traits! | **LATER** | `LAB: ProceduralFaunaExpansion` |

---

### Category D: Graphics, Lighting, Atmosphere & Performance Tricks (How NMS Looks Great)

| ID | NMS Technique / Feature | How NMS Achieves It | Chimera Adoption Design (Core + Godot) | Horizon | Target Lane / Lab |
| :--- | :--- | :--- | :--- | :--- | :--- |
| **NMS-D1** | **Curated Procedural Biome Color Harmonies & LUT Grading** | Grant Duncan's GDC rule: mathematically lock sky zenith, horizon fog, sunlight, water absorption, and flora hue into curated painterly color palettes so procedural worlds never look muddy. | Add a `BiomeAtmospherePalette` descriptor per biome driving sky Rayleigh/Mie coefficients, horizon fog tint, shallow/deep water absorption colors, and subtle AgX/Filmic post-process color grading. | **NOW** | `LAB: AtmosphericVisualParity` |
| **NMS-D2** | **Physically-Based Rayleigh & Mie Atmospheric Scattering** | Horizon haze tints toward the sun (warm Mie halo) and cools away from the sun (Rayleigh blue), giving massive scale perception to distant mountains and oceans. | Upgrade `HorizonTerrainSkirtRenderer` and `voxel_terrain.gdshader` / Godot `WorldEnvironment` aerial perspective fog to sample analytic Rayleigh + Mie scattering rather than flat linear fog. | **NOW** | `LAB: AtmosphericVisualParity` |
| **NMS-D3** | **Underwater Extinction, Caustics, God Rays & Marine Snow** | *Worlds Part II* rewritten underwater pipeline: wavelength absorption with depth, dancing seabed caustics, volumetric light shafts, and floating particulates. | Replace `FluidImmersionPresenter`'s flat `ColorRect` with a depth-aware underwater post/volumetric pass: Beer-Lambert RGB extinction (red dies at 5m, green at 40m, pitch black >120m), dual-layer Voronoi caustics projected in `voxel_terrain.gdshader`, volumetric sun shafts, and GPU `GPUParticles3D` marine snow. | **NOW** | `LAB: DeepAbyssalBiomes` |
| **NMS-D4** | **Volumetric Cloud Shadows & Storm Lighting Transitions** | Rolling storm clouds darken the ground & ocean dynamically; approaching storms smoothly shift wind, fog walls, sky tint, and lighting energy. | Project `volumetric_clouds.gdshader` 2D cloud-density lookup as moving soft shadows across terrain & ocean swells; smoothly drive sun energy, ambient fill, lightning flashes, and fog density from `AtmosphericWeatherEngine`. | **NOW** | `LAB: AtmosphericVisualParity` |
| **NMS-D5** | **Wet-Surface Storm Roughness & Darkening** | Rain and ocean spray darken exposed stone/sand and turn surfaces glossy/reflective for high visual drama at near-zero cost. | Pass `u_wetness` (from rain intensity + elevation above wave crest) into `voxel_terrain.gdshader` & `VoxelSliderVector.Moisture`: darken albedo up to 35% and drop `ROUGHNESS` down to `0.15` on exposed upward surfaces, with subtle puddle specular glints! | **NOW** | `LAB: AtmosphericVisualParity` |
| **NMS-D6** | **Bayer-Dithered LOD Crossfades (Zero Pop-In)** | Screen-door dithering smoothly fades distant flora, rocks, and LOD meshes in/out instead of abrupt popping. | Reuse the exact `bayer4x4()` function already proven in `voxel_terrain.gdshader` for distance LOD cross-fading on foliage, kelp, coral, boulders, and creature LOD tiers. | **NOW** | `LAB: AtmosphericVisualParity` |
| **NMS-D7** | **Octahedral / Billboard Impostors & `MultiMesh` Flora Dressing** | Distant forests, kelp beds, and coral gardens render as ultra-cheap camera-facing impostor cards until close enough for full 3D geometry. | Complement Chimera's Gaussian foliage splats with `MultiMeshInstance3D` instanced seabed kelp, glowing coral fans, sea grass, surface wildflowers, and octahedral far-tree impostors for lush density at 60+ FPS. | **MID-TERM** | `LAB: AtmosphericVisualParity` |
| **NMS-D8** | **Foveated / Predictive Visual Detail Scaling** *(Martin Griffiths PSVR2 + Chimera Quantum Observer)* | High-frequency geometric & shading detail concentrates in focal view; distant/peripheral areas stay cheap. | Apply parallax micro-detail normals, high-tessellation ocean clipmap rings, and micro-voxel brick detailing strictly inside the near-foveal frustum while keeping far horizons ultra-light. | **MID-TERM** | `LAB: AtmosphericVisualParity` |
| **NMS-D9** | **Abyssal Volumetric Headlights & Post-Storm Optics** *(Observed in `-fIM3v2VvBk`)* | Nautilon twin cyan headlights cast bright volumetric cones through pitch-black trenches; clearing storms produce sky rainbows over rolling swells. | Add Godot volumetric `SpotLight3D` / cone scattering shaders for diving lanterns & bathyscaphe headlights in pitch-black trenches, plus analytic sky rainbow arcs when rain clears under low sun angles! | **MID-TERM** | `LAB: DeepAbyssalBiomes` |

---

### Category E: Exploration, Traversal, Crafting & Immersion Systems (General NMS Mechanics That Fit Chimera)

| ID | NMS Feature | Why It Fits Project Chimera | Chimera-Authentic Integration (Zero Sci-Fi Bloat) | Horizon |
| :--- | :--- | :--- | :--- | :--- |
| **NMS-E1** | **Analysis Visor / Naturalist Bio-Scanner & Discovery Codex** | Chimera ALREADY has `docs/dashboard/design_lab/assets/bio_scanner.bbmodel`! Procedural geology, flora, hypergraph creatures, and abyssal leviathans deserve a tactile field-study loop. | Equip the `BioScanner` / Runic Lens to scan unseen species, mineral strata, or ruins—revealing real Core simulation metrics (mass, Kleiber metabolism, trophic role, armor shear kPa, active syndromes) and logging them into a persistent **World Naturalist Codex**. | **MID-TERM** |
| **NMS-E2** | **Nautilon Submarine -> Dwarven Diving Bell / Runic Bathyscaphe & Buoyant Watercraft** | Vast oceans and 250m+ trenches need real vessels! | Build buoyant wooden/iron boats that ride `SpectralOceanField` waves, plus craftable pressurized **Dwarven Bathyscaphes / Submersibles** (runic/steam propulsion, floodable ballast tanks, spotlight beams piercing pitch-black abyss, structural hull crush depth calculated from real DF alloy yield tensors!). | **MID-TERM** |
| **NMS-E3** | **Pressurized Underwater Bases & Airlocks** | Iconic NMS/Subnautica fantasy, made 10× more authentic with Chimera's DF hydrology. | Build stone/glass underwater observatories and deep-sea mining outposts; pump interior seawater dry via DF screw pumps/valves; hull damage causes real pressurized water jets and flood emergencies! | **LATER** |
| **NMS-E4** | **Storm-Exclusive & Abyssal Extreme Resources** | NMS Storm Crystals turn lethal weather from an annoyance into thrilling high-risk expeditions. | Generate **Lightning-Fused Fulgurite**, **Abyssal Vent Sulfides**, and **Bioluminescent Trench Pearls** that only form or unlock during peak storm surges or high-pressure deep dives. | **MID-TERM** |
| **NMS-E5** | **Procedural Sunken Ruins, Shipwrecks & Ancient Monoliths** | Gives players compelling landmarks to discover across giant oceans and trenches. | Wire `ProceduralHistoricalChronicleGenerator` to spawn sunken ruins, wrecked vessels, drowned dwarven aqueducts, and carved runic obelisks on seabeds and remote islands containing real world-history lore! | **LATER** |
| **NMS-E6** | **Sub-Surface Hydro-Acoustics & Sonar** | Audio sells deep-sea terror (muffled water, creaking hulls, distant leviathan calls, sonar pings). | Route underwater sound attenuation + active submersible sonar echo pings + low-frequency leviathan vocalizations through Chimera's existing `AcousticWaveSimulation` / `CavernAcousticReverb` engines! | **MID-TERM** |
| **NMS-E7** | **Seamless Photo / Cinematic Free-Cam & Telemetry Inspector** | NMS Photo Mode lets players frame stunning waves, creatures, and vistas (and doubles as an awesome playtest/debug tool). | Add a clean pause-time free camera mode (accessible from `[Tab]` menu, never polluting WASD/V gameplay keys per Law VIII) with optional DOF, sun-angle preview (creative mode), and screenshot capture. | **LATER** |

---

### Category F: No Man's Sky Anti-Patterns to EXPLICITLY REJECT

To preserve Project Chimera's unbreakable laws and Dwarf Fortress / RimWorld / Rain World simulation depth, **DO NOT adopt**:
1. **Purely Cosmetic / Weightless Fauna:** NMS creatures lack internal organs, real food webs, or physical tissue combat. Chimera creatures MUST obey Kleiber's Law, Rain World trophic food webs, and DF tissue/anatomy yield tensors.
2. **Disconnected Static Ocean Planes (No Flooding):** In NMS, digging right beside the ocean hits a static water plane that never dynamically rushes into your tunnel. In Chimera, ocean boundaries MUST couple to `DfPressurizedHydrologyEngine` so breaching a subsea tunnel causes real flooding and U-tube siphon mechanics.
3. **Tedious Micro-Recharge Survival Bars:** NMS's constant "recharge Hazard Protection / Life Support / Launch Thruster with sodium/oxygen every 2 minutes" creates grindy busywork. Chimera should use authentic DF/RimWorld gear durability, air tanks/ballast engineering, shelter warmth, and colony logistics.
4. **Sci-Fi Space-Sim Scope Creep:** Do not dilute Chimera's grounded 3D voxel sandbox world into starship dogfights or multi-planet loading warps; apply NMS's *planetary/ocean/creature/graphics engineering* to make Chimera's single continuous infinite world breathtaking from sky islands (`Y = +210m`) down to abyssal trenches (`Y = -250m`) and magma caverns!

---

## 4. Reserved `SliderId` Expansion Block (`1140–1151` — Registered in `SliderId.cs` & `SliderDefinition.cs`)

| SliderId | Constant Name | Physical Domain & Continuous Range |
| :--- | :--- | :--- |
| `1140` | `OceanWindFetchKm` | Open-water fetch distance ($0.01\text{–}50.0\text{ km}$) controlling wave buildup energy |
| `1141` | `OceanWaveSteepness` | Trochoidal Gerstner/FFT steepness ($0.0\text{–}0.90$) controlling sharp crests & foam breaking |
| `1142` | `OceanSwellAmplitude` | Weather-coupled macro swell multiplier ($0.0\text{–}12.0\text{ m}$) |
| `1143` | `OceanRogueSolitonIntensity` | Nonlinear KdV rogue soliton wave packet amplitude ($0.0\text{–}1.0$) |
| `1144` | `OceanShoreShoalingFactor` | Depth-attenuation & breaking-surf intensity ($0.0\text{–}2.0$) |
| `1145` | `AbyssalLightExtinctionK` | Beer-Lambert underwater attenuation coefficient ($0.01\text{–}0.25\text{ m}^{-1}$) |
| `1146` | `HydrostaticCrushTolerance` | Hull/tissue pressure yield scaling ($0.1\text{–}50.0\text{ MPa}$) |
| `1147` | `MarineBioluminescenceDensity` | Deep-sea flora & fauna luminous flux scaling ($0.0\text{–}5.0$) |
| `1148` | `CreatureAllometricScale` | Continuous body-mass/stature scalar ($0.1\text{–}25.0$) driving Kleiber's Law metabolism & gait |
| `1149` | `CreatureMorphologyVariance` | Procedural part-proportion & limb-ratio divergence ($0.0\text{–}1.0$) |
| `1150` | `CreatureTendonElasticity` | Tendon spring elasticity multiplier ($0.1\text{–}5.0$) |
| `1151` | `CreatureDecapitationShearMultiplier` | Anatomical sever/decapitation shear yield multiplier ($0.05\text{–}5.0$) |

---

## 5. Recommended Sequenced Mini Design Lab Roadmap (Ready for `1 - COMMANDER` Dispatch)

Per `AGENTS.md` §1 & §4 (*Mini Design Lab Proving Ground Sprints Mandate*), each major visual/physical pillar should be proven on authentic infinite Seed `1337UL` terrain in an isolated Mini Design Lab before mainline ingestion:

1. **`LAB: SpectralOceanWaves`** *(Highest Immediate Excitement + Foundation)*
   - Core: `SpectralOceanField` (8-cascade deterministic Gerstner, 0-alloc, bathymetry depth damping, wind coupling from `AtmosphericWeatherEngine`, multi-point buoyancy queries).
   - Presentation: Upgraded `ocean_surface.gdshader` (trochoidal crests, backlit SSS emerald glow, Jacobian folding whitecaps, shoreline foam) + camera-snapped radial CDLOD horizon ocean mesh.
   - Verification: 0-byte GC benchmark, deterministic wave-height parity test, storm-vs-calm visual eye-verification screenshots.
2. **`LAB: DeepAbyssalBiomes`** *(Unlocks True Giant Oceans & Thalassophobia Depth)*
   - Core: Sea-level unification (`56m`), multi-scale tectonic ocean basins (`1.5–4 km`), negative-Y abyssal trenches down to `-220m`, hydrostatic pressure physics in `FluidSubmersionState`, underwater hydrothermal vents (`GeothermalGeyserEngine` fusion).
   - Presentation: Depth-driven Beer-Lambert underwater extinction, animated Voronoi seabed caustics, volumetric sun shafts, marine snow particles, bioluminescent abyssal flora.
3. **`LAB: ProceduralFaunaExpansion`** *(Huge Variety & Massive Size Ranges)*
   - Core: 10–12 `CreatureArchetypeBlueprint` skeletons, modular micro-voxel part grammar, Kleiber's Law 5-order-of-magnitude allometric scaling, 0-alloc `BoidSchoolEngine`, aquatic & abyssal leviathan species catalog expansion.
   - Presentation: Micro-voxel articulated rigs (retiring `BoxMesh` segments in `SegmentedCreatureVoxelRigNode`), `MultiMesh` fish/bird schools, dynamic bioluminescent/camouflage shader uniforms.
4. **`LAB: AtmosphericVisualParity`** *(NMS-Grade Graphics Across Every Biome)*
   - Presentation: Curated `BiomeAtmospherePalette` harmonies, Rayleigh/Mie aerial perspective, volumetric cloud shadows scrolling across terrain & waves, storm wetness roughness darkening, Bayer-dithered LOD crossfading, octahedral foliage/kelp impostors.
