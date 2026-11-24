# Scenario 31: Subterranean Cavern Water Table & Deep Aquifer Drainage Engineering

## 1. Overview & Mechanical Depth
This scenario introduces authentic **Subterranean Cavern Water Table & Deep Aquifer Drainage Engineering** to Project Chimera, adhering strictly to **Dwarf Fortress Law XI (The DF TEST & Zero-Box Fluid Invariant)**:
- **Physical Sluice Gates**: Pure C# unmanaged blittable struct `SluiceGateDeviceState` (32 bytes) regulating water flow through deep spillways and sump conduits using the classical Torricelli / Bernoulli sharp-crested orifice equation:
  $$Q = C_d \cdot A_{\text{effective}} \cdot \sqrt{2 g \Delta h}$$
  where $C_d = 0.62$, $g = 9.80665\text{ m/s}^2$, and $A_{\text{effective}} = W \cdot (H \cdot \text{Aperture})$.
- **Inverted U-Bend Siphon Air-Traps (Law XI)**: Hydrostatic equilibrium balances external water head against trapped air pocket pressure ($P_{\text{trapped}} = P_{\text{atm}} + \rho g h$). Without any artificial bounding box hacks (`IsInsideActiveAirPocket` prohibited), unvented solid granite roofs maintain authentic dry diving bells underwater ($h_{\text{internal}} < 0.25\text{m}$). If miners breach the roof, trapped air vents, pressure drops to atmospheric, and the trap immediately floods.
- **In-World Voxel Primacy (Law IV & VIII)**: Starter shelter includes physical Granite drainage flume, Bronze Sluice Gate blade, and Granite Siphon Hood. Right-clicking the gate cranks the aperture with live HUD feedback.

## 2. Invariants & Zero Allocation
- **Pure C# Core**: Implemented in `Chimera.Core.Macro.Hydrology.AquiferDrainageEngine.cs`.
- **0-Byte Steady-State GC Allocation**: Verified over 1,000 continuous 60Hz ticks in `AquiferDrainageEngineTests.cs`.
- **Discrete 60Hz Timestep**: Mechanical aperture adjustments and equilibrium stepping operate on fixed $\Delta t$.

## 3. Visual Verification
- Verified via Forward+ Vulkan screenshot capture on Seed `3249654f4f44954` (`screenshot_drainage_siphon.png`), confirming first-person viewmodel, active chat logs (`Aperture 85% | Siphon Air-Trap: Sealed Dry (145,363 Pa)`), and live volumetric discharge of `9.3 m³/s`.
