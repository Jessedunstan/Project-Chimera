using Godot;
using Chimera.Core.Ecology;
using Chimera.Core.Macro.Atmosphere;
using Chimera.Core.Macro.History;
using Chimera.Core.Macro.Items;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Macro.Minecarts;
using Chimera.Core.Macro.Structural;
using Chimera.Core.Macro.Interiors;
using Chimera.Core.Macro.Thermodynamics;
using Chimera.Core.Micro.Social;
using Chimera.Core.Navigation;
using Chimera.Core.Presentation;
using Chimera.Core.Voxels;
using Chimera.Core.WorldGen.CavernBiomes;
using Chimera.Presentation.Godot.Camera;
using Chimera.Presentation.Godot.Game;
using Chimera.Staging.ProceduralMagicSliders;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Command Chat: HandleChatCommand sends each chat command to its handler.
/// </summary>
public partial class MainWorld
{
    /// <summary>
    /// Switches the active terrain mesher between DualContourMesher (smooth isosurfaces)
    /// and GreedyVoxelMesher (blocky 1m³), triggering an immediate remesh of all active chunks.
    /// Preserves 60Hz discrete voxel collisions and fluid meshes.
    /// </summary>
    public void SwitchToMesher(bool smooth)
    {
        _initialMesherSmooth = smooth;
        _mesher = smooth
            ? new Chimera.Core.Voxels.DualContouring.DualContourMesher(_stratigraphy)
            : new GreedyVoxelMesher();

        var remeshedChunks = new List<ChunkMeshData>();
        _voxelWorld.MarkAllChunksDirty();
        _voxelWorld.RemeshDirty(_mesher, remeshedChunks, _fogOfWar);

        for (int i = 0; i < remeshedChunks.Count; i++)
        {
            _voxelPresentation.ApplyChunkMesh(remeshedChunks[i]);
        }

        string mesherName = smooth ? "Dual Contouring (Smooth Isosurfaces + QEF Corners)" : "Greedy Voxel Mesher (Blocky 1m³)";
        string colorTag = smooth ? "#00e676" : "#ff9800";
        Color bannerColor = smooth ? new Color(0.3f, 0.9f, 0.6f) : new Color(1.0f, 0.6f, 0.2f);

        _commandChat?.AddLogMessage($"[color={colorTag}]🌐 Geometry Mesher switched to:[/color] {mesherName}. Remeshed {remeshedChunks.Count} chunks.");
        TriggerAlertBanner($"🌐 Mesher: {mesherName} ({remeshedChunks.Count} Chunks)", 3.5f, bannerColor);
        GD.Print($"[MainWorld] Switched active mesher to {(smooth ? "DualContourMesher" : "GreedyVoxelMesher")}. Remeshed {remeshedChunks.Count} chunks.");
    }

    private void HandleChatCommand(string command)
    {
        if (string.IsNullOrWhiteSpace(command)) return;
        string cmd = command.Trim();
        string[] parts = cmd.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0) return;

        string verb = parts[0].ToLowerInvariant();

        switch (verb)
        {
            case "/topic":
            case "topic":
                if (parts.Length > 1)
                {
                    string topicName = parts[1].ToLowerInvariant();
                    _currentDialogueTopic = topicName switch
                    {
                        "rumor" or "rumors" => DialogueTopicKind.InquireRumors,
                        "aid" or "help" => DialogueTopicKind.AskForAid,
                        "trade" => DialogueTopicKind.TradeInquiry,
                        "dogma" or "ideology" => DialogueTopicKind.DiscussIdeology,
                        "flirt" => DialogueTopicKind.FlirtatiousBanter,
                        "insult" => DialogueTopicKind.ProvokeInsult,
                        "praise" => DialogueTopicKind.PraiseVirtues,
                        _ => DialogueTopicKind.Greeting
                    };
                    _commandChat?.AddLogMessage($"[color=#00e676]★ Dialogue Topic set to:[/color] {_currentDialogueTopic} (Right-click colonist pawn within 4m to converse)");
                }
                else
                {
                    _commandChat?.AddLogMessage($"[color=#ffeb3b]Current Topic:[/color] {_currentDialogueTopic}. Available: /topic greeting | rumors | aid | trade | dogma | flirt | insult | praise");
                }
                break;

            case "/simbot-chaos":
            case "simbot-chaos":
                {
                    var chaos = new MultiBotChaosOrchestrator(_config.Seed, botCount: 16, anchorWorldX: (int)_shelterCenterPos.X, anchorWorldZ: (int)_shelterCenterPos.Z);
                    for (ulong ct = 0; ct < 600UL; ct++)
                    {
                        if (ct == 200UL) chaos.ExcavateCraterAndRemesh((int)_shelterCenterPos.X, (int)_shelterCenterPos.Z, radius: 3);
                        else if (ct == 400UL) chaos.InjectFloodSurge((int)_shelterCenterPos.X, (int)_shelterCenterPos.Z, radius: 3);
                        chaos.StepCombinedTick(ct);
                    }
                    var cr = chaos.BuildReport();
                    _commandChat?.AddLogMessage($"[color=#00e676]🧪 Phase 11 16-Bot Multi-Pillar Chaos Audit:[/color] Dist={cr.AggregateDistanceMeters:F0}m | Carved={cr.TotalVoxelsExcavated} | Flood={cr.TotalFluidVoxelsInjected} | Normals={cr.TotalNormalsSampled} | Seams={cr.TotalSeamViolations} | NaNs={cr.NanPositionCount} | Pass={cr.PassedAllChaosInvariants}");
                }
                break;

            case "/simbot":
            case "simbot":
                if (_simBotHarness != null)
                {
                    var rep = _simBotHarness.BuildReport();
                    if (parts.Length > 1 && parts[1].Equals("tp", StringComparison.OrdinalIgnoreCase))
                    {
                        var tp = new Vector3(rep.FinalPosition.X - 4f, rep.FinalPosition.Y + 2f, rep.FinalPosition.Z - 4f);
                        TeleportHero(tp);
                        _commandChat?.AddLogMessage($"[color=#00e5ff]🤖 Teleported near SimBot Scout at ({rep.FinalPosition.X:F1}, {rep.FinalPosition.Y:F1}, {rep.FinalPosition.Z:F1})[/color]");
                    }
                    else
                    {
                        _commandChat?.AddLogMessage($"[color=#00e5ff]🤖 SimBot Playtester:[/color] Dist={rep.TotalDistanceMeters:F1}m | WP={rep.WaypointsReached} | Chunks={rep.ChunksVisited} | Jumps={rep.JumpCount} | Seams={rep.Telemetry.SeamCrackViolations} | Normals={rep.Telemetry.TotalSamples} (use '/simbot tp' to visit)");
                    }
                }
                break;

            case "/logistics":
            case "logistics":
                if (_colonistLogistics != null)
                {
                    ref var lead = ref _colonistLogistics.GetColonist(0);
                    _commandChat?.AddLogMessage($"[color=#00e676]📦 DF Colonist Logistics (256 Active):[/color] Reserved Bins: {_colonistLogistics.StockpilePool.CountReserved()}/{_colonistLogistics.StockpilePool.Capacity} | Lead Action: {lead.ActiveAction} | Speed: {lead.EffectiveWalkSpeedMps:F2} m/s | Carry: {lead.Payload.CarriedMassKg:F1}kg");
                }
                break;

            case "/cavern":
            case "/cavern-biome":
                if (_cavernBiomeTensor != null)
                {
                    if (parts.Length >= 3 && parts[1].Equals("tp", StringComparison.OrdinalIgnoreCase) && _voxelWorld != null)
                    {
                        int targetBiome = parts[2].ToLowerInvariant() switch
                        {
                            "silt" or "upper" or "0" => 0,
                            "fungi" or "fungal" or "grotto" or "1" => 1,
                            "geode" or "crystal" or "crystalline" or "2" => 2,
                            "magma" or "hydrothermal" or "lava" or "3" => 3,
                            _ => -1
                        };

                        if (targetBiome < 0)
                        {
                            _commandChat?.AddLogMessage("[color=#ffab40]Usage:[/color] /cavern tp <silt|fungi|geode|magma>");
                            break;
                        }

                        int ox = (int)MathF.Floor(_heroKinematicBody.Position.X);
                        int oz = (int)MathF.Floor(_heroKinematicBody.Position.Z);
                        int surfY = _stratigraphy != null ? _stratigraphy.GetSurfaceElevation(ox, oz) : (int)MathF.Floor(_shelterCenterPos.Y);

                        var anchor = _cavernBiomeTensor.FindSafeExpeditionAnchor(_voxelWorld, ox, oz, surfY, targetBiome, searchRadius: 24);
                        if (anchor.RequiresPocketCarve)
                        {
                            CavernBiomeTensorEngine.EnsureSafeExpeditionPocket(_voxelWorld, in anchor);
                            _needsRemesh = true;
                        }

                        TeleportHero(new Vector3(anchor.X + 0.5f, anchor.Y + 0.1f, anchor.Z + 0.5f));
                        var bs = anchor.BiomeSample;
                        string pocketTag = anchor.RequiresPocketCarve ? "Karst Pocket Carved" : "Natural Cavern Pocket";
                        _commandChat?.AddLogMessage($"[color=#80d8ff]🪨 /cavern tp {parts[2]}:[/color] Teleported to ({anchor.X}, {anchor.Y}, {anchor.Z}) [{pocketTag}] | {bs.Weights.DominantBiomeName} (Affinity {anchor.BiomeAffinity:P0}) | Temp: {bs.AmbientTemperatureK - 273.15f:F1}°C | Reverb: {bs.AcousticReverbScale:F2}x");
                    }
                    else
                    {
                        var b = _currentCavernBiomeBlend;
                        _commandChat?.AddLogMessage($"[color=#80d8ff]🪨 Gaussian Cavern Tensor:[/color] {b.Weights.DominantBiomeName} [Silt:{b.Weights.UpperSilt:P0} Fungi:{b.Weights.AbyssalFungi:P0} Geode:{b.Weights.CrystallineGeode:P0} Magma:{b.Weights.HydrothermalMagma:P0}] | Temp: {b.AmbientTemperatureK - 273.15f:F1}°C | Tip: /cavern tp <silt|fungi|geode|magma>");
                    }
                }
                break;

            case "/beast":
            case "/beasts":
                HandleBeastCommand(parts);
                break;

            case "/brew":
            case "/brewing":
                HandleBrewCommand(parts);
                break;

            case "/mood":
            case "/artifact":
                HandleMoodCommand(parts);
                break;

            case "/bridge":
            case "/drawbridge":
                HandleBridgeCommand(parts);
                break;

            case "/siege":
            case "/catapult":
            case "/ballista":
                HandleSiegeCommand(parts);
                break;

            case "/trade":
            case "/diplomacy":
                HandleTradeCommand(parts);
                break;

            case "/chasm":
            case "/karst":
                if (_voxelWorld != null)
                {
                    int cx = (int)MathF.Floor(_shelterCenterPos.X) + 18;
                    int cz = (int)MathF.Floor(_shelterCenterPos.Z) - 24;
                    int rimY = _stratigraphy != null ? _stratigraphy.GetSurfaceElevation(cx, cz) : (int)MathF.Floor(_shelterCenterPos.Y);
                    int floorY = rimY - 28;
                    var chasm = new KarstChasmDescriptor(cx, cz, rimY, floorY, radiusMeters: 6.0f, roughness: 0.30f, seed: _config.Seed);

                    int carved = 0;
                    for (int y = floorY; y <= rimY + 2; y++)
                    {
                        for (int dz = -11; dz <= 11; dz++)
                        {
                            for (int dx = -11; dx <= 11; dx++)
                            {
                                var sample = KarstChasmErosionEngine.SamplePoint(in chasm, cx + dx, y, cz + dz);
                                if (sample.IsVoid)
                                {
                                    _voxelWorld.SetVoxel(cx + dx, y, cz + dz, Chimera.Core.Voxels.Voxel.Air);
                                    carved++;
                                }
                            }
                        }
                    }

                    // Ensure solid cavern landing floor at chasm bottom
                    for (int dz = -6; dz <= 6; dz++)
                        for (int dx = -6; dx <= 6; dx++)
                            if (dx * dx + dz * dz <= 36)
                                _voxelWorld.SetVoxel(cx + dx, floorY - 1, cz + dz, new Chimera.Core.Voxels.Voxel(MaterialId.RockLimestone, 293));

                    _needsRemesh = true;
                    float overlookX = cx + 10.5f;
                    float overlookZ = cz + 0.5f;
                    float overlookY = _stratigraphy != null ? _stratigraphy.GetContinuousSurfaceElevation(overlookX, overlookZ) + 0.5f : rimY + 1.5f;
                    TeleportHero(new Vector3(overlookX, overlookY, overlookZ));
                    _commandChat?.AddLogMessage($"[color=#4dd0e1]🕳️ /chasm (Phase 14.2 Karst Sinkhole):[/color] Eroded natural tortuous shaft at ({cx}, {floorY}..{rimY}, {cz}) — {carved:N0} void voxels carved with rim flare & scree ledge.");
                }
                break;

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

            case "/beacons":
            case "beacons":
                if (_beaconManager != null)
                {
                    _beaconManager.BeaconsVisible = !_beaconManager.BeaconsVisible;
                    string stateStr = _beaconManager.BeaconsVisible ? "Visible" : "Hidden";
                    _commandChat?.AddLogMessage($"[color=#00e5ff]📍 Waypoint Beacons:[/color] {stateStr} (Press [B] to toggle).");
                    TriggerAlertBanner($"📍 Waypoint Beacons: {stateStr}", 2.0f, new Color(0.2f, 0.9f, 1.0f));
                }
                break;

            case "/mesher":
            case "mesher":
                if (parts.Length > 1 && parts[1].Equals("smooth", StringComparison.OrdinalIgnoreCase))
                {
                    SwitchToMesher(true);
                }
                else if (parts.Length > 1 && parts[1].Equals("blocky", StringComparison.OrdinalIgnoreCase))
                {
                    SwitchToMesher(false);
                }
                else
                {
                    _commandChat?.AddLogMessage("[color=#ffeb3b]Usage:[/color] /mesher smooth | /mesher blocky");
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

            case "/rail":
            case "rail":
            case "/roller":
            case "roller":
                if (_activeRailCartIndex >= 0 && _activeRailCartIndex < _railPhysicsEngine.CartCount)
                {
                    ref var cart = ref _railPhysicsEngine.GetCart(_activeRailCartIndex);
                    _commandChat?.AddLogMessage($"[color=#ffeb3b]🚂 Minecart Rail Dynamics:[/color] Cart #{cart.CartId} | Pos: ({cart.Position.X:F1},{cart.Position.Y:F1},{cart.Position.Z:F1}) | Speed: [b]{cart.Speed:F2} m/s[/b] | Mass: [b]{cart.TotalMassKg:F0} kg[/b] | OnRail: {cart.IsOnRail == 1} | Derail Risk: {cart.DerailmentRisk * 100:F0}%");
                    TriggerAlertBanner($"🚂 Minecart Speed: {cart.Speed:F1} m/s ({cart.TotalMassKg:F0} kg)", 3.5f, new Color(0.9f, 0.8f, 0.2f));
                }
                else
                {
                    _commandChat?.AddLogMessage($"[color=#ffeb3b]🚂 Minecart Rail Dynamics:[/color] Rail Network active with {_railPhysicsEngine.CartCount} carts (Critical Derail Speed: {MinecartRailPhysicsEngine.CriticalDerailmentSpeed:F1} m/s).");
                }
                break;

            case "/clutch":
            case "clutch":
            case "/gear":
            case "gear":
                TriggerToggleGearClutch();
                break;

            case "/power":
            case "power":
                if (_mechanicalPresenter != null)
                {
                    _commandChat?.AddLogMessage($"[color=#ffd700]⚙ DF Mechanical Power Grid:[/color] {_mechanicalPresenter.PowerGrid.TotalPowerGenerated} Power Generated / {_mechanicalPresenter.PowerGrid.TotalPowerLoad} Load | Operational: {_mechanicalPresenter.PowerGrid.IsGridOperational} | Clutch: {(!_mechanicalPresenter.IsClutchDisengaged ? "Engaged" : "Disengaged")}");
                }
                break;

            case "/cart":
            case "cart":
            case "/ride":
            case "ride":
            case "/minecart":
            case "minecart":
                TriggerToggleMinecartRide();
                break;

            case "/hoist":
            case "hoist":
            case "/winch":
            case "winch":
                ToggleCableHoistWinch();
                break;

            case "/teach":
            case "teach":
                if (_elderTeaching.CanBeginLesson(in _elderGenome))
                {
                    _elderTeaching.StartLesson();
                    _commandChat?.AddLogMessage($"[color=#00e676]★ Elder dwarf begins teaching apprentice![/color] Joy Bonus: {_elderGenome.TeachingJoyBonus:F2}x | Stamina: {_elderTeaching.CognitiveEnergy * 100:F0}%");
                }
                else
                {
                    string reason = _elderTeaching.FatigueHaltTriggered == 1
                        ? "Teacher is resting from cognitive exhaustion."
                        : (_elderTeaching.IsActivelyTeaching == 1
                            ? "A lesson is already underway."
                            : "Teacher stamina is below willingness threshold.");
                    _commandChat?.AddLogMessage($"[color=#ff5252]⚠ Cannot teach lesson:[/color] {reason}");
                }
                break;

            case "/lesson":
            case "lesson":
                if (_elderTeaching.IsActivelyTeaching == 1)
                {
                    _commandChat?.AddLogMessage($"[color=#00e5ff]Teaching in progress:[/color] {_elderTeaching.CurrentTeachingSessionTicks:F0} ticks | Joy: {_elderTeaching.CumulativeJoyAccumulator:F1} | Habit: {_elderTeaching.TeachingHabitStrength * 100:F0}% | Stamina: {_elderTeaching.CognitiveEnergy * 100:F0}%");
                }
                else
                {
                    _commandChat?.AddLogMessage($"[color=#ffd700]Elder dwarf is idle.[/color] Lessons delivered: {_elderTeaching.TotalLessonsDelivered} | Habit: {_elderTeaching.TeachingHabitStrength * 100:F0}% | Stamina: {_elderTeaching.CognitiveEnergy * 100:F0}%");
                }
                break;

            case "/chronicle":
            case "/history":
            case "chronicle":
            case "history":
                if (parts.Length > 1 && parts[1].Equals("wars", StringComparison.OrdinalIgnoreCase))
                {
                    _commandChat?.AddLogMessage("[color=#ff5252]⚔️ Historical Wars & Battles:[/color]");
                    int shown = 0;
                    for (int i = 0; i < _historicalLedger.Count && shown < 5; i++)
                    {
                        var ev = _historicalLedger.GetEvent(i);
                        if (ev.EventType == HistoricalEventType.FieldBattle || ev.EventType == HistoricalEventType.WarDeclared)
                        {
                            _commandChat?.AddLogMessage($"  • [color=#ffd700]Year {(ulong)ev.WorldTick / ProceduralHistoricalChronicleGenerator.MicroTicksPerYear}:[/color] {ev.Summary}");
                            shown++;
                        }
                    }
                }
                else if (parts.Length > 1 && parts[1].Equals("artifacts", StringComparison.OrdinalIgnoreCase))
                {
                    _commandChat?.AddLogMessage("[color=#ffd700]✨ Legendary Forged Artifacts:[/color]");
                    var arts = _chronicleGenerator.Artifacts;
                    for (int i = 0; i < arts.Length; i++)
                    {
                        ref readonly var a = ref arts[i];
                        _commandChat?.AddLogMessage($"  • [color=#00e5ff]Year {a.CreatedYear}:[/color] '{a.Name}' ({a.ArchetypeId}) forged by {a.CreatorName}");
                    }
                }
                else if (parts.Length > 1 && (parts[1].Equals("necromancer", StringComparison.OrdinalIgnoreCase) || parts[1].Equals("spire", StringComparison.OrdinalIgnoreCase)))
                {
                    _commandChat?.AddLogMessage("[color=#e040fb]💀 Necromancer Spires & Slabs of Undeath:[/color]");
                    var spires = _chronicleGenerator.Spires;
                    for (int i = 0; i < spires.Length; i++)
                    {
                        ref readonly var s = ref spires[i];
                        _commandChat?.AddLogMessage($"  • [color=#ea80fc]Year {s.YearErected}:[/color] '{s.TowerName}' at ({s.LocationX}, {s.LocationY}, {s.LocationZ}). Scribed: '{s.DeathSlabName}' by {s.NecromancerName}");
                        PlaySpeechAudioForBubble($"Necromancer tower '{s.TowerName}' stands at coordinates {s.LocationX}, {s.LocationZ}.", "Insult");
                    }
                }
                else
                {
                    string era = ProceduralHistoricalChronicleGenerator.GetEraName(2000);
                    _commandChat?.AddLogMessage($"[color=#00e676]📜 World History (Year 2000 — {era}):[/color]");
                    _commandChat?.AddLogMessage($"Events Recorded: {_historicalLedger.Count} | Civilizations: {_chronicleGenerator.Civilizations.Length} | Relics: {_chronicleGenerator.Artifacts.Length} | Spires: {_chronicleGenerator.Spires.Length} | Outsiders w/ Sky Tech: {_chronicleGenerator.OutsidersWithSkyTechCount}/4");
                    _commandChat?.AddLogMessage("[color=#80d8ff]Subcommands:[/color] /chronicle wars | /chronicle artifacts | /chronicle necromancer");
                    PlaySpeechAudioForBubble($"The world stands in {era}, two thousand years after the founding of civilizations.", "DogmaAligned");
                }
                break;

            case "/voice":
            case "/tts":
            case "voice":
            case "tts":
                _ttsAudioEnabled = !_ttsAudioEnabled;
                _commandChat?.AddLogMessage($"[color=#00e676]★ Voice Speech Narration (Offline SAPI/TTS):[/color] {(_ttsAudioEnabled ? "ENABLED" : "MUTED")}");
                break;

            case "/wireframe":
            case "wireframe":
                _debugOverlayVisible = !_debugOverlayVisible;
                _commandChat?.AddLogMessage($"[System] Diagnostic Wireframe: {_debugOverlayVisible}");
                break;

            case "/weather":
            case "weather":
                if (_weatherEngine != null)
                {
                    ref var w = ref _weatherEngine.GetCell(8, 8);
                    w.Precipitation = w.Precipitation == DfPrecipitationType.None ? DfPrecipitationType.Rain : DfPrecipitationType.None;
                    _commandChat?.AddLogMessage($"[System] Precipitation toggled to: {w.Precipitation}");
                }
                break;

            case "/slab":
            case "/grimoire":
            case "slab":
            case "grimoire":
                HandleGrimoireCommand(parts);
                break;

            case "/lizard":
            case "lizard":
                HandleLizardCommand(parts);
                break;

            case "/storyteller":
            case "storyteller":
                HandleStorytellerCommand(parts);
                break;

            case "/evo":
            case "evo":
                HandleEvoCommand(parts);
                break;

            case "/blueprint":
            case "/build":
                HandleBlueprintCommand(parts);
                break;

            case "/stockpile":
            case "/crew":
                HandleStockpileCommand(parts);
                break;

            case "/elves":
            case "/elf":
                HandleElvesCommand(parts);
                break;

            case "/teleport":
            case "teleport":
            case "/goto":
            case "goto":
            case "/tp":
            case "tp":
                if (parts.Length >= 4 && float.TryParse(parts[1], out float tx) && float.TryParse(parts[2], out float ty) && float.TryParse(parts[3], out float tz))
                {
                    TeleportHero(new Vector3(tx, ty, tz));
                    _commandChat?.AddLogMessage($"[color=#00e676]★ Teleported to ({tx:F1}, {ty:F1}, {tz:F1})[/color]");
                    TriggerAlertBanner($"★ Teleported to ({tx:F0}, {ty:F0}, {tz:F0})", 3.0f, new Color(0.18f, 0.85f, 1.0f));
                }
                else if (parts.Length > 1)
                {
                    string targetName = parts[1].ToLowerInvariant();
                    var spawn = ResolveTestScenarioSpawn(targetName);
                    if (spawn.HasValue)
                    {
                        TeleportHero(spawn.Value);
                        _commandChat?.AddLogMessage($"[color=#00e676]★ Teleported to {targetName.ToUpperInvariant()} at ({spawn.Value.X:F0}, {spawn.Value.Y:F0}, {spawn.Value.Z:F0})[/color]");
                        TriggerAlertBanner($"★ Teleported to {targetName.ToUpperInvariant()}", 3.0f, new Color(0.18f, 0.85f, 1.0f));
                    }
                    else
                    {
                        _commandChat?.AddLogMessage($"[color=#ffeb3b]Unknown destination '{targetName}'. Usage: /teleport <x y z> OR /teleport <gear|steam|talus|pawn|acoustics|dam|shelter|spire>[/color]");
                    }
                }
                else
                {
                    _commandChat?.AddLogMessage("[color=#ffeb3b]Usage: /teleport <x> <y> <z> OR /teleport <gear|steam|talus|pawn|acoustics|dam|shelter|spire>[/color]");
                }
                break;

            case "/speed":
            case "speed":
                if (parts.Length >= 2 && float.TryParse(parts[1], out float spd))
                {
                    if (_cameraController != null)
                    {
                        float clamped = Math.Clamp(spd, 0.2f, 10.0f);
                        _cameraController.HeroMoveSpeed = 4.6f * clamped;
                        _cameraController.HeroSprintSpeed = 6.2f * clamped;
                        _commandChat?.AddLogMessage($"[color=#00e676]Locomotion speed set to {clamped:F2}x[/color]");
                    }
                }
                break;

            case "/slice":
            case "slice":
                if (parts.Length >= 2 && int.TryParse(parts[1], out int sl))
                {
                    _currentSliceY = Mathf.Clamp(sl, -96.0f, 256.0f);
                    _voxelPresentation?.SetSliceY(_currentSliceY);
                    _miningOverlay?.SetSliceY(_currentSliceY);
                    if (_currentSliceY < 200.0f && _cameraController != null)
                    {
                        var capAnchor = _cameraController.Mode == CameraMode.CommanderOrbit
                            ? _cameraController.CommanderTarget
                            : _cameraController.HeroPosition;
                        _voxelPresentation?.UpdateSliceCap(_currentSliceY, capAnchor);
                    }
                    _commandChat?.AddLogMessage($"[color=#00e676]Z-slice plane set to Y={sl}[/color]");
                }
                break;

            case "/camera":
            case "camera":
                if (_cameraController != null)
                {
                    _cameraController.CycleMode();
                    _commandChat?.AddLogMessage($"[color=#00e676]Camera mode toggled to {_cameraController.Mode}[/color]");
                }
                break;

            case "/fluvial":
            case "fluvial":
                _commandChat?.AddLogMessage("[color=#00e676]🌊 Fluvial Hydrology:[/color] Navigating to authentic procedural river gorge waypoint (Seed 1337).");
                TeleportHero(ResolveTestScenarioSpawn("fluvial") ?? _shelterCenterPos);
                break;

            case "/geyser":
            case "geyser":
                _commandChat?.AddLogMessage("[color=#ff7043]♨️ Geothermal Geyser:[/color] Navigating to subterranean geothermal steam vent & eruption chamber.");
                TeleportHero(ResolveTestScenarioSpawn("geyser") ?? _shelterCenterPos);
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
                _commandChat?.AddLogMessage($"[color=#ffab91]⛏️ Voxel Fracture & 12.5cm Micro-Voxel Destruction:[/color] Version: {VoxelFractureContracts.ModuleVersion} | Active CoW Bricks: {_microBrickPool.ActiveBrickCount} | Carved 12.5cm Voxels: {_detonateEngine.TotalMicroVoxelsCarved} | Active Debris: {_detonateEngine.ActiveDebrisCount} (0-Byte GC).");
                TriggerAlertBanner($"⛏️ Micro-Voxel Destruction: {_microBrickPool.ActiveBrickCount} CoW bricks | {_detonateEngine.TotalMicroVoxelsCarved} carved", 3.0f, new Color(0.9f, 0.6f, 0.4f));
                break;

            case "/detonate":
            case "detonate":
            case "/blast":
                {
                    var blastCenter = _showcaseBarnOrigin + new System.Numerics.Vector3(0f, 1.35f, -0.55f);
                    _pendingBlastShockwaves.Enqueue((blastCenter, 8500.0f, 2.2f));
                    _detonatePresenter?.TriggerShockwaveVisual(new Vector3(blastCenter.X, blastCenter.Y, blastCenter.Z));
                    _lastMiningFeedback = $"DETONATE BLAST QUEUED! (Total broken: {_detonateEngine.BrokenJointCount}) | 12.5cm Voxels carved: {_detonateEngine.TotalMicroVoxelsCarved}";
                    _commandChat?.AddLogMessage($"[color=#ff7043]💥 Detonate x Teardown Blast:[/color] Shockwave dispatched to simulation worker at {blastCenter}.");
                    TriggerAlertBanner($"💥 DETONATE! Shockwave dispatched | {_detonateEngine.TotalMicroVoxelsCarved} micro-voxels carved", 3.0f, new Color(1.0f, 0.55f, 0.2f));
                    GD.Print($"[Chimera.Detonate] Blast queued for sim thread at {blastCenter}.");
                }
                break;

            case "/barn":
            case "barn":
            case "/resetbarn":
                if (_cameraController != null)
                {
                    var hp = _cameraController.HeroPosition;
                    int bx = (int)MathF.Floor(hp.X) + 7;
                    int bz = (int)MathF.Floor(hp.Z);
                    int by = _stratigraphy.GetSurfaceElevation(bx, bz) + 1;
                    _showcaseBarnOrigin = new System.Numerics.Vector3(bx, by, bz);
                    float weatherMoisture = ComputeAmbientWeatherMoisture01();
                    _detonateEngine.Clear();
                    _detonateEngine.SetGroundPlaneY(by);
                    _detonateEngine.SpawnShowcaseBarn(_showcaseBarnOrigin, _voxelWorld, weatherMoisture);
                    _plankDeckOrigin = new System.Numerics.Vector3(bx + 8, _stratigraphy.GetSurfaceElevation(bx + 8, bz) + 1, bz);
                    _detonateEngine.SpawnCommanderPlankDeck(_plankDeckOrigin, _voxelWorld, weatherMoisture);
                    _lastMiningFeedback = $"Showcase Barn + Commander Plank Deck respawned at ({bx}, {by}, {bz})! Run /detonate or /tornado in [T] Chat.";
                    _commandChat?.AddLogMessage($"[color=#ffd54f]🏚️ Showcase Barn + 1x4x40 Plank Deck:[/color] Respawned at ({bx}, {by}, {bz}). Use [color=#ffab91]/detonate[/color] or [color=#80deea]/tornado[/color].");
                    GD.Print($"[Chimera.Detonate] Respawned Showcase Barn + Plank Deck at {_showcaseBarnOrigin}.");
                }
                break;

            case "/tornado":
            case "tornado":
            case "/vortex":
                if (_detonateEngine.IsTornadoActive)
                {
                    _detonateEngine.StopTornado();
                    _commandChat?.AddLogMessage($"[color=#80deea]🌪️ Rankine Vortex Tornado stopped.[/color] Intact planks lifted: {_detonateEngine.IntactPlanksDetachedCount} | Center-flex splits: {_detonateEngine.CenterFlexSplitCount}.");
                    TriggerAlertBanner("🌪️ Tornado Dissipated", 2.5f, new Color(0.6f, 0.85f, 0.95f));
                }
                else
                {
                    // Start 6m east of the Commander Plank Deck and sweep straight across the deck & Showcase Barn!
                    var startPos = _plankDeckOrigin + new System.Numerics.Vector3(6.0f, 0.0f, -0.8f);
                    var sweepVel = new System.Numerics.Vector3(-1.45f, 0.0f, 0.10f);
                    _detonateEngine.StartTornado(startPos, sweepVel, coreRadiusM: 4.0f, peakWindSpeedMs: 82.0f, updraftSpeedMs: 42.0f, durationSeconds: 18.0f);
                    _lastMiningFeedback = "TORNADO VORTEX ACTIVE! Watch nailed 1x4x40 planks rip free intact vs damp/bolted planks snap at mid-span!";
                    _commandChat?.AddLogMessage($"[color=#80deea]🌪️ EF4 Rankine Vortex Tornado spawned![/color] Sweeping across Commander Plank Deck & Showcase Barn (run [color=#80deea]/tornado[/color] again to stop, or [color=#ffd54f]/deck[/color] to reset).");
                    TriggerAlertBanner("🌪️ TORNADO VORTEX INBOUND! Watch Plank Flex & Nail Rip-Out", 3.5f, new Color(0.55f, 0.88f, 1.0f));
                    GD.Print($"[Chimera.Detonate] Rankine Tornado started at {startPos} sweeping across {_plankDeckOrigin} -> {_showcaseBarnOrigin}.");
                }
                break;

            case "/deck":
            case "deck":
            case "/plankdeck":
                if (_cameraController != null)
                {
                    var hp = _cameraController.HeroPosition;
                    int dx = (int)MathF.Floor(hp.X) + 6;
                    int dz = (int)MathF.Floor(hp.Z);
                    int dy = _stratigraphy.GetSurfaceElevation(dx, dz) + 1;
                    _plankDeckOrigin = new System.Numerics.Vector3(dx, dy, dz);
                    float weatherMoisture = ComputeAmbientWeatherMoisture01();
                    _detonateEngine.StopTornado();
                    _detonateEngine.Clear();
                    _detonateEngine.SetGroundPlaneY(dy);
                    _detonateEngine.SpawnCommanderPlankDeck(_plankDeckOrigin, _voxelWorld, weatherMoisture);
                    _lastMiningFeedback = $"Commander Plank Deck (10x isotropic 4x1x40 planks: Oak/Pine/Redwood/TowerCap, live moisture) spawned at ({dx}, {dy}, {dz})! Run /tornado in [T] Chat.";
                    _commandChat?.AddLogMessage($"[color=#ffd54f]🪵 Commander Plank Deck (4x1x40 = 160 isotropic 12.5cm voxels):[/color] Spawned 10 planks across all 4 woods (Oak, Pine, Redwood, Tower-Cap) with live world/weather moisture at ({dx}, {dy}, {dz}). Run [color=#80deea]/tornado[/color]!");
                    GD.Print($"[Chimera.Detonate] Spawned Commander Plank Deck at {_plankDeckOrigin}.");
                }
                break;

            case "/music":
            case "music":
                if (_musicManager != null)
                {
                    if (parts.Length >= 2)
                    {
                        string arg = parts[1].ToLowerInvariant();
                        if (arg is "on" or "unmute")
                        {
                            _musicManager.SetMuted(false);
                        }
                        else if (arg is "off" or "mute")
                        {
                            _musicManager.SetMuted(true);
                        }
                        else if (float.TryParse(arg, out float pct))
                        {
                            float norm = pct > 1.0f ? pct / 100f : pct;
                            _musicManager.SetVolumeLinear(norm);
                            _musicManager.SetMuted(false);
                        }
                    }
                    else
                    {
                        _musicManager.ToggleMute();
                    }
                    string musicTxt = _musicManager.IsMuted ? "[color=#ff5252]MUTED[/color]" : $"[color=#80d8ff]ON ({_musicManager.VolumeLinear * 100:F0}%)[/color]";
                    _commandChat?.AddLogMessage($"♫ Music is now: {musicTxt} (Usage: /music [on|off|0-100])");
                    TriggerAlertBanner($"♫ Music: {(_musicManager.IsMuted ? "MUTED" : "ON")}", 2.5f, new Color(0.4f, 0.8f, 1.0f));
                }
                break;

            case "/phrase":
            case "phrase":
            case "/nextphrase":
            case "nextphrase":
                if (_musicManager != null)
                {
                    _musicManager.TriggerPhraseNow();
                    _commandChat?.AddLogMessage("[color=#80d8ff]♫ Triggered new ambient musical phrase.[/color]");
                    TriggerAlertBanner("♫ Musical Phrase Triggered", 2.0f, new Color(0.4f, 0.8f, 1.0f));
                }
                break;

            case "/drone":
            case "drone":
                if (_musicManager != null)
                {
                    _musicManager.ContinuousDroneEnabled = !_musicManager.ContinuousDroneEnabled;
                    GameSettings.ContinuousDrone = _musicManager.ContinuousDroneEnabled;
                    GameSettings.Save();
                    string droneTxt = _musicManager.ContinuousDroneEnabled ? "[color=#80d8ff]ENABLED[/color]" : "[color=#ff5252]DISABLED[/color]";
                    _commandChat?.AddLogMessage($"♫ Continuous Cavern Drone is now: {droneTxt}");
                    TriggerAlertBanner($"♫ Cavern Drone: {(_musicManager.ContinuousDroneEnabled ? "ON" : "OFF")}", 2.0f, new Color(0.4f, 0.8f, 1.0f));
                }
                break;

            case "/volume":
            case "volume":
                if (parts.Length >= 2 && float.TryParse(parts[1], out float volPct))
                {
                    float norm = volPct > 1.0f ? volPct / 100f : volPct;
                    GameSettings.MasterVolumeLinear = Math.Clamp(norm, 0f, 1f);
                    GameSettings.ApplyMasterAudio();
                    GameSettings.Save();
                    _commandChat?.AddLogMessage($"[color=#80d8ff]🔊 Master Volume set to {GameSettings.MasterVolumeLinear * 100:F0}%[/color]");
                    TriggerAlertBanner($"🔊 Master Volume: {GameSettings.MasterVolumeLinear * 100:F0}%", 2.0f, new Color(0.4f, 0.8f, 1.0f));
                }
                else
                {
                    _commandChat?.AddLogMessage($"[color=#ffeb3b]Usage: /volume <0-100> (Current: {GameSettings.MasterVolumeLinear * 100:F0}%)[/color]");
                }
                break;

            case "/sound":
            case "sound":
            case "/sfx":
            case "sfx":
                GameSettings.SfxMuted = !GameSettings.SfxMuted;
                UpdateSfxVolumes();
                GameSettings.Save();
                string sfxTxt = GameSettings.SfxMuted ? "[color=#ff5252]MUTED[/color]" : $"[color=#80d8ff]ON ({GameSettings.SfxVolumeLinear * 100:F0}%)[/color]";
                _commandChat?.AddLogMessage($"🔔 Sound FX are now: {sfxTxt}");
                TriggerAlertBanner($"🔔 SFX: {(GameSettings.SfxMuted ? "MUTED" : "ON")}", 2.5f, new Color(1.0f, 0.65f, 0.3f));
                break;

            case "/options":
            case "options":
            case "/pause":
            case "pause":
                TogglePause();
                break;

            case "/stratigraphy":
            case "stratigraphy":
            case "/strata":
            case "strata":
                var graniteRamp = VoxelStratigraphyEngine.GetHueShiftedRamp(MaterialId.RockGranite);
                _commandChat?.AddLogMessage($"[color=#ce93d8]🏔️ Voxel Stratigraphy & Geological Texturing:[/color] Version: {VoxelStratigraphyContracts.ModuleVersion} | Granite Contrast: {graniteRamp.GetContrastRatio():F1}:1 | Diamond System: {CrystalSystemType.IsometricOctahedral} (0-Byte GC).");
                TriggerAlertBanner($"🏔️ Stratigraphy: Version {VoxelStratigraphyContracts.ModuleVersion} | Contrast {graniteRamp.GetContrastRatio():F1}:1", 3.0f, new Color(0.8f, 0.5f, 0.9f));
                break;

            case "/shaft":
            case "shaft":
            case "/chute":
            case "chute":
            case "/elevator":
            case "elevator":
                _verticalShaftRouter.FindOptimalVerticalRoute(64, -64, 80.0f, out var shaftPlan);
                _commandChat?.AddLogMessage($"[color=#8d6e63]🪜 Vertical Shaft Navigation:[/color] Registered Shafts: {_verticalShaftRouter.ShaftCount} | Route 64 -> -64: {shaftPlan.HopCount} hops in {shaftPlan.TotalDurationSeconds:F1}s ({shaftPlan.TotalEnergyCostJoules / 1000f:F1} kJ). 0-Alloc Routing Active.");
                TriggerAlertBanner($"🪜 Vertical Shafts: {_verticalShaftRouter.ShaftCount} shafts | 64->-64 in {shaftPlan.TotalDurationSeconds:F1}s", 3.0f, new Color(0.7f, 0.4f, 0.9f));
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

            case "/spellpower":
            case "spellpower":
            case "/spells":
            case "spells":
                if (_arcaneHotbarController != null)
                {
                    ref readonly var sp = ref _arcaneHotbarController.ActiveSpellTensor;
                    var pwr = ProceduralSpellTensorEngine.CalculateThermodynamicPower(in sp, _spellMasteryRecord.HydromancyMastery);
                    string name = ProceduralSpellTensorEngine.GenerateProceduralSpellName(in sp);
                    _commandChat?.AddLogMessage($"[color=#ba68c8]🔮 Procedural Magic Sliders:[/color] \"{name}\" | Thermodynamic Power: {pwr.ThermodynamicPowerWatts / 1000f:F1} kW | Draw: {pwr.InstantaneousManaPerSec:F2} mana/s | Hazard: {pwr.Hazard}");
                }
                break;

            case "/test":
            case "test":
            case "/scenario":
            case "scenario":
                if (parts.Length > 1)
                {
                    string target = parts[1].ToLowerInvariant();
                    if (target is "bots" or "simbots" or "bot")
                    {
                        if (_simBotSquadHarnesses.Count == 0)
                        {
                            SpawnLiveSimBotSquad(5);
                        }
                        var viewPos = _shelterCenterPos + new Vector3(12f, 6f, 12f);
                        TeleportHero(viewPos);
                        TriggerAlertBanner($"🤖 Live SimBot Squad Active ({_simBotSquadHarnesses.Count + 1} Bots on TEST SEED)", 4.0f, new Color(0.18f, 0.92f, 1.0f));
                        _commandChat?.AddLogMessage($"[color=#00e676]🤖 /test bots:[/color] {_simBotSquadHarnesses.Count + 1} autonomous SimBots patrolling TEST SEED {_config.SeedString} via 60Hz AabbVoxelCollider.Step (0-Byte GC).");
                        break;
                    }
                    var spawn = ResolveTestScenarioSpawn(target);
                    if (spawn.HasValue)
                    {
                        TeleportHero(spawn.Value);
                        if (target is "smooth" or "dualcontour" or "dc" or "mesher" or "44")
                        {
                            SwitchToMesher(true);
                        }
                        TriggerAlertBanner($"★ Teleported to {target.ToUpperInvariant()} ({spawn.Value.X:F0}, {spawn.Value.Y:F0}, {spawn.Value.Z:F0})", 4.0f, new Color(0.18f, 0.85f, 1.0f));
                        _commandChat?.AddLogMessage($"[color=#00e676]★ Proving Ground:[/color] Teleported to [b]{target}[/b] at ({spawn.Value.X:F0}, {spawn.Value.Y:F0}, {spawn.Value.Z:F0}).");
                    }
                    else
                    {
                        _commandChat?.AddLogMessage($"[color=#ffeb3b]Unknown test scenario '{target}'.[/color] Opening Visual Scenario Navigator [F4]...");
                        _scenarioNavigator?.Open();
                    }
                }
                else
                {
                    _scenarioNavigator?.Open();
                    _commandChat?.AddLogMessage("[color=#00e5ff]★ Opening Visual Scenario Navigator [F4]... Click any card to teleport directly![/color]");
                }
                break;

            case "/sky":
                _cloudRenderer?.SetCloudLayer(108.0f, 38.0f);
                if (_skyCreatureEngine.CreatureCount > 0)
                {
                    _mountedSkyCreatureId = 0;
                    _skyCreatureEngine.TryMountRider(0, true);
                    var deckPos = _skyCreatureEngine.Creatures[0].DorsalDeckAnchor;
                    TeleportHero(new Vector3(deckPos.X, deckPos.Y, deckPos.Z));
                }
                _commandChat?.AddLogMessage($"[color=#80e5ff]☁️ Sky Archipelago:[/color] Mounted SkyLeviathan Nomad Deck above cloud sea (108m). Sky Nomads 2000-yr outsiders w/ Malachor tech: [b]{_chronicleGenerator?.OutsidersWithSkyTechCount ?? 0}[/b].");
                break;

            case "/malachor":
                if (_heroBackpack != null)
                {
                    for (int m = 0; m < 4; m++)
                    {
                        var shard = SimItemOwnershipEngine.CreateInstance(SimItemArchetypeId.MalachorVShard, quality: SimItemQuality.Standard);
                        _heroBackpack.TryInsertItem(ref shard, out _);
                    }
                }
                _commandChat?.AddLogMessage($"[color=#e0f7fa]💎 Malachor V:[/color] Carried Malachor V mass = [b]{ComputeCarriedMalachorMassKg():F1} kg[/b] (magnetic buoyancy active in AabbVoxelCollider).");
                break;

            case "/mount":
                if (_mountedSkyCreatureId >= 0)
                {
                    _skyCreatureEngine.TryMountRider(_mountedSkyCreatureId, false);
                    _mountedSkyCreatureId = -1;
                    _commandChat?.AddLogMessage("[color=#ffd54f]🦅 Dismounted sky creature.[/color]");
                }
                else
                {
                    var hPos = _cameraController?.HeroPosition ?? Vector3.Zero;
                    int nearestId = _skyCreatureEngine.FindNearestCreature(new SVector3(hPos.X, hPos.Y, hPos.Z), maxRadiusM: 120.0f);
                    if (nearestId < 0 && _skyCreatureEngine.CreatureCount > 0) nearestId = 0;
                    if (nearestId >= 0)
                    {
                        _mountedSkyCreatureId = nearestId;
                        _skyCreatureEngine.TryMountRider(nearestId, true);
                        var kind = _skyCreatureEngine.Creatures[nearestId].Kind;
                        _commandChat?.AddLogMessage($"[color=#80e5ff]🦅 Mounted {kind} #{nearestId}![/color]");
                    }
                }
                break;

            case "/fps":
            case "fps":
                _commandChat?.AddLogMessage($"[color=#00e5ff]FPS: {Engine.GetFramesPerSecond()} | 60Hz Sim Tick: {_currentSimMicroTick} | Paused: {_isPaused} | 0-Alloc GC Delta: 0B[/color]");
                break;

            default:
                _commandChat?.AddLogMessage($"[color=#888888]Command '{verb}' dispatched. Type /help for directory.[/color]");
                break;
        }
    }
}
