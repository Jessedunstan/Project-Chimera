# Scenario 06: Progressive Voxel Fracture, 10-Stage Micro-Cracking & Acoustic Impedance Feedback

## Overview
A dedicated 3D Proving Ground for Minecraft-style progressive block damage, Dwarf Fortress material yield mechanics, optical sub-surface parallax cracking shaders, directional rock spall debris particles, and acoustic strike feedback scaled by material acoustic wave speed:
$$c = \sqrt{\frac{E}{\rho}}$$

## Core Systems & Innovations

### 1. 10-Stage Progressive Cracking Shader with Sub-Surface Parallax
- **Shader:** `res://Shaders/voxel_damage_crack.gdshader`
- **Stages:** Discrete $[0..9]$ integer uniform mapped from continuous excavation progress $\in [0.0..1.0]$:
  $$\text{u\_damage\_stage} = \operatorname{clamp}(\lfloor\text{progress} \times 10.0\rfloor, 0, 9)$$
- **Optical Sub-Surface Parallax Mapping:**
  - Projects the apparent depth of fissure seams into the interior of the solid voxel based on the hero's dynamic camera view angle:
    $$\Delta UV = \vec{v}_{\text{tangent}} \times d_{\text{parallax}} \times \operatorname{mix}(0.25, 1.0, \text{stage}_{\text{norm}})$$
  - Eliminates the flat sticker artifact of traditional voxel engines, making cracks appear to be genuine physical chasms penetrating up to 8cm into the rock matrix.
- **Dual-Frequency Voronoi Fissure Network:** Coarse macro-fractures radiating from the center impact point, branching into secondary shear cleavage at stage $\ge 4$.
- **Optical Detailing:** Compressive stress-whitened chalk rim highlights surrounding a dark, shadowed crevice core.

### 2. Directional Rock Spall Particles Matching Authentic Material Albedo
- When a pickaxe or tool strikes a block, rock chips and pulverized micro-rubble are ejected in a directional cone along the surface impact normal:
  $$\vec{v}_{\text{spall}} = \vec{n}_{\text{hit}} \times v_{\text{normal}} + \vec{v}_{\text{tangent}} \times v_{\text{spread}}$$
- Colors match authentic material albedo fetched directly from `VoxelColorPalette.GetBaseColor(targetMaterial)` (e.g., charcoal Basalt, crystalline pinkish-gray Granite, creamy Limestone, obsidian jet-black).
- Particle counts scale dynamically with strike outcome:
  - Deflected elastic ping: 5 glancing sparks/chips
  - Plastic deformation: 12 to 28 chipping rock fragments
  - Catastrophic block shattering: 48 to 64 exploding debris chunks

### 3. Acoustic Strike Feedback Scaled by Wave Speed ($c = \sqrt{E / \rho}$)
- Dwarf Fortress material elasticity tensors ($E$) and solid density ($\rho$) drive longitudinal acoustic wave velocity:
  - Soil / Loam: $\approx 850\text{ m/s}$ (dull, heavy acoustic damping, $Q \approx 2.5$)
  - Limestone: $\approx 3,200\text{ m/s}$ (crisp rock strike)
  - Granite: $\approx 4,200\text{ m/s}$ (resonant bell-like stone ping)
  - Basalt: $\approx 4,900\text{ m/s}$ (dense crystalline ring)
  - Obsidian: $\approx 5,400\text{ m/s}$ (high glassy snap)
- Real-time procedural audio synthesis via `AudioStreamGeneratorPlayback` with fundamental resonance $f_0 = 280\text{ Hz} \times \sqrt{c / 4000}$, inharmonic overtones ($2.76 \times f_0$), broadband crushing noise, and material-specific exponential decay envelopes ($180 / Q$). Zero heap allocations.

## Controls
- **[LMB] Hold:** Mine / strike targeted voxel block continuously at 6 Hz
- **[RMB] Click:** Place selected hotbar material adjacent to hit face
- **[1..6]:** Select material (1: Granite, 2: Limestone, 3: Basalt, 4: Obsidian, 5: Soil/Loam, 6: Sand)
- **[TAB]:** Cycle Proving Ground Scenarios (Hydrology $\to$ Debris $\to$ Hazards $\to$ Fracture)
- **[R]:** Rebuild Mineral Quarry Amphitheater
- **[F12]:** Save instant high-resolution proof screenshot
- **[ESC]:** Toggle first-person mouse capture

## Launching
Run the 1-click batch launcher from repo root:
```cmd
Launch_DesignLab_Scenario_06_Fracture.bat
```
