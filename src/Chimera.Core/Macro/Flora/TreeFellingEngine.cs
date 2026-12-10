using System;
using System.Collections.Generic;
using System.Numerics;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Voxels;
using Chimera.Core.Voxels.Mobile;

namespace Chimera.Core.Macro.Flora;

/// <summary>What the structural rule found at a tree section.</summary>
public enum TreeSectionState : byte
{
    /// <summary>The cell is not tree wood, or nothing was evaluated.</summary>
    NotEvaluated,
    /// <summary>The wood above the section reaches the ground (or rock) by another path: the section carries no load alone.</summary>
    Supported,
    /// <summary>The section or the body is larger than the buffer capacity: the tree is not felled.</summary>
    TooLarge,
    /// <summary>The section carries the load (stresses below the fracture stresses of the wood).</summary>
    Holds,
    /// <summary>The section is cut through, but the centre of mass is above the stump contact: the tree stands on its stump.</summary>
    SeveredBalanced,
    /// <summary>The section broke (or is cut through with the centre of mass outside the contact): the part above falls.</summary>
    Fails,
    /// <summary>Another tree is falling: the evaluation waits for the next strike or push.</summary>
    Busy,
}

/// <summary>The result of the structural rule at one section. Stresses in Pa, mass in kg.</summary>
public readonly record struct TreeSectionVerdict(
    TreeSectionState State,
    int SectionY,
    float AreaM2,
    float TensionStressPa,
    float CompressionStressPa,
    float TensileFracturePa,
    float CompressiveFracturePa,
    float BodyMassKg,
    int BodyVoxels,
    Vector3 FallDirection);

/// <summary>The result of one chop strike.</summary>
public readonly record struct TreeChopOutcome(
    bool IsTreeWood,
    bool Deflected,
    int MicroVoxelsCut,
    int MicroVoxelsLeftInCell,
    float ChipMassKg,
    int ChipsNotPlaced,
    TreeSectionVerdict Section);

/// <summary>What happened in one fall tick (simulation worker reads it after <see cref="TreeFellingEngine.Step"/>).</summary>
public struct TreeFallTick
{
    public bool Active;
    public bool Landed;
    /// <summary>A wood voxel of the body swept through the given body box this tick (once per fall). The striker is the voxel.</summary>
    public bool BodyHit;
    public StrikerGeometry BodyHitStriker;
    public int LandedVoxels;
    public int PiledMicroVoxels;
    public int FluidCellsEntered;
    public float FluidVolumeMovedM3;
    public float FluidVolumeNotMovedM3;
    public Vector3 SplashPoint;
    public float SplashEnergyJoules;
    public float FallSeconds;
    public float ImpactSpeedMs;
}

/// <summary>The pose of the falling body for the presenter: the body voxel grid's origin and rotation.</summary>
public readonly record struct TreeFallPose(int Serial, bool Active, Vector3 Position, Quaternion Orientation);

/// <summary>
/// Physical tree felling. A chop (<see cref="Chop"/>) cuts a notch with <see cref="TreeChopEngine"/>, drops the chips as a
/// micro-voxel pile, and tests the section at the struck cell. A push (<see cref="Push"/>) by any moving body tests the
/// base section of the tree it touches. One structural rule decides both: the part above the section (wood by 6-neighbour
/// links, plus the canopy near it) loads the remaining section with its weight W at its centre of mass C, plus the push
/// moment; sigma_c = W/A + M c_c / I and sigma_t = M c_t / I - W/A are compared with the compressive and tensile fracture
/// stresses of the wood. A section that is cut through holds only while C is above the stump contact. A failed section
/// starts a rigid fall about the hinge edge (theta'' = tau / I_hinge, gravity from the slider), which lands as real voxels.
/// Simulation worker only. The per-tick step allocates nothing.
/// </summary>
public sealed class TreeFellingEngine
{
    public const float TickSeconds = 1f / 60f; // the fixed simulation tick

    private readonly TreeFellingSettings _settings;

    // Flood fill buffers (capacity from the settings).
    private readonly (int X, int Y, int Z, int Depth)[] _queue;
    private readonly HashSet<(int X, int Y, int Z)> _visited;
    private readonly (int X, int Z)[] _sectionCells;
    private readonly HashSet<(int X, int Z)> _sectionSet;
    private readonly MicroVoxelBrick8x8x8[] _sectionBricks;
    private readonly int[] _sectionLayer;
    private readonly bool[] _sectionCarved;
    private int _sectionCount;
    private int _sectionY;
    private MaterialId _sectionMaterial;

    // Body (the part above the section).
    private readonly (int X, int Y, int Z)[] _bodyCell;
    private readonly MaterialId[] _bodyMaterial;
    private readonly short[] _bodyMicro;        // 512 for a full voxel, less for a carved cell or the top of a cut cell
    private readonly float[] _bodyMass;
    private int _bodyCount;
    private float _bodyMassKg;
    private Vector3 _bodyCom;

    private readonly Dictionary<(int X, int Y, int Z), float> _chopCarry = new();

    // Fall state.
    private Vector3 _pivot;
    private Vector3 _axis;
    private Vector3 _fallDirection;
    private Vector3 _comOffset;
    private float _inertia;
    private float _theta;
    private float _omega;
    private int _fallTicks;
    private bool _bodyHitDone;
    private (int X, int Y, int Z) _bodyMin;
    private int _stumpX, _stumpY, _stumpZ;

    public TreeFellingEngine(in TreeFellingSettings settings)
    {
        _settings = settings;
        int cap = settings.MaxBodyVoxels;
        _queue = new (int, int, int, int)[cap];
        _visited = new HashSet<(int, int, int)>(cap);
        _sectionCells = new (int, int)[settings.MaxSectionCells];
        _sectionSet = new HashSet<(int, int)>(settings.MaxSectionCells);
        _sectionBricks = new MicroVoxelBrick8x8x8[settings.MaxSectionCells];
        _sectionLayer = new int[settings.MaxSectionCells];
        _sectionCarved = new bool[settings.MaxSectionCells];
        _bodyCell = new (int, int, int)[cap];
        _bodyMaterial = new MaterialId[cap];
        _bodyMicro = new short[cap];
        _bodyMass = new float[cap];
    }

    public TreeFellingSettings Settings => _settings;
    public bool IsFalling { get; private set; }
    public int FallSerial { get; private set; }
    /// <summary>Mass of the body when its fall started (Law X), kg.</summary>
    public float FallStartMassKg { get; private set; }
    /// <summary>Mass written back into the world when the body landed: voxels plus micro-voxel piles, kg.</summary>
    public float FallLandedMassKg { get; private set; }
    /// <summary>Mass that could not be put back (pile search bound or unloaded chunks around the stump), kg. Should be 0.</summary>
    public float FallUnplacedMassKg { get; private set; }
    public Vector3 FallDirection => _fallDirection;
    public Vector3 FallPivot => _pivot;
    public float FallAngleRadians => _theta;
    public int BodyVoxelCount => _bodyCount;
    /// <summary>The voxel grid of the body that fell last (made at the start of the fall, for the presenter). Never changed after.</summary>
    public MobileVoxelPlatform? FallPlatform { get; private set; }

    // ------------------------------------------------------------------ chop

    /// <summary>
    /// One strike on a natural wood cell. <paramref name="localHit"/> is the hit point in the cell, [0, 1] metres;
    /// <paramref name="faceNormal"/> points out of the struck face. Chips drop in front of the face.
    /// </summary>
    public TreeChopOutcome Chop(VoxelWorld world, CopyOnWriteMicroBrickPool pool, int x, int y, int z, Vector3 localHit, Vector3 faceNormal, in StrikerGeometry striker)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(pool);
        Voxel voxel = world.GetVoxel(x, y, z);
        if (!TreeChopEngine.IsNaturalWood(in voxel)) return default;

        var wood = MaterialRegistry.GetProperties(voxel.Material);
        float cut = TreeChopEngine.MicroVoxelsCutPerStrike(in striker, in wood);
        if (cut <= 0f)
        {
            pool.TryGetBrick(x, y, z, out var intact);
            return new TreeChopOutcome(true, true, 0, voxel.IsMicroCarved ? intact.PopCount() : TreeChopEngine.SubVoxelsPerCell, 0f, 0, default);
        }

        var key = (x, y, z);
        _chopCarry.TryGetValue(key, out float carry);
        float total = cut + carry;
        int count = (int)total;
        _chopCarry[key] = total - count;

        MicroVoxelBrick8x8x8 brick = voxel.IsMicroCarved && pool.TryGetBrick(x, y, z, out var existing) ? existing : MicroVoxelBrick8x8x8.Full;
        int removed = TreeChopEngine.CarveNotch(ref brick, localHit, faceNormal, count, in wood);
        int left = brick.PopCount();
        if (removed > 0)
        {
            if (left == 0)
            {
                pool.RemoveBrick(x, y, z);
                world.SetVoxel(x, y, z, Voxel.Air);
                _chopCarry.Remove(key);
            }
            else
            {
                pool.UpdateBrick(x, y, z, in brick, voxel.Material);
                if (!voxel.IsMicroCarved) world.SetVoxel(x, y, z, voxel.WithMicroCarved());
            }
        }

        // Chips fall in front of the struck face (in the struck cell when the face is the top or bottom).
        var (axis, sign) = TreeChopEngine.FaceOf(faceNormal);
        int cx = x + (axis == 0 ? sign : 0), cy = y + (axis == 1 ? sign : 0), cz = z + (axis == 2 ? sign : 0);
        int notPlaced = removed > 0 ? MicroVoxelPile.Deposit(world, pool, cx, cy, cz, voxel.Material, removed, _settings.PileSearchCells) : 0;
        if (notPlaced > 0) notPlaced = MicroVoxelPile.Deposit(world, pool, x, y + 1, z, voxel.Material, notPlaced, _settings.PileSearchCells);

        // With no other lean the tree falls toward the notch (out of the struck face).
        TreeSectionVerdict verdict = removed > 0
            ? EvaluateSection(world, pool, x, y, z, voxel.Material, new Vector3(faceNormal.X, 0f, faceNormal.Z), Vector2.Zero, 0f, 0f)
            : default;
        return new TreeChopOutcome(true, false, removed, left, removed * TreeChopEngine.MicroVoxelMassKg(voxel.Material), notPlaced, verdict);
    }

    // ------------------------------------------------------------------ push

    /// <summary>
    /// A body of mass <paramref name="massKg"/> that moves at <paramref name="velocity"/> touches the tree cell at
    /// (x, y, z) (wood or canopy). Its kinetic energy is put into the trunk as the static tip load F that stores the same
    /// elastic energy in the base section (F² h³ / (6 E I) = m v² / 2); the same structural rule decides. No special case
    /// for a kind of body.
    /// </summary>
    public TreeSectionVerdict Push(VoxelWorld world, CopyOnWriteMicroBrickPool pool, int x, int y, int z, Vector3 velocity, float massKg)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(pool);
        if (IsFalling) return new TreeSectionVerdict(TreeSectionState.Busy, y, 0, 0, 0, 0, 0, 0, 0, Vector3.Zero);
        if (!TryFindTrunkBase(world, x, y, z, out int bx, out int by, out int bz)) return default;

        var push = new Vector2(velocity.X, velocity.Z);
        float speed = push.Length();
        if (speed <= 0f || massKg <= 0f) return default;
        push /= speed;
        float kinetic = 0.5f * massKg * speed * speed;
        float height = MathF.Max(0.5f, (y + 0.5f) - (by + 1f / TreeChopEngine.SubDim));
        return EvaluateSection(world, pool, bx, by, bz, world.GetVoxel(bx, by, bz).Material, new Vector3(push.X, 0f, push.Y), push, kinetic, height, initialOmega: speed / height);
    }

    /// <summary>
    /// A moving voxel body (for example a crab deck) at <paramref name="velocity"/>: the first hull contact point that
    /// enters a tree cell in the next tick pushes that tree with the body mass. Returns <see cref="TreeSectionState.NotEvaluated"/>
    /// when no tree is in the way.
    /// </summary>
    public TreeSectionVerdict PushByPlatform(VoxelWorld world, CopyOnWriteMicroBrickPool pool, MobileVoxelPlatform platform, Vector3 velocity)
    {
        ArgumentNullException.ThrowIfNull(platform);
        Vector3 step = velocity * TickSeconds;
        ReadOnlySpan<Vector3> points = platform.ContactPointsLocal;
        for (int i = 0; i < points.Length; i++)
        {
            Vector3 now = platform.LocalToWorld(points[i]);
            Vector3 next = now + step;
            int x = (int)MathF.Floor(next.X), y = (int)MathF.Floor(next.Y), z = (int)MathF.Floor(next.Z);
            Voxel cell = world.GetVoxel(x, y, z);
            if (!TreeChopEngine.IsNaturalTree(in cell)) continue;
            return Push(world, pool, x, y, z, velocity, platform.MassKg);
        }
        return default;
    }

    /// <summary>From a wood or canopy cell, the lowest cell of the trunk: wood that stands on a solid that is not tree wood.</summary>
    private bool TryFindTrunkBase(VoxelWorld world, int x, int y, int z, out int bx, out int by, out int bz)
    {
        bx = x; by = y; bz = z;
        Voxel v = world.GetVoxel(x, y, z);
        if (TreeChopEngine.IsNaturalCanopy(in v))
        {
            // The nearest wood through the canopy (breadth first, within the canopy reach).
            _visited.Clear();
            int head = 0, tail = 0;
            _queue[tail++] = (x, y, z, 0);
            _visited.Add((x, y, z));
            bool found = false;
            while (head < tail && !found)
            {
                var c = _queue[head++];
                for (int n = 0; n < 6 && !found; n++)
                {
                    var (nx, ny, nz) = Neighbour(c.X, c.Y, c.Z, n);
                    if (!_visited.Add((nx, ny, nz))) continue;
                    Voxel nv = world.GetVoxel(nx, ny, nz);
                    if (TreeChopEngine.IsNaturalWood(in nv)) { bx = nx; by = ny; bz = nz; found = true; }
                    else if (TreeChopEngine.IsNaturalCanopy(in nv) && c.Depth < _settings.CanopyReachCells && tail < _queue.Length) _queue[tail++] = (nx, ny, nz, c.Depth + 1);
                }
            }
            if (!found) return false;
        }
        else if (!TreeChopEngine.IsNaturalWood(in v))
        {
            return false;
        }

        for (int i = 0; i < _settings.MaxBodyVoxels; i++)
        {
            Voxel below = world.GetVoxel(bx, by - 1, bz);
            if (TreeChopEngine.IsNaturalWood(in below)) { by--; continue; }
            return below.IsSolid;
        }
        return false;
    }

    // ------------------------------------------------------------------ the structural rule

    private TreeSectionVerdict EvaluateSection(VoxelWorld world, CopyOnWriteMicroBrickPool pool, int x, int y, int z, MaterialId woodMaterial,
        Vector3 preferredDirection, Vector2 pushDirection, float pushKineticJ, float pushHeightM, float initialOmega = 0f)
    {
        _bodyCount = 0;
        _bodyMassKg = 0f;
        if (IsFalling) return new TreeSectionVerdict(TreeSectionState.Busy, y, 0, 0, 0, 0, 0, 0, 0, Vector3.Zero);
        _sectionMaterial = woodMaterial;
        var wood = MaterialRegistry.GetProperties(woodMaterial);
        float tensile = wood.TensileFracture * 1000f, compressive = wood.CompressiveFracture * 1000f;
        if (!world.GetVoxel(x, y - 1, z).IsSolid) return default; // a branch: only standing trunks are evaluated

        if (!CollectSection(world, pool, x, y, z)) return Verdict(TreeSectionState.TooLarge, 0, 0, 0, tensile, compressive, Vector3.Zero);

        // Section area and centroid at the weakest layer of each cell.
        int elements = 0;
        double sx = 0, sz = 0;
        for (int i = 0; i < _sectionCount; i++) SumElements(i, ref elements, ref sx, ref sz);
        float cell = 1f / TreeChopEngine.SubDim;
        float area = elements * cell * cell;
        Vector2 centroid = elements > 0 ? new Vector2((float)(sx / elements), (float)(sz / elements)) : Vector2.Zero;

        // Push only (no body flood yet): a section that holds the push moment alone also holds with the weight on it
        // (the weight relieves the tension side; its compression W/A is small against the compressive fracture stress).
        float pushMoment = 0f;
        if (pushKineticJ > 0f && area > 0f)
        {
            SectionInertia(pushDirection, centroid, out float iu, out float ct, out float cc);
            float e = MathF.Max(1f, wood.TensileYoungsModulusPa);
            float force = MathF.Sqrt(6f * e * iu * pushKineticJ / (pushHeightM * pushHeightM * pushHeightM));
            pushMoment = force * pushHeightM;
            float st = pushMoment * ct / iu, sc = pushMoment * cc / iu;
            if (st < tensile && sc < compressive)
                return Verdict(TreeSectionState.Holds, area, st, sc, tensile, compressive, new Vector3(pushDirection.X, 0f, pushDirection.Y));
        }

        var body = CollectBody(world, pool);
        if (body != TreeSectionState.NotEvaluated) return Verdict(body, area, 0, 0, tensile, compressive, Vector3.Zero);
        if (_bodyMassKg <= 0f) return Verdict(TreeSectionState.Holds, area, 0, 0, tensile, compressive, Vector3.Zero); // nothing above it

        float g = _settings.GravityMs2;
        float weight = _bodyMassKg * g;
        var lean = (new Vector2(_bodyCom.X, _bodyCom.Z) - centroid) * weight + (pushDirection * pushMoment);
        float bending = lean.Length();
        Vector2 u2 = bending > 1e-3f ? lean / bending : Normalize2(new Vector2(preferredDirection.X, preferredDirection.Z));
        var u = new Vector3(u2.X, 0f, u2.Y);

        TreeSectionState state;
        float tension = 0f, compression = 0f;
        Vector2 pivot;
        if (area > 0f)
        {
            SectionInertia(u2, centroid, out float iu, out float ct, out float cc);
            compression = (weight / area) + (bending * cc / iu);
            tension = (bending * ct / iu) - (weight / area);
            state = tension >= tensile || compression >= compressive ? TreeSectionState.Fails : TreeSectionState.Holds;
            pivot = centroid + (u2 * cc); // the compression edge is the hinge
        }
        else
        {
            // Cut through: the body rests on the stump where wood is both under and over the empty layer. It stands while
            // its centre of mass is above that contact; else it turns about the contact edge nearest to the centre of mass.
            // With no contact at all it has no support at the cut, and it turns about the cell edge in the lean direction.
            var com = new Vector2(_bodyCom.X, _bodyCom.Z);
            if (ContactBox(world, pool, out Vector2 min, out Vector2 max))
            {
                var inside = Vector2.Clamp(com, min, max);
                var outside = com - inside;
                if (outside.LengthSquared() < 1e-8f && pushMoment <= 0f)
                {
                    return Verdict(TreeSectionState.SeveredBalanced, 0f, 0f, 0f, tensile, compressive, u);
                }
                if (outside.LengthSquared() >= 1e-8f) u2 = Vector2.Normalize(outside);
                pivot = Vector2.Clamp(inside + (u2 * 2f), min, max);
            }
            else
            {
                var cellMin = new Vector2(_sectionCells[0].X, _sectionCells[0].Z);
                pivot = Vector2.Clamp(com + (u2 * 2f), cellMin, cellMin + Vector2.One);
            }
            u = new Vector3(u2.X, 0f, u2.Y);
            state = TreeSectionState.Fails;
        }

        var verdict = Verdict(state, area, tension, compression, tensile, compressive, u);
        if (state == TreeSectionState.Fails) StartFall(world, pool, new Vector3(pivot.X, _sectionY + LayerTop(), pivot.Y), u, initialOmega);
        return verdict;
    }

    private TreeSectionVerdict Verdict(TreeSectionState state, float area, float tension, float compression, float tensile, float compressive, Vector3 dir) =>
        new(state, _sectionY, area, tension, compression, tensile, compressive, _bodyMassKg, _bodyCount, dir);

    private static Vector2 Normalize2(Vector2 v) => v.LengthSquared() > 1e-12f ? Vector2.Normalize(v) : Vector2.UnitX;

    /// <summary>Height of the cut above the section cell floor: the top of the weakest layer of the first section cell.</summary>
    private float LayerTop() => (_sectionLayer[0] + 1f) / TreeChopEngine.SubDim;

    /// <summary>Adds the area elements (micro-voxel columns) of the weakest layer of section cell i to the sums.</summary>
    private void SumElements(int i, ref int elements, ref double sx, ref double sz)
    {
        float cell = 1f / TreeChopEngine.SubDim;
        var (cx, cz) = _sectionCells[i];
        int layer = _sectionLayer[i];
        for (int k = 0; k < TreeChopEngine.SubDim; k++)
            for (int j = 0; j < TreeChopEngine.SubDim; j++)
            {
                if (!_sectionBricks[i].GetSubVoxel(j, layer, k)) continue;
                elements++;
                sx += cx + ((j + 0.5f) * cell);
                sz += cz + ((k + 0.5f) * cell);
            }
    }

    /// <summary>Second moment of the section about the axis through the centroid across direction u, and the extreme fibre distances.</summary>
    private void SectionInertia(Vector2 u, Vector2 centroid, out float iu, out float tensionSide, out float compressionSide)
    {
        float cell = 1f / TreeChopEngine.SubDim, a = cell * cell;
        double sum = 0;
        float smin = 0f, smax = 0f;
        for (int i = 0; i < _sectionCount; i++)
        {
            var (cx, cz) = _sectionCells[i];
            int layer = _sectionLayer[i];
            for (int k = 0; k < TreeChopEngine.SubDim; k++)
                for (int j = 0; j < TreeChopEngine.SubDim; j++)
                {
                    if (!_sectionBricks[i].GetSubVoxel(j, layer, k)) continue;
                    var p = new Vector2(cx + ((j + 0.5f) * cell), cz + ((k + 0.5f) * cell)) - centroid;
                    float s = Vector2.Dot(p, u);
                    sum += a * ((s * s) + (cell * cell / 12f)); // each element is a square, not a point
                    smin = MathF.Min(smin, s - (0.5f * cell));
                    smax = MathF.Max(smax, s + (0.5f * cell));
                }
        }
        iu = MathF.Max(1e-9f, (float)sum);
        tensionSide = -smin;
        compressionSide = smax;
    }

    /// <summary>
    /// The load-bearing cells at level y: natural wood cells, 4-linked to the struck cell in the same layer, with a solid
    /// under them (a branch with air under it is not a section cell). False when the count is above the capacity.
    /// </summary>
    private bool CollectSection(VoxelWorld world, CopyOnWriteMicroBrickPool pool, int x, int y, int z)
    {
        _sectionCount = 0;
        _sectionY = y;
        _sectionSet.Clear();
        int head = 0;
        _sectionCells[_sectionCount++] = (x, z);
        _sectionSet.Add((x, z));
        while (head < _sectionCount)
        {
            var (cx, cz) = _sectionCells[head++];
            for (int n = 0; n < 4; n++)
            {
                int nx = cx + (n == 0 ? 1 : n == 1 ? -1 : 0), nz = cz + (n == 2 ? 1 : n == 3 ? -1 : 0);
                if (_sectionSet.Contains((nx, nz))) continue;
                Voxel v = world.GetVoxel(nx, y, nz);
                if (!TreeChopEngine.IsNaturalWood(in v) || !world.GetVoxel(nx, y - 1, nz).IsSolid) continue;
                if (_sectionCount >= _sectionCells.Length) return false;
                _sectionSet.Add((nx, nz));
                _sectionCells[_sectionCount++] = (nx, nz);
            }
        }

        for (int i = 0; i < _sectionCount; i++)
        {
            var (cx, cz) = _sectionCells[i];
            Voxel v = world.GetVoxel(cx, y, cz);
            bool carved = v.IsMicroCarved && pool.TryGetBrick(cx, y, cz, out _sectionBricks[i]);
            if (!carved) _sectionBricks[i] = v.IsAir ? MicroVoxelBrick8x8x8.Empty : MicroVoxelBrick8x8x8.Full; // air: the strike emptied the cell
            carved |= v.IsAir;
            _sectionCarved[i] = carved;
            _sectionLayer[i] = carved ? TreeChopEngine.WeakestLayer(in _sectionBricks[i], out _) : 0;
        }
        return true;
    }

    /// <summary>
    /// The part above the section: wood by 6-neighbour links (not through a section cell) and the canopy within the
    /// canopy reach of that wood, plus the micro-voxels of each section cell above its weakest layer. Returns
    /// <see cref="TreeSectionState.Supported"/> when that wood touches a solid that is not tree (another load path).
    /// </summary>
    private TreeSectionState CollectBody(VoxelWorld world, CopyOnWriteMicroBrickPool pool)
    {
        _bodyCount = 0;
        _bodyMassKg = 0f;
        _bodyCom = Vector3.Zero;
        _visited.Clear();
        int head = 0, tail = 0;
        int y = _sectionY;
        for (int i = 0; i < _sectionCount; i++)
        {
            var (cx, cz) = _sectionCells[i];
            _visited.Add((cx, y, cz));
            if (TreeChopEngine.IsNaturalWood(world.GetVoxel(cx, y + 1, cz)) && _visited.Add((cx, y + 1, cz)))
                _queue[tail++] = (cx, y + 1, cz, 0);
        }

        // Wood first.
        while (head < tail)
        {
            var c = _queue[head++];
            for (int n = 0; n < 6; n++)
            {
                var (nx, ny, nz) = Neighbour(c.X, c.Y, c.Z, n);
                if (_visited.Contains((nx, ny, nz))) continue;
                Voxel v = world.GetVoxel(nx, ny, nz);
                if (TreeChopEngine.IsNaturalWood(in v))
                {
                    if (tail >= _queue.Length) return TreeSectionState.TooLarge;
                    _visited.Add((nx, ny, nz));
                    _queue[tail++] = (nx, ny, nz, 0);
                }
                else if (v.IsSolid && !TreeChopEngine.IsNaturalCanopy(in v))
                {
                    return TreeSectionState.Supported;
                }
            }
        }

        // Canopy near the wood.
        head = 0;
        while (head < tail)
        {
            var c = _queue[head++];
            if (c.Depth >= _settings.CanopyReachCells) continue;
            for (int n = 0; n < 6; n++)
            {
                var (nx, ny, nz) = Neighbour(c.X, c.Y, c.Z, n);
                if (_visited.Contains((nx, ny, nz))) continue;
                Voxel v = world.GetVoxel(nx, ny, nz);
                if (!TreeChopEngine.IsNaturalCanopy(in v)) continue;
                if (tail >= _queue.Length) return TreeSectionState.TooLarge;
                _visited.Add((nx, ny, nz));
                _queue[tail++] = (nx, ny, nz, c.Depth + 1);
            }
        }

        if (tail + _sectionCount > _bodyCell.Length) return TreeSectionState.TooLarge;
        double mx = 0, my = 0, mz = 0;
        for (int i = 0; i < tail; i++)
        {
            var c = _queue[i];
            Voxel v = world.GetVoxel(c.X, c.Y, c.Z);
            int micro = TreeChopEngine.SubVoxelsPerCell;
            if (v.IsMicroCarved && pool.TryGetBrick(c.X, c.Y, c.Z, out var b)) micro = b.PopCount();
            AddBody(c.X, c.Y, c.Z, v.Material, micro, new Vector3(c.X + 0.5f, c.Y + 0.5f, c.Z + 0.5f), ref mx, ref my, ref mz);
        }
        // The micro-voxels of each section cell above its weakest layer go with the body.
        for (int i = 0; i < _sectionCount; i++)
        {
            int above = 0;
            for (int layer = _sectionLayer[i] + 1; layer < TreeChopEngine.SubDim; layer++) above += TreeChopEngine.LayerCount(in _sectionBricks[i], layer);
            if (above == 0) continue;
            var (cx, cz) = _sectionCells[i];
            float midY = y + ((_sectionLayer[i] + 1f + TreeChopEngine.SubDim) * 0.5f / TreeChopEngine.SubDim);
            AddBody(cx, y, cz, _sectionMaterial, above, new Vector3(cx + 0.5f, midY, cz + 0.5f), ref mx, ref my, ref mz);
        }
        if (_bodyMassKg <= 0f) return TreeSectionState.NotEvaluated;
        _bodyCom = new Vector3((float)(mx / _bodyMassKg), (float)(my / _bodyMassKg), (float)(mz / _bodyMassKg));
        return TreeSectionState.NotEvaluated;
    }

    private void AddBody(int x, int y, int z, MaterialId material, int micro, Vector3 centre, ref double mx, ref double my, ref double mz)
    {
        float m = micro * TreeChopEngine.MicroVoxelMassKg(material);
        _bodyCell[_bodyCount] = (x, y, z);
        _bodyMaterial[_bodyCount] = material;
        _bodyMicro[_bodyCount] = (short)micro;
        _bodyMass[_bodyCount] = m;
        _bodyCount++;
        _bodyMassKg += m;
        mx += m * centre.X;
        my += m * centre.Y;
        mz += m * centre.Z;
    }

    /// <summary>Box (x, z) of the micro-columns where wood is both under and over the empty layer of the cut-through cells.</summary>
    private bool ContactBox(VoxelWorld world, CopyOnWriteMicroBrickPool pool, out Vector2 min, out Vector2 max)
    {
        min = new Vector2(float.MaxValue);
        max = new Vector2(float.MinValue);
        float cell = 1f / TreeChopEngine.SubDim;
        bool any = false;
        for (int i = 0; i < _sectionCount; i++)
        {
            var (cx, cz) = _sectionCells[i];
            int g = _sectionLayer[i];
            for (int k = 0; k < TreeChopEngine.SubDim; k++)
                for (int j = 0; j < TreeChopEngine.SubDim; j++)
                {
                    bool under = g > 0 ? _sectionBricks[i].GetSubVoxel(j, g - 1, k) : world.GetVoxel(cx, _sectionY - 1, cz).IsSolid;
                    bool over = g < TreeChopEngine.SubDim - 1 ? _sectionBricks[i].GetSubVoxel(j, g + 1, k) : world.GetVoxel(cx, _sectionY + 1, cz).IsSolid;
                    if (!under || !over) continue;
                    any = true;
                    var lo = new Vector2(cx + (j * cell), cz + (k * cell));
                    min = Vector2.Min(min, lo);
                    max = Vector2.Max(max, lo + new Vector2(cell));
                }
        }
        return any;
    }

    private static (int X, int Y, int Z) Neighbour(int x, int y, int z, int n) => n switch
    {
        0 => (x + 1, y, z),
        1 => (x - 1, y, z),
        2 => (x, y + 1, z),
        3 => (x, y - 1, z),
        4 => (x, y, z + 1),
        _ => (x, y, z - 1),
    };

    // ------------------------------------------------------------------ fall

    private void StartFall(VoxelWorld world, CopyOnWriteMicroBrickPool pool, Vector3 pivot, Vector3 direction, float initialOmega)
    {
        int y = _sectionY;
        // The stump keeps the section layers up to the weakest one; the rest of the section and the body leave the grid.
        for (int i = 0; i < _sectionCount; i++)
        {
            var (cx, cz) = _sectionCells[i];
            var stump = _sectionBricks[i];
            for (int layer = _sectionLayer[i] + 1; layer < TreeChopEngine.SubDim; layer++)
                for (int k = 0; k < TreeChopEngine.SubDim; k++)
                    for (int j = 0; j < TreeChopEngine.SubDim; j++)
                        stump.SetSubVoxel(j, layer, k, false);
            Voxel v = world.GetVoxel(cx, y, cz);
            if (stump.IsEmpty)
            {
                pool.RemoveBrick(cx, y, cz);
                world.SetVoxel(cx, y, cz, Voxel.Air);
            }
            else
            {
                pool.UpdateBrick(cx, y, cz, in stump, v.Material);
                if (!v.IsMicroCarved) world.SetVoxel(cx, y, cz, v.WithMicroCarved());
            }
            _chopCarry.Remove((cx, y, cz));
        }

        int minX = int.MaxValue, minY = int.MaxValue, minZ = int.MaxValue, maxX = int.MinValue, maxY = int.MinValue, maxZ = int.MinValue;
        for (int i = 0; i < _bodyCount; i++)
        {
            var (bx, by, bz) = _bodyCell[i];
            minX = Math.Min(minX, bx); minY = Math.Min(minY, by); minZ = Math.Min(minZ, bz);
            maxX = Math.Max(maxX, bx); maxY = Math.Max(maxY, by); maxZ = Math.Max(maxZ, bz);
            if (by == y) continue; // the top of a section cell: the stump cell stays in the grid
            pool.RemoveBrick(bx, by, bz);
            world.SetVoxel(bx, by, bz, Voxel.Air);
            _chopCarry.Remove((bx, by, bz));
        }
        _bodyMin = (minX, minY, minZ);

        // The presenter grid: the full voxels of the body (a part voxel is drawn when it is at least half full).
        var platform = new MobileVoxelPlatform(maxX - minX + 1, maxY - minY + 1, maxZ - minZ + 1, MobilePlatformSettings.Default);
        for (int i = 0; i < _bodyCount; i++)
        {
            if (_bodyMicro[i] * 2 < TreeChopEngine.SubVoxelsPerCell) continue;
            var (bx, by, bz) = _bodyCell[i];
            platform.SetVoxel(bx - minX, by - minY, bz - minZ, Voxel.CreateSolid(_bodyMaterial[i]));
        }
        platform.Position = new Vector3(minX, minY, minZ);
        FallPlatform = platform;

        _pivot = pivot;
        _fallDirection = direction;
        _axis = Vector3.Normalize(Vector3.Cross(Vector3.UnitY, direction));
        _comOffset = _bodyCom - pivot;
        double inertia = 0;
        for (int i = 0; i < _bodyCount; i++)
        {
            var (bx, by, bz) = _bodyCell[i];
            Vector3 r = new Vector3(bx + 0.5f, by + 0.5f, bz + 0.5f) - pivot;
            float along = Vector3.Dot(r, _axis);
            inertia += _bodyMass[i] * ((r.LengthSquared() - (along * along)) + (1f / 6f)); // + a unit cube about its own centre
        }
        _inertia = (float)Math.Max(1e-3, inertia);
        _theta = 0f;
        _omega = initialOmega;
        _fallTicks = 0;
        _bodyHitDone = false;
        _stumpX = (int)MathF.Floor(pivot.X);
        _stumpY = y + 1;
        _stumpZ = (int)MathF.Floor(pivot.Z);
        FallStartMassKg = _bodyMassKg;
        FallLandedMassKg = 0f;
        FallUnplacedMassKg = 0f;
        FallSerial++;
        IsFalling = true;
    }

    /// <summary>The pose of the presenter grid now.</summary>
    public TreeFallPose Pose()
    {
        if (FallPlatform == null) return default;
        Quaternion q = Quaternion.CreateFromAxisAngle(_axis, _theta);
        Vector3 min = new(_bodyMin.X, _bodyMin.Y, _bodyMin.Z);
        return new TreeFallPose(FallSerial, IsFalling, _pivot + Vector3.Transform(min - _pivot, q), q);
    }

    /// <summary>
    /// One 60 Hz tick of the fall: gravity torque about the hinge, then a contact test of every body voxel at the new
    /// angle. A body box (for example the Hero) that a voxel sweeps through gets one hit per fall. On contact, when the
    /// body stops turning, or at the time limit, the body lands as voxels. Zero heap allocation until it lands.
    /// </summary>
    public TreeFallTick Step(VoxelWorld world, CopyOnWriteMicroBrickPool pool, Vector3 bodyBoxMin, Vector3 bodyBoxMax)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(pool);
        var tick = new TreeFallTick();
        if (!IsFalling) return tick;
        tick.Active = true;
        _fallTicks++;

        Quaternion q = Quaternion.CreateFromAxisAngle(_axis, _theta);
        Vector3 r = Vector3.Transform(_comOffset, q);
        float g = _settings.GravityMs2;
        // tau = axis . (r x F) with F = (0, -m g, 0)
        float torque = _bodyMassKg * g * ((_axis.X * r.Z) - (_axis.Z * r.X));
        _omega += torque / _inertia * TickSeconds;
        float next = _theta + (_omega * TickSeconds);

        Quaternion qn = Quaternion.CreateFromAxisAngle(_axis, next);
        bool contact = false;
        for (int i = 0; i < _bodyCount && !contact; i++)
        {
            var (bx, by, bz) = _bodyCell[i];
            Vector3 c = _pivot + Vector3.Transform(new Vector3(bx + 0.5f, by + 0.5f, bz + 0.5f) - _pivot, qn);
            // The top of a cut cell starts inside the stump cell: it does not test contact (the rest of the body does).
            // Foliage does not stop a falling trunk; any other solid does. An unloaded chunk is unknown ground: it stops the body too.
            if (by != _stumpY - 1)
            {
                int cx = (int)MathF.Floor(c.X), cy = (int)MathF.Floor(c.Y), cz = (int)MathF.Floor(c.Z);
                Voxel hit = world.GetVoxel(cx, cy, cz);
                if ((hit.IsSolid && !TreeChopEngine.IsNaturalCanopy(in hit)) || !world.TryGetChunk(VoxelWorld.WorldToChunk(cx, cy, cz, out _, out _, out _), out _)) contact = true;
            }
            // Foliage brushes a body; a wood voxel hits it (one hit per fall).
            if (!_bodyHitDone && MaterialRegistry.IsWood(_bodyMaterial[i]) && c.X + 0.5f > bodyBoxMin.X && c.X - 0.5f < bodyBoxMax.X && c.Y + 0.5f > bodyBoxMin.Y && c.Y - 0.5f < bodyBoxMax.Y && c.Z + 0.5f > bodyBoxMin.Z && c.Z - 0.5f < bodyBoxMax.Z)
            {
                _bodyHitDone = true;
                Vector3 rr = c - _pivot;
                float along = Vector3.Dot(rr, _axis);
                float radius = MathF.Sqrt(MathF.Max(0f, rr.LengthSquared() - (along * along)));
                tick.BodyHit = true;
                // The voxel edge meets the body along one micro-voxel face (the finest unit of the voxel), blunt.
                float edgeAreaMm2 = MicroVoxelBrick8x8x8.SubVoxelSizeMeters * MicroVoxelBrick8x8x8.SubVoxelSizeMeters * 1e6f;
                tick.BodyHitStriker = StrikerGeometry.CreateFallingBoulder(_bodyMass[i], MathF.Max(0.01f, MathF.Abs(_omega) * radius), edgeAreaMm2, stoneMaterial: _bodyMaterial[i]);
            }
        }

        bool stopped = _omega <= 0f && _fallTicks > 1;
        if (contact || stopped || _fallTicks >= _settings.MaxFallTicks)
        {
            Land(world, pool, ref tick);
            return tick;
        }
        _theta = next;
        return tick;
    }

    private void Land(VoxelWorld world, CopyOnWriteMicroBrickPool pool, ref TreeFallTick tick)
    {
        Quaternion q = Quaternion.CreateFromAxisAngle(_axis, _theta);
        float kinetic = 0.5f * _inertia * _omega * _omega;
        float fluidMass = 0f;
        Vector3 splash = Vector3.Zero;
        int maxCells = _settings.PileSearchCells + _bodyCount; // each earlier voxel of this body can add one cell to climb
        float landed = 0f, unplaced = 0f;
        for (int i = 0; i < _bodyCount; i++)
        {
            var (bx, by, bz) = _bodyCell[i];
            MaterialId material = _bodyMaterial[i];
            Vector3 c = _pivot + Vector3.Transform(new Vector3(bx + 0.5f, by + 0.5f, bz + 0.5f) - _pivot, q);
            int x = (int)MathF.Floor(c.X), y = (int)MathF.Floor(c.Y), z = (int)MathF.Floor(c.Z);
            int micro = _bodyMicro[i];
            float microMass = TreeChopEngine.MicroVoxelMassKg(material);

            bool resident = world.TryGetChunk(VoxelWorld.WorldToChunk(x, y, z, out _, out _, out _), out _);
            Voxel at = resident ? world.GetVoxel(x, y, z) : Voxel.Air;
            if (resident && micro == TreeChopEngine.SubVoxelsPerCell && at.IsFluid)
            {
                if (DisplaceFluid(world, x, y, z, ref tick))
                {
                    tick.FluidCellsEntered++;
                    fluidMass += _bodyMass[i];
                    splash += c * _bodyMass[i];
                    at = Voxel.Air;
                }
            }
            if (resident && micro == TreeChopEngine.SubVoxelsPerCell && at.IsAir && !pool.TryGetBrick(x, y, z, out _))
            {
                // Landed wood is a cut log (a whole block to mine); landed canopy stays plain foliage.
                world.SetVoxel(x, y, z, MaterialRegistry.IsWood(material) ? Voxel.CreateArchitectural(material) : Voxel.CreateSolid(material));
                tick.LandedVoxels++;
                landed += _bodyMass[i];
                continue;
            }

            // A cell in an unloaded chunk: the voxel stops at the last loaded cell on its line back to the hinge.
            if (!resident) NearestLoadedTowardPivot(world, ref x, ref y, ref z);
            // A part voxel, an occupied cell, or a cell at the edge of the loaded world: the voxel breaks into micro-voxels.
            int left = MicroVoxelPile.Deposit(world, pool, x, y, z, material, micro, maxCells);
            if (left > 0) left = MicroVoxelPile.Deposit(world, pool, _stumpX, _stumpY, _stumpZ, material, left, maxCells);
            tick.PiledMicroVoxels += micro - left;
            landed += (micro - left) * microMass;
            unplaced += left * microMass;
        }

        FallLandedMassKg = landed;
        FallUnplacedMassKg = unplaced;
        tick.Landed = true;
        tick.FallSeconds = _fallTicks * TickSeconds;
        tick.ImpactSpeedMs = MathF.Abs(_omega) * MathF.Sqrt(MathF.Max(0f, _comOffset.LengthSquared()));
        if (fluidMass > 0f)
        {
            tick.SplashPoint = splash / fluidMass;
            tick.SplashEnergyJoules = kinetic * (fluidMass / MathF.Max(1e-3f, _bodyMassKg));
        }
        IsFalling = false;
    }

    /// <summary>Walks from (x, y, z) toward the hinge in 1 m steps to the first cell in a loaded chunk (the hinge cell at most).</summary>
    private void NearestLoadedTowardPivot(VoxelWorld world, ref int x, ref int y, ref int z)
    {
        var from = new Vector3(x + 0.5f, y + 0.5f, z + 0.5f);
        Vector3 to = _pivot + new Vector3(0f, 0.5f, 0f);
        int steps = (int)MathF.Ceiling(Vector3.Distance(from, to));
        for (int s = 1; s <= steps; s++)
        {
            Vector3 p = Vector3.Lerp(from, to, (float)s / steps);
            int px = (int)MathF.Floor(p.X), py = (int)MathF.Floor(p.Y), pz = (int)MathF.Floor(p.Z);
            if (!world.TryGetChunk(VoxelWorld.WorldToChunk(px, py, pz, out _, out _, out _), out _)) continue;
            x = px; y = py; z = pz;
            return;
        }
        x = _stumpX; y = _stumpY; z = _stumpZ;
    }

    /// <summary>
    /// Moves the fluid of cell (x, y, z) to the nearest cells that have room (same fluid or air), breadth first through
    /// that fluid, so the volume is conserved. False (and nothing moved) when the search bound finds too little room.
    /// </summary>
    private bool DisplaceFluid(VoxelWorld world, int x, int y, int z, ref TreeFallTick tick)
    {
        Voxel source = world.GetVoxel(x, y, z);
        int volume = source.FluidVolume;
        _visited.Clear();
        int head = 0, tail = 0;
        _queue[tail++] = (x, y, z, 0);
        _visited.Add((x, y, z));
        int room = 0;
        int limit = Math.Min(_settings.FluidDisplaceSearchCells, _queue.Length);
        // Pass 1: find enough room.
        while (head < tail && room < volume)
        {
            var c = _queue[head++];
            if (c.Depth == 1) continue; // an air cell takes fluid, but the search goes on through the fluid only
            for (int n = 0; n < 6 && room < volume; n++)
            {
                if (n == 3) continue; // never push the fluid down into the bed
                var (nx, ny, nz) = Neighbour(c.X, c.Y, c.Z, n);
                if (!_visited.Add((nx, ny, nz)) || tail >= limit) continue;
                Voxel v = world.GetVoxel(nx, ny, nz);
                if (v.IsAir) { room += 255; _queue[tail++] = (nx, ny, nz, 1); }
                else if (v.IsFluid && v.Material == source.Material) { room += 255 - v.FluidVolume; _queue[tail++] = (nx, ny, nz, 0); }
            }
        }
        if (room < volume)
        {
            tick.FluidVolumeNotMovedM3 += volume / 255f;
            return false;
        }

        // Pass 2: fill the found cells in search order.
        int left = volume;
        for (int i = 1; i < tail && left > 0; i++)
        {
            var c = _queue[i];
            Voxel v = world.GetVoxel(c.X, c.Y, c.Z);
            int have = v.IsFluid ? v.FluidVolume : 0;
            int add = Math.Min(255 - have, left);
            if (add <= 0) continue;
            world.SetVoxel(c.X, c.Y, c.Z, v.IsFluid ? v.WithFluidVolume((byte)(have + add)) : Voxel.CreateFluid(source.Material, source.TemperatureK, source.Bioluminescence, fluidVolume: (byte)add));
            left -= add;
        }
        world.SetVoxel(x, y, z, Voxel.Air);
        tick.FluidVolumeMovedM3 += volume / 255f;
        return true;
    }
}
