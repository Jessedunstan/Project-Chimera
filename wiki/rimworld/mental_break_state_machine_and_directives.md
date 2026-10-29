---
title: "RimWorld Mental Break State Machine & Directives"
category: "sub-wiki"
status: "active"
last_updated: "2026-10-27"
owner_role: "rimworld-psychology"
depends_on:
  - "wiki/rimworld/README.md"
---

# Mental Break State Machine & Directives

[Wiki Home](../README.md) > [RimWorld Sub-Wiki](README.md) > Mental Breaks

---

## 1. Break Thresholds & Trait Modifiers

RimWorld defines three mental break intensity tiers:

| Tier | Baseline Threshold | Characteristic Breaks | Recovery Catharsis |
|---|---|---|---|
| **Minor** | $0.35$ ($35\%$) | Binging Food, Insulting Spree, Wandering Sad, Hide in Room | $+40.0$ Mood |
| **Major** | $0.20$ ($20\%$) | Tantrum, Targeted Tantrum, Corpse Obsession, Wandering Psychotic | $+50.0$ Mood |
| **Extreme** | $0.05$ ($5\%$) | Berserk, Fire-starting Spree, Slaughterer, Drug Binge, Catatonia | $+60.0$ Mood |

Trait and neuroticism sliders shift these thresholds dynamically:
- `Iron-willed`: $-0.18$ (Threshold drops to $17\%$)
- `Steadfast`: $-0.09$
- `Nervous`: $+0.08$
- `Volatile`: $+0.15$
- `Too Smart`: $+0.12$
- `Neuroticism` Slider: Linearly offsets thresholds by up to $\pm 0.14$.

---

## 2. MTBDays Poisson Hazard Accumulator

Mental breaks do not trigger the instant mood dips below a threshold. They follow a continuous **Poisson Hazard Model** driven by Mean Time Between Days (MTBDays):

$$\lambda = \frac{1}{\text{BaseMTBTicks}} \times \left(1.0 + 2.5 \times \frac{\text{Threshold} - \text{Mood}}{\text{Threshold}}\right)$$

- **Minor MTB:** 3.0 days ($180,000$ ticks).
- **Major MTB:** 1.5 days ($90,000$ ticks).
- **Extreme MTB:** 0.6 days ($36,000$ ticks).

Each 1Hz simulation tick accumulates $\Delta \text{Hazard} = \lambda \cdot \Delta t$. When $\text{Hazard} \ge 1.0$ or a stochastic roll triggers, the break commences.

---

## 3. Actionable Behavioral Directives (`MentalBreakDirective`)

When a break triggers, the state machine issues an immutable unmanaged `MentalBreakDirective` struct to the pawn AI:

```csharp
public struct MentalBreakDirective
{
    public StagedBreakKind Kind;
    public StagedBreakTier Tier;
    public ulong TargetEntityId;      // For MurderousRage, TargetedTantrum, InsultingSpree
    public long StartTick;
    public long DurationTicks;
    public long RemainingTicks;
    public bool IsViolent;
    public bool AllowsArrest;
    public float CatharsisBonus;
}
```

- **Berserk:** Sets `IsViolent = true`, `AllowsArrest = false`. Creature attacks all living entities in range.
- **FireStartingSpree:** Pyromaniac wanders seeking flammable structures/voxels to ignite.
- **Catatonia:** Wimp or traumatized pawn collapses into coma; duration 2 days.
- **Catharsis:** Upon timer expiration or medical resolution, the pawn gains an exponential decaying Catharsis thought memory ($+40, +50, \text{or } +60$ mood) with a $100,000$-tick half-life.

---

## 4. Enduring Psychological Trauma & Chronic Asymptotes

Unlike temporary situational thoughts, severe psychological trauma (witnessing massacres, surviving cave-ins, suffering amputation without anesthesia) leaves permanent neuro-chemical scars modeled in `TraumaAndCatharsisSystem.cs`:

$$S(t) = S_{\infty} + (S_0 - S_{\infty}) \cdot 2^{-\frac{\Delta t}{t_{\text{half}}}}$$

```mermaid
flowchart LR
    Event["Traumatic Event\n(Massacre, Mutilation, Starvation)"] --> Trauma["ChronicTraumaRecord\n(Initial: S₀ [10..45], Asymptote: S_inf [2..15])"]
    Traits["Neuroticism Slider\n(Multiplies S₀ and S_inf by up to 2.5x)"] --> Trauma
    Trauma --> MoodPen["Persistent Mood Penalty\nS(t) >= S_inf"]
    Trauma --> ThresholdElev["Break Threshold Elevation\nΔThreshold = S(t) * 0.002 (up to +0.08)"]
```

- **Permanent Asymptote ($S_{\infty}$):** Even after years of recovery, the trauma penalty never completely drops to zero.
- **Neurotic Modulation:** Pawns with elevated Neuroticism ($> 0.50$) suffer substantially higher permanent asymptotes ($S_{\infty} \times (1 + 1.5(\text{Neuroticism} - 0.5))$).
- **Psychopath Immunity:** Pawns possessing the `Psychopath` trait ignore trauma from witnessing massacres or losing bonded kin ($S_0 \times 0.10$, $S_{\infty} = 0$).

---

## 5. Dynamic Catharsis Stabilization & Secondary Break Immunity

When an extreme or major mental break concludes, the pawn enters a state of psychological exhaustion and relief captured by `CatharsisState`:

$$C(t) = C_0 \cdot \max\left(0, 1 - \frac{\Delta t}{\text{Duration}}\right)$$

$$\text{HazardMultiplier}(t) = 0.10 + 0.90 \cdot \left(\frac{\Delta t}{\text{Duration}}\right)$$

- **Linear Mood Bonus:** Provides immediate $+40$ (Minor), $+50$ (Major), or $+60$ (Extreme) mood relief that gradually returns to baseline over 3 in-game days ($180,000$ ticks @ 60Hz).
- **Secondary Break Immunity:** During early catharsis, the pawn enjoys a $90\%$ reduction in mental break hazard accumulation ($\text{HazardMultiplier} = 0.10$), preventing destructive feedback loops of repeated consecutive breaks.
