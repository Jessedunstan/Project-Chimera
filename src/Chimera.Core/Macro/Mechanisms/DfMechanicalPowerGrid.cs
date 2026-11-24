using System;
using Chimera.Core.Macro.Hydrology;

namespace Chimera.Core.Macro.Mechanisms;

/// <summary>
/// Unmanaged network solver for Dwarf Fortress mechanical power grids.
/// Computes power generation vs load equilibrium, gear assembly clutch disengagement,
/// and screw pump fluid lifting. Zero heap allocations.
/// </summary>
public sealed class DfMechanicalPowerGrid
{
    private const int MaxComponents = 256;
    private readonly DfMachineComponent[] _components;
    private int _count;

    public int TotalPowerGenerated { get; private set; }
    public int TotalPowerLoad { get; private set; }
    public bool IsGridOperational { get; private set; }
    public int ComponentCount => _count;

    public DfMechanicalPowerGrid()
    {
        _components = new DfMachineComponent[MaxComponents];
        _count = 0;
    }

    public bool TryAddComponent(in DfMachineComponent component)
    {
        if (_count >= MaxComponents) return false;
        _components[_count++] = component;
        return true;
    }

    public ref DfMachineComponent GetComponent(int index)
    {
        if (index < 0 || index >= _count)
            throw new ArgumentOutOfRangeException(nameof(index));
        return ref _components[index];
    }

    public bool TrySetGearClutch(ushort componentId, bool isDisengaged)
    {
        for (int i = 0; i < _count; i++)
        {
            if (_components[i].ComponentId == componentId && _components[i].Type == DfMachineComponentType.GearAssembly)
            {
                _components[i].IsDisengaged = isDisengaged;
                return true;
            }
        }
        return false;
    }

    /// <summary>
    /// Solves the power grid equilibrium.
    /// If PowerGenerated >= PowerLoad, machinery is active. If overloaded, the grid stalls.
    /// </summary>
    public void EvaluatePowerGrid()
    {
        int gen = 0;
        int load = 0;

        for (int i = 0; i < _count; i++)
        {
            ref var c = ref _components[i];

            // Power producers
            if (c.Type == DfMachineComponentType.Waterwheel || c.Type == DfMachineComponentType.Windmill || c.Type == DfMachineComponentType.GeothermalThermocouple)
            {
                gen += c.BasePowerProduced;
            }

            // Power consumers (skip if gear is disengaged)
            if (c.Type == DfMachineComponentType.GearAssembly && c.IsDisengaged)
            {
                continue; // Disengaged gear draws 0 power and disconnects branch
            }

            load += c.BasePowerConsumed;
        }

        TotalPowerGenerated = gen;
        TotalPowerLoad = load;
        IsGridOperational = gen > 0 && gen >= load;
    }

    /// <summary>
    /// Operates powered screw pumps to lift fluids by 1 Z-level from intake to output.
    /// </summary>
    public int StepScrewPumps(DfSubterraneanHydrologyEngine hydrologyEngine)
    {
        if (!IsGridOperational) return 0;

        int pumpedVolume = 0;

        for (int i = 0; i < _count; i++)
        {
            ref var c = ref _components[i];
            if (c.Type != DfMachineComponentType.ScrewPump) continue;

            int intakeX = c.X;
            int intakeY = c.Y;
            int intakeZ = c.Z;

            int outputX = c.X + 1;
            int outputY = c.Y + 1; // Screw pumps lift fluid 1 elevation level
            int outputZ = c.Z;

            if (hydrologyEngine.InBounds(intakeX, intakeY, intakeZ) && hydrologyEngine.InBounds(outputX, outputY, outputZ))
            {
                ref var inCell = ref hydrologyEngine.GetCell(intakeX, intakeY, intakeZ);
                ref var outCell = ref hydrologyEngine.GetCell(outputX, outputY, outputZ);

                // Transfer water
                if (inCell.WaterDepth > 0 && !outCell.IsSolid && outCell.WaterDepth < 7)
                {
                    byte transfer = (byte)Math.Min((int)inCell.WaterDepth, 7 - outCell.WaterDepth);
                    inCell.WaterDepth -= transfer;
                    outCell.WaterDepth += transfer;
                    pumpedVolume += transfer;
                }

                // Transfer magma (requires magma-safe pump)
                if (c.IsMagmaSafe && inCell.MagmaDepth > 0 && !outCell.IsSolid && outCell.MagmaDepth < 7)
                {
                    byte transfer = (byte)Math.Min((int)inCell.MagmaDepth, 7 - outCell.MagmaDepth);
                    inCell.MagmaDepth -= transfer;
                    outCell.MagmaDepth += transfer;
                    pumpedVolume += transfer;
                }
            }
        }

        return pumpedVolume;
    }
}
