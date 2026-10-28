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
