using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Numerics;
using System.Text;
using Chimera.Core.Presentation;

namespace Chimera.Staging.AssetStudio.SplattingAvatar;

/// <summary>
/// Serializer for standard Blockbench (.bbmodel) JSON format.
/// Emits valid 3D micro-voxel elements with standard bone pivots:
/// - GripSocket (pinned for hero avatar hand holding)
/// - SheathSocket (pinned for scabbard/belt mount)
/// - PocketSocket (pinned for inventory stowage)
/// </summary>
public static class BlockbenchModelExporter
{
    public const string FormatVersion = "4.8";
    public const string ModelFormat = "generic_model";
    public const float BlockbenchUnitsPerMeter = 16.0f; // 1 meter = 16 Blockbench units

    public record SocketDefinition(string Name, Vector3 PivotMeters, Vector3 RotationDegrees);

    /// <summary>
    /// Serializes micro-voxel models into standard Blockbench .bbmodel JSON.
    /// </summary>
    public static string ExportToBbmodelJson(
        string itemKey,
        string displayName,
        ReadOnlySpan<ToolMicroVoxel> voxels,
        SocketDefinition gripSocket,
        SocketDefinition sheathSocket,
        SocketDefinition pocketSocket)
    {
        var sb = new StringBuilder(16384);
        var inv = CultureInfo.InvariantCulture;

        sb.AppendLine("{");
        sb.AppendLine("  \"meta\": {");
        sb.AppendLine($"    \"format_version\": \"{FormatVersion}\",");
        sb.AppendLine($"    \"model_format\": \"{ModelFormat}\",");
        sb.AppendLine("    \"box_uv\": false");
        sb.AppendLine("  },");
        sb.AppendLine($"  \"name\": \"{EscapeJson(displayName)}\",");
        sb.AppendLine($"  \"geometry_name\": \"{EscapeJson(itemKey)}\",");
        sb.AppendLine("  \"visible_box\": [16, 16, 16],");
        sb.AppendLine("  \"resolution\": { \"width\": 64, \"height\": 64 },");

        // Elements array
        sb.AppendLine("  \"elements\": [");
        var elementUuids = new List<string>(voxels.Length);

        for (int i = 0; i < voxels.Length; i++)
        {
            ref readonly var v = ref voxels[i];
            string uuid = GenerateDeterministicUuid(itemKey, i);
            elementUuids.Add(uuid);

            // Convert meters to Blockbench units
            Vector3 minMeters = v.LocalPosition - (v.Size * 0.5f);
            Vector3 maxMeters = v.LocalPosition + (v.Size * 0.5f);

            Vector3 from = minMeters * BlockbenchUnitsPerMeter;
            Vector3 to = maxMeters * BlockbenchUnitsPerMeter;
            Vector3 origin = v.LocalPosition * BlockbenchUnitsPerMeter;

            byte r = (byte)((v.ColorRgba >> 16) & 0xFF);
            byte g = (byte)((v.ColorRgba >> 8) & 0xFF);
            byte b = (byte)(v.ColorRgba & 0xFF);
            string colorHex = $"#{r:X2}{g:X2}{b:X2}"; // #RRGGBB hex

            sb.AppendLine("    {");
            sb.AppendLine($"      \"name\": \"voxel_{i}\",");
            sb.AppendLine("      \"box_uv\": false,");
            sb.AppendLine($"      \"from\": [{from.X.ToString("F3", inv)}, {from.Y.ToString("F3", inv)}, {from.Z.ToString("F3", inv)}],");
            sb.AppendLine($"      \"to\": [{to.X.ToString("F3", inv)}, {to.Y.ToString("F3", inv)}, {to.Z.ToString("F3", inv)}],");
            sb.AppendLine($"      \"origin\": [{origin.X.ToString("F3", inv)}, {origin.Y.ToString("F3", inv)}, {origin.Z.ToString("F3", inv)}],");
            sb.AppendLine($"      \"color\": \"{colorHex}\",");
            sb.AppendLine("      \"faces\": {");
            sb.AppendLine("        \"north\": { \"uv\": [0, 0, 1, 1], \"texture\": null },");
            sb.AppendLine("        \"east\": { \"uv\": [0, 0, 1, 1], \"texture\": null },");
            sb.AppendLine("        \"south\": { \"uv\": [0, 0, 1, 1], \"texture\": null },");
            sb.AppendLine("        \"west\": { \"uv\": [0, 0, 1, 1], \"texture\": null },");
            sb.AppendLine("        \"up\": { \"uv\": [0, 0, 1, 1], \"texture\": null },");
            sb.AppendLine("        \"down\": { \"uv\": [0, 0, 1, 1], \"texture\": null }");
            sb.AppendLine("      },");
            sb.AppendLine($"      \"uuid\": \"{uuid}\"");
            sb.Append("    }");
            if (i < voxels.Length - 1) sb.AppendLine(",");
            else sb.AppendLine();
        }
        sb.AppendLine("  ],");

        // Outliner hierarchy with standard bone sockets
        sb.AppendLine("  \"outliner\": [");

        // GripSocket (contains all geometry elements as children)
        Vector3 gripPivot = gripSocket.PivotMeters * BlockbenchUnitsPerMeter;
        string gripUuid = GenerateDeterministicUuid(itemKey, 10001);
        sb.AppendLine("    {");
        sb.AppendLine($"      \"name\": \"{gripSocket.Name}\",");
        sb.AppendLine($"      \"origin\": [{gripPivot.X.ToString("F3", inv)}, {gripPivot.Y.ToString("F3", inv)}, {gripPivot.Z.ToString("F3", inv)}],");
        sb.AppendLine($"      \"rotation\": [{gripSocket.RotationDegrees.X.ToString("F3", inv)}, {gripSocket.RotationDegrees.Y.ToString("F3", inv)}, {gripSocket.RotationDegrees.Z.ToString("F3", inv)}],");
        sb.AppendLine($"      \"uuid\": \"{gripUuid}\",");
        sb.AppendLine("      \"children\": [");
        for (int c = 0; c < elementUuids.Count; c++)
        {
            sb.Append($"        \"{elementUuids[c]}\"");
            if (c < elementUuids.Count - 1) sb.AppendLine(",");
            else sb.AppendLine();
        }
        sb.AppendLine("      ]");
        sb.AppendLine("    },");

        // SheathSocket
        Vector3 sheathPivot = sheathSocket.PivotMeters * BlockbenchUnitsPerMeter;
        string sheathUuid = GenerateDeterministicUuid(itemKey, 10002);
        sb.AppendLine("    {");
        sb.AppendLine($"      \"name\": \"{sheathSocket.Name}\",");
        sb.AppendLine($"      \"origin\": [{sheathPivot.X.ToString("F3", inv)}, {sheathPivot.Y.ToString("F3", inv)}, {sheathPivot.Z.ToString("F3", inv)}],");
        sb.AppendLine($"      \"rotation\": [{sheathSocket.RotationDegrees.X.ToString("F3", inv)}, {sheathSocket.RotationDegrees.Y.ToString("F3", inv)}, {sheathSocket.RotationDegrees.Z.ToString("F3", inv)}],");
        sb.AppendLine($"      \"uuid\": \"{sheathUuid}\",");
        sb.AppendLine("      \"children\": []");
        sb.AppendLine("    },");

        // PocketSocket
        Vector3 pocketPivot = pocketSocket.PivotMeters * BlockbenchUnitsPerMeter;
        string pocketUuid = GenerateDeterministicUuid(itemKey, 10003);
        sb.AppendLine("    {");
        sb.AppendLine($"      \"name\": \"{pocketSocket.Name}\",");
        sb.AppendLine($"      \"origin\": [{pocketPivot.X.ToString("F3", inv)}, {pocketPivot.Y.ToString("F3", inv)}, {pocketPivot.Z.ToString("F3", inv)}],");
        sb.AppendLine($"      \"rotation\": [{pocketSocket.RotationDegrees.X.ToString("F3", inv)}, {pocketSocket.RotationDegrees.Y.ToString("F3", inv)}, {pocketSocket.RotationDegrees.Z.ToString("F3", inv)}],");
        sb.AppendLine($"      \"uuid\": \"{pocketUuid}\",");
        sb.AppendLine("      \"children\": []");
        sb.AppendLine("    }");

        sb.AppendLine("  ]");
        sb.AppendLine("}");

        return sb.ToString();
    }

    /// <summary>
    /// Writes the Blockbench .bbmodel file to disk.
    /// </summary>
    public static void SaveToFile(
        string filePath,
        string itemKey,
        string displayName,
        ReadOnlySpan<ToolMicroVoxel> voxels,
        SocketDefinition gripSocket,
        SocketDefinition sheathSocket,
        SocketDefinition pocketSocket)
    {
        string dir = Path.GetDirectoryName(filePath)!;
        if (!Directory.Exists(dir))
            Directory.CreateDirectory(dir);

        string json = ExportToBbmodelJson(itemKey, displayName, voxels, gripSocket, sheathSocket, pocketSocket);
        for (int attempt = 0; attempt < 5; attempt++)
        {
            try
            {
                File.WriteAllText(filePath, json, Encoding.UTF8);
                break;
            }
            catch (IOException) when (attempt < 4)
            {
                System.Threading.Thread.Sleep(50);
            }
        }
    }

    private static string GenerateDeterministicUuid(string key, int index)
    {
        // FNV-1a 32-bit hash. string.GetHashCode is randomized per process in .NET,
        // so it gave different UUIDs (and dirty tracked .bbmodel files) on every test run.
        uint hash1 = 2166136261u;
        foreach (char c in key)
        {
            hash1 = (hash1 ^ c) * 16777619u;
        }
        uint hash2 = (uint)index;
        return $"{hash1:x8}-{hash2:x4}-4bb0-8000-{(hash1 ^ hash2):x12}";
    }

    private static string EscapeJson(string str) =>
        str.Replace("\\", "\\\\").Replace("\"", "\\\"");
}
