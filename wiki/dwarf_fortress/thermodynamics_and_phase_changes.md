# Atmospheric & Subterranean Thermodynamics
**Project Chimera — Living Sub-Wiki**  
**Category:** Dwarf Fortress Simulation | Thermodynamics  
**Source Implementation:** [`src/Staging/DwarfFortress/Thermodynamics/`](../../src/Staging/DwarfFortress/Thermodynamics/)

---

## 1. The Degrees Urist Temperature Scale

Dwarf Fortress utilizes an internal integer temperature scale colloquially termed **Degrees Urist ($\text{U}$)**. The scale is anchored to water's phase change points:

```mermaid
flowchart LR
    Cold["Absolute Zero<br>0 U (-273.15 C)"] --> Freezing["Water Freezing Point<br>10,000 U (0.0 C)"]
    Freezing --> Room["Room Temperature<br>10,080 U (21.1 C)"]
    Room --> Body["Creature Body Temp<br>10,180 U (36.7 C)"]
    Body --> Boiling["Water Boiling Point<br>10,212 U (100.0 C)"]
    Boiling --> Magma["Molten Magma Sea<br>12,000 U (1,111.1 C)"]
    Magma --> Adamantine["Adamantine Melting Point<br>25,000 U (8,333.3 C)"]
```

### 1.1 Mathematical Conversion Formulas
Conversion between Degrees Urist ($\text{U}$) and Kelvin ($\text{K}$):
$$T_K = \frac{T_U - 10000}{1.8} + 273.15$$
$$T_U = 10000 + (T_K - 273.15) \times 1.8$$

Conversion between Degrees Urist ($\text{U}$) and Celsius ($^\circ\text{C}$):
$$T_C = \frac{T_U - 10000}{1.8}$$
$$T_U = 10000 + (T_C \times 1.8)$$

---

## 2. Geothermal Depth Gradient

In Dwarf Fortress world generation, subterranean rock temperatures rise as miners descend closer to the mantle and the Magma Sea.

Project Chimera models this as a continuous geothermal gradient function:
$$T_{\text{ambient}}(y) = T_{\text{surface}} + \Gamma \cdot \max(0, y_{\text{surface}} - y)$$
where:
- $y_{\text{surface}}$ is the surface elevation (typically $64\text{m} - 140\text{m}$).
- $T_{\text{surface}}$ is ambient surface air temperature (baseline $10,080\text{ U} \approx 21.1^\circ\text{C}$).
- $\Gamma$ is the geothermal lapse rate (baseline $15.0\text{ Urist/meter} \approx 8.3^\circ\text{C/meter}$ in volcanically active crust, reaching $12,000\text{ U}$ at the Magma Sea).

---

## 3. 3D Fourier Heat Conduction

Thermal energy conducts between adjacent voxel faces via **Fourier's Law of Thermal Conduction**:
$$\frac{dQ}{dt} = -k_{\text{eff}} \cdot A \cdot \frac{\Delta T}{\Delta x}$$

### 3.1 Harmonic Mean of Thermal Conductivity
Because adjacent voxels may be made of vastly different materials (e.g. Copper metal $k \approx 400\text{ W/m}\cdot\text{K}$ touching Sandstone rock $k \approx 1.5\text{ W/m}\cdot\text{K}$), the interface conductivity $k_{\text{eff}}$ is computed as the **harmonic mean**:
$$k_{\text{eff}} = \frac{2 \cdot k_1 \cdot k_2}{k_1 + k_2}$$

### 3.2 Temperature Delta Update
The resulting temperature change over discrete timestep $\Delta t$ is:
$$\Delta T = \frac{\sum Q_{\text{neighbors}} \cdot \Delta t}{c_p \cdot m_{\text{voxel}}}$$
where $c_p$ is specific heat capacity ($\text{J/kg}\cdot\text{K}$) and $m_{\text{voxel}}$ is the solid mass of the voxel block.

---

## 4. Phase Transitions & Flammability

At every discrete thermodynamic step, cell temperatures are evaluated against material phase thresholds:

```mermaid
stateDiagram-v2
    [*] --> Solid
    Solid --> Liquid: Temperature >= MeltingPointK
    Liquid --> Solid: Temperature < MeltingPointK
    Liquid --> Gas: Temperature >= BoilingPointK
    Gas --> Liquid: Temperature < BoilingPointK
    Solid --> Burning: Temperature >= IgnitePointK (if IsFlammable)
    Burning --> Ash: Fuel Exhausted
```

1. **Ice / Water / Steam Transitions:**
   - At $T \ge 10,000\text{ U}$, Solid Ice absorbs latent heat and melts to Water.
   - At $T \ge 10,212\text{ U}$, Water vaporizes into Steam gas, creating high pressure.
   - At $T < 10,000\text{ U}$, surface water flash-freezes into Solid Ice (encasing any swimming creatures).
2. **Magma / Obsidian Solidification:**
   - Magma at $12,000\text{ U}$ cools into solid rock (Basalt / Obsidian) when chilled below $11,500\text{ U}$.
3. **Combustion & Fire Propagation:**
   - Flammable materials (wood, coal, peat, cloth, fat) ignite into fire when $T \ge \text{IgnitePointK}$.
   - Burning tiles emit smoke and high thermal radiant flux into adjacent cells.

---

## 5. Continuous Slider Hooks

- `GeothermalGradientSliderId` ($259$): Scales geothermal temperature gradient from $0.5\times$ to $2.0\times$.
- `AtmosphericConductionSliderId` ($264$): Adjusts speed of ambient air heat dissipation ($0.2\times$ to $2.2\times$).
- `FireSpreadRateSliderId`: Governs thermal radiant ignition probability.

---

## 6. Deep Cavern Geothermal Steam Vent Kinetics & Pressure-Wheel Power (Scenario 40)

Located in [`src/Chimera.Core/Macro/Mechanisms/GeothermalSteamVentEngine.cs`](../../src/Chimera.Core/Macro/Mechanisms/GeothermalSteamVentEngine.cs):
- **Choked Supersonic Nozzle Flow:** Models choked thermodynamic steam expansion across volcanic rock nozzles:
  $$v_{\text{jet}} = \sqrt{\frac{2 \gamma}{\gamma - 1} R T_0 \left(1 - \left(\frac{P_a}{P_0}\right)^{\frac{\gamma-1}{\gamma}}\right)}$$
  Reaching choked supersonic jet velocities ($v_{\text{jet}} \approx 543\text{ m/s}$) when pressure exceeds the critical pressure ratio ($P_{\text{chamber}} > 1.89 \cdot P_{\text{ambient}}$).
- **Automatic Pop-Action Pressure Relief Valve:** Safety valve automatically trips open at $2,000\text{ kPa}$ chamber pressure, venting excess steam to prevent catastrophic geothermal cavern wall rupture.
- **Impulse Steam Pressure-Wheel Power Conversion:**
  $$P_{\text{shaft}} = \dot{m} \cdot v_{\text{jet}} \cdot u_{\text{blade}} \cdot (1 - \cos\beta) \cdot \eta_{\text{wheel}}$$
  Generating continuous mechanical power ($1,897.6\text{ kW}$ at $1,728\text{ RPM}$) injected directly into Dwarven machine power grids.
- **Zero-Allocation Blittable Struct:** State is stored in an unmanaged 44-byte struct (`GeothermalSteamVentState`, Pack = 4) with zero steady-state GC allocations across 60Hz discrete ticks.

---

## 7. Thermodynamic Magma Solidification & Obsidian Glass Quenching (Scenario 37)

Located in [`src/Staging/MagmaObsidianQuenching/MagmaObsidianQuenchingEngine.cs`](../../src/Staging/MagmaObsidianQuenching/MagmaObsidianQuenchingEngine.cs):
- **Thermodynamic Contact & Flash Steam Phase Change:** Evaluates boiling convective heat flux ($h = 15,000\text{ W/(m}^2\cdot\text{K)}$) and latent heat of vaporization ($L_v = 2.26\text{ MJ/kg}$) during violent molten magma ($T_{\text{magma}} \approx 1,473\text{ K}$) and pressurized water ($T_{\text{water}} \approx 293\text{ K}$) contact. Generates explosive $1:1600$ volumetric steam vapor expansion ($V_{\text{vapor}} = 1600 \cdot V_{\text{liquid}}$) and rapid thermal equilibration.
- **Glass Transition Kinetics & Vitrification Gradient:**
  $$\frac{dT}{dt} = \frac{h \cdot A \cdot (T_{\text{magma}} - T_{\text{water}})}{\rho \cdot c_p \cdot V}$$
  - **Amorphous Volcanic Glass (Obsidian):** When the instantaneous quench cooling rate $\frac{dT}{dt} \ge 45\text{ K/s}$, molten silicate freezes before mineral crystallization can occur, vitrifying into amorphous volcanic glass (`MaterialId.RockObsidian`) with extreme atomic-scale conchoidal fracture sharpness ($r_{\text{tip}} \approx 3.0\text{ to }10.0\text{ nm}$).
  - **Crystalline Igneous Rock (Basalt):** When the cooling rate is slow ($\frac{dT}{dt} < 45\text{ K/s}$), mineral nucleation and grain growth proceed, yielding dense crystalline basalt (`MaterialId.RockBasalt`) with standard blunt fracture edges ($r_{\text{tip}} \approx 500\text{ nm}$).
- **Unmanaged Memory Layout & DoD Compliance:**
  - `MagmaThermalCellState`: 24-byte unmanaged struct (`Pack = 4`) tracking temperatures, liquid/vapor volumes, cooling rates, and phase states.
  - `QuenchTelemetry`: 16-byte unmanaged struct (`Pack = 4`) reporting cumulative energy exchange and formed voxel counts.
  - `SolidifiedRockDescriptor`: 20-byte unmanaged struct (`Pack = 4`) recording conchoidal edge sharpness ($3.0\text{--}10.0\text{ nm}$), fracture toughness $K_{IC}$, and 3D spatial voxel coordinates.
- **Invariants:** Pure C# simulation engine, discrete 60Hz tick loop, 0-byte steady-state GC allocation delta across continuous multi-tick quenching. Dossier: `docs/dashboard/design_lab/testing/37_magma_obsidian_quenching/`.
