using Godot;
using Chimera.Core.Ecology;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Macro.Structural;
using Chimera.Core.Macro.Interiors;
using Chimera.Core.Macro.Thermodynamics;
using Chimera.Core.Presentation;
using Chimera.Core.Voxels;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Command Chat: physics, geology and kinematics readouts.
/// </summary>
public partial class MainWorld
{
    /// <summary>Chat commands for physics, geology and kinematics readouts. Returns true when the verb was one of them.</summary>
    private bool TryHandlePhysicsCommand(string verb, string[] parts)
    {
        switch (verb)
        {
            case "/dfslider":
            case "/dfsliders":
                return TryHandleDfSlidersCommand(parts);

            case "/enthalpy":
            case "/phase":
                {
                    float sampleTempK = parts.Length > 1 && float.TryParse(parts[1], out float parsedK)
                        ? Math.Clamp(parsedK, 200f, 3000f)
                        : MagmaObsidianQuenchingEngine.MushyZoneMidpointKelvin;
                    var tensor = MagmaObsidianQuenchingEngine.EvaluateContinuousPhaseTensor(sampleTempK);
                    _commandChat?.AddLogMessage($"[color=#ff8a65]🔥 Recipe 4 Continuous Enthalpy Tensor ({sampleTempK:F1}K):[/color] Liquid={tensor.LiquidFraction:P1} | Viscosity={tensor.EffectiveViscosityPaS:E2} Pa·s | Emissivity={tensor.OpticalEmissivity:F3} | H={tensor.EnthalpyJoulesPerKg / 1000f:F1} kJ/kg (0B GC)");
                }
                break;

            case "/seepage":
            case "/microseepage":
                _commandChat?.AddLogMessage($"[color=#4fc3f7]💧 Phase 12.3 Micro-Voxel Fluid Seepage & VoxelWorld Coupling:[/color] Active CoW Bricks={_microBrickPool.ActiveBrickCount} | Seeping={_microBrickPool.ActiveSeepageBrickCount} | Total Seeped={_microBrickPool.TotalFluidVolumeSeepedM3:F3} m³ | Terrain Bounces={_detonateEngine.TotalTerrainBounces} | Fluid Splashes={_detonateEngine.TotalFluidSplashes}");
                break;

            case "/darcy":
            case "/hydrostatic":
                {
                    float headM = parts.Length > 1 && float.TryParse(parts[1], out float parsedHead) ? Math.Clamp(parsedHead, 0f, 100f) : 4.0f;
                    float backPa = parts.Length > 2 && float.TryParse(parts[2], out float parsedBack) ? Math.Clamp(parsedBack, 0f, 1_000_000f) : 0.0f;
                    var gradP = new System.Numerics.Vector3(2500f, 0f, 0f);
                    var darcy = SubterraneanHydrologyCoupler.EvaluateDarcyFluxTensor(in gradP, 1000f, 1e-8f, 0.001f, headM, backPa);
                    _commandChat?.AddLogMessage($"[color=#4dd0e1]🌊 Recipe 1 Darcy Hydrostatic Tensor (h={headM:F1}m, Pair={backPa / 1000f:F1} kPa):[/color] Phydro={darcy.HydrostaticPressurePa / 1000f:F1} kPa | NetHead={darcy.NetDrivingHeadPa / 1000f:F1} kPa | Flux=({darcy.FluxVelocityMps.X:F4}, {darcy.FluxVelocityMps.Y:F4}) m/s | Balanced={darcy.IsBackPressureBalanced} (0B GC)");
                }
                break;

            case "/yield":
            case "/strain":
                {
                    var granite = MaterialRegistry.GetProperties(MaterialId.RockGranite);
                    var pick = StrikerGeometry.CreatePickaxe();
                    var hands = new StrikerGeometry(3.5f, 3.5f, 4500f, 0.25f, MaterialId.None);
                    var tPick = UniversalKineticStrikerEngine.EvaluateKineticStrainYieldTensor(in pick, in granite);
                    var tHand = UniversalKineticStrikerEngine.EvaluateKineticStrainYieldTensor(in hands, in granite);
                    _commandChat?.AddLogMessage($"[color=#ffd54f]⛏️ Recipe 2 Kinetic Yield Tensor (Granite):[/color] Pickaxe U/Gc={tPick.YieldMarginRatio:F2} (Fracture={tPick.DoesFracture}, σ={tPick.AppliedCauchyStressPa / 1e6f:F1} MPa) | BareHands U/Gc={tHand.YieldMarginRatio:F5} (Fracture={tHand.DoesFracture}) (0B GC)");
                }
                break;

            case "/sensory":
            case "/gradient":
                {
                    var stim = SomaticSensoryStimulus.DefaultWeights;
                    stim.PreyPotentialGradient = new System.Numerics.Vector3(-0.8f, 0f, 0f);
                    stim.FloodPotentialGradient = new System.Numerics.Vector3(0f, -1.5f, 0f);
                    var grad = CavernLizardEcologyEngine.EvaluateSomaticSensoryGradient(in stim);
                    _commandChat?.AddLogMessage($"[color=#a5d6a7]🦎 Recipe 3 Somatic Sensory Gradient Field:[/color] Heading=({grad.DesiredHeadingDir.X:F2}, {grad.DesiredHeadingDir.Y:F2}, {grad.DesiredHeadingDir.Z:F2}) | Urgency={grad.DominantUrgency:F2} | HazardRepulsion={grad.HazardRepulsionMagnitude:F2} (0B GC)");
                }
                break;

            case "/darcy-grid":
                if (_hydrologyEngine != null)
                {
                    var sample = SubterraneanHydrologyCoupler.EvaluateDarcyFlux(_hydrologyEngine, _hydrologyEngine.SizeX / 2, _hydrologyEngine.SizeY / 2, _hydrologyEngine.SizeZ / 2);
                    _commandChat?.AddLogMessage($"[color=#29b6f6]🌊 Recipe 1 Darcy Flux Field:[/color] q=({sample.VelocityMps.X:F3}, {sample.VelocityMps.Y:F3}, {sample.VelocityMps.Z:F3}) m/s | Back-Pressure Eq={sample.BackPressureEquilibrium01:P0} (0B GC)");
                }
                break;

            case "/basin":
            case "/fluvial":
                TryHandleFluvialCommand(verb, parts);
                break;

            case "/footprint":
            case "/granular":
                TryHandleGranularFootprintCommand(verb);
                break;

            case "/somatic":
                {
                    var testField = new SomaticSensoryField(
                        preyScentGradient: new System.Numerics.Vector3(0.6f, 0f, 0.4f),
                        thermalHazardGradient: System.Numerics.Vector3.Zero,
                        floodHazardGradient: new System.Numerics.Vector3(0f, -0.5f, 0f),
                        seismicGradient: System.Numerics.Vector3.Zero);
                    var f = CavernLizardEcologyEngine.EvaluateContinuousSomaticForce(in testField, stamina01: 0.85f);
                    _commandChat?.AddLogMessage($"[color=#ab47bc]🦎 Recipe 3 Somatic Gradient Field:[/color] F=({f.X:F2}, {f.Y:F2}, {f.Z:F2}) | Continuous Potential Descent Active (0B GC)");
                }
                break;

            case "/crack":
            case "crack":
            case "/faults":
            case "faults":
                float critStress = StructuralCrackPropagationEngine.CalculateGriffithCriticalStress(
                    StructuralCrackPropagationEngine.GraniteYoungsModulusPascals,
                    StructuralCrackPropagationEngine.GraniteSurfaceEnergyJoulesM2,
                    StructuralCrackPropagationEngine.InitialFlawRadiusMeters);
                float rayleighSpeed = StructuralCrackPropagationEngine.CalculateRayleighCrackVelocity(
                    StructuralCrackPropagationEngine.GraniteYoungsModulusPascals,
                    StructuralCrackPropagationEngine.GraniteDensityKgM3);
                _commandChat?.AddLogMessage($"[color=#ffeb3b]⚡ Structural Crack Lattice:[/color] Griffith Critical Stress: [b]{critStress / 1e6f:F2} MPa[/b] | Rayleigh Speed: [b]{rayleighSpeed:F0} m/s[/b] | Strike stone to propagate micro-seismic acoustic bursts.");
                TriggerAlertBanner($"⚡ Griffith Fracture: {critStress / 1e6f:F2} MPa (Rayleigh: {rayleighSpeed:F0} m/s)", 3.5f, new Color(1.0f, 0.9f, 0.3f));
                break;

            case "/thermo":
            case "thermo":
            case "/thermal":
            case "thermal":
                _commandChat?.AddLogMessage($"[color=#ff8a65]🔥 Thermal Thermodynamics:[/color] Ticks: {_thermalThermodynamicsEngine.TotalTicksExecuted} | Obsidian Formed: {_thermalThermodynamicsEngine.TotalObsidianFormed} | Ice Hoop Fractures: {_thermalThermodynamicsEngine.TotalRockFracturesFromIce} (Fourier Conduction Active).");
                break;

            case "/uniphysics":
            case "uniphysics":
            case "/physics":
            case "physics":
            case "/lattice":
            case "lattice":
                _commandChat?.AddLogMessage($"[color=#80deea]⚛️ Universal Lattice Physics:[/color] Ticks: {_universalPhysicsEngine.TotalTicksExecuted} | Total Lattice Mass: {_universalPhysicsEngine.CalculateTotalMass()} | Law I Mass/Momentum Flux & Law II Yield (0-Byte GC).");
                TriggerAlertBanner($"⚛️ Universal Physics: {_universalPhysicsEngine.TotalTicksExecuted} ticks | Mass {_universalPhysicsEngine.CalculateTotalMass()}", 3.0f, new Color(0.3f, 0.8f, 0.9f));
                break;

            case "/fracture":
            case "fracture":
            case "/microfracture":
            case "microfracture":
                _commandChat?.AddLogMessage($"[color=#ffab91]⛏️ Voxel Fracture & 12.5cm Micro-Voxel Destruction:[/color] Version: {VoxelFractureContracts.ModuleVersion} | Last Stage: {_lastVoxelFractureOverlay.DamageStage} | Strain: {_lastVoxelFractureOverlay.ResidualStrain6Bit}/63 | Active CoW Bricks: {_microBrickPool.ActiveBrickCount} | Carved 12.5cm Voxels: {_detonateEngine.TotalMicroVoxelsCarved} | Active Debris: {_detonateEngine.ActiveDebrisCount} (0-Byte GC).");
                TriggerAlertBanner($"⛏️ Micro-Voxel Destruction: {_microBrickPool.ActiveBrickCount} CoW bricks | {_detonateEngine.TotalMicroVoxelsCarved} carved", 3.0f, new Color(0.9f, 0.6f, 0.4f));
                break;

            case "/stratigraphy":
            case "stratigraphy":
            case "/strata":
            case "strata":
                var graniteRamp = VoxelStratigraphyEngine.GetHueShiftedRamp(MaterialId.RockGranite);
                _commandChat?.AddLogMessage($"[color=#ce93d8]🏔️ Voxel Stratigraphy & Geological Texturing:[/color] Version: {VoxelStratigraphyContracts.ModuleVersion} | Granite Contrast: {graniteRamp.GetContrastRatio():F1}:1 | Diamond System: {CrystalSystemType.IsometricOctahedral} (0-Byte GC).");
                TriggerAlertBanner($"🏔️ Stratigraphy: Version {VoxelStratigraphyContracts.ModuleVersion} | Contrast {graniteRamp.GetContrastRatio():F1}:1", 3.0f, new Color(0.8f, 0.5f, 0.9f));
                break;

            case "/interior":
            case "interior":
            case "/cantilever":
            case "cantilever":
            case "/portal":
            case "portal":
                int graniteSpan = ProceduralInteriorGrammarEngine.ComputeMaxCantileverSpan(5000.0f, 2.0f, 2650.0f);
                int shaleSpan = ProceduralInteriorGrammarEngine.ComputeMaxCantileverSpan(50.0f, 1.5f, 2400.0f);
                _commandChat?.AddLogMessage($"[color=#81c784]🏛️ Procedural Interiors:[/color] Subterranean portal graph active ({_chunkPortalGraph.PortalCount} coarse portals registered). Cantilever Max Span: Granite {graniteSpan}m, Shale {shaleSpan}m (DF Physics).");
                TriggerAlertBanner($"🏛️ Cantilever Max Span: Granite {graniteSpan}m | Shale {shaleSpan}m", 3.5f, new Color(0.75f, 0.45f, 0.95f));
                break;

            case "/kinematics":
            case "kinematics":
            case "/ik":
            case "ik":
            case "/spine":
            case "spine":
                _commandChat?.AddLogMessage($"[color=#42a5f5]🦴 Procedural Kinematics:[/color] Spine Stability: {_heroSpineBalance.PosturalStability * 100f:F1}% | IK Reachable: {_heroLegIkResult.IsReachable} | Bend: {_heroLegIkResult.BendAngleRad * 180f / MathF.PI:F0}° | Discrete 60Hz Analytical Solvers Active.");
                TriggerAlertBanner($"🦴 Spine Stability: {_heroSpineBalance.PosturalStability * 100f:F1}% | IK Reachable: {_heroLegIkResult.IsReachable}", 3.0f, new Color(0.25f, 0.65f, 1.0f));
                break;

            case "/vfx_heat":
            case "/vfx_cold":
            case "/vfx_blast":
            case "/vfx_rain":
            case "/vfx_wind":
            case "/cast":
                {
                    string fullCmd = string.Join(' ', parts);
                    var heroPos = _cameraController?.HeroPosition ?? new Vector3(_heroKinematicBody.Position.X, _heroKinematicBody.Position.Y, _heroKinematicBody.Position.Z);
                    var aimForward = _cameraController?.Camera != null ? -_cameraController.Camera.GlobalBasis.Z : new Vector3(0.0f, -0.2f, -1.0f);
                    bool enqueued = TryEnqueueSpellCastCommand(fullCmd, heroPos, aimForward, out string spellFeedback);
                    string vfxResult = _fluidVfxSite != null
                        ? _fluidVfxSite.ExecuteVfxCommand(fullCmd, heroPos, aimForward, spawnProjectile: false)
                        : string.Empty;
                    string msg = !string.IsNullOrEmpty(vfxResult) ? vfxResult : spellFeedback;
                    if (!string.IsNullOrEmpty(msg))
                    {
                        if (_fluidVfxSite != null) _activeFluidVfxSiteId = "fluid_vfx";
                        _commandChat?.AddLogMessage($"[color=#4fc3f7]🌊 FluidVfx / Spell:[/color] {msg}");
                    }
                    else if (!enqueued && verb == "/cast")
                    {
                        return false;
                    }
                }
                break;

            default:
                return false;
        }

        return true;
    }
}
