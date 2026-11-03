using Godot;
using Chimera.Core.Presentation;

namespace Chimera.Presentation.Godot.Voxel;

/// <summary>
/// Shift 2 (presentation) of the fluid-immersion relay. Reads <c>HeroKinematicState.InFluid / HeadSubmerged</c>
/// from the lock-free snapshot (produced by Core's AabbVoxelCollider fluid dynamics) and drives a full-screen
/// underwater tint overlay. No simulation logic lives here.
/// Hook-up (owner of MainWorld.cs): <c>AddChild(new FluidImmersionPresenter { SnapshotBuffer = _snapshotBuffer });</c>
/// </summary>
public partial class FluidImmersionPresenter : CanvasLayer
{
    private ColorRect _tint = null!;
    private float _current;

    public DoubleBufferedSnapshot<WorldRenderSnapshot>? SnapshotBuffer { get; set; }

    public override void _Ready()
    {
        Layer = 5;
        _tint = new ColorRect
        {
            Color = new Color(0.05f, 0.25f, 0.5f, 0f),
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        _tint.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(_tint);
    }

    public override void _Process(double delta)
    {
        var snap = SnapshotBuffer?.Current;
        float target = 0f;
        Color tint = WaterTint;
        if (snap != null && snap.HeroKinematicState.InFluid)
        {
            target = snap.HeroKinematicState.HeadSubmerged ? 0.45f : 0.12f;
            if (snap.HeroKinematicState.InMagma)
            {
                tint = MagmaTint;
                target = snap.HeroKinematicState.HeadSubmerged ? 0.85f : 0.30f;
            }
        }

        // Smooth fade in/out (presentation-only interpolation)
        _current = Mathf.Lerp(_current, target, 1f - Mathf.Exp(-8f * (float)delta));
        _tint.Color = new Color(tint.R, tint.G, tint.B, _current);
    }

    private static readonly Color WaterTint = new Color(0.05f, 0.25f, 0.5f);
    private static readonly Color MagmaTint = new Color(0.85f, 0.25f, 0.05f);
}
