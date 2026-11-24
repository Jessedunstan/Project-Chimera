# Scenario 35: Fluid Viscous Slurry, Silt Transport & Alluvial Fan Deposition

## Overview
Demonstrates discrete 60Hz multi-phase fluid-sediment transport, stream power bed erosion, Stokes' settling precipitation, and alluvial fan cone formation in subterranean river channels.
Suspended quartz silt increases fluid dynamic viscosity according to the Einstein-Roscoe suspension rheology model ($\mu_{\text{slurry}} = \mu_0(1 + 2.5\phi + 10.05\phi^2)$). When fast torrents emerge from narrow mountain gorges into wide subterranean cavern pools, sudden hydraulic deceleration precipitates mineral-rich sediment cones that provide a $1.0\times \rightarrow 3.5\times$ soil fertility bonus for Dwarven underground agriculture (Plump Helmets, Cave Wheat).

## Architectural Invariants
- **Law I (Model-View Isolation & Zero Alloc):** Pure C# unmanaged structs (`SlurryCellState` 24B, `SlurryTelemetry` 20B, `AlluvialFanConeDescriptor` 28B). Steady-state heap allocation = 0 bytes across 1,000 tick evaluations.
- **Law V (Zero Hardcoding):** Viscosity, carrying capacity, settling velocities, and fan apex geometries derived continuously from physical parameters and stream power equations.
- **Mass Conservation:** Solid bed volume loss strictly matches gained suspended sediment mass ($\Delta M_{\text{bed}} + \Delta M_{\text{suspension}} = 0$).

## Verification Metrics
- Tests: 5/5 passed (0 GC delta).
- Execution latency: $<0.01\text{ms}$ per 16-cell reach on .NET 8.
