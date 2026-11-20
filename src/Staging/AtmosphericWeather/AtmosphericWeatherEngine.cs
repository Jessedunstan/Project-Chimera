using System;
using System.Numerics;

namespace Chimera.Staging.AtmosphericWeather;

public sealed class AtmosphericWeatherEngine
{
    public const float AirDensityKgM3 = 1.225f;
    public const float DryAdiabaticLapseRateKPerM = 0.0098f; // 9.8 K per 1,000 meters
    public const float FixedDeltaTime = 1.0f / 60.0f;
    public const float CellWidthM = 16.0f;
    public const float CellHeightM = 40.0f;

    private readonly int _dimX;
    private readonly int _dimY;
    private readonly int _dimZ;
    private readonly AtmosphericCellState[] _grid;
    private readonly float[] _terrainElevationM;

    public int DimX => _dimX;
    public int DimY => _dimY;
    public int DimZ => _dimZ;
    public int TotalCells => _dimX * _dimY * _dimZ;

    public void StepSimulationTick(ulong tick) => StepSimulation();

    public AtmosphericWeatherEngine(int dimX = 16, int dimY = 8, int dimZ = 16)
    {
        _dimX = dimX;
        _dimY = dimY;
        _dimZ = dimZ;
        _grid = new AtmosphericCellState[dimX * dimY * dimZ];
        _terrainElevationM = new float[dimX * dimZ];

        InitializeAtmosphere(293.15f, 1013.25f, 0.45f);
    }

    public void SetTerrainElevation(int x, int z, float elevationM)
    {
        if (x >= 0 && x < _dimX && z >= 0 && z < _dimZ)
        {
            _terrainElevationM[z * _dimX + x] = elevationM;
        }
    }

    public float GetTerrainElevation(int x, int z)
    {
        if (x >= 0 && x < _dimX && z >= 0 && z < _dimZ)
        {
            return _terrainElevationM[z * _dimX + x];
        }
        return 0f;
    }

    public void InitializeAtmosphere(float seaLevelTempK, float seaLevelPressureHPa, float baseHumidity)
    {
        for (int y = 0; y < _dimY; y++)
        {
            float altitudeM = y * CellHeightM;
            float tempK = seaLevelTempK - DryAdiabaticLapseRateKPerM * altitudeM;
            // Barometric formula: P = P0 * exp(-g * M * h / (R * T))
            float pressureHPa = seaLevelPressureHPa * MathF.Exp(-0.00012f * altitudeM);

            for (int z = 0; z < _dimZ; z++)
            {
                for (int x = 0; x < _dimX; x++)
                {
                    int idx = (y * _dimZ + z) * _dimX + x;
                    _grid[idx] = new AtmosphericCellState
                    {
                        TemperatureKelvin = tempK,
                        PressureHPa = pressureHPa,
                        RelativeHumidity = baseHumidity,
                        CloudDensity = 0f,
                        WindVelocity = new Vector3(2.5f, 0f, 0f), // Prevailing westerly wind
                        PrecipitationRateMmHr = 0f,
                        Phenomenon = WeatherPhenomenon.ClearSky
                    };
                }
            }
        }
    }

    public ref AtmosphericCellState GetCell(int x, int y, int z)
    {
        if (x < 0 || x >= _dimX || y < 0 || y >= _dimY || z < 0 || z >= _dimZ)
            throw new ArgumentOutOfRangeException();
        int idx = (y * _dimZ + z) * _dimX + x;
        return ref _grid[idx];
    }

    public void InjectLowPressureFront(int centerX, int centerZ, float pressureDropHPa, float moistureBoost)
    {
        for (int z = 0; z < _dimZ; z++)
        {
            for (int x = 0; x < _dimX; x++)
            {
                float dx = x - centerX;
                float dz = z - centerZ;
                float dist = MathF.Sqrt(dx * dx + dz * dz);
                float factor = MathF.Max(0f, 1.0f - dist / 6.0f);

                if (factor > 0f)
                {
                    for (int y = 0; y < _dimY; y++)
                    {
                        int idx = (y * _dimZ + z) * _dimX + x;
                        _grid[idx].PressureHPa -= pressureDropHPa * factor;
                        _grid[idx].RelativeHumidity = MathF.Min(1.0f, _grid[idx].RelativeHumidity + moistureBoost * factor);
                    }
                }
            }
        }
    }

    public void StepSimulation()
    {
        float dt = FixedDeltaTime;

        // 1. Evaluate Pressure Gradient Winds & Orographic Vertical Lift
        for (int y = 0; y < _dimY; y++)
        {
            float altitudeM = y * CellHeightM;

            for (int z = 0; z < _dimZ; z++)
            {
                for (int x = 0; x < _dimX; x++)
                {
                    int idx = (y * _dimZ + z) * _dimX + x;
                    ref var cell = ref _grid[idx];

                    // Pressure gradient force: dP / dx
                    float pLeft = (x > 0) ? _grid[(y * _dimZ + z) * _dimX + (x - 1)].PressureHPa : cell.PressureHPa;
                    float pRight = (x < _dimX - 1) ? _grid[(y * _dimZ + z) * _dimX + (x + 1)].PressureHPa : cell.PressureHPa;
                    float gradPx = (pRight - pLeft) / (2.0f * CellWidthM);

                    // Acceleration = -(1 / rho) * gradP
                    float windAccelX = -(gradPx * 100.0f) / AirDensityKgM3;
                    cell.WindVelocity.X += windAccelX * dt;
                    // Damping drag
                    cell.WindVelocity.X *= MathF.Pow(0.985f, dt * 60f);

                    // Orographic slope lift: if wind blows toward rising terrain elevation
                    float terrainCurrent = _terrainElevationM[z * _dimX + x];
                    float terrainNext = (x < _dimX - 1) ? _terrainElevationM[z * _dimX + (x + 1)] : terrainCurrent;
                    float terrainSlope = (terrainNext - terrainCurrent) / CellWidthM;

                    // Vertical lift w = u * dz/dx
                    float verticalLift = cell.WindVelocity.X * terrainSlope;
                    if (altitudeM <= terrainCurrent + 60.0f)
                    {
                        cell.WindVelocity.Y = verticalLift;
                    }

                    // 2. Thermodynamic Cloud Condensation & Rain
                    // Orographic vertical lift cools and compresses moist air adiabatically
                    float dynamicCooling = MathF.Max(0f, cell.WindVelocity.Y) * 0.8f;
                    float effectiveTempK = cell.TemperatureKelvin - dynamicCooling;

                    // Relative humidity increases as moist air is lifted and cooled
                    float dynamicRH = MathF.Min(1.0f, cell.RelativeHumidity + (MathF.Max(0f, cell.WindVelocity.Y) * 0.12f));

                    if (dynamicRH >= 0.85f)
                    {
                        // Condensation occurred! Clouds form
                        float excessMoisture = dynamicRH - 0.75f;
                        cell.CloudDensity = MathF.Min(1.0f, cell.CloudDensity + excessMoisture * 0.25f);

                        // If cloud density exceeds threshold, trigger rainfall
                        if (cell.CloudDensity > 0.20f)
                        {
                            cell.PrecipitationRateMmHr = (cell.CloudDensity - 0.20f) * 45.0f;

                            if (effectiveTempK <= 273.15f)
                            {
                                cell.Phenomenon = WeatherPhenomenon.MountainSnow;
                            }
                            else if (cell.PrecipitationRateMmHr > 20.0f)
                            {
                                cell.Phenomenon = WeatherPhenomenon.OrographicDownpour;
                            }
                            else
                            {
                                cell.Phenomenon = WeatherPhenomenon.LightDrizzle;
                            }
                        }
                    }
                    else
                    {
                        // Evaporation / Dissipation
                        cell.CloudDensity = MathF.Max(0f, cell.CloudDensity - 0.01f * dt);
                        cell.PrecipitationRateMmHr = MathF.Max(0f, cell.PrecipitationRateMmHr - 0.5f * dt);
                        if (cell.CloudDensity <= 0.05f)
                        {
                            cell.Phenomenon = WeatherPhenomenon.ClearSky;
                        }
                    }
                }
            }
        }
    }
}
