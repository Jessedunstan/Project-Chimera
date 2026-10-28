using System.Numerics;
using System.Runtime.InteropServices;

namespace Chimera.Staging.DwarfFortress.Engineering;

/// <summary>
/// Unmanaged mutable state of an engineered bridge structure.
/// Models physical dimensions, state machine transitions, and atom smasher impact physics.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct DfBridgeComponent
{
    public uint BridgeId;
    public DfBridgeType Type;
    public DfBridgeState State;
    public Vector3 Origin;
    public int WidthX;
    public int LengthZ;
    public uint TransitionProgressTicks;
    public uint RequiredTransitionTicks;
    public bool AtomSmashCrushExecuted;

    public DfBridgeComponent(
        uint bridgeId,
        DfBridgeType type,
        Vector3 origin,
        int widthX,
        int lengthZ,
        uint transitionTicks = 40)
    {
        BridgeId = bridgeId;
        Type = type;
        State = DfBridgeState.Lowered;
        Origin = origin;
        WidthX = widthX;
        LengthZ = lengthZ;
        TransitionProgressTicks = 0;
        RequiredTransitionTicks = transitionTicks;
        AtomSmashCrushExecuted = false;
    }

    public readonly bool IsTraversableFloor => State == DfBridgeState.Lowered;
    public readonly bool IsSolidWallBarrier => Type == DfBridgeType.Raising && State == DfBridgeState.Raised;
}
