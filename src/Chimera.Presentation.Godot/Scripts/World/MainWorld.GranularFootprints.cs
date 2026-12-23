using System;
using Chimera.Core.Macro.Interiors;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Physics;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Hero footstep granular soil depression and mass-conserving rim displacement bridge.
/// </summary>
public partial class MainWorld
{
    private const int GranularPatchGridSize = 16;
    private const float GranularCellMeters = 0.25f;
    private readonly float[] _heroGranularPatch = new float[GranularPatchGridSize * GranularPatchGridSize];
    private GranularFootprintRecord _lastHeroFootprint;

    private void EvaluateHeroGranularFootprint(in GroundVibrationPulse pulse)
    {
        int vx = (int)MathF.Floor(pulse.Origin.X);
        int vy = (int)MathF.Floor(pulse.Origin.Y - 0.1f);
        int vz = (int)MathF.Floor(pulse.Origin.Z);
        var groundVoxel = _voxelWorld.GetVoxel(vx, vy, vz);
        if (!groundVoxel.IsSolid) return;

        var props = MaterialRegistry.GetProperties(groundVoxel.Material);
        if (props.Category != MaterialCategory.Soil) return;

        float cohesionKPa = groundVoxel.Material switch
        {
            MaterialId.SoilSand => GranularDisplacementPipeline.SandCohesionKPa,
            MaterialId.SoilClay => GranularDisplacementPipeline.ClayCohesionKPa,
            _ => GranularDisplacementPipeline.SiltCohesionKPa
        };

        float localX = ((pulse.Origin.X % (GranularPatchGridSize * GranularCellMeters)) + (GranularPatchGridSize * GranularCellMeters)) % (GranularPatchGridSize * GranularCellMeters);
        float localZ = ((pulse.Origin.Z % (GranularPatchGridSize * GranularCellMeters)) + (GranularPatchGridSize * GranularCellMeters)) % (GranularPatchGridSize * GranularCellMeters);

        _lastHeroFootprint = new GranularFootprintRecord
        {
            MicroTick = pulse.TickIndex,
            CenterX = localX,
            CenterY = pulse.Origin.Y,
            CenterZ = localZ,
            ContactRadius = 0.18f,
            SubstrateMaterialId = (ushort)groundVoxel.Material
        };

        GranularDisplacementPipeline.ApplyFootstepDisplacement(
            ref _lastHeroFootprint,
            _heroGranularPatch,
            GranularPatchGridSize,
            GranularPatchGridSize,
            GranularCellMeters,
            cohesionKPa,
            actorMassKg: 75.0f,
            verticalAccelMs2: MathF.Max(0.0f, -_heroKinematicBody.Velocity.Y));
    }

    private bool TryHandleGranularFootprintCommand(string verb)
    {
        if (verb != "/footprint" && verb != "/granular") return false;
        var mat = (MaterialId)_lastHeroFootprint.SubstrateMaterialId;
        _commandChat?.AddLogMessage($"[color=#bcaaa4]👣 Granular Footstep Displacement ({mat}):[/color] Depth={_lastHeroFootprint.DepressionDepth * 100f:F2} cm | Rim={_lastHeroFootprint.RimHeight * 100f:F2} cm | Displaced cells={_lastHeroFootprint.DisplacedVoxelCount}");
        return true;
    }
}
