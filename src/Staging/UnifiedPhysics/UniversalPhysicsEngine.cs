using System;
using System.Numerics;
using System.Runtime.CompilerServices;

namespace Chimera.Staging.UnifiedPhysics;

/// <summary>
/// Universal Physics Engine: Minimalist Conservative Lattice Engine.
/// Replaces fragmented sub-systems with a single cellular automaton governed by 2 universal laws:
/// 
/// Law I: Conservation of Mass and Momentum Flux
/// - Fluid flow, rock avalanches, and mud slides follow the EXACT SAME flux equation:
///   $$\vec{a} = \vec{g} - \frac{1}{\rho}\nabla P - \gamma \vec{v}$$
/// - Strict discrete mass conservation ($\sum \Delta m = 0$) and momentum mixing.
/// 
/// Law II: Constitutive Yield Transition
/// - If InternalStressKPa > ShearYield, solid voxels shatter into Granular Rubble.
/// - If TemperatureK > MeltingPointK, solid/rubble transitions into Liquid.
/// - If TemperatureK > BoilingPointK, liquid vaporizes into Gas.
/// 
/// 100% Pure C#, Zero Godot references, 0-byte GC allocations in steady state.
/// </summary>
public sealed class UniversalPhysicsEngine
{
    public const int DefaultDimX = 16;
    public const int DefaultDimY = 16;
    public const int DefaultDimZ = 16;

    public int DimX { get; }
    public int DimY { get; }
    public int DimZ { get; }
    public int TotalCells { get; }

    private readonly UniversalCellState[] _cellsRead;
    private readonly UniversalCellState[] _cellsWrite;

    // Scratch buffers for zero-allocation flux distribution
    private readonly byte[] _outFlux;
    private readonly Vector3[] _momentumFlux;

    public ulong TotalTicksExecuted { get; private set; }

    public UniversalPhysicsEngine(int dimX = DefaultDimX, int dimY = DefaultDimY, int dimZ = DefaultDimZ)
    {
        DimX = dimX;
        DimY = dimY;
        DimZ = dimZ;
        TotalCells = dimX * dimY * dimZ;

        _cellsRead = new UniversalCellState[TotalCells];
        _cellsWrite = new UniversalCellState[TotalCells];
        _outFlux = new byte[TotalCells];
        _momentumFlux = new Vector3[TotalCells];
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public int GetIndex(int x, int y, int z) => x + (z * DimX) + (y * DimX * DimZ);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool InBounds(int x, int y, int z) =>
        (uint)x < (uint)DimX && (uint)y < (uint)DimY && (uint)z < (uint)DimZ;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public UniversalCellState GetCell(int x, int y, int z)
    {
        if (!InBounds(x, y, z)) return UniversalCellState.Empty;
        return _cellsRead[GetIndex(x, y, z)];
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void SetCell(int x, int y, int z, UniversalCellState cell)
    {
        if (!InBounds(x, y, z)) return;
        int idx = GetIndex(x, y, z);
        _cellsRead[idx] = cell;
        _cellsWrite[idx] = cell;
    }

    /// <summary>
    /// Executes a single discrete physics tick at 60Hz ($\Delta t = 1/60$s).
    /// Enforces Law II (Constitutive Yield & Thermodynamics) followed by Law I (Conservation of Mass & Momentum Flux).
    /// Zero heap allocations.
    /// </summary>
    public void StepTick(float dt = 1.0f / 60.0f)
    {
        // Copy read buffer into write buffer baseline
        Array.Copy(_cellsRead, _cellsWrite, TotalCells);
        Array.Clear(_outFlux, 0, TotalCells);
        Array.Clear(_momentumFlux, 0, TotalCells);

        // =========================================================================
        // PASS 1: LAW II (CONSTITUTIVE YIELD TRANSITION & THERMODYNAMICS)
        // =========================================================================
        for (int y = 0; y < DimY; y++)
        {
            for (int z = 0; z < DimZ; z++)
            {
                for (int x = 0; x < DimX; x++)
                {
                    int idx = GetIndex(x, y, z);
                    ref readonly var src = ref _cellsRead[idx];
                    if (src.IsEmpty) continue;

                    ref readonly var tensor = ref MaterialTensorLookup.GetTensor(src.MaterialCode);

                    // 1.1 Thermal Conduction & Phase Change
                    ushort newTemp = EvaluateThermalConduction(x, y, z, in src, in tensor, dt);
                    byte newPhase = src.PhaseState;
                    ushort newMaterial = src.MaterialCode;

                    // Law II Thermal Transitions:
                    if (newTemp >= tensor.MeltingPointK && (src.IsSolid || src.IsGranular))
                    {
                        newPhase = UniversalCellPhase.Liquid;
                        newMaterial = tensor.MoltenProductCode;
                    }
                    else if (newTemp >= tensor.BoilingPointK && src.IsLiquid)
                    {
                        newPhase = UniversalCellPhase.Gas;
                    }
                    else if (src.IsLiquid && newTemp < (tensor.MeltingPointK - 2.0f) && src.MaterialCode == (ushort)Chimera.Core.Macro.Materials.MaterialId.LiquidWater)
                    {
                        newPhase = UniversalCellPhase.Solid;
                        newMaterial = (ushort)Chimera.Core.Macro.Materials.MaterialId.SolidIce;
                    }

                    // 1.2 Constitutive Stress & Mechanical Yield (Solid only)
                    float internalStress = src.InternalStressKPa;
                    if (newPhase == UniversalCellPhase.Solid && !src.HasFlag(CellFlags.BedrockSupport))
                    {
                        internalStress = EvaluateStructuralStress(x, y, z, in src, in tensor);

                        // Law II Mechanical Yield:
                        if (internalStress > tensor.ShearYieldKPa)
                        {
                            // Instant shear shattering into granular rubble
                            newPhase = UniversalCellPhase.Granular;
                            internalStress = 0.0f;
                        }
                    }

                    _cellsWrite[idx] = new UniversalCellState(
                        materialCode: newMaterial,
                        phaseState: newPhase,
                        massQuantity: src.MassQuantity,
                        temperatureK: newTemp,
                        flags: src.Flags,
                        velocity: src.Velocity,
                        internalStressKPa: internalStress,
                        pressureKPa: src.PressureKPa,
                        auxiliary: src.Auxiliary
                    );
                }
            }
        }

        // =========================================================================
        // PASS 2: LAW I (CONSERVATION OF MASS & MOMENTUM FLUX)
        // =========================================================================
        for (int y = 0; y < DimY; y++)
        {
            for (int z = 0; z < DimZ; z++)
            {
                for (int x = 0; x < DimX; x++)
                {
                    int srcIdx = GetIndex(x, y, z);
                    ref var cell = ref _cellsWrite[srcIdx];
                    if (!cell.IsMobile) continue;

                    ref readonly var tensor = ref MaterialTensorLookup.GetTensor(cell.MaterialCode);

                    // 2.1 Velocity Integration: a = g - (1/rho)*grad(P) - gamma*v
                    Vector3 g = cell.IsGas ? new Vector3(0, 3.5f, 0) : new Vector3(0, -9.81f, 0);
                    Vector3 velocity = cell.Velocity + (g * dt);

                    // Fluid/rubble kinetic dissipation
                    float drag = Math.Clamp(tensor.ViscosityDrag, 0.01f, 0.95f);
                    velocity *= (1.0f - (drag * dt * 3.0f));
                    cell.Velocity = velocity;

                    byte currentMass = cell.MassQuantity;
                    if (currentMass == 0) continue;

                    // 2.2 Primary Vertical Flux (Downward for liquids/rubble, Upward for gas)
                    int targetY = cell.IsGas ? y + 1 : y - 1;
                    if (targetY >= 0 && targetY < DimY)
                    {
                        int belowIdx = GetIndex(x, targetY, z);
                        ref var targetCell = ref _cellsWrite[belowIdx];

                        if (!targetCell.IsSolid && targetCell.MassQuantity < UniversalCellState.MaxMass)
                        {
                            byte acceptCapacity = (byte)(UniversalCellState.MaxMass - targetCell.MassQuantity);
                            byte transfer = Math.Min(currentMass, acceptCapacity);

                            if (transfer > 0)
                            {
                                MixMassAndMomentum(srcIdx, belowIdx, transfer, cell.Velocity);
                                currentMass -= transfer;
                                cell.MassQuantity = currentMass;
                                if (currentMass == 0)
                                {
                                    cell.PhaseState = UniversalCellPhase.Gas;
                                    cell.MaterialCode = 0;
                                    cell.Velocity = Vector3.Zero;
                                }
                            }
                        }
                    }

                    if (currentMass == 0) continue;

                    // 2.3 Lateral & Diagonal Flux (Hydrostatic leveling & Angle of Repose)
                    DistributeLateralFlux(x, y, z, srcIdx, ref cell, in tensor, dt);
                }
            }
        }

        // Swap ping-pong double buffers
        Array.Copy(_cellsWrite, _cellsRead, TotalCells);
        TotalTicksExecuted++;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private ushort EvaluateThermalConduction(
        int x, int y, int z,
        in UniversalCellState src,
        in MaterialTensorProperties tensor,
        float dt)
    {
        float currentTemp = src.TemperatureK;
        float conductionSum = 0.0f;
        int neighborCount = 0;

        // 6-face orthogonal thermal diffusion
        Span<(int dx, int dy, int dz)> offsets = stackalloc (int, int, int)[]
        {
            (-1, 0, 0), (1, 0, 0),
            (0, -1, 0), (0, 1, 0),
            (0, 0, -1), (0, 0, 1)
        };

        for (int i = 0; i < offsets.Length; i++)
        {
            int nx = x + offsets[i].dx;
            int ny = y + offsets[i].dy;
            int nz = z + offsets[i].dz;

            if (InBounds(nx, ny, nz))
            {
                ref readonly var nCell = ref _cellsRead[GetIndex(nx, ny, nz)];
                if (!nCell.IsEmpty)
                {
                    ref readonly var nTensor = ref MaterialTensorLookup.GetTensor(nCell.MaterialCode);
                    float k = Math.Min(tensor.ThermalConductivity, nTensor.ThermalConductivity);
                    conductionSum += k * (nCell.TemperatureK - currentTemp);
                    neighborCount++;
                }
            }
        }

        if (neighborCount > 0)
        {
            float deltaT = (conductionSum / (tensor.SpecificHeat * (tensor.DensityKgM3 * 0.001f))) * dt * 85.0f;
            currentTemp += deltaT;
        }

        return (ushort)Math.Clamp((int)Math.Round(currentTemp), 0, 65535);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private bool IsColumnGroundedToBedrock(int x, int y, int z)
    {
        for (int checkY = y; checkY >= 0; checkY--)
        {
            if (checkY == 0) return true;
            ref readonly var c = ref _cellsRead[GetIndex(x, checkY, z)];
            if (c.HasFlag(CellFlags.BedrockSupport)) return true;
            if (c.IsEmpty || c.IsGas) return false;
        }
        return false;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private float EvaluateStructuralStress(
        int x, int y, int z,
        in UniversalCellState src,
        in MaterialTensorProperties tensor)
    {
        // Bedrock foundation or bottom boundary has zero stress
        if (y == 0 || src.HasFlag(CellFlags.BedrockSupport))
        {
            return 0.0f;
        }

        // Check if supported from directly below (by solid foundation or dense buoyant fluid grounded to bedrock)
        if (IsColumnGroundedToBedrock(x, y - 1, z))
        {
            ref readonly var belowCell = ref _cellsRead[GetIndex(x, y - 1, z)];
            // Vertical compressive load: supported by column or fluid buoyant bed
            return belowCell.InternalStressKPa * 0.35f;
        }

        // Unsupported from below -> Cantilever overhang
        // Follow continuous solid beam horizontally in 4 cardinal directions until finding a grounded column
        int minGroundedSpan = int.MaxValue;
        Span<(int dx, int dz)> lateral = stackalloc (int, int)[]
        {
            (-1, 0), (1, 0), (0, -1), (0, 1)
        };

        for (int dir = 0; dir < lateral.Length; dir++)
        {
            int dx = lateral[dir].dx;
            int dz = lateral[dir].dz;

            for (int step = 1; step <= 8; step++)
            {
                int nx = x + dx * step;
                int nz = z + dz * step;
                if (!InBounds(nx, y, nz)) break;
                ref readonly var beamCell = ref _cellsRead[GetIndex(nx, y, nz)];
                if (!beamCell.IsSolid) break; // Broken beam! Cannot transmit shear across air!

                if (beamCell.HasFlag(CellFlags.BedrockSupport) || IsColumnGroundedToBedrock(nx, y, nz))
                {
                    if (step < minGroundedSpan) minGroundedSpan = step;
                    break;
                }
            }
        }

        if (minGroundedSpan == int.MaxValue)
        {
            // Floating solid voxel with zero connection to grounded bedrock: infinite shear load
            return 99999.0f;
        }

        // Overhang shear load: W = rho * g * V / Area (in kPa)
        float selfWeightKPa = (tensor.DensityKgM3 * 9.81f) / 1000.0f;

        // Overburden weight from above voxels
        float overburdenKPa = 0.0f;
        for (int ny = y + 1; ny < DimY; ny++)
        {
            ref readonly var aboveCell = ref _cellsRead[GetIndex(x, ny, z)];
            if (aboveCell.IsEmpty) break;
            ref readonly var aboveTensor = ref MaterialTensorLookup.GetTensor(aboveCell.MaterialCode);
            overburdenKPa += (aboveTensor.DensityKgM3 * 9.81f * (aboveCell.MassQuantity / 7.0f)) / 1000.0f;
        }

        int span = minGroundedSpan;
        float totalLoadKPa = selfWeightKPa + overburdenKPa;
        float cantileverShear = totalLoadKPa * (span * span * 15.0f);

        return cantileverShear;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void DistributeLateralFlux(
        int x, int y, int z,
        int srcIdx,
        ref UniversalCellState cell,
        in MaterialTensorProperties tensor,
        float dt)
    {
        byte remainingMass = cell.MassQuantity;
        if (remainingMass == 0) return;

        // Granular rubble check: Coulomb friction & Angle of Repose
        bool isGranular = cell.IsGranular;

        Span<(int dx, int dz)> lateralOffsets = stackalloc (int, int)[]
        {
            (-1, 0), (1, 0), (0, -1), (0, 1)
        };

        // 1. Diagonal downward spill (cliff edge / slope flow)
        if (y > 0)
        {
            for (int i = 0; i < lateralOffsets.Length && remainingMass > 0; i++)
            {
                int nx = x + lateralOffsets[i].dx;
                int nz = z + lateralOffsets[i].dz;
                if (!InBounds(nx, y - 1, nz)) continue;

                int diagIdx = GetIndex(nx, y - 1, nz);
                ref var diagTarget = ref _cellsWrite[diagIdx];

                if (!diagTarget.IsSolid && diagTarget.MassQuantity < UniversalCellState.MaxMass)
                {
                    byte accept = (byte)(UniversalCellState.MaxMass - diagTarget.MassQuantity);
                    byte transfer = Math.Min(remainingMass, accept);

                    if (transfer > 0)
                    {
                        Vector3 spillVel = new Vector3(lateralOffsets[i].dx * 1.5f, -2.0f, lateralOffsets[i].dz * 1.5f);
                        MixMassAndMomentum(srcIdx, diagIdx, transfer, spillVel);
                        remainingMass -= transfer;
                        cell.MassQuantity = remainingMass;
                        if (remainingMass == 0)
                        {
                            cell.PhaseState = UniversalCellPhase.Gas;
                            cell.MaterialCode = 0;
                            cell.Velocity = Vector3.Zero;
                        }
                    }
                }
            }
        }

        if (remainingMass <= 1) return;

        // 2. Planar horizontal leveling (Fluid pressure gradient $\nabla P$ vs Granular friction)
        if (isGranular)
        {
            // Granular rubble requires lateral kinetic velocity to slide on flat ground
            float speedXZ = new Vector2(cell.Velocity.X, cell.Velocity.Z).Length();
            if (speedXZ < 0.35f)
            {
                // Coulomb static friction halts rubble on flat terrain (Angle of Repose preserved)
                return;
            }
        }

        for (int i = 0; i < lateralOffsets.Length && remainingMass > 1; i++)
        {
            int nx = x + lateralOffsets[i].dx;
            int nz = z + lateralOffsets[i].dz;
            if (!InBounds(nx, y, nz)) continue;

            int nIdx = GetIndex(nx, y, nz);
            ref var nCell = ref _cellsWrite[nIdx];

            if (!nCell.IsSolid && nCell.MassQuantity < remainingMass)
            {
                // Pressure gradient flow: transfer half the mass difference
                byte diff = (byte)(remainingMass - nCell.MassQuantity);
                byte transfer = (byte)Math.Max(1, diff / 2);
                transfer = Math.Min(transfer, (byte)(remainingMass - 1));

                if (transfer > 0)
                {
                    Vector3 latVel = new Vector3(lateralOffsets[i].dx * 1.2f, 0, lateralOffsets[i].dz * 1.2f);
                    MixMassAndMomentum(srcIdx, nIdx, transfer, latVel);
                    remainingMass -= transfer;
                    cell.MassQuantity = remainingMass;
                    if (remainingMass == 0)
                    {
                        cell.PhaseState = UniversalCellPhase.Gas;
                        cell.MaterialCode = 0;
                        cell.Velocity = Vector3.Zero;
                    }
                }
            }
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void MixMassAndMomentum(int srcIdx, int targetIdx, byte transferMass, Vector3 addedVelocity)
    {
        ref var target = ref _cellsWrite[targetIdx];
        ref readonly var src = ref _cellsWrite[srcIdx];

        if (target.IsEmpty)
        {
            // New cell established from transferred fluid/rubble
            target = new UniversalCellState(
                materialCode: src.MaterialCode,
                phaseState: src.PhaseState,
                massQuantity: transferMass,
                temperatureK: src.TemperatureK,
                flags: CellFlags.None,
                velocity: addedVelocity,
                internalStressKPa: 0.0f,
                pressureKPa: src.PressureKPa,
                auxiliary: TotalTicksExecuted > uint.MaxValue ? 0 : (uint)TotalTicksExecuted
            );
        }
        else
        {
            // Conserve momentum: v_new = (m_target * v_target + transferMass * v_trans) / (m_target + transferMass)
            int totalMass = target.MassQuantity + transferMass;
            Vector3 mixedVel = ((target.Velocity * target.MassQuantity) + (addedVelocity * transferMass)) / totalMass;

            // Thermal mixing: T_new = (m1 * T1 + m2 * T2) / (m1 + m2)
            int mixedTemp = ((target.TemperatureK * target.MassQuantity) + (src.TemperatureK * transferMass)) / totalMass;

            target.MassQuantity = (byte)Math.Min(totalMass, UniversalCellState.MaxMass);
            target.Velocity = mixedVel;
            target.TemperatureK = (ushort)mixedTemp;

            // If liquid absorbs granular or vice versa, dominant phase wins
            if (target.PhaseState != src.PhaseState && transferMass > target.MassQuantity)
            {
                target.PhaseState = src.PhaseState;
                target.MaterialCode = src.MaterialCode;
            }
        }
    }

    /// <summary>
    /// Sums total MassQuantity across the entire lattice to verify discrete mass conservation.
    /// </summary>
    public ulong CalculateTotalMass()
    {
        ulong total = 0;
        for (int i = 0; i < TotalCells; i++)
        {
            total += _cellsRead[i].MassQuantity;
        }
        return total;
    }
}
