using System;
using System.Numerics;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Voxels;

namespace Chimera.Staging.RainWorldEcology.Appearance;

/// <summary>
/// Continuous 3D Voxel Chromatic Camouflage Engine.
/// Direct 3D adaptation of Rain World's White Lizard dynamic skin camouflage.
/// Samples surrounding voxel terrain materials, continuously shifts skin color tone,
/// and computes stealth occlusion factors with ZERO heap allocations.
/// </summary>
public sealed class VoxelChromaticCamouflageEngine
{
    public Vector3 CurrentSkinTintRgb { get; private set; } = new(0.85f, 0.85f, 0.85f); // Default white
    public float CamouflageStealthFactor { get; private set; } // 0.0 = fully visible, 1.0 = completely blended into terrain
    public float AdaptationRateSlider { get; set; } = 1.0f; // SliderId.BioChromaticAdaptationRate (103)

    private Vector3 _targetSkinTintRgb;
    private float _stillnessTicks;

    /// <summary>
    /// Discrete 60Hz micro-tick update for dynamic chromatic adaptation.
    /// </summary>
    public void StepCamouflage(
        ulong microTickIndex,
        Vector3 creaturePos,
        Vector3 creatureVelocity,
        IVoxelVolume? volume)
    {
        float speed = creatureVelocity.Length();
        if (speed < 0.1f)
        {
            _stillnessTicks = MathF.Min(180.0f, _stillnessTicks + 1.0f); // Up to 3 seconds of stillness
        }
        else
        {
            _stillnessTicks = MathF.Max(0.0f, _stillnessTicks - 3.0f); // Rapidly break camo when moving
        }

        // Sample ground/wall material
        _targetSkinTintRgb = SampleTerrainTint(creaturePos, volume);

        // Smooth continuous exponential interpolation toward background tint
        float dt = 1.0f / 60.0f;
        float blendSpeed = 1.5f * Math.Clamp(AdaptationRateSlider, 0.1f, 5.0f);
        CurrentSkinTintRgb = Vector3.Lerp(CurrentSkinTintRgb, _targetSkinTintRgb, Math.Clamp(blendSpeed * dt, 0.0f, 1.0f));

        // Stealth factor peaks when color difference is small AND stillness is high
        float colorDiff = Vector3.Distance(CurrentSkinTintRgb, _targetSkinTintRgb);
        float colorMatch = Math.Clamp(1.0f - (colorDiff * 1.5f), 0.0f, 1.0f);
        float stillnessRatio = _stillnessTicks / 180.0f;

        CamouflageStealthFactor = colorMatch * stillnessRatio;
    }

    private static Vector3 SampleTerrainTint(Vector3 position, IVoxelVolume? volume)
    {
        if (volume == null) return new Vector3(0.5f, 0.5f, 0.5f);

        int bx = (int)MathF.Floor(position.X);
        int by = (int)MathF.Floor(position.Y);
        int bz = (int)MathF.Floor(position.Z);

        // Sample voxels below and around
        Voxel v = volume.GetVoxel(bx, by - 1, bz);
        if (v.IsAir) v = volume.GetVoxel(bx, by, bz);

        return GetMaterialColorRgb(v.Material);
    }

    public static Vector3 GetMaterialColorRgb(MaterialId mat) => mat switch
    {
        MaterialId.RockLimestone => new Vector3(0.82f, 0.80f, 0.72f), // Pale beige limestone
        MaterialId.RockGranite => new Vector3(0.55f, 0.45f, 0.45f),   // Pinkish granite
        MaterialId.RockBasalt => new Vector3(0.20f, 0.20f, 0.22f),    // Dark basalt
        MaterialId.SoilLoam => new Vector3(0.40f, 0.30f, 0.18f),      // Rich brown soil
        MaterialId.RockObsidian => new Vector3(0.10f, 0.10f, 0.12f),  // Glassy obsidian
        _ => new Vector3(0.5f, 0.5f, 0.5f)                            // Neutral gray
    };
}
