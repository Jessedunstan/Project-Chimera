using System;
using Chimera.Core.Possession;

namespace Chimera.Core.Director;

/// <summary>
/// Pure C# Director-layer bridge translating <see cref="ConspiracyDirectorEngine"/> <see cref="HostileGoalInjection"/>
/// events into deterministic <see cref="NarrativeDirectiveRecord"/> commands for <see cref="NarrativeEventSink"/> (REQ-ORB-13).
/// </summary>
public static class ConspiracyDirectorBridge
{
    public const string ConspiracyParameterPrefix = "ConspiracyDirector.";

    /// <summary>
    /// Converts an injected covert NPC hostile goal into a silent/secret <see cref="NarrativeDirectiveRecord"/>
    /// whose parameter key identifies the conspiracy vector while keeping simulation state strictly authoritative.
    /// </summary>
    public static NarrativeDirectiveRecord ToNarrativeDirective(in HostileGoalInjection injection, ulong delayTicks = 60)
    {
        string key = injection.GoalKind switch
        {
            ConspiracyGoalKind.GoblinRaid => "ConspiracyDirector.GoblinRaid",
            ConspiracyGoalKind.CastlePoisoning => "ConspiracyDirector.CastlePoisoning",
            ConspiracyGoalKind.SabotageStockpile => "ConspiracyDirector.SabotageStockpile",
            ConspiracyGoalKind.AssassinationPlot => "ConspiracyDirector.AssassinationPlot",
            ConspiracyGoalKind.CultInfiltration => "ConspiracyDirector.CultInfiltration",
            _ => "ConspiracyDirector.HostileGoalInjection"
        };

        // Conspiracy injections are covert by design (IsSecretFromPlayer); empty dialogue suppresses overt omniscient spoilers.
        var silentPerformance = new PerformanceScriptRecord(
            speakerRoleOrId: "ConspiracyDirector",
            voiceProfile: "covert",
            dialogueText: string.Empty,
            emotionTag: "covert",
            speechRate: 1.0f,
            pitchScale: 1.0f,
            isSpatial3D: false);

        return new NarrativeDirectiveRecord(
            kind: DirectiveKind.IncidentTrigger,
            targetMicroTick: injection.InjectedTick + delayTicks,
            targetEntityId: (uint)Math.Min(injection.TargetEntityId, uint.MaxValue),
            parameterValue: injection.ThreatBudgetAllocated,
            parameterKey: key,
            performance: silentPerformance);
    }

    /// <summary>
    /// Computes the additive tension slider delta contributed by an active <c>ConspiracyDirector</c>.
    /// </summary>
    public static float ComputeConspiracyTensionContribution(in ConspiracyDirectorSnapshot snapshot)
    {
        if (!snapshot.IsConspiracyActive) return 0.0f;
        return Math.Clamp(0.08f * MathF.Log2(1.0f + snapshot.CompoundingEscalation), 0.0f, 0.45f);
    }
}
