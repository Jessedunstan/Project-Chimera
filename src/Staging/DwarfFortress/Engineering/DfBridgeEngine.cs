using System;
using Chimera.Staging.DwarfFortress.Sliders;

namespace Chimera.Staging.DwarfFortress.Engineering;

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
}
