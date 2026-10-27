---
title: "Micro-Psychology, Continuous Mood & Social Webs"
category: "simulation"
status: "stable"
last_updated: "2026-10-27"
owner_role: "rimworld-psychology"
source_files:
  - "src/Chimera.Core/Micro/Psychology/ContinuousMoodModel.cs"
  - "src/Chimera.Core/Micro/Mental/MentalBreakStateMachine.cs"
  - "src/Chimera.Core/Micro/Psychology/ThoughtMemoryPool.cs"
  - "src/Chimera.Core/Micro/Social/SocialAffinityEvaluator.cs"
depends_on:
  - "wiki/architecture/application_block_diagram.md"
  - "wiki/simulation/slider_math_engine.md"
---

# Micro-Psychology, Continuous Mood & Social Webs (RimWorld Layer)

[Wiki Home](../README.md) > Simulation > Psychology & Social

---

## 1. Overview & RimWorld Lineage

Project Chimera models individual pawn psychology on **RimWorld**, evolved to use continuous mathematical sliders:
- **Continuous Mood Curves:** Mood is not an integer state; it is a normalized continuous value $[0.0, 1.0]$ driven by exponential moving averages of active thought memories.
- **Mental Break State Machine:** Major and minor break thresholds with continuous risk accumulators.
- **Dynamic Social Webs:** Inter-pawn affinity modeled through multi-variable weighted matrices (ideology, clan feuds, shared history, and neuroses).

---

## 2. Continuous Mood Dynamics

Mood tracks toward a target equilibrium calculated from the sum of all active thought memories:

$$\text{TargetMood} = \text{BaseMood} + \sum_{i} \text{ThoughtOffset}_i$$

$$\frac{d(\text{Mood})}{dt} = \frac{\text{TargetMood} - \text{Mood}}{\tau}$$

Where $\tau$ is the psychological adaptation time constant.

```mermaid
stateDiagram-v2
    [*] --> Content: Mood > 0.50
    Content --> Stressed: Mood < 0.35 (Minor Break Risk)
    Stressed --> Distressed: Mood < 0.20 (Major Break Risk)
    Distressed --> ExtremeBreakRisk: Mood < 0.05 (Extreme Break Risk)

    Stressed --> MinorBreak: Accumulator Triggered
    Distressed --> MajorBreak: Accumulator Triggered
    ExtremeBreakRisk --> ExtremeBreak: Catatonia / Berserk

    MinorBreak --> Content: Catharsis (+0.40 Mood Boost)
    MajorBreak --> Content: Catharsis (+0.50 Mood Boost)
    ExtremeBreak --> Content: Catharsis (+0.60 Mood Boost)
```

---

## 3. Zero-Allocation Thought Memory Pool (`ThoughtMemoryPool.cs`)

Pawn thoughts (e.g. `AteWithoutTable`, `SleptInCold`, `WitnessedDeath`, `Catharsis`) expire over time:
- Stored in contiguous unmanaged buffers (`Span<ThoughtMemory>`).
- Expired memories are reclaimed via circular index tracking with zero managed heap churn.
- Multiple stacking thoughts obey logarithmic diminishing returns:
  $$\text{StackValue}(n) = \text{BaseValue} \times n^{0.6}$$

---

## 4. Social Affinity & Ideological Compatibility

Inter-pawn relationships are evaluated in [`SocialAffinityEvaluator.cs`](../../src/Chimera.Core/Micro/Social/SocialAffinityEvaluator.cs):

$$\text{Affinity}(A, B) = w_{\text{faith}} \Delta_{\text{faith}} + w_{\text{clan}} \Delta_{\text{clan}} + w_{\text{trait}} \Delta_{\text{trait}} + \text{SharedExperienceScore}$$

- **Ideological Alignment:** Ranges from $+1.0$ (identical religious dogma) to $-1.0$ (opposing heresies).
- **Clan Bias:** Inherited generational affinity or blood feud modifiers.
- **Neuroticism Multiplier:** Highly neurotic pawns experience amplified negative social friction and steeper mood drops during social slights.
