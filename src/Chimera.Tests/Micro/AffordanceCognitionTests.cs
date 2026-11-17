using System;
using System.Numerics;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Micro.Psychology;
using Chimera.Core.Physics.Affordance;
using Xunit;

namespace Chimera.Tests.Micro;

public class AffordanceCognitionTests
{
    [Fact]
    public void ChildCuriosityPlayDrive_PeaksInYouth_SustainsExploration()
    {
        var childClassifier = new AffordanceConceptClassifier(dialectCohortId: 42, initialAgeYears: 5.0f);
        var youthClassifier = new AffordanceConceptClassifier(dialectCohortId: 42, initialAgeYears: 10.0f);
        var adultClassifier = new AffordanceConceptClassifier(dialectCohortId: 42, initialAgeYears: 30.0f);

        Assert.Equal(0.95f, childClassifier.CuriosityPlayDrive);
        Assert.InRange(youthClassifier.CuriosityPlayDrive, 0.70f, 0.80f);
        Assert.Equal(0.25f, adultClassifier.CuriosityPlayDrive);

        Assert.True(childClassifier.CuriosityPlayDrive > adultClassifier.CuriosityPlayDrive * 3.5f,
            "Child play drive must exceed adult baseline by over 3.5x to motivate physical manipulation.");
    }

    [Fact]
    public void EmpiricalPlay_DiscoversLeverage_ReducesCognitiveEffort()
    {
        var classifier = new AffordanceConceptClassifier(dialectCohortId: 99, initialAgeYears: 6.0f);

        var door = new PhysicalAffordanceTarget(
            targetId: 10,
            category: AffordanceCategory.HingedBarrier,
            material: MaterialId.WoodOak,
            hingeAnchor: new Vector3(0f, 0f, 0f),
            hingeAxis: Vector3.UnitY,
            leverageArmLength: 1.0f);

        // Before play: concept is unknown
        Assert.False(classifier.TryFastPerceptionLookup(AffordanceCategory.HingedBarrier, out _));

        // Interaction 1: Child pushes door during play
        classifier.ProcessPlayInteraction(door, appliedForceN: 20.0f, resultingAngularVelocity: 0.12f, currentTick: 60);

        // Interaction 2: Child pushes again, reinforcing leverage principle
        classifier.ProcessPlayInteraction(door, appliedForceN: 18.0f, resultingAngularVelocity: 0.25f, currentTick: 120);

        // Fast perception lookup now succeeds with mastery
        bool recognized = classifier.TryFastPerceptionLookup(AffordanceCategory.HingedBarrier, out var memory);
        Assert.True(recognized, "Door should now be clustered into recognized concept.");
        Assert.True(memory.DiscoveredOptimalLeverage >= 0.75f, "Child should discover high leverage advantage opposite hinge.");
        Assert.True(memory.CognitiveEffortMetric < 0.50f, "Cognitive effort should decrease drastically after category formation.");
    }

    [Fact]
    public void EmergentProtoLanguage_IsolatedChildrenSynthesizeSharedWord()
    {
        uint forestCohortId = 777; // Two children isolated in forest
        var childA = new AffordanceConceptClassifier(dialectCohortId: forestCohortId, initialAgeYears: 7.0f);
        var childB = new AffordanceConceptClassifier(dialectCohortId: forestCohortId, initialAgeYears: 8.0f);

        var door = new PhysicalAffordanceTarget(
            targetId: 15,
            category: AffordanceCategory.HingedBarrier,
            material: MaterialId.WoodOak,
            hingeAnchor: new Vector3(2f, 0f, 2f),
            hingeAxis: Vector3.UnitY,
            leverageArmLength: 0.9f);

        // Both children explore the door
        childA.ProcessPlayInteraction(door, appliedForceN: 15.0f, resultingAngularVelocity: 0.2f, currentTick: 100);
        childB.ProcessPlayInteraction(door, appliedForceN: 15.0f, resultingAngularVelocity: 0.2f, currentTick: 110);

        string wordA = childA.GetEmergentWordForConcept(AffordanceCategory.HingedBarrier);
        string wordB = childB.GetEmergentWordForConcept(AffordanceCategory.HingedBarrier);

        Assert.NotEmpty(wordA);
        Assert.Equal(wordA, wordB); // Peer cohort produces identical emergent symbol!
        Assert.Contains("-", wordA); // Authentic hyphenated syllable structure (e.g. "Doh-rah")
    }

    [Fact]
    public void FastPerception_DistanceAssessmentRequiresZeroCognitiveOverhead()
    {
        var classifier = new AffordanceConceptClassifier(dialectCohortId: 10, initialAgeYears: 12.0f);
        var lever = new PhysicalAffordanceTarget(
            targetId: 20,
            category: AffordanceCategory.PivotLever,
            material: MaterialId.MetalIron,
            hingeAnchor: new Vector3(0f, 1f, 0f),
            hingeAxis: Vector3.UnitX,
            leverageArmLength: 0.6f);

        // Train category
        for (int i = 0; i < 4; i++)
        {
            classifier.ProcessPlayInteraction(lever, appliedForceN: 30.0f, resultingAngularVelocity: 0.4f, (ulong)(i * 60));
        }

        Assert.True(classifier.TryFastPerceptionLookup(AffordanceCategory.PivotLever, out var mem));
        Assert.True(mem.CognitiveEffortMetric < 0.10f, "Fast lookup must have negligible cognitive cost (< 0.10).");
        Assert.Equal(AffordanceCategory.PivotLever, mem.Category);
    }
}
