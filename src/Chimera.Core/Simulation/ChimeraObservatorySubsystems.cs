using System;
using System.Globalization;
using System.Numerics;
using System.Text;
using System.Text.Json;
using Chimera.Core.Ecology;
using Chimera.Core.Ecology.Behavior;
using Chimera.Core.Ecology.FoodWeb;
using Chimera.Core.Ecology.Neuro;
using Chimera.Core.Ecology.Shelter;
using Chimera.Core.Logistics;
using Chimera.Core.Macro.Anatomy;
using Chimera.Core.Macro.Items;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Macro.Thermodynamics;
using Chimera.Core.Micro.Anatomy;
using Chimera.Core.Micro.Perception;
using Chimera.Core.Micro.Psychology;
using Chimera.Core.Psychology;

namespace Chimera.Core.Simulation;

/// <summary>
/// Per-concept live perception &amp; refiner lock status exposed zero-alloc for Observatory UI.
/// </summary>
public readonly struct ConceptLiveStatus
{
    public ConceptKind Kind { get; init; }
    public float Confidence01 { get; init; }
    public int LockedDataPoints { get; init; }
    public int TotalDataPoints { get; init; }
    public bool IsLocked { get; init; }
    public bool IsInferred { get; init; }
}

/// <summary>
/// Precomputed zero-allocation registry of per-concept data point ceilings and hostile survival trial cases
/// used by <see cref="ChimeraObservatoryEngine"/> to step <see cref="ConceptScriptRefiner"/> at 60Hz with 0B GC.
/// </summary>
internal static class ObservatoryConceptRegistry
{
    public const int ActiveConceptCount = 16; // ConceptKind.Sky (1) .. ConceptKind.WaterBody (16)

    private static readonly int[] s_maxDataPointsByConcept = new int[ActiveConceptCount + 1];
    private static readonly HostileTrialCase[][] s_trialsByConcept = new HostileTrialCase[ActiveConceptCount + 1][];

    static ObservatoryConceptRegistry()
    {
        var scripts = ConceptRecognizerEngine.RegisteredScripts;
        for (int i = 0; i < scripts.Length; i++)
        {
            int idx = (int)scripts[i].Concept;
            if ((uint)idx <= ActiveConceptCount && scripts[i].DataPointsRequired > s_maxDataPointsByConcept[idx])
            {
                s_maxDataPointsByConcept[idx] = scripts[i].DataPointsRequired;
            }
        }
        for (int c = 1; c <= ActiveConceptCount; c++)
        {
            if (s_maxDataPointsByConcept[c] <= 0) s_maxDataPointsByConcept[c] = 8;
        }

        // Build deterministic per-concept survival trials (allocated once at type init; 0B steady-state GC)
        s_trialsByConcept[(int)ConceptKind.Sky] = new[]
        {
            new HostileTrialCase(new ConceptObservationInput { DistanceMeters = 24f, Verticality01 = 0.10f }, ConceptKind.Sky, 0.0f)
        };
        s_trialsByConcept[(int)ConceptKind.Street] = new[]
        {
            new HostileTrialCase(new ConceptObservationInput { DistanceMeters = 8f, Verticality01 = 0.15f }, ConceptKind.Street, 0.0f)
        };
        s_trialsByConcept[(int)ConceptKind.Tree] = new[]
        {
            new HostileTrialCase(new ConceptObservationInput { LeafGreenRatio = 0.70f, Verticality01 = 0.60f, DistanceMeters = 10f }, ConceptKind.Tree, 0.0f)
        };
        s_trialsByConcept[(int)ConceptKind.House] = new[]
        {
            new HostileTrialCase(new ConceptObservationInput { WindowRect01 = 0.75f, Verticality01 = 0.80f, DistanceMeters = 10f }, ConceptKind.House, 0.04f)
        };
        s_trialsByConcept[(int)ConceptKind.Window] = new[]
        {
            new HostileTrialCase(new ConceptObservationInput { WindowRect01 = 0.75f, Verticality01 = 0.80f, DistanceMeters = 8f }, ConceptKind.Window, 0.05f)
        };
        s_trialsByConcept[(int)ConceptKind.Door] = new[]
        {
            new HostileTrialCase(new ConceptObservationInput { WindowRect01 = 0.25f, Verticality01 = 0.80f, DistanceMeters = 6f }, ConceptKind.Door, 0.04f)
        };
        s_trialsByConcept[(int)ConceptKind.GroupOfPeople] = new[]
        {
            new HostileTrialCase(new ConceptObservationInput { CrowdDensity01 = 0.70f, Motion01 = 0.45f, DistanceMeters = 8f }, ConceptKind.GroupOfPeople, 0.10f, expectsInferredBodyModel: true)
        };
        s_trialsByConcept[(int)ConceptKind.Creature] = new[]
        {
            new HostileTrialCase(new ConceptObservationInput { FaceVisible01 = 0.75f, SkinToneRatio = 0.40f, Motion01 = 0.50f, DistanceMeters = 6f }, ConceptKind.Creature, 0.10f, expectsInferredBodyModel: true)
        };
        s_trialsByConcept[(int)ConceptKind.Face] = new[]
        {
            new HostileTrialCase(new ConceptObservationInput { FaceVisible01 = 0.80f, SkinToneRatio = 0.35f, Motion01 = 0.30f, DistanceMeters = 5f }, ConceptKind.Face, 0.15f, expectsInferredBodyModel: true)
        };
        s_trialsByConcept[(int)ConceptKind.Eyes] = new[]
        {
            new HostileTrialCase(new ConceptObservationInput { FaceVisible01 = 0.85f, SkinToneRatio = 0.35f, BlinkRateHz = 0.30f, DistanceMeters = 4f }, ConceptKind.Eyes, 0.10f, expectsInferredBodyModel: true)
        };
        s_trialsByConcept[(int)ConceptKind.Mouth] = new[]
        {
            new HostileTrialCase(new ConceptObservationInput { FaceVisible01 = 0.80f, SkinToneRatio = 0.45f, DistanceMeters = 4f }, ConceptKind.Mouth, 0.08f, expectsInferredBodyModel: true)
        };
        s_trialsByConcept[(int)ConceptKind.WavingInWindow] = new[]
        {
            new HostileTrialCase(new ConceptObservationInput { WindowRect01 = 0.75f, Motion01 = 0.65f, Verticality01 = 0.75f, DistanceMeters = 9f }, ConceptKind.WavingInWindow, 0.20f, expectsInferredBodyModel: true)
        };
        s_trialsByConcept[(int)ConceptKind.HeldWeapon] = new[]
        {
            new HostileTrialCase(new ConceptObservationInput { WindowRect01 = 0.75f, Motion01 = 0.65f, HandObjectGlint01 = 0.85f, Verticality01 = 0.75f, DistanceMeters = 8f }, ConceptKind.HeldWeapon, 0.80f, expectsInferredBodyModel: true),
            new HostileTrialCase(new ConceptObservationInput { FaceVisible01 = 0.75f, SkinToneRatio = 0.35f, HandObjectGlint01 = 0.85f, Motion01 = 0.45f, DistanceMeters = 6f }, ConceptKind.HeldWeapon, 0.75f, expectsInferredBodyModel: true)
        };
        s_trialsByConcept[(int)ConceptKind.DeadBody] = new[]
        {
            new HostileTrialCase(new ConceptObservationInput { BlinkRateHz = 0.0f, Motion01 = 0.0f, SecondsUnmoving = 8.0f, SkinToneRatio = 0.35f, DistanceMeters = 5f }, ConceptKind.DeadBody, 0.20f, expectsInferredBodyModel: true, expectsAssumedDead: true)
        };
        s_trialsByConcept[(int)ConceptKind.FireHazard] = new[]
        {
            new HostileTrialCase(new ConceptObservationInput { FlameFlicker01 = 0.85f, DistanceMeters = 5f }, ConceptKind.FireHazard, 0.55f)
        };
        s_trialsByConcept[(int)ConceptKind.WaterBody] = new[]
        {
            new HostileTrialCase(new ConceptObservationInput { WaterSpecular01 = 0.85f, DistanceMeters = 5f }, ConceptKind.WaterBody, 0.08f)
        };
    }

    public static int GetMaxDataPoints(ConceptKind kind)
    {
        int idx = (int)kind;
        return (uint)idx <= ActiveConceptCount ? s_maxDataPointsByConcept[idx] : 8;
    }

    public static ReadOnlySpan<HostileTrialCase> GetTrials(ConceptKind kind)
    {
        int idx = (int)kind;
        if ((uint)idx > ActiveConceptCount || s_trialsByConcept[idx] == null)
        {
            return ReadOnlySpan<HostileTrialCase>.Empty;
        }
        return s_trialsByConcept[idx];
    }
}

/// <summary>
/// Cold-path deterministic JSON codec for Observatory bot persistence:
/// retains <see cref="ThoughtMemoryPool"/> records, <see cref="DistilledPolicyWeights"/>,
/// and <see cref="ConceptScriptRefiner"/> locked script masks &amp; data-point locks across sessions.
/// </summary>
internal static class ObservatoryPersistentStateCodec
{
    public static string ExportJson(
        ulong seed,
        ulong currentTick,
        int botCount,
        int[] botArchetypes,
        float[] botHealth,
        bool[] botAlive,
        DistilledPolicyWeights[] botPolicies,
        uint[] botLockedConceptMasks,
        ConceptScriptRefiner[] botConceptRefiners,
        float[] botConceptConfidence,
        byte[] botConceptInferred,
        ThoughtMemoryRecord[] botMemoryMirror)
    {
        var sb = new StringBuilder(4096);
        sb.Append("{\"version\":1,");
        sb.Append("\"seed\":").Append(seed).Append(',');
        sb.Append("\"savedAtTick\":").Append(currentTick).Append(',');
        sb.Append("\"botCount\":").Append(botCount).Append(',');
        sb.Append("\"bots\":[");

        long tick = (long)currentTick;
        for (int i = 0; i < botCount; i++)
        {
            if (i > 0) sb.Append(',');
            sb.Append("{\"slot\":").Append(i).Append(',');
            sb.Append("\"archetypeId\":").Append(botArchetypes[i]).Append(',');
            sb.Append("\"health\":").Append(botHealth[i].ToString("R", CultureInfo.InvariantCulture)).Append(',');
            sb.Append("\"alive\":").Append(botAlive[i] ? "true" : "false").Append(',');
            sb.Append("\"lockedConceptMask\":").Append(botLockedConceptMasks[i]).Append(',');

            // Distilled policy
            sb.Append("\"policy\":").Append(botPolicies[i].ToJson("observatory-bot")).Append(',');

            // Concept refiners (16 active concepts)
            sb.Append("\"concepts\":[");
            int cBase = i * ObservatoryConceptRegistry.ActiveConceptCount;
            for (int c = 0; c < ObservatoryConceptRegistry.ActiveConceptCount; c++)
            {
                if (c > 0) sb.Append(',');
                ref readonly var r = ref botConceptRefiners[cBase + c];
                sb.Append("{\"kind\":").Append(c + 1).Append(',');
                sb.Append("\"stepIndex\":").Append(r.StepIndex).Append(',');
                sb.Append("\"currentDataPoints\":").Append(r.CurrentDataPoints).Append(',');
                sb.Append("\"lockedDataPoints\":").Append(r.LockedDataPoints).Append(',');
                sb.Append("\"isLocked\":").Append(r.IsLocked ? "true" : "false").Append(',');
                sb.Append("\"lastSurvivalScore\":").Append(r.LastSurvivalScore.ToString("R", CultureInfo.InvariantCulture)).Append(',');
                sb.Append("\"trialCount\":").Append(r.TrialCount).Append(',');
                sb.Append("\"confidence\":").Append(botConceptConfidence[cBase + c].ToString("R", CultureInfo.InvariantCulture)).Append(',');
                sb.Append("\"inferred\":").Append(botConceptInferred[cBase + c] != 0 ? "true" : "false").Append('}');
            }
            sb.Append("],");

            // Active non-expired survival & social memories
            sb.Append("\"memories\":[");
            int mBase = i * ThoughtMemoryPool.MaxMemories;
            bool firstMem = true;
            for (int m = 0; m < ThoughtMemoryPool.MaxMemories; m++)
            {
                ref readonly var rec = ref botMemoryMirror[mBase + m];
                if (!rec.IsActive || rec.CheckIsExpired(tick)) continue;

                long age = Math.Max(0L, tick - rec.StartTick);
                long remaining = rec.DurationTicks > 0 ? Math.Max(1L, rec.DurationTicks - age) : 36000L;
                float moodAtSave = rec.GetCurrentMoodOffset(tick);
                float opinionAtSave = rec.GetCurrentOpinionOffset(tick);

                if (!firstMem) sb.Append(',');
                firstMem = false;
                sb.Append("{\"defId\":").Append((ushort)rec.DefId).Append(',');
                sb.Append("\"targetEntityId\":").Append(rec.TargetEntityId).Append(',');
                sb.Append("\"moodOffset\":").Append(moodAtSave.ToString("R", CultureInfo.InvariantCulture)).Append(',');
                sb.Append("\"opinionOffset\":").Append(opinionAtSave.ToString("R", CultureInfo.InvariantCulture)).Append(',');
                sb.Append("\"remainingTicks\":").Append(remaining).Append(',');
                sb.Append("\"halfLifeTicks\":").Append(rec.HalfLifeTicks.ToString("R", CultureInfo.InvariantCulture)).Append('}');
            }
            sb.Append("]}");
        }

        sb.Append("]}");
        return sb.ToString();
    }

    public static bool ImportJson(
        string json,
        ulong currentTick,
        int botCount,
        DistilledPolicyWeights[] botPolicies,
        uint[] botLockedConceptMasks,
        ConceptScriptRefiner[] botConceptRefiners,
        float[] botConceptConfidence,
        byte[] botConceptInferred,
        ThoughtMemoryPool[] botThoughtMemories,
        ThoughtMemoryRecord[] botMemoryMirror)
    {
        if (string.IsNullOrWhiteSpace(json)) return false;

        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (!root.TryGetProperty("bots", out var botsEl) || botsEl.ValueKind != JsonValueKind.Array)
            {
                return false;
            }

            long tick = (long)currentTick;
            foreach (var botEl in botsEl.EnumerateArray())
            {
                if (!botEl.TryGetProperty("slot", out var slotEl)) continue;
                int slot = slotEl.GetInt32();
                if ((uint)slot >= (uint)botCount) continue;

                if (botEl.TryGetProperty("lockedConceptMask", out var maskEl))
                {
                    botLockedConceptMasks[slot] = maskEl.GetUInt32();
                }

                if (botEl.TryGetProperty("policy", out var policyEl))
                {
                    string policyRaw = policyEl.GetRawText();
                    if (DistilledPolicyWeights.TryFromJson(policyRaw, out var parsedPolicy))
                    {
                        botPolicies[slot] = parsedPolicy;
                    }
                }

                if (botEl.TryGetProperty("concepts", out var conceptsEl) && conceptsEl.ValueKind == JsonValueKind.Array)
                {
                    int cBase = slot * ObservatoryConceptRegistry.ActiveConceptCount;
                    foreach (var cEl in conceptsEl.EnumerateArray())
                    {
                        if (!cEl.TryGetProperty("kind", out var kindEl)) continue;
                        int kindVal = kindEl.GetInt32();
                        int cIdx = kindVal - 1;
                        if ((uint)cIdx >= ObservatoryConceptRegistry.ActiveConceptCount) continue;

                        ref var refiner = ref botConceptRefiners[cBase + cIdx];
                        if (cEl.TryGetProperty("stepIndex", out var stepEl))
                            refiner.StepIndex = Math.Clamp(stepEl.GetInt32(), 0, ConceptScriptRefiner.LadderLength - 1);
                        if (cEl.TryGetProperty("currentDataPoints", out var curDpEl))
                            refiner.CurrentDataPoints = Math.Clamp(curDpEl.GetInt32(), 1, 8);
                        if (cEl.TryGetProperty("lockedDataPoints", out var lockDpEl))
                            refiner.LockedDataPoints = Math.Clamp(lockDpEl.GetInt32(), 0, 8);
                        if (cEl.TryGetProperty("isLocked", out var lockedEl))
                            refiner.IsLocked = lockedEl.GetBoolean();
                        if (cEl.TryGetProperty("lastSurvivalScore", out var scoreEl))
                            refiner.LastSurvivalScore = Math.Clamp(scoreEl.GetSingle(), 0.0f, 1.0f);
                        if (cEl.TryGetProperty("trialCount", out var trialEl))
                            refiner.TrialCount = Math.Max(0, trialEl.GetInt32());

                        if (refiner.IsLocked)
                        {
                            botLockedConceptMasks[slot] |= 1U << kindVal;
                        }

                        if (cEl.TryGetProperty("confidence", out var confEl))
                            botConceptConfidence[cBase + cIdx] = Math.Clamp(confEl.GetSingle(), 0.0f, 1.0f);
                        if (cEl.TryGetProperty("inferred", out var infEl))
                            botConceptInferred[cBase + cIdx] = infEl.GetBoolean() ? (byte)1 : (byte)0;
                    }
                }

                if (botEl.TryGetProperty("memories", out var memsEl) && memsEl.ValueKind == JsonValueKind.Array)
                {
                    botThoughtMemories[slot].Clear();
                    int mBase = slot * ThoughtMemoryPool.MaxMemories;
                    Array.Clear(botMemoryMirror, mBase, ThoughtMemoryPool.MaxMemories);

                    int mWrite = 0;
                    foreach (var mEl in memsEl.EnumerateArray())
                    {
                        if (mWrite >= ThoughtMemoryPool.MaxMemories) break;

                        ushort defIdRaw = mEl.TryGetProperty("defId", out var dEl) ? dEl.GetUInt16() : (ushort)0;
                        var defId = (ThoughtMemoryDefId)defIdRaw;
                        if (defId == ThoughtMemoryDefId.None) continue;

                        ulong targetId = mEl.TryGetProperty("targetEntityId", out var tEl) ? tEl.GetUInt64() : 0UL;
                        float moodOffset = mEl.TryGetProperty("moodOffset", out var moEl) ? moEl.GetSingle() : 0.0f;
                        float opinionOffset = mEl.TryGetProperty("opinionOffset", out var opEl) ? opEl.GetSingle() : 0.0f;
                        long remaining = mEl.TryGetProperty("remainingTicks", out var remEl) ? Math.Max(1L, remEl.GetInt64()) : 18000L;
                        float halfLife = mEl.TryGetProperty("halfLifeTicks", out var hlEl) ? MathF.Max(60.0f, hlEl.GetSingle()) : 7200.0f;

                        botThoughtMemories[slot].AddMemory(defId, moodOffset, opinionOffset, tick, remaining, halfLife, targetId);
                        botMemoryMirror[mBase + mWrite] = new ThoughtMemoryRecord
                        {
                            DefId = defId,
                            TargetEntityId = targetId,
                            InitialMoodOffset = moodOffset,
                            InitialOpinionOffset = opinionOffset,
                            StartTick = tick,
                            DurationTicks = remaining,
                            HalfLifeTicks = halfLife,
                            StackMultiplier = 1.0f,
                            IsActive = true
                        };
                        mWrite++;
                    }
                }
            }

            return true;
        }
        catch
        {
            return false;
        }
    }
}

public sealed partial class ChimeraObservatoryEngine
{
    public int CopyLiveConceptStatuses(int slot, Span<ConceptLiveStatus> destination)
    {
        if ((uint)slot >= (uint)_botCount || destination.IsEmpty)
        {
            return 0;
        }

        int count = Math.Min(ObservatoryConceptRegistry.ActiveConceptCount, destination.Length);
        int cBase = slot * ObservatoryConceptRegistry.ActiveConceptCount;

        for (int c = 0; c < count; c++)
        {
            var kind = (ConceptKind)(c + 1);
            ref readonly var refiner = ref _botConceptRefiners[cBase + c];
            int totalDp = ObservatoryConceptRegistry.GetMaxDataPoints(kind);
            int lockedDp = refiner.IsLocked ? refiner.LockedDataPoints : refiner.CurrentDataPoints;

            destination[c] = new ConceptLiveStatus
            {
                Kind = kind,
                Confidence01 = _botConceptConfidence[cBase + c],
                LockedDataPoints = lockedDp,
                TotalDataPoints = Math.Max(totalDp, lockedDp),
                IsLocked = refiner.IsLocked,
                IsInferred = _botConceptInferred[cBase + c] != 0
            };
        }

        return count;
    }

    public string ExportPersistentState()
    {
        return ObservatoryPersistentStateCodec.ExportJson(
            Seed,
            CurrentTick,
            _botCount,
            _botArchetypes,
            _botHealth,
            _botAlive,
            _botPolicies,
            _botLockedConceptMask,
            _botConceptRefiners,
            _botConceptConfidence,
            _botConceptInferred,
            _botMemoryMirror);
    }

    public bool ImportPersistentState(string json)
    {
        return ObservatoryPersistentStateCodec.ImportJson(
            json,
            CurrentTick,
            _botCount,
            _botPolicies,
            _botLockedConceptMask,
            _botConceptRefiners,
            _botConceptConfidence,
            _botConceptInferred,
            _botThoughtMemories,
            _botMemoryMirror);
    }

    private void InitializeCoreSubsystems(int hospX, int hospY, int hospZ, int tableX, int tableY, int tableZ, int hearthX, int hearthY, int hearthZ, int barnY)
    {
        // Warm static registries at init so StepSingleSimTick() stays 0B steady-state GC
        _ = ObservatoryConceptRegistry.GetMaxDataPoints(ConceptKind.Sky);
        _ = ConceptRecognizerEngine.ScriptCount;

        _workOrders = new ConditionalWorkOrderEngine(maxRules: 32, maxBins: 8, maxColonists: MaxBots);
        for (int c = 0; c < MaxBots; c++)
        {
            if ((c & 1) == 0)
            {
                _workOrders.ScheduleMatrix.SetScheduleRange(c, 0, 6, ScheduleActivityKind.Anything);
            }
        }
        _workOrders.TryAddOrUpdateBin(NestedContainerBin.Create(1, ContainerBinKind.Crate, MaterialId.WoodOak, 128, (int)_workshopPos.X, (int)_workshopPos.Y, (int)_workshopPos.Z));
        _workOrders.TryAddOrUpdateBin(NestedContainerBin.Create(2, ContainerBinKind.Barrel, MaterialId.WoodPine, 128, tableX, tableY, tableZ));
        _workOrders.TryDepositToBin(0, SimItemArchetypeId.TimberWoodLog, MaterialId.WoodOak, 2, 0.50f);
        _workOrders.TryDepositToBin(1, SimItemArchetypeId.PlumpHelmetMushroom, MaterialId.FloraPlumpHelmet, 2, 0.50f);

        _workOrders.TryAddOrUpdateRule(WorkOrderRule.CreateDoUntilX(1, SimItemArchetypeId.TimberWoodLog, 8, MaterialId.WoodOak, 0.25f, WorkJobCategory.Crafting, 1));
        _workOrders.TryAddOrUpdateRule(WorkOrderRule.CreateDoUntilX(2, SimItemArchetypeId.CaveMushroomStew, 6, MaterialId.FloraPlumpHelmet, 0.25f, WorkJobCategory.Cooking, 1));
        _workOrders.TryAddOrUpdateRule(WorkOrderRule.CreateDoUntilX(3, SimItemArchetypeId.HealrootHerbalPoultice, 4, MaterialId.FloraSporeCap, 0.25f, WorkJobCategory.Medical, 2));
        _workOrders.TryAddOrUpdateRule(WorkOrderRule.CreateDoUntilX(4, SimItemArchetypeId.IronPickaxe, 2, MaterialId.MetalIron, 0.25f, WorkJobCategory.Smithing, 2));

        _hospitalTriage = new HospitalTriageEngine(bedCapacity: MaxBeds);
        _hospitalTriage.RegisterBed(hospX, hospY, hospZ, cleanliness01: 0.90f, medicalQuality01: 0.85f);
        _hospitalTriage.RegisterBed((int)BarnOrigin.X, barnY, (int)BarnOrigin.Z, cleanliness01: 0.78f, medicalQuality01: 0.75f);

        _roomClimate = new RoomClimateAndSpoilageEngine(maxZones: 8, maxDevices: 16, maxFoodStacks: 16);
        _roomClimate.AddOrUpdateZone(RoomThermalZone.Create(1, 120.0f, targetTempK: 294.15f, initialTempK: 293.15f, exteriorTempK: 293.15f, insulationFactor01: 0.75f, isEnclosed: true, hearthX, hearthY, hearthZ));
        _roomClimate.AddOrUpdateZone(RoomThermalZone.Create(2, 64.0f, targetTempK: 275.15f, initialTempK: 278.15f, exteriorTempK: 293.15f, insulationFactor01: 0.85f, isEnclosed: true, hospX, hospY, hospZ));
        _roomClimate.AddOrUpdateDevice(RoomClimateDevice.CreateHeater(1, sourceZoneIndex: 0, powerWatts: 2500.0f, targetTempK: 294.15f));
        _roomClimate.AddOrUpdateDevice(RoomClimateDevice.CreateCooler(2, sourceZoneIndex: 1, sinkZoneIndex: 0, powerWatts: 3000.0f, targetTempK: 275.15f, copEfficiency: 2.5f));
        _roomClimate.AddOrUpdateFoodStack(PerishableFoodStack.Create(1, SimItemArchetypeId.PlumpHelmetMushroom, zoneIndex: 1, unitCount: 12));
        _roomClimate.AddOrUpdateFoodStack(PerishableFoodStack.Create(2, SimItemArchetypeId.CaveMushroomStew, zoneIndex: 0, unitCount: 6));

        _ecologyBridge = new UnifiedEcologyRealizationBridge();
        _foodWeb = new FoodWebEcosystem();
        _foodWeb.AddNode(new TrophicBiomassNode("PlumpHelmet", TrophicLevel.PrimaryProducer, 60.0f, 120.0f, 0.25f, 900.0f, 0.06f));
        _foodWeb.AddNode(new TrophicBiomassNode("CaveBeetle", TrophicLevel.PrimaryConsumer, 25.0f, 60.0f, 1.5f, 1500.0f, 0.04f));
        _foodWeb.AddNode(new TrophicBiomassNode("CaveToad", TrophicLevel.SecondaryConsumer, 12.0f, 30.0f, 4.0f, 1800.0f, 0.03f));
        _foodWeb.AddPredationLink("CaveBeetle", "PlumpHelmet", 0.75f, 0.04f);
        _foodWeb.AddPredationLink("CaveToad", "CaveBeetle", 0.65f, 0.03f);

        _offscreenEco = new AutonomousOffscreenEcosystem();
        var room = new AutonomousOffscreenEcosystem.MacroRoom(1, "ObservatoryClearing");
        room.BiomassRegisters.Add(new TrophicBiomassRegister(1, TrophicLevel.PrimaryProducer, 55.0f, 110.0f));
        room.BiomassRegisters.Add(new TrophicBiomassRegister(2, TrophicLevel.PrimaryConsumer, 22.0f, 50.0f));
        _offscreenEco.AddRoom(room);

        _biomassRegister = new TrophicBiomassRegister(1, TrophicLevel.PrimaryProducer, 50.0f, 120.0f);
        _shelterRefuge = new ShelterDenRefugeController();
        _shelterRefuge.RegisterDen(1, BarnOrigin, capacity: 8);
        if (_shelterRefuge.Dens.TryGetValue(1, out var den))
        {
            den.OccupantIds.EnsureCapacity(16);
        }

        _ecologyStateMachines = new DynamicCreatureStateMachine[4];
        for (int e = 0; e < _ecologyStateMachines.Length; e++)
        {
            float angle = e * (MathF.Tau / _ecologyStateMachines.Length);
            float ex = AnchorX + MathF.Cos(angle) * 11.0f;
            float ez = AnchorZ + MathF.Sin(angle) * 11.0f;
            float ey = Stratigraphy.GetSurfaceElevation((int)ex, (int)ez) + 1.0f;
            byte species = (byte)(e < 2 ? 1 : (e == 2 ? 2 : 3));
            float mass = species == 1 ? 1.8f : (species == 2 ? 6.5f : 14.0f);
            _ecologyStateMachines[e] = new DynamicCreatureStateMachine((ulong)(5000 + e), species, mass, new Vector3(ex, ey, ez));
        }
    }

    private void StepMacroSubsystems()
    {
        if (_roomClimate.ZoneCount > 0)
        {
            float extTemp = NightFactor01 > 0.5f ? 281.15f : 295.15f;
            _roomClimate.GetZone(0).ExteriorTempK = extTemp;
        }
        _roomClimate.Step(1.0f / 60.0f);

        if (CurrentTick % 30UL == 0UL)
        {
            int hour0To23 = (int)((CurrentTick % 3600UL) * 24UL / 3600UL);
            _workOrders.StepEvaluateOrders(CurrentTick, hour0To23, _workEvalBuffer, out _activeWorkOrderCount, Math.Max(1, _botCount));
        }

        float tSec = CurrentTick / 60.0f;
        for (int e = 0; e < _ecologyStateMachines.Length; e++)
        {
            var sm = _ecologyStateMachines[e];
            if (sm == null || sm.HealthRatio <= 0.0f) continue;

            float angle = tSec * (0.22f + e * 0.05f) + e * 1.57f;
            float radius = 10.0f + (e % 2) * 5.0f;
            float nx = AnchorX + MathF.Cos(angle) * radius;
            float nz = AnchorZ + MathF.Sin(angle) * radius;
            float ny = Stratigraphy.GetSurfaceElevation((int)MathF.Floor(nx), (int)MathF.Floor(nz)) + 1.0f;
            sm.Velocity = new Vector3(nx - sm.Position.X, ny - sm.Position.Y, nz - sm.Position.Z) * 60.0f;
            sm.Position = new Vector3(nx, ny, nz);
            if (CurrentTick % 60UL == 0UL)
            {
                sm.HungerRatio = Math.Clamp(sm.HungerRatio + 0.008f, 0.0f, 1.0f);
            }
        }

        float hazard01 = Detonate.IsTornadoActive ? 0.65f : Math.Clamp(AmbientWeatherMoisture01 * 0.4f, 0.0f, 1.0f);
        _shelterRefuge.StepDoors(hazard01 >= 0.70f);
        _ecologyBridge.SyncAndStep(
            CurrentTick,
            _foodWeb,
            _offscreenEco,
            _biomassRegister,
            ref _shelterRefuge,
            _ecologyStateMachines.AsSpan(),
            hazard01,
            out _lastEcologySnapshot);

        if (CurrentTick % 60UL == 0UL)
        {
            _biomassRegister.StepLogisticGrowth(hazard01 * 0.4f);
        }
    }

    private HabitatAffordance EvaluateNearestHabitatAffordance(
        int slot,
        Vector3 pos,
        bool inFluid,
        bool nearBed,
        bool nearTable,
        bool nearHearth,
        bool nearHospital,
        out bool nearTree)
    {
        WorldFeatureKind feature = WorldFeatureKind.None;
        nearTree = false;

        if (nearHospital) feature = WorldFeatureKind.HospitalBed;
        else if (nearBed) feature = WorldFeatureKind.Bed;
        else if (nearTable) feature = WorldFeatureKind.DiningTable;
        else if (nearHearth) feature = WorldFeatureKind.Hearth;
        else if (Vector3.DistanceSquared(pos, _workshopPos) <= 12.25f) feature = WorldFeatureKind.Workshop;
        else if (Vector3.DistanceSquared(pos, _outcropPos) <= 12.25f) feature = WorldFeatureKind.MineralOutcrop;
        else if (inFluid) feature = WorldFeatureKind.WaterBasin;
        else
        {
            for (int t = 0; t < _treeCount; t++)
            {
                if (Vector3.DistanceSquared(pos, _treePositions[t]) <= 12.25f)
                {
                    feature = WorldFeatureKind.Tree;
                    nearTree = true;
                    break;
                }
            }
        }

        HabitatAffordance affordance = HabitatAffordanceEngine.EvaluateAffordance(
            HabitatCreatureKind.Dwarf,
            feature,
            creatureMassKg: 70.0f);
        _botLastAffordance[slot] = affordance;
        return affordance;
    }

    private bool StepBotSubsystemLoops(
        int slot,
        Vector3 pos,
        float speed01,
        float heat01,
        float pressure01,
        float threat01,
        float night01,
        bool nearBed,
        bool nearTable,
        bool nearHearth,
        bool nearHospital,
        bool sawDeadPeer,
        int nearestLivePeer,
        float mealGain,
        float restGain,
        HabitatAffordance affordance,
        in ConceptScheduler conceptScheduler,
        in ConceptGlanceResult conceptResult,
        out float memoryComfortMod,
        out float policyNoveltyMod,
        out float policySocialMod)
    {
        long tick = (long)CurrentTick;

        // 1. ThoughtMemoryPool expiration & consolidation (0B GC)
        if (((CurrentTick + (ulong)slot) % 60UL) == 0UL)
        {
            _botThoughtMemories[slot].CleanExpired(tick);
            int mBase = slot * ThoughtMemoryPool.MaxMemories;
            for (int m = 0; m < ThoughtMemoryPool.MaxMemories; m++)
            {
                if (_botMemoryMirror[mBase + m].IsActive && _botMemoryMirror[mBase + m].CheckIsExpired(tick))
                {
                    _botMemoryMirror[mBase + m].IsActive = false;
                }
            }
        }

        if (_botLastSleepMemTick[slot] == 0UL || CurrentTick - _botLastSleepMemTick[slot] >= 300UL)
        {
            if (_botSleepingInBed[slot])
            {
                AddBotThoughtMemory(slot, ThoughtMemoryDefId.DecentBedroom, 6.0f, 0.0f, 18000L, 7200.0f);
                _botLastSleepMemTick[slot] = CurrentTick;
            }
            else if (nearBed && night01 > 0.5f)
            {
                AddBotThoughtMemory(slot, ThoughtMemoryDefId.SleptInBarracks, 3.0f, 0.0f, 12000L, 5400.0f);
                _botLastSleepMemTick[slot] = CurrentTick;
            }
            else if (night01 > 0.5f && _botBrainStates[slot].Fatigue01 > 0.60f && !nearBed)
            {
                AddBotThoughtMemory(slot, ThoughtMemoryDefId.SleptOnGround, -4.0f, 0.0f, 12000L, 5400.0f);
                _botLastSleepMemTick[slot] = CurrentTick;
            }
        }

        if (mealGain > 0.05f && (_botLastMealMemTick[slot] == 0UL || CurrentTick - _botLastMealMemTick[slot] >= 300UL))
        {
            if (nearTable)
            {
                AddBotThoughtMemory(slot, ThoughtMemoryDefId.AteLavishMeal, 8.0f, 0.0f, 14400L, 6000.0f);
            }
            else
            {
                AddBotThoughtMemory(slot, ThoughtMemoryDefId.AteWithoutTable, -3.0f, 0.0f, 9600L, 4800.0f);
            }
            _botLastMealMemTick[slot] = CurrentTick;
        }

        if (_botLastTraumaMemTick[slot] == 0UL || CurrentTick - _botLastTraumaMemTick[slot] >= 240UL)
        {
            if (sawDeadPeer)
            {
                AddBotThoughtMemory(slot, ThoughtMemoryDefId.ObservedCorpse, -8.0f, 0.0f, 18000L, 7200.0f);
                _botLastTraumaMemTick[slot] = CurrentTick;
            }
            else if (heat01 > 0.45f || pressure01 > 0.45f)
            {
                AddBotThoughtMemory(slot, ThoughtMemoryDefId.WitnessedDeath, -5.0f, 0.0f, 14400L, 5400.0f);
                _botLastTraumaMemTick[slot] = CurrentTick;
            }
            else if (_botHealth[slot] > 85.0f && nearHearth && _botBrainStates[slot].Mood01 > 0.55f && CurrentTick > 180UL)
            {
                AddBotThoughtMemory(slot, ThoughtMemoryDefId.Catharsis, 5.0f, 0.0f, 14400L, 6000.0f);
                _botLastTraumaMemTick[slot] = CurrentTick + 600UL;
            }
        }

        if (nearestLivePeer >= 0 && (_botLastSocialMemTick[slot] == 0UL || CurrentTick - _botLastSocialMemTick[slot] >= 300UL))
        {
            ulong targetId = (ulong)(nearestLivePeer + 1);
            if (_botBrainStates[slot].Mood01 >= 0.50f)
            {
                AddBotThoughtMemory(slot, ThoughtMemoryDefId.KindWords, 4.0f, 6.0f, 14400L, 6000.0f, targetId);
            }
            else
            {
                AddBotThoughtMemory(slot, ThoughtMemoryDefId.Chitchat, 2.0f, 3.0f, 10800L, 4800.0f, targetId);
            }
            _botLastSocialMemTick[slot] = CurrentTick;
        }

        float aggMood = _botThoughtMemories[slot].GetAggregateMoodOffset(tick);
        memoryComfortMod = Math.Clamp(aggMood * 0.01f, -0.25f, 0.25f);

        // 2. BotPolicyDistiller online evaluation + imitation distillation (0B GC)
        float h1s = 0.0f;
        float h1m = 0.0f;
        if (_botHorizons[slot].HasData)
        {
            _botHorizons[slot].GetHorizons(out var hNow, out var hSec, out var hMin, out _);
            h1s = hSec.Discomfort - hNow.Discomfort;
            h1m = hMin.Discomfort - hNow.Discomfort;
        }

        var neuroObs = new NeuroObservation
        {
            FoodDeficit = _botBrainStates[slot].Hunger01,
            RestDeficit = _botBrainStates[slot].Fatigue01,
            BoredomDeficit = _botBrainStates[slot].CuriosityDrive01,
            ComfortDeficit = _botBrainStates[slot].Discomfort01,
            PainSlider = MathF.Max(_botBrainStates[slot].Pain01, _botPawnHealth[slot].Pain),
            HeatDamageSlider = heat01,
            TraumaProximity = MathF.Max(pressure01, sawDeadPeer ? 0.8f : 0.0f),
            JoyProximity = nearHearth ? 0.8f : (nearestLivePeer >= 0 ? 0.5f : 0.1f),
            HedonicDelta1s = h1s,
            HedonicDelta1m = h1m,
            OffspringRisk = 0.0f,
            StrangerThreat = threat01
        };
        var policyIntent = _botPolicies[slot].EvaluateAction(in neuroObs);
        policyNoveltyMod = policyIntent.ManipulateObjectWeight * 0.01f;
        policySocialMod = policyIntent.SocializeOrTeachWeight * 0.02f;

        if (((CurrentTick + (ulong)slot) % 15UL) == 0UL)
        {
            var targetIntent = new NeuroActionIntent
            {
                MoveX = Math.Clamp((AnchorX - pos.X) * 0.05f, -1.0f, 1.0f),
                MoveZ = Math.Clamp((AnchorZ - pos.Z) * 0.05f, -1.0f, 1.0f),
                SeekFoodWeight = Math.Clamp(_botBrainStates[slot].Hunger01 + (affordance == HabitatAffordance.EatAtTable ? 0.2f : 0.0f), 0.0f, 1.0f),
                FleeHazardWeight = Math.Clamp(MathF.Max(threat01, MathF.Max(heat01, pressure01)), 0.0f, 1.0f),
                ManipulateObjectWeight = affordance != HabitatAffordance.None ? 0.75f : 0.25f,
                SocializeOrTeachWeight = (nearestLivePeer >= 0 && threat01 < 0.25f) ? 0.70f : 0.20f
            };
            _botPolicies[slot].ObserveDemonstration(in neuroObs, in targetIntent, 0.02f);
        }

        // 2b. Closed-Loop Somatic Reflection & Allostatic Load Adaptation (BotReflectionTrigger -> SomaticLatentPolicy, 0B GC)
        AlchemicalPharmacokineticsEngine.Step(ref _botAlchemicalStates[slot], 1.0f / 60.0f);
        AlchemicalPharmacokineticsEngine.EvaluateIntoSomatic(in _botAlchemicalStates[slot], ref _botSomaticStates[slot]);
        float daylight01 = Math.Clamp(1.0f - night01, 0.0f, 1.0f);
        var allostaticLoad = AllostaticLoadVector.FromBotAndAlchemical(
            in _botBrainStates[slot],
            in _botAlchemicalStates[slot],
            daylight01,
            heat01,
            pressure01);
        _botSomaticStates[slot].AllostaticLoad = allostaticLoad;

        ref readonly var reflectionTrigger = ref _botReflectionTriggers[slot];
        var somaticEval = _botSomaticPolicies[slot].EvaluateAndAdapt(
            CurrentTick,
            pos,
            ref _botLastSliders[slot],
            in _botHorizons[slot],
            in reflectionTrigger,
            in allostaticLoad,
            _fluxBus,
            ref _botPolicies[slot],
            isSleepingInBed: _botSleepingInBed[slot],
            nearBed: nearBed,
            nearPeer: nearestLivePeer >= 0,
            heat01: heat01,
            pressure01: pressure01);

        _botActiveGoals[slot] = somaticEval.Goal;
        policyNoveltyMod = Math.Clamp(policyNoveltyMod + somaticEval.NoveltyBiasMod, -0.05f, 0.10f);
        policySocialMod = Math.Clamp(policySocialMod + somaticEval.SocialBiasMod, 0.0f, 0.10f);
        memoryComfortMod = Math.Clamp(memoryComfortMod + somaticEval.ComfortBiasMod, -0.25f, 0.25f);

        if (somaticEval.EmitBioElectricAlarm != 0)
        {
            _fluxBus.Emit(CausalFluxQuantum.Create(
                pos,
                somaticEval.BioElectricAlarmMagnitude,
                12.0f,
                CurrentTick,
                CausalFluxKind.BioElectricSomatic,
                sourcePillarId: (byte)(slot + 1)));
        }

        // 3. ConceptScriptRefiner live confidence & step trial (0B GC)
        int cBase = slot * ObservatoryConceptRegistry.ActiveConceptCount;
        for (int c = 0; c < ObservatoryConceptRegistry.ActiveConceptCount; c++)
        {
            var kind = (ConceptKind)(c + 1);
            if (conceptResult.HasConcept(kind))
            {
                float targetConf = Math.Clamp(conceptResult.SurvivalConfidence01, 0.35f, 1.0f);
                _botConceptConfidence[cBase + c] = MathF.Max(_botConceptConfidence[cBase + c] * 0.96f, targetConf);
                if (conceptResult.InferredBodyModel &&
                    (kind is ConceptKind.Creature or ConceptKind.Face or ConceptKind.Eyes or ConceptKind.Mouth or ConceptKind.GroupOfPeople))
                {
                    _botConceptInferred[cBase + c] = 1;
                }
            }
            else
            {
                _botConceptConfidence[cBase + c] *= 0.992f;
                if (_botConceptConfidence[cBase + c] < 0.05f)
                {
                    _botConceptInferred[cBase + c] = 0;
                }
            }
        }

        if (((CurrentTick + (ulong)slot) % 4UL) == 0UL)
        {
            int cIdx = (int)(((CurrentTick / 4UL) + (ulong)slot) % ObservatoryConceptRegistry.ActiveConceptCount);
            ref var refiner = ref _botConceptRefiners[cBase + cIdx];
            if (!refiner.IsLocked)
            {
                var kind = (ConceptKind)(cIdx + 1);
                var trials = ObservatoryConceptRegistry.GetTrials(kind);
                float score = ConceptScriptRefiner.EvaluateHostileSuite(in conceptScheduler, trials, refiner.CurrentDataPoints);
                refiner.StepTrial(score);
                if (refiner.IsLocked)
                {
                    _botLockedConceptMask[slot] |= 1U << (cIdx + 1);
                }
            }
        }

        // 4. ConditionalWorkOrderEngine execution (0B GC)
        for (int w = 0; w < _activeWorkOrderCount; w++)
        {
            ref readonly var order = ref _workEvalBuffer[w];
            if (order.AssignedColonistIndex == slot && !_botSleepingInBed[slot] && _botHealth[slot] > 35.0f)
            {
                float workSpeed = affordance is HabitatAffordance.CraftGoods or HabitatAffordance.HarvestTimberForHouse or HabitatAffordance.MineOre
                    ? 0.035f
                    : 0.018f;
                _botWorkProgress[slot] += workSpeed;
                if (_botWorkProgress[slot] >= 1.0f)
                {
                    _botWorkProgress[slot] = 0.0f;
                    int targetBin = order.JobCategory == WorkJobCategory.Cooking ? 1 : 0;
                    if (_workOrders.NotifyOrderUnitCrafted(order.OrderId, order.MaterialFilter, 0.50f, targetBin))
                    {
                        TotalWorkOrdersCompleted++;
                        AddBotThoughtMemory(slot, ThoughtMemoryDefId.Catharsis, 3.0f, 0.0f, 10800L, 4800.0f);
                    }
                }
                break;
            }
        }

        // 5. HospitalTriageEngine & RunicProstheticSurgeryEngine (0B GC)
        if (_botHealth[slot] < 95.0f || _botWoundInfection[slot].IsActive != 0 || _botPawnHealth[slot].Pain > 0.05f || _botPawnHealth[slot].BloodLoss > 0.01f)
        {
            if (nearHospital || nearestLivePeer >= 0)
            {
                HospitalTriageEngine.ApplyTreatment(
                    ref _botWoundTreatment[slot],
                    setBone: true,
                    applySplint: true,
                    applySuture: true,
                    grantCrutch: true,
                    doctorSkill01: nearHospital ? 0.85f : 0.65f);
            }

            if (_botHealth[slot] < 70.0f && _botWoundInfection[slot].IsActive == 0 && (heat01 > 0.3f || pressure01 > 0.3f))
            {
                _botWoundInfection[slot] = WoundInfectionState.CreateActive((ulong)(slot + 1), PawnBodyPartIndex.Torso, 0.12f);
            }

            _hospitalTriage.StepTick(
                CurrentTick,
                ref _botPawnHealth[slot],
                ref _botWoundTreatment[slot],
                ref _botWoundInfection[slot],
                patientEntityId: (ulong)(slot + 1),
                antibioticBoost01: nearHospital ? 0.5f : 0.0f);

            if (_botPawnHealth[slot].IsDead)
            {
                KillBotWithCounterfactual(slot, "FatalSepsis");
                return false;
            }
        }

        if (((CurrentTick + (ulong)slot) % 120UL) == 0UL &&
            _botPawnHealth[slot].GetPartEfficiency(PawnBodyPartIndex.LeftLeg) < 0.45f &&
            _botPawnHealth[slot].GetInstalledAugmentation(PawnBodyPartIndex.LeftLeg) == RunicAugmentationKind.None)
        {
            float clean01 = _hospitalTriage.RegisteredBedCount > 0 ? _hospitalTriage.Beds[0].Cleanliness01 : 0.85f;
            var bill = new SurgicalBill(
                PawnBodyPartIndex.LeftLeg,
                RunicAugmentationKind.DwarvenClockworkLeg,
                anesthesiaDepth01: 0.90f,
                surgeonSkill: 10.0f,
                roomCleanliness01: clean01);
            if (RunicProstheticSurgeryEngine.TryExecuteSurgery(ref _botPawnHealth[slot], in bill, Seed ^ CurrentTick ^ (ulong)slot, out var outcome))
            {
                TotalRunicProstheticSurgeriesSucceeded++;
            }
            else
            {
                TotalRunicProstheticSurgeriesFailed++;
                if (outcome.InfectionSeed01 > 0.15f && _botWoundInfection[slot].IsActive == 0)
                {
                    _botWoundInfection[slot] = WoundInfectionState.CreateActive((ulong)(slot + 1), PawnBodyPartIndex.LeftLeg, outcome.InfectionSeed01 * 0.5f);
                }
            }
        }

        return true;
    }

    private void AddBotThoughtMemory(
        int slot,
        ThoughtMemoryDefId defId,
        float moodOffset,
        float opinionOffset,
        long durationTicks,
        float halfLifeTicks,
        ulong targetEntityId = 0)
    {
        long tick = (long)CurrentTick;
        _botThoughtMemories[slot].AddMemory(defId, moodOffset, opinionOffset, tick, durationTicks, halfLifeTicks, targetEntityId);

        int mBase = slot * ThoughtMemoryPool.MaxMemories;
        int emptyIdx = -1;
        int existingCount = 0;

        for (int m = 0; m < ThoughtMemoryPool.MaxMemories; m++)
        {
            if (_botMemoryMirror[mBase + m].IsActive)
            {
                if (_botMemoryMirror[mBase + m].CheckIsExpired(tick))
                {
                    _botMemoryMirror[mBase + m].IsActive = false;
                    if (emptyIdx == -1) emptyIdx = m;
                }
                else if (_botMemoryMirror[mBase + m].DefId == defId && _botMemoryMirror[mBase + m].TargetEntityId == targetEntityId)
                {
                    existingCount++;
                }
            }
            else if (emptyIdx == -1)
            {
                emptyIdx = m;
            }
        }

        if (emptyIdx == -1)
        {
            float minImpact = float.MaxValue;
            for (int m = 0; m < ThoughtMemoryPool.MaxMemories; m++)
            {
                float impact = MathF.Abs(_botMemoryMirror[mBase + m].GetCurrentMoodOffset(tick)) +
                               MathF.Abs(_botMemoryMirror[mBase + m].GetCurrentOpinionOffset(tick));
                if (impact < minImpact)
                {
                    minImpact = impact;
                    emptyIdx = m;
                }
            }
        }

        _botMemoryMirror[mBase + emptyIdx] = new ThoughtMemoryRecord
        {
            DefId = defId,
            TargetEntityId = targetEntityId,
            InitialMoodOffset = moodOffset,
            InitialOpinionOffset = opinionOffset,
            StartTick = tick,
            DurationTicks = durationTicks,
            HalfLifeTicks = halfLifeTicks,
            StackMultiplier = MathF.Pow(0.9f, existingCount),
            IsActive = true
        };
    }
}
