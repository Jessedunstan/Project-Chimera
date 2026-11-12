using System;
using System.Text.Json.Serialization;
using Chimera.Core.Voxels;

namespace Chimera.Core.Macro.Geology;

/// <summary>
/// Authoritative record representing a detected geological formation.
/// Contains exact world coordinates, vertical relief drop, water volumes, and structural cantilever overhang ratios.
/// Conforms to Law I (Pure C# Core) and Law V (Zero hardcoding).
/// </summary>
public sealed class GeologicalFormation
{
    [JsonPropertyName("id")]
    public int Id { get; init; }

    [JsonPropertyName("type")]
    [JsonConverter(typeof(JsonStringEnumConverter))]
    public FormationType Type { get; init; }

    [JsonPropertyName("subType")]
    public string SubType { get; init; } = string.Empty;

    [JsonPropertyName("worldX")]
    public int WorldX { get; init; }

    [JsonPropertyName("worldY")]
    public int WorldY { get; init; }

    [JsonPropertyName("worldZ")]
    public int WorldZ { get; init; }

    [JsonPropertyName("chunkX")]
    public int ChunkX { get; init; }

    [JsonPropertyName("chunkZ")]
    public int ChunkZ { get; init; }

    [JsonPropertyName("verticalReliefDrop")]
    public float VerticalReliefDrop { get; init; }

    [JsonPropertyName("waterVolume")]
    public float WaterVolume { get; init; }

    [JsonPropertyName("cantileverOverhangRatio")]
    public float CantileverOverhangRatio { get; init; }

    [JsonPropertyName("description")]
    public string Description { get; init; } = string.Empty;

    public override string ToString()
    {
        return $"[{Type}:{SubType}] at ({WorldX}, {WorldY}, {WorldZ}) | Relief: {VerticalReliefDrop:F1}m | Water: {WaterVolume:F0}m³ | Cantilever: {CantileverOverhangRatio:F2} | {Description}";
    }

    /// <summary>
    /// Converts this formation into a lightweight, unmanaged <see cref="LandmarkChunkEntry"/>
    /// for consumption by <see cref="VoxelChunkStreamer"/>.
    /// </summary>
    public LandmarkChunkEntry ToLandmarkEntry()
    {
        byte typeCode = Type switch
        {
            FormationType.Lake => 1,
            FormationType.Canyon => 2,
            FormationType.Spire => 3,
            FormationType.Aquifer => 4,
            FormationType.Cave => 5,
            _ => 0
        };

        int chunkY = (int)MathF.Floor((float)WorldY / 16.0f);
        return new LandmarkChunkEntry(ChunkX, ChunkZ, chunkY, VerticalReliefDrop, typeCode);
    }
}
