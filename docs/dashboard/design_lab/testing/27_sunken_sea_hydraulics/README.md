# Scenario: Cavern Layer 2 Sunken Sea Hydraulic Flow & Buoyant Silt Transport

> **Project Chimera — Design Lab Proving Ground Dossier**  
> **Simulation Domain:** `src/Chimera.Core/Macro/Hydrology/`, `src/Chimera.Core/Ecology/`  
> **Status:** Verified Active Cavern 2 Hydrology Dossier  

---

## 1. Architectural Overview & Breakthroughs
Implements authentic Dwarf Fortress subterranean lake fluid dynamics in Cavern Layer 2 (Y: 30..65):

1. **3D Hydrodynamic Current Field (`SunkenSeaHydraulicField`):**
   - Pure C# unmanaged blittable struct (`Pack = 4`) running 0-byte steady-state GC allocations.
   - Models cyclonic counter-clockwise swirl ($u_x = -dz/r \cdot v, u_z = dx/r \cdot v$), chasm drainage attraction vectors, and vertical thermal upwelling plumes ($u_y > 0$) over deep crust hydrothermal vents.
   - Dynamic flow regimes: `LaminarDrift`, `CyclonicSwirl`, `ThermalUpwelling`, `AquiferChasmDrain`.

2. **Buoyant Silt Sedimentation:**
   - Tracks mass conservation across suspended silt ($450\text{kg}$) and lake floor sedimentation ($1200\text{kg}$).
   - Flow velocity below settling velocity ($v < 0.12\text{ m/s}$) causes precipitation and deposition of `MaterialId.SoilSilt` on submerged bedrock.
   - Flow velocity above scour threshold ($v > 0.75\text{ m/s}$) erodes silt into suspension.

3. **Hydrodynamic Drag Coupling:**
   - Exposes quadratic fluid drag force $\mathbf{F}_d = \frac{1}{2} \rho v_{\text{rel}}^2 C_d A$ coupled into the 30Hz simulation of `SunkenSeaAquaticPredator` (Giant Axolotl/Cave Olm) undulation and submerged avatar locomotion.

4. **Forward+ Vulkan Presentation Proof:**
   - Visual verification screenshot: `screenshot_sunken_sea_hydraulics.png` and `thumbnail.png`.
   - Real-time reticle and command chat telemetry displaying live flow vectors and floor silt deposition.
