---
title: "RimWorld Simulation Engine Sub-Wiki"
category: "sub-wiki"
status: "active"
last_updated: "2026-10-27"
owner_role: "rimworld-psychology"
depends_on:
  - "wiki/README.md"
  - "wiki/simulation/psychology_and_social.md"
  - "wiki/simulation/slider_math_engine.md"
---

# RimWorld Simulation Sub-Wiki (Micro-Psychology & Pawn Engine)

[Wiki Home](../README.md) > RimWorld Sub-Wiki

Welcome to the dedicated **RimWorld Simulation Engine Knowledge Base** for Project Chimera. This sub-wiki codifies how all biological, psychological, social, and narrative systems in RimWorld operate, how they interconnect, and how they are translated into high-performance, zero-allocation C# (.NET 8.0) using continuous mathematical sliders and 3D voxel representations.

---

## 1. Systemic Architecture & Linkage Map

RimWorld's brilliance lies not in isolated mechanics, but in the tight circular feedback loops between anatomy, needs, emotions, social bonds, and narrative pacing:

```mermaid
flowchart TD
    subgraph PhysicalAnatomy["1. Physical Anatomy & Hediffs"]
        BodyTree["BodyPart Tree (28 Bones/Organs)"] --> Health["Part Health & Hediffs"]
        Health --> Capacities["Pawn Capacities\n(Consciousness, Moving, Manipulation, Sight)"]
        Health --> Pain["Physical Pain Level [0, 1]"]
    end

    subgraph PhysiologicalNeeds["2. Needs & Dependencies"]
        Food["Food Saturation (Kleiber's Law)"]
        Rest["Rest Energy (Fatigue/Sleep)"]
        Joy["Recreation (Tolerance Boredom)"]
        Comfort["Comfort (Asymptotic Approach)"]
        Beauty["Beauty (Ambient Lux/Cells)"]
        Outdoors["Outdoors (Cabin Fever Curve)"]
        Drugs["Chemical Addiction & Withdrawal"]
    end

    subgraph ThoughtsAndEmotions["3. Thoughts & Continuous Mood"]
        SituationalThoughts["Situational Evaluator\n(Darkness, Table, Clothes, Rooms)"]
        MemoryPool["Thought Memory Pool\n(Exponential Decay & Log Stacking)"]
        Pain --> SituationalThoughts
        PhysiologicalNeeds --> SituationalThoughts
        TargetMood["Target Equilibrium Mood"]
        SituationalThoughts --> TargetMood
        MemoryPool --> TargetMood
        CurrentMood["Continuous Mood [0, 1]\n(dMood/dt = (Target - Mood)/tau)"]
        TargetMood --> CurrentMood
    end

    subgraph PersonalityTraits["4. Personality & Traits"]
        Traits["18 Trait Bitmasks\n(Bloodlust, Cannibal, Pyromaniac, NightOwl)"]
        BigFive["Big Five Continuous Dimensions\n(Neuroticism, Agreeableness, etc.)"]
        Traits --> BreakThresholds["Dynamic Break Thresholds\n(Minor: 0.35, Major: 0.20, Extreme: 0.05)"]
        BigFive --> BreakThresholds
        Traits --> MoralReactions["Moral Reaction Inversions\n(Kill thrilled, Pain enjoyed)"]
        MoralReactions --> MemoryPool
    end

    subgraph MentalBreakEngine["5. Mental Break Engine"]
        CurrentMood --> HazardAccumulator["MTBDays Poisson Hazard Accumulator\n(lambda = (1 + 2.5*depth)/MTB)"]
        BreakThresholds --> HazardAccumulator
        HazardAccumulator --> BreakDirective["Mental Break Directive\n(Berserk, FireSpree, FoodBinge, Catatonia)"]
        BreakDirective --> Catharsis["Catharsis Thought (+40/+50/+60 Mood)"]
        Catharsis --> MemoryPool
    end

    subgraph SocialWeb["6. Dynamic Social Web"]
        PairwiseMatrix["Pairwise Social Affinity Matrix\n(Base Opinion [-100, 100], Attraction)"]
        Interactions["Social Interactions\n(Chitchat, Deep Talk, Slight, Insult, Romance)"]
        PairwiseMatrix --> Interactions
        CurrentMood --> Interactions
        BigFive --> Interactions
        Interactions --> SocialFights["Social Fight Risk Escalation"]
        Interactions --> MemoryPool
    end

    subgraph StorytellerPacing["7. Storyteller Narrative Engine"]
        Storyteller["Storyteller Personality\n(Cassandra, Phoebe, Randy)"]
        ColonyStats["Colony Wealth & Population"]
        ColonyMood["Colony Average Mood"]
        ColonyStats --> RaidPoints["Calculated Raid Points"]
        ColonyMood --> SympathyDampener["Psychological Sympathy Dampening\n(Mood < 0.25 -> 50% threat reduction)"]
        SympathyDampener --> RaidPoints
        Storyteller --> Incidents["Threat & Relief Incidents\n(Raids, Infestations, Traders, DropPods)"]
        RaidPoints --> Incidents
        Incidents --> PhysicalAnatomy
    end
```

---

## 2. Dedicated Sub-Wiki Articles

| Article | Focus & Scope | Core Source Files |
|---|---|---|
| [**1. Creature Anatomy & Hediffs**](creature_anatomy_and_hediffs.md) | Deep breakdown of RimWorld pawns: 2D composite sprite rendering vs 3D Voxel Rig adaptation, BodyPart hierarchy, Hediff damage arrays, and continuous pawn capacities. | `PawnBodyPartDef.cs`, `PawnHealthSet.cs`, `PawnVoxelRigDescriptor.cs` |
| [**2. Continuous Mood & Need Curves**](continuous_mood_and_need_curves.md) | Allometric metabolic consumption (Kleiber's Law), recreation tolerance build-up, non-linear cabin fever, asymptotic comfort/beauty, and chemical withdrawal kinetics. | `ContinuousNeedCurves.cs`, `PawnNeedTracker.cs`, `ChemicalDependencyRecord.cs` |
| [**3. Thought Workers & Personality Matrices**](thought_workers_and_personality_matrices.md) | 38 codified situational and event thoughts, logarithmic stacking, half-life decay, Big Five continuous personality dimensions, and trait moral reaction filters. | `ThoughtDefRegistry.cs`, `TraitPsychologyProfile.cs`, `SituationalThoughtEvaluator.cs` |
| [**4. Mental Break State Machine & Directives**](mental_break_state_machine_and_directives.md) | MTBDays Poisson hazard accumulator, trait-directed break selection, chronic trauma decay with asymptotic floors, actionable directives, and catharsis recovery. | `AdvancedMentalBreakSystem.cs`, `MentalBreakDirective.cs`, `TraumaAndCatharsisSystem.cs` |
| [**5. Social Affinity & Interaction Webs**](social_affinity_and_interaction_webs.md) | Unmanaged pairwise social affinity matrices, romance curves, adventure mode dialogue tree directives, and physical social brawl combat resolution into DF anatomy. | `UnmanagedSocialMatrix.cs`, `SocialInteractionSimulator.cs`, `AdventureSocialDialogueEngine.cs`, `SocialBrawlCombatResolver.cs` |
| [**6. Storyteller Tension & Adaptation**](storyteller_tension_and_adaptation.md) | Tension curves for Cassandra, Phoebe, and Randy; wealth/population raid equations; psychological sympathy dampening; and colony ideoligion dogma census modifiers. | `StorytellerTensionEngine.cs`, `StorytellerIncidentDef.cs`, `IdeoligionStorytellerCoupler.cs` |
| [**7. Slider Mapping & Chimera Core**](slider_mapping_and_chimera_core.md) | Exhaustive mapping of RimWorld XML definitions, stats, and rates into Chimera Core continuous `SliderId` identifiers and deterministic parameters. | `SliderId.cs`, `ISliderModifiable.cs` |
| [**8. High-Fantasy Adaptations: Runic Grafts & Alchemy**](fantasy_adaptations_and_runic_alchemy.md) | Systematic adaptation of synthetic implants into runic prosthetics, surgical risk evaluation, and continuous two-compartment pharmacokinetics for alchemical draughts. | `RunicProstheticsAndGrafts.cs`, `FantasyAlchemicalRegistry.cs`, `FantasyProstheticCraftingRecipes.cs`, `AlchemicalPharmacokineticsEngine.cs` |
| [**9. Unified 3D Locomotion & Voxel Job Driver**](unified_3d_locomotion_and_jobs.md) | Shared 3D locomotion, swept voxel auto-step-up, procedural limb swing, and need-driven 3D pathfinding job driver connecting RimWorld and Rain World creature pipelines. | `UnifiedHumanoidLocomotionEngine.cs`, `PawnJobDriver3D.cs` |
| [**10. Sensory Perception & Ideoligion Dogmas**](sensory_perception_and_ideoligion.md) | Humanoid 3D visual cones, DDA line-of-sight occlusion, acoustic hearing, darkness penetration, high-fantasy faith dogmas, and sacred rituals. | `PawnSensoryPerception.cs`, `IdeoligionDogmaAndRituals.cs` |

---

## 3. The Universal Slider & Math Philosophy

In vanilla RimWorld, many mechanics are discretized XML definitions or step-functions. In Project Chimera, we enforce:
1. **Continuous Scales:** Every emotion, saturation level, tolerance, and bodily capacity is a normalized float $[0.0, 1.0]$ or physical unit.
2. **Smooth Differential Equations:** Mood and asymptotic needs do not jump instantaneously; they follow continuous exponential moving averages:
   $$\frac{d(\text{Mood})}{dt} = \frac{\text{TargetMood} - \text{Mood}}{\tau}$$
3. **Multi-Slider Tuning:** Colony difficulty, pawn resilience, addiction propensity, and social friction are not rigid modes—they are continuous sliders that modulate the underlying physics and psychology seamlessly.
