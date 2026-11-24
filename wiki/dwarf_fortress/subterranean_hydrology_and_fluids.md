# Subterranean Hydrology, Aquifers & Fluid Dynamics
**Project Chimera — Living Sub-Wiki**  
**Category:** Dwarf Fortress Simulation | Hydrology  
**Source Implementation:** [`src/Staging/DwarfFortress/Hydrology/`](../../src/Staging/DwarfFortress/Hydrology/)

---

## 1. Dwarf Fortress Fluid Representation

Dwarf Fortress simulates fluid dynamics using a 3D cellular automata model where each $1\text{ m}^3$ voxel tracks fluid volume as an integer from $0$ to $7$:
- **$0/7$:** Dry cell.
- **$1/7$:** Shallow puddle; walkable, evaporates rapidly when exposed to air.
- **$2/7 - 3/7$:** Ankle-to-knee-deep water; slows creature movement.
- **$4/7 - 6/7$:** Chest-deep water; requires swimming skill; non-swimming creatures risk drowning.
- **$7/7$:** Completely submerged pressurized water tile.

```mermaid
flowchart TD
    Cell["Hydrology Cell (DfHydrologyCell)"] --> V["Fluid Volume: WaterDepth (0-7), MagmaDepth (0-7)"]
    Cell --> P["Pressure Head Level (0-255)"]
    Cell --> A["Aquifer Classification: None, Light, Heavy"]
    Cell --> M["Mud Silt Accumulation (0-3) for Subterranean Farming"]

    V --> FlowDown["Step 1: Vertical Gravity Drop (y -> y-1)"]
    FlowDown --> Press["Step 2: Hydrostatic Pressure Upward Push (U-Tube)"]
    Press --> FlowLat["Step 3: Horizontal Lateral Equalization (x, z)"]
    FlowLat --> Hydro["Step 4: Hydrothermal Reaction (Water + Magma -> Obsidian)"]
```

---

## 2. Aquifer Physics: Light vs. Heavy Transmissivity

Aquifers in Dwarf Fortress are geological rock/soil layers saturated with high-pressure groundwater:

### 2.1 Aquifer Types
1. **Light Aquifer:**
   - Moderate permeability rock (e.g. Limestone, Sandstone).
   - Generates $1/7$ water into adjacent excavated cavities on a slow discrete tick cycle (every $60$ ticks = $1\text{ second}$).
   - Manageable by dwarf digging teams using normal drainage ditches, wood/stone walls, or pumps.
2. **Heavy Aquifer:**
   - Highly porous, saturated gravels or unconsolidated sands.
   - Extremely high hydraulic transmissivity. Emits $1/7$ to $7/7$ water every $6$ ticks ($0.1\text{ second}$).
   - Excavating into a heavy aquifer causes rapid flooding, requiring advanced engineering countermeasures: flash-freezing with cold air, cave-in plugs, or magma pumping.

### 2.2 Damp Stone Warning
In Dwarf Fortress, mining directly adjacent to an aquifer or water reservoir triggers a **"Damp Stone"** safety cancellation to prevent sudden drownings. In Chimera's unmanaged cell struct:
```csharp
public bool IsDamp { get => (Flags & 0x04) != 0; set => ... }
```
When an adjacent cell contains an active aquifer or water volume $\ge 4/7$, `IsDamp` is set to `true`, allowing AI miners and pathfinders to plan around hazard breaches.

---

## 3. Hydrostatic Pressure & Bernoulli Siphons (U-Tubes)

Dwarf Fortress accurately models the **U-Tube Principle**:
When water is fed from a source at elevation $y_{\text{source}}$, all connected unblocked fluid cells inherit a hydrostatic pressure head equal to $y_{\text{source}}$.

$$\text{Pressure Head } H = y_{\text{source}}$$

If a tunnel descends deep underground and then ascends through a vertical shaft, water will be forced **upwards** against gravity until it reaches elevation $y_{\text{source}}$!
- **Core Implementation (`DfSubterraneanHydrologyEngine.cs`):**
  - Contiguous full-fluid ducts ($7/7$) transmit hydrostatic pressure laterally across $(x, z)$ and upwards $(y+1)$ into unpressurized open shafts when `PressureHead > targetY`.
  - Upward fluid pushing transfers $1/7$ volume per tick, decrementing local cell depth and equalizing heads across the connected hydraulic column.
- **Archimedes Screw Pump Mechanics:**
  - `StepArchimedesScrewPump(int intakeX, int intakeY, int intakeZ, int outputX, int outputY, int outputZ, int volume)` lifts fluid mechanically from low basins to elevated aqueducts against gravity.
- **Diagonal Flow Pressure Release:** Dwarf Fortress mechanics feature a famous architectural quirk: forcing pressurized water through a diagonal doorway eliminates its pressure head! Water emerging from a diagonal corner becomes non-pressurized ($H = y_{\text{local}}$), allowing fortress pumps and reservoirs to be safely managed.

### 3.1 Material Shear Yield Failure & Catastrophic Dam Blowouts (`DfPressurizedHydrologyEngine.cs`)
Confined hydrostatic pressure exerts lateral shear stress against vertical retaining walls:
$$\sigma = P_{\text{adjacent}} = \frac{\rho \cdot g \cdot \Delta H}{1000} \text{ (in kPa)}$$

Walls evaluate lateral stress against their material shear yield tensor (`MaterialYieldTensor.ShearYield`):
- **Uncompacted Earth Dams (`MatSoilDirt`, $\tau_{\text{yield}} = 25\text{ kPa}$):** Under a 4-meter water column ($\Delta H = 4\text{ m}, P \approx 39.24\text{ kPa}$), shear stress exceeds yield capacity. The dirt wall **catastrophically fractures and breaches** (`IsSolid = false`, `IsBreached = true`), releasing a rapid flood surge and emitting kinetic mud particles.
- **Granite Masonry Dams (`MatGranite`, $\tau_{\text{yield}} = 4,800\text{ kPa}$):** Withstands up to $489\text{ meters}$ of water head without breach, easily containing subterranean reservoirs.
- **Interactive Proving Ground Verification:** Demonstrated and verified in Godot scene `Scenes/DesignLabWorld.tscn` (Scenario 01 in `docs/dashboard/design_lab/testing/01_pressurized_hydrology_and_dams/`).

---

## 4. Nether-Cap Freezing & Ice Dam Dynamics

In Dwarf Fortress, the **Nether-Cap** mushroom tree maintains a perpetual, immutable internal temperature of exactly **$10,000\text{ Urist}$** (the freezing point of pure water in DF thermal units):
1. **Perpetual Thermal Sink:** Regardless of ambient magma heat or hot cavern air, Nether-Cap wood cannot catch fire and continuously chills adjacent voxels.
2. **Ice Dam Formation (`StepNetherCapFreezing`):** When water flows adjacent to a Nether-Cap trunk (`SetNetherCapChilled`), fluid cells freeze instantly into solid Ice dams:
   - Sets voxel material to `MaterialId.WaterIce` and flags cell as solid rock (`IsSolid = true`).
   - Arrests fluid flow, allowing dwarves to construct natural watertight cofferdams and fluid valves without stone masonry.

---

## 5. Dynamic Mud Silt Deposition & Subterranean Farming

In Dwarf Fortress, crops cannot be grown on bare dry stone. Subterranean agriculture (Plump Helmets, Cave Wheat, Pig Tails) requires **Mud**:
1. When water of depth $\ge 1/7$ flows over a dry rock floor and subsequently evaporates or drains away, it leaves a layer of **Mud Silt** (`MudLevel : byte`, $0$ to $3$).
2. Higher mud levels increase subterranean crop yield and accelerate growth rates.
3. If an area remains dry for hundreds of ticks, mud slowly desiccates into dry dust.

---

## 6. Hydrothermal Obsidianization (Water + Magma)

When cold water ($10000\text{ Urist}$) contacts molten magma ($12000\text{ Urist}$):
1. **Instant Solidification:** The magma cell cools catastrophically below its melting point, precipitating into **solid Obsidian** rock (`IsSolid = true`, `MaterialCode = MatObsidian`).
2. **Steam Flash Explosion:** The water cell instantly boils into high-pressure **Steam** ($T > 10212\text{ Urist}$). In confined cavern tunnels, the $1700\times$ volumetric expansion of steam generates acoustic shockwaves and kinetic knockback on nearby entities.

---

## 7. Continuous Slider Control

Subterranean hydrology is parameterized continuously via:
- `AquiferPermeabilitySliderId` ($258$): Smoothly scales aquifer recharge rates from $0\times$ (arid/desert) to $3.0\times$ (heavy diluvian saturation).
- `HydrologyFlowRateSliderId` ($263$): Adjusts fluid viscosity and lateral equalization speed ($0.1\times$ to $2.1\times$).
- `MudDepositionRateSliderId`: Controls silt accumulation thickness upon fluid drainage.

---

## 8. Fractional Fluid Height Meshing & Sloped Presentation

To eliminate the "gelatinous 1m block" visual defect of thin fluid films ($1/7 \approx 14\text{ cm}$), the voxel pipeline implements physical fractional height meshing in [`GreedyVoxelMesher.cs`](../../src/Chimera.Core/Voxels/GreedyVoxelMesher.cs):
1. **Physical Elevation Formula:**
   $$\text{topY} = \text{cellY} + \frac{\text{WaterDepth}}{7.0}$$
2. **Continuous Corner Vertex Smoothing (`GetFluidCornerElevation`):**
   - For every corner $(cx, cz)$ of a fluid cell at elevation $y$, the mesher samples the $2 \times 2$ adjacent column cluster.
   - If any adjacent column contains fluid above at $y+1$, the corner elevation locks to full submerged depth ($y + 1.0\text{ m}$).
   - Otherwise, the corner height is the arithmetic mean of all fluid-bearing cells at elevation $y$.
   - Vertices at shared cell boundaries meet at identical floating-point coordinates, eliminating cracks and stepped seams.
3. **Vertical Side Quad Adjustment:**
   - Vertical side quads (North, South, East, West) extend only from $\text{topY}$ down to the cell floor ($\text{cellY}$), accurately rendering shallow films without vertical exaggeration.
4. **Performance & Determinism:**
   - Evaluated across chunk remeshes with $0\text{-byte}$ steady-state GC allocation. Seamless cross-chunk neighbor evaluation supported via [`ChunkNeighborhood.cs`](../../src/Chimera.Core/Voxels/ChunkNeighborhood.cs).

---

## 9. Subterranean Cavern Water Table & Deep Aquifer Drainage Engineering (`AquiferDrainageEngine.cs`)

Located in [`src/Chimera.Core/Macro/Hydrology/`](../../src/Chimera.Core/Macro/Hydrology/):
Simulates physical sluice gate orifice discharge and unvented siphon air-traps:

### 9.1 Torricelli Orifice Discharge Hydraulics
When an in-world sluice gate is raised, volumetric flow rate $Q$ is computed directly from aperture area $A$ and hydrostatic head pressure $\Delta h$:
$$Q = C_d A_{\text{effective}} \sqrt{2 g \Delta h}$$
where $C_d = 0.62$ for standard bronze rectangular sluice gates. Sluice gate aperture ramps smoothly at 60Hz across discrete micro-ticks without floating-point variable delta-time.

### 9.2 Inverted U-Bend Siphon Air-Traps (DF Law XI)
In accordance with **Law XI (Zero-Box Fluid Invariant)**, air pockets stay dry purely through hydrostatic equilibrium ($\rho g h$) and unvented solid roofs, rather than artificial exclusion bounding boxes (`IsInsideActiveAirPocket`):
- **Hydrostatic Diving Bell:** Trapped air pocket pressure balances external water column weight:
  $$P_{\text{air}} = P_{\text{atm}} + \rho g h_{\text{external}}$$
- **Breach Mechanics:** If any roof voxel of the inverted U-bend is excavated or breached by a pickaxe strike, the trapped air pocket vents catastrophically to the atmosphere, equalizing pressure ($P_{\text{air}} \rightarrow P_{\text{atm}}$) and rapidly flooding the chamber with high-speed water currents.
- **Physical In-World Construction:** Integrated into `VoxelShelterBuilder.cs` as a granite sump basin, bronze sluice gate frame, and unvented granite siphon hood at $(x-4, y, z+3..5)$ with real-time HUD telemetry and right-click mechanical actuation in `MainWorld.cs`.
