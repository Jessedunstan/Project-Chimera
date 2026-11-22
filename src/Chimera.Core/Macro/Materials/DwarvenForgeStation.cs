using System;
using System.Runtime.InteropServices;

namespace Chimera.Core.Macro.Materials;

/// <summary>
/// Authoritative simulation state of an in-world Dwarven Forge & Crafting Workstation.
/// Conforms to Law I (Pure C#, zero Godot references, 0-byte steady-state GC alloc, discrete 60Hz tick determinism)
/// and Law IV (Voxel Primacy: anchored to discrete in-world voxels).
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public struct DwarvenForgeStation
{
    public int AnvilX;
    public int AnvilY;
    public int AnvilZ;

    public int HearthX;
    public int HearthY;
    public int HearthZ;

    public int TroughX;
    public int TroughY;
    public int TroughZ;

    public int GrindstoneX;
    public int GrindstoneY;
    public int GrindstoneZ;

    public float HearthTemperatureKelvin;
    public float FuelSecondsRemaining;
    public byte HasActiveWorkpiece;
    public WorkpieceState ActiveWorkpiece;

    /// <summary>
    /// Creates a default forge station layout mapped to the Surface Colony Shelter coordinates.
    /// </summary>
    public static DwarvenForgeStation CreateDefault(int shelterX, int shelterY, int shelterZ)
    {
        return new DwarvenForgeStation
        {
            AnvilX = shelterX + 1,
            AnvilY = shelterY + 1,
            AnvilZ = shelterZ + 1,

            GrindstoneX = shelterX + 3,
            GrindstoneY = shelterY + 1,
            GrindstoneZ = shelterZ + 1,

            TroughX = shelterX + 3,
            TroughY = shelterY + 1,
            TroughZ = shelterZ + 2,

            HearthX = shelterX + 3,
            HearthY = shelterY + 1,
            HearthZ = shelterZ + 3,

            HearthTemperatureKelvin = 1420.0f,
            FuelSecondsRemaining = 3600.0f,
            HasActiveWorkpiece = 0,
            ActiveWorkpiece = default
        };
    }

    /// <summary>
    /// Checks if the given voxel coordinates target the Iron Anvil.
    /// </summary>
    public readonly bool IsTargetingAnvil(int vx, int vy, int vz) =>
        vx == AnvilX && vy == AnvilY && vz == AnvilZ;

    /// <summary>
    /// Checks if the given voxel coordinates target the Forge Hearth.
    /// </summary>
    public readonly bool IsTargetingHearth(int vx, int vy, int vz) =>
        vx == HearthX && vy == HearthY && vz == HearthZ;

    /// <summary>
    /// Checks if the given voxel coordinates target the Quench Trough.
    /// </summary>
    public readonly bool IsTargetingTrough(int vx, int vy, int vz) =>
        vx == TroughX && vy == TroughY && vz == TroughZ;

    /// <summary>
    /// Checks if the given voxel coordinates target the Sandstone Grindstone.
    /// </summary>
    public readonly bool IsTargetingGrindstone(int vx, int vy, int vz) =>
        vx == GrindstoneX && vy == GrindstoneY && vz == GrindstoneZ;

    /// <summary>
    /// Places a fresh raw metal ingot onto the workstation.
    /// </summary>
    public bool TryPlaceIngot(MaterialId metal = MaterialId.MetalSteel, float massKg = 3.5f, float initialTempK = 293.15f)
    {
        if (HasActiveWorkpiece != 0)
            return false;

        ActiveWorkpiece = DwarvenAnvilForgingEngine.CreateCastIngot(metal, massKg, initialTempK);
        HasActiveWorkpiece = 1;
        return true;
    }

    /// <summary>
    /// Heats the active workpiece inside the forge hearth.
    /// </summary>
    public bool HeatWorkpiece(float dt = 1.0f)
    {
        if (HasActiveWorkpiece == 0)
            return false;

        DwarvenAnvilForgingEngine.HeatInForge(ref ActiveWorkpiece, HearthTemperatureKelvin, dt);
        return true;
    }

    /// <summary>
    /// Strikes the active workpiece on the anvil using the specified striker geometry.
    /// </summary>
    public bool StrikeWorkpiece(in StrikerGeometry hammer, WorkpieceShape targetShape, out bool shaped)
    {
        shaped = false;
        if (HasActiveWorkpiece == 0)
            return false;

        bool struck = DwarvenAnvilForgingEngine.StrikeHammer(ref ActiveWorkpiece, in hammer, targetShape);
        if (struck && ActiveWorkpiece.Shape == targetShape)
        {
            shaped = true;
        }
        return struck;
    }

    /// <summary>
    /// Quenches the hot workpiece in the water trough, hardening it to martensite (62 HRC).
    /// </summary>
    public float QuenchWorkpiece()
    {
        if (HasActiveWorkpiece == 0)
            return 0.0f;

        return DwarvenAnvilForgingEngine.QuenchInWater(ref ActiveWorkpiece, waterTempK: DwarvenAnvilForgingEngine.RoomTemperatureK);
    }

    /// <summary>
    /// Hones the tool edge on the rotating sandstone grindstone.
    /// </summary>
    public bool HoneWorkpiece(float dt, out bool finished)
    {
        finished = false;
        if (HasActiveWorkpiece == 0)
            return false;

        DwarvenAnvilForgingEngine.SharpenOnGrindstone(ref ActiveWorkpiece, dt);
        finished = ActiveWorkpiece.IsSharpened != 0;
        return true;
    }

    /// <summary>
    /// Retrieves the finished product or shaped workpiece from the workstation.
    /// </summary>
    public bool TryTakeWorkpiece(out WorkpieceState workpiece)
    {
        if (HasActiveWorkpiece == 0)
        {
            workpiece = default;
            return false;
        }

        workpiece = ActiveWorkpiece;
        HasActiveWorkpiece = 0;
        ActiveWorkpiece = default;
        return true;
    }

    /// <summary>
    /// Steps ambient thermal cooling and fuel consumption across 60Hz discrete ticks.
    /// </summary>
    public void StepSimulation(float dt = 1.0f / 60.0f)
    {
        if (FuelSecondsRemaining > 0f)
        {
            FuelSecondsRemaining = MathF.Max(0f, FuelSecondsRemaining - dt);
            if (HearthTemperatureKelvin < 1420.0f)
            {
                HearthTemperatureKelvin = MathF.Min(1420.0f, HearthTemperatureKelvin + 15.0f * dt);
            }
        }
        else
        {
            HearthTemperatureKelvin = MathF.Max(DwarvenAnvilForgingEngine.RoomTemperatureK, HearthTemperatureKelvin - 5.0f * dt);
        }

        if (HasActiveWorkpiece != 0)
        {
            DwarvenAnvilForgingEngine.StepThermalCooling(ref ActiveWorkpiece, DwarvenAnvilForgingEngine.RoomTemperatureK, dt);
        }
    }
}
