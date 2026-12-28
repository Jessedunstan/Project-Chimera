// ============================================================================
// Project Chimera: Emergent Voxel Sandbox & Simulation Engine
// Subsystem: Chimera.Core.Macro.Structural
// File: StructuralCrackPropagationEngine.cs
// Purpose: Discrete 60Hz structural crack lattice propagation and acoustic
//          micro-seismic emission engine based on Griffith fracture mechanics.
// ============================================================================

using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Simulation;
using Chimera.Core.Voxels;

namespace Chimera.Core.Macro.Structural;

/// <summary>
/// Discrete 60Hz structural crack lattice propagation and acoustic micro-seismic emission engine.
/// Simulates Griffith fracture criteria, sub-critical damage creep, Rayleigh crack extension,
/// and micro-seismic acoustic stress wave releases.
/// Follows Law I (0-byte steady-state GC allocation) and Law V (deterministic derivations).
/// </summary>
public static class StructuralCrackPropagationEngine
{
    // Granite mechanical constants
    public const float GraniteYoungsModulusPascals = 50.0e9f;     // 50 GPa
    public const float GraniteDensityKgM3 = 2650.0f;              // 2650 kg/m^3
    public const float GraniteSurfaceEnergyJoulesM2 = 1.8f;       // Surface fracture energy
    public const float InitialFlawRadiusMeters = 0.005f;          // 5mm micro-crack seed
    public const float SeismicEfficiency = 0.06f;                 // Fraction of strain energy released acoustically
    public const float VoxelVolumeM3 = 1.0f;                      // 1m^3 standard voxel

    private static UnifiedPotentialField? _unifiedField;

    /// <summary>
    /// Attaches or detaches a shared <see cref="UnifiedPotentialField"/> for coupling crack lattice stress
    /// and <see cref="UnifiedCellState.FractureDamage01"/>.
    /// </summary>
    public static void AttachUnifiedField(UnifiedPotentialField? field) => _unifiedField = field;

    /// <summary>
    /// Calculates critical tensile stress threshold (Pa) via Griffith's fracture criterion:
    /// sigma_c = sqrt( (2 * E * gamma_s) / (pi * a_0) )
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float CalculateGriffithCriticalStress(float youngsModulus, float surfaceEnergy, float flawRadius)
    {
        flawRadius = Math.Max(0.0001f, flawRadius);
        float numerator = 2.0f * youngsModulus * surfaceEnergy;
        float denominator = MathF.PI * flawRadius;
        return MathF.Sqrt(numerator / denominator);
    }

    /// <summary>
    /// Calculates maximum theoretical dynamic crack velocity (m/s) approaching the Rayleigh surface wave limit:
    /// v_crack = 0.38 * sqrt( E / rho )
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float CalculateRayleighCrackVelocity(float youngsModulus, float densityKgM3)
    {
        densityKgM3 = Math.Max(1.0f, densityKgM3);
        return 0.38f * MathF.Sqrt(youngsModulus / densityKgM3);
    }

    /// <summary>
    /// Evaluates induced tensile stress (Pa) at distance from an impact strike:
    /// sigma = sqrt(2 * E_strike * E / V) * (1 / (1 + r^2))
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float CalculateImpactInducedTensileStress(float strikeEnergyJoules, float distanceMeters, float youngsModulus = GraniteYoungsModulusPascals)
    {
        strikeEnergyJoules = Math.Max(0.0f, strikeEnergyJoules);
        float baseStress = MathF.Sqrt((2.0f * strikeEnergyJoules * youngsModulus) / VoxelVolumeM3);
        float falloff = 1.0f / (1.0f + distanceMeters * distanceMeters);
        return baseStress * falloff;
    }

    /// <summary>
    /// Evaluates crack propagation and strain energy release for a single lattice node across discrete tick dt.
    /// Emits micro-seismic acoustic burst energy if fracture advances.
    /// </summary>
    public static void StepNodeFracture(
        ref CrackLatticeNode node,
        float criticalStressPascals,
        float maxCrackVelocityMps,
        float dtSeconds,
        uint currentTick,
        out bool cleavedThisStep)
    {
        cleavedThisStep = false;
        node.AcousticBurstEnergyJoules = 0.0f;

        if (node.CrackState == 3) // Already completely cleaved
        {
            return;
        }

        float stressRatio = node.TensileStressPascals / criticalStressPascals;

        if (stressRatio >= 1.0f)
        {
            // Catastrophic cleavage: dynamic brittle fracture
            node.DamageAccumulation = 1.0f;
            node.CrackState = 3; // Cleaved
            cleavedThisStep = true;
            node.LastBurstTick = currentTick;

            // Strain energy release: U = 0.5 * (sigma^2 / E) * V
            float strainEnergy = 0.5f * (node.TensileStressPascals * node.TensileStressPascals / GraniteYoungsModulusPascals) * VoxelVolumeM3;
            node.AcousticBurstEnergyJoules = strainEnergy * SeismicEfficiency;
            node.NeighborBitmask = 0; // Sever all structural bonds
        }
        else if (stressRatio >= 0.55f)
        {
            // Sub-critical stress corrosion and micro-crack bifurcation
            float stressExcess = (stressRatio - 0.55f) / 0.45f;
            const float SubCriticalRate = 0.20f; // damage growth rate per second under tension
            float damageDelta = stressExcess * SubCriticalRate * dtSeconds;
            node.DamageAccumulation = Math.Clamp(node.DamageAccumulation + damageDelta, 0.0f, 1.0f);

            if (node.DamageAccumulation >= 1.0f)
            {
                node.CrackState = 3; // Cleaved
                cleavedThisStep = true;
                node.LastBurstTick = currentTick;

                float strainEnergy = 0.5f * (node.TensileStressPascals * node.TensileStressPascals / GraniteYoungsModulusPascals) * VoxelVolumeM3;
                node.AcousticBurstEnergyJoules = strainEnergy * SeismicEfficiency;
                node.NeighborBitmask = 0;
            }
            else if (node.DamageAccumulation >= 0.5f)
            {
                node.CrackState = 2; // Bifurcated micro-cracks
                // Emit acoustic precursor creaks
                if (currentTick - node.LastBurstTick >= 15) // throttle bursts
                {
                    node.LastBurstTick = currentTick;
                    node.AcousticBurstEnergyJoules = 12.5f * stressExcess; // Audible micro-creak
                }
            }
            else if (node.DamageAccumulation > 0.05f)
            {
                node.CrackState = 1; // Incipient micro-crack
            }
        }
    }

    /// <summary>
    /// Processes a network of crack lattice nodes, redistributing stress from cleaved nodes
    /// to intact adjacent neighbors and profiling active macro-fracture fault lines.
    /// Zero steady-state heap allocations.
    /// </summary>
    public static void SimulateCrackLattice(
        Span<CrackLatticeNode> latticeNodes,
        float dtSeconds,
        uint currentTick,
        Span<MacroFractureFaultDescriptor> outFaults,
        out int faultCount,
        out CrackPropagationTelemetry telemetry)
    {
        SimulateCrackLattice(
            latticeNodes,
            dtSeconds,
            currentTick,
            outFaults,
            out faultCount,
            out telemetry,
            _unifiedField);
    }

    /// <summary>
    /// Processes a network of crack lattice nodes with optional <see cref="UnifiedPotentialField"/> coupling,
    /// updating <see cref="UnifiedCellState.FractureDamage01"/> and elastic stress with 0B GC.
    /// </summary>
    public static void SimulateCrackLattice(
        Span<CrackLatticeNode> latticeNodes,
        float dtSeconds,
        uint currentTick,
        Span<MacroFractureFaultDescriptor> outFaults,
        out int faultCount,
        out CrackPropagationTelemetry telemetry,
        UnifiedPotentialField? unifiedField)
    {
        telemetry = default;
        faultCount = 0;

        float criticalStress = CalculateGriffithCriticalStress(
            GraniteYoungsModulusPascals,
            GraniteSurfaceEnergyJoulesM2,
            InitialFlawRadiusMeters);

        float maxRayleighSpeed = CalculateRayleighCrackVelocity(
            GraniteYoungsModulusPascals,
            GraniteDensityKgM3);

        float peakStress = 0.0f;
        float totalAcousticEnergy = 0.0f;
        ushort activeCracks = 0;
        ushort cleavedCount = 0;

        for (int i = 0; i < latticeNodes.Length; i++)
        {
            ref var node = ref latticeNodes[i];

            bool hasValidPos = unifiedField != null &&
                               float.IsFinite(node.VoxelPosition.X) &&
                               float.IsFinite(node.VoxelPosition.Y) &&
                               float.IsFinite(node.VoxelPosition.Z);
            int wx = 0, wy = 0, wz = 0;

            if (hasValidPos)
            {
                wx = (int)MathF.Floor(node.VoxelPosition.X);
                wy = (int)MathF.Floor(node.VoxelPosition.Y);
                wz = (int)MathF.Floor(node.VoxelPosition.Z);

                if (unifiedField!.TryGetCell(wx, wy, wz, out UnifiedCellState existingCell))
                {
                    if (float.IsFinite(existingCell.ElasticStressPa) && existingCell.ElasticStressPa > node.TensileStressPascals)
                    {
                        node.TensileStressPascals = existingCell.ElasticStressPa;
                    }
                    if (float.IsFinite(existingCell.FractureDamage01) && existingCell.FractureDamage01 > node.DamageAccumulation)
                    {
                        node.DamageAccumulation = Math.Clamp(existingCell.FractureDamage01, 0.0f, 1.0f);
                    }
                }
            }

            if (node.TensileStressPascals > peakStress)
            {
                peakStress = node.TensileStressPascals;
            }

            StepNodeFracture(
                ref node,
                criticalStress,
                maxRayleighSpeed,
                dtSeconds,
                currentTick,
                out bool cleaved);

            totalAcousticEnergy += node.AcousticBurstEnergyJoules;

            if (node.CrackState == 3)
            {
                cleavedCount++;

                // Propagate stress excess to next intact node in sequence
                if (cleaved && i + 1 < latticeNodes.Length)
                {
                    ref var nextNode = ref latticeNodes[i + 1];
                    if (nextNode.CrackState < 3)
                    {
                        // Stress concentration factor Kt = 1.35
                        nextNode.TensileStressPascals += node.TensileStressPascals * 0.35f;
                    }
                }
            }
            else if (node.CrackState > 0)
            {
                activeCracks++;
            }

            if (hasValidPos)
            {
                float targetDamage = float.IsFinite(node.DamageAccumulation)
                    ? Math.Clamp(node.DamageAccumulation, 0.0f, 1.0f)
                    : 0.0f;
                float waveImpulse = float.IsFinite(node.AcousticBurstEnergyJoules) && node.AcousticBurstEnergyJoules > 0.0f
                    ? Math.Clamp(MathF.Sqrt(node.AcousticBurstEnergyJoules) * 0.05f, 0.0f, 10.0f)
                    : 0.0f;
                float safeStress = float.IsFinite(node.TensileStressPascals) ? MathF.Max(0.0f, node.TensileStressPascals) : 0.0f;

                if (unifiedField!.TryGetCell(wx, wy, wz, out UnifiedCellState currentCell))
                {
                    float deltaDamage = MathF.Max(0.0f, targetDamage - currentCell.FractureDamage01);
                    float deltaStress = MathF.Max(0.0f, safeStress - currentCell.ElasticStressPa);
                    if (deltaDamage > 0.0f || deltaStress > 0.0f || waveImpulse > 0.0f)
                    {
                        unifiedField.AddElasticStress(wx, wy, wz, deltaStress, deltaDamage, waveImpulse);
                    }

                    if (node.CrackState == 3 && unifiedField.TryGetCell(wx, wy, wz, out UnifiedCellState updatedCell) &&
                        (updatedCell.FractureDamage01 < 1.0f || (updatedCell.Flags & (ushort)UnifiedCellFlags.Fractured) == 0))
                    {
                        updatedCell.FractureDamage01 = 1.0f;
                        updatedCell.Flags |= (ushort)UnifiedCellFlags.Fractured;
                        unifiedField.SetCell(wx, wy, wz, in updatedCell);
                    }
                }
                else if (targetDamage > 0.0f || safeStress > 0.0f || waveImpulse > 0.0f)
                {
                    UnifiedCellState newCell = UnifiedCellState.CreateDefault();
                    newCell.ElasticStressPa = safeStress;
                    newCell.FractureDamage01 = targetDamage;
                    newCell.SeismicWaveVelocity = waveImpulse;
                    if (targetDamage >= 0.99f || node.CrackState == 3)
                    {
                        newCell.Flags |= (ushort)UnifiedCellFlags.Fractured;
                    }
                    unifiedField.SetCell(wx, wy, wz, in newCell);
                }
            }
        }

        // Profile fault lines
        if (cleavedCount > 0 && faultCount < outFaults.Length && latticeNodes.Length > 0)
        {
            ref var fault = ref outFaults[faultCount];
            fault.OriginCentroid = latticeNodes[0].VoxelPosition;
            Vector3 delta = latticeNodes[latticeNodes.Length - 1].VoxelPosition - latticeNodes[0].VoxelPosition;
            fault.PropagationVector = delta.LengthSquared() > 0.001f ? Vector3.Normalize(delta) : Vector3.UnitY;
            fault.TotalFaultLengthMeters = cleavedCount * 1.0f;
            fault.CriticalStressRatio = criticalStress > 0.0f ? peakStress / criticalStress : 1.0f;
            faultCount++;
        }

        telemetry.EvaluatedNodeCount = (uint)latticeNodes.Length;
        telemetry.PeakTensileStressPascals = peakStress;
        telemetry.TotalAcousticEnergyReleased = totalAcousticEnergy;
        telemetry.ActiveCrackCount = activeCracks;
        telemetry.CleavedNodeCount = cleavedCount;
        telemetry.MeanCrackVelocityMps = cleavedCount > 0 ? maxRayleighSpeed * Math.Clamp(peakStress / criticalStress, 0.1f, 1.0f) : 0.0f;
    }

    /// <summary>
    /// Simulates mining impact crack propagation in the neighborhood around (x, y, z).
    /// Extracts adjacent rock voxels, computes stress attenuation, and evaluates acoustic energy release.
    /// Zero heap allocation using caller-supplied stackalloc/contiguous spans.
    /// </summary>
    public static void PropagateMiningImpactCracks(
        IVoxelVolume? voxelVolume,
        int x, int y, int z,
        float strikeEnergyJoules,
        uint currentTick,
        Span<CrackLatticeNode> nodeBuffer,
        Span<MacroFractureFaultDescriptor> faultBuffer,
        out int nodeCount,
        out int faultCount,
        out CrackPropagationTelemetry telemetry)
    {
        PropagateMiningImpactCracks(
            voxelVolume,
            x,
            y,
            z,
            strikeEnergyJoules,
            currentTick,
            nodeBuffer,
            faultBuffer,
            out nodeCount,
            out faultCount,
            out telemetry,
            _unifiedField);
    }

    /// <summary>
    /// Overload accepting an explicit <see cref="UnifiedPotentialField"/> to propagate fracture damage
    /// into <see cref="UnifiedCellState.FractureDamage01"/> with 0B GC.
    /// </summary>
    public static void PropagateMiningImpactCracks(
        IVoxelVolume? voxelVolume,
        int x, int y, int z,
        float strikeEnergyJoules,
        uint currentTick,
        Span<CrackLatticeNode> nodeBuffer,
        Span<MacroFractureFaultDescriptor> faultBuffer,
        out int nodeCount,
        out int faultCount,
        out CrackPropagationTelemetry telemetry,
        UnifiedPotentialField? unifiedField)
    {
        nodeCount = 0;
        faultCount = 0;
        telemetry = default;

        if (voxelVolume == null && unifiedField == null) return;

        int capacity = Math.Min(nodeBuffer.Length, 27);
        Vector3 origin = new(x, y, z);

        // Scan 3x3x3 immediate neighborhood
        for (int dz = -1; dz <= 1 && nodeCount < capacity; dz++)
        {
            for (int dy = -1; dy <= 1 && nodeCount < capacity; dy++)
            {
                for (int dx = -1; dx <= 1 && nodeCount < capacity; dx++)
                {
                    int vx = x + dx;
                    int vy = y + dy;
                    int vz = z + dz;

                    bool isSolid = voxelVolume != null
                        ? voxelVolume.GetVoxel(vx, vy, vz).IsSolid
                        : (unifiedField!.TryGetCell(vx, vy, vz, out UnifiedCellState uCell) && uCell.IsSolid);
                    if (!isSolid) continue;

                    Vector3 pos = new(vx, vy, vz);
                    float dist = Vector3.Distance(origin, pos);
                    float tensileStress = CalculateImpactInducedTensileStress(strikeEnergyJoules, dist);

                    ref var node = ref nodeBuffer[nodeCount++];
                    node.VoxelPosition = pos;
                    node.TensileStressPascals = tensileStress;
                    node.NeighborBitmask = 0b00111111;
                    node.DamageAccumulation = 0.0f;
                    node.CrackState = 0;
                    node.AcousticBurstEnergyJoules = 0.0f;
                    node.LastBurstTick = currentTick;
                }
            }
        }

        if (nodeCount == 0) return;

        SimulateCrackLattice(
            nodeBuffer.Slice(0, nodeCount),
            1.0f / 60.0f,
            currentTick,
            faultBuffer,
            out faultCount,
            out telemetry,
            unifiedField);
    }
}
