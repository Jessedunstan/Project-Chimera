using System;
using Chimera.Core.Physics.Traversal;
using Godot;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.Voxel;

/// <summary>
/// Renders the Hero's grapple hook and rope via <see cref="ImmediateMesh"/> triangle ribbons
/// whenever <see cref="GrappleHookState.Phase"/> is active (zero primitive mesh mockups, Law IV).
/// </summary>
public partial class GrappleRopePresenter : Node3D
{
    private const float RopeHalfWidthM = 0.022f;
    private const float HookTipRadiusM = 0.12f;

    private ImmediateMesh _immediateMesh = null!;
    private MeshInstance3D _meshInstance = null!;

    /// <summary>Optional main-thread poll callback invoked every frame in <see cref="_Process"/>.</summary>
    public Action<GrappleRopePresenter>? FramePollCallback { get; set; }

    public bool IsRopeVisible { get; private set; }

    public override void _Ready()
    {
        _immediateMesh = new ImmediateMesh();
        var material = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            VertexColorUseAsAlbedo = true,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
            NoDepthTest = false
        };

        _meshInstance = new MeshInstance3D
        {
            Name = "GrappleRopeRibbonMesh",
            Mesh = _immediateMesh,
            MaterialOverride = material,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Visible = false
        };
        AddChild(_meshInstance);
    }

    public override void _Process(double delta)
    {
        FramePollCallback?.Invoke(this);
    }

    /// <summary>Updates the immediate triangle-ribbon mesh from the live <see cref="GrappleHookState"/>.</summary>
    public void UpdateFromState(in GrappleHookState state, SVector3 bodyRopePoint)
    {
        if (_immediateMesh == null || _meshInstance == null) return;

        _immediateMesh.ClearSurfaces();
        if (state.Phase == GrapplePhase.Stowed)
        {
            _meshInstance.Visible = false;
            IsRopeVisible = false;
            return;
        }

        Vector3 start = new(bodyRopePoint.X, bodyRopePoint.Y, bodyRopePoint.Z);
        Vector3 end = state.Phase == GrapplePhase.InFlight
            ? new Vector3(state.Hook.Position.X, state.Hook.Position.Y, state.Hook.Position.Z)
            : new Vector3(state.Anchor.X, state.Anchor.Y, state.Anchor.Z);

        Color ropeColor = ResolveRopeColor(in state);

        _immediateMesh.SurfaceBegin(Mesh.PrimitiveType.Triangles);

        if (state.Phase == GrapplePhase.Anchored && state.HasWrap)
        {
            Vector3 wrap = new(state.WrapPoint.X, state.WrapPoint.Y, state.WrapPoint.Z);
            EmitCrossRibbon(start, wrap, RopeHalfWidthM, ropeColor);
            EmitCrossRibbon(wrap, end, RopeHalfWidthM, ropeColor);
        }
        else
        {
            EmitCrossRibbon(start, end, RopeHalfWidthM, ropeColor);
        }

        // Small iron hook-head star at the tip so the hook bite / flight tip reads clearly.
        Color hookColor = state.Phase == GrapplePhase.Anchored
            ? new Color(0.82f, 0.86f, 0.90f)
            : new Color(0.65f, 0.72f, 0.80f);
        EmitCrossRibbon(end - new Vector3(HookTipRadiusM, 0f, 0f), end + new Vector3(HookTipRadiusM, 0f, 0f), RopeHalfWidthM * 1.35f, hookColor);
        EmitCrossRibbon(end - new Vector3(0f, HookTipRadiusM, 0f), end + new Vector3(0f, HookTipRadiusM, 0f), RopeHalfWidthM * 1.35f, hookColor);
        EmitCrossRibbon(end - new Vector3(0f, 0f, HookTipRadiusM), end + new Vector3(0f, 0f, HookTipRadiusM), RopeHalfWidthM * 1.35f, hookColor);

        _immediateMesh.SurfaceEnd();
        _meshInstance.Visible = true;
        IsRopeVisible = true;
    }

    private static Color ResolveRopeColor(in GrappleHookState state)
    {
        if (state.Phase == GrapplePhase.InFlight || !state.RopeTaut)
        {
            return new Color(0.76f, 0.62f, 0.42f); // slack hemp rope
        }

        float limit = MathF.Max(1.0f, MathF.Min(state.HoldStrengthN, state.Rope.MaxTensionBreakForce));
        float load01 = Math.Clamp(state.LastTensionN / limit, 0.0f, 1.0f);
        return new Color(0.95f, 0.78f, 0.25f).Lerp(new Color(0.98f, 0.30f, 0.16f), load01);
    }

    private void EmitCrossRibbon(Vector3 a, Vector3 b, float halfWidth, Color color)
    {
        Vector3 dir = b - a;
        float lenSq = dir.LengthSquared();
        if (lenSq < 1e-8f) return;

        Vector3 forward = dir / MathF.Sqrt(lenSq);
        Vector3 refUp = MathF.Abs(forward.Y) < 0.92f ? Vector3.Up : Vector3.Right;
        Vector3 sideA = forward.Cross(refUp).Normalized() * halfWidth;
        Vector3 sideB = forward.Cross(sideA).Normalized() * halfWidth;

        EmitQuad(a - sideA, a + sideA, b + sideA, b - sideA, color);
        EmitQuad(a - sideB, a + sideB, b + sideB, b - sideB, color);
    }

    private void EmitQuad(Vector3 v0, Vector3 v1, Vector3 v2, Vector3 v3, Color color)
    {
        _immediateMesh.SurfaceSetColor(color);
        _immediateMesh.SurfaceAddVertex(v0);
        _immediateMesh.SurfaceSetColor(color);
        _immediateMesh.SurfaceAddVertex(v1);
        _immediateMesh.SurfaceSetColor(color);
        _immediateMesh.SurfaceAddVertex(v2);

        _immediateMesh.SurfaceSetColor(color);
        _immediateMesh.SurfaceAddVertex(v0);
        _immediateMesh.SurfaceSetColor(color);
        _immediateMesh.SurfaceAddVertex(v2);
        _immediateMesh.SurfaceSetColor(color);
        _immediateMesh.SurfaceAddVertex(v3);
    }
}
