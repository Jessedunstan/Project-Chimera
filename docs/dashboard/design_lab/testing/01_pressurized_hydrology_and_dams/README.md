# Feature Dossier: Dwarf Fortress Pressurized Hydrology & Structural Dam Blowouts

**Module:** `src/Staging/DwarfFortress/Hydrology/`  
**Test Suite:** `src/Staging/DwarfFortress/Tests/DfPressurizedHydrologyTests.cs` (5/5 Passing)  
**Status:** Staged & Packaged for Commander Integration  
**Date:** 2026-11-04  

---

## 1. What It Does & Why It Matters
Replaces standard Minecraft-style non-conserved water with authentic physics-grounded Dwarf Fortress hydrology:
- Fluid volume is conserved and tracked discretely (0–7 depth levels per 1m³ voxel).
- Deep fluid columns generate continuous hydrostatic head pressure:
  $$P = \frac{\rho \cdot g \cdot \Delta H}{1000} \text{ (in kPa)}$$
- Water confined in conduits or shafts exerts lateral shear stress ($\sigma = P_{adjacent}$) against solid retaining walls.
- Walls evaluate stress against their material shear yield tensor (`MaterialYieldTensor.ShearYield`).
- Weak uncompacted earth dams (`MatSoilDirt`, $\tau_{yield} = 25\text{ kPa}$) **catastrophically fracture and blowout** under a 4-meter water head ($P \approx 39.24\text{ kPa}$), producing an explosive flood surge.
- Heavy granite masonry dams (`MatGranite`, $\tau_{yield} = 4,800\text{ kPa}$) easily withstand massive water pressure without breach.
- Water forced through lower openings creates upward Torricelli fountains/siphons ($V = \sqrt{2 \Delta P / \rho}$).
- High-velocity floodwaters scour channel floors, and calm pools deposit agricultural mud silt for underground Plump Helmet mushroom cultivation.

---

## 2. What It Fixes, Upgrades, or Adds
- **Fixes:** The unphysical "infinite water spring" and static indestructible walls of typical voxel sandbox games.
- **Upgrades:** Dwarf Fortress discrete fluid cellular automata into a continuous hydrostatic pressure field.
- **Adds:** The first fully simulated physical dam blowout and silt agricultural deposition system in 3D voxels.

---

## 3. Pre-Built In-Game Proving Ground Scenario
- **Environment:** Dual Dam Reservoir (7x6x7 voxels).
- **Intake Reservoir:** Enclosed 1x1 column at $(2, y, 2)$ filled with 4 meters of water ($Y = 1$ to $4$).
- **West Retaining Wall:** Built with solid `MatGranite` (withstands pressure).
- **East Retaining Wall:** Built with uncompacted `MatSoilDirt` (blows out at tick 1).
- **Outcome:** The East dirt wall breaches (`IsSolid = false`, `IsBreached = true`), releasing a flood wave across the eastern plain, while the West granite wall holds.

---

## 4. Environment Blueprint & Thumbnail
- **Configuration File:** `scenario_environment.json`
- **Thumbnail:** `thumbnail.svg`
