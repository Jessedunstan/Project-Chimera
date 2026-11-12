# Scenario 16: Dwarf Fortress In-World Smelting Foundry & Crucible Metallurgy

> **Project Chimera — Design Lab Proving Ground Dossier**  
> **Simulation Domain:** `src/Chimera.Core/Macro/Materials/` (`SmeltingThermodynamicsEngine.cs`)  
> **Presentation Scene:** `Scenes/DwarvenFoundryProvingGround.tscn`  
> **Launcher:** `Launch_DesignLab_Scenario_16_Foundry.bat`  

---

## 1. Architectural Specification & Governing Equations

Scenario 16 implements an unmanaged, discrete 60Hz chemical and thermal smelting simulation based on canonical Dwarf Fortress metallurgy and physical blast furnace kinetics.

### 1.1 Unmanaged Blast Furnace State (Law I Invariant)
Stored in `BlastFurnaceState` (`[StructLayout(LayoutKind.Sequential)]`):
- `float TemperatureKelvin`: Absolute core combustion temperature ($293.15\text{ K} \to 1,850\text{ K}$).
- `float FuelMassKg`: Bituminous Coal, Lignite, or Coke mass.
- `float OreMassKg`: Metallic iron ore (Hematite, Magnetite, Limonite).
- `float FluxMassKg`: Calcium carbonate flux (Limestone, Chalk, Dolomite, Marble).
- `float MoltenMetalMassKg`: Molten metal reservoir accumulating at bottom of crucible.
- `float MoltenSlagMassKg`: Low-density calcium silicate glassy slag floating atop molten iron.
- `float CarbonPercentage`: Dissolved carbon ($4.2\%$ Pig Iron $\to 0.8\%$ Crucible Steel).
- `float BellowsAirflowM3S`: Forced-draft airflow from leather bellows.

### 1.2 Chemical Reduction & Flux Scavenging
- **Endothermic Ore Reduction:**
  $$\text{Fe}_2\text{O}_3 + 3\text{CO} \longrightarrow 2\text{Fe} + 3\text{CO}_2$$
- **Flux Calcination & Gangue Scavenging:**
  $$\text{CaCO}_3 \overset{\Delta}{\longrightarrow} \text{CaO} + \text{CO}_2$$
  $$\text{CaO} + \text{SiO}_2 \longrightarrow \text{CaSiO}_3 \quad (\text{Glassy Slag})$$
- Without flux, silica gangue binds to iron oxide, producing ruined spongy bloom with high slag losses. With flux, calcium silicate slag separates completely and floats because:
  $$\rho_{\text{slag}} \approx 2,500\text{ kg/m}^3 \ll \rho_{\text{iron}} \approx 7,000\text{ kg/m}^3$$

### 1.3 Decarburization of Pig Iron into Crucible Steel
Forced bellows aeration burns off excess dissolved carbon:
$$\text{C}_{\text{dissolved}} + \text{O}_2 \longrightarrow \text{CO}_2$$
Dropping carbon from $4.0\%$ down to $0.4\% - 1.4\%$, transitioning the charge into authentic high-carbon Crucible Steel.

### 1.4 Anvil Plastic Deformation & Martensite Quenching
- **Austenitic Plastic State ($1,150\text{ K} - 1,450\text{ K}$):** Hammer kinetic work deforms hot steel blanks without brittle fracturing.
- **Water Quench Martensite Hardening:** Plunging $1,250\text{ K}$ steel into water flashes $1,600\times$ steam volume, transforming austenite into needle-like Martensite ($25\text{ HRC} \to 62\text{ HRC}$).
- **Law X Grindstone Sharpening:** Grinds away tip micro-voxels, reducing contact area ($50\text{ mm}^2 \to 12\text{ mm}^2$) to concentrate kinetic shear stress in `UniversalKineticStrikerEngine`.

---

## 2. Interactive 3D Proving Ground Controls

- **`[W, A, S, D]`**: Avatar Locomotion.
- **`[SPACE]`**: Jump.
- **`[Shift]`**: Sprint.
- **`[Left-Click]`**: Mine targeted voxel block with Pickaxe.
- **`[Right-Click]`**: Place selected voxel from hotbar.
- **`[1 - 5]`**: Hotbar Slot (1: Pickaxe, 2: Coal, 3: Hematite, 4: Limestone, 5: Sand).
- **`[E]`**: Pump Air Blast Bellows (pushes furnace temperature to 1,850K).
- **`[F]`**: Charge Furnace Hopper (Coal + Hematite + Limestone Flux).
- **`[T]`**: Tap Upper Slag Notch (drains liquid calcium silicate slag).
- **`[Y]`**: Tap Bottom Tap-Hole (pours molten Pig Iron / Steel into ingot molds).
- **`[V]` / `[F5]`**: Toggle Camera (Hero First-Person <-> Commander Orbit).
- **`[F12]`**: Capture Proof Screenshot.
