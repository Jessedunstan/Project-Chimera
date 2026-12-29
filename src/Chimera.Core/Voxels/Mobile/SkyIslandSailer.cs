using System;
using System.Collections.Generic;
using System.Numerics;
using Chimera.Core.Common;
using Chimera.Core.Macro.Atmosphere;
using Chimera.Core.Macro.Geology;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Physics;

namespace Chimera.Core.Voxels.Mobile;

/// <summary>What stops a sailing island: the terrain, or an anchored sky island. Read by seed rule, no chunks needed.</summary>
public interface ISkyIslandObstacleField
{
    /// <summary>World Y of the first air row above the solid ground (or water surface) of the column.</summary>
    float GroundTopY(int x, int z);

    /// <summary>True when an anchored sky island occupies a cell of the column between <paramref name="yLo"/> and <paramref name="yHi"/>.</summary>
    bool AnchoredIslandOverlaps(int x, int z, int yLo, int yHi);
}

/// <summary>The game obstacle field: terrain height of the seed and the anchored islands of the sky archipelago rule.</summary>
public sealed class SeededSkyObstacleField : ISkyIslandObstacleField
{
    private readonly GeologicalStratigraphyGenerator _stratigraphy;

    public SeededSkyObstacleField(GeologicalStratigraphyGenerator stratigraphy)
    {
        _stratigraphy = stratigraphy ?? throw new ArgumentNullException(nameof(stratigraphy));
    }

    public float GroundTopY(int x, int z) => Math.Max(_stratigraphy.GetSurfaceElevation(x, z), _stratigraphy.SeaLevelY) + 1;

    public bool AnchoredIslandOverlaps(int x, int z, int yLo, int yHi)
        => SkyArchipelagoGenerator.AnchoredIslandOverlapsColumn(_stratigraphy.WorldSeed, x, z, yLo, yHi);
}

/// <summary>Results of one <see cref="SkyIslandSailer.Step"/> tick.</summary>
[Flags]
public enum SkyIslandStepFlags : byte
{
    None = 0,
    /// <summary>An obstacle stopped the vertical motion this tick.</summary>
    BlockedY = 1 << 0,
    BlockedX = 1 << 1,
    BlockedZ = 1 << 2,
    /// <summary>An obstacle stopped the turn this tick.</summary>
    RotationBlocked = 1 << 3,
    /// <summary>The obstacle was the terrain (else an anchored island).</summary>
    OnTerrain = 1 << 4,
    Anchored = 1 << 5,
}

/// <summary>Where a free island starts: the cut island rule and the pose of its centre of mass.</summary>
public readonly struct SkyIslandSpawn
{
    public SkyIslandShape Shape { get; init; }
    public int CellX { get; init; }
    public int CellZ { get; init; }
    public Vector3 CenterOfMassWorld { get; init; }
    public float HeadingRad { get; init; }
    public float MassKg { get; init; }
    public float MalachorKg { get; init; }
    public int CellsTried { get; init; }
}

/// <summary>
/// A free sky island that sails: a <see cref="MobileVoxelPlatform"/> cut from the sky archipelago rule, held up by the
/// Malachor V magnetic lift (<see cref="ShatteredSpireBuoyancyEngine"/>), pushed by the wind on its sail, held on its
/// heading by the magnetic keel, turned by its helm. Fixed 60 Hz ticks, zero heap allocation in <see cref="Step"/>,
/// deterministic.
/// <para>
/// Forces (horizontal, X → world X, Y → world Z; u = wind − v is the wind relative to the island, h the heading):
/// sail ½ρ·Cs·As·(u·h)|u·h|·h (a square sail drives only along the heading); hull windage ½ρ·Ch·Ah·|u|·u;
/// magnetic field drag −m_mal·(kAlong·v_h·h + kAcross·v_s·s) (eddy drag, linear in speed; across the heading it is the
/// keel). Vertical: lift m_mal·α·B(y) − weight − damping. Turn rate: v_h·sin(rudder) / keel length.
/// </para>
/// <para>Limits: the island stays level (yaw only). A rider adds mass (<see cref="LoadKg"/>) but no reaction force.</para>
/// </summary>
public sealed class SkyIslandSailer
{
    private const float Dt = SimulationConstants.FixedMicroDeltaTime;
    // Largest travel in one collision sub-step: half a voxel, so a 1 m wall cannot be skipped (math constant).
    private const float MaxSubstepTravel = 0.5f;
    private const float Rho = AtmosphericWeatherEngine.AirDensityKgM3;

    private readonly SkyIslandSettings _settings;
    private int _massVersion = -1;
    private readonly int[] _probeX, _probeZ, _probeLo, _probeHi;
    private int _probeCount;
    private int _lastGroundHits, _lastIslandHits;

    public MobileVoxelPlatform Body { get; }
    public SkyIslandLayout Layout { get; }
    public float HeadingRad { get; private set; }
    /// <summary>World velocity of the centre of mass, m/s.</summary>
    public Vector3 Velocity { get; private set; }
    public float Sail01 { get; private set; }
    public int SailRows { get; private set; }
    public float RudderRad { get; private set; }
    public bool Anchored { get; private set; }
    /// <summary>Mass of riders and loose cargo on the deck, kg. It adds weight and inertia.</summary>
    public float LoadKg { get; set; }

    private float _malachorKg, _hullAreaM2, _sailAreaM2;

    /// <summary>Mass of the Malachor V voxels, kg (it carries the magnetic lift and feels the field drag).</summary>
    public float MalachorKg { get { RefreshMassDataIfEdited(); return _malachorKg; } }
    /// <summary>Area of the island rock and mast against the wind, m² (the sail is not in it).</summary>
    public float HullAreaM2 { get { RefreshMassDataIfEdited(); return _hullAreaM2; } }
    /// <summary>Area of the set sail rows, m².</summary>
    public float SailAreaM2 { get { RefreshMassDataIfEdited(); return _sailAreaM2; } }
    public float TotalMassKg => Body.MassKg + LoadKg;

    // Forces of the last tick, N (impulse bookkeeping and the status line).
    public Vector3 LastSailForce { get; private set; }
    public Vector3 LastHullForce { get; private set; }
    public Vector3 LastFieldForce { get; private set; }
    public Vector3 LastVerticalForce { get; private set; }
    /// <summary>Impulse of the obstacles in the last tick (the velocity that a block took away), N·s.</summary>
    public Vector3 LastContactImpulse { get; private set; }
    public SkyIslandStepFlags LastFlags { get; private set; }
    public Vector2 LastWind { get; private set; }
    /// <summary>Ticks in a row with an obstacle contact.</summary>
    public int AgroundTicks { get; private set; }
    public bool LastBlockOnTerrain { get; private set; }

    public SkyIslandSailer(MobileVoxelPlatform body, in SkyIslandLayout layout, in SkyIslandSettings settings, Vector3 centerOfMassWorld, float headingRad)
    {
        Body = body ?? throw new ArgumentNullException(nameof(body));
        Layout = layout;
        _settings = settings;
        int columns = body.SizeX * body.SizeZ;
        _probeX = new int[columns];
        _probeZ = new int[columns];
        _probeLo = new int[columns];
        _probeHi = new int[columns];
        HeadingRad = headingRad;
        RefreshMassData();
        Quaternion q = Yaw(headingRad);
        Body.Position = centerOfMassWorld - Vector3.Transform(Body.CenterOfMassLocal, q);
        Body.Orientation = q;
        Body.BeginTick();
    }

    public static Quaternion Yaw(float headingRad) => Quaternion.CreateFromAxisAngle(Vector3.UnitY, headingRad);

    /// <summary>Unit heading in the XZ plane (X → world X, Y → world Z): local +Z of the island.</summary>
    public static Vector2 HeadingVector(float headingRad) => new(MathF.Sin(headingRad), MathF.Cos(headingRad));

    /// <summary>Sets the sail (0 furled .. 1 all rows set). Sail rows are real voxels: mass and area change.</summary>
    public void SetSail(float sail01)
    {
        Sail01 = Math.Clamp(sail01, 0f, 1f);
        int rows = Anchored ? 0 : SkyIslandBuilder.SailRowsFor(Sail01, Layout);
        if (rows == SailRows) return;
        SailRows = rows;
        SkyIslandBuilder.ApplySailRows(Body, Layout, rows);
    }

    /// <summary>Sets the rudder angle, clamped to the largest rudder angle. Positive turns to starboard (right).</summary>
    public void SetRudder(float radians) => RudderRad = Math.Clamp(radians, -_settings.MaxRudderRadians, _settings.MaxRudderRadians);

    /// <summary>Anchored: the sail is furled and the field drag grows by the anchor factor, so the island stops.</summary>
    public void SetAnchored(bool anchored)
    {
        Anchored = anchored;
        SetSail(Sail01);
    }

    /// <summary>Float height of the centre of mass (lift = weight) for the present Malachor V mass and total mass, m.</summary>
    public float EquilibriumAltitudeM => ShatteredSpireBuoyancyEngine.EvaluateEquilibriumAltitudeMeters(MalachorKg, TotalMassKg);

    /// <summary>
    /// Steady speed along the heading in the wind <paramref name="wind"/> with the present sail: the speed where the
    /// drive (sail and hull windage along the heading) equals the field drag. Zero lateral slip assumed. m/s.
    /// </summary>
    public float TerminalSpeedAlongHeading(Vector2 wind)
    {
        RefreshMassDataIfEdited();
        Vector2 h = HeadingVector(HeadingRad);
        float kAlong = _settings.FieldDragAlong * MalachorKg * (Anchored ? _settings.AnchorDragFactor : 1f);
        float lo = -wind.Length() - 1f, hi = wind.Length() + 1f;
        for (int i = 0; i < 60; i++)
        {
            float v = 0.5f * (lo + hi);
            float net = AlongDrive(wind, h, v) - (kAlong * v);
            if (net > 0f) lo = v; else hi = v;
        }
        return 0.5f * (lo + hi);
    }

    private float AlongDrive(Vector2 wind, Vector2 h, float vAlong)
    {
        Vector2 u = wind - (h * vAlong);
        float uh = Vector2.Dot(u, h);
        return 0.5f * Rho * ((_settings.SailDragCoefficient * SailAreaM2 * uh * MathF.Abs(uh)) + (_settings.HullDragCoefficient * HullAreaM2 * u.Length() * uh));
    }

    /// <summary>One 60 Hz tick in the wind <paramref name="wind"/> (m/s, X → world X, Y → world Z). Zero heap allocation.</summary>
    public SkyIslandStepFlags Step(Vector2 wind, ISkyIslandObstacleField field)
    {
        ArgumentNullException.ThrowIfNull(field);
        RefreshMassDataIfEdited();
        LastWind = wind;
        var flags = Anchored ? SkyIslandStepFlags.Anchored : SkyIslandStepFlags.None;
        float m = TotalMassKg;
        if (m <= 0f) return flags;

        Vector3 com = Body.CenterOfMassWorld;
        Vector3 v = Velocity;

        // Vertical: Malachor V lift at the height of the centre of mass, weight, magnetic damping (implicit).
        float lift = MalachorKg * ShatteredSpireBuoyancyEngine.SpecificMagneticLiftPerKg
            * ShatteredSpireBuoyancyEngine.EvaluateMagneticFieldStrength01(com.Y);
        float weight = m * ShatteredSpireBuoyancyEngine.GravityMs2;
        float vy = (v.Y + ((lift - weight) / m * Dt)) / (1f + (_settings.VerticalDampingPerSecond * Dt));
        LastVerticalForce = new Vector3(0f, m * (vy - v.Y) / Dt, 0f);

        // Horizontal: sail and hull windage (explicit), field drag along and across the heading (implicit, stable).
        Vector2 h = HeadingVector(HeadingRad);
        Vector2 side = new(h.Y, -h.X);
        Vector2 vh = new(v.X, v.Z);
        Vector2 u = wind - vh;
        float uh = Vector2.Dot(u, h);
        Vector2 sail = 0.5f * Rho * _settings.SailDragCoefficient * SailAreaM2 * uh * MathF.Abs(uh) * h;
        Vector2 hull = 0.5f * Rho * _settings.HullDragCoefficient * HullAreaM2 * u.Length() * u;
        Vector2 air = sail + hull;
        float anchor = Anchored ? _settings.AnchorDragFactor : 1f;
        float kAlong = _settings.FieldDragAlong * MalachorKg * anchor;
        float kAcross = _settings.FieldDragAcross * MalachorKg * anchor;
        float va = (Vector2.Dot(vh, h) + (Vector2.Dot(air, h) / m * Dt)) / (1f + (kAlong / m * Dt));
        float vs = (Vector2.Dot(vh, side) + (Vector2.Dot(air, side) / m * Dt)) / (1f + (kAcross / m * Dt));
        Vector2 fieldDrag = -((kAlong * va * h) + (kAcross * vs * side));
        Vector2 vNew = (va * h) + (vs * side);
        LastSailForce = new Vector3(sail.X, 0f, sail.Y);
        LastHullForce = new Vector3(hull.X, 0f, hull.Y);
        LastFieldForce = new Vector3(fieldDrag.X, 0f, fieldDrag.Y);
        v = new Vector3(vNew.X, vy, vNew.Y);

        // Turn: the keel follows the heading, so the turn rate grows with the speed along it (bicycle rule).
        float omega = -va * MathF.Sin(RudderRad) / MathF.Max(1f, Layout.KeelLengthM);

        Vector3 contact = Vector3.Zero;
        Quaternion q = Body.Orientation;
        Vector3 pos = Body.Position;
        int overlap = CountObstacleOverlaps(field, pos, q);
        if (omega != 0f)
        {
            float heading = HeadingRad + (omega * Dt);
            Quaternion q2 = Yaw(heading);
            Vector3 pos2 = com - Vector3.Transform(Body.CenterOfMassLocal, q2);
            int c = CountObstacleOverlaps(field, pos2, q2);
            if (c > overlap) { flags |= SkyIslandStepFlags.RotationBlocked | BlockKind(); }
            else { HeadingRad = heading; q = q2; pos = pos2; overlap = c; }
        }

        // Translation: swept sub-steps, axis order Y, X, Z (as MobilePlatformDynamics). A move that raises the
        // number of overlapping columns is refused; the velocity on that axis goes to zero (the obstacle impulse).
        Vector3 d = v * Dt;
        float largest = MathF.Max(MathF.Abs(d.X), MathF.Max(MathF.Abs(d.Y), MathF.Abs(d.Z)));
        int steps = Math.Max(1, (int)MathF.Ceiling(largest / MaxSubstepTravel));
        Vector3 part = d / steps;
        for (int s = 0; s < steps; s++)
        {
            if (part.Y != 0f)
            {
                int c = CountObstacleOverlaps(field, pos + new Vector3(0f, part.Y, 0f), q);
                if (c > overlap) { contact.Y -= m * v.Y; part.Y = 0f; v.Y = 0f; flags |= SkyIslandStepFlags.BlockedY | BlockKind(); }
                else { pos.Y += part.Y; overlap = c; }
            }
            if (part.X != 0f)
            {
                int c = CountObstacleOverlaps(field, pos + new Vector3(part.X, 0f, 0f), q);
                if (c > overlap) { contact.X -= m * v.X; part.X = 0f; v.X = 0f; flags |= SkyIslandStepFlags.BlockedX | BlockKind(); }
                else { pos.X += part.X; overlap = c; }
            }
            if (part.Z != 0f)
            {
                int c = CountObstacleOverlaps(field, pos + new Vector3(0f, 0f, part.Z), q);
                if (c > overlap) { contact.Z -= m * v.Z; part.Z = 0f; v.Z = 0f; flags |= SkyIslandStepFlags.BlockedZ | BlockKind(); }
                else { pos.Z += part.Z; overlap = c; }
            }
        }

        Velocity = v;
        LastContactImpulse = contact;
        Body.MoveKinematic(pos, q);
        bool blocked = (flags & (SkyIslandStepFlags.BlockedX | SkyIslandStepFlags.BlockedY | SkyIslandStepFlags.BlockedZ | SkyIslandStepFlags.RotationBlocked)) != 0;
        AgroundTicks = blocked ? AgroundTicks + 1 : 0;
        if (blocked) LastBlockOnTerrain = (flags & SkyIslandStepFlags.OnTerrain) != 0;
        LastFlags = flags;
        return flags;
    }

    private SkyIslandStepFlags BlockKind() => _lastGroundHits > 0 ? SkyIslandStepFlags.OnTerrain : SkyIslandStepFlags.None;

    /// <summary>
    /// Number of island columns that touch an obstacle at the given pose: the keel bottom below the ground top plus the
    /// clearance, or the column span inside an anchored island. Zero heap allocation.
    /// </summary>
    public int CountObstacleOverlaps(ISkyIslandObstacleField field, Vector3 position, Quaternion orientation)
    {
        ArgumentNullException.ThrowIfNull(field);
        RefreshMassDataIfEdited();
        int ground = 0, islands = 0;
        for (int i = 0; i < _probeCount; i++)
        {
            Vector3 p = position + Vector3.Transform(new Vector3(_probeX[i] + 0.5f, 0f, _probeZ[i] + 0.5f), orientation);
            int x = (int)MathF.Floor(p.X), z = (int)MathF.Floor(p.Z);
            float bottom = position.Y + _probeLo[i];
            if (bottom < field.GroundTopY(x, z) + _settings.GroundClearanceM) { ground++; continue; }
            if (field.AnchoredIslandOverlaps(x, z, (int)MathF.Floor(bottom), (int)MathF.Floor(position.Y + _probeHi[i]))) islands++;
        }
        _lastGroundHits = ground;
        _lastIslandHits = islands;
        return ground + islands;
    }

    private void RefreshMassDataIfEdited()
    {
        if (Body.EditVersion != _massVersion) RefreshMassData();
    }

    /// <summary>After an edit: Malachor V mass, wind areas and the obstacle probe columns (no allocation).</summary>
    private void RefreshMassData()
    {
        _massVersion = Body.EditVersion;
        float malachor = MobileVoxelPlatform.DensityOf(MaterialId.ShatteredSpireStone);
        int malachorCount = 0, sail = 0, hull = 0;
        _probeCount = 0;
        for (int z = 0; z < Body.SizeZ; z++)
            for (int x = 0; x < Body.SizeX; x++)
            {
                int lo = -1, hiY = -1;
                for (int y = 0; y < Body.SizeY; y++)
                {
                    Voxel v = Body.GetVoxel(x, y, z);
                    if (!v.IsSolid) continue;
                    if (lo < 0) lo = y;
                    hiY = y;
                    if (v.Material == MaterialId.ShatteredSpireStone) malachorCount++;
                    if (Layout.IsSailCell(x, y, z)) sail++;
                }
                if (lo < 0) continue;
                _probeX[_probeCount] = x;
                _probeZ[_probeCount] = z;
                _probeLo[_probeCount] = lo;
                _probeHi[_probeCount] = hiY;
                _probeCount++;
            }
        // Hull area against the wind: cells of the frontal (local XY) projection with any solid voxel, sail cells left out.
        for (int y = 0; y < Body.SizeY; y++)
            for (int x = 0; x < Body.SizeX; x++)
                for (int z = 0; z < Body.SizeZ; z++)
                {
                    if (!Body.GetVoxel(x, y, z).IsSolid || Layout.IsSailCell(x, y, z)) continue;
                    hull++;
                    break;
                }
        _malachorKg = malachorCount * malachor;
        _sailAreaM2 = sail;
        _hullAreaM2 = hull;
    }

    /// <summary>
    /// Finds a free island near (<paramref name="nearX"/>, <paramref name="nearZ"/>): the nearest sky cell with no anchored
    /// island whose island rule, cut to the slider size, floats (enough Malachor V) at a height where it touches no
    /// terrain and no anchored island. Deterministic. Builds candidate grids (it allocates; call it outside a tick).
    /// </summary>
    public static bool TryFindFreeIsland(
        ulong worldSeed, float nearX, float nearZ, in SkyIslandSettings settings, in MobilePlatformSettings platformSettings,
        ISkyIslandObstacleField field, out SkyIslandSpawn spawn)
    {
        ArgumentNullException.ThrowIfNull(field);
        int hx = (int)MathF.Floor(nearX / SkyArchipelagoGenerator.CellSpacingMeters);
        int hz = (int)MathF.Floor(nearZ / SkyArchipelagoGenerator.CellSpacingMeters);
        var cells = new List<(float Distance, int X, int Z)>();
        int rings = settings.SpawnSearchRings;
        for (int dz = -rings; dz <= rings; dz++)
            for (int dx = -rings; dx <= rings; dx++)
            {
                int gx = hx + dx, gz = hz + dz;
                if (SkyArchipelagoGenerator.TryGetAnchoredIsland(worldSeed, gx, gz, out _)) continue;
                SkyIslandShape s = SkyArchipelagoGenerator.GetCellShape(worldSeed, gx, gz);
                cells.Add((MathF.Sqrt(((s.CenterX - nearX) * (s.CenterX - nearX)) + ((s.CenterZ - nearZ) * (s.CenterZ - nearZ))), gx, gz));
            }
        cells.Sort((a, b) => a.Distance != b.Distance ? a.Distance.CompareTo(b.Distance) : a.X != b.X ? a.X.CompareTo(b.X) : a.Z.CompareTo(b.Z));

        Vector2 current = settings.SkyCurrent(worldSeed);
        float heading = current.LengthSquared() > 1e-6f ? MathF.Atan2(current.X, current.Y) : 0f; // the sail faces downwind
        int tried = 0;
        foreach (var cell in cells)
        {
            tried++;
            SkyIslandShape rule = SkyArchipelagoGenerator.GetCellShape(worldSeed, cell.X, cell.Z);
            SkyIslandShape cut = rule.With(rule.CenterX, rule.TopY, rule.CenterZ, MathF.Min(rule.Radius, settings.MaxRadiusM), MathF.Min(rule.SpireHeight, settings.MaxKeelDepthM));
            MobileVoxelPlatform body = SkyIslandBuilder.Build(worldSeed, in cut, in settings, in platformSettings, out SkyIslandLayout layout, out Vector3 origin);
            Vector3 comRule = origin + body.CenterOfMassLocal;
            var probe = new SkyIslandSailer(body, in layout, in settings, comRule, heading);
            float eq = probe.EquilibriumAltitudeM;
            if (eq <= 0f) continue; // too little Malachor V to float
            var com = new Vector3(comRule.X, eq, comRule.Z);
            Quaternion q = Yaw(heading);
            if (probe.CountObstacleOverlaps(field, com - Vector3.Transform(body.CenterOfMassLocal, q), q) > 0) continue;
            spawn = new SkyIslandSpawn
            {
                Shape = cut,
                CellX = cell.X,
                CellZ = cell.Z,
                CenterOfMassWorld = com,
                HeadingRad = heading,
                MassKg = probe.TotalMassKg,
                MalachorKg = probe.MalachorKg,
                CellsTried = tried,
            };
            return true;
        }
        spawn = default;
        return false;
    }

    /// <summary>Builds the island of <paramref name="spawn"/> and its sailer (the same grid on every thread).</summary>
    public static SkyIslandSailer Create(ulong worldSeed, in SkyIslandSpawn spawn, in SkyIslandSettings settings, in MobilePlatformSettings platformSettings)
    {
        SkyIslandShape shape = spawn.Shape;
        MobileVoxelPlatform body = SkyIslandBuilder.Build(worldSeed, in shape, in settings, in platformSettings, out SkyIslandLayout layout, out _);
        return new SkyIslandSailer(body, in layout, in settings, spawn.CenterOfMassWorld, spawn.HeadingRad);
    }
}
