using System.Text.Json.Serialization;

namespace Chimera.Cartographer;

/// <summary>
/// Authoritative record representing a detected geological formation.
/// Contains exact world coordinates, vertical relief drop, water volumes, and structural cantilever overhang ratios.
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
}
