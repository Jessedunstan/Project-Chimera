using System;
using System.Collections.Generic;
using System.Text;
using Chimera.Core.Macro.Geology;

namespace Chimera.Cartographer;

/// <summary>
/// Renders an ANSI 256-color topographical terminal map with formation pins (Amidst / Chunkbase style).
/// </summary>
public static class TerminalMapRenderer
{
    public static void Render(ScanResult scan, GeologicalFormationScanner scanner)
    {
        int minCx = scan.MinChunkX;
        int maxCx = scan.MaxChunkX;
        int minCz = scan.MinChunkZ;
        int maxCz = scan.MaxChunkZ;

        int chunksX = maxCx - minCx + 1;
        int chunksZ = maxCz - minCz + 1;

        // Create marker dictionary by chunk coordinate
        var markerDict = new Dictionary<(int, int), GeologicalFormation>();
        foreach (var f in scan.Formations)
        {
            var key = (f.ChunkX, f.ChunkZ);
            if (!markerDict.ContainsKey(key) || f.Type == FormationType.Spire || f.Type == FormationType.Canyon)
            {
                markerDict[key] = f;
            }
        }

        Console.WriteLine("\n\u001b[1;36m=== CHIMERA SEED CARTOGRAPHER: TOPOGRAPHICAL FORMATION MAP ===\u001b[0m");
        Console.WriteLine($"\u001b[90mRegion: ({minCx * 16}, {minCz * 16}) to ({maxCx * 16 + 15}, {maxCz * 16 + 15}) | Size: {scan.WidthMeters}m x {scan.LengthMeters}m ({scan.TotalChunksScanned} chunks)\u001b[0m");
        Console.WriteLine("\u001b[90mLegend: [~] Water/Lake  [.] Lowland  [^] Hills  [▲] Mountain  [!] Canyon  [A] Spire  [💧] Aquifer  [O] Cave\u001b[0m\n");

        var sb = new StringBuilder();

        // Print North Header
        sb.Append("      \u001b[90m[North -Z]\u001b[0m\n");
        sb.Append("     +");
        for (int x = 0; x < chunksX; x++) sb.Append("--");
        sb.Append("+\n");

        for (int cz = minCz; cz <= maxCz; cz++)
        {
            sb.Append($"{cz,4} |");
            for (int cx = minCx; cx <= maxCx; cx++)
            {
                if (markerDict.TryGetValue((cx, cz), out var f))
                {
                    switch (f.Type)
                    {
                        case FormationType.Lake:
                            sb.Append("\u001b[1;34m~ \u001b[0m");
                            break;
                        case FormationType.Canyon:
                            sb.Append("\u001b[1;31m! \u001b[0m");
                            break;
                        case FormationType.Spire:
                            if (f.SubType.Contains("Adamantine"))
                                sb.Append("\u001b[1;35m* \u001b[0m");
                            else
                                sb.Append("\u001b[1;37mA \u001b[0m");
                            break;
                        case FormationType.Aquifer:
                            sb.Append("\u001b[1;36m≈ \u001b[0m");
                            break;
                        case FormationType.Cave:
                            sb.Append("\u001b[1;33mO \u001b[0m");
                            break;
                        default:
                            sb.Append("? ");
                            break;
                    }
                }
                else
                {
                    // Sample surface elevation at center of chunk
                    int wx = cx * 16 + 8;
                    int wz = cz * 16 + 8;
                    int elev = scanner.Stratigraphy.GetSurfaceElevation(wx, wz);

                    if (elev < GeologicalFormationScanner.WaterSeaLevelY)
                    {
                        sb.Append("\u001b[34m~ \u001b[0m");
                    }
                    else if (elev < 80)
                    {
                        sb.Append("\u001b[32m. \u001b[0m");
                    }
                    else if (elev < 110)
                    {
                        sb.Append("\u001b[33m^ \u001b[0m");
                    }
                    else if (elev < 140)
                    {
                        sb.Append("\u001b[37m▲ \u001b[0m");
                    }
                    else
                    {
                        sb.Append("\u001b[1;37m▲ \u001b[0m");
                    }
                }
            }
            sb.Append("|\n");
        }

        sb.Append("     +");
        for (int x = 0; x < chunksX; x++) sb.Append("--");
        sb.Append("+\n");
        sb.Append("      \u001b[90m[South +Z]  West (-X) <---> East (+X)\u001b[0m\n");

        Console.Write(sb.ToString());
    }
}
