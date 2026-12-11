using System;
using System.Numerics;

namespace Chimera.Core.Voxels.Mobile;

/// <summary>
/// A copy of the state of the sailing island that the simulation worker publishes and the main thread reads
/// (with <c>PublishedValue&lt;SkyIslandPose&gt;</c>). A plain value type: no reference to the live engine.
/// </summary>
public struct SkyIslandPose
{
    public ulong Tick;
    public Vector3 Position;
    public Quaternion Orientation;
    public Vector3 CenterOfMass;
    public Vector3 Velocity;
    public float HeadingRad;
    public float Sail01;
    public int SailRows;
    public float RudderRad;
    public bool Anchored;
    public float MassKg;
    public float MalachorKg;
    public float LoadKg;
    public float EquilibriumAltitudeM;
    public float TerminalSpeedMs;
    public Vector2 Wind;
    public float SailAreaM2;
    public float HullAreaM2;
    public Vector3 SailForce;
    public Vector3 FieldForce;
    public SkyIslandStepFlags Flags;
    public int AgroundTicks;
    public bool LastBlockOnTerrain;
    public int EditVersion;

    public readonly float HorizontalSpeed => MathF.Sqrt((Velocity.X * Velocity.X) + (Velocity.Z * Velocity.Z));

    /// <summary>Copies the state of <paramref name="sailer"/>. Zero heap allocation.</summary>
    public static SkyIslandPose Capture(SkyIslandSailer sailer, ulong tick)
    {
        ArgumentNullException.ThrowIfNull(sailer);
        MobileVoxelPlatform body = sailer.Body;
        return new SkyIslandPose
        {
            Tick = tick,
            Position = body.Position,
            Orientation = body.Orientation,
            CenterOfMass = body.CenterOfMassWorld,
            Velocity = sailer.Velocity,
            HeadingRad = sailer.HeadingRad,
            Sail01 = sailer.Sail01,
            SailRows = sailer.SailRows,
            RudderRad = sailer.RudderRad,
            Anchored = sailer.Anchored,
            MassKg = sailer.TotalMassKg,
            MalachorKg = sailer.MalachorKg,
            LoadKg = sailer.LoadKg,
            EquilibriumAltitudeM = sailer.EquilibriumAltitudeM,
            TerminalSpeedMs = sailer.TerminalSpeedAlongHeading(sailer.LastWind),
            Wind = sailer.LastWind,
            SailAreaM2 = sailer.SailAreaM2,
            HullAreaM2 = sailer.HullAreaM2,
            SailForce = sailer.LastSailForce,
            FieldForce = sailer.LastFieldForce,
            Flags = sailer.LastFlags,
            AgroundTicks = sailer.AgroundTicks,
            LastBlockOnTerrain = sailer.LastBlockOnTerrain,
            EditVersion = body.EditVersion,
        };
    }
}
