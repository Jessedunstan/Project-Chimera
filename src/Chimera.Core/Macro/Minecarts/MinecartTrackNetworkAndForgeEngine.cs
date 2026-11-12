using System;
using System.Numerics;
using System.Runtime.InteropServices;
using Chimera.Core.Macro.Hydrology;
using Chimera.Core.Macro.Mechanisms;

namespace Chimera.Core.Macro.Minecarts;

/// <summary>
/// Unmanaged state of a Dwarven Magma Smelting Crucible &amp; Forge fed by a mechanical Screw Pump.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct MagmaForgeCrucibleState
{
    public int X;
    public int Y;
    public int Z;
    public byte MagmaLevel0To7;
    public float TemperatureCelsius;
    public float RawOreKg;
    public int RefinedIngotsProduced;

    public readonly bool IsSmeltingReady => MagmaLevel0To7 >= 2 && TemperatureCelsius >= 1100.0f;
}

/// <summary>
/// Unmanaged 3D track cell entry for player-laid minecart rollercoaster networks.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct PlacedTrackCell
{
    public int X;
    public int Y;
    public int Z;
    public DfTrackType TrackType;
    public bool IsRollerPowered;
}

/// <summary>
/// Pure C# Engine for Interactive Player Track-Laying, First-Person Minecart Boarding,
/// and Magma Screw-Pump Crucible Smelting. Zero steady-state heap allocations.
/// </summary>
public sealed class MinecartTrackNetworkAndForgeEngine
{
    public const int MaxTrackCells = 512;
    public const float AmbientTempCelsius = 22.0f;
    public const float MagmaTempCelsius = 1280.0f;
    public const float OreKgPerIngot = 25.0f;

    private readonly PlacedTrackCell[] _tracks = new PlacedTrackCell[MaxTrackCells];
    private int _trackCount;

    public MagmaForgeCrucibleState ForgeState;
    public ulong ActiveRiderEntityId { get; private set; }

    public int TrackCount => _trackCount;
    public ReadOnlySpan<PlacedTrackCell> Tracks => _tracks.AsSpan(0, _trackCount);

    public MinecartTrackNetworkAndForgeEngine(int forgeX = 3, int forgeY = 1, int forgeZ = 0)
    {
        ForgeState = new MagmaForgeCrucibleState
        {
            X = forgeX,
            Y = forgeY,
            Z = forgeZ,
            MagmaLevel0To7 = 0,
            TemperatureCelsius = AmbientTempCelsius,
            RawOreKg = 0.0f,
            RefinedIngotsProduced = 0
        };
    }

    /// <summary>
    /// Places or updates a 3D rail track segment at the specified voxel coordinates.
    /// </summary>
    public bool PlaceOrUpdateTrack(int x, int y, int z, DfTrackType trackType, bool isPowered = false)
    {
        if (trackType == DfTrackType.None) return false;

        for (int i = 0; i < _trackCount; i++)
        {
            if (_tracks[i].X == x && _tracks[i].Y == y && _tracks[i].Z == z)
            {
                _tracks[i].TrackType = trackType;
                _tracks[i].IsRollerPowered = isPowered;
                return true;
            }
        }

        if (_trackCount >= MaxTrackCells) return false;

        _tracks[_trackCount++] = new PlacedTrackCell
        {
            X = x,
            Y = y,
            Z = z,
            TrackType = trackType,
            IsRollerPowered = isPowered
        };
        return true;
    }

    /// <summary>
    /// Queries the placed track type at a 3D voxel coordinate.
    /// </summary>
    public DfTrackType GetTrackAt(int x, int y, int z, out bool isPowered)
    {
        for (int i = 0; i < _trackCount; i++)
        {
            if (_tracks[i].X == x && _tracks[i].Y == y && _tracks[i].Z == z)
            {
                isPowered = _tracks[i].IsRollerPowered;
                return _tracks[i].TrackType;
            }
        }
        isPowered = false;
        return DfTrackType.None;
    }

    /// <summary>
    /// Boards an entity (Hero or Dwarf) into the minecart for first-person rollercoaster riding.
    /// </summary>
    public bool TryBoardCart(ref DfMinecart cart, ulong riderEntityId, Vector3 riderPosition, float maxBoardingDistance = 3.0f)
    {
        if (cart.IsOccupiedByRider || cart.IsDerailed) return false;
        if (Vector3.Distance(cart.Position, riderPosition) > maxBoardingDistance) return false;

        cart.IsOccupiedByRider = true;
        ActiveRiderEntityId = riderEntityId;
        return true;
    }

    /// <summary>
    /// Dismounts the active rider from the minecart, preserving momentum transfer.
    /// </summary>
    public bool TryDismountCart(ref DfMinecart cart, out Vector3 dismountPosition, out Vector3 dismountVelocity)
    {
        if (!cart.IsOccupiedByRider)
        {
            dismountPosition = cart.Position;
            dismountVelocity = Vector3.Zero;
            return false;
        }

        cart.IsOccupiedByRider = false;
        ActiveRiderEntityId = 0;
        dismountPosition = cart.Position + new Vector3(0.0f, 0.85f, 0.0f);
        dismountVelocity = cart.Velocity * 0.85f + new Vector3(0.0f, 3.2f, 0.0f);
        return true;
    }

    /// <summary>
    /// Synchronizes the boarded rider's world-space eye/body position to the moving minecart.
    /// </summary>
    public void SyncRiderKinematics(in DfMinecart cart, ref Vector3 riderFeetPosition, ref Vector3 riderVelocity)
    {
        if (!cart.IsOccupiedByRider) return;
        riderFeetPosition = cart.Position + new Vector3(0.0f, 0.25f, 0.0f);
        riderVelocity = cart.Velocity;
    }

    /// <summary>
    /// Steps the Magma Screw-Pump Forge at 60Hz:
    /// - When the mechanical power grid is operational, pumps magma into the crucible.
    /// - When a loaded minecart passes over or stops adjacent to the crucible, dumps raw ore payload.
    /// - Smelts raw ore into refined ingots at >= 1100 C.
    /// </summary>
    public void StepMagmaForge(
        DfMechanicalPowerGrid powerGrid,
        ref DfMinecart cart,
        float dt = 1.0f / 60.0f)
    {
        powerGrid.EvaluatePowerGrid();

        if (powerGrid.IsGridOperational && ForgeState.MagmaLevel0To7 < 7)
        {
            ForgeState.MagmaLevel0To7 = 7;
        }

        float targetTemp = ForgeState.MagmaLevel0To7 > 0
            ? AmbientTempCelsius + (MagmaTempCelsius - AmbientTempCelsius) * (ForgeState.MagmaLevel0To7 / 7.0f)
            : AmbientTempCelsius;

        ForgeState.TemperatureCelsius += (targetTemp - ForgeState.TemperatureCelsius) * MathF.Min(1.0f, dt * 3.5f);

        // Check if minecart is within ore-dumping chute range of the forge crucible
        Vector3 forgePos = new Vector3(ForgeState.X, ForgeState.Y, ForgeState.Z);
        if (cart.HasPayload && cart.CargoMassKg > 0.0f && Vector3.Distance(cart.Position, forgePos) <= 2.2f)
        {
            ForgeState.RawOreKg += cart.CargoMassKg;
            cart.CargoMassKg = 0.0f;
            cart.HasPayload = false;
        }

        // Smelt raw ore into refined ingots when crucible is at magmatic smelting temperature
        if (ForgeState.IsSmeltingReady && ForgeState.RawOreKg >= OreKgPerIngot)
        {
            int newIngots = (int)(ForgeState.RawOreKg / OreKgPerIngot);
            if (newIngots > 0)
            {
                ForgeState.RefinedIngotsProduced += newIngots;
                ForgeState.RawOreKg -= newIngots * OreKgPerIngot;
            }
        }
    }
}
