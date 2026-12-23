using System;
using System.Runtime.CompilerServices;
using Chimera.Core.Voxels;

namespace Chimera.Core.Macro.Atmosphere;

/// <summary>
/// Status of the Miner's Safety Torch in the subterranean airway.
/// Snuffs out in suffocating choke damp (CO2); tilts under high draft velocity.
/// </summary>
public enum SafetyTorchState : byte
{
    BurningBright = 0,
    TiltingWithDraft = 1,
    Extinguished = 2
}

/// <summary>
/// Status of the Caged Canary used as a biological hazard sentinel in the mine.
/// Sings in fresh airflow; wobbles and distresses in choke damp or collapsed airway.
/// </summary>
public enum CagedCanaryState : byte
{
    Calm = 0,
    Singing = 1,
    Wobbling = 2,
    Distressed = 3
}

/// <summary>
/// 10Hz Physical Thermal Draft &amp; Subterranean Airway Solver (Law I Model-View Invariant, 0-byte GC alloc).
/// Calculates stack effect differential pressure: ΔP = Δρ * g * H,
/// derives airflow velocity sweeping through Intake -&gt; Drift -&gt; Sump -&gt; Chimney,
/// and models CO2 choke damp entrainment and flushing.
/// </summary>
public sealed class ThermalStackAirwaySolver
{
    // Physical Constants
    public const float Gravity = 9.81f;                  // Standard Earth gravity (m/s^2)
    public const float StandardAtmospherePa = 101325.0f; // Atmospheric pressure (Pa)
    public const float SpecificGasConstantAir = 287.058f; // J/(kg*K)
    public const float EntrainmentThresholdMs = 2.0f;   // Airflow velocity required to entrain & flush CO2

    // Nominal Geometry Offsets (Relative to anchor origin)
    public const int IntakeShaftX = -12;
    public const int IntakeShaftZ = 0;
    public const int IntakeShaftSurfaceY = 20;
    public const int IntakeShaftBottomY = -20;

    public const int HearthChamberX = 12;
    public const int HearthChamberZ = 0;
    public const int HearthChamberY = -20;

    public const int ChimneyFlueTopY = 35;
    public const int SumpPitY = -24;

    // Airway flow friction loss coefficient (Darcy-Weisbach duct friction + airway bends)
    private const float AirwayLossCoefficient = 60.0f;

    // Simulation State
    private float _ambientTemperatureKelvin = 293.15f; // 20 C
    private float _hearthTemperatureKelvin = 750.0f;   // 750 K (glowing magma/coal hearth)
    private float _chimneyHeightMeters = 55.0f;        // Nominal flue height from Y=-20 to Y=+35
    private int _breachCount = 0;
    private bool _isChimneySealed = true;
    private float _stackPressurePa = 0.0f;
    private float _draftVelocityMs = 0.0f;
    private float _sumpChokeDampConcentration = 1.0f;   // Sump starts choked with 100% dense CO2

    // CO2 Sump Seepage & Flushing Rates
    private const float SumpCo2SeepageRatePerSecond = 0.025f;
    private const float Co2EntrainmentCoefficient = 0.12f;

    public float AmbientTemperatureKelvin
    {
        get => _ambientTemperatureKelvin;
        set => _ambientTemperatureKelvin = MathF.Max(100.0f, value);
    }

    public float HearthTemperatureKelvin
    {
        get => _hearthTemperatureKelvin;
        set => _hearthTemperatureKelvin = MathF.Max(100.0f, value);
    }

    public float ChimneyHeightMeters
    {
        get => _chimneyHeightMeters;
        set => _chimneyHeightMeters = MathF.Max(1.0f, value);
    }

    public int BreachCount => _breachCount;
    public bool IsChimneySealed => _isChimneySealed;
    public float StackPressurePa => _stackPressurePa;
    public float DraftVelocityMs => _draftVelocityMs;
    public float SumpChokeDampConcentration => _sumpChokeDampConcentration;

    public ThermalStackAirwaySolver(float hearthTempK = 750.0f, float ambientTempK = 293.15f, float chimneyHeightM = 55.0f)
    {
        _hearthTemperatureKelvin = hearthTempK;
        _ambientTemperatureKelvin = ambientTempK;
        _chimneyHeightMeters = chimneyHeightM;
        _sumpChokeDampConcentration = 1.0f; // Initially flooded with toxic choke damp
        UpdateAirwayDynamics(0.0f);
        _sumpChokeDampConcentration = 1.0f; // Ensure pristine 1.0 starting concentration
    }

    /// <summary>
    /// Evaluates the physical density of dry air at atmospheric pressure and given temperature in Kelvin:
    /// rho(T) = P / (R * T)
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float CalculateAirDensity(float temperatureKelvin)
    {
        float clampedT = MathF.Max(50.0f, temperatureKelvin);
        return StandardAtmospherePa / (SpecificGasConstantAir * clampedT);
    }

    /// <summary>
    /// Explicitly sets the number of breached voxels along the chimney flue walls.
    /// A breach count &gt; 0 unseals the stack and collapses subterranean draft pressure.
    /// </summary>
    public void SetBreachCount(int breachCount)
    {
        _breachCount = Math.Max(0, breachCount);
        _isChimneySealed = (_breachCount == 0);
        UpdateAirwayDynamics(0.0f);
    }

    /// <summary>
    /// Scans the chimney flue enclosing walls in the active VoxelWorld at world origin (0, 0, 0) to detect any breaches.
    /// </summary>
    public void ScanVoxelChimneyBreaches(VoxelWorld? world)
    {
        ScanVoxelChimneyBreaches(world, 0, 0, 0);
    }

    /// <summary>
    /// Scans the chimney flue enclosing walls in the active VoxelWorld anchored around (<paramref name="originX"/>, <paramref name="originY"/>, <paramref name="originZ"/>).
    /// Interior air column: X in [originX+12..originX+13], Z in [originZ..originZ+1] from Y = originY-19 to originY+34.
    /// Surrounding flue walls: X in [originX+11, originX+14], Z in [originZ-1, originZ+2].
    /// Any missing (air) block in the flue wall is counted as a breach.
    /// </summary>
    public void ScanVoxelChimneyBreaches(VoxelWorld? world, int originX, int originY, int originZ)
    {
        if (world == null)
        {
            SetBreachCount(0);
            return;
        }

        int breaches = 0;

        // Sample along flue height from above hearth up to chimney crown
        for (int dy = -19; dy <= ChimneyFlueTopY - 1; dy++)
        {
            int y = originY + dy;

            // North / South walls: Z = originZ - 1 and Z = originZ + 2 for X in [originX+11..originX+14]
            for (int dx = 11; dx <= 14; dx++)
            {
                int x = originX + dx;
                if (world.GetVoxel(x, y, originZ - 1).IsAir) breaches++;
                if (world.GetVoxel(x, y, originZ + 2).IsAir) breaches++;
            }

            // West / East walls: X = originX + 11 and X = originX + 14 for Z in [originZ..originZ+1]
            for (int dz = 0; dz <= 1; dz++)
            {
                int z = originZ + dz;
                if (world.GetVoxel(originX + 11, y, z).IsAir) breaches++;
                if (world.GetVoxel(originX + 14, y, z).IsAir) breaches++;
            }
        }

        SetBreachCount(breaches);
    }

    /// <summary>
    /// Advances the atmosphere simulation by discrete fixed delta time (nominal dt = 0.1s for 10Hz tier).
    /// Pure arithmetic, 0 heap allocations.
    /// </summary>
    public void Step10Hz(float dt = 0.1f)
    {
        UpdateAirwayDynamics(dt);
    }

    /// <summary>
    /// Deterministic 60Hz micro-tick entry point advancing the 10Hz solver every 6th tick.
    /// Zero heap allocations.
    /// </summary>
    public void StepMicroTick(ulong microTick)
    {
        if ((microTick % 6UL) == 0UL)
        {
            UpdateAirwayDynamics(0.1f);
        }
    }

    /// <summary>
    /// Computes stack pressure differential, resulting draft velocity, and CO2 sump entrainment.
    /// </summary>
    private void UpdateAirwayDynamics(float dt)
    {
        // 1. Calculate Air Densities (kg/m^3)
        float ambientDensity = CalculateAirDensity(_ambientTemperatureKelvin);
        float flueDensity = CalculateAirDensity(_hearthTemperatureKelvin);
        float deltaDensity = MathF.Max(0.0f, ambientDensity - flueDensity);

        // 2. Stack Pressure Differential: ΔP = Δρ * g * H
        float idealStackPressure = deltaDensity * Gravity * _chimneyHeightMeters;

        // 3. Flue Breach Short-Circuit Attenuation
        if (_breachCount > 0)
        {
            // Air short-circuits through the breach, collapsing subterranean airway suction
            float breachFraction = MathF.Min(1.0f, _breachCount * 0.25f);
            float pressureRetention = MathF.Max(0.01f, 1.0f - (breachFraction * 0.95f));
            _stackPressurePa = idealStackPressure * pressureRetention;
        }
        else
        {
            _stackPressurePa = idealStackPressure;
        }

        // 4. Draft Velocity Derivation (Bernoulli / Darcy-Weisbach flow through mine airway)
        // v = sqrt( (2 * ΔP) / (rho_ambient * (1 + K_loss)) )
        float drivingPressure = MathF.Max(0.0f, _stackPressurePa);
        float denominator = ambientDensity * (1.0f + AirwayLossCoefficient);
        _draftVelocityMs = MathF.Sqrt((2.0f * drivingPressure) / denominator);

        // 5. Choke Damp (CO2) Entrainment & Flushing in Sump Pit
        _sumpChokeDampConcentration += SumpCo2SeepageRatePerSecond * dt;

        // When draft velocity exceeds 2.0 m/s threshold, airflow entrains and sweeps CO2 out the stack
        if (_draftVelocityMs > EntrainmentThresholdMs)
        {
            float excessVelocity = _draftVelocityMs - EntrainmentThresholdMs;
            float flushRate = excessVelocity * Co2EntrainmentCoefficient;
            _sumpChokeDampConcentration -= flushRate * dt;
        }

        // Clamp concentration between 0.0 (fresh air) and 1.0 (dense fatal choke damp)
        if (_sumpChokeDampConcentration < 0.0f) _sumpChokeDampConcentration = 0.0f;
        else if (_sumpChokeDampConcentration > 1.0f) _sumpChokeDampConcentration = 1.0f;
    }

    /// <summary>
    /// Evaluates the visual and physical state of the Miner's Safety Torch at a given world position (origin 0,0,0).
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public SafetyTorchState EvaluateTorchState(float worldX, float worldY, float worldZ)
    {
        return EvaluateTorchState(worldX, worldY, worldZ, 0.0f, 0.0f, 0.0f);
    }

    /// <summary>
    /// Evaluates the visual and physical state of the Miner's Safety Torch relative to an anchored sump pit origin.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public SafetyTorchState EvaluateTorchState(
        float worldX, float worldY, float worldZ,
        float originX, float originY, float originZ)
    {
        float relX = worldX - originX;
        float relY = worldY - originY;
        float relZ = worldZ - originZ;
        bool isInSumpZone = (relX >= -4.0f && relX <= 4.0f && relZ >= -4.0f && relZ <= 4.0f && relY <= -21.0f);

        if (isInSumpZone && _sumpChokeDampConcentration > 0.35f)
        {
            return SafetyTorchState.Extinguished; // Choke damp suffocates flame
        }

        if (_draftVelocityMs > 1.5f)
        {
            return SafetyTorchState.TiltingWithDraft; // Flame deflected horizontally by airway wind
        }

        return SafetyTorchState.BurningBright;
    }

    /// <summary>
    /// Evaluates the biological hazard response of the Caged Canary at a given world position (origin 0,0,0).
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public CagedCanaryState EvaluateCanaryState(float worldX, float worldY, float worldZ)
    {
        return EvaluateCanaryState(worldX, worldY, worldZ, 0.0f, 0.0f, 0.0f);
    }

    /// <summary>
    /// Evaluates the biological hazard response of the Caged Canary relative to an anchored sump pit origin.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public CagedCanaryState EvaluateCanaryState(
        float worldX, float worldY, float worldZ,
        float originX, float originY, float originZ)
    {
        float relX = worldX - originX;
        float relY = worldY - originY;
        float relZ = worldZ - originZ;
        bool isInSumpZone = (relX >= -4.0f && relX <= 4.0f && relZ >= -4.0f && relZ <= 4.0f && relY <= -21.0f);

        if (isInSumpZone && _sumpChokeDampConcentration > 0.50f)
        {
            return CagedCanaryState.Distressed;
        }

        if (isInSumpZone && _sumpChokeDampConcentration > 0.15f)
        {
            return CagedCanaryState.Wobbling;
        }

        if (!_isChimneySealed)
        {
            return CagedCanaryState.Wobbling; // Agitated by collapsed draft and stagnant airway
        }

        if (_draftVelocityMs > EntrainmentThresholdMs)
        {
            return CagedCanaryState.Singing; // Healthy, vocalizing in brisk clean draft
        }

        return CagedCanaryState.Calm;
    }
}
