using Chimera.Core.MathEngine;
using Xunit;

namespace Chimera.Tests;

public class SliderBankCapacityTests
{
    [Fact]
    public void EveryRegisteredSlider_HasASlotInTheBank_AndReadsItsDefault()
    {
        var bank = new ContinuousParameterBank();
        foreach (SliderDefinition def in ContinuousParameterBank.AllDefinitions)
        {
            Assert.True((ushort)def.Id < ContinuousParameterBank.Capacity,
                $"Slider {def.Name} has id {(ushort)def.Id}, at or above the bank capacity {ContinuousParameterBank.Capacity}: it would always read 0. Raise MaxSliderCapacity.");
            Assert.Equal(def.DefaultValue, bank.GetSliderValue(def.Id));
        }
    }
}
