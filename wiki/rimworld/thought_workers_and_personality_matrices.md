---
title: "RimWorld Thought Workers & Personality Matrices"
category: "sub-wiki"
status: "active"
last_updated: "2026-10-27"
owner_role: "rimworld-psychology"
depends_on:
  - "wiki/rimworld/README.md"
---

# Thought Workers & Personality Matrices

[Wiki Home](../README.md) > [RimWorld Sub-Wiki](README.md) > Thoughts & Personality

---

## 1. Situational Thoughts vs Memory Pools

Project Chimera partitions psychological thoughts into two zero-allocation structures:
1. **Situational Thoughts (`SituationalThoughtEvaluator.cs`):** Evaluated every tick from the pawn's current physical state, clothing, light level, room quality, and weather. No memory records are allocated; calculated pure and ephemeral.
2. **Thought Memories (`ThoughtMemoryPool.cs`):** Blittable unmanaged struct records (`ThoughtMemoryRecord`) stored in a circular buffer ($N=32$) representing event-driven psychological impressions that decay exponentially over time.

---

## 2. Exponential Decay & Stacking Dynamics

Memories decay according to radioactive half-life formulas:

$$\text{Offset}(t) = \text{InitialOffset} \times e^{-\lambda t} \times \text{StackMultiplier}$$

$$\lambda = \frac{\ln(2)}{t_{\text{half}}}$$

Multiple stacked thoughts (e.g. repeated insults or witnessing multiple deaths) obey diminishing returns:

$$\text{StackValue}(n) = \text{BaseValue} \times n^{0.6}$$

For social slights and insults, sequential stacking uses an explicit attenuation multiplier ($0.90^k$).

---

## 3. Personality Dimensions: The Big Five & Trait Bitmasks

Pawn personality combines discrete RimWorld traits with continuous **Five Factor Model (Big Five)** dimensions $[0.0, 1.0]$:

| Dimension | RimWorld Behavioral Translation | Extreme Low ($0.0$) | Extreme High ($1.0$) |
|---|---|---|---|
| **Neuroticism** | Emotional volatility, break risk, insult sensitivity | Iron-willed, stoic | Volatile, neurotic, panic-prone |
| **Agreeableness** | Social warmth, forgiveness, insult provocation | Abrasive, confrontational | Kind, empathetic, peacemaker |
| **Conscientiousness** | Work ethic, organization, cleaning drive | Lazy, procrastinator | Industrious, fastidious |
| **Extraversion** | Need for social recreation, chitchat frequency | Loner, reclusive | Social butterfly, party lover |
| **Openness** | Fascination with research, ideoligion tolerance | Dogmatic, traditionalist | Curious, intellectual, adaptable |

---

## 4. Trait Moral Reaction Inversions

Traits alter or invert how a pawn emotionally experiences the world:

```mermaid
flowchart LR
    Event["Raw Event (e.g. Witnessed Death)"]
    TraitCheck{"Pawn Traits"}
    Normal["Standard Pawn: -5.0 Mood Penalty"]
    Bloodlust["Bloodlust: +8.0 Mood Thrill!"]
    Psychopath["Psychopath: 0.0 (Indifferent)"]

    Event --> TraitCheck
    TraitCheck -->|Normal| Normal
    TraitCheck -->|Bloodlust| Bloodlust
    TraitCheck -->|Psychopath| Psychopath
```

- **Cannibal:** Eating human meat yields $+15.0$ mood (Cannibal Feast) instead of $-15.0$ horror.
- **Masochist:** Inverts physical pain from $-20.0$ to $+20.0$ ecstasy.
- **Night Owl:** Inverts circadian comfort; daylight (11:00-18:00) gives $-10.0$; night hours (23:00-06:00) give $+16.0$.
- **Undergrounder:** Immune to cabin fever; prefers interior rooms ($+5.0$) and dislikes wide open skies ($-8.0$).
