using System;
using System.Runtime.InteropServices;

namespace Chimera.Staging.RainWorldEcology.Territory;

/// <summary>
/// Unmanaged spatial territory marker representing scent/pheromone saturation.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public readonly record struct TerritoryCell(
    ulong OwnerEntityId,
    float ScentStrength,
    ulong LastMarkedTick);
