---
title: "RimWorld to Chimera Core Continuous Slider Mapping"
category: "sub-wiki"
status: "active"
last_updated: "2026-10-27"
owner_role: "rimworld-psychology"
depends_on:
  - "wiki/rimworld/README.md"
  - "wiki/simulation/slider_math_engine.md"
---

# RimWorld to Chimera Core Continuous Slider Mapping

[Wiki Home](../README.md) > [RimWorld Sub-Wiki](README.md) > Slider Mapping

---

## 1. Universal Parameter Mapping Table

Every discrete RimWorld stat, need decay rate, and mood threshold maps into strongly-typed `SliderId` floats in `Chimera.Core`:

| RimWorld Stat / Def | Chimera Core `SliderId` | Range | Physical Meaning & Math Formula |
|---|---|---|---|
| `Need_Food.CurLevel` | `MicroMoodHungerRate` | $[0.0, 1.0]$ | Caloric saturation; consumed via Kleiber's Law ($M \propto \text{Mass}^{0.75} \times \text{Exertion}$). |
| `Need_Rest.CurLevel` | `MicroMoodRestExhaustionRate` | $[0.0, 1.0]$ | Neural energy; decays awake, restored by bed comfort during sleep. |
| `Need_Joy.CurLevel` | `MicroMoodJoyDepletionRate` | $[0.0, 1.0]$ | Recreation fulfillment; dampened by kind-specific tolerance ($15\%$ floor). |
| `Need_Comfort.CurLevel` | `BioComfortLevel` | $[0.0, 1.0]$ | Physical ergonomic comfort; asymptotic approach ($t_{1/2}=25\text{s}$). |
| `Need_Beauty.CurLevel` | `BioBeautyLevel` | $[-1.0, 1.0]$ | Visual aesthetic satisfaction; fast eye adaptation ($t_{1/2}=5\text{s}$). |
| `Need_Outdoors.CurLevel` | `BioOutdoorsLevel` | $[0.0, 1.0]$ | Open sky exposure; triggers non-linear cabin fever below $0.20$. |
| `Hediff_Pain.TotalPain` | `MicroPainLevel` | $[0.0, 1.0]$ | Physical pain; $-20$ mood offset, or $+20$ for Masochists. |
| `Trait.Neuroticism` | `SocialNeuroticismEvaluator` | $[0.0, 1.0]$ | Big Five Neuroticism; shifts break thresholds and insult scaling. |
| `Trait.Agreeableness` | `SocialAgreeablenessEvaluator` | $[0.0, 1.0]$ | Big Five Agreeableness; modulates hostility bias and fight eruption. |
| `PawnCapacity_Consciousness` | `BioCapacityConsciousness` | $[0.0, 1.0]$ | Brain/Heart/Lung/Blood vitality; $0.0$ causes instantaneous death. |
| `PawnCapacity_Moving` | `BioCapacityMoving` | $[0.0, 1.0]$ | Leg/Spine/Consciousness efficiency; scales voxel walk speed. |
| `PawnCapacity_Manipulation` | `BioCapacityManipulation` | $[0.0, 1.0]$ | Arm/Hand/Sight dexterity; scales block placing, mining, and crafting. |
| `Storyteller.Tension` | `StorytellerTensionLevel` | $[0.0, 1.0]$ | Real-time narrative stress; drives threat incident probabilities. |
| `Colony.Wealth` | `MacroColonyWealth` | $[0.0, \infty)$ | Market valuation of items, structures, and pawns for raid sizing. |

---

## 2. Multi-Slider Tuning Invariants

1. **Deterministic Update Order:** Needs $\rightarrow$ Health Capacities $\rightarrow$ Situational Thoughts $\rightarrow$ Memory Decays $\rightarrow$ Target Mood $\rightarrow$ Seeker Differential $\rightarrow$ Mental Break Hazard.
2. **Normalized Clamping:** All slider inputs are clamped via `Math.Clamp(value, min, max)` to prevent numerical instability or floating-point runaway.
3. **Model-View Isolation:** Presentation views read snapshot buffers (`DoubleBufferedSnapshot<PawnSnapshot>`) with zero mutability or thread locks.
