# Project Chimera — Handoff State (Hollow Earth `/do-all` `/work-overnight` Relay)

**From:** `1 - COMMANDER` (Conversation `a0509fb7-54a5-41df-aec8-5b4b9abc63e3`)  
**Target Chat:** `1 - COMMANDER (Successor)`  
**Archive Reference:** `docs/archive/` (preserved per `work-overnight` / `ContractsAndArchitectureTests` invariant)  
**Self-Cleaning Rule:** Delete or archive this file upon completing Sprints 3–5.

---

## 1. Verified Completed Work (This Session)
- **Permanent `Basis.Determinant > 0` Guard & Inside-Out Fix:**
  - Fixed all negative-determinant `Basis` transforms (`up.Cross(right)` -> `right.Cross(up)`) across `MainWorld.RadialHollowEarth.cs`, `MainWorld.RadialHollowEarth.Trees.cs`, and `MainWorld.RadialHollowEarth.Planetoids.cs`.
  - Added runtime `CheckMultiMeshRightHanded` (`mmDetOk=True` required in `--capture-radial-hollow-earth-proof`) and static test `PresentationScripts_MustNotConstructNegativeDeterminantBasis` in `HollowEarthParityTests.cs`.
- **Hollow Earth Water & Swimming Parity:**
  - Added 0-GC `RadialFluidSimulator.RecenterIfNeeded`, post-carve `SyncFromVoxelWorld`, `TryInjectWater` anywhere on the 420m sphere, `2048`-cell shimmering fluid MultiMesh, and `RadialGravityCollider` water buoyancy/swimming (`RadialCollisionFlags.InWater`) + HUD/underwater fog.
- **Sprint 1 & Sprint 2 (First Pass Implemented & Audited):**
  - `MainWorld.RadialHollowEarth.Trees.cs`: 22-pillar voxel-stepped basalt waterfall cliff + 16-boulder plunge basin rim + deep turquoise-emerald `plungeShader`.
  - `RadialFloraField.cs` & `MainWorld.RadialHollowEarth.cs`: Pole-biased flora hues (`Floor` emerald-gold, `Wall` teal-cobalt, `Ceiling` amethyst-violet) and terrain shader pole weights.
- **Verification:**
  - `dotnet build src/Chimera.Presentation.Godot/Chimera.Presentation.Godot.csproj --no-incremental --no-restore`: **0 Error(s)**.
  - `--capture-radial-hollow-earth-proof`: **`GODOT_EXIT=0`**, **`SUMMARY: passed=3, failed=0`**, **`mmDetOk=True`**, **`0` shader errors**.
  - Read-Only Tribunal: **`VERDICT: SATISFIED`**.

---

## 2. Immediate Remediation Before Sprints 3–5 (From Hostile Visual Critic `4.5/10` + 1 Test Failure)
1. **Fix Plunge Basin Rim Tilt & Gaps (`MainWorld.RadialHollowEarth.Trees.cs`):**
   - `poolOrient = isHeroCliff ? orient.Rotated(right, -0.55f) : orient` tilted the 16-boulder rim into a floating gapped ring across the waterfall! Keep the boulder rim flat on the ledge (`orient`) with contiguous overlapping blocks, and keep only the water disc gently sloped or recessed inside the stone basin.
2. **Make Ceiling Amethyst-Violet & Wall Teal-Cobalt Dominant (`MainWorld.RadialHollowEarth.Trees.cs` & `MainWorld.RadialHollowEarth.cs`):**
   - In `Trees.cs` `EvaluateCanopyTintColor`, `ColorHue01 > 0.78` (Ceiling) and `0.50..0.78` (Wall) currently still map into green-dominant ramps! Map `Ceiling` (`ColorHue01 > 0.75`) to rich **amethyst / violet / indigo** canopies and `Wall` (`0.48..0.75`) to **deep teal / cobalt**, and strengthen `w_ceil` / `w_wall` terrain albedo weights in `terrainShader` + `farShader` so the 3 poles look unmistakably distinct.
3. **Fix Pre-Existing Test Failure (`HollowEarthParityTests.cs:267`):**
   - `OverworldCoreFeatures_AreNotDisabledByRadialHollowEarthMode` asserts `"SaveRadialHollowEarthSession"` which does not exist in `MainWorld.AutoSave.cs` (which uses `SavePlayerSession()`). Wire `SaveRadialHollowEarthSession` or update the test to match the actual `MainWorld.AutoSave.cs` contract.

---

## 3. Remaining Backlog: Sprints 3–5 (`/do-all` `/work-overnight` Pure-Dispatcher Mode)
- **Sprint 3:** Chopped Radial Trees, Harvestable Bioluminescent Flora & Backpack Resource Drops
- **Sprint 4:** Radial Flying Mount Ecology, Sky-Manta Herds & Planetoid Waterfalls
- **Sprint 5:** Outer Mana Sea Breach, Abyssal Pressure Hydro-Puzzles & Cavern Crystal Boss Arena
