using System;
using System.Collections.Generic;
using Chimera.Core.Common;
using Chimera.Core.Ecology;
using Chimera.Core.Ecology.Cycle;
using Chimera.Core.Ecology.FoodWeb;
using Chimera.Core.Macro.Acoustics;
using Chimera.Core.Macro.Flora;
using Chimera.Core.Macro.Geology;
using Chimera.Core.Macro.Hydrology;
using Chimera.Core.Macro.Mechanisms;
using Chimera.Core.Macro.Structural;
using Chimera.Core.Macro.Thermodynamics;
using Chimera.Core.Physics;
using Chimera.Core.Physics.Hydrology;
using Chimera.Core.Presentation;
using Chimera.Core.Psychology;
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

    private readonly UnifiedPotentialField _unifiedPotentialField = new();
    private UnifiedSomaticState _heroUnifiedSomatic = UnifiedSomaticState.CreateDefault();
    internal UnifiedPotentialField UnifiedPotentialField => _unifiedPotentialField;

    private bool _staticUnifiedFieldAttached;
    private ThermalThermodynamicsEngine? _attachedThermalThermo;
    private DfThermodynamicsEngine? _attachedWorkOrderDfThermo;
    private GeothermalThermodynamicsEngine? _attachedGraduatedGeothermal;
    private FrostLineBrineConduitEngine? _attachedCryoBrine;
    private MagmaVentPressureWheelEngine? _attachedMagmaVentPressureWheel;
    private AetherLevitationAnchorEngine? _attachedMaglevEngine;
    private AlchemicalBrineCrystallizerEngine? _attachedPrecipitatorEngine;
    private LodestoneChillWheelEngine? _attachedMagnetocaloricEngine;
    private FrictionRuneHarvesterEngine? _attachedTriboEngine;
    private ResonantFrostChimeEngine? _attachedThermoacousticEngine;
    private LodestonePillarWardEngine? _attachedPiezoDamperEngine;
    private DetonateStructuralJointEngine? _attachedDetonate;
    private MicroSeismicAcousticsEngine? _attachedMicroSeismic;
    private EarthPulseLoomEngine? _attachedTectonicSeismic;
    private DfSubterraneanHydrologyEngine? _attachedHydrology;
    private DfPressurizedHydrologyEngine? _attachedPressurizedHydrology;
    private int _attachedPressurizedOx;
    private int _attachedPressurizedOy;
    private int _attachedPressurizedOz;
    private ContinuousHydrologyEngine? _attachedContinuousHydrology;
    private ContinuousHydrologyEngine? _attachedGraduatedMicroHydrology;
    private FluvialHydrologyEngine? _attachedFluvialHydrology;
    private int _attachedFluvialOx;
    private int _attachedFluvialOy;
    private int _attachedFluvialOz;
    private CavernFloraSimEngine? _attachedCavernFlora;
    private FungalSporeWhisperVineEngine? _attachedSporeWhisperVine;
    private FoodWebEcosystem? _attachedFoodWeb;
    private AutonomousOffscreenEcosystem? _attachedOffscreenEco;

    private readonly WorldRenderSnapshot _workerSnapshotA = new();
    private readonly WorldRenderSnapshot _workerSnapshotB = new();
    private int _workerSnapshotIdx;

    private AllostaticPriorityState _allostaticRemeshState = AllostaticPriorityState.CreateDefault();
    private AllostaticPriorityState _allostaticEcologyState = AllostaticPriorityState.CreateDefault();
    private AllostaticPriorityState _allostaticGraduatedState = AllostaticPriorityState.CreateDefault();
    private AllostaticPriorityState _allostaticPhaseEState = AllostaticPriorityState.CreateDefault();
    private AllostaticPriorityState _allostaticDimensionState = AllostaticPriorityState.CreateDefault();
    private AllostaticPriorityState _allostaticPhysicsRelayState = AllostaticPriorityState.CreateDefault();

    private readonly CoastalEcologyEngine _coastalEcologyEngine = new();
    private readonly object _coastalEcologyLock = new();
    private bool _coastalRegionInitialized;
    private CoastalRealmKind _coastalLastRealm;
    private SVector3 _coastalLastPopulateCenter;
    private ulong _coastalLastWorkerTick = ulong.MaxValue;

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

    private static bool ShouldStepStaggered(
        in AllostaticPriorityState state,
        ulong microTick,
        int baseDivisor,
        int targetPhase,
        out ulong alignedMicroTick)
    {
        int activeDiv = AllostaticPriority.NormalizeDivisor(state.RateDivisor);
        int effectiveDiv = activeDiv == AllostaticPriority.Divisor60Hz
            ? AllostaticPriority.Divisor60Hz
            : Math.Max(activeDiv, baseDivisor);
        if (effectiveDiv <= 1)
        {
            alignedMicroTick = microTick;
            return true;
        }

        ulong div = (ulong)effectiveDiv;
        ulong phase = (ulong)(uint)targetPhase % div;
        if ((microTick % div) == phase)
        {
            alignedMicroTick = microTick - phase;
            return true;
        }

        alignedMicroTick = microTick;
        return false;
    }

    private void EnsureUnifiedFieldAttached()
    {
        if (!_staticUnifiedFieldAttached)
        {
            StonewrightIntegrityCheck.AttachUnifiedField(_unifiedPotentialField);
            GeothermalSteamVentEngine.AttachUnifiedField(_unifiedPotentialField);
            StructuralCrackPropagationEngine.AttachUnifiedField(_unifiedPotentialField);
            _staticUnifiedFieldAttached = true;
        }

        // Cluster 1: Thermal & Steam
        if (!ReferenceEquals(_attachedThermalThermo, _thermalThermodynamicsEngine))
        {
            _thermalThermodynamicsEngine.AttachUnifiedField(_unifiedPotentialField);
            _attachedThermalThermo = _thermalThermodynamicsEngine;
        }

        if (_workOrderDfThermo != null && !ReferenceEquals(_attachedWorkOrderDfThermo, _workOrderDfThermo))
        {
            lock (_workOrderClimateSync)
            {
                if (_workOrderDfThermo != null && !ReferenceEquals(_attachedWorkOrderDfThermo, _workOrderDfThermo))
                {
                    _workOrderDfThermo.AttachUnifiedField(_unifiedPotentialField);
                    _attachedWorkOrderDfThermo = _workOrderDfThermo;
                }
            }
        }

        if (_graduatedGeothermalEngine != null && !ReferenceEquals(_attachedGraduatedGeothermal, _graduatedGeothermalEngine))
        {
            lock (_graduatedThermalNecroLock)
            {
                if (_graduatedGeothermalEngine != null && !ReferenceEquals(_attachedGraduatedGeothermal, _graduatedGeothermalEngine))
                {
                    _graduatedGeothermalEngine.AttachUnifiedField(_unifiedPotentialField);
                    _attachedGraduatedGeothermal = _graduatedGeothermalEngine;
                }
            }
        }

        if (_frostLineBrineConduitEngine != null && !ReferenceEquals(_attachedCryoBrine, _frostLineBrineConduitEngine))
        {
            lock (_frostLineBrineConduitLock)
            {
                if (_frostLineBrineConduitEngine != null && !ReferenceEquals(_attachedCryoBrine, _frostLineBrineConduitEngine))
                {
                    _frostLineBrineConduitEngine.AttachUnifiedField(_unifiedPotentialField);
                    _attachedCryoBrine = _frostLineBrineConduitEngine;
                }
            }
        }

        if (_magmaVentPressureWheelEngine != null && !ReferenceEquals(_attachedMagmaVentPressureWheel, _magmaVentPressureWheelEngine))
        {
            lock (_magmaVentPressureWheelLock)
            {
                if (_magmaVentPressureWheelEngine != null && !ReferenceEquals(_attachedMagmaVentPressureWheel, _magmaVentPressureWheelEngine))
                {
                    _magmaVentPressureWheelEngine.AttachUnifiedField(_unifiedPotentialField);
                    _attachedMagmaVentPressureWheel = _magmaVentPressureWheelEngine;
                }
            }
        }

        // Cluster 2: Structural, Seismic & Acoustics
        if (!ReferenceEquals(_attachedDetonate, _detonateEngine))
        {
            _detonateEngine.AttachUnifiedField(_unifiedPotentialField);
            _attachedDetonate = _detonateEngine;
        }

        if (!ReferenceEquals(_attachedMicroSeismic, _microSeismicEngine))
        {
            _microSeismicEngine.AttachUnifiedField(_unifiedPotentialField);
            _attachedMicroSeismic = _microSeismicEngine;
        }

        if (_tectonicSeismicEngine != null && !ReferenceEquals(_attachedTectonicSeismic, _tectonicSeismicEngine))
        {
            lock (_tectonicSeismicLock)
            {
                if (_tectonicSeismicEngine != null && !ReferenceEquals(_attachedTectonicSeismic, _tectonicSeismicEngine))
                {
                    _tectonicSeismicEngine.AttachUnifiedField(_unifiedPotentialField);
                    _attachedTectonicSeismic = _tectonicSeismicEngine;
                }
            }
        }

        // Cluster 3: Fluids, Darcy & Slurry
        if (_hydrologyEngine != null && !ReferenceEquals(_attachedHydrology, _hydrologyEngine))
        {
            _hydrologyEngine.AttachUnifiedField(_unifiedPotentialField, _hydrologyOffsetX, _hydrologyOffsetY, _hydrologyOffsetZ);
            _attachedHydrology = _hydrologyEngine;
        }

        if (_pressurizedHydrologyEngine != null &&
            (!ReferenceEquals(_attachedPressurizedHydrology, _pressurizedHydrologyEngine) ||
             _attachedPressurizedOx != _pressurizedOffsetX ||
             _attachedPressurizedOy != _pressurizedOffsetY ||
             _attachedPressurizedOz != _pressurizedOffsetZ))
        {
            _pressurizedHydrologyEngine.AttachUnifiedField(
                _unifiedPotentialField,
                _pressurizedOffsetX,
                _pressurizedOffsetY,
                _pressurizedOffsetZ);
            _attachedPressurizedHydrology = _pressurizedHydrologyEngine;
            _attachedPressurizedOx = _pressurizedOffsetX;
            _attachedPressurizedOy = _pressurizedOffsetY;
            _attachedPressurizedOz = _pressurizedOffsetZ;
        }

        if (_continuousHydrology != null && !ReferenceEquals(_attachedContinuousHydrology, _continuousHydrology))
        {
            _continuousHydrology.AttachUnifiedField(_unifiedPotentialField);
            _attachedContinuousHydrology = _continuousHydrology;
        }

        if (_graduatedMicroHydrology != null && !ReferenceEquals(_attachedGraduatedMicroHydrology, _graduatedMicroHydrology))
        {
            _graduatedMicroHydrology.AttachUnifiedField(_unifiedPotentialField);
            _attachedGraduatedMicroHydrology = _graduatedMicroHydrology;
        }

        if (!ReferenceEquals(_attachedFluvialHydrology, _fluvialHydrologyEngine) ||
            _attachedFluvialOx != _fluvialSampleOriginX ||
            _attachedFluvialOy != _fluvialSampleOriginY ||
            _attachedFluvialOz != _fluvialSampleOriginZ)
        {
            _fluvialHydrologyEngine.AttachUnifiedField(
                _unifiedPotentialField,
                _fluvialSampleOriginX,
                _fluvialSampleOriginY,
                _fluvialSampleOriginZ);
            _attachedFluvialHydrology = _fluvialHydrologyEngine;
            _attachedFluvialOx = _fluvialSampleOriginX;
            _attachedFluvialOy = _fluvialSampleOriginY;
            _attachedFluvialOz = _fluvialSampleOriginZ;
        }

        // Cluster 4: Flora, Mycelium & FoodWeb Trophic Ecology
        if (!ReferenceEquals(_attachedCavernFlora, _cavernFloraEngine))
        {
            _cavernFloraEngine.AttachUnifiedField(_unifiedPotentialField);
            _attachedCavernFlora = _cavernFloraEngine;
        }

        if (_myceliumTelegraphEngine != null && !ReferenceEquals(_attachedSporeWhisperVine, _myceliumTelegraphEngine))
        {
            lock (_myceliumTelegraphLock)
            {
                if (_myceliumTelegraphEngine != null && !ReferenceEquals(_attachedSporeWhisperVine, _myceliumTelegraphEngine))
                {
                    _myceliumTelegraphEngine.AttachUnifiedField(_unifiedPotentialField);
                    _attachedSporeWhisperVine = _myceliumTelegraphEngine;
                }
            }
        }

        FoodWebEcosystem? foodWeb = _ecosystemSim?.FoodWeb;
        if (foodWeb != null && !ReferenceEquals(_attachedFoodWeb, foodWeb))
        {
            foodWeb.AttachUnifiedField(_unifiedPotentialField);
            _attachedFoodWeb = foodWeb;
        }

        if (_offscreenEcosystem != null && !ReferenceEquals(_attachedOffscreenEco, _offscreenEcosystem))
        {
            _offscreenEcosystem.AttachUnifiedField(_unifiedPotentialField);
            _attachedOffscreenEco = _offscreenEcosystem;
        }

        // Cluster 5: Superconducting Flux-Pinning & Geochemical Mineral Precipitators
        if (_maglevEngine != null && !ReferenceEquals(_attachedMaglevEngine, _maglevEngine))
        {
            lock (_maglevLock)
            {
                if (_maglevEngine != null && !ReferenceEquals(_attachedMaglevEngine, _maglevEngine))
                {
                    _maglevEngine.AttachFluxBus(_causalFluxBus);
                    _maglevEngine.AttachUnifiedField(_unifiedPotentialField);
                    _attachedMaglevEngine = _maglevEngine;
                }
            }
        }

        if (_precipitatorEngine != null && !ReferenceEquals(_attachedPrecipitatorEngine, _precipitatorEngine))
        {
            lock (_precipitatorLock)
            {
                if (_precipitatorEngine != null && !ReferenceEquals(_attachedPrecipitatorEngine, _precipitatorEngine))
                {
                    _precipitatorEngine.AttachFluxBus(_causalFluxBus);
                    _precipitatorEngine.AttachUnifiedField(_unifiedPotentialField);
                    _attachedPrecipitatorEngine = _precipitatorEngine;
                }
            }
        }

        // Cluster 6: Magnetocaloric Cryo-Regenerators & Triboelectric Dust Harvesters
        if (_magnetocaloricEngine != null && !ReferenceEquals(_attachedMagnetocaloricEngine, _magnetocaloricEngine))
        {
            lock (_magnetocaloricLock)
            {
                if (_magnetocaloricEngine != null && !ReferenceEquals(_attachedMagnetocaloricEngine, _magnetocaloricEngine))
                {
                    _magnetocaloricEngine.AttachFluxBus(_causalFluxBus);
                    _magnetocaloricEngine.AttachUnifiedField(_unifiedPotentialField);
                    _attachedMagnetocaloricEngine = _magnetocaloricEngine;
                }
            }
        }

        if (_triboEngine != null && !ReferenceEquals(_attachedTriboEngine, _triboEngine))
        {
            lock (_triboLock)
            {
                if (_triboEngine != null && !ReferenceEquals(_attachedTriboEngine, _triboEngine))
                {
                    _triboEngine.AttachFluxBus(_causalFluxBus);
                    _triboEngine.AttachUnifiedField(_unifiedPotentialField);
                    _attachedTriboEngine = _triboEngine;
                }
            }
        }

        // Cluster 7: Thermoacoustic Cryocoolers & Piezomagnetic Strain Dampers
        if (_thermoacousticEngine != null && !ReferenceEquals(_attachedThermoacousticEngine, _thermoacousticEngine))
        {
            lock (_thermoacousticLock)
            {
                if (_thermoacousticEngine != null && !ReferenceEquals(_attachedThermoacousticEngine, _thermoacousticEngine))
                {
                    _thermoacousticEngine.AttachFluxBus(_causalFluxBus);
                    _thermoacousticEngine.AttachUnifiedField(_unifiedPotentialField);
                    _attachedThermoacousticEngine = _thermoacousticEngine;
                }
            }
        }

        if (_piezoDamperEngine != null && !ReferenceEquals(_attachedPiezoDamperEngine, _piezoDamperEngine))
        {
            lock (_piezoDamperLock)
            {
                if (_piezoDamperEngine != null && !ReferenceEquals(_attachedPiezoDamperEngine, _piezoDamperEngine))
                {
                    _piezoDamperEngine.AttachFluxBus(_causalFluxBus);
                    _piezoDamperEngine.AttachUnifiedField(_unifiedPotentialField);
                    _attachedPiezoDamperEngine = _piezoDamperEngine;
                }
            }
        }
    }

    private void StepHeroUnifiedSomatic(ulong microTick)
    {
        float pain01 = Math.Clamp(_heroHealth.Pain, 0.0f, 1.0f);
        float crushThreat01 = Math.Clamp(_heroDiluvianCrushForceNewtons / 15000.0f, 0.0f, 1.0f);
        float hazardThreat01 = (_heroSubmersion.IsDrowning || _heroSubmersion.IsInMagma)
            ? 0.90f
            : (_hazardCycle != null && _hazardCycle.CurrentPhase == RainHazardPhase.LethalDownpour ? 0.50f : 0.0f);
        float threat01 = MathF.Max(crushThreat01, hazardThreat01);
        float discomfort01 = _heroSubmersion.IsSubmerged
            ? 0.65f
            : (_heroSubmersion.IsInFluid ? 0.30f : 0.0f);

        AlchemicalPharmacokineticsEngine.EvaluateIntoSomatic(in _heroAlchemicalState, ref _heroUnifiedSomatic);
        _heroUnifiedSomatic.StepSomaticManifold(
            dtSeconds: SimulationConstants.FixedMicroDeltaTime,
            externalMoodPoints: 0.0f,
            sensoryThreat01: threat01,
            sensoryPain01: pain01,
            sensoryDiscomfort01: discomfort01);

        AllostaticPriority.EvaluateAndStep(
            ref _heroUnifiedSomatic.Priority,
            _causalFluxBus,
            _heroKinematicBody.Position,
            microTick,
            nearestAgentDistanceMeters: 0.0f,
            predictionError01: MathF.Max(pain01, threat01));
    }

    private void StepGraduatedCoreSimsAllostatic(ulong microTick)
    {
        EnsureUnifiedFieldAttached();
        _diluvianHazardEngine?.SyncFromHazardCycle(_hazardCycle, microTick);
        StepPhysicsAndMath(microTick);
        StepCoastalEcologyOnWorker(microTick);

        // Staggered 15Hz Ecology & Graduated sub-sims across distinct phases (mod 4: 0, 1, 2, 3;
        // mod 15: 4, 1, 2, 7) with phase-aligned ticks so internal 1Hz (% 60) scans remain exact.
        if (ShouldStepStaggered(in _allostaticEcologyState, microTick, AllostaticPriority.Divisor15Hz, targetPhase: 4, out ulong ecoPhase0Tick))
        {
            StepBioluminescentSporeLanterns(microTick);
            StepEcosystemFoodWeb(ecoPhase0Tick);
        }
        if (ShouldStepStaggered(in _allostaticEcologyState, microTick, AllostaticPriority.Divisor15Hz, targetPhase: 1, out ulong ecoPhase1Tick))
        {
            StepEcologyBridge(ecoPhase1Tick);
        }
        if (ShouldStepStaggered(in _allostaticEcologyState, microTick, AllostaticPriority.Divisor15Hz, targetPhase: 2, out ulong ecoPhase2Tick))
        {
            StepDynamicEcology(microTick);
            StepGraduatedEcology(ecoPhase2Tick);
        }

        if (ShouldStepStaggered(in _allostaticGraduatedState, microTick, AllostaticPriority.Divisor15Hz, targetPhase: 4, out _))
        {
            StepHospitalAndRunicProsthetics(microTick);
        }
        if (ShouldStepStaggered(in _allostaticGraduatedState, microTick, AllostaticPriority.Divisor15Hz, targetPhase: 1, out ulong gradPhase1Tick))
        {
            StepGraduatedPsychology(gradPhase1Tick);
            StepMindBridge(gradPhase1Tick);
        }
        if (ShouldStepStaggered(in _allostaticGraduatedState, microTick, AllostaticPriority.Divisor15Hz, targetPhase: 2, out ulong gradPhase2Tick))
        {
            StepWorkOrdersAndClimate(gradPhase2Tick);
        }
        if (ShouldStepStaggered(in _allostaticGraduatedState, microTick, AllostaticPriority.Divisor15Hz, targetPhase: 7, out ulong gradPhase3Tick))
        {
            StepClusterCollapseAndAutoConvert(microTick);
            StepGraduatedUnifiedPhysics(gradPhase3Tick);
        }

        // Staggered 4Hz sub-sims across distinct non-zero phases (mod 15: 3, 6, 9, 12)
        if (ShouldStepStaggered(in _allostaticGraduatedState, microTick, AllostaticPriority.Divisor4Hz, targetPhase: 3, out ulong hz4Phase3Tick))
        {
            StepDynamicPerspectiveAndGroundedWorld(hz4Phase3Tick);
        }
        if (ShouldStepStaggered(in _allostaticGraduatedState, microTick, AllostaticPriority.Divisor4Hz, targetPhase: 6, out ulong hz4Phase6Tick))
        {
            StepGraduatedGenetics(hz4Phase6Tick);
        }
        if (ShouldStepStaggered(in _allostaticGraduatedState, microTick, AllostaticPriority.Divisor4Hz, targetPhase: 9, out ulong hz4Phase9Tick))
        {
            StepGraduatedAssetStudio(hz4Phase9Tick);
        }
        if (ShouldStepStaggered(in _allostaticGraduatedState, microTick, AllostaticPriority.Divisor4Hz, targetPhase: 12, out ulong hz4Phase12Tick))
        {
            StepGraduatedThermalNecro(hz4Phase12Tick);
        }

        // Staggered 1Hz sub-sims on phases 20 & 40 (never on tick 0 or any 4Hz phase 3, 6, 9, 12)
        if (ShouldStepStaggered(in _allostaticGraduatedState, microTick, AllostaticPriority.Divisor1Hz, targetPhase: 20, out _))
        {
            StepMultiverseEconomy(microTick);
        }
        if (ShouldStepStaggered(in _allostaticGraduatedState, microTick, AllostaticPriority.Divisor1Hz, targetPhase: 40, out _))
        {
            StepPlanetaryCollision(microTick);
        }

        _unifiedPotentialField.StepTick(microTick, _voxelWorld, _causalFluxBus);
        StepHeroUnifiedSomatic(microTick);
    }

    private void StepPhaseEAndProvingAllostatic(ulong microTick)
    {
        if (IsRadialHollowEarthActive)
        {
            StepRadialHollowEarth(microTick);
            StepCoastalEcologyOnWorker(microTick);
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
        StepDirectionalMelee(microTick);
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
            StepSkyMirrorBeacon(microTick);
            StepEarthPulseLoom(microTick);
            StepSingingQuartzResonators(microTick);
            StepLodestoneChillWheels(microTick);
            StepResonantFrostChimes(microTick);
            StepAetherStormSails(microTick);
        }
        if (ShouldStepAtMinimumTier(in _allostaticPhysicsRelayState, microTick, AllostaticPriority.Divisor15Hz, phaseOffset: 1))
        {
            StepLodestoneMinecartRail(microTick);
            StepMagmaVentPressureWheels(microTick);
            StepFrostLineBrineConduits(microTick);
            StepFrictionRuneHarvesters(microTick);
            StepLodestonePillarWards(microTick);
            StepQuicksilverRuneGaskets(microTick);
            StepEmberBrineRuneCells(microTick);
        }
        if (ShouldStepAtMinimumTier(in _allostaticPhysicsRelayState, microTick, AllostaticPriority.Divisor15Hz, phaseOffset: 2))
        {
            StepAbyssalSoundingHorn(microTick);
            StepSporeWhisperVine(microTick);
            StepLodestoneBrineSiphons(microTick);
            StepBarometricCavernWhistles(microTick);
            StepAetherLevitationAnchor(microTick);
            StepSingingLodestonePumps(microTick);
            StepRunicLeylineAccumulators(microTick);
            StepWyrmfireBellowsForges(microTick);
            StepMithrilAqueductSiphonsOnWorker(microTick);
            StepObsidianPrismGatesOnWorker(microTick);
            StepBasaltBellowsOrgansInWorker(microTick);
            StepCinderCrucibleKilnsInWorker(microTick);
            StepRunestoneTideWeirsInWorker(microTick);
            StepQuicksilverPendulumClocksInWorker(microTick);
            StepObsidianTuningMonoliths(microTick);
            StepRuneforgeSteamHammers(microTick);
            StepAetherKilnRetorts(microTick);
        }
        if (ShouldStepAtMinimumTier(in _allostaticPhysicsRelayState, microTick, AllostaticPriority.Divisor15Hz, phaseOffset: 3))
        {
            StepSootWardRunes(microTick);
            StepStoneEchoHorn(microTick);
            StepFrostRuneChillers(microTick);
            StepAlchemicalBrineCrystallizers(microTick);
            StepGlacialAetherConduits(microTick);
            StepLodestoneHeatValves(microTick);
            StepAstralTideChronometers(microTick);
            StepStarlightPrismaticBeacons(microTick);
            StepSylvanAmberResonatorsOnWorker(microTick);
            StepGlacierBrineWaterwheelsOnWorker(microTick);
            StepMoonstoneDewCondensersInWorker(microTick);
            StepStarIronAstrolabesInWorker(microTick);
            StepAmberFumeAlembicsInWorker(microTick);
            StepBasaltSlagGranulatorsInWorker(microTick);
            StepMithrilBellowsPumps(microTick);
            StepGlacialBrineSluices(microTick);
            StepBasaltUpdraftVanes(microTick);
            StepMagmaSiphonWheels(microTick);
            StepRunestoneResonanceBells(microTick);
        }
    }

    private void StepCoastalEcologyOnWorker(ulong microTick)
    {
        if (IsRadialHollowEarthActive)
        {
            if (_radialHollowInitialized)
            {
                StepCoastalEcologyHollowEarthIfNeeded();
            }
            return;
        }

        if (_stratigraphy == null || _voxelWorld == null) return;

        SVector3 heroPos;
        lock (_heroInputLock)
        {
            heroPos = _heroKinematicBody.Position;
        }

        lock (_coastalEcologyLock)
        {
            float dx = heroPos.X - _coastalLastPopulateCenter.X;
            float dz = heroPos.Z - _coastalLastPopulateCenter.Z;
            if (!_coastalRegionInitialized ||
                _coastalLastRealm != CoastalRealmKind.Overworld ||
                ((dx * dx) + (dz * dz)) >= 36.0f * 36.0f)
            {
                _coastalEcologyEngine.PopulateOverworldBeachRegion(_config.Seed, _stratigraphy, heroPos, radiusMeters: 64.0f, clearExisting: true);
                _coastalRegionInitialized = true;
                _coastalLastRealm = CoastalRealmKind.Overworld;
                _coastalLastPopulateCenter = heroPos;
            }

            _coastalEcologyEngine.Step(microTick, heroPos, _voxelWorld, _stratigraphy);
            _coastalLastWorkerTick = microTick;
        }
    }

    private void StepCoastalEcologyHollowEarthIfNeeded()
    {
        if (!IsRadialHollowEarthActive || !_radialHollowInitialized) return;

        ulong radialTick;
        SVector3 playerPos;
        lock (_radialSnapshotLock)
        {
            radialTick = _radialHollowSnapshot.LastTick;
            playerPos = _radialHollowSnapshot.PlayerBody.Position;
        }

        lock (_coastalEcologyLock)
        {
            if (_coastalRegionInitialized &&
                _coastalLastRealm == CoastalRealmKind.HollowEarth &&
                _coastalLastWorkerTick == radialTick)
            {
                return;
            }

            if (!_coastalRegionInitialized ||
                _coastalLastRealm != CoastalRealmKind.HollowEarth ||
                SVector3.DistanceSquared(playerPos, _coastalLastPopulateCenter) >= 36.0f * 36.0f)
            {
                _coastalEcologyEngine.PopulateHollowEarthBeachRegion(in _radialHollowConfig, playerPos, arcRadiusMeters: 64.0f, clearExisting: true);
                _coastalRegionInitialized = true;
                _coastalLastRealm = CoastalRealmKind.HollowEarth;
                _coastalLastPopulateCenter = playerPos;
            }

            _coastalEcologyEngine.Step(radialTick, playerPos, _voxelWorld, stratigraphy: null);
            _coastalLastWorkerTick = radialTick;
        }
    }
}
