using System;
using Chimera.Core.Director;
using Chimera.Core.Macro.History;
using Chimera.Voice;
using Xunit;

namespace Chimera.Tests.Voice;

public class VoiceCommandSanitizerTests
{
    [Fact]
    public void TrySanitize_ZeroHeapAllocation_StripsFillersAndResolvesCorrection()
    {
        ReadOnlySpan<char> input = "um build a wall — no, uh mine at 10 5 -4 please".AsSpan();
        Span<char> dest = stackalloc char[128];

        // Warmup
        _ = VoiceCommandSanitizer.TrySanitize(input, dest, out _);

        long before = GC.GetAllocatedBytesForCurrentThread();
        bool ok = VoiceCommandSanitizer.TrySanitize(input, dest, out int written);
        long after = GC.GetAllocatedBytesForCurrentThread();

        Assert.True(ok);
        Assert.Equal(0, after - before);
        Assert.Equal("mine at 10 5 -4", new string(dest.Slice(0, written)));
    }

    [Fact]
    public void VoiceCommandParser_UsesSanitizer_ForSelfCorrectedTranscripts()
    {
        var parser = new VoiceCommandParser();
        var parsed = parser.Parse("uh build a wall, no, actually dig at 12 4 -8");

        Assert.Equal(VoiceCommandAction.MineVoxelArea, parsed.Action);
        Assert.Equal(12, parsed.TargetX);
        Assert.Equal(4, parsed.TargetY);
        Assert.Equal(-8, parsed.TargetZ);
    }

    [Fact]
    public void DiegeticChronicleLedger_RecordsAndFormatsRecentEntries()
    {
        var ledger = new DiegeticChronicleLedger(capacity: 4);
        ledger.Record(100, "VOICE", "MineVoxelArea at (12,4,-8)");
        ledger.Record(200, "OCEAN", "Storm intensity 0.90");

        string sheet = ledger.FormatBroadsheet(2);
        Assert.Contains("CHRONICLE BROADSHEET", sheet);
        Assert.Contains("[T200:OCEAN]", sheet);
        Assert.Contains("[T100:VOICE]", sheet);
    }
}
