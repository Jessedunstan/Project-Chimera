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
