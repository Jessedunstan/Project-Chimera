using System.Numerics;
using System.Runtime.InteropServices;

namespace Chimera.Staging.DwarfFortress.Siege;

/// <summary>
/// Unmanaged mutable state of a stationary siege engine in the fortress.
/// Zero allocations, evaluated deterministically.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct DfSiegeEngineState
{
    public uint EngineId;
    public DfSiegeEngineType Type;
    public Vector3 Position;
    public Vector3 AimDirection;
    public ushort AmmoMaterialId;
    public float AmmoMassKg;
    public uint CurrentWindupTicks;
    public uint RequiredWindupTicks;
    public bool IsLoaded;
    public bool IsPrimed;

    public DfSiegeEngineState(
        uint engineId,
        DfSiegeEngineType type,
        Vector3 position,
        Vector3 aimDirection,
        ushort ammoMaterialId,
        float ammoMassKg,
        uint requiredWindupTicks = 300)
    {
        EngineId = engineId;
        Type = type;
        Position = position;
        AimDirection = Vector3.Normalize(aimDirection);
        AmmoMaterialId = ammoMaterialId;
        AmmoMassKg = ammoMassKg;
        CurrentWindupTicks = 0;
        RequiredWindupTicks = requiredWindupTicks;
        IsLoaded = true;
        IsPrimed = false;
    }
}
