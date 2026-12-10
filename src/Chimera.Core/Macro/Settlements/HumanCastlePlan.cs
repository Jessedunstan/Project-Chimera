using System;
using System.Collections.Generic;
using Chimera.Core.Macro.Geology;
using Chimera.Core.Macro.Materials;

namespace Chimera.Core.Macro.Settlements;

/// <summary>Build phase of a castle job. Phases run in this order: foundation first, then up.</summary>
public enum HumanCastlePhase : byte
{
    /// <summary>Footings that replace terrain under the walls, towers and keep walls, and the cistern pit.</summary>
    Foundation = 0,

    /// <summary>Curtain wall, corner towers, gatehouse, wall walk with crenellations, wall stair and gate ramps.</summary>
    Curtain = 1,

    /// <summary>Keep: plinth, walls, spiral stair, central pillar, wooden floors and the door ramp.</summary>
    Keep = 2
}

/// <summary>One planned voxel write. <see cref="MaterialId.None"/> means "dig this cell out".</summary>
public readonly record struct HumanCastleVoxelOp(int X, int Y, int Z, MaterialId Material, HumanCastlePhase Phase, bool ReplacesTerrain)
{
    public bool IsDig => Material == MaterialId.None;
}

/// <summary>A course of masonry: the ops of one phase on one voxel layer (split when it is longer than the job bound).</summary>
public readonly record struct HumanCastleJob(HumanCastlePhase Phase, int Y, int OpStart, int OpCount);

/// <summary>
/// The plan of a Human castle as an ordered list of jobs of real voxels. Humans do not sing wood into shape: they quarry
/// stone and lay it by hand, course by course. All sizes derive from <see cref="HumanCastleSettings"/> (sliders) and
/// the terrain heights of the stratigraphy; nothing is a fixed coordinate. The plan is built once (it allocates);
/// the build engine reads it without allocation.
/// </summary>
public sealed class HumanCastlePlan
{
    /// <summary>Buffer bound of the plan.</summary>
    public const int MaxVoxelOps = 65536;

    /// <summary>Most ops in one job (buffer bound of a course).</summary>
    public const int MaxOpsPerJob = 256;

    private const int SideCount = 4; // the four sides of a square ward

    private static readonly int[] SideDx = { 1, -1, 0, 0 };
    private static readonly int[] SideDz = { 0, 0, 1, -1 };

    private readonly GeologicalStratigraphyGenerator _strat;
    private readonly HumanCastleSettings _s;
    private readonly HashSet<long> _taken = new();
    private readonly HashSet<long> _usedColumns = new();
    private readonly List<(long Key, HumanCastleVoxelOp Op)> _pending = new();

    private readonly HumanCastleVoxelOp[] _ops;
    private readonly HumanCastleJob[] _jobs;

    public HumanCastleSite Site { get; }
    public MaterialId Stone { get; }
    public MaterialId Wood { get; } = MaterialId.WoodOak;

    /// <summary>Inner half width of the ward.</summary>
    public int WardHalf { get; }
    public int WallThickness => _s.WallThickness;

    /// <summary>Half width of the whole castle footprint (towers included).</summary>
    public int Reach { get; }

    /// <summary>Y of the wall walk blocks: a walker stands at <c>WallTopY + 1</c>.</summary>
    public int WallTopY { get; }
    public int TowerTopY { get; }

    /// <summary>Side of the gate: 0 = +X, 1 = -X, 2 = +Z, 3 = -Z.</summary>
    public int GateSide { get; }
    public int GateFloorY { get; }
    public int GateWidth => _s.GateWidth;
    public int GateHeight => _s.GateHeight;

    /// <summary>Mean ground slope in front of each side, in metres of height per metre of approach.</summary>
    public float GetApproachSlope(int side) => _approachSlope[side];
    private readonly float[] _approachSlope = new float[SideCount];

    public int KeepCenterX { get; }
    public int KeepCenterZ { get; }
    public int KeepHalf { get; }
    public int KeepGroundY { get; }
    public int KeepTopFloorY { get; }
    public int KeepDoorX { get; }
    public int KeepDoorZ { get; }
    public int KeepFloorCount => _s.KeepFloors;

    public int WellX { get; }
    public int WellZ { get; }
    public int WellWaterY { get; }

    /// <summary>True when the wall stair reaches the ground inside the ward (the wall walk is reachable).</summary>
    public bool WallStairReachesGround { get; }

    /// <summary>Terrain voxels that the foundations and the cistern replace (the only non-air cells the plan writes).</summary>
    public int TerrainVoxelsReplaced { get; }

    public int StoneVoxelCount { get; }
    public bool IsTruncated { get; }

    public int OpCount { get; }
    public int JobCount { get; }
    public ReadOnlySpan<HumanCastleVoxelOp> Ops => _ops.AsSpan(0, OpCount);
    public ReadOnlySpan<HumanCastleJob> Jobs => _jobs.AsSpan(0, JobCount);

    /// <summary>World X/Z of the gate centre on the outside of the wall.</summary>
    public (int X, int Z) GateOutside
    {
        get
        {
            int d = WardHalf + _s.WallThickness + 1;
            return (Site.CenterX + (SideDx[GateSide] * d), Site.CenterZ + (SideDz[GateSide] * d));
        }
    }

    public HumanCastlePlan(GeologicalStratigraphyGenerator stratigraphy, in HumanCastleSite site, in HumanCastleSettings settings)
    {
        ArgumentNullException.ThrowIfNull(stratigraphy);
        _strat = stratigraphy;
        _s = settings;
        Site = site;
        Stone = site.LocalRock != MaterialId.None ? site.LocalRock : HumanCastleSiteLocator.FindLocalRock(stratigraphy, site.CenterX, site.CenterZ, site.SurfaceY);
        if (Stone == MaterialId.None)
        {
            throw new ArgumentException("No building stone under the site. Choose a site with HumanCastleSiteLocator.TryLocate.", nameof(site));
        }

        int half = settings.WardHalfWidth;
        int t = settings.WallThickness;
        int ts = settings.TowerSize;
        WardHalf = half;
        Reach = half + t + ts;
        int cx = site.CenterX, cz = site.CenterZ;

        // 1. Gate side: the side with the gentlest approach slope in front of the wall.
        int approach = half;
        float bestSlope = float.MaxValue;
        for (int side = 0; side < SideCount; side++)
        {
            int prev = G(cx + (SideDx[side] * (half + t)), cz + (SideDz[side] * (half + t)));
            float rise = 0;
            for (int d = 1; d <= approach; d++)
            {
                int h = G(cx + (SideDx[side] * (half + t + d)), cz + (SideDz[side] * (half + t + d)));
                rise += Math.Abs(h - prev);
                prev = h;
            }
            _approachSlope[side] = rise / approach;
            if (_approachSlope[side] < bestSlope)
            {
                bestSlope = _approachSlope[side];
                GateSide = side;
            }
        }

        // 2. Levels. The wall base follows the ground; the wall top is one level (it holds the gate lintel).
        int maxG = int.MinValue;
        int gateFloor = int.MinValue;
        for (int dz = -Reach; dz <= Reach; dz++)
        {
            for (int dx = -Reach; dx <= Reach; dx++)
            {
                if (IsWallColumn(dx, dz) || IsTowerColumn(dx, dz))
                {
                    maxG = Math.Max(maxG, G(cx + dx, cz + dz));
                }
                if (IsGateColumn(dx, dz))
                {
                    gateFloor = Math.Max(gateFloor, G(cx + dx, cz + dz));
                }
            }
        }
        GateFloorY = gateFloor;
        WallTopY = Math.Max(maxG + settings.WallHeight, gateFloor + settings.GateHeight + 1);
        TowerTopY = WallTopY + settings.TowerExtraHeight;

        // 3. Keep on the highest ground of the ward, with a free margin for the wall stair and the gate ramps.
        int keepInner = settings.KeepInnerSide | 1; // odd, so that the pillar is on the centre column
        KeepHalf = (keepInner + 1) / 2;
        int limit = half - 4 - KeepHalf;
        float bestMean = float.MinValue;
        for (int kz = -limit; kz <= limit; kz++)
        {
            for (int kx = -limit; kx <= limit; kx++)
            {
                float sum = 0;
                for (int dz = -KeepHalf; dz <= KeepHalf; dz++)
                {
                    for (int dx = -KeepHalf; dx <= KeepHalf; dx++)
                    {
                        sum += G(cx + kx + dx, cz + kz + dz);
                    }
                }
                if (sum > bestMean)
                {
                    bestMean = sum;
                    KeepCenterX = cx + kx;
                    KeepCenterZ = cz + kz;
                }
            }
        }

        // 4. Footings under the curtain, the towers and the keep walls.
        for (int dz = -Reach - 1; dz <= Reach + 1; dz++)
        {
            for (int dx = -Reach - 1; dx <= Reach + 1; dx++)
            {
                int x = cx + dx, z = cz + dz;
                bool keepWall = Math.Max(Math.Abs(x - KeepCenterX), Math.Abs(z - KeepCenterZ)) == KeepHalf;
                if (IsWallColumn(dx, dz) || IsTowerColumn(dx, dz) || IsGateTowerColumn(dx, dz) || keepWall)
                {
                    int g = G(x, z);
                    for (int y = g - t + 1; y <= g; y++)
                    {
                        Add(x, y, z, Stone, HumanCastlePhase.Foundation, 0, replacesTerrain: true);
                    }
                }
            }
        }

        // 5. Curtain: towers, walls with the gate opening and lintel, merlons, gatehouse towers.
        BuildCurtain(cx, cz);

        // 6. Wall stair on the inner face of the side opposite the gate, and ramps through the gate.
        int stairSide = GateSide ^ 1;
        WallStairReachesGround = BuildWallStair(cx, cz, stairSide);
        BuildGateRamps(cx, cz);

        // 7. Keep.
        BuildKeep(out int keepGround, out int keepTop, out int doorX, out int doorZ);
        KeepGroundY = keepGround;
        KeepTopFloorY = keepTop;
        KeepDoorX = doorX;
        KeepDoorZ = doorZ;

        // 8. Cistern: the free ward column nearest the centre, one storey deep, water in its bottom cell.
        (WellX, WellZ, WellWaterY) = BuildCistern(cx, cz);

        // 9. Order the ops (phase, layer, support order, position) and cut them into jobs.
        _pending.Sort((a, b) => a.Key.CompareTo(b.Key));
        int count = Math.Min(_pending.Count, MaxVoxelOps);
        IsTruncated = _pending.Count > MaxVoxelOps;
        _ops = new HumanCastleVoxelOp[count];
        var jobs = new List<HumanCastleJob>();
        int replaced = 0, stone = 0;
        int jobStart = 0;
        for (int i = 0; i < count; i++)
        {
            _ops[i] = _pending[i].Op;
            replaced += _ops[i].ReplacesTerrain ? 1 : 0;
            stone += _ops[i].Material == Stone ? 1 : 0;
            bool cut = i + 1 == count
                || _pending[i + 1].Op.Phase != _ops[i].Phase
                || _pending[i + 1].Op.Y != _ops[i].Y
                || (i + 1 - jobStart) >= MaxOpsPerJob;
            if (cut)
            {
                jobs.Add(new HumanCastleJob(_ops[i].Phase, _ops[i].Y, jobStart, i + 1 - jobStart));
                jobStart = i + 1;
            }
        }
        _jobs = jobs.ToArray();
        OpCount = count;
        JobCount = _jobs.Length;
        TerrainVoxelsReplaced = replaced;
        StoneVoxelCount = stone;
        _pending.Clear();
    }

    /// <summary>Locates a site and plans the castle on it. Returns null when the terrain gives no site.</summary>
    public static HumanCastlePlan? CreateNear(
        GeologicalStratigraphyGenerator stratigraphy,
        in HumanCastleSettings settings,
        int fromX,
        int fromZ,
        ReadOnlySpan<int> avoidX,
        ReadOnlySpan<int> avoidZ)
    {
        if (!HumanCastleSiteLocator.TryLocate(stratigraphy, settings, fromX, fromZ, avoidX, avoidZ, out HumanCastleSite site)
            || site.LocalRock == MaterialId.None)
        {
            return null;
        }
        return new HumanCastlePlan(stratigraphy, site, settings);
    }

    /// <summary>Terrain surface height at a column.</summary>
    public int G(int x, int z) => _strat.GetSurfaceElevation(x, z);

    // ---------------------------------------------------------------------------------------------------------
    // Footprint classification (offsets from the ward centre)
    // ---------------------------------------------------------------------------------------------------------

    private static int Cheb(int dx, int dz) => Math.Max(Math.Abs(dx), Math.Abs(dz));

    public bool IsWallColumn(int dx, int dz)
    {
        int c = Cheb(dx, dz);
        return c >= WardHalf && c <= WardHalf + _s.WallThickness - 1;
    }

    /// <summary>The outer row of the curtain, which carries the merlons.</summary>
    public bool IsOuterWallRow(int dx, int dz) => Cheb(dx, dz) == WardHalf + _s.WallThickness - 1;

    /// <summary>Corner towers: squares that project out of the four corners of the curtain.</summary>
    public bool IsTowerColumn(int dx, int dz)
    {
        int lo = WardHalf + _s.WallThickness - 1;
        int hi = lo + _s.TowerSize - 1;
        int ax = Math.Abs(dx), az = Math.Abs(dz);
        return ax >= lo && ax <= hi && az >= lo && az <= hi;
    }

    /// <summary>Position along the side (u) and outward depth (w) of an offset relative to the gate side.</summary>
    private void GateFrame(int dx, int dz, out int u, out int w)
    {
        bool xSide = GateSide < 2;
        int sign = xSide ? SideDx[GateSide] : SideDz[GateSide];
        w = (xSide ? dx : dz) * sign;
        u = xSide ? dz : dx;
    }

    private int GateU0 => -(_s.GateWidth / 2);
    private int GateU1 => GateU0 + _s.GateWidth - 1;

    /// <summary>
    /// True for the road in front of the gate: the strip on the gate axis, outside the wall, as wide as the gate plus
    /// a tower width on each side (the gatehouse and a margin). Quarries keep out of it.
    /// </summary>
    public bool IsInGateApproach(int x, int z)
    {
        GateFrame(x - Site.CenterX, z - Site.CenterZ, out int u, out int w);
        return w > 0 && u >= GateU0 - _s.TowerSize && u <= GateU1 + _s.TowerSize;
    }

    /// <summary>Wall columns of the gate passage.</summary>
    public bool IsGateColumn(int dx, int dz)
    {
        GateFrame(dx, dz, out int u, out int w);
        return u >= GateU0 && u <= GateU1 && w >= WardHalf && w <= WardHalf + _s.WallThickness - 1;
    }

    /// <summary>Gatehouse towers: two columns wide on each side of the passage, projecting out of the wall.</summary>
    public bool IsGateTowerColumn(int dx, int dz)
    {
        GateFrame(dx, dz, out int u, out int w);
        bool beside = (u >= GateU0 - 2 && u <= GateU0 - 1) || (u >= GateU1 + 1 && u <= GateU1 + 2);
        return beside && w >= WardHalf + _s.WallThickness && w <= WardHalf + _s.WallThickness + _s.TowerSize - 2;
    }

    // ---------------------------------------------------------------------------------------------------------
    // Builders
    // ---------------------------------------------------------------------------------------------------------

    private void BuildCurtain(int cx, int cz)
    {
        int period = _s.MerlonWidth + _s.CrenelGapWidth;
        int lintelY = GateFloorY + _s.GateHeight + 1;
        for (int dz = -Reach; dz <= Reach; dz++)
        {
            for (int dx = -Reach; dx <= Reach; dx++)
            {
                int x = cx + dx, z = cz + dz;
                int g = G(x, z);
                if (IsTowerColumn(dx, dz) || IsGateTowerColumn(dx, dz))
                {
                    for (int y = g + 1; y <= TowerTopY; y++)
                    {
                        Add(x, y, z, Stone, HumanCastlePhase.Curtain, 0);
                    }
                    // Tower merlons on the outer edge only, so the tower top stays a platform.
                    if (IsTowerEdge(dx, dz) && ((dx + dz + (2 * Reach)) % period) < _s.MerlonWidth)
                    {
                        Add(x, TowerTopY + 1, z, Stone, HumanCastlePhase.Curtain, 0);
                    }
                    continue;
                }

                if (!IsWallColumn(dx, dz))
                {
                    continue;
                }

                bool gate = IsGateColumn(dx, dz);
                for (int y = g + 1; y <= WallTopY; y++)
                {
                    if (gate && y > GateFloorY && y < lintelY)
                    {
                        continue; // the passage
                    }
                    bool lintel = gate && y == lintelY;
                    Add(x, y, z, lintel ? Wood : Stone, HumanCastlePhase.Curtain, (byte)(lintel ? 1 : 0));
                }

                if (IsOuterWallRow(dx, dz))
                {
                    int along = Math.Abs(dx) == WardHalf + _s.WallThickness - 1 ? dz : dx;
                    if (((along + (2 * Reach)) % period) < _s.MerlonWidth)
                    {
                        Add(x, WallTopY + 1, z, Stone, HumanCastlePhase.Curtain, 0);
                    }
                }
            }
        }
    }

    private bool IsTowerEdge(int dx, int dz)
    {
        bool corner = IsTowerColumn(dx, dz);
        bool self = corner || IsGateTowerColumn(dx, dz);
        if (!self) return false;
        // An edge column has at least one horizontal neighbour that is not tower.
        return !(IsTowerOrGateTower(dx + 1, dz) && IsTowerOrGateTower(dx - 1, dz) && IsTowerOrGateTower(dx, dz + 1) && IsTowerOrGateTower(dx, dz - 1));
    }

    private bool IsTowerOrGateTower(int dx, int dz) => IsTowerColumn(dx, dz) || IsGateTowerColumn(dx, dz);

    /// <summary>
    /// A straight flight of steps along the inner face of a wall: its top block is level with the wall walk, each next
    /// step one voxel lower, until the step meets the ground. Returns false when the row ends first.
    /// </summary>
    private bool BuildWallStair(int cx, int cz, int side)
    {
        bool xSide = side < 2;
        int sign = xSide ? SideDx[side] : SideDz[side];
        int row = (WardHalf - 1) * sign;
        int start = -(WardHalf - 2);
        for (int k = 0; start + k <= WardHalf - 2; k++)
        {
            int u = start + k;
            int x = cx + (xSide ? row : u);
            int z = cz + (xSide ? u : row);
            int h = WallTopY - k;
            int g = G(x, z);
            if (h <= g)
            {
                return true;
            }
            for (int y = g + 1; y <= h; y++)
            {
                Add(x, y, z, Stone, HumanCastlePhase.Curtain, 0);
            }
        }
        return false;
    }

    /// <summary>Stone threshold in the passage and step ramps down to the ground outside and inside the gate.</summary>
    private void BuildGateRamps(int cx, int cz)
    {
        bool xSide = GateSide < 2;
        int sign = xSide ? SideDx[GateSide] : SideDz[GateSide];
        for (int u = GateU0; u <= GateU1; u++)
        {
            for (int w = WardHalf; w <= WardHalf + _s.WallThickness - 1; w++)
            {
                (int x, int z) = GateCell(cx, cz, xSide, sign, u, w);
                for (int y = G(x, z) + 1; y <= GateFloorY; y++)
                {
                    Add(x, y, z, Stone, HumanCastlePhase.Curtain, 0);
                }
            }

            RunDown(cx, cz, xSide, sign, u, WardHalf + _s.WallThickness, +1, GateFloorY);
            RunDown(cx, cz, xSide, sign, u, WardHalf - 1, -1, GateFloorY);
        }
    }

    private static (int X, int Z) GateCell(int cx, int cz, bool xSide, int sign, int u, int w) =>
        xSide ? (cx + (w * sign), cz + u) : (cx + u, cz + (w * sign));

    private void RunDown(int cx, int cz, bool xSide, int sign, int u, int w0, int dir, int topY)
    {
        for (int k = 0; k <= Reach; k++)
        {
            (int x, int z) = GateCell(cx, cz, xSide, sign, u, w0 + (dir * k));
            int h = topY - 1 - k;
            int g = G(x, z);
            if (h <= g)
            {
                return;
            }
            for (int y = g + 1; y <= h; y++)
            {
                Add(x, y, z, Stone, HumanCastlePhase.Curtain, 0);
            }
        }
    }

    private void BuildKeep(out int groundY, out int topY, out int doorX, out int doorZ)
    {
        int kx = KeepCenterX, kz = KeepCenterZ, kh = KeepHalf, ring = kh - 1;
        groundY = int.MinValue;
        for (int dz = -kh; dz <= kh; dz++)
        {
            for (int dx = -kh; dx <= kh; dx++)
            {
                groundY = Math.Max(groundY, G(kx + dx, kz + dz));
            }
        }
        int fh = _s.KeepFloorHeight;
        topY = groundY + ((_s.KeepFloors - 1) * fh);

        // The door faces the gate side of the ward.
        int ddx = SideDx[GateSide], ddz = SideDz[GateSide];
        doorX = kx + (ddx * kh);
        doorZ = kz + (ddz * kh);
        int period = _s.MerlonWidth + _s.CrenelGapWidth;

        for (int dz = -kh; dz <= kh; dz++)
        {
            for (int dx = -kh; dx <= kh; dx++)
            {
                int x = kx + dx, z = kz + dz;
                int g = G(x, z);
                for (int y = g + 1; y <= groundY; y++)
                {
                    Add(x, y, z, Stone, HumanCastlePhase.Keep, 0); // plinth: the ground floor
                }

                int c = Cheb(dx, dz);
                if (c == kh)
                {
                    bool door = x == doorX && z == doorZ;
                    for (int y = groundY + 1; y <= topY + 1; y++)
                    {
                        if (door && y <= groundY + 3)
                        {
                            continue; // door: 1 wide, 3 high
                        }
                        Add(x, y, z, Stone, HumanCastlePhase.Keep, 0);
                    }
                    if (((dx + dz + (2 * kh)) % period) < _s.MerlonWidth)
                    {
                        Add(x, topY + 2, z, Stone, HumanCastlePhase.Keep, 0);
                    }
                }
                else if (dx == 0 && dz == 0)
                {
                    for (int y = groundY + 1; y <= topY; y++)
                    {
                        Add(x, y, z, Stone, HumanCastlePhase.Keep, 0); // central pillar
                    }
                }
                else if (c < ring)
                {
                    for (int f = 1; f < _s.KeepFloors; f++)
                    {
                        // Wooden floors grow out from the pillar, so each plank rests on one laid before it.
                        Add(x, groundY + (f * fh), z, Wood, HumanCastlePhase.Keep, (byte)(2 + Math.Abs(dx) + Math.Abs(dz)));
                    }
                }
            }
        }

        // Spiral stair on the ring between the walls and the floors: one step up for each ring cell.
        Span<int> rx = stackalloc int[8 * ring];
        Span<int> rz = stackalloc int[8 * ring];
        int n = 0;
        for (int z = -ring; z <= ring; z++) { rx[n] = ring; rz[n++] = z; }
        for (int x = ring - 1; x >= -ring; x--) { rx[n] = x; rz[n++] = ring; }
        for (int z = ring - 1; z >= -ring; z--) { rx[n] = -ring; rz[n++] = z; }
        for (int x = -ring + 1; x <= ring - 1; x++) { rx[n] = x; rz[n++] = -ring; }
        int startIndex = 0;
        for (int i = 0; i < n; i++)
        {
            if (rx[i] == ddx * ring && rz[i] == ddz * ring)
            {
                startIndex = i;
            }
        }
        int steps = (_s.KeepFloors - 1) * fh;
        for (int i = 1; i <= steps; i++)
        {
            int r = (startIndex + i) % n;
            Add(kx + rx[r], groundY + i, kz + rz[r], Stone, HumanCastlePhase.Keep, 1);
        }

        // Door ramp: steps down from the threshold to the ward ground.
        for (int k = 1; k <= KeepHalf + 4; k++)
        {
            int x = doorX + (ddx * k), z = doorZ + (ddz * k);
            int h = groundY - k;
            int g = G(x, z);
            if (h <= g)
            {
                break;
            }
            for (int y = g + 1; y <= h; y++)
            {
                Add(x, y, z, Stone, HumanCastlePhase.Keep, 0);
            }
        }
    }

    private (int X, int Z, int WaterY) BuildCistern(int cx, int cz)
    {
        int limit = WardHalf - 3;
        int depth = _s.KeepFloorHeight;
        for (int r = 0; r <= limit; r++)
        {
            for (int dz = -r; dz <= r; dz++)
            {
                for (int dx = -r; dx <= r; dx++)
                {
                    if (Cheb(dx, dz) != r) continue;
                    int x = cx + dx, z = cz + dz;
                    if (!IsColumnFree(x, z) || !IsColumnFree(x + 1, z) || !IsColumnFree(x - 1, z) || !IsColumnFree(x, z + 1) || !IsColumnFree(x, z - 1))
                    {
                        continue;
                    }
                    if (Math.Max(Math.Abs(x - KeepCenterX), Math.Abs(z - KeepCenterZ)) <= KeepHalf + 1)
                    {
                        continue;
                    }

                    int g = G(x, z);
                    int bottom = g - depth + 1;
                    Add(x, bottom, z, MaterialId.LiquidWater, HumanCastlePhase.Foundation, 0, replacesTerrain: true);
                    for (int y = bottom + 1; y <= g; y++)
                    {
                        Add(x, y, z, MaterialId.None, HumanCastlePhase.Foundation, 0, replacesTerrain: true);
                    }
                    // Stone curb around the shaft, on the ground.
                    Add(x + 1, G(x + 1, z) + 1, z, Stone, HumanCastlePhase.Keep, 0);
                    Add(x - 1, G(x - 1, z) + 1, z, Stone, HumanCastlePhase.Keep, 0);
                    Add(x, G(x, z + 1) + 1, z + 1, Stone, HumanCastlePhase.Keep, 0);
                    Add(x, G(x, z - 1) + 1, z - 1, Stone, HumanCastlePhase.Keep, 0);
                    return (x, z, bottom);
                }
            }
        }
        return (cx, cz, int.MinValue);
    }

    private static long ColumnKey(int x, int z) => ((long)x << 32) ^ (uint)z;

    private bool IsColumnFree(int x, int z) => !_usedColumns.Contains(ColumnKey(x, z));

    private void Add(int x, int y, int z, MaterialId material, HumanCastlePhase phase, byte support, bool replacesTerrain = false)
    {
        long cell = ((long)(x & 0xFFFFF) << 40) | ((long)(y & 0xFFFFF) << 20) | (long)(z & 0xFFFFF);
        if (!_taken.Add(cell))
        {
            return; // first writer wins: a cell gets one op
        }
        _usedColumns.Add(ColumnKey(x, z));

        // Sort key: phase, layer, support order, then position (offsets from the ward centre fit in 12 bits).
        long key = ((long)phase << 56)
            | ((long)((y + 2048) & 0xFFF) << 44)
            | ((long)support << 36)
            | ((long)((x - Site.CenterX + 2048) & 0xFFF) << 24)
            | ((long)((z - Site.CenterZ + 2048) & 0xFFF) << 12);
        _pending.Add((key, new HumanCastleVoxelOp(x, y, z, material, phase, replacesTerrain)));
    }

    /// <summary>Deterministic hash of the ordered plan (for tests and save checks).</summary>
    public ulong ComputePlanHash()
    {
        ulong h = 14695981039346656037UL; // FNV-1a offset basis
        foreach (ref readonly HumanCastleVoxelOp op in Ops)
        {
            h = (h ^ (uint)op.X) * 1099511628211UL;
            h = (h ^ (uint)op.Y) * 1099511628211UL;
            h = (h ^ (uint)op.Z) * 1099511628211UL;
            h = (h ^ (ushort)op.Material) * 1099511628211UL;
        }
        return h;
    }
}
