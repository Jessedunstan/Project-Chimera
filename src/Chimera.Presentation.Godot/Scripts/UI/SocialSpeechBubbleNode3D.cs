using System;
using Chimera.Presentation.Godot.Voxel;
using Godot;

namespace Chimera.Presentation.Godot.UI;

/// <summary>
/// In-world 3D billboard speech bubble visualizer for colonist dialogue, social chitchat, and emotional expressions.
/// Adheres to Law I (Pure Godot Presentation; zero Core simulation dependencies),
/// Law VIII (RimWorld/DF tactile social feedback), and Law X (High-contrast pixel-theory typography).
/// Features:
/// 1. Automatic billboard orientation facing camera yaw/pitch in 3D space.
/// 2. RimWorld social tone color coding (Emerald Friendly, Crimson Insult, Amber Teaching, Topaz Lore, Rose Romance).
/// 3. Sub-millisecond gentle upward drift and smooth alpha fadeout upon expiration.
/// 4. Non-depth-tested text so dialogue remains readable even through tight mine shafts or cavern corners.
/// </summary>
public partial class SocialSpeechBubbleNode3D : Node3D
{
    private Label3D _label = null!;
    private float _remainingLifetime;
    private float _totalDuration = 4.0f;
    /// <summary>The bubble sits this far above the pawn thought label, so that the two texts do not overlap (UI layout).</summary>
    public const float AboveLabelM = 0.35f;

    private Vector3 _baseOffset = new(0, HumanoidVoxelRigNode.ThoughtLabelHeightM + AboveLabelM, 0);
    private const int WrapWidthPx = 480; // UI bound: a long line wraps to about 3.6 m at the label pixel size

    public void Setup(string text, string tone, float duration = 4.0f)
    {
        _totalDuration = Math.Max(1.0f, duration);
        _remainingLifetime = _totalDuration;

        // RimWorld/DF Social Tone Color Coding
        Color textColor = tone.ToLowerInvariant() switch
        {
            "warmagreement" or "friendly" or "agreement" or "concurrence" => new Color(0.35f, 0.94f, 0.58f),
            "insultretaliated" or "brawlinitiated" or "anger" or "insult" => new Color(1.0f, 0.38f, 0.28f),
            "informationgranted" or "rumor" or "lore" => new Color(0.40f, 0.88f, 1.0f),
            "flirtaccepted" or "romance" => new Color(1.0f, 0.55f, 0.82f),
            "dogmaaligned" or "teaching" => new Color(1.0f, 0.85f, 0.28f),
            "reservedgreeting" or "neutral" => new Color(0.92f, 0.95f, 1.0f),
            _ => new Color(0.90f, 0.94f, 0.98f)
        };

        _label = new Label3D
        {
            Text = text,
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            // Same size as the pawn thought label (it was 13 px at the default 0.005 m pixel: a third of the label).
            PixelSize = HumanoidVoxelRigNode.ThoughtLabelPixelSize,
            FontSize = HumanoidVoxelRigNode.ThoughtLabelFontSize,
            OutlineSize = HumanoidVoxelRigNode.ThoughtLabelOutlineSize,
            OutlineModulate = new Color(0.04f, 0.06f, 0.10f, 0.95f),
            NoDepthTest = true,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            Width = WrapWidthPx,
            HorizontalAlignment = HorizontalAlignment.Center,
            // The text grows up from its position, so a wrapped bubble stays above the label under it.
            VerticalAlignment = VerticalAlignment.Bottom,
            Position = _baseOffset,
            Modulate = textColor
        };

        AddChild(_label);
    }

    public override void _Process(double delta)
    {
        _remainingLifetime -= (float)delta;
        if (_remainingLifetime <= 0.0f)
        {
            QueueFree();
            return;
        }

        // Gentle upward drift (+0.08m/s)
        float elapsed = _totalDuration - _remainingLifetime;
        if (_label != null)
        {
            _label.Position = _baseOffset + new Vector3(0, elapsed * 0.08f, 0);

            // Smooth alpha fadeout in final 0.6 seconds
            if (_remainingLifetime < 0.6f)
            {
                float alpha = Math.Clamp(_remainingLifetime / 0.6f, 0.0f, 1.0f);
                var mod = _label.Modulate;
                mod.A = alpha;
                _label.Modulate = mod;
            }
        }
    }
}
