using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Voxels;

namespace Chimera.Core.Physics.Perspective;

/// <summary>
/// Active spatial perspective projection mode for Fez-style 2.5D depth-collapse
/// and Monument Valley impossible-geometry pivot bridging.
/// </summary>
public enum PerspectiveMode : byte
{
    Off = 0,
    Fez = 1,
    MonumentValley = 2
}

/// <summary>
/// Four orthographic cardinal camera directions for Fez depth-axis collapse.
/// </summary>
public enum CardinalViewAxis : byte
{
    North = 0, // Looking -Z: screen U = +X, depth scans +Z -> -Z
    East = 1,  // Looking +X: screen U = +Z, depth scans -X -> +X
    South = 2, // Looking +Z: screen U = -X, depth scans -Z -> +Z
    West = 3   // Looking -X: screen U = -Z, depth scans +X -> -X
}

/// <summary>
/// Axis around which an architectural Monument Valley pivot crank rotates.
/// </summary>
public enum PivotRotationAxis : byte
{
    Y = 0,
    X = 1,
    Z = 2
}

/// <summary>
/// Unmanaged result describing a 3D voxel ledge resolved by collapsing depth along
/// the active <see cref="CardinalViewAxis"/> at screen-projected <c>(ScreenU, ScreenY)</c>.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public struct ProjectedSurfaceHit
{
    public int WorldX;
    public int WorldY;
    public int WorldZ;
    public int ScreenU;
    public int ScreenY;
    public int DepthCoord;
    public MaterialId Material;
    public bool Found;
    public bool HasTwoBlockHeadroom;

    /// <summary>World-space standing center on top of the resolved voxel surface.</summary>
    public readonly Vector3 StandingWorldPosition =>
        new(WorldX + 0.5f, WorldY + 1.0f, WorldZ + 0.5f);
}

/// <summary>
/// Unmanaged rotatable architectural crank for Monument Valley impossible-geometry bridges.
/// Holds local arm endpoints rotated around <see cref="PivotOrigin"/> in discrete crank steps.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public struct PerspectivePivotCrank
{
    public int CrankId;
    public Vector3 PivotOrigin;
    public Vector3 LocalArmOffsetA;
    public Vector3 LocalArmOffsetB;
    public PivotRotationAxis Axis;
    public int StepIndex;
    public float StepAngleRadians;
    public float FineAngleOffsetRadians;
    public bool IsLocked;
    public bool IsActive;

    public static PerspectivePivotCrank Create(
        int crankId,
        Vector3 pivotOrigin,
        Vector3 localArmOffsetA,
        Vector3 localArmOffsetB,
        PivotRotationAxis axis = PivotRotationAxis.Y,
        int initialStep = 0,
        float stepAngleRadians = MathF.PI * 0.5f,
        bool isLocked = false)
    {
        return new PerspectivePivotCrank
        {
            CrankId = crankId,
            PivotOrigin = pivotOrigin,
            LocalArmOffsetA = localArmOffsetA,
            LocalArmOffsetB = localArmOffsetB,
            Axis = axis,
            StepIndex = initialStep,
            StepAngleRadians = stepAngleRadians,
            FineAngleOffsetRadians = 0.0f,
            IsLocked = isLocked,
            IsActive = true
        };
    }

    public readonly float TotalAngleRadians => (StepIndex * StepAngleRadians) + FineAngleOffsetRadians;

    public void RotateSteps(int deltaSteps)
    {
        if (IsLocked) return;
        StepIndex += deltaSteps;
    }

    public readonly Vector3 GetWorldEndpointA() => TransformLocalOffset(LocalArmOffsetA);

    public readonly Vector3 GetWorldEndpointB() => TransformLocalOffset(LocalArmOffsetB);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private readonly Vector3 TransformLocalOffset(in Vector3 localOffset)
    {
        Vector3 axisVec = Axis switch
        {
            PivotRotationAxis.X => Vector3.UnitX,
            PivotRotationAxis.Z => Vector3.UnitZ,
            _ => Vector3.UnitY
        };
        Quaternion q = Quaternion.CreateFromAxisAngle(axisVec, TotalAngleRadians);
        return PivotOrigin + Vector3.Transform(localOffset, q);
    }
}

/// <summary>
/// Unmanaged bridge connection formed when two architectural endpoints visually overlap
/// in screen space within pixel tolerance.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public struct MonumentValleyBridgeLink
{
    public int CrankIndexA;
    public int CrankIndexB;
    public Vector3 WorldPointA;
    public Vector3 WorldPointB;
    public float ScreenDistancePx;
    public bool IsBridged;
}

/// <summary>
/// Unmanaged read-only telemetry snapshot for <see cref="DynamicPerspectivePlaneEngine"/>.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public struct DynamicPerspectiveSnapshot
{
    public PerspectiveMode Mode;
    public CardinalViewAxis ActiveCardinalAxis;
    public int ActiveCrankCount;
    public int SelectedCrankIndex;
    public int BridgedPairCount;
    public ProjectedSurfaceHit LatestFezSurface;
    public MonumentValleyBridgeLink LatestMonumentValleyBridge;
    public ulong LastUpdatedTick;
}

/// <summary>
/// Pure C# simulation engine unifying Fez-style 2.5D cardinal depth-collapsed traversal
/// and Monument Valley screen-space visual-alignment pivot bridging.
/// Zero Godot references and 0-byte steady-state GC allocations.
/// </summary>
public sealed class DynamicPerspectivePlaneEngine
{
    public const int MaxPivotCranks = 32;
    public const int DefaultHalfDepthScan = 24;
    public const float DefaultViewportWidthPx = 1920.0f;
    public const float DefaultViewportHeightPx = 1080.0f;
    public const float DefaultScreenTolerancePx = 18.0f;

    private readonly PerspectivePivotCrank[] _cranks = new PerspectivePivotCrank[MaxPivotCranks];
    private int _crankCount;
    private int _selectedCrankIndex;
    private int _lastBridgedPairCount;
    private ProjectedSurfaceHit _latestFezSurface;
    private MonumentValleyBridgeLink _latestMvBridge;

    public PerspectiveMode Mode { get; private set; } = PerspectiveMode.Off;
    public CardinalViewAxis ActiveAxis { get; private set; } = CardinalViewAxis.North;
    public float ViewportWidthPx { get; set; } = DefaultViewportWidthPx;
    public float ViewportHeightPx { get; set; } = DefaultViewportHeightPx;
    public int ActiveCrankCount => _crankCount;
    public int SelectedCrankIndex => _selectedCrankIndex;

    public void Reset(
        PerspectiveMode mode = PerspectiveMode.Off,
        CardinalViewAxis axis = CardinalViewAxis.North)
    {
        Mode = mode;
        ActiveAxis = axis;
        _crankCount = 0;
        _selectedCrankIndex = 0;
        _lastBridgedPairCount = 0;
        _latestFezSurface = default;
        _latestMvBridge = default;
        Array.Clear(_cranks, 0, _cranks.Length);
    }

    public void SetMode(PerspectiveMode mode) => Mode = mode;

    public void SetCardinalAxis(CardinalViewAxis axis) => ActiveAxis = axis;

    /// <summary>Rotates the active Fez cardinal view 90° counter-clockwise (North -> West -> South -> East).</summary>
    public CardinalViewAxis RotateViewLeft()
    {
        ActiveAxis = ActiveAxis switch
        {
            CardinalViewAxis.North => CardinalViewAxis.West,
            CardinalViewAxis.West => CardinalViewAxis.South,
            CardinalViewAxis.South => CardinalViewAxis.East,
            _ => CardinalViewAxis.North
        };
        return ActiveAxis;
    }

    /// <summary>Rotates the active Fez cardinal view 90° clockwise (North -> East -> South -> West).</summary>
    public CardinalViewAxis RotateViewRight()
    {
        ActiveAxis = ActiveAxis switch
        {
            CardinalViewAxis.North => CardinalViewAxis.East,
            CardinalViewAxis.East => CardinalViewAxis.South,
            CardinalViewAxis.South => CardinalViewAxis.West,
            _ => CardinalViewAxis.North
        };
        return ActiveAxis;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector3 GetViewForward(CardinalViewAxis axis) => axis switch
    {
        CardinalViewAxis.North => -Vector3.UnitZ,
        CardinalViewAxis.East => Vector3.UnitX,
        CardinalViewAxis.South => Vector3.UnitZ,
        _ => -Vector3.UnitX
    };

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector3 GetViewRight(CardinalViewAxis axis) => axis switch
    {
        CardinalViewAxis.North => Vector3.UnitX,
        CardinalViewAxis.East => Vector3.UnitZ,
        CardinalViewAxis.South => -Vector3.UnitX,
        _ => -Vector3.UnitZ
    };

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float GetCameraYawRadians(CardinalViewAxis axis) => axis switch
    {
        CardinalViewAxis.North => 0.0f,
        CardinalViewAxis.East => -MathF.PI * 0.5f,
        CardinalViewAxis.South => MathF.PI,
        _ => MathF.PI * 0.5f
    };

    /// <summary>
    /// Projects integer 3D voxel coordinates into the active cardinal 2.5D plane <c>(u, y)</c>
    /// plus signed world depth coordinate along the collapsed axis.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void WorldToViewCoords(
        CardinalViewAxis axis,
        int worldX,
        int worldY,
        int worldZ,
        out int screenU,
        out int screenY,
        out int depthWorldCoord)
    {
        screenY = worldY;
        switch (axis)
        {
            case CardinalViewAxis.North:
                screenU = worldX;
                depthWorldCoord = worldZ;
                break;
            case CardinalViewAxis.East:
                screenU = worldZ;
                depthWorldCoord = worldX;
                break;
            case CardinalViewAxis.South:
                screenU = -worldX;
                depthWorldCoord = worldZ;
                break;
            default:
                screenU = -worldZ;
                depthWorldCoord = worldX;
                break;
        }
    }

    /// <summary>
    /// Inverse mapping from cardinal 2.5D plane coordinates <c>(screenU, screenY)</c> and a
    /// depth coordinate along the collapsed axis back into 3D world voxel coordinates.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void ViewCoordsToWorld(
        CardinalViewAxis axis,
        int screenU,
        int screenY,
        int depthWorldCoord,
        out int worldX,
        out int worldY,
        out int worldZ)
    {
        worldY = screenY;
        switch (axis)
        {
            case CardinalViewAxis.North:
                worldX = screenU;
                worldZ = depthWorldCoord;
                break;
            case CardinalViewAxis.East:
                worldX = depthWorldCoord;
                worldZ = screenU;
                break;
            case CardinalViewAxis.South:
                worldX = -screenU;
                worldZ = depthWorldCoord;
                break;
            default:
                worldX = depthWorldCoord;
                worldZ = -screenU;
                break;
        }
    }

    /// <summary>
    /// Fez Mode: Collapses depth along <see cref="ActiveAxis"/> (or explicit <paramref name="axis"/>)
    /// so physically separated 3D voxel ledges sharing the same screen-projected <c>(screenU, screenY)</c>
    /// align into a single traversable 2.5D surface. Scans front-to-back from camera view within
    /// <c>[referenceDepthCoord - maxHalfDepth .. referenceDepthCoord + maxHalfDepth]</c>.
    /// </summary>
    public bool TryResolveProjectedSurface(
        IVoxelVolume world,
        int screenU,
        int screenY,
        int referenceDepthCoord,
        int maxHalfDepth,
        out ProjectedSurfaceHit hit,
        bool requireTwoBlockHeadroom = false)
    {
        return TryResolveProjectedSurface(
            world,
            ActiveAxis,
            screenU,
            screenY,
            referenceDepthCoord,
            maxHalfDepth,
            out hit,
            requireTwoBlockHeadroom);
    }

    /// <summary>
    /// Explicit-axis Fez depth-collapse resolver. Zero heap allocations.
    /// </summary>
    public bool TryResolveProjectedSurface(
        IVoxelVolume world,
        CardinalViewAxis axis,
        int screenU,
        int screenY,
        int referenceDepthCoord,
        int maxHalfDepth,
        out ProjectedSurfaceHit hit,
        bool requireTwoBlockHeadroom = false)
    {
        ArgumentNullException.ThrowIfNull(world);

        hit = default;
        if (maxHalfDepth < 0) maxHalfDepth = DefaultHalfDepthScan;

        // Scan from camera-near side toward camera-far side so front-most visible ledges win
        // and front walls cleanly occlude ledges behind them.
        bool nearIsPositive = axis == CardinalViewAxis.North || axis == CardinalViewAxis.West;
        int startDepth = nearIsPositive
            ? referenceDepthCoord + maxHalfDepth
            : referenceDepthCoord - maxHalfDepth;
        int step = nearIsPositive ? -1 : 1;
        int totalSteps = (maxHalfDepth * 2) + 1;

        for (int i = 0; i < totalSteps; i++)
        {
            int depthCoord = startDepth + (i * step);
            ViewCoordsToWorld(axis, screenU, screenY, depthCoord, out int wx, out int wy, out int wz);

            Voxel v = world.GetVoxel(wx, wy, wz);
            if (!v.IsSolid) continue;

            // Front-most solid voxel encountered at (screenU, screenY).
            // Only standable if space immediately above is open (not occluded by an upper wall).
            bool open1 = !world.GetVoxel(wx, wy + 1, wz).IsSolid;
            if (!open1)
            {
                return false;
            }

            bool open2 = !world.GetVoxel(wx, wy + 2, wz).IsSolid;
            if (requireTwoBlockHeadroom && !open2)
            {
                return false;
            }

            hit = new ProjectedSurfaceHit
            {
                WorldX = wx,
                WorldY = wy,
                WorldZ = wz,
                ScreenU = screenU,
                ScreenY = screenY,
                DepthCoord = depthCoord,
                Material = v.Material,
                Found = true,
                HasTwoBlockHeadroom = open2
            };
            _latestFezSurface = hit;
            return true;
        }

        return false;
    }

    /// <summary>
    /// Resolves a Fez 2.5D step relative to a 3D anchor position by shifting <paramref name="deltaU"/>
    /// horizontally across the collapsed view plane and searching <paramref name="deltaY"/> vertically.
    /// </summary>
    public bool TryResolveProjectedStepFromAnchor(
        IVoxelVolume world,
        in Vector3 anchorWorld,
        int deltaU,
        int deltaY,
        int maxHalfDepth,
        out ProjectedSurfaceHit hit,
        bool requireTwoBlockHeadroom = true)
    {
        int ax = (int)MathF.Floor(anchorWorld.X);
        int ay = (int)MathF.Floor(anchorWorld.Y - 0.1f);
        int az = (int)MathF.Floor(anchorWorld.Z);

        WorldToViewCoords(ActiveAxis, ax, ay, az, out int baseU, out int baseY, out int refDepth);
        return TryResolveProjectedSurface(
            world,
            ActiveAxis,
            baseU + deltaU,
            baseY + deltaY,
            refDepth,
            maxHalfDepth,
            out hit,
            requireTwoBlockHeadroom);
    }

    /// <summary>
    /// Registers or updates a rotatable Monument Valley architectural pivot crank.
    /// Returns the slot index or -1 if capacity is full.
    /// </summary>
    public int RegisterPivotCrank(in PerspectivePivotCrank crank)
    {
        for (int i = 0; i < _crankCount; i++)
        {
            if (_cranks[i].CrankId == crank.CrankId)
            {
                _cranks[i] = crank;
                return i;
            }
        }

        if (_crankCount >= MaxPivotCranks) return -1;
        int idx = _crankCount++;
        _cranks[idx] = crank;
        return idx;
    }

    public bool SelectCrank(int index)
    {
        if ((uint)index >= (uint)_crankCount) return false;
        _selectedCrankIndex = index;
        return true;
    }

    public bool RotateCrank(int index, int deltaSteps)
    {
        if ((uint)index >= (uint)_crankCount) return false;
        if (_cranks[index].IsLocked) return false;
        _cranks[index].RotateSteps(deltaSteps);
        return true;
    }

    public bool RotateSelectedCrank(int deltaSteps) => RotateCrank(_selectedCrankIndex, deltaSteps);

    public bool TryGetCrank(int index, out PerspectivePivotCrank crank)
    {
        if ((uint)index >= (uint)_crankCount)
        {
            crank = default;
            return false;
        }
        crank = _cranks[index];
        return true;
    }

    /// <summary>
    /// Monument Valley Mode: Evaluates whether two disconnected 3D world positions <paramref name="a"/>
    /// and <paramref name="b"/> visually overlap within <paramref name="screenTolerancePx"/> pixels under
    /// <paramref name="viewProj"/>, forming a traversable impossible-geometry walkway bridge.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool ArePlatformsVisuallyBridged(
        in Matrix4x4 viewProj,
        in Vector3 a,
        in Vector3 b,
        float screenTolerancePx)
    {
        return ArePlatformsVisuallyBridged(
            in viewProj,
            in a,
            in b,
            screenTolerancePx,
            DefaultViewportWidthPx,
            DefaultViewportHeightPx);
    }

    /// <summary>
    /// Explicit-viewport overload for <see cref="ArePlatformsVisuallyBridged(in Matrix4x4, in Vector3, in Vector3, float)"/>.
    /// Zero heap allocations.
    /// </summary>
    public static bool ArePlatformsVisuallyBridged(
        in Matrix4x4 viewProj,
        in Vector3 a,
        in Vector3 b,
        float screenTolerancePx,
        float viewportWidthPx,
        float viewportHeightPx)
    {
        if (screenTolerancePx < 0.0f || viewportWidthPx <= 0.0f || viewportHeightPx <= 0.0f)
        {
            return false;
        }

        if (!TryProjectToScreenPx(in viewProj, in a, viewportWidthPx, viewportHeightPx, out Vector2 pxA, out _))
        {
            return false;
        }

        if (!TryProjectToScreenPx(in viewProj, in b, viewportWidthPx, viewportHeightPx, out Vector2 pxB, out _))
        {
            return false;
        }

        float dx = pxA.X - pxB.X;
        float dy = pxA.Y - pxB.Y;
        float distSq = (dx * dx) + (dy * dy);
        return distSq <= (screenTolerancePx * screenTolerancePx);
    }

    /// <summary>
    /// Projects a 3D world coordinate through <paramref name="viewProj"/> into pixel coordinates.
    /// Returns false if behind the camera or non-finite.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool TryProjectToScreenPx(
        in Matrix4x4 viewProj,
        in Vector3 worldPos,
        float viewportWidthPx,
        float viewportHeightPx,
        out Vector2 screenPx,
        out float ndcDepth)
    {
        Vector4 clip = Vector4.Transform(worldPos, viewProj);
        if (!float.IsFinite(clip.W) || clip.W <= 1e-5f)
        {
            screenPx = default;
            ndcDepth = 0.0f;
            return false;
        }

        float invW = 1.0f / clip.W;
        float ndcX = clip.X * invW;
        float ndcY = clip.Y * invW;
        float ndcZ = clip.Z * invW;

        if (!float.IsFinite(ndcX) || !float.IsFinite(ndcY) || !float.IsFinite(ndcZ))
        {
            screenPx = default;
            ndcDepth = 0.0f;
            return false;
        }

        screenPx = new Vector2(
            (ndcX * 0.5f + 0.5f) * viewportWidthPx,
            (0.5f - ndcY * 0.5f) * viewportHeightPx);
        ndcDepth = ndcZ;
        return true;
    }

    /// <summary>
    /// Evaluates all active <see cref="PerspectivePivotCrank"/> pairs against <paramref name="viewProj"/>
    /// and writes visually bridged pairs into <paramref name="linksOut"/> with 0-byte GC allocation.
    /// </summary>
    public int EvaluateMonumentValleyBridges(
        in Matrix4x4 viewProj,
        float screenTolerancePx,
        Span<MonumentValleyBridgeLink> linksOut)
    {
        int found = 0;
        _lastBridgedPairCount = 0;
        _latestMvBridge = default;

        for (int i = 0; i < _crankCount; i++)
        {
            if (!_cranks[i].IsActive) continue;
            Vector3 ptA = _cranks[i].GetWorldEndpointB();

            for (int j = i + 1; j < _crankCount; j++)
            {
                if (!_cranks[j].IsActive) continue;
                Vector3 ptB = _cranks[j].GetWorldEndpointA();

                if (!TryProjectToScreenPx(in viewProj, in ptA, ViewportWidthPx, ViewportHeightPx, out Vector2 pxA, out _))
                    continue;
                if (!TryProjectToScreenPx(in viewProj, in ptB, ViewportWidthPx, ViewportHeightPx, out Vector2 pxB, out _))
                    continue;

                float distPx = Vector2.Distance(pxA, pxB);
                if (distPx <= screenTolerancePx)
                {
                    var link = new MonumentValleyBridgeLink
                    {
                        CrankIndexA = i,
                        CrankIndexB = j,
                        WorldPointA = ptA,
                        WorldPointB = ptB,
                        ScreenDistancePx = distPx,
                        IsBridged = true
                    };
                    if (_lastBridgedPairCount == 0)
                    {
                        _latestMvBridge = link;
                    }
                    _lastBridgedPairCount++;

                    if (found < linksOut.Length)
                    {
                        linksOut[found++] = link;
                    }
                }
            }
        }

        return found;
    }

    public DynamicPerspectiveSnapshot BuildSnapshot(ulong microTickIndex) => new()
    {
        Mode = Mode,
        ActiveCardinalAxis = ActiveAxis,
        ActiveCrankCount = _crankCount,
        SelectedCrankIndex = _selectedCrankIndex,
        BridgedPairCount = _lastBridgedPairCount,
        LatestFezSurface = _latestFezSurface,
        LatestMonumentValleyBridge = _latestMvBridge,
        LastUpdatedTick = microTickIndex
    };
}
