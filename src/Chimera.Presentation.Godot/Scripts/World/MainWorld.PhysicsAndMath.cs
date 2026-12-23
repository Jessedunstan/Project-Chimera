using System;
using Chimera.Core.Common;
using Chimera.Core.Macro.Materials;
using Chimera.Core.MathEngine.Materials;
using Chimera.Core.MathEngine.Social;
using Chimera.Core.MathEngine.Thermodynamics;
using Chimera.Core.Physics;
using Chimera.Core.Physics.Hydrology;
using Chimera.Core.Voxels;
using SVector3 = System.Numerics.Vector3;
using CoreVoxel = Chimera.Core.Voxels.Voxel;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Wires Cluster 3 Core-Orphaned Physics/Voxel/Math systems into MainWorld:
/// <see cref="ContinuousHydrologyEngine"/>, <see cref="ContinuousVoxelVolume"/>,
/// <see cref="ContiguousBuffer{T}"/>, <see cref="ContinuousStrikerWearModifier"/>,
/// <see cref="VoxelCompareAndSet"/>, <see cref="MaterialMath"/>,
/// <see cref="SocialMath"/>, <see cref="SocialOpinionParameters"/>, and <see cref="ReactionState"/>.
/// </summary>
public partial class MainWorld
{
    private ContinuousHydrologyEngine? _continuousHydrology;
    private ContinuousVoxelVolume? _continuousVoxelSample;
    private ContiguousBuffer<ContinuousFluidCell>? _continuousFluidBuffer;
    private float _heroStrikerTipAreaMm2 = ContinuousStrikerWearModifier.MinSharpTipAreaMm2;
    private float _lastSocialMathOpinion;
    private float _lastMaterialConductivity;
    private ReactionState _lastReactionState;

    private void InitializePhysicsAndMath(int playerBaseX, int playerBaseZ)
    {
        _continuousHydrology = new ContinuousHydrologyEngine(8, 8, 8);
        _continuousHydrology.SetSolid(0, 0, 0, (ushort)MaterialId.RockLimestone);
        _continuousHydrology.SetFluid(4, 6, 4, volume: 220);

        _continuousVoxelSample = new ContinuousVoxelVolume(8, 8, 8);
        _continuousVoxelSample.SetVoxel(4, 1, 4, new CoreVoxel(MaterialId.RockLimestone, 255));

        _continuousFluidBuffer = new ContiguousBuffer<ContinuousFluidCell>(64);
        _heroStrikerTipAreaMm2 = ContinuousStrikerWearModifier.MinSharpTipAreaMm2;

        _lastReactionState = new ReactionState(
            temperatureK: 294.15f,
            forceVector: new SVector3(0f, -9.81f, 0f),
            ambientHumidity: 0.35f);
    }

    private void StepPhysicsAndMath(ulong microTick)
    {
        if (microTick % 60 == 0)
        {
            _continuousHydrology?.StepSimulation();

            if (_continuousHydrology != null && _continuousFluidBuffer != null)
            {
                _continuousFluidBuffer.Clear();
                var cell = _continuousHydrology.GetCell(4, 1, 4);
                _continuousFluidBuffer.Add(in cell);
            }

            var socialParams = new SocialOpinionParameters(
                religiousCompatibility: 0.4f,
                clanFeudScore: 0.0f,
                sportsRivalryAlignment: 0.1f,
                evaluatorNeuroticism: _colonistProfile.Neuroticism,
                evaluatorDevotion: _colonistProfile.Conscientiousness,
                evaluatorTribalism: _colonistProfile.Agreeableness,
                evaluatorIronWill: _colonistProfile.Conscientiousness);
            _lastSocialMathOpinion = SocialMath.CalculateBilateralOpinion(in socialParams);
            _lastMaterialConductivity = MaterialMath.CalculateEffectiveConductivity(0.8f, 0.25f);
        }
    }

    private bool TryHandlePhysicsAndMathCommand(string verb, string[] parts)
    {
        switch (verb)
        {
            case "/hydrology255":
            {
                if (_continuousHydrology == null) return true;
                if (parts.Length >= 2 && parts[1].Equals("pour", StringComparison.OrdinalIgnoreCase))
                {
                    _continuousHydrology.AddFluid(4, 6, 4, 128);
                }
                _continuousHydrology.StepSimulation();
                var topCell = _continuousHydrology.GetCell(4, 6, 4);
                var botCell = _continuousHydrology.GetCell(4, 1, 4);
                float cornerElev = _continuousVoxelSample?.GetFluidCornerElevation(4, 1, 4) ?? 0f;
                _commandChat?.AddLogMessage(
                    $"[color=#4fc3f7]💧 ContinuousHydrology (/hydrology255):[/color] TopVol={topCell.FluidVolume}/255, " +
                    $"BotVol={botCell.FluidVolume}/255, ScourEvents={_continuousHydrology.TotalScourEvents}, " +
                    $"CornerElev={cornerElev:F2}, BufferCount={_continuousFluidBuffer?.Count ?? 0}");
                return true;
            }
            case "/strikerwear":
            {
                var sampleVoxel = new CoreVoxel(MaterialId.RockLimestone, 255);
                _heroStrikerTipAreaMm2 = ContinuousStrikerWearModifier.ApplyToolDulling(_heroStrikerTipAreaMm2, in sampleVoxel, 8.0f);
                _commandChat?.AddLogMessage(
                    $"[color=#ffb74d]⛏️ StrikerWear (/strikerwear):[/color] TipArea={_heroStrikerTipAreaMm2:F2}mm² " +
                    $"(Range {ContinuousStrikerWearModifier.MinSharpTipAreaMm2:F0}–{ContinuousStrikerWearModifier.MaxDullTipAreaMm2:F0}mm²)");
                return true;
            }
            case "/mathsim":
            {
                _commandChat?.AddLogMessage(
                    $"[color=#b39ddb]📐 MathEngine (/mathsim):[/color] BilateralOpinion={_lastSocialMathOpinion:F1}, " +
                    $"k_eff={_lastMaterialConductivity:F1} W/mK, Temp={_lastReactionState.TemperatureK:F1}K");
                return true;
            }
            case "/casvoxel":
            {
                if (_voxelWorld == null) return true;
                int x = (int)MathF.Floor(_heroKinematicBody.Position.X);
                int y = (int)MathF.Floor(_heroKinematicBody.Position.Y) + 3;
                int z = (int)MathF.Floor(_heroKinematicBody.Position.Z);
                var current = _voxelWorld.GetVoxel(x, y, z);
                bool swapped = VoxelCompareAndSet.SetVoxelIfUnchanged(_voxelWorld, x, y, z, in current, in current);
                _commandChat?.AddLogMessage($"[color=#80cbc4]🔒 VoxelCompareAndSet (/casvoxel):[/color] ({x},{y},{z}) CAS={swapped}");
                return true;
            }
            default:
                return false;
        }
    }
}
