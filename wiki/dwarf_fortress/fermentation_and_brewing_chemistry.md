# Subterranean Fermentation, Brewing & Alcohol Chemistry
**Project Chimera — Dwarf Fortress Macro-Simulation Sub-Wiki**  
**Subsystem:** `DfBrewingEngine`  
**System Owner:** `df-simulation` (Dwarf Fortress Macro-Simulation Specialist)  
**Maintained For:** `src/Staging/DwarfFortress/Brewing/`, `Chimera.Core.Macro` & PRINCIPLE SKINNER

---

## 1. Executive Purpose & Subterranean Nutrition

In Dwarf Fortress, alcohol is not a luxury—it is the primary metabolic fuel and social hydration of dwarven civilization. Depriving dwarves of alcohol induces depressive lethargy, severe work speed penalties (down to $50\%$), and mental break triggers, whereas steady consumption provides mood bonuses and hydration.

In Project Chimera, we model brewing as **biochemical enzyme fermentation kinetics coupled with continuous pharmacokinetics**:

```mermaid
flowchart TD
    subgraph Crops ["Fungal Raw Materials & Sugars"]
        PH["Plump Helmets (Myco-Sugars)"] --> Wine["Dwarven Wine (Potency: 1.0)"]
        CW["Cave Wheat (Fungal Starch)"] --> Beer["Dwarven Beer (Potency: 0.8)"]
        PT["Pig Tails (Fibrous Sugars)"] --> Ale["Dwarven Ale (Potency: 0.9)"]
        SP["Sweet Pods (Concentrated Sucrose)"] --> Rum["Dwarven Rum (Potency: 1.2)"]
    end

    subgraph Fermenter ["Continuous Fermentation Vat (60 Hz)"]
        Vat["DfFermentationVat"]
        Yeast["Yeast Metabolic Activity: k(T)"]
        Vat --> Yeast
        Temp["Temperature Gate: 10000 U < T < 11000 U"] --> Yeast
        Yeast --> Kinetic["Enzyme Sugar -> Ethanol + CO2"]
        Kinetic --> SeedPreserve["Extract & Preserve Crop Seeds (100% Invariant)"]
    end

    subgraph Physiology ["Pawn Pharmacokinetics & Blood Alcohol"]
        Drink["Consume Alcohol Unit"] --> BAC["Blood Alcohol Content (BAC)"]
        BAC --> Clearance["Continuous Liver Clearance (k_metabolic)"]
        BAC --> Mood["Mood Buff (+Joy) & Pain Numbing"]
        Withdrawal["Deprivation Timer"] --> Lethargy["Work Speed Penalty (0.5x)"]
    end

    Wine --> Vat
    Beer --> Vat
    Ale --> Vat
    Rum --> Vat
    Vat --> Drink
```

---

## 2. The "Adopt, Adapt, or Reject" Gate

| DF Mechanic | Verdict | Chimera Engineering Implementation |
|---|---|---|
| **Canonical Drinks & Crops** (Plump Helmet $\to$ Wine; Cave Wheat $\to$ Beer; Pig Tails $\to$ Ale; Sweet Pods $\to$ Rum) | **ADOPT** | Mapped directly into `DfBeverageType` with distinct alcohol potency, nutritional calories, and flavor notes. |
| **Seed Preservation Invariant** (Brewing extracts seeds without destroying them) | **ADOPT** | Guaranteed 1:1 seed output yield upon fermentation completion to sustain the agricultural closed loop. |
| **Dwarven Alcohol Dependency** (Slows down without drink; works fast with drink) | **ADOPT** | Coupled to continuous pawn need curves: withdrawal state reduces work speed by up to $50\%$; satisfied state grants $+10\%$ speed and mood stability. |
| **Instantaneous Still Production** | **ADAPT** | Converted to continuous Michaelis-Menten fermentation kinetics advancing in unmanaged vat structures over simulated time. |
| **Discrete Barrels with Endless Item Stacking Glitches** | **REJECT** | Eliminated. Replaced by contiguous unmanaged drink reservoirs with continuous volume ($L$). |

---

## 3. Beverage Profiles & Alcohol Potency

| Beverage | Source Crop | Potency ($\% \text{ ABV}$) | Base Ferment Rate | Flavor / Specialty |
|---|---|---|---|---|
| **Dwarven Wine** | Plump Helmet | $12.0\%$ | $0.08\text{ s}^{-1}$ | Rich earthen bouquet, staple beverage |
| **Dwarven Beer** | Cave Wheat | $6.5\%$ | $0.06\text{ s}^{-1}$ | Nutty, heavy carbohydrate body |
| **Dwarven Ale** | Pig Tails | $8.0\%$ | $0.07\text{ s}^{-1}$ | Crisp, slight floral bitterness |
| **Dwarven Rum** | Sweet Pods | $18.0\%$ | $0.05\text{ s}^{-1}$ | Intensely sweet, warm high-proof spirits |

---

## 4. Continuous Fermentation Kinetics & Inebriation Formulation

Fermentation progress per micro-tick ($dt = \frac{1}{60}\text{ s}$):

$$\Delta \xi = \Delta t \cdot \dot{r}_{\text{base}} \cdot \Psi(T) \cdot S_{\text{brew}}$$

Where thermal efficiency $\Psi(T)$ is bell-shaped around optimal cellar temperature ($10040\text{ Urist} \approx 16^\circ\text{C}$):

$$\Psi(T) = \max\left(0, 1.0 - \left(\frac{T - 10040}{1000}\right)^2\right)$$

Pawn Blood Alcohol Content (BAC) decay follows zero-order/first-order hepatic clearance:

$$\frac{d(\text{BAC})}{dt} = -k_{\text{clearance}} \cdot C_{\text{liver}} \cdot S_{\text{clearance}}$$

---

## 5. Physical In-World Bronze Runic Alembic Distillation

In addition to vat fermentation, high-proof spirits and medicinal elixirs are refined via the in-world **Bronze Runic Alembic Station** (`DwarvenAlembicStation.cs`):

### 5.1 Dual-Retort Thermal Distillation
- **Primary Shelter Retort (`ox + 1, oy + 1, oz + 3`):** Bronze Workstation (`MetalBronze`) equipped with a runic condensing coil.
- **West Wing Boiler Retort (`ox - 3, oy + 1, oz + 1`):** Copper distillation boiler (`MetalCopper`) coupled to geothermal heat.
- **Physical Ground Drops:** Left-clicking crops harvests them as unmanaged `SimItemInstanceRecord` entities with `ItemSpatialLocationKind.InWorldVoxelGround`, authentic mass ($0.45\text{kg}$ Plump Helmet, $0.35\text{kg}$ Cave Wheat), and material yield tensors.

### 5.2 Alchemy & Distillation Recipes
| Input Alcohol / Crop | Catalyst / Fuel | Distilled Output | Pharmacological Property |
|---|---|---|---|
| **Plump Helmet Wine** | Magma Heat / Coal | **Cinder Tincture** | Heals lung spore congestion; numbs severe anatomical pain ($+15$ Mood). |
| **Cave Wheat Ale** | Nether-Cap Chill | **Berserker Draught** | Suppresses fear and pain; boosts melee strike kinetic energy by $40\%$. |
| **Sweet Pod Rum** | Firefoam Powder | **Firefoam Flask** | Extinguishes localized voxel fires on impact; rapid cooling. |

