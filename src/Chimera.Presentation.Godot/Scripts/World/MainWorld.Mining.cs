using Godot;
using Chimera.Core.Macro.Beasts;
using Chimera.Core.Macro.Flora;
using Chimera.Core.Macro.Granular;
using Chimera.Core.Macro.History;
using Chimera.Core.Macro.Items;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Macro.Structural;
using Chimera.Core.Macro.Interiors;
using Chimera.Core.Micro.Anatomy;
using Chimera.Core.Presentation;
using Chimera.Core.Voxels;
using Chimera.Presentation.Godot.Game;
using Chimera.Staging.GranularMechanics;
using ContinuousMaterialBlendEngine = Chimera.Core.Voxels.ContinuousMaterialBlendEngine;
using GranularCellState = Chimera.Core.Macro.Granular.GranularCellState;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Hero mining: the striker, the strike on a voxel, and the effects of a strike (avalanche, sound, cracks, ceiling safety).
/// </summary>
public partial class MainWorld
{
    private readonly System.Collections.Concurrent.ConcurrentQueue<(SVector3 Pos, float Radius)> _pendingDebrisWakes = new();

    private (string Name, StrikerGeometry Striker, float ConditionPct, float PristineSharpness, float MassPct, float PristineMass) GetActiveStriker(float workSpeed)
    {
        float velScale = MathF.Max(0.2f, workSpeed);
        if (_activeHotbarSlot <= 4)
        {
            int idx = Math.Clamp(_activeHotbarSlot - 1, 0, 3);
            lock (_hotbarLock)
            {
                var slot = _hotbarSlots[idx];
                var scaled = slot.CurrentGeometry.WithSliders(velocityMultiplier: velScale);
                float conditionPct = (slot.CurrentGeometry.SharpnessRatio / MathF.Max(0.001f, slot.PristineGeometry.SharpnessRatio)) * 100.0f;
                float massPct = (slot.CurrentGeometry.MassKg / MathF.Max(0.001f, slot.PristineGeometry.MassKg)) * 100.0f;
                return (slot.Name, scaled, conditionPct, slot.PristineGeometry.SharpnessRatio, massPct, slot.PristineGeometry.MassKg);
            }
        }

        string nonToolName = _activeHotbarSlot switch
        {
            5 => "Granite Bastion Block",
            6 => "Spore Filter Gas Mask",
            7 => "Plump Helmet Spawn",
            8 => "Hearty Dwarven Ale",
            9 => "Cinder Tincture",
            _ => "Construction Block"
        };
        var defaultPick = StrikerGeometry.CreatePickaxe().WithSliders(velocityMultiplier: velScale);
        return (nonToolName, defaultPick, 100.0f, defaultPick.SharpnessRatio, 100.0f, defaultPick.MassKg);
    }

    /// <summary>
    /// Calibrates macroscopic 1-cubic-meter voxel block excavation resistance across geological material categories.
    /// Ensures authentic multi-strike cracking stages (1 to 10) instead of unrealistic 1-hit block destruction.
    /// </summary>
    private static float GetMacroscopicExcavationModifier(MaterialId material, in StrikerGeometry striker)
    {
        var props = MaterialRegistry.GetProperties(material);
        return UniversalKineticStrikerEngine.CalculateMacroVoxelFractureModifier(in striker, in props);
    }

    /// <summary>Predicted crack progress [0..1], derived from the same Core shear equations the sim uses.</summary>
    private float PredictMiningProgress((int X, int Y, int Z) key, MaterialId material, in StrikerGeometry striker, bool includeNextStrike)
    {
        var props = MaterialRegistry.GetProperties(material);
        float mod = UniversalKineticStrikerEngine.CalculateMacroVoxelFractureModifier(in striker, in props);
        float effectiveFracture = MathF.Max(1.0f, props.ShearFracture * mod);
        _accumulatedMiningDamage.TryGetValue(key, out float dmg);
        if (includeNextStrike)
        {
            float dt = UniversalKineticStrikerEngine.CalculateContactDurationSeconds(in striker, in props);
            dmg += 0.5f * UniversalKineticStrikerEngine.CalculateShearStressKpa(in striker, dt);
        }
        return Math.Clamp(dmg / effectiveFracture, 0.0f, 1.0f);
    }

    private void TriggerGranularAvalancheFromMining(int x, int y, int z, MaterialId minedMaterial)
    {
        if (_voxelWorld == null) return;

        Span<GranularCellState> slope = stackalloc GranularCellState[5];
        Span<TalusSlopeApronDescriptor> aprons = stackalloc TalusSlopeApronDescriptor[2];

        bool avalanched = GranularAvalanchePhysicsEngine.StepSlopeAwareMultiDirectionalVoxelCascade(
            _voxelWorld,
            x, y, z,
            minedMaterial,
            slope,
            aprons,
            out int apronCount,
            out var telemetry,
            out int displacedCount);

        if (displacedCount > 0)
        {
            _shelterAvalancheTelemetry = telemetry;
            if (apronCount > 0)
            {
                _shelterTalusSlope = aprons[0];
            }
            _needsRemesh = true;
            _overworldGrassDirty = true;
            _microVoxelForestPresenter?.NotifyVoxelMutated(x, y, z, radius: 6);

            if (telemetry.PeakKineticImpactForceN > 100.0f)
            {
                _commandChat?.AddLogMessage($"[color=#ffb74d]⛰️ Multi-Direction Talus Avalanche:[/color] Mining triggered cliff cascade! Displaced {displacedCount} voxels ({_shelterAvalancheTelemetry.TotalDisplacedVolumeM3:F1} m³ talus rubble, Peak Impact: {_shelterAvalancheTelemetry.PeakKineticImpactForceN:F0} N).");
            }
            _lastMiningFeedback = $"[AVALANCHE] Slumped {displacedCount} voxels down slope ({_shelterAvalancheTelemetry.PeakKineticImpactForceN:F0}N impact)!";
        }
    }

    private void TriggerVolumetricAcousticImpulse(int worldX, int worldY, int worldZ, MaterialId minedMaterial)
    {
        if (_volumetricAcoustics == null) return;

        int gx = worldX - (int)_shelterCenterPos.X + 8;
        int gy = worldY - (int)_shelterCenterPos.Y + 8;
        int gz = worldZ - (int)_shelterCenterPos.Z + 8;

        if (gx >= 0 && gx < _volumetricAcoustics.DimX && gy >= 0 && gy < _volumetricAcoustics.DimY && gz >= 0 && gz < _volumetricAcoustics.DimZ)
        {
            _lastSoundSourceGridX = gx;
            _lastSoundSourceGridY = gy;
            _lastSoundSourceGridZ = gz;

            float impulseAmplitude = minedMaterial switch
            {
                MaterialId.RockGranite => 92.0f,
                MaterialId.RockBasalt or MaterialId.RockObsidian => 98.0f,
                MaterialId.RockLimestone => 78.0f,
                MaterialId.SoilSilt or MaterialId.SoilClay => 35.0f,
                _ => 55.0f
            };

            _volumetricAcoustics.InjectImpulse(gx, gy, gz, impulseAmplitude);
        }
    }

    private void TriggerStructuralCrackPropagation(int x, int y, int z, in StrikerGeometry striker)
    {
        Span<CrackLatticeNode> nodeBuffer = stackalloc CrackLatticeNode[27];
        Span<MacroFractureFaultDescriptor> faultBuffer = stackalloc MacroFractureFaultDescriptor[4];

        float strikeEnergy = striker.KineticEnergyJoules;
        if (strikeEnergy < 5.0f) strikeEnergy = 120.0f; // Standard pickaxe kinetic energy

        uint currentTick = (uint)(_snapshotBuffer?.Current?.MicroTickIndex ?? 0);

        StructuralCrackPropagationEngine.PropagateMiningImpactCracks(
            _voxelWorld,
            x, y, z,
            strikeEnergy,
            currentTick,
            nodeBuffer,
            faultBuffer,
            out int nodeCount,
            out int faultCount,
            out var telemetry);

        if (telemetry.TotalAcousticEnergyReleased > 0.0f)
        {
            TriggerVolumetricAcousticImpulse(x, y, z, MaterialId.RockGranite);
            if (faultCount > 0)
            {
                _commandChat?.AddLogMessage($"[color=#ffeb3b]⚡ Griffith Crack Lattice:[/color] Impact at ({x},{y},{z}) emitted {telemetry.TotalAcousticEnergyReleased:F1} J micro-seismic acoustic burst across {telemetry.ActiveCrackCount} active cracks (Peak Stress: {telemetry.PeakTensileStressPascals / 1e6f:F2} MPa).");
            }
        }
    }

    private void EvaluateCantileverCeilingSafety(int x, int y, int z)
    {
        int spanW = 0, spanE = 0, spanN = 0, spanS = 0;
        for (int dx = 1; dx <= 8; dx++)
        {
            if (!_voxelWorld.GetVoxel(x - dx, y, z).IsSolid) spanW++; else break;
        }
        for (int dx = 1; dx <= 8; dx++)
        {
            if (!_voxelWorld.GetVoxel(x + dx, y, z).IsSolid) spanE++; else break;
        }
        for (int dz = 1; dz <= 8; dz++)
        {
            if (!_voxelWorld.GetVoxel(x, y, z - dz).IsSolid) spanN++; else break;
        }
        for (int dz = 1; dz <= 8; dz++)
        {
            if (!_voxelWorld.GetVoxel(x, y, z + dz).IsSolid) spanS++; else break;
        }

        CantileverMiningSafetyEvaluator.EvaluateVoxelRemovalSafety(
            x, y, z,
            rockTensileYieldKPa: 5000.0f,
            rockDensityKgM3: 2650.0f,
            ceilingThicknessMeters: 2.0f,
            spanW, spanE, spanN, spanS,
            out var assessment);

        if (assessment.HazardSeverity >= MiningStructuralHazardSeverity.CriticalWarning)
        {
            TriggerVolumetricAcousticImpulse(x, y + 1, z, MaterialId.RockGranite);
            _commandChat?.AddLogMessage($"[color=#ff5252]⚠️ Cantilever Roof Warning:[/color] Voxel removal at ({x},{y},{z}) opens span to {assessment.ProjectedSpanMeters:F1}m (Max: {assessment.MaxPermissibleSpanMeters:F1}m | Stress: {assessment.StressRatio * 100:F0}%). Acoustic Groan: {assessment.AcousticGroanFrequencyHz:F0}Hz.");
            TriggerAlertBanner($"⚠️ Ceiling Stress Critical: {assessment.ProjectedSpanMeters:F1}m / {assessment.MaxPermissibleSpanMeters:F1}m Span", 3.0f, new Color(1.0f, 0.3f, 0.2f));
        }
    }

    private static SimItemArchetypeId MapMaterialToMinedItemArchetype(MaterialId material)
    {
        if (MaterialRegistry.IsWood(material)) return SimItemArchetypeId.TimberWoodLog;
        return material switch
        {
            MaterialId.RockGranite => SimItemArchetypeId.GraniteVoxelBlock,
            MaterialId.RockBasalt or MaterialId.RockObsidian => SimItemArchetypeId.BasaltVoxelBlock,
            MaterialId.RockLimestone or MaterialId.RockSandstone or MaterialId.RockDolomite or MaterialId.RockChalk => SimItemArchetypeId.LimestoneVoxelBlock,
            MaterialId.MetalAdamantine => SimItemArchetypeId.AdamantineWafer,
            MaterialId.ShatteredSpireStone => SimItemArchetypeId.ShatteredSpireShard,
            MaterialId.FloraPlumpHelmet => SimItemArchetypeId.PlumpHelmetMushroom,
            _ => SimItemArchetypeId.None
        };
    }

    private void TryDeliverHeroMiningStrike()
    {
        if (_cameraController == null || _cameraController.Camera == null || _voxelWorld == null) return;
        if (!HeroCanUseTools(ReadFateView())) { _isHeroMining = false; return; } // a held button: the body can stop acting (a host knocked out)

        var cam = _cameraController!.Camera;
        var camPos = cam.GlobalPosition;
        var camFwd = -cam.GlobalTransform.Basis.Z;

        SVector3 origin = new SVector3(camPos.X, camPos.Y, camPos.Z);
        SVector3 dir = new SVector3(camFwd.X, camFwd.Y, camFwd.Z);
        float maxDist = 6.5f;

        // Priority 0: Direct Melee Strike on live Forgotten Beasts & Titans in caverns
        for (int b = 0; b < _activeBeastCount; b++)
        {
            ref var beast = ref _forgottenBeasts[b];
            if (beast.IsAlive == 0) continue;
            SVector3 toBeast = beast.Position + new SVector3(0f, beast.BoundingRadiusMeters * 0.6f, 0f) - origin;
            float along = SVector3.Dot(toBeast, dir);
            if (along < 0f || along > maxDist + beast.BoundingRadiusMeters) continue;
            float perpSq = (toBeast - dir * along).LengthSquared();
            float hitR = beast.BoundingRadiusMeters + 0.45f;
            if (perpSq <= hitR * hitR)
            {
                _cameraController.TriggerHeroActionSwing();
                _heroArm?.TriggerSwing(0.18f);
                ControlledBodyHealthView().CalculateCapacities(out float hCons, out _, out float hManip, out _, out _, out _, out _, out _);
                float hWork = ContinuousCapacityCalculations.CalculateWorkSpeedMultiplier(hManip, hCons);
                var (_, bStriker, _, _, _, _) = GetActiveStriker(hWork);
                float bForce = MathF.Max(4200.0f, bStriker.MassKg * MathF.Max(12.0f, bStriker.VelocityMs) * 280.0f);
                if (DfBeastSimulationEngine.ApplyKineticStrike(ref beast, bForce, MathF.Max(12.0f, bStriker.ContactAreaM2 * 1e6f), bStriker.SharpnessRatio, out float shearKPa, out bool pierced))
                {
                    _placementAudioPlayer?.Play();
                    if (beast.IsAlive == 0) NotifyCompanions(Chimera.Core.Micro.Society.CompanionEvent.HeroDefended); // the Hero's strike killed it
                    string outcome = beast.IsAlive == 0
                        ? $"SLAIN! ({beast.Descriptor.Morphology} {beast.Descriptor.MaterialClass} shattered)"
                        : $"{(pierced ? "ARMOR PIERCED" : "GLANCED")} ({shearKPa:F0} kPa vs {beast.Descriptor.NaturalArmorShearFractureKPa:F0} kPa) | Integrity: {beast.StructuralIntegrity01:P0}";
                    _lastMiningFeedback = $"Beast Strike #{beast.EntityId}: {outcome}";
                    _heroStrikeCooldownTimer = 0.24f;
                    return;
                }
            }
        }

        // Priority 0b: Direct Melee Strike on active Necromantic Thralls
        for (int t = 0; t < _activeThrallCount; t++)
        {
            ref var thrall = ref _necromanticThralls[t];
            if (!thrall.IsActive || thrall.IsDestroyed) continue;
            SVector3 toThrall = thrall.Position + new SVector3(0f, 0.35f, 0f) - origin;
            float along = SVector3.Dot(toThrall, dir);
            if (along < 0f || along > maxDist + 0.6f) continue;
            float perpSq = (toThrall - dir * along).LengthSquared();
            if (perpSq <= 0.75f * 0.75f)
            {
                _cameraController.TriggerHeroActionSwing();
                _heroArm?.TriggerSwing(0.18f);
                var (_, tStriker, _, _, _, _) = GetActiveStriker(GetHeroWorkSpeedMultiplier());
                float tForce = MathF.Max(2200.0f, tStriker.MassKg * MathF.Max(10.0f, tStriker.VelocityMs) * 180.0f);
                if (DfNecromancyCoreEngine.ApplyKineticStrikeToThrall(ref thrall, tForce, MathF.Max(12.0f, tStriker.ContactAreaM2 * 1e6f), tStriker.SharpnessRatio, out float shearKPa))
                {
                    _placementAudioPlayer?.Play();
                    _lastMiningFeedback = thrall.IsDestroyed
                        ? $"PULVERIZED Thrall #{thrall.ThrallId} ({thrall.Kind}) at {shearKPa:F0} kPa!"
                        : $"Struck Thrall #{thrall.ThrallId} ({thrall.Kind}) | Integrity: {thrall.StructuralIntegrity:P0}";
                    _heroStrikeCooldownTimer = 0.20f;
                    return;
                }
            }
        }

        // Priority: Direct Pickaxe/Tool Strike on ANY Detonate/Teardown Structural Body (Big Rock/Gem Chunks, Planks on Deck, Bolted Boards, Barn Doors, or Fallen Debris!)
        bool hitTerrain = VoxelRaycast.Cast(_voxelWorld, origin, dir, maxDistance: maxDist, out var terrainProbe);
        float terrainLimitDist = hitTerrain ? terrainProbe.Distance : maxDist;
        if (_detonateEngine.RaycastStructuralBody(origin, dir, terrainLimitDist, out int struckBodyId, out var struckPos, out _, out _))
        {
            _cameraController.TriggerHeroActionSwing();
            _heroArm?.TriggerSwing(0.18f);

            if (_detonateEngine.TryGetActiveBigChunk(struckBodyId, out _, out var bigChunkMat, out _) &&
                _detonateEngine.TryStrikeBigChunkToShatter(struckBodyId, new SVector3(dir.X * 1.4f, 1.9f, dir.Z * 1.4f), out int smallChunks, 12))
            {
                _pendingDebrisWakes.Enqueue((struckPos, 2.5f));
                _detonatePresenter?.SyncFromEngine(_detonateEngine);
                _placementAudioPlayer?.Play();
                _lastMiningFeedback = $"Pickaxe Shattered big {bigChunkMat} chunk into {smallChunks} small Orb-collectible chunks!";
                _heroStrikeCooldownTimer = 0.22f;
                return;
            }

            HeroHealthView().CalculateCapacities(out float cons, out _, out float manip, out _, out _, out _, out _, out _);
            float workSpeed = GetHeroWorkSpeedMultiplier();
            var (_, toolStriker, _, _, _, _) = GetActiveStriker(workSpeed);
            float strikeForceN = MathF.Max(3400.0f, toolStriker.MassKg * MathF.Max(10.0f, toolStriker.VelocityMs) * 240.0f);
            if (_detonateEngine.ApplyPlayerToolStrike(struckBodyId, struckPos, dir, strikeForceN, out int carved, out bool split, out bool shattered))
            {
                _pendingDebrisWakes.Enqueue((struckPos, 3.0f));
                _detonatePresenter?.SyncFromEngine(_detonateEngine);
                _placementAudioPlayer?.Play();
                string outcome = shattered ? "SHATTERED into 12.5cm splinters!"
                               : (split ? "SPLIT cleanly into 2 cohesive halves!" : $"Chipped {carved} 12.5cm micro-voxels!");
                _lastMiningFeedback = $"Structural Strike: {outcome}";
                _heroStrikeCooldownTimer = 0.22f;
                return;
            }
        }
        SVector3 strikeProbe = hitTerrain
            ? new SVector3(terrainProbe.VoxelX + 0.5f, terrainProbe.VoxelY + 0.5f, terrainProbe.VoxelZ + 0.5f)
            : origin + dir * 2.5f;
        if ((!hitTerrain || terrainLimitDist <= 4.5f) &&
            _detonateEngine.TryStrikeNearestBigChunkToShatter(strikeProbe, 1.25f, new SVector3(dir.X * 1.3f, 1.9f, dir.Z * 1.3f), out int nearChunkId, out int nearSmallChunks, 12))
        {
            _cameraController.TriggerHeroActionSwing();
            _heroArm?.TriggerSwing(0.18f);
            _pendingDebrisWakes.Enqueue((strikeProbe, 2.5f));
            _detonatePresenter?.SyncFromEngine(_detonateEngine);
            _placementAudioPlayer?.Play();
            _lastMiningFeedback = $"Pickaxe Shattered big chunk #{nearChunkId} into {nearSmallChunks} small Orb-collectible chunks!";
            _heroStrikeCooldownTimer = 0.22f;
            return;
        }

        // Priority 1b: Physical [LMB] Axe Strike on Nature Foundry & Micro-Voxel Genome Forest Trees
        {
            float workSpeed = GetHeroWorkSpeedMultiplier();
            if (TryApplyProjectGodAxeSwing(camPos, camFwd, workSpeed, out float pgCooldown))
            {
                _heroStrikeCooldownTimer = pgCooldown;
                return;
            }
        }
        if (_microVoxelForestPresenter != null)
        {
            float workSpeed = GetHeroWorkSpeedMultiplier();
            var (_, toolStriker, _, _, _, _) = GetActiveStriker(workSpeed);
            float tipVel = MathF.Max(toolStriker.VelocityMs, _heroArm?.LatestRagdollSnapshot.LiveTipVelocityMs ?? toolStriker.VelocityMs);
            float qualityFactor = _heroArm?.HeldProfile.QualityFactor ?? 1.0f;
            int felledBefore = _microVoxelForestPresenter.TreesFelledCount;
            if (_microVoxelForestPresenter.TryApplyPhysicalAxeSwing(
                camPos,
                camFwd,
                terrainLimitDist,
                tipVel,
                qualityFactor,
                out string forestFeedback,
                out float struckHardness01))
            {
                int felledDelta = _microVoxelForestPresenter.TreesFelledCount - felledBefore;
                if (felledDelta > 0)
                {
                    System.Threading.Interlocked.Add(ref _treesFelledCount, felledDelta);
                    _commandChat?.AddLogMessage($"[color=#a5d6a7]🌲 TIMBER! {forestFeedback}[/color]");
                }
                _cameraController.TriggerHeroActionSwing();
                _heroArm?.TriggerSwing(0.18f);
                _heroArm?.ApplyPhysicalImpactRecoil(struckHardness01, tipVel);
                _placementAudioPlayer?.Play();
                _lastMiningFeedback = forestFeedback;
                _heroStrikeCooldownTimer = Math.Max(0.10f, 0.22f / Math.Max(0.5f, workSpeed));
                return;
            }
        }

        if (hitTerrain)
        {
            var hit = terrainProbe;
            var targetVoxel = _voxelWorld.GetVoxel(hit.VoxelX, hit.VoxelY, hit.VoxelZ);
            if (targetVoxel.IsAir)
            {
                _heroStrikeCooldownTimer = 0.15f;
                return;
            }

            var hitCoord = (hit.VoxelX, hit.VoxelY, hit.VoxelZ);
            if (hitCoord != _currentHeroTargetVoxel)
            {
                _currentHeroTargetVoxel = hitCoord;
            }

            var hitNormal = new Vector3(hit.Normal.X, hit.Normal.Y, hit.Normal.Z);
            int exposedMask = CalculateExposedFacesMask(hit.VoxelX, hit.VoxelY, hit.VoxelZ);

            if (_forgeStation.IsTargetingAnvil(hit.VoxelX, hit.VoxelY, hit.VoxelZ))
            {
                TriggerForgeAnvilStrike(in hit);
                return;
            }

            // In-World Subterranean Cavern Flora Harvesting with tools or bare hands (Law IV, VIII, IX & X)
            if (targetVoxel.Material == MaterialId.FloraPlumpHelmet)
            {
                _cameraController.TriggerHeroActionSwing();
                _heroArm?.TriggerSwing(0.18f);
                // The worker owns the flora engine: it harvests, then ApplyHeroFloraResults gives the item (MainWorld.HeroFlora.cs).
                // The worker checks the backpack room before it removes the crop (it also writes the backpack for mined drops).
                _pendingHeroFloraRequests.Enqueue(new HeroFloraRequest(IsHarvest: true, hit.VoxelX, hit.VoxelY, hit.VoxelZ));
                _heroStrikeCooldownTimer = 0.25f;
                return;
            }
            if (targetVoxel.Material == MaterialId.FloraCaveWheat)
            {
                _cameraController.TriggerHeroActionSwing();
                _heroArm?.TriggerSwing(0.18f);
                const float CaveWheatSheafMassKg = 0.35f; // mass of one harvested Cave Wheat sheaf
                if (!HeroBackpackViewHasRoomFor(CaveWheatSheafMassKg))
                {
                    _lastMiningFeedback = "[HARVEST] Backpack full: the Cave Wheat stays. Make room first.";
                    _heroStrikeCooldownTimer = 0.25f;
                    return;
                }
                if (!_heroInventoryCommands.HasRoomFor(1))
                {
                    ShowHeroInventoryBusy();
                    _heroStrikeCooldownTimer = 0.25f;
                    return;
                }
                EnqueueExactVoxelWrite(hit.VoxelX, hit.VoxelY, hit.VoxelZ, targetVoxel, Chimera.Core.Voxels.Voxel.Air); // the worker writes it
                _overworldGrassDirty = true;
                var cropItem = SimItemOwnershipEngine.CreateInstance(SimItemArchetypeId.CaveWheatSheaf, quality: SimItemQuality.Standard);
                cropItem.Location = ItemSpatialLocationKind.InWorldVoxelGround;
                cropItem.WorldPosition = new System.Numerics.Vector3(hit.VoxelX + 0.5f, hit.VoxelY + 0.1f, hit.VoxelZ + 0.5f);
                cropItem.MassKg = CaveWheatSheafMassKg;
                // The worker owns the backpack: it inserts the sheaf; ApplyHeroInventoryResults shows the feedback.
                _heroInventoryCommands.EnqueueInsert(InventoryTagCaveWheat, in cropItem);
                _commandChat?.AddLogMessage("[color=#ffd54f]🌾 Cave Wheat Harvested![/color] Gathered golden subterranean wheat & viable seeds (0.35kg).");
                _placementAudioPlayer?.Play();
                _heroStrikeCooldownTimer = 0.25f;
                return;
            }

            // Kinematic Tool Swing Animation (Law IX Embodied Agency)
            _cameraController.TriggerHeroActionSwing();
            _heroArm?.TriggerSwing(0.18f);

            if (GameManager.IsCreativeMode)
            {
                _pendingEdits.Enqueue(new VoxelEditAction(hit.VoxelX, hit.VoxelY, hit.VoxelZ, MaterialId.None, IsMine: true, default, 0, IsInstant: true));
                _overworldGrassDirty = true;
                _pendingDebrisWakes.Enqueue((new SVector3(hit.VoxelX + 0.5f, hit.VoxelY + 0.5f, hit.VoxelZ + 0.5f), 2.5f));
                _lastMiningFeedback = $"Instant Mined ({hit.VoxelX}, {hit.VoxelY}, {hit.VoxelZ}) [Creative Mode]";
                _miningOverlay?.TriggerStrike(hit.VoxelX, hit.VoxelY, hit.VoxelZ, hitNormal, targetVoxel.Material, 1.0f, exposedMask, DfStrikeResultType.Shattered);
                _heroStrikeCooldownTimer = 0.15f;
            }
            else
            {
                HeroHealthView().CalculateCapacities(out float cons, out _, out float manip, out _, out _, out _, out _, out _);
        float workSpeed = GetHeroWorkSpeedMultiplier();
                var (_, toolStriker, _, _, _, _) = GetActiveStriker(workSpeed);
                int slotIdx = Math.Clamp(_activeHotbarSlot - 1, 0, 3);

                SVector3 localHit = TreeChopEngine.LocalHitPoint(origin, dir, hit.Distance, hit.VoxelX, hit.VoxelY, hit.VoxelZ);
                if (TreeChopEngine.IsNaturalWood(in targetVoxel))
                {
                    // A living tree: the worker carves a notch where the blade lands (MainWorld.TreeFelling.cs).
                    _pendingTreeChops.Enqueue(new TreeChopRequest(hit.VoxelX, hit.VoxelY, hit.VoxelZ, localHit, hit.Normal, toolStriker));
                    _heroStrikeCooldownTimer = Math.Max(0.10f, 0.22f / Math.Max(0.5f, workSpeed));
                    return;
                }

                _pendingEdits.Enqueue(new VoxelEditAction(hit.VoxelX, hit.VoxelY, hit.VoxelZ, MaterialId.None, IsMine: true, Striker: toolStriker, SlotIndex: slotIdx, IsInstant: false, LocalHit: localHit, StrikeDir: dir));
                _overworldGrassDirty = true;
                _pendingDebrisWakes.Enqueue((new SVector3(hit.VoxelX + 0.5f, hit.VoxelY + 0.5f, hit.VoxelZ + 0.5f), 2.5f));

                float priorProgress = PredictMiningProgress(hitCoord, targetVoxel.Material, in toolStriker, includeNextStrike: false);
                _lastVoxelFractureOverlay = VoxelFractureContracts.EvaluateStrikeOverlay(
                    hit.VoxelX,
                    hit.VoxelY,
                    hit.VoxelZ,
                    in toolStriker,
                    targetVoxel.Material,
                    priorProgress,
                    new SVector3(hit.Normal.X, hit.Normal.Y, hit.Normal.Z),
                    _currentSimMicroTick,
                    out float fractureDelta01);

                float predictedProgress = PredictMiningProgress(hitCoord, targetVoxel.Material, in toolStriker, includeNextStrike: true);
                float currentProgress = Math.Clamp(MathF.Max(predictedProgress, _lastVoxelFractureOverlay.ExcavationProgress), 0.0f, 1.0f);

                var targetProps = MaterialRegistry.GetProperties(targetVoxel.Material);
                float dt = UniversalKineticStrikerEngine.CalculateContactDurationSeconds(in toolStriker, in targetProps);
                float appliedShear = UniversalKineticStrikerEngine.CalculateShearStressKpa(in toolStriker, dt);

                // ContinuousMaterialBlendEngine: evaluate composite interface transition
                var blendRatio = ContinuousMaterialBlendEngine.CreateBlendedMaterial(targetVoxel.Material, MaterialId.RockGranite, 0.15f);

                // Granular Mechanics & Avalanche Evaluation: Mohr-Coulomb shear yield and kinetic particle sieving
                bool shearFailure = MohrCoulombSolver.EvaluatesShearFailure(
                    appliedShearKPa: appliedShear,
                    cohesionKPa: targetProps.ShearYield * 0.1f,
                    normalStressKPa: 120.0f,
                    poreWaterPressureKPa: 15.0f,
                    frictionAngleDeg: 35,
                    out _);

                float sieveSegregation = KineticSievingKernel.ComputeVerticalSegregationVelocity(
                    particleDiameterMm: 80.0f,
                    meanBedDiameterMm: 12.0f,
                    vibrationalAccelerationMs2: appliedShear * 0.05f,
                    bedPackingFraction01: 0.60f);

                float critReposeDelta = GranularAvalanchePhysicsEngine.CalculateCriticalReposeElevationDelta(35.0f);

                DfStrikeResultType strikeResult = appliedShear < targetProps.ShearYield && _lastVoxelFractureOverlay.StrikeResult == DfStrikeResultType.Deflected
                    ? DfStrikeResultType.Deflected
                    : (currentProgress >= 1.0f ? DfStrikeResultType.Shattered : DfStrikeResultType.PlasticDeformation);

                _miningOverlay?.TriggerStrike(hit.VoxelX, hit.VoxelY, hit.VoxelZ, hitNormal, targetVoxel.Material, currentProgress, exposedMask, strikeResult);
                _lastMiningFeedback = strikeResult == DfStrikeResultType.Deflected
                    ? $"Deflected off {targetVoxel.Material} (Shear: {_lastVoxelFractureOverlay.AppliedShearStressKpa:N0} kPa < Yield)"
                    : $"Fracture {targetVoxel.Material}: Stage {Math.Max(0, _lastVoxelFractureOverlay.DamageStage) + 1}/10 | Strain {_lastVoxelFractureOverlay.ResidualStrain6Bit}/63 (+{fractureDelta01 * 100f:F1}% Δ, Chips: {_lastVoxelFractureOverlay.ParticleChipCount})";

                float cadence = Math.Max(0.10f, 0.22f / Math.Max(0.5f, workSpeed));
                _heroStrikeCooldownTimer = cadence;
            }
        }
        else
        {
            _heroStrikeCooldownTimer = 0.15f;
        }
    }

    private void SyncHeroArmEquippedTool()
    {
        if (_heroArm == null) return;

        if (_tactileHotbarHud != null)
        {
            var item = _tactileHotbarHud.ActiveItem;
            _heroArm.EquipCatalogItem(item.Key);
            return;
        }

        if (_activeHotbarSlot >= 1 && _activeHotbarSlot <= 4)
        {
            int idx = _activeHotbarSlot - 1;
            var slot = _hotbarSlots[idx];
            _heroArm.SetEquippedTool(slot.Name, slot.CurrentGeometry, new Color(0.85f, 0.85f, 0.90f));
        }
        else
        {
            string name = _activeHotbarSlot switch
            {
                5 => "Granite Fortification Block",
                6 => "Oak Timber Block",
                7 => "Plump Helmet Spores",
                8 => "Loam Soil Block",
                _ => "Bare Knuckles"
            };
            _heroArm.SetEquippedTool(name, StrikerGeometry.CreateBareFists(), new Color(0.7f, 0.6f, 0.5f));
        }
    }
}
