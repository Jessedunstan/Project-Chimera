---
title: "RimWorld Storyteller Tension Curves & Psychological Feedback"
category: "sub-wiki"
status: "active"
last_updated: "2026-10-27"
owner_role: "rimworld-psychology"
depends_on:
  - "wiki/rimworld/README.md"
---

# Storyteller Tension Curves & Psychological Feedback

[Wiki Home](../README.md) > [RimWorld Sub-Wiki](README.md) > Storyteller Pacing

---

## 1. Classical Storyteller Pacing Cycles

RimWorld storytellers regulate dramatic pacing using tension cycles with alternating on-phases and lull recovery windows:

```mermaid
flowchart TD
    subgraph Cassandra["Cassandra Classic (Sawtooth Tension)"]
        C1["On-Phase: 4.6 Days Linear Ramp (0.0 -> 1.0 Tension)"] --> C2["Peak Incident: Major Threat (Raid / Manhunters)"]
        C2 --> C3["Lull Phase: 6.0 Days Recovery Window"]
        C3 --> C1
    end

    subgraph Phoebe["Phoebe Chillax (Extended Peace)"]
        P1["On-Phase: 8.0 Days Gentle Ramp"] --> P2["Major Threat Event"]
        P2 --> P3["Lull Phase: 12.0 Days Deep Recovery"]
        P3 --> P1
    end

    subgraph Randy["Randy Random (Stochastic Pulses)"]
        R1["Continuous Hourly Poisson Rolls (5% Threat, 5% Boon)"]
        R2["Unpredictable Clusters & Droughts"]
    end
```

---

## 2. Threat Points Calculation & Wealth Scaling

Incident severity is governed by raid threat points calculated continuously from colony assets:

$$\text{Points}_{\text{base}} = (\text{PawnCount} \times 40.0 + \text{ColonyWealth} \times 0.005) \times \text{DifficultyMultiplier}$$

---

## 3. Psychological Sympathy Feedback Loop

In vanilla RimWorld, the storyteller secretly tracks colony stress. Chimera codifies this as an explicit continuous **Psychological Sympathy Dampener**:

$$\text{MoodMultiplier} = 1.0 - 0.50 \times \left(\frac{0.25 - \text{ColonyMood}}{0.25}\right) \quad (\text{for ColonyMood} < 0.25)$$

- When average colony mood drops below $0.25$ (mass mental break imminent), threat points are scaled down by up to $50\%$.
- Lethal raids are suppressed in favor of psychological or economic challenges.
- When colony mood exceeds $0.75$ (thriving complacency), threat points gain a $+15\%$ escalation bonus.

---

## 4. Ideoligion Dogma & Storyteller Coupling (`IdeoligionStorytellerCoupler.cs`)

The collective religious census of the settlement directly modulates incident generation probabilities, social friction, and colonist siege fortitude:

```mermaid
flowchart LR
    Pawns["Colony Faith Profiles\n(Meme, Devotion)"] --> Census["IdeoligionStorytellerCoupler.ComputeCensus\n(Dominant Meme, Average Devotion, Shannon Heretical Entropy)"]
    Census --> Modifiers["IdeologyStorytellerModifiers\n(Zero Heap Allocations)"]
    
    Modifiers --> Fights["Social Fight Risk Multiplier\n(Up to 2.2x if Heretical Entropy > 0.35)"]
    Modifiers --> Stoicism["Mental Break Resistance\n(Down to 0.65x from Martyrdom Conviction)"]
    Modifiers --> Incidents["Dogma-Specific Incident Weights\n(BloodTribe raids +15%, TreeWeaver pilgrims +25%)"]
```

### Dogmatic Adaptations
- **Heretical Entropy ($\mathcal{H}$):** Normalized Shannon entropy across the 6 faith memes: $\mathcal{H} = -\frac{1}{\log_2(6)} \sum p_i \log_2(p_i)$. Colonies with fractured, opposing beliefs ($\mathcal{H} > 0.35$) suffer up to $2.2\times$ higher social fight eruption risks.
- **Martyrdom Conviction:** Adherents of martial and subterranean dogmas (`BloodTribe`, `EarthForge`) exhibit elevated stoicism, dampening panic mental break hazards down to $0.65\times$ during active enemy raids.
- **Dogma-Specific Narrative Bias:**
  - `BloodTribe`: Attracts rival warlord raids seeking battle glory ($+15\%$ raid points, $+20\%$ hostile incident frequency).
  - `EarthForge`: Hardier against cave-in distress; attracts underground tremor and cavern breach incidents.
  - `TreeWeaver`: Attracts wandering druidic shamans, animal boons, and peaceful pilgrim caravans ($+25\%$ positive incidents).
  - `SunlightPurity`: Attracts merchant guild caravans ($+15\%$ positive incidents); solar eclipses induce acute collective gloom.
