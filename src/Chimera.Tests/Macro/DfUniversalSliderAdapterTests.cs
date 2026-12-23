using System;
using Chimera.Core.Macro.Hydrology;
using Chimera.Core.Macro.Sliders;
using Xunit;

namespace Chimera.Tests.Macro;

public sealed class DfUniversalSliderAdapterTests
{
    [Fact]
    public void SetSlider_ClampsValuesAndRejectsUnknownIds()
    {
        var adapter = new DfUniversalSliderAdapter();

        Assert.True(adapter.SetSlider(DfSliderDefinitions.AquiferPermeabilitySliderId, 1.4f));
        Assert.Equal(1.0f, adapter.AquiferPermeability, 4);

        Assert.True(adapter.SetSlider(DfSliderDefinitions.HydrologyFlowRateSliderId, -0.25f));
        Assert.Equal(0.0f, adapter.HydrologyFlowRate, 4);

        Assert.False(adapter.SetSlider(65000, 0.5f));
    }

    [Fact]
    public void SynchronizeHydrology_AndEffectiveMultipliers_ScaleContinuouslyWithZeroAlloc()
    {
        var adapter = new DfUniversalSliderAdapter();
        var hydrology = new DfSubterraneanHydrologyEngine(8, 8, 8);

        adapter.SetSlider(DfSliderDefinitions.AquiferPermeabilitySliderId, 0.8f);
        adapter.SetSlider(DfSliderDefinitions.HydrologyFlowRateSliderId, 0.6f);
        adapter.SetSlider(DfSliderDefinitions.GeothermalGradientSliderId, 1.0f);
        adapter.SetSlider(DfSliderDefinitions.MetalTensileMultiplierSliderId, 0.0f);

        adapter.SynchronizeHydrology(hydrology);

        Assert.Equal(2.4f, hydrology.PermeabilityMultiplier, 3);
        Assert.Equal(1.3f, hydrology.FlowRateMultiplier, 3);
        Assert.Equal(30.0f, adapter.GetEffectiveGeothermalGradient(15.0f), 3);
        Assert.Equal(0.5f, adapter.GetEffectiveTensileMultiplier(), 3);

        // Steady-state zero-allocation check
        GC.Collect();
        GC.WaitForPendingFinalizers();
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1000; i++)
        {
            adapter.SynchronizeHydrology(hydrology);
            _ = adapter.GetEffectiveGeothermalGradient(15.0f);
            _ = adapter.GetEffectiveTensileMultiplier();
        }
        long after = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0, after - before);
    }
}
