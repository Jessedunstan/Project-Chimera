using System;
using System.Numerics;
using Chimera.Core.Macro.Materials;

namespace Chimera.Staging.UnifiedPhysics.Core;

/// <summary>
/// The Unified Theory of Voxel Physics — Minimalist Cellular Automaton Engine.
/// Replaces fragmented ad-hoc mechanics (water, structural collapse, granular flow, cave-in, melting)
/// with a single, elegant, conservative lattice simulation running at 60Hz with 0 heap allocations.
/// 
/// Universal Conservation Laws:
/// - Law 1 (Conservation of Mass & Momentum): Voxels transfer mass, depth, and momentum along pressure gradients.
/// - Law 2 (Constitutive Equation of State): Governed by MaterialYieldTensor (ShearYield, CompressiveYield, MeltingPoint).
/// </summary>
public sealed class UnifiedCellularAutomatonEngine
{
    public const float Gravity = 9.81f; // Standard gravitational acceleration (m/s²)
    public const float FixedTimeStep = 1.0f / 60.0f; // 60Hz discrete tick

    private readonly int _dimX;
    private readonly int _dimY;
    private readonly int _dimZ;
    private readonly int _totalCells;

    // Pre-allocated flat buffers for zero-allocation 60Hz ticking
    private readonly VoxelPhysicsState[] _bufferA;
    private readonly VoxelPhysicsState[] _bufferB;
    private bool _useBufferA = true;

    public int DimX => _dimX;
    public int DimY => _dimY;
    public int DimZ => _dimZ;
    public int TotalCells => _totalCells;

    public ReadOnlySpan<VoxelPhysicsState> CurrentState =>
        _useBufferA ? _bufferA : _bufferB;

    public UnifiedCellularAutomatonEngine(int dimX, int dimY, int dimZ)
    {
        if (dimX <= 0 || dimY <= 0 || dimZ <= 0)
            throw new ArgumentOutOfRangeException("Dimensions must be positive.");

        _dimX = dimX;
        _dimY = dimY;
        _dimZ = dimZ;
        _totalCells = dimX * dimY * dimZ;

        _bufferA = new VoxelPhysicsState[_totalCells];
        _bufferB = new VoxelPhysicsState[_totalCells];

        // Initialize with default Air
        for (int i = 0; i < _totalCells; i++)
        {
            _bufferA[i] = VoxelPhysicsState.Air;
            _bufferB[i] = VoxelPhysicsState.Air;
        }
    }

    public int GetIndex(int x, int y, int z) => x + _dimX * (y + _dimY * z);

    public bool IsInBounds(int x, int y, int z) =>
        x >= 0 && x < _dimX && y >= 0 && y < _dimY && z >= 0 && z < _dimZ;

    public VoxelPhysicsState GetCell(int x, int y, int z)
    {
        if (!IsInBounds(x, y, z)) return VoxelPhysicsState.Air;
        return _useBufferA ? _bufferA[GetIndex(x, y, z)] : _bufferB[GetIndex(x, y, z)];
    }

    public void SetCell(int x, int y, int z, in VoxelPhysicsState state)
    {
        if (!IsInBounds(x, y, z)) return;
        int idx = GetIndex(x, y, z);
        if (_useBufferA)
            _bufferA[idx] = state;
        else
            _bufferB[idx] = state;
    }

    /// <summary>
    /// Executes one 60Hz discrete tick across the entire voxel lattice.
    /// Strictly 0 GC allocations.
    /// Returns elapsed microseconds for spatial profiling.
    /// </summary>
    public long Step(float dt = FixedTimeStep)
    {
        long startTicks = System.Diagnostics.Stopwatch.GetTimestamp();

        VoxelPhysicsState[] readBuffer = _useBufferA ? _bufferA : _bufferB;
        VoxelPhysicsState[] writeBuffer = _useBufferA ? _bufferB : _bufferA;

        // Step 1: Initialize write buffer with current states
        Array.Copy(readBuffer, writeBuffer, _totalCells);

        // Step 2: Law 2 - Constitutive Equation of State (Stress & Thermal Phase Changes)
        EvaluateConstitutiveState(readBuffer, writeBuffer);

        // Step 3: Law 1 - Universal Mass & Momentum Conservation Transfer
        SimulateMassAndMomentumTransfer(writeBuffer, dt);

        // Flip buffers
        _useBufferA = !_useBufferA;

        long endTicks = System.Diagnostics.Stopwatch.GetTimestamp();
        return (endTicks - startTicks) * 1_000_000 / System.Diagnostics.Stopwatch.Frequency;
    }

    /// <summary>
    /// Law 2: Constitutive Equation of State.
    /// Computes internal stresses (compressive overburden, cantilever shear) and evaluates thermal phase transitions.
    /// When stress > yield limit, solid matter ruptures into granular rubble.
    /// When temperature > melting point, solid/rubble melts into fluid.
    /// </summary>
    private void EvaluateConstitutiveState(VoxelPhysicsState[] current, VoxelPhysicsState[] next)
    {
        for (int z = 0; z < _dimZ; z++)
        {
            for (int x = 0; x < _dimX; x++)
            {
                // Scan column from top to bottom for compressive overburden load
                float accumulatedOverburdenKPa = 0f;

                for (int y = _dimY - 1; y >= 0; y--)
                {
                    int idx = GetIndex(x, y, z);
                    ref readonly VoxelPhysicsState cell = ref current[idx];
                    ref VoxelPhysicsState target = ref next[idx];

                    if (cell.IsAir)
                    {
                        accumulatedOverburdenKPa = 0f;
                        target.StressKPa = 0f;
                        target.PressureKPa = 0f;
                        continue;
                    }

                    var tensor = MaterialYieldTensor.Get((MaterialId)cell.MaterialId);

                    // Thermal Phase Transitions
                    if (cell.TemperatureK >= tensor.MeltingPointK && tensor.MeltingPointK > 0)
                    {
                        // Melts into fluid (e.g. Ice -> Water, Granite -> Magma)
                        target.Phase = VoxelPhase.Fluid;
                    }
                    else if (cell.IsFluid && cell.TemperatureK <= tensor.FreezingPointK && tensor.FreezingPointK > 0)
                    {
                        // Freezes into solid (e.g. Water -> Ice, Magma -> Rock)
                        target.Phase = VoxelPhase.Solid;
                    }

                    // Stress analysis for solids
                    if (target.IsSolid)
                    {
                        // Compressive stress from overburden column
                        float blockWeightKPa = (tensor.DensityKgM3 * Gravity * 1.0f) / 1000f;
                        float compressiveStressKPa = accumulatedOverburdenKPa;
                        accumulatedOverburdenKPa += blockWeightKPa;

                        // Shear stress from cantilever / unsupported overhang
                        float shearStressKPa = 0f;
                        bool unsupportedBelow = (y == 0) || current[GetIndex(x, y - 1, z)].IsAir || current[GetIndex(x, y - 1, z)].IsFluid;

                        if (unsupportedBelow)
                        {
                            // Calculate cantilever distance to nearest solid grounded pillar
                            int cantileverSpan = ComputeCantileverSpan(current, x, y, z);
                            shearStressKPa = (cantileverSpan + 1) * blockWeightKPa * 1.5f;
                        }

                        float totalStressKPa = MathF.Max(compressiveStressKPa, shearStressKPa);
                        target.StressKPa = totalStressKPa;

                        // Rupture condition: stress exceeds material yield limits
                        if (shearStressKPa > tensor.ShearYieldKPa || compressiveStressKPa > tensor.CompressiveYieldKPa)
                        {
                            // Solid fractures into mobile granular rubble!
                            target.Phase = VoxelPhase.Rubble;
                            target.Depth = VoxelPhysicsState.MaxDepth;
                            // Kinetic fracture impulse
                            target.VelocityY = -0.5f;
                            target.Flags |= VoxelCellFlags.Active;
                        }
                    }
                    else
                    {
                        accumulatedOverburdenKPa = 0f;
                    }
                }
            }
        }
    }

    /// <summary>
    /// Computes horizontal span distance from an overhang block to nearest solid pillar.
    /// </summary>
    private int ComputeCantileverSpan(VoxelPhysicsState[] grid, int startX, int startY, int startZ)
    {
        const int maxSpan = 6;
        int minDistance = maxSpan;

        // Check 4 horizontal directions (-X, +X, -Z, +Z)
        Span<(int dx, int dz)> dirs = stackalloc (int, int)[] { (-1, 0), (1, 0), (0, -1), (0, 1) };
        for (int d = 0; d < dirs.Length; d++)
        {
            var (dx, dz) = dirs[d];
            for (int step = 1; step <= maxSpan; step++)
            {
                int nx = startX + dx * step;
                int nz = startZ + dz * step;
                if (!IsInBounds(nx, startY, nz)) break;

                // Check if this column has solid support directly beneath
                if (startY > 0)
                {
                    ref readonly VoxelPhysicsState support = ref grid[GetIndex(nx, startY - 1, nz)];
                    if (support.IsSolid)
                    {
                        if (step < minDistance) minDistance = step;
                        break;
                    }
                }
            }
        }

        return minDistance;
    }

    /// <summary>
    /// Law 1: Universal Conservation of Mass & Momentum along Pressure Gradients.
    /// Runs the unified transfer equation for ALL mobile matter (fluids, sediments, falling debris).
    /// </summary>
    private void SimulateMassAndMomentumTransfer(VoxelPhysicsState[] grid, float dt)
    {
        // 1. Vertical transfer (falling under gravity & hydrostatic head)
        for (int z = 0; z < _dimZ; z++)
        {
            for (int x = 0; x < _dimX; x++)
            {
                for (int y = 0; y < _dimY - 1; y++)
                {
                    int aboveIdx = GetIndex(x, y + 1, z);
                    int belowIdx = GetIndex(x, y, z);

                    ref VoxelPhysicsState source = ref grid[aboveIdx];
                    ref VoxelPhysicsState dest = ref grid[belowIdx];

                    if (!source.IsMobile || source.MassKg <= 0.0001f) continue;

                    var sourceTensor = MaterialYieldTensor.Get((MaterialId)source.MaterialId);
                    float fullMass = sourceTensor.DensityKgM3;

                    // Check if space below can accept mass
                    if (dest.IsAir)
                    {
                        // Fall freely into void / air
                        float transferMass = source.MassKg;
                        ushort sourceMat = source.MaterialId;
                        VoxelPhase sourcePhase = source.Phase;
                        ushort sourceTemp = source.TemperatureK;

                        source.MassKg = 0f;
                        source.Depth = 0;
                        source.Phase = VoxelPhase.Gas;
                        source.MaterialId = (ushort)MaterialId.None;

                        dest.MaterialId = sourceMat;
                        dest.Phase = sourcePhase;
                        dest.MassKg = transferMass;
                        dest.Depth = (byte)Math.Clamp((int)(8f * transferMass / fullMass), 1, VoxelPhysicsState.MaxDepth);
                        dest.VelocityX = source.VelocityX;
                        dest.VelocityY = source.VelocityY - Gravity * dt;
                        dest.VelocityZ = source.VelocityZ;
                        dest.TemperatureK = sourceTemp;
                        dest.Flags |= VoxelCellFlags.Active;
                    }
                    else if (dest.IsMobile && dest.MaterialId == source.MaterialId && dest.Depth < VoxelPhysicsState.MaxDepth)
                    {
                        // Pool into existing fluid / rubble cell
                        float destCapacity = MathF.Max(0f, fullMass - dest.MassKg);
                        float transferMass = MathF.Min(source.MassKg, destCapacity);

                        if (transferMass > 0.0001f)
                        {
                            // Momentum transfer
                            float totalMass = dest.MassKg + transferMass;
                            dest.VelocityX = (dest.VelocityX * dest.MassKg + source.VelocityX * transferMass) / totalMass;
                            dest.VelocityY = (dest.VelocityY * dest.MassKg + (source.VelocityY - Gravity * dt) * transferMass) / totalMass;
                            dest.VelocityZ = (dest.VelocityZ * dest.MassKg + source.VelocityZ * transferMass) / totalMass;

                            dest.MassKg += transferMass;
                            dest.Depth = (byte)Math.Clamp((int)(8f * dest.MassKg / fullMass), 1, VoxelPhysicsState.MaxDepth);

                            source.MassKg -= transferMass;
                            source.Depth = (byte)Math.Clamp((int)(8f * source.MassKg / fullMass), 0, VoxelPhysicsState.MaxDepth);
                            if (source.MassKg <= 0.0001f)
                            {
                                source.Phase = VoxelPhase.Gas;
                                source.MaterialId = (ushort)MaterialId.None;
                                source.Depth = 0;
                            }
                        }
                    }
                }
            }
        }

        // 2. Lateral surface & pressure gradient equalization
        // Checked across 4 horizontal neighbors (-X, +X, -Z, +Z)
        Span<(int dx, int dz)> neighbors = stackalloc (int, int)[] { (-1, 0), (1, 0), (0, -1), (0, 1) };

        for (int y = 0; y < _dimY; y++)
        {
            for (int z = 0; z < _dimZ; z++)
            {
                for (int x = 0; x < _dimX; x++)
                {
                    int currIdx = GetIndex(x, y, z);
                    ref VoxelPhysicsState source = ref grid[currIdx];

                    if (!source.IsMobile || source.MassKg <= 0.0001f) continue;

                    var sourceTensor = MaterialYieldTensor.Get((MaterialId)source.MaterialId);
                    float fullMass = sourceTensor.DensityKgM3;
                    float sourceSurfaceH = y + (source.Depth + 1) / 8.0f;

                    // Evaluate flow across 4 neighbors
                    for (int n = 0; n < neighbors.Length; n++)
                    {
                        if (source.MassKg <= 0.0001f) break;

                        var (dx, dz) = neighbors[n];
                        int nx = x + dx;
                        int nz = z + dz;
                        if (!IsInBounds(nx, y, nz)) continue;

                        int neighborIdx = GetIndex(nx, y, nz);
                        ref VoxelPhysicsState dest = ref grid[neighborIdx];

                        if (dest.IsSolid) continue; // Solid blocks form impenetrable boundaries

                        // Physical invariant: Granular rubble cannot slide horizontally onto thin air without support
                        if (source.Phase == VoxelPhase.Rubble && dest.IsAir && y > 0 && grid[GetIndex(nx, y - 1, nz)].IsAir)
                        {
                            continue;
                        }

                        float destSurfaceH = dest.IsAir ? (float)y : y + (dest.Depth + 1) / 8.0f;
                        float deltaH = sourceSurfaceH - destSurfaceH;

                        // Constitutive threshold: slope must exceed material angle of repose
                        // For liquids, RestAngleTan = 0 (flows down ANY height difference)
                        // For rubble / sand, RestAngleTan = 0.65 (only slides if slope > repose angle)
                        if (deltaH <= sourceTensor.RestAngleTan * 0.5f) continue;

                        float excessSlope = deltaH - sourceTensor.RestAngleTan * 0.5f;
                        float flowConductance = 0.35f * (1.0f - sourceTensor.Viscosity);
                        float maxTransfer = (source.MassKg - (dest.IsAir ? 0f : dest.MassKg)) * 0.5f;
                        if (maxTransfer <= 0.0001f) continue;

                        float transferMass = MathF.Min(maxTransfer, source.MassKg * flowConductance * excessSlope);
                        if (transferMass <= 0.0001f) continue;

                        // Capture source attributes prior to reduction
                        ushort sourceMat = source.MaterialId;
                        VoxelPhase sourcePhase = source.Phase;
                        ushort sourceTemp = source.TemperatureK;

                        // Execute conservative mass transfer
                        source.MassKg -= transferMass;
                        source.Depth = (byte)Math.Clamp((int)(8f * source.MassKg / fullMass), 0, VoxelPhysicsState.MaxDepth);
                        if (source.MassKg <= 0.0001f)
                        {
                            source.Phase = VoxelPhase.Gas;
                            source.MaterialId = (ushort)MaterialId.None;
                            source.Depth = 0;
                        }

                        // Apply to destination
                        if (dest.IsAir)
                        {
                            dest.MaterialId = sourceMat;
                            dest.Phase = sourcePhase;
                            dest.MassKg = transferMass;
                            dest.Depth = (byte)Math.Clamp((int)(8f * transferMass / fullMass), 1, VoxelPhysicsState.MaxDepth);
                            dest.VelocityX = dx * 1.5f;
                            dest.VelocityZ = dz * 1.5f;
                            dest.TemperatureK = sourceTemp;
                            dest.Flags |= VoxelCellFlags.Active;
                        }
                        else
                        {
                            float newTotalMass = dest.MassKg + transferMass;
                            dest.VelocityX = (dest.VelocityX * dest.MassKg + dx * 1.5f * transferMass) / newTotalMass;
                            dest.VelocityZ = (dest.VelocityZ * dest.MassKg + dz * 1.5f * transferMass) / newTotalMass;
                            dest.MassKg += transferMass;
                            dest.Depth = (byte)Math.Clamp((int)(8f * dest.MassKg / fullMass), 1, VoxelPhysicsState.MaxDepth);
                        }

                        // Apply viscosity damping
                        dest.VelocityX *= (1.0f - sourceTensor.Viscosity * dt * 5.0f);
                        dest.VelocityZ *= (1.0f - sourceTensor.Viscosity * dt * 5.0f);
                    }
                }
            }
        }
    }

    /// <summary>
    /// Total mass across the entire lattice (used to verify Law 1 Conservation of Mass).
    /// </summary>
    public float CalculateTotalMassKg()
    {
        float total = 0f;
        ReadOnlySpan<VoxelPhysicsState> state = CurrentState;
        for (int i = 0; i < state.Length; i++)
        {
            total += state[i].MassKg;
        }
        return total;
    }
}
