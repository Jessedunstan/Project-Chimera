---
title: "RimWorld High-Fantasy Adaptations: Runic Grafts & Alchemy"
category: "sub-wiki"
status: "active"
last_updated: "2026-10-28"
owner_role: "rimworld-psychology"
depends_on:
  - "wiki/rimworld/README.md"
  - "wiki/rimworld/creature_anatomy_and_hediffs.md"
---

# High-Fantasy Adaptations: Runic Grafts & Alchemy

[Wiki Home](../README.md) > [RimWorld Sub-Wiki](README.md) > Fantasy Adaptations

---

## 1. High-Fantasy Transformation Principle

In Project Chimera, all futuristic and sci-fi technology from vanilla RimWorld is systematically adapted into **high-fantasy, runic, and alchemical mechanisms**:

```mermaid
flowchart LR
    subgraph SciFi["Vanilla RimWorld (Sci-Fi)"]
        Bionics["Bionics & Archotech"]
        Drugs["Industrial Drugs (Go-Juice, Wake-Up, Psychite)"]
        ChargeRifles["Charge Rifles & Lasers"]
        Mechanoids["Mechanoids & Centipedes"]
    end

    subgraph Fantasy["Project Chimera (High-Fantasy)"]
        Grafts["Runic Prosthetics & Golem Grafts"]
        Alchemy["Alchemical Draughts & Herbal Brews"]
        Staves["Runic Staves & Enchanted Bows"]
        Golems["Ancient Dwarven Automata & Elementals"]
    end

    Bionics ==> Grafts
    Drugs ==> Alchemy
    ChargeRifles ==> Staves
    Mechanoids ==> Golems
```

---

## 2. Runic Augmentations & Arcane Grafts (`RunicAugmentationRegistry.cs`)

Replacing synthetic cybernetics, pawns and heroes in Adventure mode can be augmented through ancient craft:

| RimWorld Bionic / Implant | Chimera Fantasy Equivalent | Target Part | Efficiency | Magical Lore & Effect |
|---|---|---|---|---|
| **Peg Leg** | `IronwoodPegLeg` | Leg / Foot | $60\%$ | Carved from living elder ironwood; basic mobility restoration. |
| **Bionic Arm** | `DwarvenClockworkArm` | Arm / Hand | $100\%$ | Hand-forged dwarven brass gears and piston fingers. |
| **Bionic Leg** | `DwarvenClockworkLeg` | Leg / Foot | $100\%$ | Steam-piston stride mechanism matching natural muscle. |
| **Bionic Spine** | `MythrilRunicSpine` | Spine | $115\%$ | Mythril vertebral plates etched with dwarven endurance runes; cures paralysis. |
| **Archotech Arm** | `ArcaneGolemArm` | Arm / Hand | $125\%$ | Animated runic granite limb; strikes with crushing earth force. |
| **Archotech Eye** | `DragonEyeJewel` | Eye | $135\%$ | Faceted wyrm jewel; grants infravision and $+35\%$ sight acuity. |
| **Bionic Heart** | `TrollBloodHeartGraft` | Heart | $130\%$ | Infused troll myocardium; accelerates wound healing and vitality. |
| **Bionic Lung** | `SylphWingLungs` | Lung | $125\%$ | Gossamer spirit weave; renders pawn immune to smoke and suffocation. |

---

## 3. Fantasy Alchemical Elixirs & Brews (`FantasyAlchemicalRegistry.cs`)

Replacing industrial and space-age narcotics with authentic medieval alchemy:

| Sci-Fi Drug | High-Fantasy Alchemical Draught | Psychological & Physical Impact | Addictiveness |
|---|---|---|---|
| **Alcohol (Beer)** | `DwarvenMaltAle` | $+0.18$ Joy, $-25\%$ felt pain, slight motor/speed penalty ($-10\%$). | $1.5\%$ |
| **Smokeleaf** | `DreamweedLeaf` | $+0.25$ Joy, $+10\%$ comfort, $-10\%$ consciousness, induces hunger. | $2.0\%$ |
| **Psychite (Flake/Yayo)** | `RefinedMoonDust` | $+0.40$ Joy, $+20\%$ rest, $+20\%$ work speed; extracted from spirit lotus petals. | $8.0\%$ |
| **Wake-Up** | `CinderTincture` | $+60\%$ rest restoration, $+25\%$ work speed; fire-elemental wakefulness. | $5.0\%$ |
| **Go-Juice** | `BerserkerDraught` | $+35\%$ move speed, $90\%$ pain numbness, $+15\%$ dodge; primal combat fury. | $12.0\%$ |

---

## 4. Crafting Workstations & Surgical Risk Engine (`FantasyProstheticCraftingRecipes.cs`)

Prosthetic crafting and grafting procedures are governed by physical skill requirements, raw material inputs, and operating theatre conditions:

```mermaid
flowchart TD
    Doctor["Surgeon Competence\n(Medical Skill [0..20], Manipulation [0..1.5], Sight [0..1.5])"] --> Surgery["EvaluateSurgicalInstallation\n(Zero Heap Allocations)"]
    Env["Environment Quality\n(Sanitation [0..1], Ambient Lux [0..1])"] --> Surgery
    Sedation["Patient Sedated?\n(Unsedated thrashing -> 0.55x competence)"] --> Surgery
    Graft["Runic Graft Difficulty\n(Ironwood: 0.85, Clockwork: 0.65, Mythril Spine: 0.45, Troll Heart: 0.40)"] --> Surgery

    Surgery --> Success["Clean Success\n(Part Installed, Minor Bleed 1.5-4.0 ml/tick, Low Infection)"]
    Surgery --> Mishap["Surgical Failure\n(Severe Bleed 12-35 ml/tick, High Infection Risk, Chronic Pain)"]
```

### Crafting Workstations
- **Artisan Workbench:** Carves natural `IronwoodPegLeg` ($30$ ironwood units, Crafting skill $2$).
- **Dwarven Forge:** Casts `DwarvenClockworkArm` and `DwarvenClockworkLeg` ($4\text{--}6$ brass/bronze bars, $2$ mana shards, Crafting $8$). Forges `MythrilRunicSpine` ($5$ mythril bars, $4$ shards, Crafting $12$, Arcana $8$).
- **Runic Altar:** Enchants `ArcaneGolemArm` ($40$ granite blocks, $6$ shards, Arcana $10$) and `DragonEyeJewel` ($1$ gold mounting, $8$ wyrm shards, Arcana $14$).
- **Flesh-Weaver Crucible:** Infuses organic monster tissue for `TrollBloodHeartGraft` ($1.5\text{ kg}$ troll myocardium, $6$ shards, Arcana $12$).

---

## 5. Continuous Pharmacokinetics & Need Coupling (`AlchemicalPharmacokineticsEngine.cs`)

High-fantasy draughts follow a continuous two-compartment pharmacokinetic model solving the differential equations of blood absorption and tissue clearance:

$$\frac{dC_b}{dt} = -K_e \cdot C_b - K_{bt} \cdot (C_b - C_t)$$

$$\frac{dC_t}{dt} = K_{bt} \cdot (C_b - C_t) - K_m \cdot C_t$$

```mermaid
flowchart LR
    Ingest["Ingest Dose\n(Dwarven Ale, Moon Dust, Cinder Tincture)"] --> Blood["Bloodstream Concentration C_b\n(Renal/Hepatic Clearance Ke = 0.00035/s)"]
    Blood -->|Capillary Transfer Kbt| Tissue["Tissue Saturation C_t\n(Metabolic Clearance Km = 0.00045/s)"]
    Tissue --> Joy["Joy Need Boost\n(Damped by Receptor Tolerance)"]
    Tissue --> Pain["Asymptotic Pain Numbness\nReceptor Binding = Ct / (Ct + 0.25)"]
    Tissue --> Motor["Move & Work Speed Multipliers"]
    Blood -.->|If Addicted & C_b < 0.05| Withdrawal["Acute Withdrawal Syndrome\n(Severe Motor Penalties & Mood Drop)"]
```

- **Receptor Tolerance:** Sustained high tissue saturation ($C_t > 0.40$) accumulates tolerance, dampening euphoric joy boosts.
- **Continuous Pain Numbness:** Effective pain reduction follows asymptotic Michaelis-Menten receptor kinetics: $\text{Factor} = 1.0 - (1.0 - \text{Base}) \cdot \frac{C_t}{C_t + 0.25}$.
- **Acute Withdrawal:** If addicted and blood concentration vacates ($C_b < 0.05$), withdrawal progress accumulates up to $1.0$, inflicting $-25$ mood penalties and severe motor tremors.
