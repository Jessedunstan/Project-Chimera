# Metallurgical Smelting, Alloy Stoichiometry & Blast Furnace Reactions
**Project Chimera — Dwarf Fortress Macro-Simulation Sub-Wiki**  
**Subsystem:** `DfMetallurgyEngine`  
**System Owner:** `df-simulation` (Dwarf Fortress Macro-Simulation Specialist)  
**Maintained For:** `src/Staging/DwarfFortress/Metallurgy/`, `Chimera.Core.Macro` & PRINCIPLE SKINNER

---

## 1. Executive Purpose & Physical Principles

Metallurgy in Dwarf Fortress is a masterclass in realistic pre-industrial chemical engineering. Smelting transforms raw geological ores into refined metal ingots, while crucible furnaces combine specific proportions of reagents with flux stones (Limestone, Dolomite, Chalk, Marble, Calcite) to catalyze the decarbonization and alloying of steel.

In Project Chimera, we ground metallurgy in **thermal crucible reaction kinetics and continuous stoichiometry**:

```mermaid
flowchart TD
    subgraph Inputs ["Raw Geological & Thermal Inputs"]
        Ore["Raw Ores (Hematite, Malachite, Cassiterite)"]
        Flux["Flux Stone (CaCO3 / MgCO3)"]
        Fuel["Carbon Fuel (Charcoal / Coke) OR Magma Heat"]
        Heat["Crucible Temperature (Degrees Urist)"]
    end

    subgraph Kinetics ["Continuous Smelting Kinetics Engine"]
        Heat --> TempGate{"Crucible Temp >= Melting Point?"}
        TempGate -- No --> Chill["Zero Reaction (Solid Ingot)"]
        TempGate -- Yes --> ThermalRate["Thermal Rate k(T) = A * exp(-Ea / RT)"]
        ThermalRate --> Progress["Reaction Progress Rate dXi/dt"]
        Flux --> Catalysis["Flux Purity Multiplier"]
        Catalysis --> Progress
    end

    subgraph Products ["Refined Output Ingots"]
        Progress --> Slag["Slag Evacuation (CaSiO3)"]
        Progress --> Ingot["Alloy Ingot (Steel, Bronze, Electrum, Billon)"]
        Ingot --> Tens["Assign Physical Yield Tensors"]
    end
```

---

## 2. The "Adopt, Adapt, or Reject" Gate

| DF Mechanic | Verdict | Chimera Engineering Implementation |
|---|---|---|
| **Alloy Stoichiometric Ratios** (Bronze = 1 Cu + 1 Sn; Steel = 1 Fe + 1 Pig Iron + Flux + Fuel) | **ADOPT** | Preserved exact chemical molar mass balances: Bronze, Bismuth Bronze, Brass, Electrum, Billon, Rose Gold, Pig Iron, and Crucible Steel. |
| **Flux Stone Requirement for Steel** (Calcite, Chalk, Dolomite, Limestone, Marble) | **ADOPT** | Required flux agent to remove silica impurities as calcium silicate slag ($CaSiO_3$). |
| **Crucible Melting Points in Degrees Urist** | **ADOPT** | Copper ($11953\text{ U}$), Iron ($12718\text{ U}$), Steel ($12718\text{ U}$), Platinum ($13186\text{ U}$). Magma heat ($12000\text{ U}$) melts copper/tin/gold, but blast furnace fuel ($>12800\text{ U}$) is required for steel. |
| **Instantaneous Binary Workshop Production** | **ADAPT** | Converted to continuous thermal reaction progress ($\xi \in [0.0..1.0]$) advancing at 60Hz proportional to temperature above melting threshold and flux purity. |
| **Ad-Hoc UI Job Cancellation Spam** | **REJECT** | Eliminated spam. Replaced by continuous crucible inventory levels and state machines. |

---

## 3. Canonical Alloy Recipes & Stoichiometric Tables

| Alloy Name | Input Components | Output Yield | Min Crucible Temp ($^\circ\text{U}$) | Physical Highlight |
|---|---|---|---|---|
| **Bronze** | 1 Copper + 1 Tin | 2 Bronze Bars | $11,950$ | Shear Yield: $140\text{ MPa}$, Density: $8,250\text{ kg/m}^3$ |
| **Bismuth Bronze** | 2 Copper + 1 Tin + 1 Bismuth | 4 Bismuth Bronze | $11,800$ | Dilutes tin demand, excellent corrosion resistance |
| **Brass** | 1 Copper + 1 Zinc | 2 Brass Bars | $11,700$ | Acoustic resonance, decorative instruments |
| **Electrum** | 1 Gold + 1 Silver | 2 Electrum Bars | $11,900$ | High economic currency value |
| **Pig Iron** | 1 Iron + 1 Flux Stone + 1 Carbon | 1 Pig Iron Bar | $12,718$ | High carbon intermediate ($4\%\text{ C}$), brittle |
| **Crucible Steel** | 1 Iron + 1 Pig Iron + 1 Flux + 1 Carbon | 2 Steel Bars | $12,718$ | Shear Fracture: $590\text{ MPa}$, Impact: $1,500\text{ MPa}$ |
| **Rose Gold** | 3 Gold + 1 Copper | 4 Rose Gold Bars | $11,950$ | High luxury aesthetic and density ($16,500\text{ kg/m}^3$) |
| **Sterling Silver** | 3 Silver + 1 Copper | 4 Sterling Silver | $11,850$ | Antimicrobial, high reflectance |

---

## 4. Continuous Smelting Kinetics Formulation

Reaction progress per discrete micro-tick ($dt = \frac{1}{60}\text{ s}$):

$$\Delta \xi = \Delta t \cdot \dot{r}_{\text{base}} \cdot \max\left(0, \frac{T - T_{\text{melt}}}{1000.0}\right) \cdot \mu_{\text{flux}} \cdot S_{\text{smelt}}$$

Where:
- $T$: Crucible temperature in Degrees Urist.
- $T_{\text{melt}}$: Melting threshold of the alloy reagents.
- $\mu_{\text{flux}}$: Flux purity coefficient ($1.0$ for marble/calcite, $0.85$ for dolomite).
- $S_{\text{smelt}}$: Continuous slider `SmeltingReactionRateModifier` (`SliderId.SmeltingReactionRateModifier = 534`).
- Upon reaching $\xi \ge 1.0$, reagents are consumed, slag mass is separated, and pure alloy bars are yielded into inventory.


---

## 5. Dwarven Runic Anvil Inscription & Runesmithing Kinetics (`RunicAnvilInscriptionEngine.cs`)

Located in [`src/Chimera.Core/Macro/Materials/`](../../src/Chimera.Core/Macro/Materials/) (Scenario 37):
- **Kinetic Work Transfer:** Runes are carved by four discrete hammer blows on a physical anvil voxel. A blow counts only if impact energy  = \frac{1}{2}mv^2 \ge 120\text{ J}$; each valid blow advances inscription by 25%.
- **Permanent Alterations:** Cleaving (tip area to \text{ mm}^2$, sharpness +0.35), Endurance (+60% durability, -50% wear), Weightlessness (-15% mass), Igneous Ward (oxidation limit \text{ K}$).
- **Invariants:** Pure C# Core, 60Hz discrete ticks, 0-byte steady-state GC across 1,000 strikes. Dossier: `docs/dashboard/design_lab/testing/37_runic_anvil_smithing/`.
