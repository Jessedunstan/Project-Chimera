using System;
using Chimera.Core.Macro.Anatomy;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Vector/SDF muscle-tendon deformation and twisting-bite shear evaluator bridge.
/// </summary>
public partial class MainWorld
{
    private readonly MuscleTendonSdf _heroArmFlexorSdf = MuscleTendonSdf.Create(
        SVector3.Zero,
        new SVector3(0f, 0.28f, 0f),
        restRadius: 0.032f,
        bodyMassKg: 75.0f);

    private bool TryHandleAnatomyCommand(string verb, string[] parts)
    {
        if (verb == "/anatomy")
        {
            float exertion = parts.Length > 1 && float.TryParse(parts[1], out float ex) ? Math.Clamp(ex, 0f, 1f) : 0.75f;
            float sdf = VectorAnatomySdfEngine.EvaluateMuscleFlexAndStretch(
                in _heroArmFlexorSdf,
                new SVector3(0f, 0.14f, 0.02f),
                exertion,
                out float radiusScale,
                out float tendonTension);
            _commandChat?.AddLogMessage($"[color=#ef9a9a]💪 Vector Anatomy SDF (exertion={exertion:P0}):[/color] RadiusScale={radiusScale:F3}x | TendonTension={tendonTension:F2} | BellySDF={sdf * 1000f:F1}mm");
            return true;
        }

        if (verb == "/bite")
        {
            float biteN = parts.Length > 1 && float.TryParse(parts[1], out float f) ? Math.Max(0f, f) : 2400f;
            float torqueNm = parts.Length > 2 && float.TryParse(parts[2], out float t) ? Math.Max(0f, t) : 140f;

            var limb = DfBodyPartAnatomy.CreateStandardHumanoidLimb(1, 0);
            var outcome = DfTwistingBiteEvaluator.EvaluateBiteTorque(ref limb, biteN, torqueNm);

            var cut = new DynamicCutSdf
            {
                Start = SVector3.Zero,
                End = new SVector3(0.04f, 0f, 0f),
                DepthMm = outcome.PenetratedLayerIndex >= 3 ? limb.TotalThicknessMm : (outcome.PenetratedLayerIndex + 1) * 8.0f,
                WidthMm = 6.0f,
                AgeTicks = 0f
            };
            VectorAnatomySdfEngine.EvaluateDynamicCutIncision(in cut, new SVector3(0.02f, 0f, 0f), in limb, out float depthRatio, out var exposed);

            _commandChat?.AddLogMessage($"[color=#ef5350]🦷 Twisting Bite ({biteN:F0}N, {torqueNm:F0}Nm):[/color] Layer={outcome.PenetratedLayerIndex} | Exposed={exposed} ({depthRatio:P0}) | BoneFractured={outcome.BoneFractured} | Severed={outcome.SeveredLimb} | Bleed={outcome.BleedRateAddedMlPerTick:F2}mL/tick");
            return true;
        }

        return false;
    }
}
