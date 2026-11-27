# Slider Mapping & Chimera Core Integration
**Project Chimera — Living Sub-Wiki**  
**Category:** Dwarf Fortress Simulation | Universal Sliders  
**Source Implementation:** [`src/Staging/DwarfFortress/Sliders/`](../../src/Staging/DwarfFortress/Sliders/)

---

## 1. The Universal Slider Paradigm: DF Transformed

A central tenet of Project Chimera's design is:
> **"Everything is a continuous mathematical slider."**

In traditional Dwarf Fortress, many systems rely on discrete token tags and hardcoded switch statements. In Project Chimera, every material property, rock stratum thickness, fluid flow rate, thermal conduction coefficient, and historical pacing parameter is transformed into a **smooth continuous transfer function** controlled by strongly typed `SliderId : ushort` handles:

```mermaid
flowchart LR
    UI["Player / Storyteller / Worldgen"] --> Sliders["Continuous Sliders [0.0 .. 1.0]"]
    Sliders --> Transfer["Math Transfer Function (Linear / Exponential / Sigmoid)"]
    Transfer --> Core["Chimera.Core Simulation Engines"]
    Core --> Geo["Geology: Stratum Depth & Faulting"]
    Core --> Hyd["Hydrology: Aquifer Flow & Permeability"]
    Core --> Therm["Thermodynamics: Geothermal & Conduction"]
    Core --> Mat["Materials: Yield & Fracture Tensors"]
```

---

## 2. Dwarf Fortress Slider Registry

The Dwarf Fortress macro-simulation subsystem is allocated slider ID block `0x0100 - 0x01FF` ($256 - 511$):

| Slider Name | Slider ID | Mathematical Transfer Function | Physical Effect in Simulation |
|---|---|---|---|
| **Geological Age** | `256` | $M = 10^{(x - 0.5) \cdot 2.0}$ | Continuous scaling from $0.1\times$ (young, volcanic) to $10.0\times$ (ancient, deep sedimentary basins). |
| **Tectonic Activity** | `257` | $M = 2.0 \cdot x$ | Scales fault line frequency and igneous extrusive volcanic caps ($0\times$ to $2\times$). |
| **Aquifer Permeability** | `258` | $M = 3.0 \cdot x$ | Modulates groundwater recharge rate and seepage frequency ($0\times$ to $3\times$). |
| **Geothermal Gradient** | `259` | $M = 0.5 + 1.5 \cdot x$ | Tunes subterranean heat rise per meter ($0.5\times$ to $2.0\times$). |
| **Metal Tensile Multiplier** | `260` | $M = 0.5 + 1.0 \cdot x$ | Global strength multiplier across all metals ($0.5\times$ to $1.5\times$). |
| **Mineral Vein Abundance**| `261` | $M = 2.5 \cdot x$ | Adjusts 3D tubular vein cut threshold and cluster size ($0\times$ to $2.5\times$). |
| **Cavern Void Frequency** | `262` | $M = 0.2 + 1.8 \cdot x$ | Controls open subterranean cavern void volume ($0.2\times$ to $2.0\times$). |
| **Hydrology Flow Rate** | `263` | $M = 0.1 + 2.0 \cdot x$ | Scales fluid lateral equalization velocity and viscosity ($0.1\times$ to $2.1\times$). |
| **Atmospheric Conduction** | `264` | $M = 0.2 + 2.0 \cdot x$ | Tunes ambient air heat dissipation and convective cooling ($0.2\times$ to $2.2\times$). |
| **Tissue Thickness Multiplier** | `509` | $M = 0.5 + 1.5 \cdot x$ | Scales anatomical skin/fat/muscle thickness ($0.5\times$ to $2.0\times$). |
| **Bone Mineralization** | `510` | $M = 0.5 + 1.5 \cdot x$ | Scales bone impact fracture resistance ($0.5\times$ to $2.0\times$). |
| **Bleeding Rate Multiplier** | `511` | $M = 0.1 + 2.9 \cdot x$ | Scales vascular blood loss velocity on tissue perforation ($0.1\times$ to $3.0\times$). |
| **Pain Tolerance** | `512` | $M = 0.2 + 1.8 \cdot x$ | Modulates creature shock threshold before passing out ($0.2\times$ to $2.0\times$). |
| **Mechanical Friction** | `513` | $M = 0.2 + 2.3 \cdot x$ | Scales power loss across axles and gearboxes ($0.2\times$ to $2.5\times$). |
| **Fluid Pump Capacity** | `514` | $M = 0.5 + 1.5 \cdot x$ | Scales screw pump fluid lifting rate ($0.5\times$ to $2.0\times$). |
| **Rail Friction Coefficient** | `515` | $M = 0.1 + 2.9 \cdot x$ | Scales minecart track drag on iron/wood rails ($0.1\times$ to $3.0\times$). |
| **Derailment Speed Threshold**| `516` | $M = 0.5 + 1.5 \cdot x$ | Scales critical curve speed before centrifugal derailment ($0.5\times$ to $2.0\times$). |
| **Fungal Growth Rate** | `517` | $M = 0.1 + 2.9 \cdot x$ | Modulates subterranean crop and spore tree growth speed ($0.1\times$ to $3.0\times$). |
| **Nether-Cap Chill Factor** | `518` | $M = 0.2 + 2.8 \cdot x$ | Scales perpetual thermal cooling power of Nether-Cap wood ($0.2\times$ to $3.0\times$). |
| **Syndrome Incubation Rate** | `519` | $M = 0.1 + 4.9 \cdot x$ | Accelerates or delays latency before first symptoms appear ($0.1\times$ to $5.0\times$). |
| **Syndrome Severity Multiplier**| `520`| $M = 0.2 + 2.8 \cdot x$ | Scales intensity of all symptoms and rate of tissue necrosis ($0.2\times$ to $3.0\times$). |
| **Metabolic Clearance Rate** | `521` | $M = 0.1 + 2.9 \cdot x$ | Speed at which creature purges active toxins ($0.1\times$ to $3.0\times$). |
| **Strange Mood Frequency** | `522` | $M = 0.1 + 2.9 \cdot x$ | Inception chance for artisans to enter strange moods ($0.1\times$ to $3.0\times$). |
| **Artifact Value Multiplier** | `523` | $M = 10.0 + 290.0 \cdot x$ | Masterwork value multiplier ($10\times$ to $300\times$). |
| **Mood Insanity Berserk Ratio**| `524`| $M = x$ | Probability ratio of violent Berserk vs Catatonic Melancholy on timeout ($0.0$ to $1.0$). |
| **Siege Engine Tension Force** | `525` | $M = 0.5 + 2.0 \cdot x$ | Launch impulse scaling boulder & spear muzzle velocity ($0.5\times$ to $2.5\times$). |
| **Ballista Piercing Drag Loss**| `526` | $M = 0.2 + 1.8 \cdot x$ | Momentum loss per target pierced by heavy ballista arrow ($0.2\times$ to $2.0\times$). |
| **Precipitation Density** | `527` | $M = 0.1 + 2.9 \cdot x$ | Scales rainfall volume and accumulation rate ($0.1\times$ to $3.0\times$). |
| **Evil Weather Frequency** | `528` | $M = 2.5 \cdot x$ | Modulates mutation into blood rain and thrilling sludge ($0.0\times$ to $2.5\times$). |
| **Fluvial Erosion Rate** | `529` | $M = 0.1 + 4.9 \cdot x$ | Multiplier on stream power bedrock canyon incision ($0.1\times$ to $5.0\times$). |
| **Drainage Basin Threshold** | `530` | $M = 0.2 + 1.8 \cdot x$ | Catchment area threshold needed to birth river channels ($0.2\times$ to $2.0\times$). |
| **Bridge Operation Speed** | `531` | $M = 0.5 + 2.5 \cdot x$ | Transition speed multiplier for drawbridge cycles ($0.5\times$ to $3.0\times$). |
| **Pressure Plate Sensitivity** | `532` | $M = 0.2 + 1.8 \cdot x$ | Trigger threshold scaling for weight and fluid sensors ($0.2\times$ to $2.0\times$). |

---

## 3. Dynamic Simulation Re-evaluation

When a slider value is adjusted at runtime (e.g. during a volcanic event, tectonic earthquake, or worldgen tuning):
1. **Zero-Allocation Propagation:** Sliders update flat lookup structs without allocating memory.
2. **Instant Physical Response:**
   - Increasing `AquiferPermeabilitySliderId` causes existing dry mines to rapidly flood as seep timers accelerate.
   - Increasing `GeothermalGradientSliderId` causes deep ice to melt and near-magma rock to transition into liquid magma.
   - Increasing `MetalTensileMultiplierSliderId` raises the shear fracture threshold of weapons and armor, causing strikes that previously pierced to deflect!

---

## 4. Dwarf Fortress Continuous-Slider Magic System & Classical Thermodynamic Mana (Scenario 43 / Incident #065)

Located in [`src/Staging/ProceduralMagicSliders/ProceduralSpellTensorEngine.cs`](../../src/Staging/ProceduralMagicSliders/ProceduralSpellTensorEngine.cs) and [`src/Chimera.Core/Macro/Items/SimItemCapabilityFlags.cs`](../../src/Chimera.Core/Macro/Items/SimItemCapabilityFlags.cs):
- **Continuous 7-Dimensional Spell Tensor:** Replaces discrete spell lists with continuous sliders:
  1. `SubstanceCore`: Phase basis (Vacuum, Transmutation, Condensation, Groundwater).
  2. `TemperatureKelvin`: Continuous thermal range ($100\text{ K} - 3500\text{ K}$).
  3. `KineticThrustMode`: Dynamic ejection impulse (Evaporation, Spray, High-Velocity Jet, Ballistic Orb, Beam).
  4. `AoERadius`: Continuous impact dispersal radius ($0.05\text{ m} - 16.0\text{ m}$).
  5. `MaterialAlterationTensor`: Dynamic Young's modulus, friction, and yield stress modification.
  6. `DischargeDurationSeconds`: Continuous beam/spray burn duration ($0.1\text{ s} - 30.0\text{ s}$).
  7. `CompressionDensity`: Physical mass density scaling ($0.1\times - 10.0\times$).
- **Classical Thermodynamic Mana Power Law:** Mana consumption rate is directly derived from first-principles fluid and thermodynamic work:
  $$P_{\text{mana}} = \dot{m} \left( \frac{1}{2} v^2 + c_p |\Delta T| + g |\Delta h| \right) \cdot \Phi_{\text{entropy}}$$
  Where $\dot{m}$ is mass flow rate ($\text{kg/s}$), $v$ is ejection velocity, $c_p$ is heat capacity, $\Delta T$ is temperature differential from ambient, and $\Phi_{\text{entropy}}$ is an entropy efficiency penalty governed by the caster's skill rank ($1.0$ for Archmage, $3.5$ for Novice).
- **Arcane Destabilization Hazards:** Pushing continuous sliders beyond skill stability margins introduces physical backfire hazards:
  - *Thermal Leakage:* Hands suffer frostbite or thermal burns.
  - *Cavitation Recoil:* Kinetic blowback propels caster backward into terrain.
  - *Acoustic Resonance:* Generates Helmholtz infrasound waves, triggering cavern roof cave-ins and alerting subterranean fauna.
- **Systematic Anti-Hardcoding Capability Bitmasks:** Replaces hardcoded hotbar slot indices (`_activeHotbarSlot == 6`) and string comparisons with unmanaged `SimItemCapabilityFlags` (bitmask for `StrikingTool`, `FluidContainer`, `ConsumableIngest`, `WearableApparel`, `RespiratoryApparatus`, `RunicTransducer`).
- **12L Finite Water Bucket Conservation:** Standard buckets hold finite $12.0\text{ L}$ ($12\text{ kg}$ water); auto-refill is restricted to Dwarven `RunicSpringBucket` inscribed with `RuneOfEndlessSpring`, consuming $2.26\text{ mana/L}$ based on latent heat of condensation ($P = \dot{m} L_v$).

