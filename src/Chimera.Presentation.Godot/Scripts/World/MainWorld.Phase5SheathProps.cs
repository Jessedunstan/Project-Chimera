using System;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Voxels;
using Godot;
using SVector3 = System.Numerics.Vector3;
using SQuat = System.Numerics.Quaternion;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Phase 5A/5B integration in MainWorld: spawns hybrid AAA sheath + underlying destructible
/// micro-voxel props (Pottery, Candle, Wheel, OrnateTap, Anvil, etc.) in TEST SEED 3249654f4f44954
/// and exposes the /sheath Command Chat command for live spawning and shatter/fracture testing.
/// </summary>
public partial class MainWorld
{
    private void SpawnShowcaseSheathProps(int anchorX, int anchorZ)
    {
        if (_detonateEngine == null || _stratigraphy == null) return;

        SpawnGroundedSheathProp(SheathPropArchetype.Pottery, anchorX - 2, anchorZ + 2, MaterialId.SoilClay);
        SpawnGroundedSheathProp(SheathPropArchetype.Candle, anchorX - 1, anchorZ + 2, MaterialId.SoilClay);
        SpawnGroundedSheathProp(SheathPropArchetype.Wheel, anchorX + 1, anchorZ + 2, MaterialId.WoodOak);
        SpawnGroundedSheathProp(SheathPropArchetype.OrnateTap, anchorX + 2, anchorZ + 2, MaterialId.MetalCopper);
    }

    private int SpawnGroundedSheathProp(
        SheathPropArchetype archetype,
        int worldX,
        int worldZ,
        MaterialId materialOverride = MaterialId.None,
        float dropHeightMeters = 0.0f)
    {
        if (_detonateEngine == null || _stratigraphy == null) return -1;

        var profile = HybridSheathVoxelRegistry.GetProfile(archetype);
        float surfY = _stratigraphy.GetSurfaceElevation(worldX, worldZ) + 1.0f;
        var pos = new SVector3(worldX + 0.5f, surfY + profile.HalfExtents.Y + dropHeightMeters, worldZ + 0.5f);
        return _detonateEngine.SpawnSheathPropBody(
            archetype,
            pos,
            SQuat.Identity,
            SVector3.Zero,
            materialOverride,
            isStaticAnchor: false);
    }

    private void HandleSheathCommand(string[] parts)
    {
        if (_cameraController == null || _detonateEngine == null || _stratigraphy == null) return;

        SheathPropArchetype archetype = SheathPropArchetype.Pottery;
        float dropHeight = 0.0f;
        if (parts.Length >= 2 && Enum.TryParse<SheathPropArchetype>(parts[1], ignoreCase: true, out var parsed) && parsed != SheathPropArchetype.None)
        {
            archetype = parsed;
        }
        if (parts.Length >= 3 && float.TryParse(parts[2], out float parsedDrop))
        {
            dropHeight = Math.Clamp(parsedDrop, 0f, 18f);
        }

        Vector3 hp = _cameraController.HeroPosition;
        var look = _cameraController.LookDirection;
        Vector3 fwd = new Vector3(look.X, 0f, look.Z);
        if (fwd.LengthSquared() < 1e-6f) fwd = Vector3.Forward;
        else fwd = fwd.Normalized();
        int tx = (int)MathF.Floor(hp.X + fwd.X * 2.5f);
        int tz = (int)MathF.Floor(hp.Z + fwd.Z * 2.5f);
        int id = SpawnGroundedSheathProp(archetype, tx, tz, MaterialId.None, dropHeight);
        if (id >= 0)
        {
            var prof = HybridSheathVoxelRegistry.GetProfile(archetype);
            _commandChat?.AddLogMessage(
                $"[color=#ffd54f]🏺 Phase 5 Hybrid Sheath Prop:[/color] Spawned [b]{archetype}[/b] (body #{id}, {prof.DimX}x{prof.DimY}x{prof.DimZ} micro-grid, brittle={prof.IsBrittleShatter}) at ({tx}, {tz}) drop={dropHeight:F1}m.");
        }
        else
        {
            _commandChat?.AddLogMessage("[color=#ef9a9a]Phase 5:[/color] Failed to spawn sheath prop (body pool full).");
        }
    }
}
