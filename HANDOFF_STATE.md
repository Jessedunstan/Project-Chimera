# HANDOFF_STATE.md — Hollow Earth Successor

**Archive:** Older sprint handoffs are stored in `docs/archive/`.

**From:** Hollow Earth Successor (2026-12-30)
**Target Chat:** Hollow Earth Successor (Next Session)
**Mode:** `/do-all` + Subagent-Only Pure-Dispatcher (`Model: "flash"` / `"flash_lite"`), 2-Seat Read-Only Tribunal at phase boundaries, `TEST SEED 3249654f4f44954`.

## Verified Baseline (Current Disk State)
- `dotnet build Chimera.sln --no-incremental --no-restore --nologo`: **0 Error(s)** (`26 Warning(s)`).
- `scripts/run_tests_compact.ps1 -Filter "HollowEarth|MainWorldStructureTests|SpatialAndBridgeSentinelTests"`: **33/33 passed**.
- `scripts/audit_fantasy_theme.ps1`, `scripts/audit_hardcoding_and_randomness.ps1`, `scripts/audit_physical_collisions.ps1`: **0 violations**.
- Proof captures (`--seed 3249654f4f44954 --radial-hollow-earth`): `passed=3, failed=0` on both `--capture-radial-hollow-earth-proof` and `--capture-radial-biome-proof`, `modalClear=True` on all 6 PNGs, **0 shader errors**.
- All 9 `MainWorld.RadialHollowEarth*.cs` files are strictly `< 1500` lines (`Trees.cs` = 1485, `Planetoids.cs` = 1489, `FloraFx.cs` = 1363, `MainWorld.RadialHollowEarth.cs` = 1442, `VisualMeshes.cs` = 1066, `TreeMeshes.cs` = 1195, `Proof.cs` = 707, `Harvest.cs` = 874, `PortalBridge.cs` = 524).

## Branch Roadmap Integration (`docs/architecture/BRANCH_ROADMAP_BOARD.json`)
- **Merged on `main`:** `branch_shaun_aether_storm_sails` (`AetherStormSails`, `/stormsail`) and `branch_shaun_lodestone_heat_valves` (`LodestoneHeatValves`, `/heatvalve`) wired into `MainWorld` startup, 15Hz worker, render, debug overlay, and commands.
- **Open for Shaun (`OPEN_FOR_SHAUN`):** `branch_shaun_runic_leyline_accumulators` (`RunicLeylineAccumulatorEngine.cs` / `MainWorld.RunicLeylineAccumulators.cs`) and `branch_shaun_astral_tide_chronometers` (`AstralTideChronometerEngine.cs` / `MainWorld.AstralTideChronometers.cs`).

## Priority 1 — New User Architectural & World-Gen Mandates (`/do-all`)
1. **Halve Crust Depth to Save Memory (`src/Chimera.Core/HollowEarthRadial/HollowSphereGenerator.cs`):**
   - Keep `InnerRadius` unchanged (`5000f` for 10 km, `10000f` for 20 km).
   - Halve crust thickness:
     - `CreateTenKmScale`: `OuterRadius = 5760f` (`760m` crust) -> `5380f` (`380m` crust), `ManaSeaOuterRadius = 5480f`.
     - `CreateTwentyKmScale`: `OuterRadius = 11080f` (`1080m` crust) -> `10540f` (`540m` crust), `ManaSeaOuterRadius = 10660f`.
   - Audit chunk streaming/memory/tests (`HollowEarthParityTests`) to match halved crust bounds.
2. **Full Geological Material & Rock Composition (`HollowSphereGenerator.cs` + `MaterialId.cs` + `VisualMeshes.cs`):**
   - Currently Hollow Earth only uses **6 rocks** (`RockGranite`, `RockBasalt`, `RockLimestone`, `RockSandstone`, `RockObsidian`, `RockSlade`), **3 soils** (`SoilLoam`, `SoilSand`, `SoilHumus`), **2 ores** (`OreHematite`, `OreNativeGold`), and `GemCrystal`.
   - Wire the full `MaterialId.cs` geological roster across realistic depth/biome strata: Sedimentary (`RockShale`, `RockChalk`, `RockDolomite`, `RockChert`, `RockMudstone`, `RockBituminousCoal`, `RockLignite`, `RockRockSalt`), Metamorphic (`RockMarble`, `RockQuartzite`, `RockSlate`, `RockPhyllite`, `RockSchist`, `RockGneiss`), Igneous (`RockAndesite`, `RockDacite`, `RockRhyolite`, `RockDiorite`, `RockGabbro`), Soils (`SoilClay`, `SoilSilt`, `SoilPeat`), and additional Ores/Gems, with matching shader/vertex coloration.
3. **Anti-Homogenization & Multi-Scale Terrain/Forest Variance (`HollowSphereGenerator.cs`, `RadialFloraField.cs`):**
   - Replace uniform relief frequency with macro-regional tectonic/domain-warped fields: massive wide mountains with **gradual, slow-rising slopes** to high peaks alongside rolling hills, broad plains/basins, and steep canyons.
   - Build a unified natural density/biome-microclimate field (moisture + soil fertility + slope + shelter) driving **both** terrain soil/flora and tree spacing so some forests are dense, towering multi-tier jungles while adjacent valleys/ridges transition naturally into sparse open woodlands and clearings.
4. **Deep Cavern Overhaul — Bigger Structured Tunnels, No Wiggly Micro-Pockets (`HollowSphereGenerator.cs`):**
   - Enlarge underground cavern tunnels into structured, sweeping Minecraft-like subterranean halls, chambers, and connected gallery networks.
   - Suppress tiny openings and wiggly micro-pockets below a depth threshold (`depthFromInner > threshold`), allowing small vesicular pockets **only** inside specific porous/volcanic rock strata (e.g. `RockBasalt`).
5. **Pre-Spawn Hydrological Simulation & Erosion Warmup (`MainWorld.RadialHollowEarth.cs` / `Chimera.Core`):**
   - Run an initial batch of fluid/water settling and surface erosion ticks **before** releasing the player into the world on spawn/startup (within a fast bounded warmup budget) so rivers, waterfalls, lakes, and eroded channels are already naturally settled from tick 0.

## Priority 2 — Remaining Visual Polish Items (From Final AAAA Art Director Tribunal)
1. **`radial_biome_mesa.png` (`~x=71–75%, y=26–44%`):** Eliminate the small pale-grey canyon cliff sliver visible behind the canyon gap.
2. **`radial_hollow_earth_ceiling.png` & `wall.png`:** Fix small cyan/terracotta terrain-clipping patches poking through grass (`ceiling.png` `~x=23–30%, y=70–76%`; `wall.png` `~x=64–72%, y=62–77%`) and vary `ceiling.png` vs `floor.png` camera framing if needed.
3. **Broad Green Foliage Shading (`CreateUpgradedRadialCanopyShaderMaterial` / agave/fern shaders):** Add leaf-vein normal relief + subsurface rim lighting so close-up broad green leaves match the high-detail terrain shaders.
