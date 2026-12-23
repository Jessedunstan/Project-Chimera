using System.Numerics;
using Chimera.Core.Macro.Minecarts;
using Xunit;

namespace Chimera.Tests.Macro;

public sealed class DynamicTrackConnectionTests
{
    [Fact]
    public void ResolveAndAddTrack_DetectsElevatedNeighborAsSlopeAndComputesContinuousElevation()
    {
        var engine = new MinecartRailPhysicsEngine();
        engine.AddTrack(RailTrackPiece.CreateStandard(0, 0, 0, TrackDirection.EastWest));
        engine.AddTrack(RailTrackPiece.CreateStandard(2, 1, 0, TrackDirection.EastWest));

        var resolved = engine.ResolveAndAddTrack(1, 0, 0);
        Assert.Equal(DfTrackType.SlopeDownWest, resolved);

        int cartId = engine.RegisterCart(new Vector3(1.5f, 0.2f, 0.5f));
        float yMid = engine.EvaluateCartElevation(cartId, out var normal);

        Assert.Equal(0.5f, yMid, 3);
        Assert.True(normal.Y > 0.6f);
        Assert.True(normal.X < -0.6f);
    }
}
