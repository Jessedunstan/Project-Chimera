# Scenario 29: Subterranean Magma Crucible Geothermal Power & Thermocouple Grid

## 1. Overview
- **Domain:** Macro-Mechanisms, Thermodynamics & Geothermal Power (`Chimera.Core.Macro.Mechanisms`).
- **Standard:** Discrete 60Hz tick simulation, 0-byte steady-state GC allocation (`Pack = 4` unmanaged blittables), and authentic continuous physics (Law I, IV, VIII & IX).
- **Physical Structure:** Subterranean obsidian magma crucible and runic thermocouple generator block anchored at the colony hearth (`shelterX + 3, shelterY + 1, shelterZ + 3`), transferring deep thermal energy into `DfMechanicalPowerGrid`.

## 2. Invariants & Mechanics
- **Unmanaged Blittables:** `GeothermalThermocoupleState` (52 bytes, `Pack = 4`) guarantees 0-byte GC allocation across 1,000 discrete simulation ticks.
- **Seebeck Thermoelectricity & Carnot Limit:**
  - Hot Junction ($T_{\text{hot}} = 1420\text{ K}$, basaltic magma) vs Cold Cavern Sink ($T_{\text{cold}} = 285\text{ K}$).
  - Temperature gradient $\Delta T = 1135\text{ K}$.
  - Theoretical Carnot efficiency $\eta_{\text{carnot}} = 1 - \frac{T_{\text{cold}}}{T_{\text{hot}}} \approx 79.9\%$.
  - Practical thermoelectric conversion generates $\sim 4.4\text{ kW}$ of continuous electrical output.
- **Dwarf Fortress Power Grid Coupling:**
  - Converts generated wattage into mechanical shaft power (1 DF Power unit $\approx 25\text{ W}$).
  - Injects $177\text{ DF Power Units}$ directly into `DfMechanicalPowerGrid`.
  - Automatically powers linked machinery (screw pumps, milling gear assemblies, minecart lifts) without requiring manual fuel hauling.
- **Obsidian Overheat Safety Guard:**
  - Detects excessive temperatures approaching the obsidian melting threshold ($1500\text{ K}$) and flags thermal warnings to prevent structural meltdown.

## 3. Verification & Telemetry
- Headless automated screenshot proof captured via `--capture-thermocouple-proof`.
- Automated test suite: `GeothermalThermocoupleEngineTests.cs` (6/6 tests green, 0-byte GC delta).
