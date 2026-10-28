---
title: "RimWorld Social Affinity & Interaction Webs"
category: "sub-wiki"
status: "active"
last_updated: "2026-10-27"
owner_role: "rimworld-psychology"
depends_on:
  - "wiki/rimworld/README.md"
---

# Social Affinity & Interaction Webs

[Wiki Home](../README.md) > [RimWorld Sub-Wiki](README.md) > Social Web

---

## 1. Unmanaged Pairwise Social Matrix

Inter-pawn relationships are stored in contiguous unmanaged buffers (`SocialRelationshipRecord[32]`) avoiding managed dictionary and string allocations:

$$\text{NetOpinion} = \text{BaseOpinion} + 30.0 \times \Delta_{\text{ideology}} + 20.0 \times \Delta_{\text{personality}} + \text{ChitchatBonus} - \text{InsultPenalties} + \text{MemoryOffsets}$$

- **Base Opinion Range:** $[-100.0, +100.0]$.
- **Ideology Alignment:** $+30$ (identical faith dogma) to $-30$ (abhorrent heresy).
- **Insult Penalties:** Each insult inflicts $-15$ opinion, scaled up to $2\times$ if the recipient has high Neuroticism.

---

## 2. Romance Success Probability Curve

Romance initiation between pawns depends continuously on net opinion, physical attraction $[0.0, 1.0]$, and personality compatibility:

$$P(\text{Romance}) = \left(0.05 + 0.75 \times \frac{\text{Opinion} - 5}{95}\right) \times (0.2 + 1.6 \times \text{Attraction}) \times (1.0 + 0.5 \times \text{Compatibility})$$

- Requires minimum opinion $\ge 5.0$.
- If initiator has an existing partner, probability is dampened to $0.15\times$.
- If target has an existing partner, probability is dampened to $0.10\times$.

---

## 3. Social Fight Risk Escalation

When a negative interaction (insult or slight) occurs, the recipient evaluates whether to retaliate physically:

$$P(\text{Fight}) = \left(0.05 + 0.35 \times \frac{-\text{Opinion}}{100}\right) \times \text{TraitMultiplier}$$

Trait Multipliers:
- `Abrasive`: $+50\%$ fight chance ($1.5\times$).
- `Volatile`: $+40\%$ fight chance ($1.4\times$).
- `Bloodlust`: $+60\%$ fight chance ($1.6\times$).
- `Kind`: $-80\%$ fight chance ($0.2\times$, rarely fights back).
