using System;
using System.Collections.Generic;
using System.Numerics;
using Chimera.Core.Navigation;
using Chimera.Core.Voxels;

namespace Chimera.Core.Possession;

public enum OrbSpeechGlyphKind : byte
{
    CrossNo = 0,
    Headshake = 1,
    Spark = 2,
    CheckYes = 3,
    Sparkle = 4,
    Heart = 5,
    MapScroll = 6,
    TunnelArch = 7,
    Compass = 8,
    ReturnArrow = 9,
    ExitStairs = 10,
    Torch = 11
}

public enum OrbWayfindingIntent : byte
{
    None = 0,
    TunnelMap = 1,
    ReturnPath = 2,
    TunnelMapAndReturn = 3
}

public readonly record struct OrbNameProposalResult(
    bool Accepted,
    string OrbName,
    int AttemptCount,
    OrbSpeechGlyphKind[] SpeechGlyphs,
    string Mood);

/// <summary>
/// Pure C# Core state machine for Orb Familiar naming (rejecting at least the first proposed name
/// with an image-only refusal glyph sequence, then accepting a subsequent different name) and
/// natural-language tunnel-map / return-path wayfinding.
/// </summary>
public sealed class OrbFamiliarDialogueAndWayfinder
{
    public const string DefaultOrbName = "Orby";
    public const int MaxBreadcrumbs = 256;

    private readonly HashSet<string> _rejectedNames = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<Vector3> _breadcrumbs = new(MaxBreadcrumbs);
    private readonly VoxelPathfinder _pathfinder = new();
    private readonly Vector3[] _routeBuffer = new Vector3[512];

    public string OrbName { get; private set; } = DefaultOrbName;
    public bool IsNamed { get; private set; }
    public int NamingAttempts { get; private set; }
    public Vector3 ReturnAnchor { get; private set; }
    public bool HasReturnAnchor { get; private set; }

    public void RestoreSavedName(string? savedName)
    {
        if (string.IsNullOrWhiteSpace(savedName)) return;
        OrbName = savedName.Trim();
        IsNamed = true;
    }

    public OrbNameProposalResult ProposeName(string proposedName)
    {
        string candidate = (proposedName ?? string.Empty).Trim();
        if (string.IsNullOrEmpty(candidate))
        {
            return new OrbNameProposalResult(
                false,
                OrbName,
                NamingAttempts,
                new[] { OrbSpeechGlyphKind.CrossNo, OrbSpeechGlyphKind.Headshake, OrbSpeechGlyphKind.Spark },
                "refuse");
        }

        // Reject at least the first proposed name, or any repeat of a rejected name.
        bool shouldReject = NamingAttempts == 0 || _rejectedNames.Contains(candidate);
        NamingAttempts++;

        if (shouldReject)
        {
            _rejectedNames.Add(candidate);
            return new OrbNameProposalResult(
                false,
                OrbName,
                NamingAttempts,
                new[] { OrbSpeechGlyphKind.CrossNo, OrbSpeechGlyphKind.Headshake, OrbSpeechGlyphKind.Spark },
                "refuse");
        }

        OrbName = candidate;
        IsNamed = true;
        return new OrbNameProposalResult(
            true,
            OrbName,
            NamingAttempts,
            new[] { OrbSpeechGlyphKind.CheckYes, OrbSpeechGlyphKind.Sparkle, OrbSpeechGlyphKind.Heart },
            "happy");
    }

    public bool TryParseWayfindingQuery(string? query, out OrbWayfindingIntent intent)
    {
        intent = OrbWayfindingIntent.None;
        if (string.IsNullOrWhiteSpace(query)) return false;

        string lower = query.Trim().ToLowerInvariant();
        bool mentionsMap = lower.Contains("map") || lower.Contains("tunnel") || lower.Contains("cavern") || lower.Contains("layout");
        bool mentionsReturn = lower.Contains("get back") || lower.Contains("way back") || lower.Contains("return") || lower.Contains("exit") || lower.Contains("way out") || lower.Contains("surface");

        if (!mentionsMap && !mentionsReturn) return false;

        bool addressesOrb = lower.Contains(OrbName.ToLowerInvariant())
                            || lower.Contains("orby")
                            || lower.Contains("orb")
                            || lower.StartsWith("show me")
                            || lower.StartsWith("how to")
                            || lower.StartsWith("where is");

        if (!addressesOrb) return false;

        if (mentionsMap && mentionsReturn) intent = OrbWayfindingIntent.TunnelMapAndReturn;
        else if (mentionsReturn) intent = OrbWayfindingIntent.ReturnPath;
        else intent = OrbWayfindingIntent.TunnelMap;
        return true;
    }

    public static OrbSpeechGlyphKind[] GetWayfindingGlyphs(OrbWayfindingIntent intent) => intent switch
    {
        OrbWayfindingIntent.ReturnPath => new[] { OrbSpeechGlyphKind.ReturnArrow, OrbSpeechGlyphKind.ExitStairs, OrbSpeechGlyphKind.Torch },
        OrbWayfindingIntent.TunnelMapAndReturn => new[] { OrbSpeechGlyphKind.MapScroll, OrbSpeechGlyphKind.TunnelArch, OrbSpeechGlyphKind.ReturnArrow, OrbSpeechGlyphKind.ExitStairs },
        _ => new[] { OrbSpeechGlyphKind.MapScroll, OrbSpeechGlyphKind.TunnelArch, OrbSpeechGlyphKind.Compass, OrbSpeechGlyphKind.Torch }
    };

    public void SetReturnAnchor(Vector3 anchor)
    {
        ReturnAnchor = anchor;
        HasReturnAnchor = true;
        _breadcrumbs.Clear();
        _breadcrumbs.Add(anchor);
    }

    public void RecordBreadcrumb(Vector3 position)
    {
        if (!HasReturnAnchor)
        {
            SetReturnAnchor(position);
            return;
        }

        Vector3 last = _breadcrumbs[_breadcrumbs.Count - 1];
        if (Vector3.DistanceSquared(last, position) < 9.0f) return; // >= 3m spacing

        if (_breadcrumbs.Count >= MaxBreadcrumbs)
        {
            _breadcrumbs.RemoveAt(1); // Keep ReturnAnchor at index 0
        }
        _breadcrumbs.Add(position);
    }

    public int ComputeReturnRoute(IVoxelVolume? volume, Vector3 currentPos, Span<Vector3> outWaypoints)
    {
        if (outWaypoints.IsEmpty) return 0;

        if (volume != null && HasReturnAnchor)
        {
            PathResult astar = _pathfinder.FindPath(volume, currentPos, ReturnAnchor);
            if (astar.Success && astar.WaypointCount > 0)
            {
                int count = Math.Min(astar.WaypointCount, outWaypoints.Length);
                astar.Waypoints.Slice(0, count).CopyTo(outWaypoints);
                return count;
            }
        }

        if (_breadcrumbs.Count == 0) return 0;

        // Fall back to reversed breadcrumb trail back toward ReturnAnchor
        int written = 0;
        for (int i = _breadcrumbs.Count - 1; i >= 0 && written < outWaypoints.Length; i--)
        {
            outWaypoints[written++] = _breadcrumbs[i];
        }
        return written;
    }

    public ReadOnlySpan<Vector3> ComputeReturnRouteBuffer(IVoxelVolume? volume, Vector3 currentPos)
    {
        int n = ComputeReturnRoute(volume, currentPos, _routeBuffer);
        return _routeBuffer.AsSpan(0, n);
    }
}
