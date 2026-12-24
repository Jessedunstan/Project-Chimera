using System;
using System.Numerics;
using Chimera.Core.Possession;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests;

public class OrbFamiliarDialogueAndWayfinderTests
{
    [Fact]
    public void ProposeName_RejectsFirstAttemptWithRefusalGlyphs_ThenAcceptsSubsequentName()
    {
        var orb = new OrbFamiliarDialogueAndWayfinder();
        Assert.Equal("Orby", orb.OrbName);
        Assert.False(orb.IsNamed);

        var first = orb.ProposeName("Sparky");
        Assert.False(first.Accepted);
        Assert.Equal("refuse", first.Mood);
        Assert.Equal(new[] { OrbSpeechGlyphKind.CrossNo, OrbSpeechGlyphKind.Headshake, OrbSpeechGlyphKind.Spark }, first.SpeechGlyphs);
        Assert.False(orb.IsNamed);

        // Repeating the rejected name is also refused
        var repeat = orb.ProposeName("sparky");
        Assert.False(repeat.Accepted);

        // Subsequent different name is accepted
        var second = orb.ProposeName("Lumen");
        Assert.True(second.Accepted);
        Assert.Equal("happy", second.Mood);
        Assert.Equal("Lumen", orb.OrbName);
        Assert.True(orb.IsNamed);
        Assert.Equal(new[] { OrbSpeechGlyphKind.CheckYes, OrbSpeechGlyphKind.Sparkle, OrbSpeechGlyphKind.Heart }, second.SpeechGlyphs);
    }

    [Fact]
    public void NaturalLanguageWayfinding_ParsesTunnelMapAndReturnPath_AndComputesRoute()
    {
        var orb = new OrbFamiliarDialogueAndWayfinder();
        Assert.True(orb.TryParseWayfindingQuery("hey Orby, show me a map of these tunnels", out var mapIntent));
        Assert.Equal(OrbWayfindingIntent.TunnelMap, mapIntent);

        Assert.True(orb.TryParseWayfindingQuery("how to get back", out var returnIntent));
        Assert.Equal(OrbWayfindingIntent.ReturnPath, returnIntent);

        orb.RestoreSavedName("Lumen");
        Assert.True(orb.TryParseWayfindingQuery("Lumen, show me the exit map", out var bothIntent));
        Assert.Equal(OrbWayfindingIntent.TunnelMapAndReturn, bothIntent);

        // Breadcrumb return trail from cave back to anchor
        orb.SetReturnAnchor(new Vector3(0f, 10f, 0f));
        orb.RecordBreadcrumb(new Vector3(4f, 9f, 0f));
        orb.RecordBreadcrumb(new Vector3(8f, 8f, 0f));

        Span<Vector3> route = stackalloc Vector3[16];
        int count = orb.ComputeReturnRoute(null, new Vector3(10f, 8f, 0f), route);
        Assert.Equal(3, count);
        Assert.Equal(new Vector3(0f, 10f, 0f), route[count - 1]);
    }

    [Fact]
    public void PlayerSessionFile_RoundTripsOrbName()
    {
        ulong seed = 0x03249654F4F44954UL;
        var state = new PlayerSessionState(seed, 10f, 70f, -5f, 0.2f, -0.1f, 2, 1765000000L, null, "Lumen");
        string json = PlayerSessionFile.Write(in state, null);

        Assert.True(PlayerSessionFile.TryRead(json, seed, out var loaded));
        Assert.Equal("Lumen", loaded.OrbName);
    }
}
