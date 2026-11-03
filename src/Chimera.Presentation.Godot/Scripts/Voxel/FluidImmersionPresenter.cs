using Godot;
using Chimera.Core.Physics;
using Chimera.Core.Presentation;

namespace Chimera.Presentation.Godot.Voxel;

/// <summary>
/// Shift 2 (presentation) of the fluid-immersion relay. Reads <c>HeroKinematicState</c> and <c>HeroSubmersionState</c>
/// from the lock-free snapshot (produced by Core's AabbVoxelCollider and FluidSubmersionState) and drives:
/// 1. A full-screen dynamic underwater / magma tint overlay with smooth fade-in and fade-out.
/// 2. A centered swim / drown / magma hazard HUD indicator with pre-baked breath bubble strings and recovery tracking.
/// Hook-up (owner of MainWorld.cs): <c>AddChild(new FluidImmersionPresenter { SnapshotBuffer = _snapshotBuffer });</c>
/// </summary>
public partial class FluidImmersionPresenter : CanvasLayer
{
    private static readonly Color WaterTint = new Color(0.05f, 0.25f, 0.5f);
    private static readonly Color MagmaTint = new Color(0.85f, 0.25f, 0.05f);

    private static readonly string[] BubbleBars =
    [
        "○○○○○○○○○○",
        "●○○○○○○○○○",
        "●●○○○○○○○○",
        "●●●○○○○○○○",
        "●●●●○○○○○○",
        "●●●●●○○○○○",
        "●●●●●●○○○○",
        "●●●●●●●○○○",
        "●●●●●●●●○○",
        "●●●●●●●●●○",
        "●●●●●●●●●●"
    ];

    private ColorRect _tint = null!;
    private Label _indicatorLabel = null!;
    private float _current;
    private Color _activeTint = WaterTint;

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

        _indicatorLabel = new Label
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            AnchorLeft = 0.5f,
            AnchorRight = 0.5f,
            OffsetLeft = -400,
            OffsetRight = 400,
            OffsetTop = 80,
            OffsetBottom = 120
        };
        _indicatorLabel.AddThemeColorOverride("font_color", new Color(0.8f, 0.95f, 1f));
        _indicatorLabel.AddThemeColorOverride("font_outline_color", new Color(0f, 0f, 0f, 0.9f));
        _indicatorLabel.AddThemeConstantOverride("outline_size", 4);
        _indicatorLabel.AddThemeFontSizeOverride("font_size", 18);
        AddChild(_indicatorLabel);
    }

    public override void _Process(double delta)
    {
        var snap = SnapshotBuffer?.Current;
        float target = 0f;

        if (snap != null && snap.HeroKinematicState.InFluid)
        {
            bool inMagma = snap.HeroKinematicState.InMagma;
            bool submerged = snap.HeroKinematicState.HeadSubmerged;
            var subState = snap.HeroSubmersionState;

            target = submerged ? (inMagma ? 0.85f : 0.45f) : (inMagma ? 0.30f : 0.12f);
            _activeTint = inMagma ? MagmaTint : WaterTint;

            if (inMagma)
            {
                if (submerged)
                {
                    _indicatorLabel.Text = $"🔥 MAGMA SUBMERSION — CRITICAL HEAT! (-{FluidSubmersionState.MagmaBurnRatePerSecond * 1.5f:F0} HP/s) 🔥";
                    _indicatorLabel.AddThemeColorOverride("font_color", new Color(1f, 0.3f, 0.1f));
                }
                else
                {
                    _indicatorLabel.Text = $"🔥 WADING IN MAGMA! (-{FluidSubmersionState.MagmaBurnRatePerSecond:F0} HP/s) 🔥";
                    _indicatorLabel.AddThemeColorOverride("font_color", new Color(1f, 0.6f, 0.1f));
                }
            }
            else if (submerged)
            {
                if (subState.IsDrowning)
                {
                    bool flash = ((ulong)(Time.GetTicksMsec() / 250) % 2) == 0;
                    _indicatorLabel.Text = $"⚠️ DROWNING! NO BREATH! (-{FluidSubmersionState.DrowningDamageRatePerSecond:F0} HP/s) ⚠️";
                    _indicatorLabel.AddThemeColorOverride("font_color", flash ? new Color(1f, 0.2f, 0.2f) : new Color(1f, 0.8f, 0.8f));
                }
                else
                {
                    float breath = subState.BreathRemainingSeconds;
                    int bubbleIndex = Math.Clamp((int)Mathf.Round(subState.BreathFraction * 10f), 0, 10);
                    _indicatorLabel.Text = $"🫧 Breath: [{BubbleBars[bubbleIndex]}] {breath:F1}s";
                    _indicatorLabel.AddThemeColorOverride("font_color", new Color(0.3f, 0.9f, 1f));
                }
            }
            else
            {
                if (subState.BreathFraction < 0.99f)
                {
                    float breath = subState.BreathRemainingSeconds;
                    int bubbleIndex = Math.Clamp((int)Mathf.Round(subState.BreathFraction * 10f), 0, 10);
                    _indicatorLabel.Text = $"🏊 SWIMMING (Recovering Breath: [{BubbleBars[bubbleIndex]}] {breath:F1}s)";
                    _indicatorLabel.AddThemeColorOverride("font_color", new Color(0.4f, 0.95f, 0.9f));
                }
                else
                {
                    _indicatorLabel.Text = "🏊 SWIMMING (Surface)";
                    _indicatorLabel.AddThemeColorOverride("font_color", new Color(0.6f, 0.9f, 1f, 0.85f));
                }
            }
        }
        else
        {
            _indicatorLabel.Text = "";
        }

        // Smooth fade in/out preserving the active fluid tint across the fade tail
        _current = Mathf.Lerp(_current, target, 1f - Mathf.Exp(-8f * (float)delta));
        if (_current < 0.002f)
        {
            _current = 0f;
        }

        _tint.Color = new Color(_activeTint.R, _activeTint.G, _activeTint.B, _current);
    }
}
