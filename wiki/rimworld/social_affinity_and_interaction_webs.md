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

---

## 4. Adventure Mode Social Dialogue Engine

The adventure mode social dialogue engine (`AdventureSocialDialogueEngine.cs`) bridges pairwise opinion $[-100..+100]$, Big Five personality vectors, and ideological compatibility $[-1.0..+1.0]$ into deterministic NPC speech directive tokens and emotional tone states:

```mermaid
flowchart TD
    Hero["Hero Conversational Action\n(Topic, Charisma, Compatibility)"] --> Eval["AdventureSocialDialogueEngine.EvaluateDialogue\n(Zero Heap Allocations)"]
    Traits["NPC Big Five & Traits\n(Bloodlust, Abrasive, Neurotic)"] --> Eval
    Opinion["Pairwise Opinion Matrix\n([-100.0, +100.0])"] --> Eval
    
    Eval --> Tone["Response Tone\n(WarmlyWelcoming, ReservedPolite, ColdDismissive,\nAggressiveHostile, AmorousInfatuated, FanaticalZeal)"]
    Eval --> Directive["Directive Token\n(WarmAgreement, InformationGranted, AidRefused,\nDogmaAligned, HeresyCondemned, BrawlInitiated)"]
    Eval --> Consequence["Psychological Consequences\n(Thought Memories, Opinion Deltas, Social Brawl Triggers)"]
```

### Directive Evaluation Continuum
- **Greeting:** High opinion ($\ge 25$) yields `WarmlyWelcoming` tone and `ThoughtMemoryDefId.Chitchat`. Severe hostility ($\le -25$) yields `ColdDismissive` refusal and `ThoughtMemoryDefId.Slighted`.
- **Ideological Debate:** Compatible dogmas ($\ge +0.35$) award `DogmaAligned` with $+15$ to $+25$ opinion. Incompatible dogmas ($\le -0.35$) trigger `HeresyCondemned` with $-20$ opinion penalty and elevated brawl risk for `Bloodlust` pawns.
- **Flirtatious Banter:** Continuous attraction scoring: $S = 0.40 \cdot \text{Opinion} + 50.0 \cdot \text{Attraction} + 30.0 \cdot \text{Charisma}$. Scores $\ge 45$ grant `FlirtAccepted` with `ThoughtMemoryDefId.HoneymoonPhase`; rebuffs generate `ThoughtMemoryDefId.RebuffedRomance`.
- **Provoke Insult:** Applies base $-25$ opinion penalty. If the target has `Bloodlust` or `Abrasive` traits, fight escalation risk surges ($\ge 0.70$), returning `DialogueDirectiveToken.BrawlInitiated` and triggering immediate physical combat.

---

## 5. Physical Social Brawl Combat Resolution

When an insult escalates into physical violence, `SocialBrawlCombatResolver.cs` evaluates unarmed strikes (punches, hooks, kicks, headbutts) directly against the Dwarf Fortress `DfBodyPartAnatomy` multi-layer tissue continuum (Skin, Fat, Muscle, Bone) via the Universal Kinetic Striker Engine:

```mermaid
flowchart LR
    Brawl["BrawlStrikeAttempt\n(Jab, HeavyHook, Kick, Headbutt)"] --> Striker["Blunt StrikerGeometry\n(Mass: 3.0-8.5kg, Area: 1800-4500mm², Sharpness: 0.02)"]
    Striker --> Shear["Deceleration Shear Stress\nτ = (momentum * sharpness) / (area * dt)"]
    Shear --> Tissue["DfAnatomicalDamageEvaluator\nConcentric Tissue Compression"]
    Tissue --> Skin["Layer 0: Skin Contusion"]
    Tissue --> Fat["Layer 1: Subcutaneous Hematoma"]
    Tissue --> Muscle["Layer 2: Muscle Strain / Bleed"]
    Tissue --> Bone["Layer 3: Bone Fracture (>95 J Brawler)"]
```

### Unarmed Striker Parameters
- **Jab Punch:** $m = 3.0\text{ kg}$, $v = 7.5\text{ m/s}$, $A = 1800\text{ mm}^2$, pure blunt sharpness $0.02$.
- **Heavy Hook:** $m = 4.8\text{ kg}$, $v = 6.0\text{ m/s}$, $A = 2400\text{ mm}^2$, pure blunt sharpness $0.02$. Brawler trait multiplies striking velocity by $1.25\times$.
- **Blunt Shockwave Mechanics:** Pure blunt strikes do not cause edge laceration; they induce plastic strain in Skin (Layer 0) and Fat (Layer 1), concentrating acoustic shockwaves into Muscle (Layer 2). Impacts exceeding $95\text{ J}$ from brawlers can fracture skeletal bone (e.g. nasal bone or ribs). Cumulative pain exceeding $0.80$ induces physical knockout, concluding the brawl without fatal dismemberment.
