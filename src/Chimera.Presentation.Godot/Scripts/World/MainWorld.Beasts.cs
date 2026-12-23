using Godot;
using Chimera.Core.Macro.Anatomy;
using Chimera.Core.Macro.Beasts;
using Chimera.Core.Macro.Brewing;
using Chimera.Core.Macro.History;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Macro.Syndromes;
using Chimera.Core.Micro.Anatomy;
using Chimera.Core.Micro.Combat;
using Chimera.Core.Micro.Fantasy;
using Chimera.Core.Voxels;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Forgotten Beasts, Hero syndromes, necromantic thralls and the grimoire.
/// </summary>
public partial class MainWorld
{
    private readonly EnemyDetectionRecord[] _beastDetectionRecords = new EnemyDetectionRecord[4];

    private void InitializeCavernForgottenBeasts()
    {
        uint baseSeed = (uint)(_config.Seed ^ (_config.Seed >> 32));
        var c2Pos = new SVector3(_shelterCenterPos.X + 24.0f, -26.0f, _shelterCenterPos.Z + 18.0f);
        var c3Pos = new SVector3(_shelterCenterPos.X - 24.0f, -56.0f, _shelterCenterPos.Z - 22.0f);

        _forgottenBeasts[0] = DfBeastSimulationEngine.SpawnBeast(901, baseSeed ^ 0xB3A57001u, c2Pos, cavernLayer: 2, threatMultiplier: 1.1f);
        _forgottenBeasts[1] = DfBeastSimulationEngine.SpawnBeast(902, baseSeed ^ 0xB3A57002u, c3Pos, cavernLayer: 3, threatMultiplier: 1.35f);
        _activeBeastCount = 2;

        if (_voxelWorld != null)
        {
            EnsureColossalBeastPocket(_voxelWorld, c2Pos);
            EnsureColossalBeastPocket(_voxelWorld, c3Pos);
        }
    }

    private static void EnsureColossalBeastPocket(VoxelWorld world, SVector3 center)
    {
        int cx = (int)MathF.Floor(center.X);
        int cy = (int)MathF.Floor(center.Y);
        int cz = (int)MathF.Floor(center.Z);
        for (int dy = 0; dy <= 5; dy++)
        {
            for (int dz = -4; dz <= 4; dz++)
            {
                for (int dx = -4; dx <= 4; dx++)
                {
                    if (dx * dx + dz * dz > 18) continue;
                    if (dy == 0)
                    {
                        if (!world.GetVoxel(cx + dx, cy - 1, cz + dz).IsSolid)
                            world.SetVoxel(cx + dx, cy - 1, cz + dz, Chimera.Core.Voxels.Voxel.CreateSolid(MaterialId.RockBasalt));
                    }
                    world.SetVoxel(cx + dx, cy + dy, cz + dz, Chimera.Core.Voxels.Voxel.Air);
                }
            }
        }
    }

    private void StepForgottenBeastsAndHeroSyndromes(ulong microTick, SVector3 heroPos)
    {
        if (_activeHeroSyndromeCount > 0)
        {
            DfSyndromeEngine.Step(_heroSyndromes.AsSpan(0, _activeHeroSyndromeCount), microTick);
            for (int s = 0; s < _activeHeroSyndromeCount; s++)
            {
                ref readonly var syn = ref _heroSyndromes[s];
                if (!syn.IsActive || syn.IsResolved || syn.CurrentSeverity <= 0.05f) continue;
                if (microTick % 60UL == 0UL)
                {
                    NoteHeroStriker($"syndrome #{syn.Definition.SyndromeId}", 0);
                    _heroHealth.InflictDamage(PawnBodyPartIndex.Torso, syn.CurrentSeverity * 1.5f);
                }
            }
        }

        StepHeroBleeding();
        StepHeroFate(microTick);
        StepTrappedProbe(microTick);
        StepHeroRespawn();

        Span<SVector3> partyEye = stackalloc SVector3[1];
        partyEye[0] = heroPos + new SVector3(0f, 1.4f, 0f);
        for (int i = 0; i < _activeBeastCount; i++)
        {
            ref var beast = ref _forgottenBeasts[i];
            DfBeastSimulationEngine.StepMicroTick(ref beast, _voxelWorld, in heroPos, 1.0f / 60.0f, microTick, out var atk);

            if (i < _beastDetectionRecords.Length && _voxelWorld != null && beast.IsAlive == 1)
            {
                SVector3 beastEye = beast.Position + new SVector3(0f, 1.2f, 0f);
                SVector3 toBeast = beastEye - partyEye[0];
                float dist = toBeast.Length();
                bool hasLoS = dist < 48.0f && (dist < 0.5f || !VoxelRaycast.Cast(_voxelWorld, partyEye[0], toBeast / dist, dist - 0.5f, out _));
                float noiseRadiusM = atk.Triggered == 1 ? 22.0f : 12.0f;
                ref var det = ref _beastDetectionRecords[i];
                det.EnemyEntityId = beast.EntityId;
                TacticalStealthDetectionEngine.EvaluatePartyEnemyDetection(
                    partyEye,
                    partyHearingRadiusM: 10.0f,
                    beast.Position,
                    enemyStealthedOrInvisible: false,
                    hasLineOfSightToAnyPartyMember: hasLoS,
                    enemyNoiseRadiusM: noiseRadiusM,
                    ref det);
            }
            if (i == 0) ServiceCommandedBeastStrikes(in beast, in heroPos, microTick);
            if (atk.Triggered == 1)
            {
                // A contact attack is an anatomical strike on one body part. A breath attack keeps the area damage.
                bool struck = TryResolveBeastStrikeOnHero(in beast, in atk, in heroPos, BeastStrikeSeed(in beast, microTick));
                if (!struck)
                {
                    PlayerBodyKind body = PlayerBodyOnWorker(); // the breath reaches the Hero, the host, or nobody (a free spirit)
                    if (body != PlayerBodyKind.None) PlayerBodyHealthOnWorker(body).InflictDamage(PawnBodyPartIndex.Torso, atk.RawImpactDamage01 * 18.0f);
                }
                if (atk.SyndromeId != 0 && DfSyndromeDefinition.TryGetById(atk.SyndromeId, out var synDef))
                {
                    InoculateHeroSyndrome(in synDef, microTick);
                }
                if (!struck && microTick - _lastBeastFeedbackTick > 120UL)
                {
                    _lastBeastFeedbackTick = microTick;
                    _lastMiningFeedback = $"FORGOTTEN BEAST #{beast.EntityId}: {atk.AttackVector} (Syndrome #{atk.SyndromeId}) | Hero Health: {_heroHealth.GetOverallHealthFraction():P0}";
                }
            }
        }
    }

    private void InoculateHeroSyndrome(in DfSyndromeDefinition def, ulong microTick)
    {
        for (int i = 0; i < _activeHeroSyndromeCount; i++)
        {
            if (_heroSyndromes[i].Definition.SyndromeId == def.SyndromeId && _heroSyndromes[i].IsActive)
                return;
        }
        int slot = _activeHeroSyndromeCount < _heroSyndromes.Length ? _activeHeroSyndromeCount++ : 0;
        _heroSyndromes[slot] = new DfActiveSyndrome
        {
            Definition = def,
            InoculationMicroTick = microTick,
            CurrentSeverity = 0f,
            ActiveSymptoms = DfSymptomFlags.None,
            IsActive = true,
            IsResolved = false
        };
    }

    private int CountAliveBeasts()
    {
        int alive = 0;
        for (int i = 0; i < _activeBeastCount; i++)
            if (_forgottenBeasts[i].IsAlive == 1) alive++;
        return alive;
    }

    private void HandleBeastCommand(string[] parts)
    {
        if (parts.Length >= 2 && parts[1].Equals("strike", StringComparison.OrdinalIgnoreCase))
        {
            HandleBeastStrikeCommand(parts);
            return;
        }
        if (parts.Length >= 3 && parts[1].Equals("tp", StringComparison.OrdinalIgnoreCase))
        {
            if (int.TryParse(parts[2], out int idx) && idx >= 0 && idx < _activeBeastCount)
            {
                ref readonly var b = ref _forgottenBeasts[idx];
                if (_voxelWorld != null) EnsureColossalBeastPocket(_voxelWorld, b.Position);
                TeleportHero(new Vector3(b.Position.X + 4.5f, b.Position.Y + 0.5f, b.Position.Z + 4.5f));
                _commandChat?.AddLogMessage($"[color=#ff8a65]👹 /beast tp {idx}:[/color] Teleported to Forgotten Beast #{b.EntityId} (Cavern {b.CavernLayer}, {b.Descriptor.Morphology} of {b.Descriptor.MaterialClass}, Integrity {b.StructuralIntegrity01:P0}).");
                return;
            }
        }
        else if (parts.Length >= 3 && parts[1].Equals("spawn", StringComparison.OrdinalIgnoreCase))
        {
            if (uint.TryParse(parts[2], out uint seed))
            {
                var pos = _heroKinematicBody.Position + new SVector3(5.0f, 0.5f, 5.0f);
                int slot = _activeBeastCount < _forgottenBeasts.Length ? _activeBeastCount++ : _forgottenBeasts.Length - 1;
                _forgottenBeasts[slot] = DfBeastSimulationEngine.SpawnBeast((uint)(901 + slot), seed, pos, cavernLayer: 2, threatMultiplier: 1.0f);
                if (_voxelWorld != null) EnsureColossalBeastPocket(_voxelWorld, pos);
                _commandChat?.AddLogMessage($"[color=#ff8a65]👹 /beast spawn {seed}:[/color] Spawned {_forgottenBeasts[slot].Descriptor.Morphology} ({_forgottenBeasts[slot].Descriptor.MaterialClass}, Attack: {_forgottenBeasts[slot].Descriptor.AttackVector}).");
                return;
            }
        }

        for (int i = 0; i < _activeBeastCount; i++)
        {
            ref readonly var b = ref _forgottenBeasts[i];
            _commandChat?.AddLogMessage($"[color=#ff8a65]Beast [{i}] #{b.EntityId}:[/color] Cavern {b.CavernLayer} | {b.Descriptor.Morphology} ({b.Descriptor.MaterialClass}) | Mass: {b.Descriptor.MassKg:F0}kg | Armor: {b.Descriptor.NaturalArmorShearFractureKPa:F0}kPa | Atk: {b.Descriptor.AttackVector} | Integrity: {b.StructuralIntegrity01:P0}");
        }
        _commandChat?.AddLogMessage("[color=#b0bec5]Usage: /beast tp <0|1> | /beast spawn <seed>[/color]");
    }

    private float GetHeroWorkSpeedMultiplier()
    {
        ControlledBodyHealthView().CalculateCapacities(out float cons, out _, out float manip, out _, out _, out _, out _, out _); // the host's own hands in a host
        float capMult = ContinuousCapacityCalculations.CalculateWorkSpeedMultiplier(manip, cons);
        float brewMult = DfBrewingEngine.CalculateDwarvenWorkModifier(_heroPharmacokinetics.BloodAlcoholConcentration, _heroSecondsSinceLastDrink);
        return Math.Clamp(capMult * brewMult, 0.25f, 2.5f);
    }

    private void StepNecromanticThralls(ulong microTick, SVector3 heroPos)
    {
        for (int i = 0; i < _activeThrallCount; i++)
        {
            ref var thrall = ref _necromanticThralls[i];
            DfNecromancyCoreEngine.StepThrallMicroTick(ref thrall, _voxelWorld, in heroPos, microTick, out bool strike);
            if (strike)
            {
                ResolveThrallStrikeOnHero(in thrall, ((ulong)thrall.ThrallId << 32) ^ microTick);
            }
        }
    }

    private void ReanimateNecromanticThrallNearHero()
    {
        var part = (_activeThrallCount % 2 == 0)
            ? DfBodyPartAnatomy.CreateStandardHumanoidLimb(partId: 4, parentPartId: 2)
            : DfBodyPartAnatomy.CreateStandardHumanoidLimb(partId: 1, parentPartId: 0);
        if (!DfNecromancyCoreEngine.CanReanimateLimb(in part, 0.0025f)) return;

        int slot = _activeThrallCount < _necromanticThralls.Length ? _activeThrallCount++ : 0;
        var spawnPos = _heroKinematicBody.Position + new SVector3(4.0f + slot * 0.8f, 0.5f, 3.0f);
        _necromanticThralls[slot] = DfNecromancyCoreEngine.ReanimateLimb((uint)(800 + slot), 666u, in part, spawnPos);
    }

    private void HandleGrimoireCommand(string[] parts)
    {
        string sub = parts.Length >= 2 ? parts[1].ToLowerInvariant() : "read";
        if (sub == "raise")
        {
            ReanimateNecromanticThrallNearHero();
            _commandChat?.AddLogMessage($"[color=#e040fb]💀 /grimoire raise:[/color] Recited '{_activeGrimoireSlab.Title}' — reanimated Thrall #{800 + _activeThrallCount - 1}!");
            return;
        }
        if (sub == "tp")
        {
            var spires = _chronicleGenerator.Spires;
            if (spires.Length > 0)
            {
                TeleportHero(new Vector3(spires[0].LocationX + 4.0f, spires[0].LocationY + 2.0f, spires[0].LocationZ + 4.0f));
                _commandChat?.AddLogMessage($"[color=#e040fb]📖 /grimoire tp:[/color] Teleported to {spires[0].TowerName}.");
            }
            return;
        }

        var activeSpires = _chronicleGenerator.Spires;
        if (activeSpires.Length > 0)
        {
            ref readonly var s = ref activeSpires[0];
            _commandChat?.AddLogMessage($"[color=#e040fb]📖 Grimoire Slab: '{_activeGrimoireSlab.Title}' (Mastery {_activeGrimoireSlab.MasteryLevel})[/color]");
            _commandChat?.AddLogMessage($"[color=#ea80fc]Tower: {s.TowerName} at ({s.LocationX}, {s.LocationY}, {s.LocationZ}) | Usage: /grimoire <read|raise|tp>[/color]");
        }
    }
}
