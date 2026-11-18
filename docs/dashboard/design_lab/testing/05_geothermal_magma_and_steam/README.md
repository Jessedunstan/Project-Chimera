# Scenario 05: Dwarf Fortress Geothermal Magma Thermodynamics & Hydrothermal Steam Explosions

> **Project Chimera — Design Lab Proving Ground Dossier**  
> **Simulation Domain:** `src/Staging/DwarfFortress/Thermal/`  
> **Presentation Scene:** `Scenes/MagmaSteamProvingGround.tscn`  
> **Launcher:** `Launch_DesignLab_Scenario_05_Magma.bat`  

---

## 1. Architectural Specification & Governing Equations

Scenario 05 implements an unmanaged, discrete 60Hz thermodynamic engine modeling multi-phase geothermal heat diffusion, buoyant fluid convection, and violent hydrothermal flash-steam explosions based on Dwarf Fortress Urist physics and geological thermodynamics.

### 1.1 Unmanaged Thermal State Struct (Law I Invariant)
All simulation cells are stored in `VoxelThermalState` (`[StructLayout(LayoutKind.Sequential, Pack = 4)]`, 16 bytes):
- `float TemperatureKelvin`: Absolute temperature in Kelvin ($0\text{ K} = -273.15^\circ\text{C}$, $1,350\text{ K} = \text{Magma}$).
- `float HeatCapacity`: Specific heat capacity $J / (\text{kg}\cdot\text{K})$.
- `float ThermalConductivity`: Thermal conduction coefficient $W / (\text{m}\cdot\text{K})$.
- `ushort PhaseStateFlags`: Bitfield flags (`PhaseSolid`, `PhaseLiquid`, `PhaseGas`, `PhaseSuperheated`, `PhaseQuenched`, `PhaseActiveConvection`).
- `MaterialId Material`: Strongly-typed 16-bit Dwarf Fortress material identifier.

### 1.2 3D Fourier Heat Conduction & Buoyant Convection
Thermal energy spreads deterministically across 6-connectivity neighbor stencils via Fourier's Law:
$$\frac{dQ}{dt} = -k_{\text{eff}} \nabla^2 T, \quad k_{\text{eff}} = \frac{2 k_1 k_2}{k_1 + k_2}$$

In liquid magma columns, buoyant thermal advection rapidly transfers heat upward against gravity:
$$\Phi_{\text{convection}} = C_{\text{rate}} \cdot (T_{\text{lower}} - T_{\text{upper}}) \cdot \Delta t \quad (T_{\text{lower}} > T_{\text{upper}})$$
This produces authentic volcanic conduit circulation where caldera pool surfaces remain continuously boiling without artificial constant-heat cheat hacks.

### 1.3 Hydrothermal Flash-Steam & Obsidian Quenching
When 0-7 liquid water contacts a magma voxel ($T > 1,100\text{ K}$):
1. **Flash Vaporization:** Water flashes instantaneously to high-pressure steam at a $1,600\times$ volume expansion ratio ($1\text{m}^3$ water $\to 1,600\text{m}^3$ steam).
2. **Obsidian Crust Formation:** Contact face instantly quenches into solid `MaterialId.RockObsidian` ($T \approx 820\text{ K}$), absorbing $2.26\text{ MJ/kg}$ in latent heat of vaporization.
3. **Pneumatic Kinetic Impulse:** A localized steam blast shockwave surges upwards ($1.2\text{ to }2.5\text{ MPa}$), shattering adjacent brittle rock overhangs and emitting kinetic steam vectors.

---

## 2. Interactive 3D Proving Ground Scenario

The proving ground drops the player directly into a real-seed (`seed: 1337UL`) subterranean basalt caldera:
- **Magma Pool ($Y = 15$):** $7 \times 7$ boiling magma pool at $1,350\text{ K}$ enclosed within basalt bedrock.
- **Elevated Reservoir ($Y = 19..23$):** Overhead granite water cistern separated by a breakable 2-block granite sluice gate.
- **Brittle Overhang ($Y = 21$):** Basalt rock overhang positioned directly above the contact zone.
- **Observation Overlook ($Y = 22$):** Elevated granite viewing platform with 100% line of sight across the entire caldera.

### In-Game Controls & Features (Law VIII, IX & X Compliant)
- **`[WASD]`**: Avatar walk / sprint (`[Shift]`).
- **`[SPACE]`**: Strictly JUMP (Locomotion Jump Kinematics; zero debug bindings).
- **`[Left-Click]`**: Tool strike / mine targeted block with embodied 3D pickaxe (Law IX). Mining the granite barrier breach blocks releases the reservoir water cascade in-world!
- **`[Right-Click]`**: Place selected material from hotbar (Water bucket pours water; Magma crucible pours 1,350K magma; Blocks place granite/basalt/obsidian).
- **`[1 - 9 / Mouse Wheel]`**: Tactile 9-slot Hotbar HUD (`TactileHotbarHud.cs`) with 32x32 pixel-art tool icons (`PixelArtToolIconGenerator.cs`).
- **`[T]` / `[/]`**: Minecraft-Style Categorized Command Chat (`MinecraftCommandChat.cs`) routing simulation overrides (`/breach`, `/steam`, `/quench`, `/slowmo`, `/pause`, `/step`, `/reset`, `/tp`, `/seed`).
- **`[S]`**: Toggle Slow-Motion mode (0.2x speed) for high-fidelity physical observation of fluid pouring and obsidian quenching.
- **`[.]`**: Single-step simulation tick forward by 1 tick (when paused).
- **`[P]`**: Pause / Resume continuous geothermal & hydrology simulation.
- **`[F3]`**: Toggle comprehensive Minecraft-style F3 Diagnostic HUD with real-time FPS, frametime ms, coordinates, block targeting, water/magma volumes, and seismic trauma.
- **`[V]`**: Swap between Hero First-Person view (with embodied arm & tool) and Commander Orbit perspective.
- **`[R]`**: Rebuild caldera, magma pool & granite sluice barrier.
- **`[F12]`**: Capture proof screenshot to testing dossier.
- **`[ESC]`**: Release / recapture mouse cursor.

### 2.1 Coupled Physical Subsystems
1. **Acoustic Shockwave & Seismic Trauma (`GroundVibrationPhysicsEngine`):**
   - High-pressure hydrothermal steam explosions (2,239.6 kPa) generate authoritative `GroundVibrationPulse` records radiating through subterranean bedrock.
   - Proximity-based camera seismic trauma introduces visceral screen rumbles and discharges high-velocity rock spall fragment particles.
2. **Physiological Immersion Hazards (`FluidSubmersionState`):**
   - Head submersion in water drains standard 15.0-second breath capacity with animated on-screen bubble gauge (`🫧 Breath: [●●●●●●●○○○]`).
   - Stepping into 1,350K magma immediately triggers continuous thermal burn alerts and damage escalation.

---

## 3. Automated Proof Harvester

Run the automated in-game proof harvester script to capture multi-stage verification screenshots:
```powershell
powershell -ExecutionPolicy Bypass -File scripts/run_magma_steam_proof.ps1
```
This script executes Godot with `--capture-proof-and-exit`, captures `screenshot_magma_caldera.png` (initial caldera state) and `screenshot_steam_explosion.png` (post-rupture steam blast and obsidian crust), verifies proof artifacts on disk, and exits cleanly.
