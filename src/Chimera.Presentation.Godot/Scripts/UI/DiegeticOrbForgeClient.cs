using System;
using System.IO;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using Chimera.Core.Possession;
using Godot;

namespace Chimera.Presentation.Godot.UI;

public readonly record struct DiegeticOrbSpeechResponse(
    bool FromForgeServer,
    bool Accepted,
    string OrbName,
    string? PngPath,
    string Mood);

/// <summary>
/// Non-blocking bridge to ChimeraForge's diegetic Orb Familiar endpoints:
/// - POST /api/diegetic/orb/name
/// - GET  /api/diegetic/orb/name?session_id=...&amp;query=...
/// - POST /api/diegetic/generate (channel="orb_speech")
/// Falls back cleanly to a local image-only pictographic speech-bubble renderer when ChimeraForge is offline.
/// </summary>
public static class DiegeticOrbForgeClient
{
    public const string DefaultBaseUrl = "http://127.0.0.1:8765";

    private static readonly System.Net.Http.HttpClient _http = new()
    {
        Timeout = TimeSpan.FromMilliseconds(1500)
    };

    public static async Task<DiegeticOrbSpeechResponse> ProposeOrbNameAsync(
        string proposedName,
        string sessionId,
        bool localAccepted,
        string localOrbName,
        string localMood)
    {
        try
        {
            string jsonBody = JsonSerializer.Serialize(new
            {
                proposed_name = proposedName,
                session_id = sessionId
            });
            using var content = new StringContent(jsonBody, Encoding.UTF8, "application/json");
            using var resp = await _http.PostAsync($"{DefaultBaseUrl}/api/diegetic/orb/name", content).ConfigureAwait(false);
            if (resp.IsSuccessStatusCode)
            {
                string raw = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);
                using var doc = JsonDocument.Parse(raw);
                var root = doc.RootElement;
                bool accepted = root.TryGetProperty("accepted", out var accEl) && accEl.GetBoolean();
                string orbName = root.TryGetProperty("orb_name", out var nameEl) ? (nameEl.GetString() ?? localOrbName) : localOrbName;
                string? pngPath = null;
                if (root.TryGetProperty("speech", out var speechEl) &&
                    speechEl.TryGetProperty("png_path", out var pngEl))
                {
                    pngPath = pngEl.GetString();
                }
                return new DiegeticOrbSpeechResponse(true, accepted, orbName, pngPath, accepted ? "happy" : "refuse");
            }
        }
        catch
        {
            // ChimeraForge offline -> graceful local pictographic speech fallback
        }

        return new DiegeticOrbSpeechResponse(false, localAccepted, localOrbName, null, localMood);
    }

    public static async Task<DiegeticOrbSpeechResponse> QueryOrbSpeechAsync(
        string query,
        string sessionId,
        string orbName)
    {
        try
        {
            string url = $"{DefaultBaseUrl}/api/diegetic/orb/name?session_id={Uri.EscapeDataString(sessionId)}&query={Uri.EscapeDataString(query)}";
            using var resp = await _http.GetAsync(url).ConfigureAwait(false);
            if (resp.IsSuccessStatusCode)
            {
                string raw = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);
                using var doc = JsonDocument.Parse(raw);
                var root = doc.RootElement;
                string serverName = root.TryGetProperty("orb_name", out var nameEl) ? (nameEl.GetString() ?? orbName) : orbName;
                string? pngPath = null;
                if (root.TryGetProperty("speech", out var speechEl) &&
                    speechEl.TryGetProperty("png_path", out var pngEl))
                {
                    pngPath = pngEl.GetString();
                }
                return new DiegeticOrbSpeechResponse(true, true, serverName, pngPath, "wayfind");
            }
        }
        catch
        {
            // Fall through to POST /api/diegetic/generate or local fallback
        }

        try
        {
            string genBody = JsonSerializer.Serialize(new
            {
                channel = "orb_speech",
                payload = new { query, session_id = sessionId, orb_name = orbName }
            });
            using var content = new StringContent(genBody, Encoding.UTF8, "application/json");
            using var resp = await _http.PostAsync($"{DefaultBaseUrl}/api/diegetic/generate", content).ConfigureAwait(false);
            if (resp.IsSuccessStatusCode)
            {
                return new DiegeticOrbSpeechResponse(true, true, orbName, null, "wayfind");
            }
        }
        catch
        {
            // Offline fallback
        }

        return new DiegeticOrbSpeechResponse(false, true, orbName, null, "wayfind");
    }

    /// <summary>
    /// Loads the PNG rendered by ChimeraForge if present on disk, or renders a pure image-only
    /// pictographic speech-bubble texture (zero text) matching the requested glyphs.
    /// </summary>
    public static ImageTexture BuildSpeechBubbleTexture(string? forgePngPath, OrbSpeechGlyphKind[] glyphs, string mood)
    {
        if (!string.IsNullOrWhiteSpace(forgePngPath) && File.Exists(forgePngPath))
        {
            var img = new Image();
            if (img.Load(forgePngPath) == Error.Ok)
            {
                return ImageTexture.CreateFromImage(img);
            }
        }

        return RenderLocalPictogramBubble(glyphs, mood);
    }

    private static ImageTexture RenderLocalPictogramBubble(OrbSpeechGlyphKind[] glyphs, string mood)
    {
        const int w = 256;
        const int h = 96;
        var img = Image.CreateEmpty(w, h, false, Image.Format.Rgba8);

        Color bg = mood switch
        {
            "refuse" => new Color(0.18f, 0.06f, 0.08f, 0.94f),
            "happy" => new Color(0.06f, 0.16f, 0.14f, 0.94f),
            _ => new Color(0.07f, 0.12f, 0.20f, 0.94f)
        };
        Color border = mood switch
        {
            "refuse" => new Color(1.0f, 0.35f, 0.35f, 1.0f),
            "happy" => new Color(0.30f, 0.95f, 0.65f, 1.0f),
            _ => new Color(0.38f, 0.85f, 1.0f, 1.0f)
        };

        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                bool isBorder = x < 3 || x >= w - 3 || y < 3 || y >= h - 3;
                img.SetPixel(x, y, isBorder ? border : bg);
            }
        }

        int count = Math.Clamp(glyphs.Length, 1, 4);
        int cellW = w / count;
        for (int i = 0; i < count; i++)
        {
            int cx = (i * cellW) + (cellW / 2);
            int cy = h / 2;
            DrawGlyphPixels(img, glyphs[i], cx, cy, border);
        }

        return ImageTexture.CreateFromImage(img);
    }

    private static void DrawGlyphPixels(Image img, OrbSpeechGlyphKind glyph, int cx, int cy, Color accent)
    {
        Color gold = new(1.0f, 0.84f, 0.25f, 1.0f);
        Color red = new(1.0f, 0.32f, 0.32f, 1.0f);
        Color green = new(0.28f, 0.96f, 0.56f, 1.0f);

        switch (glyph)
        {
            case OrbSpeechGlyphKind.CrossNo:
            case OrbSpeechGlyphKind.Headshake:
                DrawLine(img, cx - 16, cy - 16, cx + 16, cy + 16, red, 3);
                DrawLine(img, cx - 16, cy + 16, cx + 16, cy - 16, red, 3);
                break;

            case OrbSpeechGlyphKind.CheckYes:
                DrawLine(img, cx - 16, cy + 2, cx - 4, cy + 14, green, 3);
                DrawLine(img, cx - 4, cy + 14, cx + 18, cy - 14, green, 3);
                break;

            case OrbSpeechGlyphKind.Heart:
                DrawDisc(img, cx - 7, cy - 4, 8, red);
                DrawDisc(img, cx + 7, cy - 4, 8, red);
                DrawLine(img, cx - 14, cy, cx, cy + 16, red, 4);
                DrawLine(img, cx + 14, cy, cx, cy + 16, red, 4);
                break;

            case OrbSpeechGlyphKind.MapScroll:
                DrawRectOutline(img, cx - 18, cy - 14, 36, 28, gold, 2);
                DrawLine(img, cx - 10, cy - 4, cx + 2, cy + 6, accent, 2);
                DrawLine(img, cx + 2, cy + 6, cx + 12, cy - 6, accent, 2);
                break;

            case OrbSpeechGlyphKind.TunnelArch:
                DrawRectOutline(img, cx - 16, cy - 16, 32, 32, accent, 2);
                DrawDisc(img, cx, cy + 4, 9, new Color(0.03f, 0.05f, 0.09f, 1.0f));
                break;

            case OrbSpeechGlyphKind.ReturnArrow:
            case OrbSpeechGlyphKind.ExitStairs:
                DrawLine(img, cx - 16, cy + 10, cx + 14, cy - 12, green, 3);
                DrawLine(img, cx + 2, cy - 12, cx + 14, cy - 12, green, 3);
                DrawLine(img, cx + 14, cy - 12, cx + 14, cy, green, 3);
                break;

            default: // Spark, Sparkle, Compass, Torch
                DrawLine(img, cx - 14, cy, cx + 14, cy, gold, 2);
                DrawLine(img, cx, cy - 14, cx, cy + 14, gold, 2);
                DrawDisc(img, cx, cy, 5, accent);
                break;
        }
    }

    private static void DrawDisc(Image img, int cx, int cy, int r, Color col)
    {
        int r2 = r * r;
        for (int dy = -r; dy <= r; dy++)
        {
            for (int dx = -r; dx <= r; dx++)
            {
                if (dx * dx + dy * dy <= r2)
                {
                    int x = cx + dx, y = cy + dy;
                    if ((uint)x < (uint)img.GetWidth() && (uint)y < (uint)img.GetHeight())
                        img.SetPixel(x, y, col);
                }
            }
        }
    }

    private static void DrawRectOutline(Image img, int x0, int y0, int rw, int rh, Color col, int t)
    {
        DrawLine(img, x0, y0, x0 + rw, y0, col, t);
        DrawLine(img, x0, y0 + rh, x0 + rw, y0 + rh, col, t);
        DrawLine(img, x0, y0, x0, y0 + rh, col, t);
        DrawLine(img, x0 + rw, y0, x0 + rw, y0 + rh, col, t);
    }

    private static void DrawLine(Image img, int x0, int y0, int x1, int y1, Color col, int thickness)
    {
        int steps = Math.Max(Math.Abs(x1 - x0), Math.Abs(y1 - y0));
        if (steps == 0) { DrawDisc(img, x0, y0, thickness, col); return; }
        for (int i = 0; i <= steps; i++)
        {
            float t = i / (float)steps;
            int x = (int)MathF.Round(x0 + (x1 - x0) * t);
            int y = (int)MathF.Round(y0 + (y1 - y0) * t);
            DrawDisc(img, x, y, Math.Max(1, thickness / 2), col);
        }
    }
}
