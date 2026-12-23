using System;
using System.Numerics;
using Chimera.Core.Ecology.Cycle;
using Chimera.Core.Ecology.Hazards;
using Chimera.Core.Macro.Beasts;
using Chimera.Core.Macro.History;
using Chimera.Core.MathEngine.Biology;
using Chimera.Core.Presentation;

namespace Chimera.Core.Ecology.Agents;

/// <summary>
/// Pure-C# bridge projecting live creature/pawn simulation state and the environmental hazard cycle
/// into presentation render-snapshot structs (<see cref="PawnRenderState"/>,
/// <see cref="EnvironmentalRenderState"/>). The Godot layer consumes only those structs.
/// </summary>
/// <remarks>
/// Deterministic and allocation-free: no LINQ, no boxing, no captured closures.
/// Non-finite inputs (NaN / Infinity) are sanitized so a corrupted agent can never poison the renderer.
/// </remarks>
public static class CreatureRenderProjector
{
    /// <summary>Minimum body-size slider (mirrors <see cref="PhysiologicalParameters"/> clamp).</summary>
    public const float MinBodySize = 0.1f;

    /// <summary>Maximum body-size slider (mirrors <see cref="PhysiologicalParameters"/> clamp).</summary>
    public const float MaxBodySize = 5.0f;

    /// <summary>
    /// Kinetic crush force (N) at which the rain is rendered at full intensity.
    /// Matches the onset force of <see cref="RainHazardPhase.LethalDownpour"/> in <see cref="EnvironmentalHazardCycle"/>.
    /// </summary>
    public const float FullRainCrushForceNewtons = 15000.0f;

    /// <summary>
    /// Projects all live agents into <paramref name="output"/> in input order.
    /// Dead agents (<see cref="CreatureAgent.IsAlive"/> == false) are skipped.
    /// If <paramref name="output"/> is smaller than the live agent count, projection stops when it is full
    /// (deterministic truncation, no exception).
    /// </summary>
    public static void Project(ReadOnlySpan<CreatureAgent> agents, Span<PawnRenderState> output, out int written)
    {
        int count = 0;
        int capacity = output.Length;

        for (int i = 0; i < agents.Length && count < capacity; i++)
        {
            ref readonly CreatureAgent agent = ref agents[i];
            if (!agent.IsAlive)
                continue;

            output[count++] = ProjectAgent(in agent);
        }

        written = count;
    }

    /// <summary>
    /// Projects live Forgotten Beasts &amp; Titans into <paramref name="output"/> starting at <paramref name="startIndex"/>.
    /// Uses true volumetric scale derived from Beast VolumeM3 (0-byte steady-state GC allocation).
    /// </summary>
    public static void ProjectBeasts(
        ReadOnlySpan<DfBeastInstance> beasts,
        Span<PawnRenderState> output,
        int startIndex,
        out int written)
    {
        int count = 0;
        int idx = Math.Max(0, startIndex);

        for (int i = 0; i < beasts.Length && idx < output.Length; i++)
        {
            ref readonly var b = ref beasts[i];
            if (b.IsAlive == 0) continue;

            float linearScale = Math.Clamp(MathF.Cbrt(MathF.Max(1.0f, b.Descriptor.VolumeM3)) * 0.65f, 1.2f, 3.8f);
            var color = DfBeastSimulationEngine.GetMaterialColorRgb(b.Descriptor.MaterialClass);
            float bio = DfBeastSimulationEngine.GetBioluminescence(b.Descriptor.MaterialClass);
            var species = DfBeastSimulationEngine.GetSpeciesId(b.Descriptor.Morphology);

            output[idx++] = new PawnRenderState(
                EntityId: b.EntityId,
                Position: b.Position,
                RotationEuler: new Vector3(0.0f, Sanitize(b.HeadingRadians, 0.0f), 0.0f),
                Scale: new Vector3(linearScale, linearScale, linearScale),
                BaseColor: new Vector4(color.X, color.Y, color.Z, 1.0f),
                BioluminescenceIntensity: bio,
                StressLevel: 1.0f - Math.Clamp(b.StructuralIntegrity01, 0f, 1f),
                IsInMentalBreak: b.TissueFractureCount > 0,
                LegSwingAngleRad: 0f,
                ArmSwingAngleRad: 0f,
                IsHumanoid: false,
                SpeciesId: (byte)species);
            count++;
        }

        written = count;
    }

    /// <summary>
    /// Projects live Necromantic Thralls into <paramref name="output"/> starting at <paramref name="startIndex"/>.
    /// </summary>
    public static void ProjectThralls(
        ReadOnlySpan<DfReanimatedThrall> thralls,
        Span<PawnRenderState> output,
        int startIndex,
        out int written)
    {
        int count = 0;
        int idx = Math.Max(0, startIndex);

        for (int i = 0; i < thralls.Length && idx < output.Length; i++)
        {
            ref readonly var t = ref thralls[i];
            if (!t.IsActive || t.IsDestroyed) continue;

            var species = DfNecromancyCoreEngine.GetSpeciesId(t.Kind);
            output[idx++] = new PawnRenderState(
                EntityId: t.ThrallId,
                Position: t.Position,
                RotationEuler: new Vector3(0.0f, Sanitize(t.HeadingRadians, 0.0f), 0.0f),
                Scale: new Vector3(1.0f, 1.0f, 1.0f),
                BaseColor: new Vector4(0.88f, 0.85f, 0.78f, 1.0f),
                BioluminescenceIntensity: 0.45f,
                StressLevel: 1.0f - Math.Clamp(t.StructuralIntegrity, 0f, 1f),
                IsInMentalBreak: false,
                LegSwingAngleRad: 0f,
                ArmSwingAngleRad: 0f,
                IsHumanoid: false,
                SpeciesId: (byte)species);
            count++;
        }

        written = count;
    }

    /// <summary>Projects a single agent (alive or not) to its render state.</summary>
    public static PawnRenderState ProjectAgent(in CreatureAgent agent)
    {
        float scale = ComputeVisualScale(agent.BodySizeSlider);

        float stealth01 = Clamp01(agent.CamouflageStealth01);
        float alpha = Math.Clamp(1.0f - (stealth01 * 0.85f), 0.15f, 1.0f);
        return new PawnRenderState(
            EntityId: agent.EntityId,
            Position: agent.Position,
            RotationEuler: new Vector3(0.0f, Sanitize(agent.HeadingRadians, 0.0f), 0.0f),
            Scale: new Vector3(scale, scale, scale),
            BaseColor: new Vector4(
                Clamp01(agent.BaseColorRgb.X),
                Clamp01(agent.BaseColorRgb.Y),
                Clamp01(agent.BaseColorRgb.Z),
                alpha),
            BioluminescenceIntensity: Clamp01(agent.BioluminescenceSlider),
            StressLevel: ComputeStress(in agent),
            IsInMentalBreak: agent.IsInMentalBreak,
            LegSwingAngleRad: agent.LegSwingAngleRad,
            ArmSwingAngleRad: agent.ArmSwingAngleRad,
            IsHumanoid: agent.IsPawn,
            SpeciesId: (byte)agent.SpeciesId);
    }

    /// <summary>
    /// Linear visual scale = body-size slider S, clamped to the physiology slider range.
    /// Because the render scale is linear in S, rendered volume scales with S^3, matching the
    /// allometric mass law <see cref="MetabolismMath.CalculateMass"/> (M = BaseMass * S^3).
    /// </summary>
    public static float ComputeVisualScale(float bodySizeSlider)
    {
        return Math.Clamp(Sanitize(bodySizeSlider, 1.0f), MinBodySize, MaxBodySize);
    }

    /// <summary>
    /// Stress scalar [0..1]. Pawns: 1 - mood (Micro psychology mood in [0..1]).
    /// Non-pawn creatures: the fear drive.
    /// </summary>
    public static float ComputeStress(in CreatureAgent agent)
    {
        return agent.IsPawn ? Clamp01(1.0f - Sanitize(agent.Mood, 1.0f)) : Clamp01(agent.Fear);
    }

    /// <summary>
    /// Projects the current state of the real <see cref="EnvironmentalHazardCycle"/>.
    /// <list type="bullet">
    /// <item><c>RainIntensity</c> = KineticCrushForce / <see cref="FullRainCrushForceNewtons"/>, clamped [0..1]
    /// (0 when clear, ~0.1 at end of flood drizzle, 1 during lethal downpour).</item>
    /// <item><c>HazardTimeRemainingSeconds</c> = seconds until lethal downpour onset
    /// (CycleDuration + FloodOnset - timer), clamped at 0.</item>
    /// </list>
    /// </summary>
    /// <summary>
    /// Projects the combined state of <see cref="EnvironmentalHazardCycle"/>, optional <see cref="DiluvianRainHazardEngine"/>,
    /// and <see cref="Chimera.Core.Macro.Atmosphere.DfAtmosphericWeatherEngine"/>.
    /// </summary>
    public static EnvironmentalRenderState ProjectEnvironment(
        EnvironmentalHazardCycle cycle,
        Chimera.Core.Macro.Atmosphere.DfAtmosphericWeatherEngine? weatherEngine = null,
        int sampleX = 0,
        int sampleZ = 0,
        DiluvianRainHazardEngine? diluvianEngine = null)
    {
        ArgumentNullException.ThrowIfNull(cycle);

        int lethalStart = cycle.CycleDurationSeconds + EnvironmentalHazardCycle.FloodOnsetDurationSeconds;
        int remaining = Math.Max(0, lethalStart - cycle.CurrentCycleTimerSeconds);

        byte precipType = 0;
        float accumulation = 0.0f;
        float evilTaint = 0.0f;
        float rainIntensity = Clamp01(cycle.KineticCrushForceNewtons / FullRainCrushForceNewtons);
        float tremorIntensity = Clamp01(cycle.TremorIntensity);

        if (diluvianEngine != null)
        {
            tremorIntensity = MathF.Max(tremorIntensity, Clamp01(diluvianEngine.TremorIntensity));
            rainIntensity = MathF.Max(rainIntensity, Clamp01(diluvianEngine.RainIntensity));
        }

        if (weatherEngine != null && sampleX >= 0 && sampleX < weatherEngine.Width && sampleZ >= 0 && sampleZ < weatherEngine.Length)
        {
            ref readonly var cell = ref weatherEngine.GetCell(sampleX, sampleZ);
            precipType = (byte)cell.Precipitation;
            accumulation = cell.SurfaceAccumulationMm;
            evilTaint = cell.EvilTaint;
            if (cell.Precipitation != Chimera.Core.Macro.Atmosphere.DfPrecipitationType.None)
            {
                rainIntensity = Math.Max(rainIntensity, Clamp01(cell.PrecipitationIntensity));
            }
        }

        bool lethalActive = cycle.CurrentPhase == RainHazardPhase.LethalDownpour
            || (diluvianEngine != null && diluvianEngine.CurrentPhase == RainHazardPhase.LethalDownpour);

        // Diluvian Emergency Coupling: Guarantee precipitation is active and intense during flood and downpour phases
        if (lethalActive)
        {
            if (precipType == (byte)Chimera.Core.Macro.Atmosphere.DfPrecipitationType.None)
            {
                precipType = (byte)Chimera.Core.Macro.Atmosphere.DfPrecipitationType.Rain;
            }
            rainIntensity = Math.Max(rainIntensity, 1.0f);
        }
        else if (cycle.CurrentPhase == RainHazardPhase.WaterAccumulation)
        {
            if (precipType == (byte)Chimera.Core.Macro.Atmosphere.DfPrecipitationType.None)
            {
                precipType = (byte)Chimera.Core.Macro.Atmosphere.DfPrecipitationType.Rain;
            }
            rainIntensity = Math.Max(rainIntensity, 0.45f);
        }

        return new EnvironmentalRenderState(
            AmbientTemperatureK: cycle.AmbientTemperatureKelvin,
            RainIntensity: rainIntensity,
            FloodWaterLevel: cycle.FloodLevelMeters,
            TremorIntensity: tremorIntensity,
            LethalCrushingRainActive: lethalActive,
            HazardTimeRemainingSeconds: remaining,
            PrecipitationType: precipType,
            SurfaceAccumulationMm: accumulation,
            EvilTaint: evilTaint);
    }

    /// <summary>
    /// Projects active Evolutionary Level-Tester clockwork automatons into PawnRenderState slots (0B GC).
    /// </summary>
    public static void ProjectEvolutionaryRobots(
        ReadOnlySpan<Chimera.Core.Micro.AI.EvolutionaryRobotState> robots,
        Span<PawnRenderState> output,
        int startIndex,
        out int written)
    {
        written = 0;
        for (int i = 0; i < robots.Length && (startIndex + written) < output.Length; i++)
        {
            ref readonly var r = ref robots[i];
            if (r.IsActive == 0) continue;

            Vector4 color = r.ReachedGoal == 1
                ? new Vector4(0.18f, 0.95f, 0.45f, 1.0f)
                : new Vector4(
                    Clamp01(0.25f + r.AccumulatedDiscomfort * 0.05f),
                    Clamp01(0.82f - r.AccumulatedDiscomfort * 0.04f),
                    0.95f,
                    1.0f);

            float vx = r.Velocity.X, vz = r.Velocity.Z;
            float heading = (vx * vx + vz * vz) > 0.02f ? MathF.Atan2(vx, vz) : 0.0f;

            output[startIndex + written] = new PawnRenderState(
                EntityId: 12000UL + (ulong)r.RobotId,
                Position: r.Position,
                RotationEuler: new Vector3(0.0f, heading, 0.0f),
                Scale: new Vector3(1.0f, 1.0f, 1.0f),
                BaseColor: color,
                BioluminescenceIntensity: r.ReachedGoal == 1 ? 0.85f : 0.45f,
                StressLevel: Clamp01(r.AccumulatedDiscomfort * 0.05f),
                IsInMentalBreak: false,
                LegSwingAngleRad: 0.0f,
                ArmSwingAngleRad: 0.0f,
                IsHumanoid: false,
                SpeciesId: (byte)CreatureSpeciesId.EvolutionaryRobot);
            written++;
        }
    }

    private static float Clamp01(float value) => float.IsFinite(value) ? Math.Clamp(value, 0.0f, 1.0f) : 0.0f;

    private static float Sanitize(float value, float fallback) => float.IsFinite(value) ? value : fallback;
}
