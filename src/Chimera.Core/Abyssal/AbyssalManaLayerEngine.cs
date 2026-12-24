using System;
using System.Numerics;
using System.Runtime.InteropServices;
using Chimera.Core.Common;
using Chimera.Core.Macro.Geology;
using Chimera.Core.Macro.Materials;
using Chimera.Core.MathEngine;
using Chimera.Core.Voxels;

namespace Chimera.Core.Abyssal;

/// <summary>
/// Stratigraphic zone classification within the 2+ mile abyssal endgame layer (REQ-PRT-05).
/// </summary>
public enum AbyssalStratumZone : byte
{
    AboveAbyss = 0,
    AbyssalCavernAir = 1,
    AbyssalMagma = 2,       // Glowing purple mana-rich magma pools at 2+ miles depth
    AbyssalCrustRock = 3,   // Obsidian/Slade shelf cradling the abyssal magma pools
    PureManaLake = 4,       // Pure incandescent mana lake directly beneath the magma band
    TripleBarrier = 5,      // 3 impassable barrier walls spaced 2m apart, 100m below magma
    BarrierInterstice = 6,  // 1m sealed gap between barrier walls (still protected)
    BelowMapBottom = 7      // Hard clamp zone below the 3rd barrier wall
}

/// <summary>
/// Immutable configuration defining exact physical depths and barrier geometry for REQ-PRT-05.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public readonly struct AbyssalManaLayerSettings
{
    /// <summary>2 miles in meters = 3,218.688 m; default start depth sits cleanly past 2 miles at 3,220 m.</summary>
    public const float TwoMilesMeters = 3218.688f;

    public readonly float AbyssalMagmaDepthMeters;
    public readonly float MagmaBandThicknessMeters;
    public readonly float BottomBelowMagmaMeters;
    public readonly int BarrierWallCount;
    public readonly float BarrierSpacingMeters;
    public readonly float AbyssalMagmaTempKelvin;
    public readonly float PureManaLakeTempKelvin;

    public AbyssalManaLayerSettings(
        float abyssalMagmaDepthMeters,
        float magmaBandThicknessMeters,
        float bottomBelowMagmaMeters,
        int barrierWallCount,
        float barrierSpacingMeters,
        float abyssalMagmaTempKelvin,
        float pureManaLakeTempKelvin)
    {
        AbyssalMagmaDepthMeters = MathF.Max(TwoMilesMeters, abyssalMagmaDepthMeters);
        MagmaBandThicknessMeters = Math.Clamp(magmaBandThicknessMeters, 4.0f, 32.0f);
        BottomBelowMagmaMeters = Math.Clamp(bottomBelowMagmaMeters, 40.0f, 250.0f);
        BarrierWallCount = Math.Clamp(barrierWallCount, 3, 5);
        BarrierSpacingMeters = Math.Clamp(barrierSpacingMeters, 1.0f, 8.0f);
        AbyssalMagmaTempKelvin = Math.Clamp(abyssalMagmaTempKelvin, 1100.0f, 2400.0f);
        PureManaLakeTempKelvin = Math.Clamp(pureManaLakeTempKelvin, 340.0f, 950.0f);
    }

    public static AbyssalManaLayerSettings Default => new(
        abyssalMagmaDepthMeters: 3220.0f,
        magmaBandThicknessMeters: 14.0f,
        bottomBelowMagmaMeters: 100.0f,
        barrierWallCount: 3,
        barrierSpacingMeters: 2.0f,
        abyssalMagmaTempKelvin: 1520.0f,
        pureManaLakeTempKelvin: 485.0f);
}

/// <summary>
/// Unmanaged deterministic sample returned for any world coordinate inside the abyssal strata.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public struct AbyssalStratumSample
{
    public AbyssalStratumZone Zone;
    public MaterialId Material;
    public float DepthMeters;
    public float ManaConcentration01;
    public float PurpleGlowIntensity01;
    public float TemperatureKelvin;
    public sbyte TripleBarrierLayerIndex; // 0, 1, 2 for the 3 barrier walls; -1 otherwise
    public bool IsImpassable;
    public bool IsFluid;
}

/// <summary>
/// Lock-free unmanaged snapshot of abyssal depth telemetry, magma pools, pure mana lake, and triple-barrier status.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public struct AbyssalManaLayerSnapshot
{
    public ulong MicroTick;
    public float HeroDepthMeters;
    public float AbyssalMagmaHorizonWorldY;
    public float PureManaLakeTopWorldY;
    public float TripleBarrierTopWorldY;
    public float TripleBarrierBottomWorldY;
    public AbyssalStratumZone HeroZone;
    public float LocalManaConcentration01;
    public float LocalPurpleGlow01;
    public float MagmaPulsePhase01;
    public int TripleBarrierClampCount;
    public bool IsInAbyssalZone;
    public bool IsInAbyssalMagma;
    public bool IsInPureManaLake;
    public bool IsAtTripleBarrier;
}

/// <summary>
/// Pure C# 60Hz deterministic engine for the 2+ mile abyssal endgame strata (REQ-PRT-05):
/// - Glowing purple mana-rich magma pools (<see cref="AbyssalStratumZone.AbyssalMagma"/>) at 2+ miles depth.
/// - Pure mana lake (<see cref="AbyssalStratumZone.PureManaLake"/>) beneath the magma crust/pools.
/// - Map bottom <c>100 m</c> below the magma consisting of <c>3</c> impassable <see cref="AbyssalStratumZone.TripleBarrier"/>
///   walls spaced <c>2 m</c> apart.
/// Zero <c>Godot.*</c>, zero <c>System.Random</c>, and 0-byte steady-state GC.
/// </summary>
public sealed class AbyssalManaLayerEngine
{
    private ulong _worldSeed = 0x3249654F4F44954UL;
    private Chimera.Core.MathEngine.DeterministicPrng _prng = new(0xAB755A1044A4A05UL);
    private int _tripleBarrierClampCount;
    private float _magmaPulsePhase01;

    public ulong WorldSeed => _worldSeed;
    public int TripleBarrierClampCount => _tripleBarrierClampCount;

    public void Reset(ulong worldSeed)
    {
        _worldSeed = worldSeed == 0 ? 0x3249654F4F44954UL : worldSeed;
        _prng = new Chimera.Core.MathEngine.DeterministicPrng(_worldSeed ^ 0xAB755A1044A4A05UL);
        _tripleBarrierClampCount = 0;
        _magmaPulsePhase01 = 0.0f;
    }

    /// <summary>Computes the world-Y coordinate of the abyssal magma pool top horizon for a given surface elevation.</summary>
    public static float GetAbyssalMagmaHorizonWorldY(int surfaceY, in AbyssalManaLayerSettings settings) =>
        surfaceY - settings.AbyssalMagmaDepthMeters;

    /// <summary>Computes the world-Y coordinate of the pure mana lake surface directly beneath the abyssal magma band.</summary>
    public static float GetPureManaLakeTopWorldY(int surfaceY, in AbyssalManaLayerSettings settings) =>
        GetAbyssalMagmaHorizonWorldY(surfaceY, in settings) - settings.MagmaBandThicknessMeters;

    /// <summary>Computes the world-Y coordinate of the top wall (index 0) of the TripleBarrier 100m below magma.</summary>
    public static float GetTripleBarrierTopWorldY(int surfaceY, in AbyssalManaLayerSettings settings) =>
        GetAbyssalMagmaHorizonWorldY(surfaceY, in settings) - settings.BottomBelowMagmaMeters;

    /// <summary>Computes the exact world-Y coordinate of barrier wall index <paramref name="wallIndex"/> (0..2, spaced 2m apart).</summary>
    public static float GetTripleBarrierWallWorldY(int surfaceY, int wallIndex, in AbyssalManaLayerSettings settings) =>
        GetTripleBarrierTopWorldY(surfaceY, in settings) - (wallIndex * settings.BarrierSpacingMeters);

    /// <summary>
    /// Deterministically samples the 2+ mile abyssal stratum at world coordinates <paramref name="(worldX, worldY, worldZ)"/>
    /// relative to <paramref name="surfaceY"/>. Zero heap allocations.
    /// </summary>
    public AbyssalStratumSample SampleStratum(
        int worldX,
        int worldY,
        int worldZ,
        int surfaceY,
        in AbyssalManaLayerSettings settings)
    {
        float depthMeters = surfaceY - worldY;
        float magmaTopY = GetAbyssalMagmaHorizonWorldY(surfaceY, in settings);
        float lakeTopY = GetPureManaLakeTopWorldY(surfaceY, in settings);
        float barrierTopY = GetTripleBarrierTopWorldY(surfaceY, in settings);
        float barrierBottomY = barrierTopY - ((settings.BarrierWallCount - 1) * settings.BarrierSpacingMeters);

        // Above the 2-mile threshold (leave 16m cavern headroom above magma horizon)
        if (worldY > magmaTopY + 16.0f)
        {
            return new AbyssalStratumSample
            {
                Zone = AbyssalStratumZone.AboveAbyss,
                Material = MaterialId.None,
                DepthMeters = depthMeters,
                TripleBarrierLayerIndex = -1
            };
        }

        // Triple-Barrier Floor: 3 impassable barrier walls spaced 2m apart, 100m below the magma
        if (worldY <= barrierTopY + 0.5f)
        {
            for (int w = 0; w < settings.BarrierWallCount; w++)
            {
                float wallY = barrierTopY - (w * settings.BarrierSpacingMeters);
                if (MathF.Abs(worldY - wallY) <= 0.5f)
                {
                    return new AbyssalStratumSample
                    {
                        Zone = AbyssalStratumZone.TripleBarrier,
                        Material = MaterialId.RockSlade,
                        DepthMeters = depthMeters,
                        ManaConcentration01 = 0.0f,
                        PurpleGlowIntensity01 = 0.12f,
                        TemperatureKelvin = 310.0f,
                        TripleBarrierLayerIndex = (sbyte)w,
                        IsImpassable = true,
                        IsFluid = false
                    };
                }
            }

            if (worldY >= barrierBottomY - 0.5f)
            {
                return new AbyssalStratumSample
                {
                    Zone = AbyssalStratumZone.BarrierInterstice,
                    Material = MaterialId.RockObsidian,
                    DepthMeters = depthMeters,
                    ManaConcentration01 = 0.0f,
                    PurpleGlowIntensity01 = 0.05f,
                    TemperatureKelvin = 315.0f,
                    TripleBarrierLayerIndex = -1,
                    IsImpassable = true,
                    IsFluid = false
                };
            }

            return new AbyssalStratumSample
            {
                Zone = AbyssalStratumZone.BelowMapBottom,
                Material = MaterialId.RockSlade,
                DepthMeters = depthMeters,
                ManaConcentration01 = 0.0f,
                PurpleGlowIntensity01 = 0.0f,
                TemperatureKelvin = 293.0f,
                TripleBarrierLayerIndex = -1,
                IsImpassable = true,
                IsFluid = false
            };
        }

        // Pure Mana Lake: sits directly beneath the abyssal magma pools down to the TripleBarrier floor
        if (worldY <= lakeTopY)
        {
            float eddyNoise = DeterministicNoise3D.Noise3D(_worldSeed ^ 0x504D414EUL, worldX * 0.045f, worldY * 0.03f, worldZ * 0.045f);
            float purity = Math.Clamp(0.88f + 0.12f * eddyNoise, 0.72f, 1.0f);
            return new AbyssalStratumSample
            {
                Zone = AbyssalStratumZone.PureManaLake,
                Material = MaterialId.LiquidWater, // Liquid fluid carrier charged with pure incandescent mana
                DepthMeters = depthMeters,
                ManaConcentration01 = purity,
                PurpleGlowIntensity01 = 0.75f + 0.25f * purity,
                TemperatureKelvin = settings.PureManaLakeTempKelvin,
                TripleBarrierLayerIndex = -1,
                IsImpassable = false,
                IsFluid = true
            };
        }

        // Glowing Purple Mana-Rich Magma Pools at 2+ miles depth (sitting above the pure mana lake)
        if (worldY <= magmaTopY)
        {
            float poolNoise = DeterministicNoise3D.Noise2D(_worldSeed ^ 0x41425953UL, worldX * 0.05f, worldZ * 0.05f);
            bool isMagmaPool = poolNoise > -0.28f; // ~64% area covered by connected glowing purple magma pools, ~36% obsidian/slade shelves
            if (isMagmaPool)
            {
                float manaRichness = Math.Clamp(0.75f + 0.25f * poolNoise, 0.55f, 1.0f);
                return new AbyssalStratumSample
                {
                    Zone = AbyssalStratumZone.AbyssalMagma,
                    Material = MaterialId.LiquidMagma,
                    DepthMeters = depthMeters,
                    ManaConcentration01 = manaRichness,
                    PurpleGlowIntensity01 = 0.85f + 0.15f * manaRichness,
                    TemperatureKelvin = settings.AbyssalMagmaTempKelvin,
                    TripleBarrierLayerIndex = -1,
                    IsImpassable = false,
                    IsFluid = true
                };
            }

            return new AbyssalStratumSample
            {
                Zone = AbyssalStratumZone.AbyssalCrustRock,
                Material = MaterialId.RockObsidian,
                DepthMeters = depthMeters,
                ManaConcentration01 = 0.30f,
                PurpleGlowIntensity01 = 0.22f,
                TemperatureKelvin = 740.0f,
                TripleBarrierLayerIndex = -1,
                IsImpassable = false,
                IsFluid = false
            };
        }

        // Cavern airspace immediately above the glowing purple magma pools
        return new AbyssalStratumSample
        {
            Zone = AbyssalStratumZone.AbyssalCavernAir,
            Material = MaterialId.None,
            DepthMeters = depthMeters,
            ManaConcentration01 = 0.40f,
            PurpleGlowIntensity01 = 0.35f,
            TemperatureKelvin = 420.0f,
            TripleBarrierLayerIndex = -1,
            IsImpassable = false,
            IsFluid = false
        };
    }

    /// <summary>
    /// Enforces the impassable <see cref="AbyssalStratumZone.TripleBarrier"/> floor on any entity position/velocity.
    /// Returns true if the entity hit and was clamped above the barrier floor.
    /// </summary>
    public bool EnforceTripleBarrierFloor(
        ref Vector3 position,
        ref Vector3 velocity,
        int surfaceY,
        in AbyssalManaLayerSettings settings)
    {
        float barrierTopY = GetTripleBarrierTopWorldY(surfaceY, in settings);
        float minAllowedY = barrierTopY + 1.0f;
        if (position.Y < minAllowedY)
        {
            position.Y = minAllowedY;
            if (velocity.Y < 0.0f) velocity.Y = 0.0f;
            _tripleBarrierClampCount++;
            return true;
        }
        return false;
    }

    /// <summary>
    /// Stamps a deterministic local voxel column slice of the abyssal magma pool, pure mana lake, and
    /// 3x2m triple-barrier floor into a writable <see cref="VoxelWorld"/> (e.g., for testing or deep shaft rendering).
    /// </summary>
    public int StampAbyssalProbeColumn(
        VoxelWorld? world,
        int worldX,
        int worldZ,
        int surfaceY,
        in AbyssalManaLayerSettings settings)
    {
        if (world == null) return 0;
        int minY = (int)MathF.Floor(GetTripleBarrierWallWorldY(surfaceY, settings.BarrierWallCount - 1, in settings));
        int maxY = (int)MathF.Ceiling(GetAbyssalMagmaHorizonWorldY(surfaceY, in settings)) + 4;
        int written = 0;

        for (int y = minY; y <= maxY; y++)
        {
            AbyssalStratumSample s = SampleStratum(worldX, y, worldZ, surfaceY, in settings);
            Voxel v = s.Zone switch
            {
                AbyssalStratumZone.AbyssalMagma => Voxel.CreateFluid(MaterialId.LiquidMagma, (ushort)s.TemperatureKelvin, bioluminescence: 245, fluidVolume: 255),
                AbyssalStratumZone.PureManaLake => Voxel.CreateFluid(MaterialId.LiquidWater, (ushort)s.TemperatureKelvin, bioluminescence: 220, fluidVolume: 255),
                AbyssalStratumZone.TripleBarrier => Voxel.CreateSolid(MaterialId.RockSlade, (ushort)s.TemperatureKelvin, bioluminescence: 40),
                AbyssalStratumZone.AbyssalCrustRock => Voxel.CreateSolid(MaterialId.RockObsidian, (ushort)s.TemperatureKelvin, bioluminescence: 64),
                _ => Voxel.Air
            };
            if (world.SetVoxel(worldX, y, worldZ, in v))
            {
                written++;
            }
        }
        return written;
    }

    /// <summary>
    /// Steps the abyssal engine for one deterministic 60Hz micro-tick and publishes the lock-free snapshot.
    /// Zero heap allocations.
    /// </summary>
    public AbyssalManaLayerSnapshot StepMicroTick(
        ulong microTick,
        ref Vector3 heroPosition,
        ref Vector3 heroVelocity,
        int surfaceY,
        in AbyssalManaLayerSettings settings,
        out AbyssalStratumSample heroSample)
    {
        float jitter = _prng.NextFloat01() * 0.04f;
        _magmaPulsePhase01 = Math.Clamp(0.5f + 0.5f * MathF.Sin(microTick * 0.055f) + jitter, 0.0f, 1.0f);

        EnforceTripleBarrierFloor(ref heroPosition, ref heroVelocity, surfaceY, in settings);

        int hx = (int)MathF.Floor(heroPosition.X);
        int hy = (int)MathF.Floor(heroPosition.Y);
        int hz = (int)MathF.Floor(heroPosition.Z);
        heroSample = SampleStratum(hx, hy, hz, surfaceY, in settings);

        float magmaY = GetAbyssalMagmaHorizonWorldY(surfaceY, in settings);
        float lakeY = GetPureManaLakeTopWorldY(surfaceY, in settings);
        float barrierTopY = GetTripleBarrierTopWorldY(surfaceY, in settings);
        float barrierBottomY = GetTripleBarrierWallWorldY(surfaceY, settings.BarrierWallCount - 1, in settings);

        return new AbyssalManaLayerSnapshot
        {
            MicroTick = microTick,
            HeroDepthMeters = surfaceY - heroPosition.Y,
            AbyssalMagmaHorizonWorldY = magmaY,
            PureManaLakeTopWorldY = lakeY,
            TripleBarrierTopWorldY = barrierTopY,
            TripleBarrierBottomWorldY = barrierBottomY,
            HeroZone = heroSample.Zone,
            LocalManaConcentration01 = heroSample.ManaConcentration01,
            LocalPurpleGlow01 = heroSample.PurpleGlowIntensity01,
            MagmaPulsePhase01 = _magmaPulsePhase01,
            TripleBarrierClampCount = _tripleBarrierClampCount,
            IsInAbyssalZone = heroSample.DepthMeters >= AbyssalManaLayerSettings.TwoMilesMeters,
            IsInAbyssalMagma = heroSample.Zone == AbyssalStratumZone.AbyssalMagma,
            IsInPureManaLake = heroSample.Zone == AbyssalStratumZone.PureManaLake,
            IsAtTripleBarrier = heroSample.Zone is AbyssalStratumZone.TripleBarrier or AbyssalStratumZone.BarrierInterstice or AbyssalStratumZone.BelowMapBottom
        };
    }
}
