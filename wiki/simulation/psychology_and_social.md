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
  - "src/Chimera.Core/Micro/Needs/ContinuousNeedCurves.cs"
  - "src/Chimera.Core/Micro/Needs/PawnNeedTracker.cs"
  - "src/Chimera.Core/Micro/Thoughts/ThoughtDefRegistry.cs"
  - "src/Chimera.Core/Micro/Thoughts/SituationalThoughtEvaluator.cs"
  - "src/Chimera.Core/Micro/Mental/AdvancedMentalBreakSystem.cs"
  - "src/Chimera.Core/Micro/Mental/MentalBreakDirective.cs"
  - "src/Staging/RimWorldPsychology/Storyteller/StorytellerTensionEngine.cs"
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
- **Mental Break State Machine:** Major, minor, and extreme break thresholds with continuous MTBDays Poisson hazard accumulators.
- **Dynamic Social Webs:** Inter-pawn affinity modeled through multi-variable weighted matrices (ideology, clan feuds, shared history, and neuroses).
- **Narrative Pacing:** Storyteller tension curves (Cassandra, Phoebe, Randy) with psychological sympathy feedback loops.

---

## 2. Continuous Mood Dynamics

Mood tracks toward a target equilibrium calculated from the sum of all active thought memories and physiological need deficits:

$$\text{TargetMood} = \text{BaseMood} + \sum_{i} \text{ThoughtOffset}_i$$

$$\frac{d(\text{Mood})}{dt} = \frac{\text{TargetMood} - \text{Mood}}{\tau}$$

Where $\tau$ is the psychological adaptation time constant ($12\%\text{ rise/hour}, 8\%\text{ fall/hour}$).

```mermaid
stateDiagram-v2
    [*] --> Content: Mood > 0.50
    Content --> Stressed: Mood < 0.35 (Minor Break Risk)
    Stressed --> Distressed: Mood < 0.20 (Major Break Risk)
    Distressed --> ExtremeBreakRisk: Mood < 0.05 (Extreme Break Risk)

    Stressed --> MinorBreak: MTBDays Poisson Triggered
    Distressed --> MajorBreak: MTBDays Poisson Triggered
    ExtremeBreakRisk --> ExtremeBreak: Berserk / FireStartingSpree / Catatonia

    MinorBreak --> Content: Catharsis (+0.40 Mood Boost)
    MajorBreak --> Content: Catharsis (+0.50 Mood Boost)
    ExtremeBreak --> Content: Catharsis (+0.60 Mood Boost)
```

---

## 3. Physiological Needs & Chemical Dependency Engine (`PawnNeedTracker.cs`)

Located in [`src/Chimera.Core/Micro/Needs/`](../../src/Chimera.Core/Micro/Needs/):
- **Allometric Metabolic Nutrition:** Food consumption scales via Kleiber's Law ($M \propto \text{Mass}^{0.75} \times \text{Exertion}$).
- **Recreation Boredom & Tolerance:** Repeated recreation in the same category builds tolerance $\in [0.0, 1.0]$, reducing joy yield down to a $15\%$ floor:
  $$\text{EffectiveJoy} = \text{RawJoy} \times (1.0 - \text{Tolerance} \times 0.85)$$
- **Cabin Fever Curve:** Outdoors exposure decays indoors and recovers under open sky; exposure $< 0.20$ triggers continuous non-linear mood penalties scaling to $-15.0$:
  $$\Delta_{\text{cabin}} = -15.0 \times \left(\frac{0.20 - \text{Outdoors}}{0.20}\right)^{1.3}$$
- **Chemical Addiction & Withdrawal:** Unmanaged struct records track blood saturation, addiction level, and tolerance. Withdrawal begins once saturation falls below the $0.15$ craving buffer:
  $$\text{Severity} = \text{AddictionLevel} \times \left(\frac{0.15 - \text{Saturation}}{0.15}\right)$$

---

## 4. Situational & Trait Psychology Profiles (`TraitPsychologyProfile.cs`)

Located in [`src/Chimera.Core/Micro/Thoughts/`](../../src/Chimera.Core/Micro/Thoughts/):
- **Trait Flags:** `Bloodlust`, `Psychopath`, `Cannibal`, `Masochist`, `Wimp`, `NightOwl`, `Undergrounder`, `Greedy`, `Jealous`, `IronWilled`, `Steadfast`, `Nervous`, `Volatile`, `TooSmart`, `Pyromaniac`, `Abrasive`, `Kind`.
- **Big Five Continuous Dimensions:** Neuroticism, Agreeableness, Conscientiousness, Extraversion, Openness $[0.0, 1.0]$.
- **Inverted & Filtered Moral Reactions:**
  - `Bloodlust`: $+12.0$ mood on kill, $+8.0$ mood on witnessing death.
  - `Cannibal`: $+15.0$ mood when eating human meat; immune to butchering penalties.
  - `Psychopath`: Immune to death witnessing, organ harvesting, and butchering penalties.
  - `Masochist`: Inverts pain penalties into positive mood boosters up to $+20.0$.
  - `Night Owl`: $-10.0$ during daylight hours (11:00-18:00), $+16.0$ at night (23:00-06:00).

---

## 5. Unmanaged Social Matrix & Social Interactions (`UnmanagedSocialMatrix.cs`)

Located in [`src/Staging/RimWorldPsychology/Social/`](../../src/Staging/RimWorldPsychology/Social/):
- **Pairwise Affinity:** Fixed-capacity struct records store base opinion $[-100.0, +100.0]$, ideological compatibility, personality compatibility, romance attraction, and interaction counts.
- **Romance Attempt Probability:** Continuous function of net opinion, attraction, and partner status:
  $$P(\text{Romance}) = \left(0.05 + 0.75 \times \frac{\text{Opinion} - 5}{95}\right) \times (0.2 + 1.6 \times \text{Attraction}) \times (1.0 + 0.5 \times \text{Compatibility})$$
- **Social Fight Risk:** Escalates when an insult occurs with low target opinion and volatile/abrasive traits:
  $$P(\text{Fight}) = \left(0.05 + 0.35 \times \frac{-\text{Opinion}}{100}\right) \times \text{TraitMultiplier}$$

---

## 6. Advanced Mental Break System (`AdvancedMentalBreakSystem.cs`)

Located in [`src/Chimera.Core/Micro/Mental/`](../../src/Chimera.Core/Micro/Mental/):
- **MTBDays Poisson Hazard Accumulator:** Hazard rate scales with depth below threshold:
  $$\lambda = \frac{1}{\text{BaseMTBTicks}} \times \left(1.0 + 2.5 \times \frac{\text{Threshold} - \text{Mood}}{\text{Threshold}}\right)$$
  - Minor MTB: 3.0 days ($180,000$ ticks).
  - Major MTB: 1.5 days ($90,000$ ticks).
  - Extreme MTB: 0.6 days ($36,000$ ticks).
- **Actionable Directives (`MentalBreakDirective`):** Emits concrete behavioral directives (e.g. `FireStartingSpree` for Pyromaniacs, `BingingFood` for Gourmands, `Berserk` for Bloodlust/Neurotic, `Catatonia` for Wimps).
- **Catharsis Recovery:** Post-break recovery adds an exponential decaying Catharsis thought ($+40$ for minor, $+50$ for major, $+60$ for extreme) with $100,000$-tick half-life.

---

## 7. Storyteller Tension Pacing Engine (`StorytellerTensionEngine.cs`)

Located in [`src/Staging/RimWorldPsychology/Storyteller/`](../../src/Staging/RimWorldPsychology/Storyteller/):
- **Classic Pacing Curves:**
  - `CassandraClassic`: 4.6-day on-phase tension ramp to peak, major incident, followed by 6.0-day lull cooldown.
  - `PhoebeChillax`: 8.0-day on-phase followed by 12.0-day lull.
  - `RandyRandom`: Stochastic continuous Poisson tension pulses with random spike distribution.
- **Raid Points & Colony Wealth Scaling:**
  $$\text{Points} = (\text{PawnCount} \times 40 + \text{ColonyWealth} \times 0.005) \times \text{Difficulty} \times \text{MoodSympathyDampener}$$
- **Psychological Sympathy Dampening:** When colony average mood falls below $0.25$, storyteller scales down threat points by up to $50\%$ and suppresses lethal crises to avoid cascading colony doom.

---

## 8. Colonist 3D Thought Bubbles & Dynamic Social Webs (`ColonistVisualThoughtEngine.cs`)

Located in [`src/Chimera.Core/Micro/Mental/`](../../src/Chimera.Core/Micro/Mental/):
- **3D World-Space Head Anchoring:** Blittable unmanaged struct `ColonistVisualThoughtState` (40 bytes) tracks real-time spatial head coordinates:
  $$\vec{X}_{\text{anchor}} = \vec{X}_{\text{pawn}} + (0, 2.2, 0)$$
- **Continuous Need Tracking:** Monitors physiological and psychological needs across 60Hz discrete ticks:
  - `FoodSaturation` $[0.0, 1.0]$: Depletes at $1.2 \times 10^{-5}/\text{tick}$; triggers starvation penalties when $< 0.15$.
  - `RestEnergy` $[0.0, 1.0]$: Recovers during bed sleep; depletes during physical labor and mining.
  - `JoyLevel` $[0.0, 1.0]$: Driven by musical performance, dwarven ale consumption, and social recreation.
  - `AcuteClaustrophobiaSeverity` $[0.0, 1.0]$: Applied to humans/elves in low ceilings ($\le 2$ voxels); dwarfs are immune in vaulted caverns.
- **Bilateral Social Opinion Matrix:** Pairwise opinion offsets $[-100.0, +100.0]$ dynamically adjusted by shared labor, deep conversations, dining together, or insult confrontations.
- **Staged Mental Break Cascades:** Minor (Sad Wander, Hide in Room), Major (Food Binge, Tantrum smashing furniture), Extreme (Berserk assault, Catatonic collapse).
- **0-Byte Steady-State GC Alloc:** All visual thought records, bubble durations, and reticle look-at vectors evaluated in unmanaged memory without heap churn.

