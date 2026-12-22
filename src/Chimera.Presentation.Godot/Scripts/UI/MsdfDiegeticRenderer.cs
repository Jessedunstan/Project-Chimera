using System;
using Godot;

namespace Chimera.Presentation.Godot.UI;

public enum MsdfDiegeticGlyph : byte
{
    DwarvenRune = 0,
    ShieldHeraldry = 1,
    PickaxeIcon = 2,
    WaystoneSign = 3,
}

/// <summary>
/// Generates crisp, zoom-independent 3-channel MSDF textures and ShaderMaterials
/// for diegetic world signage, carved runes, shields/banners, and UI icons (REQ-VEC-03).
/// </summary>
public static class MsdfDiegeticRenderer
{
    private const string ShaderPath = "res://Shaders/msdf_diegetic.gdshader";

    /// <summary>
    /// Generates an analytical 3-channel MSDF ImageTexture for a diegetic glyph or icon.
    /// </summary>
    public static ImageTexture CreateMsdfTexture(MsdfDiegeticGlyph glyph, int size = 64, float pxRange = 4.0f)
    {
        int dim = Math.Clamp(size, 16, 256);
        byte[] rgb = new byte[dim * dim * 3];
        float invDim = 1.0f / dim;
        float spread = MathF.Max(1.0f, pxRange) * invDim;

        for (int y = 0; y < dim; y++)
        {
            float py = (y + 0.5f) * invDim * 2.0f - 1.0f;
            for (int x = 0; x < dim; x++)
            {
                float px = (x + 0.5f) * invDim * 2.0f - 1.0f;
                EvaluateGlyphChannels(glyph, px, py, out float sdR, out float sdG, out float sdB);

                int idx = (y * dim + x) * 3;
                rgb[idx + 0] = EncodeSignedDistance(sdR, spread);
                rgb[idx + 1] = EncodeSignedDistance(sdG, spread);
                rgb[idx + 2] = EncodeSignedDistance(sdB, spread);
            }
        }

        var image = Image.CreateFromData(dim, dim, false, Image.Format.Rgb8, rgb);
        return ImageTexture.CreateFromImage(image);
    }

    /// <summary>
    /// Creates a configured ShaderMaterial using <c>msdf_diegetic.gdshader</c>.
    /// </summary>
    public static ShaderMaterial CreateDiegeticMaterial(
        MsdfDiegeticGlyph glyph,
        Color foregroundColor,
        Color backgroundColor,
        float emissiveRune = 0.0f)
    {
        var shader = ResourceLoader.Load<Shader>(ShaderPath);
        var mat = new ShaderMaterial { Shader = shader };
        mat.SetShaderParameter("u_msdf_tex", CreateMsdfTexture(glyph));
        mat.SetShaderParameter("u_fg_color", foregroundColor);
        mat.SetShaderParameter("u_bg_color", backgroundColor);
        mat.SetShaderParameter("u_emissive_rune", emissiveRune);
        return mat;
    }

    private static byte EncodeSignedDistance(float sd, float spread)
    {
        float normalized = Math.Clamp(0.5f - (sd / (2.0f * spread)), 0.0f, 1.0f);
        return (byte)MathF.Round(normalized * 255.0f);
    }

    private static void EvaluateGlyphChannels(MsdfDiegeticGlyph glyph, float x, float y, out float r, out float g, out float b)
    {
        switch (glyph)
        {
            case MsdfDiegeticGlyph.DwarvenRune:
            {
                // Angular carved rune: vertical stem (R), upper diagonal (G), lower chevron (B)
                float stem = SegmentDist(x, y, 0.0f, -0.72f, 0.0f, 0.72f) - 0.11f;
                float diag1 = SegmentDist(x, y, 0.0f, -0.45f, 0.52f, 0.05f) - 0.10f;
                float diag2 = SegmentDist(x, y, -0.48f, 0.12f, 0.48f, 0.48f) - 0.10f;
                float combined = MathF.Min(stem, MathF.Min(diag1, diag2));
                r = MathF.Min(stem, diag1);
                g = MathF.Min(stem, diag2);
                b = combined;
                break;
            }
            case MsdfDiegeticGlyph.ShieldHeraldry:
            {
                float box = MathF.Max(MathF.Abs(x) - 0.55f, MathF.Abs(y + 0.08f) - 0.52f);
                float tip = SegmentDist(x, y, 0.0f, 0.15f, 0.0f, 0.72f) - 0.35f;
                float sd = MathF.Min(box, tip);
                r = box;
                g = tip;
                b = sd;
                break;
            }
            case MsdfDiegeticGlyph.PickaxeIcon:
            {
                float handle = SegmentDist(x, y, -0.55f, 0.55f, 0.42f, -0.42f) - 0.09f;
                float head = SegmentDist(x, y, -0.10f, -0.62f, 0.62f, 0.10f) - 0.11f;
                r = handle;
                g = head;
                b = MathF.Min(handle, head);
                break;
            }
            default:
            {
                // Waystone diamond plaque
                float diamond = (MathF.Abs(x) + MathF.Abs(y)) * 0.7071f - 0.52f;
                float inner = MathF.Abs(diamond + 0.18f) - 0.06f;
                r = diamond;
                g = inner;
                b = MathF.Min(diamond, inner);
                break;
            }
        }
    }

    private static float SegmentDist(float px, float py, float ax, float ay, float bx, float by)
    {
        float pax = px - ax;
        float pay = py - ay;
        float bax = bx - ax;
        float bay = by - ay;
        float denom = bax * bax + bay * bay;
        float h = denom <= 1e-8f ? 0.0f : Math.Clamp((pax * bax + pay * bay) / denom, 0.0f, 1.0f);
        float dx = pax - bax * h;
        float dy = pay - bay * h;
        return MathF.Sqrt(dx * dx + dy * dy);
    }
}
