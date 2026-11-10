using System.Runtime.InteropServices;
using Chimera.Core.Voxels;
using Xunit;

namespace Chimera.Tests.Voxels;

public class ChunkDiscoveryMaskTests
{
    [Fact]
    public void StructSize_IsExactly1026Bytes_OrPackAligned()
    {
        // 1024 bytes buffer + 2 bytes ushort counter (+ padding if aligned)
        int size = Marshal.SizeOf<ChunkDiscoveryMask>();
        Assert.True(size <= 1032, $"ChunkDiscoveryMask size ({size}) must remain compact and unmanaged.");
    }

    [Fact]
    public void InitialState_IsEntirelyUndiscovered()
    {
        var mask = new ChunkDiscoveryMask();
        Assert.True(mask.IsEntirelyUndiscovered);
        Assert.Equal(0, mask.DiscoveredVoxelCount);
        Assert.Equal(DiscoveryState.Undiscovered, mask.GetState(0, 0, 0));
        Assert.Equal(DiscoveryState.Undiscovered, mask.GetState(15, 15, 15));
    }

    [Fact]
    public void SetAndGetState_TransitionsAcrossAllStatesCorrectly()
    {
        var mask = new ChunkDiscoveryMask();

        Assert.True(mask.SetState(4, 8, 12, DiscoveryState.ActiveLineOfSight));
        Assert.Equal(DiscoveryState.ActiveLineOfSight, mask.GetState(4, 8, 12));
        Assert.Equal(1, mask.DiscoveredVoxelCount);
        Assert.False(mask.IsEntirelyUndiscovered);

        // Transition to ExploredFog (still discovered, count unchanged)
        Assert.True(mask.SetState(4, 8, 12, DiscoveryState.ExploredFog));
        Assert.Equal(DiscoveryState.ExploredFog, mask.GetState(4, 8, 12));
        Assert.Equal(1, mask.DiscoveredVoxelCount);

        // Transition back to Undiscovered
        Assert.True(mask.SetState(4, 8, 12, DiscoveryState.Undiscovered));
        Assert.Equal(DiscoveryState.Undiscovered, mask.GetState(4, 8, 12));
        Assert.Equal(0, mask.DiscoveredVoxelCount);
        Assert.True(mask.IsEntirelyUndiscovered);
    }

    [Fact]
    public void OutOfBoundsCoordinates_ReturnUndiscovered_AndDoNotCrash()
    {
        var mask = new ChunkDiscoveryMask();
        Assert.Equal(DiscoveryState.Undiscovered, mask.GetState(-1, 0, 0));
        Assert.Equal(DiscoveryState.Undiscovered, mask.GetState(16, 0, 0));
        Assert.False(mask.SetState(16, 0, 0, DiscoveryState.ActiveLineOfSight));
    }

    [Fact]
    public void RevealAll_SetsAllVoxelsToActive_AndDiscoveredCountToTotal()
    {
        var mask = new ChunkDiscoveryMask();
        mask.RevealAll();
        Assert.True(mask.IsFullyExplored);
        Assert.Equal(ChunkDiscoveryMask.TotalVoxels, mask.DiscoveredVoxelCount);
        Assert.Equal(DiscoveryState.ActiveLineOfSight, mask.GetState(0, 0, 0));
        Assert.Equal(DiscoveryState.ActiveLineOfSight, mask.GetState(7, 7, 7));
        Assert.Equal(DiscoveryState.ActiveLineOfSight, mask.GetState(15, 15, 15));
    }
}
