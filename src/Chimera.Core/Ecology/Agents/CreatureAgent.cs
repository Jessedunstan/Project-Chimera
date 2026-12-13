using System;
using System.Numerics;
using Chimera.Core.Ecology.FoodWeb;
using Chimera.Core.MathEngine.Biology;

namespace Chimera.Core.Ecology.Agents;

/// <summary>Heritable traits of a creature genome (flags). <see cref="Wings"/>: the forelimbs are wings (<c>/adapt wings</c>).</summary>
[Flags]
public enum CreatureGenomeTraits : byte
{
    None = 0,
    Wings = 1 << 0,
}

/// <summary>
/// Unmanaged, blittable state for a single spawned (on-screen / realized) 3D creature or pawn instance.
/// Designed to live in contiguous arrays and be iterated via <see cref="Span{T}"/> by the simulation
/// worker; <see cref="CreatureRenderProjector"/> projects it into
/// <see cref="Chimera.Core.Presentation.PawnRenderState"/> without exposing simulation internals to Godot.
/// </summary>
/// <remarks>
/// Fields are public and mutable on purpose so systems can update agents in place through
/// <c>ref</c> / <see cref="Span{T}"/> access with zero copies and zero heap allocation.
/// All normalized scalars use the [0..1] convention unless stated otherwise.
/// </remarks>
public struct CreatureAgent
{
    /// <summary>Stable simulation entity identifier (matches render-side node keys).</summary>
    public ulong EntityId;

    /// <summary>Species / archetype identifier (data-driven lookup; 0 = unspecified).</summary>
    public ushort SpeciesId;

    /// <summary>Trophic tier in the food web.</summary>
    public TrophicLevel Trophic;

    /// <summary>World-space position in meters.</summary>
    public Vector3 Position;

    /// <summary>Vertical velocity (m/s) integrated by <c>AgentGravityGrounding</c>; negative = falling.</summary>
    public float VerticalVelocity;

    /// <summary>Yaw heading in radians around the world up (Y) axis.</summary>
    public float HeadingRadians;

    /// <summary>
    /// Continuous body-size slider S (see <see cref="PhysiologicalParameters.BodySize"/>, range [0.1..5.0]).
    /// Linear visual scale is S; mass follows the allometric cube law M = BaseMass * S^3
    /// (<see cref="MetabolismMath.CalculateMass"/>).
    /// </summary>
    public float BodySizeSlider;

    /// <summary>Baseline adult mass in kg at S = 1.0 (used for the S^3 mass relation).</summary>
    public float BaseMassKg;

    /// <summary>Normalized bioluminescent emission slider [0..1].</summary>
    public float BioluminescenceSlider;

    /// <summary>Chromatic adaptation rate slider [0..1] (per simulation second).</summary>
    public float ChromaticAdaptationRate;

    /// <summary>Current linear RGB body color, each channel [0..1].</summary>
    public Vector3 BaseColorRgb;

    /// <summary>Hunger drive [0..1] (1 = starving).</summary>
    public float Hunger;

    /// <summary>Fear / flight drive [0..1].</summary>
    public float Fear;

    /// <summary>Aggression / fight drive [0..1].</summary>
    public float Aggression;

    /// <summary>True when this agent is a colonist pawn driven by the Micro psychology layer.</summary>
    public bool IsPawn;

    /// <summary>Pawn mood level [0..1] (see <c>MoodConstants</c>); ignored for non-pawn creatures.</summary>
    public float Mood;

    /// <summary>Mirrors <c>MentalBreakStateMachine.IsInMentalBreak</c> for pawns.</summary>
    public bool IsInMentalBreak;

    /// <summary>Procedural leg swing angle in radians for presentation animation.</summary>
    public float LegSwingAngleRad;

    /// <summary>Procedural arm swing angle in radians for presentation animation.</summary>
    public float ArmSwingAngleRad;

    /// <summary>
    /// Normalized chromatic stealth factor [0..1] where 0 = fully opaque (default) and 1 = maximum camouflage transparency.
    /// </summary>
    public float CamouflageStealth01;

    /// <summary>False once the agent has died; dead agents are skipped by the render projector.</summary>
    public bool IsAlive;

    /// <summary>
    /// The heritable traits of this individual's genome. An offspring is drawn from it: every trait passes to the child
    /// (<c>CreaturePossession.BecomeOffspring</c>), and the AI reads it (a winged body brakes a fall, <c>CreatureWingAi</c>).
    /// </summary>
    public CreatureGenomeTraits Traits;

    /// <summary>
    /// Builds a live creature agent from validated physiology sliders. Slider clamping is delegated to
    /// <see cref="PhysiologicalParameters"/> so there is a single source of truth for slider ranges.
    /// </summary>
    public static CreatureAgent FromPhysiology(
        ulong entityId,
        TrophicLevel trophic,
        Vector3 position,
        float headingRadians,
        in PhysiologicalParameters physiology,
        Vector3 baseColorRgb,
        ushort speciesId = 0)
    {
        return new CreatureAgent
        {
            EntityId = entityId,
            SpeciesId = speciesId,
            Trophic = trophic,
            Position = position,
            HeadingRadians = headingRadians,
            BodySizeSlider = physiology.BodySize,
            BaseMassKg = physiology.BaseMassKg,
            BioluminescenceSlider = physiology.BioluminescenceIntensity,
            ChromaticAdaptationRate = physiology.ChromaticAdaptationRate,
            BaseColorRgb = baseColorRgb,
            Hunger = 0.0f,
            Fear = 0.0f,
            Aggression = 0.0f,
            IsPawn = false,
            Mood = 0.0f,
            IsInMentalBreak = false,
            IsAlive = true,
        };
    }

    /// <summary>
    /// Advances chromatic adaptation for one fixed simulation tick, shifting <see cref="BaseColorRgb"/>
    /// toward the environment color via <see cref="MetabolismMath.UpdateChromaticAdaptation"/>.
    /// </summary>
    public void StepChromaticAdaptation(Vector3 environmentColorRgb)
    {
        BaseColorRgb = MetabolismMath.UpdateChromaticAdaptation(BaseColorRgb, environmentColorRgb, ChromaticAdaptationRate);
    }

    /// <summary>Current body mass in kg via the allometric cube law M = BaseMass * S^3.</summary>
    public readonly float MassKg => MetabolismMath.CalculateMass(BodySizeSlider, BaseMassKg);
}
