using System;
using System.Numerics;
using Chimera.Core.Physics.Hydrology;
using Xunit;

namespace Chimera.Tests;

public class OceanVesselAndAtmosphereTests
{
    [Fact]
    public void WoodenBoat_RidesStormWaves_WithDynamicPitchAndHeave()
    {
        var field = new SpectralOceanField();
        field.UpdateFromWeather(new Vector3(22f, 0f, 4f), 972f, 0.8f, 30f, 0.75f, 1.5f, 0.0f);

        var engine = new OceanVesselEngine();
        engine.SpawnVessel(OceanVesselKind.WoodenBoat, new Vector3(0f, 56f, 0f));

        float maxAbsPitch = 0f;
        float minY = float.MaxValue;
        float maxY = float.MinValue;
        for (int t = 0; t < 240; t++)
        {
            engine.StepMicroTick((ulong)t, field, 56f, throttleInput: 0.5f, steerInput: 0f, diveInput: 0f);
            maxAbsPitch = MathF.Max(maxAbsPitch, MathF.Abs(engine.State.PitchRad));
            minY = MathF.Min(minY, engine.State.Position.Y);
            maxY = MathF.Max(maxY, engine.State.Position.Y);
        }

        Assert.True(maxAbsPitch > 0.02f, $"Expected boat to pitch with storm swells, got {maxAbsPitch}");
        Assert.True(maxY - minY > 0.3f, $"Expected vertical wave heave > 0.3m, got {maxY - minY}");
    }

    [Fact]
    public void DwarvenBathyscaphe_ProtectsOccupantTo200m_AndBreachesPast650m()
    {
        var field = new SpectralOceanField();
        var engine = new OceanVesselEngine();
        engine.SpawnVessel(OceanVesselKind.DwarvenBathyscaphe, new Vector3(0f, 54f, 0f));
        engine.State.BallastDepthMeters = 200f;

        for (int t = 0; t < 600; t++)
        {
            engine.StepMicroTick((ulong)t, field, 56f, 0f, 0f, 0f);
        }

        Assert.True(engine.State.Position.Y < -100f);
        Assert.False(engine.State.IsHullBreached);
        Assert.True(engine.ProtectsOccupantFromPressure);

        // Push past 6.50 MPa crush limit (~650m)
        engine.State.Position = new Vector3(0f, 56f - 680f, 0f);
        engine.State.BallastDepthMeters = 680f;
        engine.StepMicroTick(601UL, field, 56f, 0f, 0f, 0f);
        Assert.True(engine.State.IsHullBreached);
        Assert.False(engine.ProtectsOccupantFromPressure);
    }

    [Fact]
    public void OceanVesselEngine_StepMicroTick_IsZeroAllocation()
    {
        var field = new SpectralOceanField();
        var engine = new OceanVesselEngine();
        engine.SpawnVessel(OceanVesselKind.DwarvenBathyscaphe, new Vector3(0f, 50f, 0f));

        // Warm JIT
        engine.StepMicroTick(1UL, field, 56f, 1f, 0.2f, 0.5f);

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int t = 0; t < 300; t++)
        {
            engine.StepMicroTick((ulong)(10 + t), field, 56f, 1f, 0.2f, 0.1f);
        }
        long alloc = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.Equal(0L, alloc);
    }
}
