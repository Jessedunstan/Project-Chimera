using System;
using System.Numerics;
using System.Runtime.InteropServices;
using Chimera.Core.Ecology.Agents;
using Chimera.Core.Macro.Materials;

namespace Chimera.Core.Macro.Granular;

/// <summary>
/// Unmanaged somatic/manipulation state for a granular-compacting actor (0-byte steady-state GC).
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct GranularManipulatorState
{
    public Vector3 Position;
    public float BodyMassKg;
    public float HandGripPressureN;
    public float JoyLevel;
    public int ObjectsManipulatedCount;
}

/// <summary>
/// Unified capillary-bridge cohesion &amp; pressure-sintering compaction state for BOTH Snow (SolidSnow) and Soil/Clay/Sand/Silt.
/// Unmanaged blittable struct (0-byte steady-state GC).
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct GranularClumpState
{
    public MaterialId Material;
    public byte IsStackedOnSnowman;
    public byte IsPacked;
    public float MoistureFraction;      // [0..1] optimal capillary bridge window (~0.12..0.48)
    public float TemperatureK;
    public float BulkDensityKgM3;       // Snow compacts 450 -> 1012+; Clay/Soil compacts 1500 -> 2000+
    public float CompactionRatio;       // [0..1]
    public float CohesionKpa;           // Capillary + sintered bond strength
    public float ClumpRadiusM;
    public Vector3 WorldPosition;

    public static GranularClumpState Create(
        MaterialId mat,
        Vector3 pos,
        float moisture = 0.28f,
        float tempK = 271.5f,
        bool isPacked = false)
    {
        float baseDensity = MaterialRegistry.GetProperties(mat).SolidDensity;
        float initialCompaction = isPacked ? 0.70f : 0.08f;
        return new GranularClumpState
        {
            Material = mat,
            IsStackedOnSnowman = 0,
            IsPacked = (byte)(isPacked ? 1 : 0),
            MoistureFraction = Math.Clamp(moisture, 0f, 1f),
            TemperatureK = tempK,
            BulkDensityKgM3 = baseDensity + (baseDensity * 1.25f) * initialCompaction,
            CompactionRatio = initialCompaction,
            CohesionKpa = EvaluateCapillaryCohesionKpa(mat, moisture, tempK, initialCompaction),
            ClumpRadiusM = 0.22f,
            WorldPosition = pos
        };
    }

    /// <summary>
    /// Unified first-principles capillary liquid-bridge cohesion for granular snow and wet soil/clay.
    /// Dry powder (0.0 moisture) or saturated slurry (1.0 moisture) loses cohesion;
    /// moist packing snow (~268-273.5K, 0.12-0.45 moisture) and wet clay/loam (0.20-0.55 moisture) peak cleanly.
    /// </summary>
    public static float EvaluateCapillaryCohesionKpa(MaterialId mat, float moisture, float tempK, float compactionRatio)
    {
        float m = Math.Clamp(moisture, 0f, 1f);
        // Smooth bell curve peaking around ~0.30 moisture (zero special-case material switch hacks)
        float capillaryBell = MathF.Exp(-MathF.Pow((m - 0.30f) / 0.18f, 2.0f));

        // Thermal melt/freeze modifier: snow loses cohesion above 276K (melts) or below 245K (dry brittle frost)
        var props = MaterialRegistry.GetProperties(mat);
        float meltFalloff = mat == MaterialId.SolidSnow
            ? Math.Clamp(1.0f - MathF.Max(0f, tempK - (props.MeltingPointK + 2.5f)) * 0.15f, 0.05f, 1.0f)
              * Math.Clamp((tempK - 245.0f) / 22.0f, 0.15f, 1.0f)
            : 1.0f;

        float baseScale = MathF.Max(4.0f, props.ShearYield * 0.15f);
        return baseScale * capillaryBell * meltFalloff * (0.4f + 1.6f * Math.Clamp(compactionRatio, 0f, 1f));
    }
}

/// <summary>
/// Pure C# Snow &amp; Soil/Clay Compaction, Clumping, and Autonomous Bot Snowman-Building Engine (0-byte steady-state GC).
/// Actors use physical grip pressure to scoop, roll, compact, and stack 3 clumped snowballs (Base -&gt; Torso -&gt; Head).
/// </summary>
public sealed class GranularCohesionAndCompactionEngine
{
    public const int SnowmanStageCount = 3; // 0: Base (0.62m), 1: Mid (0.46m), 2: Head (0.32m)

    private readonly GranularClumpState[] _clumps;
    private int _clumpCount;

    public int ClumpCount => _clumpCount;
    public int StackedSnowmanStages { get; private set; }
    public bool IsSnowmanComplete => StackedSnowmanStages >= SnowmanStageCount;
    public Vector3 SnowmanAnchor { get; }
    public ReadOnlySpan<GranularClumpState> Clumps => _clumps.AsSpan(0, _clumpCount);

    public GranularCohesionAndCompactionEngine(Vector3 snowmanAnchor, int maxClumps = 12)
    {
        SnowmanAnchor = snowmanAnchor;
        _clumps = new GranularClumpState[Math.Max(4, maxClumps)];
    }

    public int SpawnLooseClump(MaterialId mat, Vector3 pos, float moisture = 0.28f, float tempK = 271.5f)
    {
        if (_clumpCount >= _clumps.Length) return -1;
        int id = _clumpCount++;
        _clumps[id] = GranularClumpState.Create(mat, pos, moisture, tempK);
        return id;
    }

    /// <summary>
    /// Applies physical compressive hand/foot pressure from an actor or player to compact &amp; clump snow or soil.
    /// Returns true if cohesion is strong enough to hold a solid clump.
    /// </summary>
    public bool ApplyCompactionForce(int clumpIndex, float gripForceN, float contactAreaM2, float dtSeconds)
    {
        if ((uint)clumpIndex >= (uint)_clumpCount || gripForceN <= 0f) return false;
        ref var c = ref _clumps[clumpIndex];

        float pressureKpa = (gripForceN / MathF.Max(0.01f, contactAreaM2)) * 0.001f;
        float compactionRate = Math.Clamp(pressureKpa * 0.065f, 0.01f, 0.85f);
        c.CompactionRatio = Math.Clamp(c.CompactionRatio + compactionRate * dtSeconds, 0f, 1f);

        float baseDensity = MaterialRegistry.GetProperties(c.Material).SolidDensity;
        float maxDensity = baseDensity * 2.25f;
        c.BulkDensityKgM3 = baseDensity + (maxDensity - baseDensity) * c.CompactionRatio;
        c.CohesionKpa = GranularClumpState.EvaluateCapillaryCohesionKpa(c.Material, c.MoistureFraction, c.TemperatureK, c.CompactionRatio);

        if (c.Material == MaterialId.SolidSnow && c.CompactionRatio >= 0.55f)
        {
            c.IsPacked = 1;
        }

        if (c.CohesionKpa >= 4.0f)
        {
            c.ClumpRadiusM = Math.Clamp(c.ClumpRadiusM + 0.14f * dtSeconds, 0.22f, 0.65f);
            return true;
        }
        return false;
    }

    /// <summary>
    /// Advances autonomous bot snowman-building using a <see cref="GranularManipulatorState"/>:
    /// compacts nearby loose SolidSnow into packed clumps using HandGripPressureN and stacks Base -&gt; Mid -&gt; Head.
    /// </summary>
    public void StepBotSnowmanConstruction(ref GranularManipulatorState bot, float dtSeconds)
    {
        float gripN = MathF.Max(55.0f, MathF.Max(1.0f, bot.BodyMassKg) * 3.8f);
        bot.HandGripPressureN = gripN;
        if (StepSnowmanInternal(ref bot.Position, gripN, dtSeconds))
        {
            bot.ObjectsManipulatedCount++;
            bot.JoyLevel = Math.Clamp(bot.JoyLevel + 0.14f, 0f, 1f);
        }
    }

    /// <summary>
    /// Advances autonomous snowman-building directly for a Project Chimera <see cref="CreatureAgent"/>.
    /// </summary>
    public void StepBotSnowmanConstruction(ref CreatureAgent agent, float dtSeconds)
    {
        float massKg = agent.MassKg > 0.1f ? agent.MassKg : 70.0f;
        float gripN = MathF.Max(55.0f, massKg * 3.8f);
        if (StepSnowmanInternal(ref agent.Position, gripN, dtSeconds))
        {
            agent.Mood = Math.Clamp(agent.Mood + 0.14f, 0f, 1f);
        }
    }

    private bool StepSnowmanInternal(ref Vector3 actorPosition, float gripN, float dtSeconds)
    {
        if (IsSnowmanComplete || _clumpCount == 0) return false;

        int targetIdx = -1;
        for (int i = 0; i < _clumpCount; i++)
        {
            if (_clumps[i].IsStackedOnSnowman == 0 && _clumps[i].Material == MaterialId.SolidSnow)
            {
                targetIdx = i;
                break;
            }
        }
        if (targetIdx < 0) return false;

        ref var clump = ref _clumps[targetIdx];

        float targetRadius = StackedSnowmanStages switch
        {
            0 => 0.56f,
            1 => 0.42f,
            _ => 0.30f
        };

        // Compact & roll clump toward SnowmanAnchor
        bool clumped = ApplyCompactionForce(targetIdx, gripN, contactAreaM2: 0.035f, dtSeconds);
        Vector3 toAnchor = SnowmanAnchor - clump.WorldPosition;
        float dist = toAnchor.Length();
        if (dist > 0.25f)
        {
            Vector3 step = Vector3.Normalize(toAnchor) * (2.2f * dtSeconds);
            clump.WorldPosition += step;
            actorPosition = clump.WorldPosition - step * 1.5f;
        }

        if (clumped && clump.IsPacked != 0 && clump.ClumpRadiusM >= targetRadius && dist <= 0.6f)
        {
            float stackY = StackedSnowmanStages switch
            {
                0 => 0.45f,
                1 => 1.25f,
                _ => 1.88f
            };
            clump.WorldPosition = SnowmanAnchor + new Vector3(0f, stackY, 0f);
            clump.IsStackedOnSnowman = 1;
            StackedSnowmanStages++;
            return true;
        }

        return false;
    }
}
