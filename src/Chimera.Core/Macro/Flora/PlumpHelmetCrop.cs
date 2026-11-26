using System.Runtime.InteropServices;
using Chimera.Core.Voxels;

namespace Chimera.Core.Macro.Flora;

/// <summary>
/// Unmanaged 32-byte cache-line friendly struct tracking a single Plump Helmet crop instance.
/// 0-byte steady-state heap allocation.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct PlumpHelmetCrop
{
    public int WorldX;
    public int WorldY;
    public int WorldZ;

    public FungalGrowthStage Stage;
    public float GrowthProgress;      // 0.0f to 1.0f
    public float MoistureMultiplier;  // Derived from underlying MudSiltDepth
    public float AlluvialFertilityMultiplier; // 1.0f base, up to 3.5f on river alluvium
    public uint SporesYield;
    public uint SpawnYield;

    public byte IsActive;             // 1 if active, 0 if empty
    public byte IsWild;               // 1 if naturally spawned, 0 if cultivated
    private ushort _padding;

    public bool Active => IsActive != 0;
    public bool Wild => IsWild != 0;

    public static PlumpHelmetCrop Create(int x, int y, int z, float initialProgress = 0.0f, bool isWild = false)
    {
        var stage = initialProgress switch
        {
            < 0.25f => FungalGrowthStage.Spores,
            < 0.50f => FungalGrowthStage.Sprout,
            < 0.90f => FungalGrowthStage.Stalk,
            _ => FungalGrowthStage.Mature
        };

        return new PlumpHelmetCrop
        {
            WorldX = x,
            WorldY = y,
            WorldZ = z,
            Stage = stage,
            GrowthProgress = initialProgress,
            MoistureMultiplier = 1.0f,
            AlluvialFertilityMultiplier = 1.0f,
            SporesYield = 1,
            SpawnYield = 1,
            IsActive = 1,
            IsWild = (byte)(isWild ? 1 : 0),
            _padding = 0
        };
    }
}
