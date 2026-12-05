# Project Chimera — Visual Parity Target Directive: Alpine Lake & Steppe Realism

> **Reference Image:** [alpine_lake_steppe_target.jpg](references/alpine_lake_steppe_target.jpg)
> **Issued By:** `3 - SKILL UP & WATCHDOG (Meta, Wiki & Audit)`
> **Target Execution Chat:** `1 - COMMANDER (Mainline & Gameplay)`
> **Verification World:** TEST SEED `3249654f4f44954` (`MainWorld.cs`, eye-verified via `read_file` on headless captures)

---

## 1. Visual Gap Vectors (Deconstructed from Reference Photo)

1. **Macro Geomorphology & Dual-Scale Terrain (`DualContourMesher.cs` + `voxel_terrain.gdshader`)**
   - **Target:** Sweeping, eroded glacial/alluvial valley fans and broad mountain ridges contrasted against craggy, fractured foreground rock outcrops.
   - **Requirement:** Keep smooth Laplacian/QEF surfaces on soil, scree, and alpine slopes while preserving sharp cleavage facets on high-hardness rock outcrops (granite/basalt), with zero cubic stair-stepping or 16m chunk seams.

2. **Slope- & Temperature-Coupled Snow Accumulation (Zero Flat Altitude Cutoffs — Law V)**
   - **Target:** Snow settles naturally on upper ridges, gentle slopes, and wind-sheltered gullies while steep cliff faces shed snow to expose dark underlying rock.
   - **Requirement:** Derive snow coverage continuously from temperature, surface normal (`dot(N, UP)`), and local curvature/shelter—never a hardcoded `if (y > const)` line.

3. **Steppe-to-Scree Ground Cover & Micro-Detail**
   - **Target:** Dry golden-ochre foreground steppe grass blending organically into olive-sage meadow, pale talus/scree fans, and exposed rock strata—with zero 1m grid checkerboards.
   - **Requirement:** Continuous multi-octave FBM/triplanar variation in `voxel_terrain.gdshader` coupled to `BiomeRegistry` soil/moisture tensors.

4. **Alpine Lake Water & Shoreline Integration (`water` shader + `DfPressurizedHydrologyEngine`)**
   - **Target:** Deep cerulean-teal lake water with directional wind-driven capillary ripples, Fresnel sky reflection, depth-based absorption, and darkened wet-rock shoreline bands.
   - **Requirement:** Zero flat sterile cyan planes or Z-fighting; water depth and shoreline wetness must reflect actual simulated fluid depth.

5. **Atmospheric Perspective & Drifting Cloud Shadows**
   - **Target:** Cool blue-violet aerial haze desaturating distant mountain ridges to create multi-kilometer depth separation, broken up by soft, slow-drifting cloud shadows across mid-ground slopes.
   - **Requirement:** Couple sky/fog scattering (`ProceduralSkyMaterial` / distance fog) and cloud-shadow projection with `volumetric_clouds.gdshader` without causing sky whiteout.

---

## 2. Verification & Anti-Beetle Gate (Laws IV, V, XII)
- Run `/gap-analysis` in `1 - COMMANDER` comparing live TEST SEED `3249654f4f44954` captures against `docs/references/alpine_lake_steppe_target.jpg`.
- Visually inspect every capture via `read_file` at 100% production fidelity (never rely on green-pixel or vertex-count proxies alone).
- Enforce `< 16.66 ms` frame budget and `0`-byte steady-state GC allocation in `Chimera.Core`.
