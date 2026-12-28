using System;
using System.Collections.Generic;
using Chimera.Core.Ecology.Cycle;
using Chimera.Core.Macro.Geology;
using Chimera.Core.Physics;
using Chimera.Core.Presentation;
using Chimera.Core.Simulation;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Phase 2 of Meta-Breakthrough M1: allostatic multi-rate worker scheduling, causal flux emission,
/// budgeted chunk remeshing, and zero-allocation WorldRenderSnapshot ping-pong buffers.
/// </summary>
public partial class MainWorld
{
    private readonly CausalFluxBus _causalFluxBus = new();
    internal CausalFluxBus CausalFluxBus => _causalFluxBus;

    private readonly WorldRenderSnapshot _workerSnapshotA = new();
    private readonly WorldRenderSnapshot _workerSnapshotB = new();
    private int _workerSnapshotIdx;

    private AllostaticPriorityState _allostaticRemeshState = AllostaticPriorityState.CreateDefault();
    private AllostaticPriorityState _allostaticEcologyState = AllostaticPriorityState.CreateDefault();
    private AllostaticPriorityState _allostaticGraduatedState = AllostaticPriorityState.CreateDefault();
    private AllostaticPriorityState _allostaticPhaseEState = AllostaticPriorityState.CreateDefault();
    private AllostaticPriorityState _allostaticDimensionState = AllostaticPriorityState.CreateDefault();
    private AllostaticPriorityState _allostaticPhysicsRelayState = AllostaticPriorityState.CreateDefault();

    private const int BaseRemeshChunkBudget = 12;
    private const int MaxRemeshChunkBudget = 48;

    private void EmitWorkerCausalFlux(
        ulong microTick,
        List<DfCaveInEvent> activeCaveIns,
        in SVector3 heroPos,
        bool detonateMutated)
    {
        for (int i = 0; i < activeCaveIns.Count; i++)
        {
            DfCaveInEvent caveIn = activeCaveIns[i];
            float mag = Math.Clamp(0.5f + caveIn.KineticEnergyJoules * 0.00025f, 0.5f, 4.0f);
            _causalFluxBus.Emit(CausalFluxQuantum.Create(
                new SVector3(caveIn.X, caveIn.Y, caveIn.Z),
                mag,
                radiusMeters: 32.0f,
                microTick,
                CausalFluxKind.StructuralCaveIn,
                sourcePillarId: 1));
        }

        if (detonateMutated || _detonateEngine.IsTornadoActive)
        {
            SVector3 kineticPos = _detonateEngine.IsTornadoActive ? _detonateEngine.TornadoPosition : heroPos;
            _causalFluxBus.Emit(CausalFluxQuantum.Create(
                kineticPos,
                magnitude: 1.5f,
                radiusMeters: 48.0f,
                microTick,
                CausalFluxKind.KineticShockwave,
                sourcePillarId: 2));
        }

        bool heavyRainOrSubmerged = _hazardCycle.CurrentPhase == RainHazardPhase.LethalDownpour
            || _hazardCycle.CurrentPhase == RainHazardPhase.WaterAccumulation
            || _heroSubmersion.IsSubmerged;
        if (_heroDiluvianCrushForceNewtons > 1.0f || heavyRainOrSubmerged)
        {
            float hydroMag = Math.Clamp(0.6f + _heroDiluvianCrushForceNewtons * 0.0005f, 0.6f, 3.0f);
            _causalFluxBus.Emit(CausalFluxQuantum.Create(
                heroPos,
                hydroMag,
                radiusMeters: 40.0f,
                microTick,
                CausalFluxKind.HydrologyPressure,
                sourcePillarId: 3));
        }

        if (_workerSeveredLimbsScratch.Count > 0)
        {
            SeveredLimbRenderEvent limb = _workerSeveredLimbsScratch[0];
            _causalFluxBus.Emit(CausalFluxQuantum.Create(
                limb.WorldPosition,
                magnitude: 1.2f,
                radiusMeters: 28.0f,
                microTick,
                CausalFluxKind.BioElectricSomatic,
                sourcePillarId: 4));
        }

        if (_evoActive)
        {
            _causalFluxBus.Emit(CausalFluxQuantum.Create(
                _evoSpawnPos,
                magnitude: 0.75f,
                radiusMeters: 36.0f,
                microTick,
                CausalFluxKind.BioElectricSomatic,
                sourcePillarId: 5));
        }
    }

    private void EvaluateAllostaticWorkerCadence(
        ulong microTick,
        in SVector3 heroPos,
        in SVector3 heroVelocity,
        bool hasPendingRemesh)
    {
        float remeshErr = (hasPendingRemesh || _voxelWorld.DeferredDirtyCount > 0) ? 0.85f : 0.10f;
        AllostaticPriority.EvaluateAndStep(
            ref _allostaticRemeshState,
            _causalFluxBus,
            heroPos,
            microTick,
            nearestAgentDistanceMeters: hasPendingRemesh ? 0.0f : 16.0f,
            predictionError01: remeshErr);

        AllostaticPriority.EvaluateAndStep(
            ref _allostaticEcologyState,
            _causalFluxBus,
            heroPos,
            microTick,
            nearestAgentDistanceMeters: 8.0f,
            predictionError01: _evoActive ? 0.75f : 0.25f,
            kindFilter: CausalFluxKind.BioElectricSomatic);

        float graduatedErr = (_activeBeastCount > 0 || _activeThrallCount > 0) ? 0.50f : 0.22f;
        AllostaticPriority.EvaluateAndStep(
            ref _allostaticGraduatedState,
            _causalFluxBus,
            heroPos,
            microTick,
            nearestAgentDistanceMeters: 16.0f,
            predictionError01: graduatedErr);

        float heroSpeed01 = Math.Clamp(heroVelocity.Length() / 10.0f, 0.20f, 0.85f);
        AllostaticPriority.EvaluateAndStep(
            ref _allostaticPhaseEState,
            _causalFluxBus,
            heroPos,
            microTick,
            nearestAgentDistanceMeters: 4.0f,
            predictionError01: heroSpeed01);

        AllostaticPriority.EvaluateAndStep(
            ref _allostaticDimensionState,
            _causalFluxBus,
            heroPos,
            microTick,
            nearestAgentDistanceMeters: 12.0f,
            predictionError01: 0.25f);

        AllostaticPriority.EvaluateAndStep(
            ref _allostaticPhysicsRelayState,
            _causalFluxBus,
            heroPos,
            microTick,
            nearestAgentDistanceMeters: 8.0f,
            predictionError01: 0.28f);
    }

    private int ComputeAllostaticRemeshBudget(int rateDivisor)
    {
        if (_postTeleportBurstTicks > 0) return MaxRemeshChunkBudget;
        return AllostaticPriority.NormalizeDivisor(rateDivisor) switch
        {
            AllostaticPriority.Divisor60Hz => 36,
            AllostaticPriority.Divisor15Hz => 24,
            AllostaticPriority.Divisor4Hz => 16,
            _ => BaseRemeshChunkBudget
        };
    }

    private static bool ShouldStepAtMinimumTier(
        in AllostaticPriorityState state,
        ulong microTick,
        int baseDivisor,
        int phaseOffset = 0)
    {
        int activeDiv = AllostaticPriority.NormalizeDivisor(state.RateDivisor);
        int effectiveDiv = activeDiv == AllostaticPriority.Divisor60Hz
            ? AllostaticPriority.Divisor60Hz
            : Math.Max(activeDiv, baseDivisor);
        if (effectiveDiv <= 1) return true;
        ulong shifted = microTick + unchecked((ulong)(uint)phaseOffset);
        return (shifted % (ulong)effectiveDiv) == 0UL;
    }

    private void StepGraduatedCoreSimsAllostatic(ulong microTick)
    {
        _diluvianHazardEngine?.SyncFromHazardCycle(_hazardCycle, microTick);
        StepPhysicsAndMath(microTick);
        if (ShouldStepAtMinimumTier(in _allostaticEcologyState, microTick, AllostaticPriority.Divisor15Hz))
        {
            StepDynamicEcology(microTick);
            StepEcosystemFoodWeb(microTick);
            StepGraduatedEcology(microTick);
            StepEcologyBridge(microTick);
            StepBioluminescentSporeLanterns(microTick);
        }
        if (ShouldStepAtMinimumTier(in _allostaticGraduatedState, microTick, AllostaticPriority.Divisor15Hz))
        {
            StepGraduatedPsychology(microTick);
            StepHospitalAndBionics(microTick);
            StepWorkOrdersAndHvac(microTick);
            StepMindBridge(microTick);
            StepClusterCollapseAndAutoConvert(microTick);
            StepGraduatedUnifiedPhysics(microTick);
        }
        if (ShouldStepAtMinimumTier(in _allostaticGraduatedState, microTick, AllostaticPriority.Divisor4Hz))
        {
            StepDynamicPerspectiveAndGroundedWorld(microTick);
            StepGraduatedGenetics(microTick);
            StepGraduatedAssetStudio(microTick);
            StepGraduatedThermalNecro(microTick);
        }
        if (ShouldStepAtMinimumTier(in _allostaticGraduatedState, microTick, AllostaticPriority.Divisor1Hz))
        {
            StepMultiverseEconomy(microTick);
            StepPlanetaryCollision(microTick);
        }
    }

    private void StepPhaseEAndProvingAllostatic(ulong microTick)
    {
        if (IsRadialHollowEarthActive)
        {
            StepRadialHollowEarth(microTick);
        }
        else
        {
            if (ShouldStepAtMinimumTier(in _allostaticPhaseEState, microTick, AllostaticPriority.Divisor4Hz))
            {
                StepGraduatedProvingGrounds(microTick);
            }
            if (ShouldStepAtMinimumTier(in _allostaticPhaseEState, microTick, AllostaticPriority.Divisor15Hz, phaseOffset: 1))
            {
                StepProjectGodSites(microTick);
            }
        }
        StepPhaseEHeroTraversalCombat(microTick);
        StepPhaseEMobileMounts(microTick);
        StepPhaseEFoveatedLod(microTick);
        if (ShouldStepAtMinimumTier(in _allostaticPhaseEState, microTick, AllostaticPriority.Divisor15Hz))
        {
            StepOrbProgression(microTick);
            StepOrbRescue(microTick);
            StepTimelineAndHostLock(microTick);
            StepCodexAndConspiracy(microTick);
        }
    }

    private void StepWorldDimensionsAndRelaysAllostatic(ulong microTick)
    {
        StepCd5To10AndOcean(microTick);
        if (ShouldStepAtMinimumTier(in _allostaticDimensionState, microTick, AllostaticPriority.Divisor15Hz))
        {
            StepPortalsAndGuild(microTick);
            StepCampfireAndAbyss(microTick);
            StepManaBossArena(microTick);
            StepHollowEarthDimension(microTick);
            StepCoopAirshipAndGateSync(microTick);
            StepMultiplayerPortalOnWorker(microTick);
        }
        if (ShouldStepAtMinimumTier(in _allostaticPhysicsRelayState, microTick, AllostaticPriority.Divisor15Hz, phaseOffset: 0))
        {
            StepOrbitalBeaconRelay(microTick);
            StepTectonicSeismicGrid(microTick);
            StepPiezoResonators(microTick);
        }
        if (ShouldStepAtMinimumTier(in _allostaticPhysicsRelayState, microTick, AllostaticPriority.Divisor15Hz, phaseOffset: 1))
        {
            StepMagneticMonorail(microTick);
            StepGeothermalTurbines(microTick);
            StepCryogenicBrinePipes(microTick);
        }
        if (ShouldStepAtMinimumTier(in _allostaticPhysicsRelayState, microTick, AllostaticPriority.Divisor15Hz, phaseOffset: 2))
        {
            StepAbyssalSonar(microTick);
            StepMyceliumTelegraph(microTick);
            StepMagnetohydrodynamicBrinePumps(microTick);
            StepBarometricCavernWhistles(microTick);
        }
        if (ShouldStepAtMinimumTier(in _allostaticPhysicsRelayState, microTick, AllostaticPriority.Divisor15Hz, phaseOffset: 3))
        {
            StepElectrostaticPrecipitators(microTick);
            StepAcousticCavernSonar(microTick);
            StepThermoelectricPeltierCoolers(microTick);
        }
    }
}
