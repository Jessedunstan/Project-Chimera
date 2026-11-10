using System.Runtime.InteropServices;

namespace Chimera.Staging.CavernFlora;

/// <summary>
/// Unmanaged 16-byte harvest result from a mature Plump Helmet crop.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public readonly struct HarvestYield
{
    public readonly uint PlumpHelmets;
    public readonly uint Spores;
    public readonly uint MicroNutrients;
    public readonly bool Success;

    public HarvestYield(uint plumpHelmets, uint spores, uint microNutrients, bool success = true)
    {
        PlumpHelmets = plumpHelmets;
        Spores = spores;
        MicroNutrients = microNutrients;
        Success = success;
    }

    public static HarvestYield Failed => new(0, 0, 0, false);
}

/// <summary>
/// Unmanaged 16-byte foraging result from a giant Tower Cap spore canopy.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public readonly struct CanopyYield
{
    public readonly uint ForagedCaps;
    public readonly uint TreeSpores;
    public readonly uint BioluminescentDust;
    public readonly bool Success;

    public CanopyYield(uint foragedCaps, uint treeSpores, uint bioluminescentDust, bool success = true)
    {
        ForagedCaps = foragedCaps;
        TreeSpores = treeSpores;
        BioluminescentDust = bioluminescentDust;
        Success = success;
    }

    public static CanopyYield Failed => new(0, 0, 0, false);
}
