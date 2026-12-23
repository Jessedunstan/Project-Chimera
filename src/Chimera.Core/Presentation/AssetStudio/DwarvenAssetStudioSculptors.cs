using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Text;
using Chimera.Core.Macro.Materials;

namespace Chimera.Core.Presentation.AssetStudio;

/// <summary>
/// Unmanaged telemetry snapshot for the graduated AssetStudio & ContinuousVoxelSliders state.
/// Blittable, 0-byte GC.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct GraduatedAssetStudioState
{
    public ulong MicroTick;
    public int ActiveAssetIndex;
    public int ActiveAssetVoxelCount;
    public float ActiveAssetMassKg;
    public float ActiveAssetSharpness;
    public float ActiveTurntableYawRad;
    public float UnderfootMoisture01;
    public float UnderfootTurf01;
    public float UnderfootGravel01;
    public float UnderfootSinkageMeters;
    public float StrikerDullingMultiplier;
    public float HydrologyFluidDepth01;
    public int HydrologyScourEvents;
    public int PocketStoredItems;
    public float PocketFlapRatio01;
    public int ActiveSeveredGibCount;
    public int FracturedTeethCount;
    public float IkMidJointX;
    public float IkMidJointY;
    public float IkMidJointZ;
}

/// <summary>
/// Shared micro-voxel primitive helpers for Dwarven weapons, tools, and relics.
/// </summary>
internal static class DwarvenSculptingPrimitives
{
    public static void AddOctagonalRing(
        List<ToolMicroVoxel> voxels,
        float y,
        float radius,
        float height,
        uint color,
        MaterialId mat,
        bool isGrip = false)
    {
        byte flags = isGrip ? (byte)0x04 : (byte)0x00;
        voxels.Add(new ToolMicroVoxel(new Vector3(0, y, radius * 0.75f), new Vector3(radius * 0.85f, height, radius * 0.50f), color, mat, flags));
        voxels.Add(new ToolMicroVoxel(new Vector3(0, y, -radius * 0.75f), new Vector3(radius * 0.85f, height, radius * 0.50f), color, mat, flags));
        voxels.Add(new ToolMicroVoxel(new Vector3(radius * 0.75f, y, 0), new Vector3(radius * 0.50f, height, radius * 0.85f), color, mat, flags));
        voxels.Add(new ToolMicroVoxel(new Vector3(-radius * 0.75f, y, 0), new Vector3(radius * 0.50f, height, radius * 0.85f), color, mat, flags));
        voxels.Add(new ToolMicroVoxel(new Vector3(0, y, 0), new Vector3(radius * 1.1f, height, radius * 1.1f), color, mat, flags));
    }

    public static void AddPommelAndHaftWithLangets(
        List<ToolMicroVoxel> voxels,
        float microStep,
        float collarRadiusMult,
        uint steelHighlight,
        uint steelEdge,
        uint steelBevel,
        uint steelMidTone,
        uint steelFacet,
        uint steelBody,
        uint goldGlow,
        uint goldHighlight,
        uint goldMid,
        uint bronzeHighlight,
        uint bronzeCap,
        uint bronzeShadow,
        uint woodGrainDark,
        uint woodBody,
        uint woodHighlight,
        uint leatherBase,
        uint leatherBand,
        uint leatherStitch,
        out float collarBaseY)
    {
        voxels.Add(new ToolMicroVoxel(new Vector3(0, -0.038f, 0), new Vector3(microStep * 1.5f, microStep * 2.0f, microStep * 1.5f), steelHighlight, MaterialId.MetalSteel, 0x01));
        voxels.Add(new ToolMicroVoxel(new Vector3(0, -0.030f, 0), new Vector3(microStep * 2.5f, microStep * 2.0f, microStep * 2.5f), steelEdge, MaterialId.MetalSteel));
        voxels.Add(new ToolMicroVoxel(new Vector3(0, -0.022f, 0), new Vector3(microStep * 4.0f, microStep * 2.0f, microStep * 4.0f), steelBevel, MaterialId.MetalSteel));

        for (int py = 0; py < 4; py++)
        {
            float y = -0.018f + py * microStep;
            float r = (5.5f - py * 0.5f) * microStep;
            AddOctagonalRing(voxels, y, r, microStep, py == 1 ? bronzeHighlight : (py == 0 ? bronzeShadow : bronzeCap), MaterialId.MetalBronze);
        }

        const float haftRadius = 0.0115f;
        const int totalHaftSlices = 74;
        const float haftStartY = -0.002f;

        for (int s = 0; s < totalHaftSlices; s++)
        {
            float y = haftStartY + s * microStep;
            bool isGripZone = s >= 4 && s <= 42;
            bool isUpperShaft = s > 42;

            if (isGripZone)
            {
                int cycle = (s - 4) % 8;
                uint wrapColor = (cycle == 0 || cycle == 4) ? leatherStitch : ((cycle == 1 || cycle == 3 || cycle == 5 || cycle == 7) ? leatherBand : leatherBase);
                AddOctagonalRing(voxels, y, haftRadius * 1.08f, microStep, wrapColor, MaterialId.WoodOak, isGrip: true);
            }
            else if (isUpperShaft && s <= 66)
            {
                AddOctagonalRing(voxels, y, haftRadius, microStep, (s % 3 == 0) ? woodGrainDark : ((s % 3 == 1) ? woodBody : woodHighlight), MaterialId.WoodOak);
                bool hasRivet = (s == 46 || s == 54 || s == 62);
                uint langetCol = hasRivet ? goldHighlight : ((s % 2 == 0) ? steelMidTone : steelFacet);

                voxels.Add(new ToolMicroVoxel(new Vector3(haftRadius + microStep * 0.5f, y, 0), new Vector3(microStep, microStep, microStep * 2.0f), langetCol, MaterialId.MetalSteel));
                voxels.Add(new ToolMicroVoxel(new Vector3(-haftRadius - microStep * 0.5f, y, 0), new Vector3(microStep, microStep, microStep * 2.0f), langetCol, MaterialId.MetalSteel));
            }
            else
            {
                AddOctagonalRing(voxels, y, haftRadius, microStep, (s % 3 == 0) ? woodGrainDark : ((s % 3 == 1) ? woodBody : woodHighlight), MaterialId.WoodOak);
            }
        }

        collarBaseY = haftStartY + totalHaftSlices * microStep;
        float collarRadius = haftRadius * collarRadiusMult;

        AddOctagonalRing(voxels, collarBaseY, collarRadius * 1.05f, microStep, goldMid, MaterialId.MetalBronze);
        AddOctagonalRing(voxels, collarBaseY + microStep, collarRadius * 1.05f, microStep, goldHighlight, MaterialId.MetalBronze);

        for (int cy = 2; cy < 10; cy++)
        {
            float y = collarBaseY + cy * microStep;
            bool isRuneRow = (cy >= 4 && cy <= 7);

            for (int dx = -2; dx <= 2; dx++)
            {
                for (int dz = -3; dz <= 3; dz++)
                {
                    if (Math.Abs(dx) <= 1 && Math.Abs(dz) <= 1 && cy < 8) continue;
                    Vector3 pos = new Vector3(dx * microStep * 1.6f, y, dz * microStep * 1.6f);
                    Vector3 size = new Vector3(microStep * 1.6f, microStep, microStep * 1.6f);

                    bool isOuterFace = Math.Abs(dx) == 2;
                    uint col;
                    if (isOuterFace && isRuneRow && (cy == 4 || cy == 7 || dz == 0))
                        col = goldGlow;
                    else if (Math.Abs(dx) == 2 && Math.Abs(dz) == 3)
                        col = steelBevel;
                    else
                        col = (cy % 2 == 0) ? steelMidTone : steelBody;

                    voxels.Add(new ToolMicroVoxel(pos, size, col, MaterialId.MetalSteel));
                }
            }
        }

        AddOctagonalRing(voxels, collarBaseY + 10 * microStep, collarRadius * 1.05f, microStep, goldHighlight, MaterialId.MetalBronze);
        AddOctagonalRing(voxels, collarBaseY + 11 * microStep, collarRadius * 1.05f, microStep, goldMid, MaterialId.MetalBronze);
        voxels.Add(new ToolMicroVoxel(new Vector3(0, collarBaseY + 12 * microStep, 0), new Vector3(microStep * 3.0f, microStep * 1.5f, microStep * 3.0f), steelHighlight, MaterialId.MetalSteel));
    }
}

/// <summary>
/// Serializer for standard Blockbench (.bbmodel) JSON format with GripSocket, SheathSocket, and PocketSocket.
/// </summary>
public static class BlockbenchModelExporter
{
    public const string FormatVersion = "4.8";
    public const string ModelFormat = "generic_model";
    public const float BlockbenchUnitsPerMeter = 16.0f;

    public record SocketDefinition(string Name, Vector3 PivotMeters, Vector3 RotationDegrees);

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

        sb.AppendLine("  \"elements\": [");
        var elementUuids = new List<string>(voxels.Length);

        for (int i = 0; i < voxels.Length; i++)
        {
            ref readonly var v = ref voxels[i];
            string uuid = GenerateDeterministicUuid(itemKey, i);
            elementUuids.Add(uuid);

            Vector3 minMeters = v.LocalPosition - (v.Size * 0.5f);
            Vector3 maxMeters = v.LocalPosition + (v.Size * 0.5f);

            Vector3 from = minMeters * BlockbenchUnitsPerMeter;
            Vector3 to = maxMeters * BlockbenchUnitsPerMeter;
            Vector3 origin = v.LocalPosition * BlockbenchUnitsPerMeter;

            byte r = (byte)((v.ColorRgba >> 16) & 0xFF);
            byte g = (byte)((v.ColorRgba >> 8) & 0xFF);
            byte b = (byte)(v.ColorRgba & 0xFF);
            string colorHex = $"#{r:X2}{g:X2}{b:X2}";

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
            sb.AppendLine(i < voxels.Length - 1 ? "," : string.Empty);
        }
        sb.AppendLine("  ],");

        sb.AppendLine("  \"outliner\": [");
        AppendSocketJson(sb, inv, gripSocket, GenerateDeterministicUuid(itemKey, 10001), elementUuids, trailingComma: true);
        AppendSocketJson(sb, inv, sheathSocket, GenerateDeterministicUuid(itemKey, 10002), null, trailingComma: true);
        AppendSocketJson(sb, inv, pocketSocket, GenerateDeterministicUuid(itemKey, 10003), null, trailingComma: false);
        sb.AppendLine("  ]");
        sb.AppendLine("}");

        return sb.ToString();
    }

    private static void AppendSocketJson(
        StringBuilder sb,
        CultureInfo inv,
        SocketDefinition socket,
        string uuid,
        List<string>? children,
        bool trailingComma)
    {
        Vector3 pivot = socket.PivotMeters * BlockbenchUnitsPerMeter;
        sb.AppendLine("    {");
        sb.AppendLine($"      \"name\": \"{socket.Name}\",");
        sb.AppendLine($"      \"origin\": [{pivot.X.ToString("F3", inv)}, {pivot.Y.ToString("F3", inv)}, {pivot.Z.ToString("F3", inv)}],");
        sb.AppendLine($"      \"rotation\": [{socket.RotationDegrees.X.ToString("F3", inv)}, {socket.RotationDegrees.Y.ToString("F3", inv)}, {socket.RotationDegrees.Z.ToString("F3", inv)}],");
        sb.AppendLine($"      \"uuid\": \"{uuid}\",");
        if (children != null && children.Count > 0)
        {
            sb.AppendLine("      \"children\": [");
            for (int c = 0; c < children.Count; c++)
            {
                sb.Append($"        \"{children[c]}\"");
                sb.AppendLine(c < children.Count - 1 ? "," : string.Empty);
            }
            sb.AppendLine("      ]");
        }
        else
        {
            sb.AppendLine("      \"children\": []");
        }
        sb.AppendLine(trailingComma ? "    }," : "    }");
    }

    public static void SaveToFile(
        string filePath,
        string itemKey,
        string displayName,
        ReadOnlySpan<ToolMicroVoxel> voxels,
        SocketDefinition gripSocket,
        SocketDefinition sheathSocket,
        SocketDefinition pocketSocket)
    {
        string? dir = Path.GetDirectoryName(filePath);
        if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
            Directory.CreateDirectory(dir);

        string json = ExportToBbmodelJson(itemKey, displayName, voxels, gripSocket, sheathSocket, pocketSocket);
        File.WriteAllText(filePath, json, Encoding.UTF8);
    }

    private static string GenerateDeterministicUuid(string key, int index)
    {
        uint hash1 = 2166136261u;
        foreach (char c in key)
            hash1 = (hash1 ^ c) * 16777619u;
        uint hash2 = (uint)index;
        return $"{hash1:x8}-{hash2:x4}-4bb0-8000-{(hash1 ^ hash2):x12}";
    }

    private static string EscapeJson(string str) =>
        str.Replace("\\", "\\\\").Replace("\"", "\\\"");
}

public static class DwarvenPickaxeSculptor
{
    public const uint SteelBody = 0xFF1C222B;
    public const uint SteelMidTone = 0xFF2D3746;
    public const uint SteelFacet = 0xFF47566E;
    public const uint SteelBevel = 0xFF768CA8;
    public const uint SteelEdge = 0xFFB6CEE4;
    public const uint SteelHighlight = 0xFFEBF4FC;
    public const uint SteelShadow = 0xFF12161C;

    public const uint GoldGlow = 0xFFFFF275;
    public const uint GoldHighlight = 0xFFFFD700;
    public const uint GoldMid = 0xFFD49B1E;
    public const uint BronzeCap = 0xFFB87333;
    public const uint BronzeHighlight = 0xFFE29B4A;
    public const uint BronzeShadow = 0xFF6E3E10;

    public const uint WoodGrainDark = 0xFF1E130B;
    public const uint WoodBody = 0xFF352214;
    public const uint WoodHighlight = 0xFF543722;

    public const uint LeatherBase = 0xFF2B180C;
    public const uint LeatherBand = 0xFF522E17;
    public const uint LeatherStitch = 0xFFA66436;

    public static ToolMicroVoxel[] BuildMasterDwarvenPickaxe(float sharpeningLevel = 1.0f)
    {
        sharpeningLevel = Math.Clamp(sharpeningLevel, 0.0f, 1.0f);
        var voxels = new List<ToolMicroVoxel>(2048);
        const float microStep = 0.0042f;

        DwarvenSculptingPrimitives.AddPommelAndHaftWithLangets(
            voxels, microStep, 1.75f,
            SteelHighlight, SteelEdge, SteelBevel, SteelMidTone, SteelFacet, SteelBody,
            GoldGlow, GoldHighlight, GoldMid, BronzeHighlight, BronzeCap, BronzeShadow,
            WoodGrainDark, WoodBody, WoodHighlight, LeatherBase, LeatherBand, LeatherStitch,
            out float collarBaseY);

        const int beakSegments = 32;
        float headCenterY = collarBaseY + 6 * microStep;

        for (int i = 0; i < beakSegments; i++)
        {
            float t = (float)i / beakSegments;
            float z = -0.025f - i * (0.195f / beakSegments);
            float y = headCenterY - MathF.Pow(t, 1.65f) * 0.075f;

            float baseWidth = 0.024f;
            float tipWidth = 0.0035f * (1.0f - sharpeningLevel * 0.35f);
            float width = MathF.Max(tipWidth, baseWidth * (1.0f - t * 0.88f));
            float height = MathF.Max(tipWidth * 1.4f, baseWidth * 1.25f * (1.0f - t * 0.82f));

            bool isSpineRune = (i >= 4 && i <= 18 && (i % 3 != 0));
            uint spineColor = isSpineRune ? GoldGlow : ((i == beakSegments - 1) ? SteelHighlight : SteelBevel);

            voxels.Add(new ToolMicroVoxel(
                new Vector3(0, y + height * 0.35f, z),
                new Vector3(width * 0.65f, height * 0.45f, microStep * 1.25f),
                spineColor,
                MaterialId.MetalSteel,
                i >= beakSegments - 2 ? (byte)0x01 : (byte)0x00));

            if (width > 0.006f)
            {
                voxels.Add(new ToolMicroVoxel(new Vector3(width * 0.35f, y + height * 0.20f, z), new Vector3(width * 0.45f, height * 0.50f, microStep * 1.25f), SteelFacet, MaterialId.MetalSteel));
                voxels.Add(new ToolMicroVoxel(new Vector3(-width * 0.35f, y + height * 0.20f, z), new Vector3(width * 0.45f, height * 0.50f, microStep * 1.25f), SteelFacet, MaterialId.MetalSteel));
            }

            voxels.Add(new ToolMicroVoxel(new Vector3(0, y, z), new Vector3(width * 0.90f, height * 0.55f, microStep * 1.25f), (i % 2 == 0) ? SteelMidTone : SteelBody, MaterialId.MetalSteel));
            voxels.Add(new ToolMicroVoxel(new Vector3(0, y - height * 0.35f, z), new Vector3(width * 0.60f, height * 0.40f, microStep * 1.25f), SteelShadow, MaterialId.MetalSteel));

            if (i >= beakSegments - 3)
            {
                voxels.Add(new ToolMicroVoxel(new Vector3(0, y - height * 0.15f, z - microStep * 0.5f), new Vector3(width * 0.40f, height * 0.30f, microStep * 0.8f), SteelEdge, MaterialId.MetalSteel, 0x03));
            }
        }

        const int pollSegments = 16;
        for (int j = 0; j < pollSegments; j++)
        {
            float t = (float)j / pollSegments;
            float z = 0.025f + j * (0.085f / pollSegments);
            float y = headCenterY - t * 0.012f;

            float pollWidth = (j >= pollSegments - 4) ? 0.032f : (0.024f + t * 0.006f);
            float pollHeight = (j >= pollSegments - 4) ? 0.034f : (0.026f + t * 0.006f);
            uint faceCol = (j == pollSegments - 1) ? SteelHighlight : ((j == pollSegments - 4) ? GoldMid : ((j % 2 == 0) ? SteelMidTone : SteelFacet));

            voxels.Add(new ToolMicroVoxel(new Vector3(0, y, z), new Vector3(pollWidth * 0.85f, pollHeight * 0.85f, microStep * 1.35f), faceCol, MaterialId.MetalSteel));

            if (pollWidth > 0.015f)
            {
                voxels.Add(new ToolMicroVoxel(new Vector3(0, y + pollHeight * 0.42f, z), new Vector3(pollWidth * 0.65f, pollHeight * 0.25f, microStep * 1.35f), SteelBevel, MaterialId.MetalSteel));
                voxels.Add(new ToolMicroVoxel(new Vector3(0, y - pollHeight * 0.42f, z), new Vector3(pollWidth * 0.65f, pollHeight * 0.25f, microStep * 1.35f), SteelShadow, MaterialId.MetalSteel));
                voxels.Add(new ToolMicroVoxel(new Vector3(pollWidth * 0.42f, y, z), new Vector3(pollWidth * 0.25f, pollHeight * 0.65f, microStep * 1.35f), SteelFacet, MaterialId.MetalSteel));
                voxels.Add(new ToolMicroVoxel(new Vector3(-pollWidth * 0.42f, y, z), new Vector3(pollWidth * 0.25f, pollHeight * 0.65f, microStep * 1.35f), SteelFacet, MaterialId.MetalSteel));
            }
        }

        return voxels.ToArray();
    }
}

public static class DwarvenBattleaxeSculptor
{
    public static ToolMicroVoxel[] BuildMasterDwarvenBattleaxe(float sharpeningLevel = 1.0f)
    {
        sharpeningLevel = Math.Clamp(sharpeningLevel, 0.0f, 1.0f);
        var voxels = new List<ToolMicroVoxel>(2048);
        const float microStep = 0.0042f;

        DwarvenSculptingPrimitives.AddPommelAndHaftWithLangets(
            voxels, microStep, 1.75f,
            DwarvenPickaxeSculptor.SteelHighlight, DwarvenPickaxeSculptor.SteelEdge, DwarvenPickaxeSculptor.SteelBevel,
            DwarvenPickaxeSculptor.SteelMidTone, DwarvenPickaxeSculptor.SteelFacet, DwarvenPickaxeSculptor.SteelBody,
            DwarvenPickaxeSculptor.GoldGlow, DwarvenPickaxeSculptor.GoldHighlight, DwarvenPickaxeSculptor.GoldMid,
            DwarvenPickaxeSculptor.BronzeHighlight, DwarvenPickaxeSculptor.BronzeCap, DwarvenPickaxeSculptor.BronzeShadow,
            DwarvenPickaxeSculptor.WoodGrainDark, DwarvenPickaxeSculptor.WoodBody, DwarvenPickaxeSculptor.WoodHighlight,
            DwarvenPickaxeSculptor.LeatherBase, DwarvenPickaxeSculptor.LeatherBand, DwarvenPickaxeSculptor.LeatherStitch,
            out float collarBaseY);

        float headCenterY = collarBaseY + 6 * microStep;
        const int bladeLengthSteps = 24;

        for (int zStep = 0; zStep < bladeLengthSteps; zStep++)
        {
            float t = (float)zStep / bladeLengthSteps;
            float z = -0.025f - zStep * (0.135f / bladeLengthSteps);
            float yHalfSpan = 0.020f + MathF.Pow(t, 1.25f) * 0.075f;
            float thickness = MathF.Max(0.0035f * (1.0f - sharpeningLevel * 0.35f), 0.018f * (1.0f - t * 0.85f));

            int ySlices = (int)(yHalfSpan / microStep);
            for (int sy = -ySlices; sy <= ySlices; sy++)
            {
                float y = headCenterY + sy * microStep;
                float yNorm = MathF.Abs((float)sy / Math.Max(1, ySlices));
                if (yNorm > 1.0f) continue;

                bool isCuttingEdge = (zStep >= bladeLengthSteps - 3);
                bool isBladeBevel = (zStep >= bladeLengthSteps - 6 && !isCuttingEdge);
                bool isCenterRune = (zStep >= 6 && zStep <= 14 && MathF.Abs(sy) <= 2);

                uint col = isCuttingEdge
                    ? ((yNorm < 0.7f) ? DwarvenPickaxeSculptor.SteelHighlight : DwarvenPickaxeSculptor.SteelEdge)
                    : (isBladeBevel ? DwarvenPickaxeSculptor.SteelBevel
                    : (isCenterRune ? DwarvenPickaxeSculptor.GoldGlow
                    : ((Math.Abs(sy) % 2 == 0) ? DwarvenPickaxeSculptor.SteelMidTone : DwarvenPickaxeSculptor.SteelFacet)));

                voxels.Add(new ToolMicroVoxel(
                    new Vector3(0, y, z),
                    new Vector3(thickness, microStep * 1.05f, microStep * 1.15f),
                    col,
                    MaterialId.MetalSteel,
                    isCuttingEdge ? (byte)0x03 : (byte)0x00));
            }
        }

        const int rearSpikeSteps = 16;
        for (int r = 0; r < rearSpikeSteps; r++)
        {
            float t = (float)r / rearSpikeSteps;
            float z = 0.025f + r * (0.090f / rearSpikeSteps);
            float y = headCenterY - t * 0.008f;
            float w = MathF.Max(0.003f, 0.022f * (1.0f - t * 0.85f));
            bool isTip = (r >= rearSpikeSteps - 2);
            uint col = isTip ? DwarvenPickaxeSculptor.SteelHighlight : ((r % 2 == 0) ? DwarvenPickaxeSculptor.SteelMidTone : DwarvenPickaxeSculptor.SteelFacet);

            voxels.Add(new ToolMicroVoxel(new Vector3(0, y, z), new Vector3(w, w, microStep * 1.2f), col, MaterialId.MetalSteel, isTip ? (byte)0x01 : (byte)0x00));
        }

        return voxels.ToArray();
    }
}

public static class DwarvenWarhammerSculptor
{
    public static ToolMicroVoxel[] BuildMasterDwarvenWarhammer(float sharpeningLevel = 1.0f)
    {
        var voxels = new List<ToolMicroVoxel>(2048);
        const float microStep = 0.0042f;

        DwarvenSculptingPrimitives.AddPommelAndHaftWithLangets(
            voxels, microStep, 1.8f,
            DwarvenPickaxeSculptor.SteelHighlight, DwarvenPickaxeSculptor.SteelEdge, DwarvenPickaxeSculptor.SteelBevel,
            DwarvenPickaxeSculptor.SteelMidTone, DwarvenPickaxeSculptor.SteelFacet, DwarvenPickaxeSculptor.SteelBody,
            DwarvenPickaxeSculptor.GoldGlow, DwarvenPickaxeSculptor.GoldHighlight, DwarvenPickaxeSculptor.GoldMid,
            DwarvenPickaxeSculptor.BronzeHighlight, DwarvenPickaxeSculptor.BronzeCap, DwarvenPickaxeSculptor.BronzeShadow,
            DwarvenPickaxeSculptor.WoodGrainDark, DwarvenPickaxeSculptor.WoodBody, DwarvenPickaxeSculptor.WoodHighlight,
            DwarvenPickaxeSculptor.LeatherBase, DwarvenPickaxeSculptor.LeatherBand, DwarvenPickaxeSculptor.LeatherStitch,
            out float collarBaseY);

        float headCenterY = collarBaseY + 6 * microStep;
        const int hammerZSteps = 16;

        for (int hz = 0; hz < hammerZSteps; hz++)
        {
            float t = (float)hz / hammerZSteps;
            float z = -0.025f - hz * (0.075f / hammerZSteps);
            float w = (hz >= hammerZSteps - 3) ? 0.038f : (0.032f + t * 0.004f);
            float h = w;

            bool isStrikingFace = (hz == hammerZSteps - 1);
            bool isRuneBand = (hz == 6 || hz == 7);
            uint centerCol = isStrikingFace ? DwarvenPickaxeSculptor.SteelHighlight : (isRuneBand ? DwarvenPickaxeSculptor.GoldGlow : ((hz % 2 == 0) ? DwarvenPickaxeSculptor.SteelMidTone : DwarvenPickaxeSculptor.SteelBody));

            voxels.Add(new ToolMicroVoxel(new Vector3(0, headCenterY, z), new Vector3(w * 0.85f, h * 0.85f, microStep * 1.2f), centerCol, MaterialId.MetalSteel));
            voxels.Add(new ToolMicroVoxel(new Vector3(0, headCenterY + h * 0.45f, z), new Vector3(w * 0.70f, h * 0.20f, microStep * 1.2f), DwarvenPickaxeSculptor.SteelBevel, MaterialId.MetalSteel));
            voxels.Add(new ToolMicroVoxel(new Vector3(0, headCenterY - h * 0.45f, z), new Vector3(w * 0.70f, h * 0.20f, microStep * 1.2f), DwarvenPickaxeSculptor.SteelShadow, MaterialId.MetalSteel));
            voxels.Add(new ToolMicroVoxel(new Vector3(w * 0.45f, headCenterY, z), new Vector3(w * 0.20f, h * 0.70f, microStep * 1.2f), DwarvenPickaxeSculptor.SteelFacet, MaterialId.MetalSteel));
            voxels.Add(new ToolMicroVoxel(new Vector3(-w * 0.45f, headCenterY, z), new Vector3(w * 0.20f, h * 0.70f, microStep * 1.2f), DwarvenPickaxeSculptor.SteelFacet, MaterialId.MetalSteel));
        }

        const int spikeSteps = 22;
        for (int sz = 0; sz < spikeSteps; sz++)
        {
            float t = (float)sz / spikeSteps;
            float z = 0.025f + sz * (0.125f / spikeSteps);
            float y = headCenterY - MathF.Pow(t, 1.4f) * 0.035f;
            float w = MathF.Max(0.0032f, 0.024f * (1.0f - t * 0.85f));
            bool isTip = (sz >= spikeSteps - 2);
            uint col = isTip ? DwarvenPickaxeSculptor.SteelHighlight : ((sz % 2 == 0) ? DwarvenPickaxeSculptor.SteelMidTone : DwarvenPickaxeSculptor.SteelFacet);

            voxels.Add(new ToolMicroVoxel(new Vector3(0, y, z), new Vector3(w, w, microStep * 1.2f), col, MaterialId.MetalSteel, isTip ? (byte)0x01 : (byte)0x00));
        }

        return voxels.ToArray();
    }
}

public static class DwarvenSwordSculptor
{
    public const uint AdamantineCore = 0xFF005577;
    public const uint AdamantineMid = 0xFF0099AA;
    public const uint AdamantineEdge = 0xFF00E5FF;
    public const uint AdamantineGlow = 0xFF80FFFF;

    public static ToolMicroVoxel[] BuildMasterDwarvenSword(bool isAdamantine = false, float sharpeningLevel = 1.0f)
    {
        sharpeningLevel = Math.Clamp(sharpeningLevel, 0.0f, 1.0f);
        var voxels = new List<ToolMicroVoxel>(2048);
        const float microStep = 0.0042f;

        MaterialId bladeMat = isAdamantine ? MaterialId.MetalAdamantine : MaterialId.MetalSteel;
        uint edgeCol = isAdamantine ? AdamantineEdge : DwarvenPickaxeSculptor.SteelEdge;
        uint hlCol = isAdamantine ? AdamantineGlow : DwarvenPickaxeSculptor.SteelHighlight;
        uint bodyCol = isAdamantine ? AdamantineCore : DwarvenPickaxeSculptor.SteelBody;
        uint midCol = isAdamantine ? AdamantineMid : DwarvenPickaxeSculptor.SteelMidTone;

        voxels.Add(new ToolMicroVoxel(new Vector3(0, -0.055f, 0), new Vector3(microStep * 2.0f, microStep * 2.0f, microStep * 2.0f), hlCol, bladeMat, 0x01));
        for (int py = 0; py < 5; py++)
        {
            float y = -0.050f + py * microStep;
            float r = (5.0f - MathF.Abs(py - 2) * 0.8f) * microStep;
            DwarvenSculptingPrimitives.AddOctagonalRing(voxels, y, r, microStep, py == 2 ? DwarvenPickaxeSculptor.GoldHighlight : DwarvenPickaxeSculptor.BronzeCap, MaterialId.MetalBronze);
        }

        const float gripRadius = 0.010f;
        for (int gy = 0; gy < 26; gy++)
        {
            float y = -0.030f + gy * microStep;
            int cycle = gy % 6;
            uint wrapCol = (cycle == 0 || cycle == 3) ? DwarvenPickaxeSculptor.LeatherStitch : DwarvenPickaxeSculptor.LeatherBase;
            DwarvenSculptingPrimitives.AddOctagonalRing(voxels, y, gripRadius, microStep, wrapCol, MaterialId.WoodOak, isGrip: true);
        }

        const float guardBaseY = 0.080f;
        const int guardWidthSteps = 16;
        for (int gx = -guardWidthSteps; gx <= guardWidthSteps; gx++)
        {
            float x = gx * microStep * 1.35f;
            float xNorm = MathF.Abs((float)gx / guardWidthSteps);
            float y = guardBaseY + MathF.Pow(xNorm, 1.8f) * -0.015f;
            float guardThick = MathF.Max(0.006f, 0.024f * (1.0f - xNorm * 0.5f));
            float guardHeight = MathF.Max(0.006f, 0.018f * (1.0f - xNorm * 0.4f));
            bool isRune = (Math.Abs(gx) <= 3 || Math.Abs(gx) == 8 || Math.Abs(gx) == 14);
            uint gCol = isRune ? DwarvenPickaxeSculptor.GoldGlow : ((Math.Abs(gx) % 2 == 0) ? DwarvenPickaxeSculptor.GoldMid : DwarvenPickaxeSculptor.BronzeCap);

            voxels.Add(new ToolMicroVoxel(new Vector3(x, y, 0), new Vector3(microStep * 1.35f, guardHeight, guardThick), gCol, MaterialId.MetalBronze));
        }

        const float bladeStartY = 0.105f;
        const int bladeSlices = 88;
        const float baseHalfWidth = 0.022f;

        for (int by = 0; by < bladeSlices; by++)
        {
            float t = (float)by / bladeSlices;
            float y = bladeStartY + by * microStep;

            float widthTaper = (t < 0.80f) ? (1.0f - t * 0.12f) : (1.0f - 0.80f * 0.12f - (t - 0.80f) * 4.5f);
            float halfWidth = MathF.Max(0.0015f, baseHalfWidth * widthTaper);
            float thickness = MathF.Max(0.0025f, 0.009f * (1.0f - t * 0.65f));
            bool isTip = (by >= bladeSlices - 3);
            bool hasFuller = (t < 0.72f);

            voxels.Add(new ToolMicroVoxel(
                new Vector3(0, y, 0),
                new Vector3(microStep * 1.1f, microStep * 1.05f, hasFuller ? thickness * 0.55f : thickness),
                hasFuller ? DwarvenPickaxeSculptor.SteelShadow : bodyCol,
                bladeMat,
                isTip ? (byte)0x01 : (byte)0x00));

            if (halfWidth > 0.008f)
            {
                voxels.Add(new ToolMicroVoxel(new Vector3(halfWidth * 0.45f, y, 0), new Vector3(halfWidth * 0.45f, microStep * 1.05f, thickness * 0.80f), midCol, bladeMat));
                voxels.Add(new ToolMicroVoxel(new Vector3(-halfWidth * 0.45f, y, 0), new Vector3(halfWidth * 0.45f, microStep * 1.05f, thickness * 0.80f), midCol, bladeMat));
            }

            float edgeThick = MathF.Max(0.0010f, 0.0028f * (1.0f - sharpeningLevel * 0.35f));
            uint outerCol = (by % 2 == 0) ? edgeCol : hlCol;
            voxels.Add(new ToolMicroVoxel(new Vector3(halfWidth, y, 0), new Vector3(microStep * 0.8f, microStep * 1.05f, edgeThick), outerCol, bladeMat, 0x03));
            voxels.Add(new ToolMicroVoxel(new Vector3(-halfWidth, y, 0), new Vector3(microStep * 0.8f, microStep * 1.05f, edgeThick), outerCol, bladeMat, 0x03));
        }

        return voxels.ToArray();
    }
}

public static class DwarvenArmamentSculptor
{
    public static ToolMicroVoxel[] BuildMasterRoundShield()
    {
        var voxels = new List<ToolMicroVoxel>(2048);
        const float microStep = 0.0075f;
        const int radiusSteps = 24;

        for (int x = -radiusSteps; x <= radiusSteps; x++)
        {
            for (int y = -radiusSteps; y <= radiusSteps; y++)
            {
                float rNorm = MathF.Sqrt(x * x + y * y) / radiusSteps;
                if (rNorm > 1.0f) continue;

                Vector3 pos = new Vector3(x * microStep, y * microStep, 0);
                Vector3 size = new Vector3(microStep * 1.05f, microStep * 1.05f, microStep * 1.4f);

                if (rNorm <= 0.28f)
                {
                    float bossZ = (0.28f - rNorm) * 0.045f;
                    uint bossCol = (rNorm <= 0.08f) ? DwarvenPickaxeSculptor.SteelHighlight : ((rNorm <= 0.20f) ? DwarvenPickaxeSculptor.SteelBevel : DwarvenPickaxeSculptor.SteelMidTone);
                    voxels.Add(new ToolMicroVoxel(new Vector3(pos.X, pos.Y, bossZ), new Vector3(size.X, size.Y, microStep * 2.5f), bossCol, MaterialId.MetalSteel));
                }
                else if (rNorm <= 0.35f)
                {
                    voxels.Add(new ToolMicroVoxel(pos, size, (x % 3 == 0) ? DwarvenPickaxeSculptor.GoldGlow : DwarvenPickaxeSculptor.GoldMid, MaterialId.MetalBronze));
                }
                else if (rNorm >= 0.88f)
                {
                    uint rimCol = (rNorm >= 0.95f) ? DwarvenPickaxeSculptor.SteelHighlight : DwarvenPickaxeSculptor.SteelMidTone;
                    voxels.Add(new ToolMicroVoxel(pos, new Vector3(size.X, size.Y, microStep * 1.8f), rimCol, MaterialId.MetalSteel));
                }
                else
                {
                    uint woodCol = (Math.Abs(x) % 4 == 0) ? DwarvenPickaxeSculptor.WoodGrainDark : ((Math.Abs(x) % 4 == 1) ? DwarvenPickaxeSculptor.WoodBody : DwarvenPickaxeSculptor.WoodHighlight);
                    voxels.Add(new ToolMicroVoxel(pos, size, woodCol, MaterialId.WoodOak));
                }
            }
        }

        return voxels.ToArray();
    }

    public static ToolMicroVoxel[] BuildMasterCrossbow()
    {
        var voxels = new List<ToolMicroVoxel>(1800);
        const float microStep = 0.0042f;

        const int stockLength = 80;
        for (int sz = 0; sz < stockLength; sz++)
        {
            float z = -0.15f + sz * microStep;
            float t = (float)sz / stockLength;
            float w = (t > 0.7f) ? 0.032f : 0.022f;
            float h = (t > 0.7f) ? 0.045f : 0.028f;
            uint col = (sz % 3 == 0) ? DwarvenPickaxeSculptor.WoodGrainDark : ((sz % 3 == 1) ? DwarvenPickaxeSculptor.WoodBody : DwarvenPickaxeSculptor.WoodHighlight);
            voxels.Add(new ToolMicroVoxel(new Vector3(0, 0, z), new Vector3(w, h, microStep * 1.1f), col, MaterialId.WoodOak));
        }

        const int limbSteps = 34;
        const float prodZ = -0.12f;
        for (int lx = -limbSteps; lx <= limbSteps; lx++)
        {
            float x = lx * microStep * 1.1f;
            float xNorm = MathF.Abs((float)lx / limbSteps);
            float zCurve = prodZ - MathF.Pow(xNorm, 1.6f) * 0.035f;
            float thick = MathF.Max(0.004f, 0.016f * (1.0f - xNorm * 0.5f));
            bool isTip = (Math.Abs(lx) >= limbSteps - 2);
            uint pCol = isTip ? DwarvenPickaxeSculptor.GoldHighlight : ((Math.Abs(lx) % 2 == 0) ? DwarvenPickaxeSculptor.SteelMidTone : DwarvenPickaxeSculptor.SteelBevel);

            voxels.Add(new ToolMicroVoxel(new Vector3(x, 0.005f, zCurve), new Vector3(microStep * 1.1f, 0.018f, thick), pCol, MaterialId.MetalSteel, isTip ? (byte)0x01 : (byte)0x00));
        }

        for (int sx = -8; sx <= 8; sx++)
        {
            voxels.Add(new ToolMicroVoxel(new Vector3(sx * microStep, -0.015f, -0.18f), new Vector3(microStep, 0.008f, 0.012f), DwarvenPickaxeSculptor.BronzeCap, MaterialId.MetalBronze));
        }

        voxels.Add(new ToolMicroVoxel(new Vector3(0, 0.018f, 0.02f), new Vector3(0.016f, 0.012f, 0.035f), DwarvenPickaxeSculptor.GoldHighlight, MaterialId.MetalBronze));
        voxels.Add(new ToolMicroVoxel(new Vector3(0, -0.022f, 0.03f), new Vector3(0.006f, 0.018f, 0.008f), DwarvenPickaxeSculptor.SteelHighlight, MaterialId.MetalSteel));

        return voxels.ToArray();
    }

    public static ToolMicroVoxel[] BuildMasterSpear(float sharpeningLevel = 1.0f)
    {
        var voxels = new List<ToolMicroVoxel>(1800);
        const float microStep = 0.0042f;
        const float haftRadius = 0.011f;
        const int shaftSlices = 110;

        for (int s = 0; s < shaftSlices; s++)
        {
            float y = -0.35f + s * microStep * 1.5f;
            bool isGrip = (s >= 20 && s <= 55);
            uint col = isGrip ? ((s % 4 == 0) ? DwarvenPickaxeSculptor.LeatherStitch : DwarvenPickaxeSculptor.LeatherBase) : ((s % 3 == 0) ? DwarvenPickaxeSculptor.WoodGrainDark : DwarvenPickaxeSculptor.WoodBody);
            voxels.Add(new ToolMicroVoxel(new Vector3(0, y, 0), new Vector3(haftRadius * 2f, microStep * 1.5f, haftRadius * 2f), col, MaterialId.WoodOak, isGrip ? (byte)0x04 : (byte)0x00));
        }

        float socketY = -0.35f + shaftSlices * microStep * 1.5f;
        for (int wx = -10; wx <= 10; wx++)
        {
            voxels.Add(new ToolMicroVoxel(new Vector3(wx * microStep, socketY, 0), new Vector3(microStep, 0.014f, 0.014f), DwarvenPickaxeSculptor.GoldMid, MaterialId.MetalBronze));
        }

        const int bladeSteps = 42;
        float spearStartY = socketY + 0.015f;
        for (int b = 0; b < bladeSteps; b++)
        {
            float t = (float)b / bladeSteps;
            float y = spearStartY + b * microStep;
            float leafWidth = (t < 0.35f) ? (0.010f + t * 0.038f) : (0.023f * (1.0f - (t - 0.35f) / 0.65f));
            leafWidth = MathF.Max(0.0018f, leafWidth);
            float thick = MathF.Max(0.0022f, 0.012f * (1.0f - t * 0.75f)) * (1.0f - Math.Clamp(sharpeningLevel, 0f, 1f) * 0.15f);
            bool isTip = (b >= bladeSteps - 3);
            uint col = isTip ? DwarvenPickaxeSculptor.SteelHighlight : ((b % 2 == 0) ? DwarvenPickaxeSculptor.SteelMidTone : DwarvenPickaxeSculptor.SteelBevel);

            voxels.Add(new ToolMicroVoxel(new Vector3(0, y, 0), new Vector3(leafWidth * 2f, microStep, thick), col, MaterialId.MetalSteel, isTip ? (byte)0x03 : (byte)0x00));
        }

        return voxels.ToArray();
    }
}

public static class DwarvenRelicsSculptor
{
    public const uint SoulFireCore = 0xFF00FFFF;
    public const uint SoulFireMid = 0xFF00BFFF;
    public const uint GemMagenta = 0xFFFF007F;
    public const uint GemGlow = 0xFFFF77CC;
    public const uint PewterMid = 0xFF707882;
    public const uint PewterDark = 0xFF424750;
    public const uint AleFoam = 0xFFFFFDE0;
    public const uint AleAmber = 0xFF8B4513;

    public static ToolMicroVoxel[] BuildClockworkCore()
    {
        var voxels = new List<ToolMicroVoxel>(1800);
        const float microStep = 0.0055f;
        const int radius = 14;

        for (int x = -radius; x <= radius; x++)
        {
            for (int y = -radius; y <= radius; y++)
            {
                for (int z = -radius; z <= radius; z++)
                {
                    float r = MathF.Sqrt(x * x + y * y + z * z);
                    Vector3 pos = new Vector3(x * microStep, y * microStep, z * microStep);
                    Vector3 size = new Vector3(microStep * 1.05f, microStep * 1.05f, microStep * 1.05f);

                    if (r <= 5.0f)
                    {
                        uint gemCol = (r <= 2.5f) ? GemGlow : GemMagenta;
                        voxels.Add(new ToolMicroVoxel(pos, size, gemCol, MaterialId.MetalAdamantine));
                    }
                    else if (r <= 11.5f)
                    {
                        bool isXyRing = MathF.Abs(z) <= 1 && MathF.Abs(r - 10f) <= 2f;
                        bool isXzRing = MathF.Abs(y) <= 1 && MathF.Abs(r - 10f) <= 2f;
                        bool isYzRing = MathF.Abs(x) <= 1 && MathF.Abs(r - 10f) <= 2f;
                        bool isGearTooth = (r >= 10f && r <= 13f) && ((x * x + y * y + z * z) % 7 == 0);

                        if (isXyRing || isXzRing || isYzRing || isGearTooth)
                        {
                            uint brassCol = isGearTooth ? DwarvenPickaxeSculptor.GoldHighlight : ((x % 2 == 0) ? DwarvenPickaxeSculptor.BronzeHighlight : DwarvenPickaxeSculptor.BronzeCap);
                            voxels.Add(new ToolMicroVoxel(pos, size, brassCol, MaterialId.MetalBronze));
                        }
                    }
                }
            }
        }

        return voxels.ToArray();
    }

    public static ToolMicroVoxel[] BuildSoulLantern()
    {
        var voxels = new List<ToolMicroVoxel>(1900);
        const float microStep = 0.0045f;
        const int halfW = 14;
        const int height = 36;

        for (int x = -halfW; x <= halfW; x++)
        {
            for (int z = -halfW; z <= halfW; z++)
            {
                voxels.Add(new ToolMicroVoxel(new Vector3(x * microStep, 0, z * microStep), new Vector3(microStep, microStep * 1.2f, microStep), DwarvenPickaxeSculptor.SteelMidTone, MaterialId.MetalSteel));
            }
        }

        for (int y = 1; y < height - 6; y++)
        {
            float yPos = y * microStep;
            for (int cx = -halfW; cx <= halfW; cx += halfW * 2)
            {
                for (int cz = -halfW; cz <= halfW; cz += halfW * 2)
                {
                    voxels.Add(new ToolMicroVoxel(new Vector3(cx * microStep, yPos, cz * microStep), new Vector3(microStep * 1.4f, microStep, microStep * 1.4f), DwarvenPickaxeSculptor.SteelBody, MaterialId.MetalSteel));
                }
            }

            if (y >= 8 && y <= 22)
            {
                float flameR = 4.5f * (1.0f - MathF.Abs(y - 15) / 10f);
                int fr = (int)flameR;
                for (int fx = -fr; fx <= fr; fx++)
                {
                    for (int fz = -fr; fz <= fr; fz++)
                    {
                        if (fx * fx + fz * fz <= flameR * flameR)
                        {
                            uint fCol = (fx == 0 && fz == 0) ? SoulFireCore : SoulFireMid;
                            voxels.Add(new ToolMicroVoxel(new Vector3(fx * microStep, yPos, fz * microStep), new Vector3(microStep, microStep, microStep), fCol, MaterialId.MetalAdamantine));
                        }
                    }
                }
            }
        }

        for (int ry = 0; ry < 6; ry++)
        {
            float yPos = (height - 6 + ry) * microStep;
            int rSpan = halfW - ry * 2;
            for (int rx = -rSpan; rx <= rSpan; rx++)
            {
                for (int rz = -rSpan; rz <= rSpan; rz++)
                {
                    if (Math.Abs(rx) == rSpan || Math.Abs(rz) == rSpan)
                    {
                        voxels.Add(new ToolMicroVoxel(new Vector3(rx * microStep, yPos, rz * microStep), new Vector3(microStep, microStep, microStep), ry == 5 ? DwarvenPickaxeSculptor.GoldHighlight : DwarvenPickaxeSculptor.SteelBevel, MaterialId.MetalSteel));
                    }
                }
            }
        }

        float topY = height * microStep;
        for (int tx = -4; tx <= 4; tx++)
        {
            voxels.Add(new ToolMicroVoxel(new Vector3(tx * microStep, topY, 0), new Vector3(microStep, microStep, microStep), DwarvenPickaxeSculptor.GoldHighlight, MaterialId.MetalBronze));
        }

        return voxels.ToArray();
    }

    public static ToolMicroVoxel[] BuildDwarvenFlagon()
    {
        var voxels = new List<ToolMicroVoxel>(1800);
        const float microStep = 0.0052f;
        const int radius = 13;
        const int height = 30;

        for (int y = 0; y < height; y++)
        {
            float yPos = y * microStep;
            bool isBase = y <= 2;
            bool isFoamTop = y >= height - 3;
            bool isBrassBand = (y == 8 || y == 9 || y == 20 || y == 21);

            for (int x = -radius; x <= radius; x++)
            {
                for (int z = -radius; z <= radius; z++)
                {
                    float r = MathF.Sqrt(x * x + z * z);
                    if (r > radius) continue;

                    Vector3 pos = new Vector3(x * microStep, yPos, z * microStep);
                    Vector3 size = new Vector3(microStep * 1.05f, microStep * 1.05f, microStep * 1.05f);

                    if (isFoamTop)
                    {
                        voxels.Add(new ToolMicroVoxel(pos, size, AleFoam, MaterialId.SoilSilt));
                    }
                    else if (r >= radius - 2 || isBase)
                    {
                        uint col = isBrassBand ? DwarvenPickaxeSculptor.GoldHighlight : ((y % 2 == 0) ? PewterMid : PewterDark);
                        voxels.Add(new ToolMicroVoxel(pos, size, col, MaterialId.MetalBronze));
                    }
                    else if (y == height - 5)
                    {
                        voxels.Add(new ToolMicroVoxel(pos, size, AleAmber, MaterialId.SoilSilt));
                    }
                }
            }

            if (y >= 5 && y <= 24)
            {
                float handleX = (radius + 3) * microStep;
                voxels.Add(new ToolMicroVoxel(new Vector3(handleX, yPos, 0), new Vector3(microStep * 1.5f, microStep, microStep * 1.5f), PewterDark, MaterialId.MetalBronze));
            }
        }

        return voxels.ToArray();
    }

    public static ToolMicroVoxel[] BuildMasterSmithingHammer()
    {
        var voxels = new List<ToolMicroVoxel>(1700);
        const float microStep = 0.0042f;
        const float haftRadius = 0.011f;
        const int shaftSlices = 74;

        for (int s = 0; s < shaftSlices; s++)
        {
            float y = -0.05f + s * microStep;
            bool isGrip = (s >= 4 && s <= 38);
            uint col = isGrip ? ((s % 4 == 0) ? DwarvenPickaxeSculptor.LeatherStitch : DwarvenPickaxeSculptor.LeatherBase) : ((s % 3 == 0) ? DwarvenPickaxeSculptor.WoodGrainDark : DwarvenPickaxeSculptor.WoodBody);
            DwarvenSculptingPrimitives.AddOctagonalRing(voxels, y, haftRadius, microStep, col, MaterialId.WoodOak, isGrip);
        }

        float headY = -0.05f + 68 * microStep;
        for (int hz = -16; hz <= 16; hz++)
        {
            float z = hz * microStep * 1.1f;
            float t = MathF.Abs((float)hz / 16f);
            float w = 0.034f * (1.0f - t * 0.15f);
            bool isStrikingFace = (Math.Abs(hz) >= 14);
            uint col = isStrikingFace ? DwarvenPickaxeSculptor.BronzeHighlight : ((Math.Abs(hz) % 2 == 0) ? DwarvenPickaxeSculptor.BronzeCap : DwarvenPickaxeSculptor.BronzeShadow);

            voxels.Add(new ToolMicroVoxel(new Vector3(0, headY, z), new Vector3(w, w, microStep * 1.1f), col, MaterialId.MetalBronze));
        }

        return voxels.ToArray();
    }
}

/// <summary>
/// Pure C# catalog registry for the graduated Dwarven sculpted micro-voxel assets and Blockbench socket metadata.
/// </summary>
public static class DwarvenAssetCatalogRegistry
{
    public sealed record Entry(
        string Key,
        string DisplayName,
        MaterialId Material,
        float MassKg,
        float Sharpness,
        Func<ToolMicroVoxel[]> Builder,
        BlockbenchModelExporter.SocketDefinition GripSocket,
        BlockbenchModelExporter.SocketDefinition SheathSocket,
        BlockbenchModelExporter.SocketDefinition PocketSocket);

    public static readonly Entry[] Entries =
    {
        Create("iron_pickaxe", "Khazalid Runic Pickaxe", MaterialId.MetalSteel, 3.45f, 0.95f, () => DwarvenPickaxeSculptor.BuildMasterDwarvenPickaxe(1.0f), new Vector3(0, -0.08f, 0), new Vector3(0, 0.05f, 0)),
        Create("steel_battleaxe", "Dawi Crescent Greataxe", MaterialId.MetalSteel, 3.20f, 0.92f, () => DwarvenBattleaxeSculptor.BuildMasterDwarvenBattleaxe(1.0f), new Vector3(0, -0.10f, 0), new Vector3(0, 0.06f, 0)),
        Create("gladius_sword", "Dawi Cavern Cleaver", MaterialId.MetalSteel, 1.40f, 0.90f, () => DwarvenSwordSculptor.BuildMasterDwarvenSword(false, 1.0f), new Vector3(0, -0.10f, 0), new Vector3(0, 0.08f, 0)),
        Create("adamantine_blade", "Adamantine Wafer Blade", MaterialId.MetalAdamantine, 0.35f, 1.00f, () => DwarvenSwordSculptor.BuildMasterDwarvenSword(true, 1.0f), new Vector3(0, -0.10f, 0), new Vector3(0, 0.08f, 0)),
        Create("warhammer", "Karak Skullcleaver Warhammer", MaterialId.MetalSteel, 4.80f, 0.05f, () => DwarvenWarhammerSculptor.BuildMasterDwarvenWarhammer(1.0f), new Vector3(0, -0.09f, 0), new Vector3(0, 0.06f, 0)),
        Create("round_shield", "Iron-Rimmed Dawi Bulwark", MaterialId.WoodOak, 3.60f, 0.00f, DwarvenArmamentSculptor.BuildMasterRoundShield, new Vector3(0, 0, -0.03f), new Vector3(0, 0, 0.05f)),
        Create("hunting_crossbow", "Karak Arbalest Crossbow", MaterialId.WoodOak, 2.80f, 0.90f, DwarvenArmamentSculptor.BuildMasterCrossbow, new Vector3(0, -0.03f, 0.06f), new Vector3(0, 0.05f, 0)),
        Create("iron_spear", "Boar-Bane Cavern Pike", MaterialId.MetalIron, 2.10f, 0.88f, () => DwarvenArmamentSculptor.BuildMasterSpear(1.0f), new Vector3(0, -0.25f, 0), new Vector3(0, 0.10f, 0)),
        Create("clockwork_core", "Clockwork Automaton Core", MaterialId.MetalBronze, 3.80f, 0.05f, DwarvenRelicsSculptor.BuildClockworkCore, Vector3.Zero, Vector3.Zero),
        Create("soul_lantern", "Subterranean Soul Lantern", MaterialId.MetalSteel, 1.25f, 0.00f, DwarvenRelicsSculptor.BuildSoulLantern, new Vector3(0, 0.16f, 0), new Vector3(0, 0.08f, 0)),
        Create("dwarven_ale", "Hearty Dwarven Ale Flagon", MaterialId.MetalBronze, 0.95f, 0.00f, DwarvenRelicsSculptor.BuildDwarvenFlagon, new Vector3(0.08f, 0.07f, 0), Vector3.Zero),
        Create("smithing_hammer", "Heavy Bronze Smithing Hammer", MaterialId.MetalBronze, 4.10f, 0.05f, DwarvenRelicsSculptor.BuildMasterSmithingHammer, new Vector3(0, -0.09f, 0), new Vector3(0, 0.05f, 0)),
    };

    private static Entry Create(string key, string name, MaterialId mat, float massKg, float sharpness, Func<ToolMicroVoxel[]> builder, Vector3 gripPivot, Vector3 sheathPivot) =>
        new(
            key,
            name,
            mat,
            massKg,
            sharpness,
            builder,
            new BlockbenchModelExporter.SocketDefinition("GripSocket", gripPivot, Vector3.Zero),
            new BlockbenchModelExporter.SocketDefinition("SheathSocket", sheathPivot, new Vector3(0, 0, 15f)),
            new BlockbenchModelExporter.SocketDefinition("PocketSocket", Vector3.Zero, Vector3.Zero));
}
