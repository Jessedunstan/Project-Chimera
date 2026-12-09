using System;
using System.Numerics;
using Chimera.Core.Ecology.Agents;
using Chimera.Core.Macro.Beasts;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Macro.Sliders;
using Chimera.Core.Voxels;

namespace Chimera.Core.Macro.Engineering;

/// <summary>
/// 60Hz discrete evaluation engine for Dwarf Fortress bridges, pressure plates, and atom-smasher crush dynamics.
/// Modulated by BridgeOperationSpeedSliderId and PressurePlateSensitivitySliderId.
/// Zero heap allocations, unmanaged structs.
/// </summary>
public static class DfBridgeEngine
{
    /// <summary>
    /// Evaluates a pressure plate given incoming sensor input (creature weight or fluid depth).
    /// </summary>
    public static bool EvaluatePlate(
        ref DfPressurePlate plate,
        float currentInputValue,
        float sensitivitySliderVal = 0.5f)
    {
        float sensitivityMult = DfSliderDefinitions.EvaluateSliderMultiplier(
            DfSliderDefinitions.PressurePlateSensitivitySliderId, sensitivitySliderVal);

        float effectiveThreshold = plate.ThresholdValue / Math.Max(0.1f, sensitivityMult);

        if (currentInputValue >= effectiveThreshold)
        {
            plate.IsTriggered = true;
            plate.RemainingSignalTicks = plate.SignalDurationTicks;
            return true;
        }

        if (plate.RemainingSignalTicks > 0)
        {
            plate.RemainingSignalTicks--;
            plate.IsTriggered = plate.RemainingSignalTicks > 0;
        }
        else
        {
            plate.IsTriggered = false;
        }

        return plate.IsTriggered;
    }

    /// <summary>
    /// Steps a bridge's state machine by 1 discrete microTick.
    /// Handles Raising/Lowering transitions and initiates atom-smasher destruction on final closure.
    /// </summary>
    public static void StepBridge(
        ref DfBridgeComponent bridge,
        bool signalActive,
        float speedSliderVal = 0.5f)
    {
        float speedMult = DfSliderDefinitions.EvaluateSliderMultiplier(
            DfSliderDefinitions.BridgeOperationSpeedSliderId, speedSliderVal);

        uint stepDelta = (uint)Math.Max(1, MathF.Round(speedMult));

        // Signal command: Active signal commands the bridge to Open (Raise or Retract)
        if (signalActive)
        {
            if (bridge.State == DfBridgeState.Lowered)
            {
                bridge.State = DfBridgeState.Raising;
                bridge.TransitionProgressTicks = 0;
                bridge.AtomSmashCrushExecuted = false;
            }
            else if (bridge.State == DfBridgeState.Lowering)
            {
                // Reverse direction
                bridge.State = DfBridgeState.Raising;
                bridge.TransitionProgressTicks = bridge.RequiredTransitionTicks - bridge.TransitionProgressTicks;
            }
        }
        else // Inactive signal commands bridge to Close (Lower)
        {
            if (bridge.State == DfBridgeState.Raised)
            {
                bridge.State = DfBridgeState.Lowering;
                bridge.TransitionProgressTicks = 0;
                bridge.AtomSmashCrushExecuted = false;
            }
            else if (bridge.State == DfBridgeState.Raising)
            {
                // Reverse direction
                bridge.State = DfBridgeState.Lowering;
                bridge.TransitionProgressTicks = bridge.RequiredTransitionTicks - bridge.TransitionProgressTicks;
            }
        }

        // Progress ongoing transitions
        if (bridge.State == DfBridgeState.Raising)
        {
            bridge.TransitionProgressTicks += stepDelta;
            if (bridge.TransitionProgressTicks >= bridge.RequiredTransitionTicks)
            {
                bridge.State = DfBridgeState.Raised;
                bridge.TransitionProgressTicks = bridge.RequiredTransitionTicks;
            }
        }
        else if (bridge.State == DfBridgeState.Lowering)
        {
            bridge.TransitionProgressTicks += stepDelta;
            if (bridge.TransitionProgressTicks >= bridge.RequiredTransitionTicks)
            {
                bridge.State = DfBridgeState.Lowered;
                bridge.TransitionProgressTicks = bridge.RequiredTransitionTicks;

                // Dwarven Atom Smasher touchdown!
                if (bridge.Type == DfBridgeType.Raising)
                {
                    bridge.AtomSmashCrushExecuted = true;
                }
            }
        }
    }

    /// <summary>
    /// Steps a bridge state machine AND materializes/retracts real <see cref="VoxelFlags.Architectural"/>
    /// blocks in <see cref="VoxelWorld"/>, executing physical Atom-Smasher crushing on touchdown.
    /// </summary>
    public static bool StepBridgeWorld(
        ref DfBridgeComponent bridge,
        VoxelWorld world,
        bool signalActive,
        float speedSliderVal = 0.5f,
        Span<DfBeastInstance> beasts = default,
        Span<CreatureAgent> agents = default)
    {
        var prevState = bridge.State;
        StepBridge(ref bridge, signalActive, speedSliderVal);

        bool changed = prevState != bridge.State;
        int ox = (int)MathF.Floor(bridge.Origin.X);
        int oy = (int)MathF.Floor(bridge.Origin.Y);
        int oz = (int)MathF.Floor(bridge.Origin.Z);
        MaterialId mat = bridge.Material != MaterialId.None ? bridge.Material : MaterialId.WoodOak;

        if (changed && (bridge.State == DfBridgeState.Raised || bridge.State == DfBridgeState.Lowered))
        {
            // Clear both horizontal span and vertical gate footprint first
            for (int dx = 0; dx < bridge.WidthX; dx++)
            {
                for (int dz = 0; dz < bridge.LengthZ; dz++)
                {
                    world.SetVoxel(ox + dx, oy, oz + dz, Voxel.Air);
                }
            }

            int gateX = bridge.HingeEdge == 3 ? ox + bridge.WidthX - 1 : ox;
            int gateZ = bridge.HingeEdge == 1 ? oz + bridge.LengthZ - 1 : oz;
            int gateH = Math.Max(2, bridge.LengthZ);
            for (int dy = 1; dy <= gateH; dy++)
            {
                if (bridge.HingeEdge <= 1)
                {
                    for (int dx = 0; dx < bridge.WidthX; dx++)
                        world.SetVoxel(ox + dx, oy + dy, gateZ, Voxel.Air);
                }
                else
                {
                    for (int dz = 0; dz < bridge.LengthZ; dz++)
                        world.SetVoxel(gateX, oy + dy, oz + dz, Voxel.Air);
                }
            }

            if (bridge.State == DfBridgeState.Lowered)
            {
                var archVoxel = Voxel.CreateArchitectural(mat);
                for (int dx = 0; dx < bridge.WidthX; dx++)
                    for (int dz = 0; dz < bridge.LengthZ; dz++)
                        world.SetVoxel(ox + dx, oy, oz + dz, archVoxel);
            }
            else if (bridge.State == DfBridgeState.Raised && bridge.Type == DfBridgeType.Raising)
            {
                var archVoxel = Voxel.CreateArchitectural(mat);
                for (int dy = 1; dy <= gateH; dy++)
                {
                    if (bridge.HingeEdge <= 1)
                    {
                        for (int dx = 0; dx < bridge.WidthX; dx++)
                            world.SetVoxel(ox + dx, oy + dy, gateZ, archVoxel);
                    }
                    else
                    {
                        for (int dz = 0; dz < bridge.LengthZ; dz++)
                            world.SetVoxel(gateX, oy + dy, oz + dz, archVoxel);
                    }
                }
            }
        }

        if (bridge.AtomSmashCrushExecuted)
        {
            float density = MaterialRegistry.TryGetProperties(mat, out var props) ? props.SolidDensity : 700.0f;
            float crushForceN = density * Math.Max(1, bridge.WidthX * bridge.LengthZ) * 9.81f * 4.0f;

            for (int i = 0; i < beasts.Length; i++)
            {
                ref var b = ref beasts[i];
                if (b.IsAlive == 0) continue;
                if (b.Position.X >= ox - 0.5f && b.Position.X <= ox + bridge.WidthX + 0.5f &&
                    b.Position.Z >= oz - 0.5f && b.Position.Z <= oz + bridge.LengthZ + 0.5f &&
                    MathF.Abs(b.Position.Y - oy) <= 2.5f)
                {
                    DfBeastSimulationEngine.ApplyKineticStrike(ref b, crushForceN, 2500.0f, 0.5f, out _, out _);
                }
            }

            for (int i = 0; i < agents.Length; i++)
            {
                ref var a = ref agents[i];
                if (!a.IsAlive || a.IsPawn) continue;
                if (a.Position.X >= ox - 0.5f && a.Position.X <= ox + bridge.WidthX + 0.5f &&
                    a.Position.Z >= oz - 0.5f && a.Position.Z <= oz + bridge.LengthZ + 0.5f &&
                    MathF.Abs(a.Position.Y - oy) <= 2.5f)
                {
                    if (crushForceN > a.BaseMassKg * 40.0f) a.IsAlive = false;
                }
            }
        }

        return changed;
    }
}
