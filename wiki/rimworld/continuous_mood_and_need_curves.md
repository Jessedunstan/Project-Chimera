---
title: "RimWorld Continuous Mood & Physiological Need Curves"
category: "sub-wiki"
status: "active"
last_updated: "2026-10-27"
owner_role: "rimworld-psychology"
depends_on:
  - "wiki/rimworld/README.md"
  - "wiki/simulation/slider_math_engine.md"
---

# Continuous Mood & Physiological Need Curves

[Wiki Home](../README.md) > [RimWorld Sub-Wiki](README.md) > Mood & Needs

---

## 1. Continuous Mood Equilibrium

In Project Chimera, mood is modeled as a normalized continuous value $[0.0, 1.0]$. Rather than stepping discontinuously, mood continuously chases a **Target Mood Equilibrium** governed by active thoughts and need levels:

$$\text{TargetMood} = \text{BaselineMood} + \frac{\sum \text{MoodOffsets}}{100}$$

$$\frac{d(\text{Mood})}{dt} = \frac{\text{TargetMood} - \text{Mood}}{\tau}$$

### 1.1 Seeker Velocity Limits
- **Seeker Rise Rate:** $0.12\text{ / hour} \rightarrow 0.12 / 2,500\text{ ticks} = 4.8 \times 10^{-5}\text{ / tick}$.
- **Seeker Fall Rate:** $0.08\text{ / hour} \rightarrow 0.08 / 2,500\text{ ticks} = 3.2 \times 10^{-5}\text{ / tick}$.
- **Sleep Freezing:** While sleeping, mood progression freezes, preserving emotional state across rest cycles.

---

## 2. Allometric Metabolic Food Consumption

Unlike RimWorld's flat food consumption per day, Chimera models caloric demand using **Kleiber's Law** combined with real-time physical exertion:

$$\text{DecayRate} = \text{BaseRate} \times \left(\frac{\text{BodyMassKg}}{70}\right)^{0.75} \times (1.0 + 1.2 \times \text{Exertion})$$

- At rest ($70\text{ kg}$): Consumes $1.0\text{ saturation / day}$.
- Heavy Labor / Combat Sprint ($1.0\text{ exertion}$): Consumes $2.2\text{ saturation / day}$.
- Large Creatures ($140\text{ kg}$): Consumes $1.68\text{x}$ more food than baseline.

---

## 3. Recreation Boredom & Tolerance Decay

Pawns build continuous tolerance $\in [0.0, 1.0]$ to repeated recreation kinds (`Social`, `Dexterity`, `Literary`, `Meditative`, `Chemical`, `Gluttonous`, `Music`):

$$\text{EffectiveJoy} = \text{RawJoy} \times (1.0 - \text{Tolerance} \times 0.85)$$

- When tolerance reaches $1.0$, the activity still yields a $15\%$ satisfaction floor.
- Tolerance decays continuously with a 2-day half-life when the activity is unused.

---

## 4. Non-Linear Cabin Fever Curve

Outdoors exposure $[0.0, 1.0]$ tracks whether a pawn is under open sky:
- **Indoors:** Decays by $0.5\text{ / day}$.
- **Outdoors:** Recovers by $2.0\text{ / day}$.
- **Mood Impact:** Exposure $\ge 0.20$ is completely neutral ($0.0$). Below $0.20$, penalty escalates non-linearly to $-15.0$:

$$\Delta_{\text{cabin}} = -15.0 \times \left(\frac{0.20 - \text{Outdoors}}{0.20}\right)^{1.3}$$

---

## 5. Chemical Dependency & Withdrawal Kinetics

Tracked substances: `Psychite`, `WakeUp`, `GoJuice`, `Alcohol`, `Smokeleaf`.
- **Saturation:** Decays exponentially with substance half-life ($0.5\text{ to }1.0\text{ days}$).
- **Addiction:** Builds up when doses are consumed while already saturated. Decays over $30\text{ days}$ during abstinence.
- **Craving Buffer & Withdrawal:** In RimWorld, withdrawal only sets in once saturation drops below $0.15$:

$$\text{Severity} = \text{AddictionLevel} \times \left(\frac{0.15 - \text{Saturation}}{0.15}\right) \quad (\text{for Saturation} < 0.15)$$

$$\Delta_{\text{withdrawal}} = -\text{MaxPenalty} \times \text{SmoothStep}(0.0, 1.0, \text{Severity})$$
