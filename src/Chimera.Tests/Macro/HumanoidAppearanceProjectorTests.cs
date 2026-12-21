using Chimera.Core.Macro.Anatomy;
using Xunit;

namespace Chimera.Tests.Macro;

public sealed class HumanoidAppearanceProjectorTests
{
    [Theory]
    [InlineData(HumanoidRace.Human, BiologicalSex.Male)]
    [InlineData(HumanoidRace.Human, BiologicalSex.Female)]
    [InlineData(HumanoidRace.Elf, BiologicalSex.Male)]
    [InlineData(HumanoidRace.Elf, BiologicalSex.Female)]
    [InlineData(HumanoidRace.Dwarf, BiologicalSex.Male)]
    [InlineData(HumanoidRace.Dwarf, BiologicalSex.Female)]
    [InlineData(HumanoidRace.Goblin, BiologicalSex.Male)]
    [InlineData(HumanoidRace.Giant, BiologicalSex.Female)]
    public void ProjectFromSeed_IsDeterministic_AndRespectsRaceBounds(HumanoidRace race, BiologicalSex sex)
    {
        var a = HumanoidAppearanceProjector.ProjectFromSeed(3249654UL, 987654321UL, race, sex);
        var b = HumanoidAppearanceProjector.ProjectFromSeed(3249654UL, 987654321UL, race, sex);

        Assert.Equal(a, b);
        Assert.Equal(race, a.Race);
        Assert.Equal(sex, a.Sex);
        Assert.InRange(a.HeightMeters, 0.9f, 3.6f);
        if (race == HumanoidRace.Elf) Assert.True(a.EarPoint >= 0.45f);
        if (race == HumanoidRace.Dwarf) Assert.True(a.HeightMeters < 1.55f);
        if (race == HumanoidRace.Giant) Assert.True(a.HeightMeters >= 2.60f);
    }
}
