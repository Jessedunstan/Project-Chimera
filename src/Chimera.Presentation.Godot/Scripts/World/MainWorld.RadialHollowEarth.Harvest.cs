using System;
using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using Chimera.Core.HollowEarthRadial;
using Chimera.Core.Macro.Items;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Simulation;
using Godot;
using GColor = Godot.Color;
using GVector3 = Godot.Vector3;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Sprint 3 for <c>--radial-hollow-earth</c>: interactive radial tree chopping (LMB / kinetic strike
/// on radial trunks -> felled trunk state + timber drops) and harvestable bioluminescent flora
/// (amethyst/teal glow caps &amp; ferns -> real backpack/stockpile drops + visual harvest feedback).
/// Allocates 0 bytes in steady-state 60Hz ticks; all MultiMesh transforms stay strictly right-handed.
/// </summary>
public partial class MainWorld
{
    private const float RadialFloraStrikeReachMeters = 7.5f;
    private const int RadialHarvestBurstMaxParticles = 32;
    private const int RadialMaxSimultaneousFallingTrees = 64;

    private enum RadialFloraHarvestState : byte
    {
        Intact = 0,
        Felled = 1,
        Harvested = 2
    }

    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    private struct RadialFloraHarvestSlot
    {
        public int TreeIndex;
        public RadialFloraArchetype Archetype;
        public RadialFloraHarvestState State;
        public byte ClusterIdx;
        public SVector3 RootPos;
        public SVector3 UpDir;
        public SVector3 FallAxis;
        public float TrunkHeight;
        public float CanopyRadius;
        public float TrunkRadius;
        public float ColorHue01;
        public float Bioluminescence01;
        public float Integrity01;
        public float FallProgress01;
        public float SnapHeightMeters;
        public int TrunkSlot;
        public Transform3D BaseTrunkTransform;
        public int CanopyStartSlot;
        public int CanopyCount;
        public int VineStartSlot;
        public int VineCount;
        public int MushroomCapSlot;
        public int SecondarySlot;
        public Transform3D BaseSecondaryTransform;
        public GColor BaseTint;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    private struct RadialHarvestBurstParticle
    {
        public GVector3 Position;
        public GVector3 Velocity;
        public GVector3 UpDir;
        public float Age;
        public float Lifetime;
        public float BaseScale;
        public GColor Color;
        public bool Active;
    }

    private readonly record struct RadialFloraFeedbackEvent(
        bool IsTree,
        bool IsComplete,
        RadialFloraArchetype Archetype,
        float RemainingIntegrity01,
        int BackpackItemsAdded,
        int StockpileUnitsAdded,
        int BackpackCount,
        int BackpackCapacity,
        GVector3 WorldPos,
        GColor AccentColor,
        string ItemSummary);

    private RadialFloraHarvestSlot[] _radialFloraSlots = Array.Empty<RadialFloraHarvestSlot>();
    private int _radialActiveFloraCount;
    private RadialFloraHarvestSlot[] _stagingFloraSlots = Array.Empty<RadialFloraHarvestSlot>();
    private int _stagingActiveFloraCount;
    private Transform3D[] _radialCanopyBaseTransforms = Array.Empty<Transform3D>();
    private Transform3D[] _radialVineBaseTransforms = Array.Empty<Transform3D>();
    private volatile bool _radialFloraTrackingReady;

    private readonly ConcurrentQueue<int> _radialFloraVisualUpdates = new();
    private readonly ConcurrentQueue<RadialFloraFeedbackEvent> _radialFloraFeedbackQueue = new();
    private readonly int[] _radialActiveFallingSlots = new int[RadialMaxSimultaneousFallingTrees];
    private int _radialActiveFallingCount;

    private MultiMesh? _radialHarvestBurstMultiMesh;
    private MultiMeshInstance3D? _radialHarvestBurstInst;
    private readonly RadialHarvestBurstParticle[] _radialHarvestBurstParticles = new RadialHarvestBurstParticle[RadialHarvestBurstMaxParticles];
    private int _radialHarvestBurstCursor;
    private ulong _radialLastBurstFrameMsec;
    private bool _radialHarvestBurstHasActive;
    private bool _radialHarvestBurstInitialized;
    private long _lastFloraClusterGroundCheckEpoch = -1;

    private void BeginRadialFloraHarvestTracking(int maxActiveFlora, int maxCanopies, int maxVines)
    {
        _radialFloraTrackingReady = false;
        if (_radialFloraSlots.Length < maxActiveFlora)
        {
            _radialFloraSlots = new RadialFloraHarvestSlot[maxActiveFlora];
        }
        if (_radialCanopyBaseTransforms.Length < maxCanopies)
        {
            _radialCanopyBaseTransforms = new Transform3D[maxCanopies];
        }
        if (_radialVineBaseTransforms.Length < maxVines)
        {
            _radialVineBaseTransforms = new Transform3D[maxVines];
        }
        _radialActiveFloraCount = 0;
        _radialActiveFallingCount = 0;
        while (_radialFloraVisualUpdates.TryDequeue(out _)) { }
        while (_radialFloraFeedbackQueue.TryDequeue(out _)) { }
    }

    private void RecordRadialCanopyBaseTransform(int canopyIdx, in Transform3D xf)
    {
        if ((uint)canopyIdx < (uint)_radialCanopyBaseTransforms.Length)
        {
            _radialCanopyBaseTransforms[canopyIdx] = xf;
        }
    }

    private void RecordRadialVineBaseTransform(int vineIdx, in Transform3D xf)
    {
        if ((uint)vineIdx < (uint)_radialVineBaseTransforms.Length)
        {
            _radialVineBaseTransforms[vineIdx] = xf;
        }
    }

    private static void RegisterRadialFloraHarvestSlotInto(
        RadialFloraHarvestSlot[] slots,
        ref int activeCount,
        byte clusterIdx,
        int treeIndex,
        in RadialTreeInstance t,
        GVector3 tiltedUp,
        float trunkHeight,
        float canopyRadius,
        int trunkSlot,
        in Transform3D trunkXf,
        int canopyStartSlot,
        int canopyCount,
        int vineStartSlot,
        int vineCount,
        int mushroomCapSlot,
        int secondarySlot,
        in Transform3D secondaryXf,
        GColor baseTint)
    {
        int idx = activeCount;
        if ((uint)idx >= (uint)slots.Length) return;

        slots[idx] = new RadialFloraHarvestSlot
        {
            TreeIndex = treeIndex,
            Archetype = t.Archetype,
            State = RadialFloraHarvestState.Intact,
            ClusterIdx = clusterIdx,
            RootPos = t.RootPosition,
            UpDir = new SVector3(tiltedUp.X, tiltedUp.Y, tiltedUp.Z),
            FallAxis = SVector3.UnitX,
            TrunkHeight = trunkHeight,
            CanopyRadius = canopyRadius,
            TrunkRadius = t.TrunkRadiusMeters,
            ColorHue01 = t.ColorHue01,
            Bioluminescence01 = t.Bioluminescence01,
            Integrity01 = 1.0f,
            FallProgress01 = 0.0f,
            SnapHeightMeters = 0.0f,
            TrunkSlot = trunkSlot,
            BaseTrunkTransform = trunkXf,
            CanopyStartSlot = canopyStartSlot,
            CanopyCount = canopyCount,
            VineStartSlot = vineStartSlot,
            VineCount = vineCount,
            MushroomCapSlot = mushroomCapSlot,
            SecondarySlot = secondarySlot,
            BaseSecondaryTransform = secondaryXf,
            BaseTint = baseTint
        };
        activeCount = idx + 1;
    }

    private void RegisterRadialFloraHarvestSlot(
        int treeIndex,
        in RadialTreeInstance t,
        GVector3 tiltedUp,
        float trunkHeight,
        float canopyRadius,
        int trunkSlot,
        in Transform3D trunkXf,
        int canopyStartSlot,
        int canopyCount,
        int vineStartSlot,
        int vineCount,
        int mushroomCapSlot,
        int secondarySlot,
        in Transform3D secondaryXf,
        GColor baseTint,
        byte clusterIdx = 0)
    {
        RegisterRadialFloraHarvestSlotInto(
            _radialFloraSlots,
            ref _radialActiveFloraCount,
            clusterIdx,
            treeIndex,
            in t,
            tiltedUp,
            trunkHeight,
            canopyRadius,
            trunkSlot,
            in trunkXf,
            canopyStartSlot,
            canopyCount,
            vineStartSlot,
            vineCount,
            mushroomCapSlot,
            secondarySlot,
            in secondaryXf,
            baseTint);
    }

    private void CompleteRadialFloraHarvestTracking()
    {
        _radialFloraTrackingReady = _radialActiveFloraCount > 0;
    }

    /// <summary>
    /// Simulation worker (under <c>_radialHollowLock</c>): raycasts against radial trees &amp; bioluminescent flora
    /// on LMB / kinetic strike, evaluates striker physics, updates felled/harvested state, and deposits real drops
    /// into <c>_heroBackpack</c> (overflowing to <c>_constructionStockpile</c>). Allocates 0 bytes when no hit occurs.
    /// </summary>
    private bool TryProcessRadialFloraStrikeOnWorker(ulong microTick, SVector3 aimDir, out bool blockVoxelAndEntityStrike)
    {
        blockVoxelAndEntityStrike = false;
        if (!_radialFloraTrackingReady || _radialHollowLoop == null || _radialActiveFloraCount <= 0) return false;

        float aimLenSq = aimDir.LengthSquared();
        if (aimLenSq < 1e-6f) return false;
        SVector3 rayDir = aimDir / MathF.Sqrt(aimLenSq);

        RadialBodyState playerBody = _radialHollowLoop.PlayerBody;
        SVector3 eye = playerBody.Position + (playerBody.Up * (playerBody.Height * 0.8f));

        float maxDist = RadialFloraStrikeReachMeters;
        if (_radialHollowLoop.RaycastSolidVoxel(eye, rayDir, RadialFloraStrikeReachMeters, out int hx, out int hy, out int hz, out _, out _, out _))
        {
            SVector3 voxelCenter = new(hx + 0.5f, hy + 0.5f, hz + 0.5f);
            float voxelDist = SVector3.Distance(eye, voxelCenter) + 0.35f;
            if (voxelDist < maxDist) maxDist = voxelDist;
        }

        // Do not shadow a closer creature directly in front of the player
        var entities = _radialHollowLoop.Entities;
        for (int e = 0; e < entities.Length; e++)
        {
            if (entities[e].Alive == 0) continue;
            SVector3 toEnt = entities[e].Body.Position + (entities[e].Body.Up * 0.45f) - eye;
            float proj = SVector3.Dot(toEnt, rayDir);
            if (proj > 0.0f && proj < maxDist)
            {
                float perpSq = toEnt.LengthSquared() - (proj * proj);
                if (perpSq <= 0.85f * 0.85f)
                {
                    maxDist = proj;
                }
            }
        }

        int bestSlot = -1;
        float bestRayDist = maxDist;
        SVector3 bestHitPos = default;

        for (int i = 0; i < _radialActiveFloraCount; i++)
        {
            ref readonly RadialFloraHarvestSlot slot = ref _radialFloraSlots[i];
            if (slot.State != RadialFloraHarvestState.Intact) continue;

            float cullR = RadialFloraStrikeReachMeters + slot.TrunkHeight + slot.CanopyRadius + 2.0f;
            if (SVector3.DistanceSquared(slot.RootPos, eye) > cullR * cullR) continue;

            bool hit = false;
            float tHit = bestRayDist;
            SVector3 hitPos = slot.RootPos;

            if (slot.Archetype is RadialFloraArchetype.MegafaunaHomeTree or RadialFloraArchetype.SpiralJunglePalm or RadialFloraArchetype.AlpineConiferPine or RadialFloraArchetype.GiantRedwoodSpire or RadialFloraArchetype.MesaSaguaroCactus or RadialFloraArchetype.VolcanicBasaltVent or RadialFloraArchetype.AmethystCrystalSpire)
            {
                float testHeight = MathF.Min(slot.TrunkHeight, 9.0f);
                float trunkHitR = MathF.Max(0.45f, slot.TrunkRadius * 1.45f);
                hit = RayIntersectsSegmentSphere(eye, rayDir, bestRayDist, slot.RootPos, slot.RootPos + (slot.UpDir * testHeight), trunkHitR, out tHit, out hitPos);
            }
            else if (slot.Archetype == RadialFloraArchetype.BioluminescentMushroom)
            {
                SVector3 capPos = slot.RootPos + (slot.UpDir * (slot.TrunkHeight * 0.96f));
                float capR = MathF.Max(0.65f, slot.CanopyRadius * 1.15f);
                bool hitCap = RayIntersectsSphere(eye, rayDir, bestRayDist, capPos, capR, out float tCap, out SVector3 pCap);
                bool hitStem = RayIntersectsSegmentSphere(eye, rayDir, bestRayDist, slot.RootPos, capPos, MathF.Max(0.32f, slot.TrunkRadius * 1.35f), out float tStem, out SVector3 pStem);
                if (hitCap && (!hitStem || tCap <= tStem))
                {
                    hit = true;
                    tHit = tCap;
                    hitPos = pCap;
                }
                else if (hitStem)
                {
                    hit = true;
                    tHit = tStem;
                    hitPos = pStem;
                }
            }
            else
            {
                SVector3 fernCenter = slot.RootPos + (slot.UpDir * 0.55f);
                float fernR = MathF.Max(0.95f, slot.CanopyRadius * 0.95f);
                hit = RayIntersectsSphere(eye, rayDir, bestRayDist, fernCenter, fernR, out tHit, out hitPos);
            }

            if (hit && tHit < bestRayDist)
            {
                bestRayDist = tHit;
                bestSlot = i;
                bestHitPos = hitPos;
            }
        }

        if (bestSlot < 0) return false;

        blockVoxelAndEntityStrike = true;
        ref RadialFloraHarvestSlot target = ref _radialFloraSlots[bestSlot];
        StrikerGeometry striker = _radialHollowLoop.PlayerStriker;
        bool isTree = target.Archetype is RadialFloraArchetype.MegafaunaHomeTree or RadialFloraArchetype.SpiralJunglePalm or RadialFloraArchetype.AlpineConiferPine or RadialFloraArchetype.GiantRedwoodSpire;

        if (isTree)
        {
            MaterialId woodMat = target.Archetype switch
            {
                RadialFloraArchetype.AlpineConiferPine => MaterialId.WoodPine,
                RadialFloraArchetype.GiantRedwoodSpire => MaterialId.WoodRedwood,
                _ => MaterialId.WoodOak
            };
            RawMaterialProperties woodProps = MaterialRegistry.GetProperties(woodMat);
            float woodShearKpa = MathF.Max(2500.0f, woodProps.ShearFracture);
            float impactStressKpa = (striker.Momentum / (0.004f * MathF.Max(1e-6f, striker.ContactAreaM2))) * 0.001f;
            float chopPower = (impactStressKpa / woodShearKpa) * (0.45f + 0.55f * striker.SharpnessRatio) * (0.65f + (striker.KineticEnergyJoules / 180.0f));
            float trunkResistance = MathF.Max(0.65f, target.TrunkRadius * 1.65f);
            float damage01 = Math.Clamp(chopPower / trunkResistance, 0.28f, 1.0f);

            SVector3 trunkUp = target.UpDir.LengthSquared() > 1e-6f
                ? SVector3.Normalize(target.UpDir)
                : SVector3.UnitY;
            float hitHeightMeters = MathF.Max(0.0f, SVector3.Dot(bestHitPos - target.RootPos, trunkUp));
            float heightNorm = target.TrunkHeight > 1e-4f
                ? Math.Clamp(hitHeightMeters / target.TrunkHeight, 0.0f, 1.0f)
                : 0.10f;

            float prevIntegrity = target.Integrity01;
            bool snappedByEngine;
            float snapHeightMeters;
            if (CarveAndSnapRadialTreeOnWorker(
                bestSlot,
                heightNorm,
                damage01,
                woodMat,
                rayDir,
                out float remainingSegFrac01,
                out snappedByEngine,
                out snapHeightMeters))
            {
                target.Integrity01 = snappedByEngine ? 0.0f : remainingSegFrac01;
            }
            else
            {
                target.Integrity01 = MathF.Max(0.0f, target.Integrity01 - damage01);
                snappedByEngine = target.Integrity01 <= 0.0f;
                snapHeightMeters = hitHeightMeters;
            }

            float integrityDrop = MathF.Max(0.0f, prevIntegrity - target.Integrity01);
            if (integrityDrop > 0.0f)
            {
                int brokenBranches = snappedByEngine
                    ? Math.Max(3, (int)MathF.Ceiling(integrityDrop * 8.0f))
                    : Math.Max(1, (int)MathF.Round(integrityDrop * 4.0f));
                NotifyRadialTreeBranchStrikeOnWorker(bestSlot, brokenBranches);
            }
            _causalFluxBus.Emit(CausalFluxQuantum.Create(
                bestHitPos, 1.05f, 24.0f, microTick, CausalFluxKind.KineticShockwave, sourcePillarId: 2));

            if (!snappedByEngine)
            {
                _radialFloraFeedbackQueue.Enqueue(new RadialFloraFeedbackEvent(
                    IsTree: true,
                    IsComplete: false,
                    Archetype: target.Archetype,
                    RemainingIntegrity01: target.Integrity01,
                    BackpackItemsAdded: 0,
                    StockpileUnitsAdded: 0,
                    BackpackCount: _heroBackpack?.ItemCount ?? 0,
                    BackpackCapacity: _heroBackpack?.Capacity ?? 0,
                    WorldPos: new GVector3(bestHitPos.X, bestHitPos.Y, bestHitPos.Z),
                    AccentColor: new GColor(0.76f, 0.54f, 0.28f),
                    ItemSummary: string.Empty));
                return true;
            }

            target.State = RadialFloraHarvestState.Felled;
            target.FallProgress01 = 0.0f;
            target.SnapHeightMeters = MathF.Max(0.0f, snapHeightMeters);
            SVector3 horizStrike = rayDir - (target.UpDir * SVector3.Dot(rayDir, target.UpDir));
            if (horizStrike.LengthSquared() < 1e-5f) horizStrike = playerBody.Forward;
            SVector3 axis = SVector3.Cross(target.UpDir, horizStrike);
            target.FallAxis = axis.LengthSquared() > 1e-5f ? SVector3.Normalize(axis) : SVector3.UnitX;

            int logCount = target.Archetype switch
            {
                RadialFloraArchetype.GiantRedwoodSpire => 3,
                RadialFloraArchetype.MegafaunaHomeTree => 2,
                _ => 1
            };
            int backpackAdded = 0;
            int stockpileAdded = 0;
            for (int l = 0; l < logCount; l++)
            {
                DepositRadialResourceDrop(SimItemArchetypeId.TimberWoodLog, MaterialId.WoodOak, ref backpackAdded, ref stockpileAdded);
            }
            ServiceHeroInventoryOnWorker();

            _radialFloraVisualUpdates.Enqueue(bestSlot);
            _radialFloraFeedbackQueue.Enqueue(new RadialFloraFeedbackEvent(
                IsTree: true,
                IsComplete: true,
                Archetype: target.Archetype,
                RemainingIntegrity01: 0.0f,
                BackpackItemsAdded: backpackAdded,
                StockpileUnitsAdded: stockpileAdded,
                BackpackCount: _heroBackpack?.ItemCount ?? 0,
                BackpackCapacity: _heroBackpack?.Capacity ?? 0,
                WorldPos: new GVector3(bestHitPos.X, bestHitPos.Y, bestHitPos.Z),
                AccentColor: target.BaseTint,
                ItemSummary: $"{logCount}x TimberWoodLog"));
            return true;
        }
        else
        {
            target.Integrity01 = 0.0f;
            target.State = RadialFloraHarvestState.Harvested;
            _causalFluxBus.Emit(CausalFluxQuantum.Create(
                bestHitPos, 0.75f, 16.0f, microTick, CausalFluxKind.KineticShockwave, sourcePillarId: 2));

            int backpackAdded = 0;
            int stockpileAdded = 0;
            string itemSummary;

            if (target.Archetype == RadialFloraArchetype.BioluminescentMushroom)
            {
                DepositRadialResourceDrop(SimItemArchetypeId.BioluminescentSporePod, MaterialId.FloraSporeCap, ref backpackAdded, ref stockpileAdded);
                if (target.TrunkHeight >= 4.2f || target.ColorHue01 > 0.75f)
                {
                    DepositRadialResourceDrop(SimItemArchetypeId.PlumpHelmetMushroom, MaterialId.FloraPlumpHelmet, ref backpackAdded, ref stockpileAdded);
                    itemSummary = "BioluminescentSporePod + PlumpHelmetMushroom";
                }
                else
                {
                    itemSummary = "BioluminescentSporePod";
                }
            }
            else if (target.Archetype == RadialFloraArchetype.AmethystCrystalSpire)
            {
                DepositRadialResourceDrop(SimItemArchetypeId.RoughGemstone, MaterialId.GemAmethyst, ref backpackAdded, ref stockpileAdded);
                itemSummary = "RoughGemstone (Amethyst)";
            }
            else if (target.Archetype == RadialFloraArchetype.VolcanicBasaltVent)
            {
                DepositRadialResourceDrop(SimItemArchetypeId.LimestoneVoxelBlock, MaterialId.RockBasalt, ref backpackAdded, ref stockpileAdded);
                itemSummary = "RockBasalt";
            }
            else if (target.Archetype == RadialFloraArchetype.MesaSaguaroCactus)
            {
                DepositRadialResourceDrop(SimItemArchetypeId.WildHealrootSpecimen, MaterialId.FloraPlumpHelmet, ref backpackAdded, ref stockpileAdded);
                itemSummary = "WildHealrootSpecimen";
            }
            else
            {
                DepositRadialResourceDrop(SimItemArchetypeId.BioluminescentSporePod, MaterialId.FloraSporeCap, ref backpackAdded, ref stockpileAdded);
                if (target.Bioluminescence01 >= 0.55f)
                {
                    DepositRadialResourceDrop(SimItemArchetypeId.WildHealrootSpecimen, MaterialId.FloraPlumpHelmet, ref backpackAdded, ref stockpileAdded);
                    itemSummary = "BioluminescentSporePod + WildHealrootSpecimen";
                }
                else
                {
                    itemSummary = "BioluminescentSporePod";
                }
            }

            ServiceHeroInventoryOnWorker();
            _radialFloraVisualUpdates.Enqueue(bestSlot);
            _radialFloraFeedbackQueue.Enqueue(new RadialFloraFeedbackEvent(
                IsTree: false,
                IsComplete: true,
                Archetype: target.Archetype,
                RemainingIntegrity01: 0.0f,
                BackpackItemsAdded: backpackAdded,
                StockpileUnitsAdded: stockpileAdded,
                BackpackCount: _heroBackpack?.ItemCount ?? 0,
                BackpackCapacity: _heroBackpack?.Capacity ?? 0,
                WorldPos: new GVector3(bestHitPos.X, bestHitPos.Y, bestHitPos.Z),
                AccentColor: target.BaseTint,
                ItemSummary: itemSummary));
            return true;
        }
    }

    private void DepositRadialResourceDrop(
        SimItemArchetypeId archetype,
        MaterialId fallbackMaterial,
        ref int backpackAdded,
        ref int stockpileAdded)
    {
        var item = SimItemOwnershipEngine.CreateInstance(archetype, quality: SimItemQuality.Standard);
        if (_heroBackpack != null && _heroBackpack.TryInsertItem(ref item, out _))
        {
            backpackAdded++;
        }
        else
        {
            _constructionStockpile.Deposit(fallbackMaterial, 1);
            stockpileAdded++;
        }
    }

    private static bool RayIntersectsSphere(
        SVector3 origin,
        SVector3 dir,
        float maxDist,
        SVector3 center,
        float radius,
        out float tHit,
        out SVector3 hitPos)
    {
        tHit = maxDist;
        hitPos = center;
        SVector3 oc = origin - center;
        float b = SVector3.Dot(oc, dir);
        float c = SVector3.Dot(oc, oc) - (radius * radius);
        if (c <= 0.0f)
        {
            tHit = 0.0f;
            hitPos = origin;
            return true;
        }
        float disc = (b * b) - c;
        if (disc < 0.0f) return false;
        float t = -b - MathF.Sqrt(disc);
        if (t < 0.0f || t > maxDist) return false;
        tHit = t;
        hitPos = origin + (dir * t);
        return true;
    }

    private static bool RayIntersectsSegmentSphere(
        SVector3 rayOrigin,
        SVector3 rayDir,
        float maxDist,
        SVector3 segA,
        SVector3 segB,
        float radius,
        out float tHit,
        out SVector3 hitPos)
    {
        tHit = maxDist;
        hitPos = segA;

        SVector3 u = rayDir * maxDist;
        SVector3 v = segB - segA;
        SVector3 w = rayOrigin - segA;

        float a = SVector3.Dot(u, u);
        float b = SVector3.Dot(u, v);
        float c = SVector3.Dot(v, v);
        float d = SVector3.Dot(u, w);
        float e = SVector3.Dot(v, w);
        float denom = (a * c) - (b * b);

        float sN, sD = denom;
        float tN, tD = denom;

        if (denom < 1e-6f)
        {
            sN = 0.0f;
            sD = 1.0f;
            tN = e;
            tD = c;
        }
        else
        {
            sN = (b * e) - (c * d);
            tN = (a * e) - (b * d);
            if (sN < 0.0f)
            {
                sN = 0.0f;
                tN = e;
                tD = c;
            }
            else if (sN > sD)
            {
                sN = sD;
                tN = e + b;
                tD = c;
            }
        }

        if (tN < 0.0f)
        {
            tN = 0.0f;
            if (-d < 0.0f) sN = 0.0f;
            else if (-d > a) sN = sD;
            else { sN = -d; sD = a; }
        }
        else if (tN > tD)
        {
            tN = tD;
            if ((-d + b) < 0.0f) sN = 0.0f;
            else if ((-d + b) > a) sN = sD;
            else { sN = -d + b; sD = a; }
        }

        float sc = MathF.Abs(sN) < 1e-6f ? 0.0f : sN / sD;
        float tc = MathF.Abs(tN) < 1e-6f ? 0.0f : tN / tD;

        SVector3 closestRay = rayOrigin + (u * sc);
        SVector3 closestSeg = segA + (v * tc);
        if (SVector3.DistanceSquared(closestRay, closestSeg) > radius * radius)
        {
            return false;
        }

        tHit = sc * maxDist;
        hitPos = closestSeg;
        return tHit <= maxDist;
    }

    /// <summary>
    /// Simulation worker (under <c>_radialHollowLock</c>): revalidates active flora slots near a voxel edit or
    /// newly carved chunk and fells/uproots any tree, mushroom, fern, cactus, vent, or crystal whose support ground became Air.
    /// Allocates 0 bytes.
    /// </summary>
    private void RevalidateRadialFloraGroundOnWorkerUnsafe(SVector3 mutationPos)
    {
        if (!_radialFloraTrackingReady || _radialHollowLoop == null || _radialActiveFloraCount <= 0) return;
        Chimera.Core.Voxels.VoxelWorld world = _radialHollowLoop.World;
        const float maxCheckRadiusSq = 64.0f * 64.0f;

        for (int i = 0; i < _radialActiveFloraCount; i++)
        {
            ref RadialFloraHarvestSlot slot = ref _radialFloraSlots[i];
            if (slot.State != RadialFloraHarvestState.Intact) continue;
            if (SVector3.DistanceSquared(slot.RootPos, mutationPos) > maxCheckRadiusSq) continue;
            if (HasRadialVoxelGroundSupport(world, in _radialHollowConfig, slot.RootPos, slot.UpDir)) continue;

            bool isTree = slot.Archetype is RadialFloraArchetype.MegafaunaHomeTree
                or RadialFloraArchetype.SpiralJunglePalm
                or RadialFloraArchetype.AlpineConiferPine
                or RadialFloraArchetype.GiantRedwoodSpire;

            if (isTree)
            {
                slot.Integrity01 = 0.0f;
                slot.State = RadialFloraHarvestState.Felled;
                slot.FallProgress01 = 0.0f;
                slot.SnapHeightMeters = 0.0f;
                SVector3 refAxis = MathF.Abs(slot.UpDir.Y) < 0.9f ? SVector3.UnitY : SVector3.UnitX;
                SVector3 axis = SVector3.Cross(slot.UpDir, refAxis);
                slot.FallAxis = axis.LengthSquared() > 1e-5f ? SVector3.Normalize(axis) : SVector3.UnitX;
            }
            else
            {
                // Integrity01 < 0f marks ground-loss uproot so visual handler clears all parts with zero floating stub.
                slot.Integrity01 = -1.0f;
                slot.State = RadialFloraHarvestState.Harvested;
            }

            _radialFloraVisualUpdates.Enqueue(i);
        }
    }

    /// <summary>
    /// Simulation worker (under <c>_radialHollowLock</c>): fells/collapses an intact radial tree slot
    /// at the exact <paramref name="snapHeightMeters"/> drained from <see cref="TreeGrowthAndPhenologyEngine.DrainSnapEvents"/>.
    /// Allocates 0 bytes.
    /// </summary>
    private void FellRadialTreeAtSnapHeightOnWorkerUnsafe(int slotIdx, float snapHeightMeters, SVector3 fallDirection)
    {
        if (!_radialFloraTrackingReady || (uint)slotIdx >= (uint)_radialActiveFloraCount) return;

        ref RadialFloraHarvestSlot slot = ref _radialFloraSlots[slotIdx];
        if (slot.State != RadialFloraHarvestState.Intact) return;

        slot.Integrity01 = 0.0f;
        slot.State = RadialFloraHarvestState.Felled;
        slot.FallProgress01 = 0.0f;
        slot.SnapHeightMeters = MathF.Max(0.0f, snapHeightMeters);

        SVector3 upDir = slot.UpDir.LengthSquared() > 1e-6f ? SVector3.Normalize(slot.UpDir) : SVector3.UnitY;
        SVector3 horizDir = fallDirection - (upDir * SVector3.Dot(fallDirection, upDir));
        if (horizDir.LengthSquared() < 1e-5f)
        {
            horizDir = MathF.Abs(upDir.Y) < 0.9f ? SVector3.UnitY : SVector3.UnitX;
        }
        SVector3 axis = SVector3.Cross(upDir, horizDir);
        slot.FallAxis = axis.LengthSquared() > 1e-5f ? SVector3.Normalize(axis) : SVector3.UnitX;

        _radialFloraVisualUpdates.Enqueue(slotIdx);
    }

    /// <summary>
    /// Main-thread frame hook: applies felled tree topple animations, harvested flora MultiMesh states,
    /// bioluminescent spore / wood-chip harvest bursts, and HUD/chat/audio feedback.
    /// </summary>
    private void UpdateRadialFloraHarvestVisuals()
    {
        if (!_radialFloraTrackingReady) return;

        if (!_radialHarvestBurstInitialized)
        {
            EnsureRadialHarvestBurstMultiMesh();
        }

        long curMutationEpoch = System.Threading.Interlocked.Read(ref _radialVoxelMutationEpoch);
        if (curMutationEpoch != _lastFloraClusterGroundCheckEpoch)
        {
            _lastFloraClusterGroundCheckEpoch = curMutationEpoch;
            RevalidateRadialFloraClustersOnMainUnsafe(_lastRadialMutationPos);
        }

        ulong nowMs = Time.GetTicksMsec();
        float dt = _radialLastBurstFrameMsec == 0 ? 0.016f : Math.Clamp((nowMs - _radialLastBurstFrameMsec) * 0.001f, 0.001f, 0.05f);
        _radialLastBurstFrameMsec = nowMs;

        if (_radialFloraVisualUpdates.IsEmpty &&
            _radialActiveFallingCount == 0 &&
            _radialFloraFeedbackQueue.IsEmpty &&
            !_radialHarvestBurstHasActive)
        {
            return;
        }

        long startTicks = System.Diagnostics.Stopwatch.GetTimestamp();
        long budgetTicks = (long)(0.40 * System.Diagnostics.Stopwatch.Frequency / 1000.0);
        int processedVisuals = 0;
        while (processedVisuals < 16 && _radialFloraVisualUpdates.TryDequeue(out int slotIdx))
        {
            processedVisuals++;
            if ((uint)slotIdx >= (uint)_radialActiveFloraCount) continue;
            ref RadialFloraHarvestSlot slot = ref _radialFloraSlots[slotIdx];
            if (slot.State == RadialFloraHarvestState.Felled)
            {
                if (_radialActiveFallingCount < _radialActiveFallingSlots.Length)
                {
                    _radialActiveFallingSlots[_radialActiveFallingCount++] = slotIdx;
                }
                HideFelledTreeFoliage(in slot);
                _floraFxDirty = true;
            }
            else if (slot.State == RadialFloraHarvestState.Harvested)
            {
                if (slot.Integrity01 < 0.0f)
                {
                    ClearUprootedFloraVisual(in slot);
                }
                else
                {
                    ApplyHarvestedFloraVisual(in slot);
                }
                _floraFxDirty = true;
                _mushroomLightPoolDirty = true;
                _selfLightPoolDirty = true;
                _reflectionProbesDirty = true;
                _amethystMistDirty = true;
            }
            if ((System.Diagnostics.Stopwatch.GetTimestamp() - startTicks) >= budgetTicks) break;
        }

        // Step active felled tree falling animations
        for (int i = _radialActiveFallingCount - 1; i >= 0; i--)
        {
            int slotIdx = _radialActiveFallingSlots[i];
            ref RadialFloraHarvestSlot slot = ref _radialFloraSlots[slotIdx];
            slot.FallProgress01 = MathF.Min(1.0f, slot.FallProgress01 + (dt * 1.55f));
            float ease = slot.FallProgress01 * slot.FallProgress01;
            float angle = ease * 1.46f; // ~83.6 degrees onto radial terrain surface

            GVector3 axis = new(slot.FallAxis.X, slot.FallAxis.Y, slot.FallAxis.Z);
            if (axis.LengthSquared() < 1e-6f) axis = GVector3.Right;
            axis = axis.Normalized();

            int trunkLayer = slot.Archetype == RadialFloraArchetype.SpiralJunglePalm
                ? FloraLayerPalmTrunk
                : FloraLayerTreeTrunk;
            MultiMesh? trunkMm = GetRadialClusterMultiMesh(trunkLayer, slot.ClusterIdx)
                ?? (trunkLayer == FloraLayerPalmTrunk ? _radialPalmTrunkMultiMesh : _radialTreeTrunkMultiMesh);
            if (slot.TrunkSlot >= 0 && trunkMm != null && (uint)slot.TrunkSlot < (uint)trunkMm.InstanceCount)
            {
                float trunkH = MathF.Max(0.5f, slot.TrunkHeight);
                float snapH = Math.Clamp(slot.SnapHeightMeters, 0.0f, trunkH * 0.92f);
                float upperScaleY = MathF.Max(0.18f, 1.0f - (snapH / trunkH));

                Basis rot = new(axis, angle);
                Basis felledBasis = rot * slot.BaseTrunkTransform.Basis.ScaledLocal(new GVector3(1.0f, upperScaleY, 1.0f));
                GVector3 root = slot.BaseTrunkTransform.Origin;
                GVector3 up = new(slot.UpDir.X, slot.UpDir.Y, slot.UpDir.Z);
                GVector3 settledOrigin = root + (up * ((snapH * (1.0f - (0.85f * ease))) + (0.22f * ease)));
                Transform3D felledXf = new(felledBasis, settledOrigin);
                trunkMm.SetInstanceTransform(slot.TrunkSlot, felledXf);
                SyncLiveClusterTransform(trunkLayer, slot.ClusterIdx, slot.TrunkSlot, in felledXf);
            }

            if (slot.FallProgress01 >= 1.0f)
            {
                _radialActiveFallingSlots[i] = _radialActiveFallingSlots[_radialActiveFallingCount - 1];
                _radialActiveFallingCount--;
            }
        }

        // Drain worker harvest/chop feedback queue (budget-capped)
        int processedFeedback = 0;
        while (processedFeedback < 8 && _radialFloraFeedbackQueue.TryDequeue(out RadialFloraFeedbackEvent ev))
        {
            processedFeedback++;
            SpawnRadialHarvestBurst(ev.WorldPos, ev.AccentColor, ev.IsTree ? 6 : 8);
            _placementAudioPlayer?.Play();

            if (ev.IsTree && !ev.IsComplete)
            {
                _lastMiningFeedback = $"[RADIAL TREE] Chopped trunk ({ev.RemainingIntegrity01 * 100.0f:F0}% standing)!";
            }
            else if (ev.IsTree)
            {
                string dropLoc = ev.StockpileUnitsAdded > 0
                    ? $"Backpack +{ev.BackpackItemsAdded}, Stockpile +{ev.StockpileUnitsAdded} WoodOak"
                    : $"Backpack ({ev.BackpackCount}/{ev.BackpackCapacity}) +{ev.BackpackItemsAdded}";
                _lastMiningFeedback = $"[RADIAL TREE] Felled {ev.Archetype}! Dropped {ev.ItemSummary} -> {dropLoc}.";
                _commandChat?.AddLogMessage($"[color=#aed581]🪓 Tree Felled![/color] {ev.ItemSummary} -> {dropLoc}.");
            }
            else
            {
                string poleTag = ev.AccentColor.R > 0.45f ? "Amethyst" : (ev.AccentColor.B > 0.65f ? "Teal-Cobalt" : "Emerald");
                string dropLoc = ev.StockpileUnitsAdded > 0
                    ? $"Backpack +{ev.BackpackItemsAdded}, Stockpile +{ev.StockpileUnitsAdded} FloraSporeCap"
                    : $"Backpack ({ev.BackpackCount}/{ev.BackpackCapacity}) +{ev.BackpackItemsAdded}";
                _lastMiningFeedback = $"[BIO FLORA] Harvested {poleTag} {ev.Archetype}: {ev.ItemSummary} -> {dropLoc}.";
                _commandChat?.AddLogMessage($"[color=#ce93d8]✨ Bioluminescent Harvest![/color] {poleTag} {ev.ItemSummary} -> {dropLoc}.");
            }
        }

        UpdateRadialHarvestBurstParticles(dt);
    }

    private void SyncLiveClusterTransform(int layerIdx, byte clusterIdx, int instanceIdx, in Transform3D xf)
    {
        if ((uint)layerIdx >= (uint)RadialFloraClusterLayerCount || (uint)clusterIdx >= (uint)RadialFloraClusterCount) return;
        RadialClusteredFloraLayer? layer = _radialFloraLayers[layerIdx];
        if (layer == null) return;
        RadialClusterUploadBatch batch = layer.LiveBatch;
        if ((uint)instanceIdx >= (uint)batch.Counts[clusterIdx]) return;
        int stride = layer.UseCustomData ? 20 : 16;
        int off = batch.Offsets[clusterIdx] + (instanceIdx * stride);
        if (off + 12 > batch.Data.Length) return;

        GVector3 r0 = xf.Basis.Row0;
        GVector3 r1 = xf.Basis.Row1;
        GVector3 r2 = xf.Basis.Row2;
        batch.Data[off + 0] = r0.X; batch.Data[off + 1] = r0.Y; batch.Data[off + 2] = r0.Z; batch.Data[off + 3] = xf.Origin.X;
        batch.Data[off + 4] = r1.X; batch.Data[off + 5] = r1.Y; batch.Data[off + 6] = r1.Z; batch.Data[off + 7] = xf.Origin.Y;
        batch.Data[off + 8] = r2.X; batch.Data[off + 9] = r2.Y; batch.Data[off + 10] = r2.Z; batch.Data[off + 11] = xf.Origin.Z;
    }

    private void TuckAssociatedUnderstoryNearSlot(in RadialFloraHarvestSlot slot)
    {
        GVector3 rootPos = new(slot.RootPos.X, slot.RootPos.Y, slot.RootPos.Z);
        GVector3 upDir = new(slot.UpDir.X, slot.UpDir.Y, slot.UpDir.Z);
        upDir = upDir.LengthSquared() > 1e-6f ? upDir.Normalized() : GVector3.Up;

        GVector3 tuckedPos = rootPos - (upDir * 2.0f);
        Transform3D tuckedXf = new(Basis.FromScale(new GVector3(0.01f, 0.01f, 0.01f)), tuckedPos);

        float lateralR = MathF.Max(3.0f, (slot.CanopyRadius * 1.45f) + 1.25f);
        float lateralRSq = lateralR * lateralR;
        float minAxial = -3.0f;
        float maxAxial = MathF.Max(3.5f, slot.TrunkHeight + 2.0f);
        float maxCheckRadius = MathF.Sqrt(lateralRSq + (maxAxial * maxAxial));

        ReadOnlySpan<int> understoryLayers = stackalloc int[]
        {
            FloraLayerRootMound,
            FloraLayerSmallMushroom,
            FloraLayerDropPod
        };

        for (int li = 0; li < understoryLayers.Length; li++)
        {
            int layerIdx = understoryLayers[li];
            RadialClusteredFloraLayer? layer = _radialFloraLayers[layerIdx];
            if (layer == null) continue;
            RadialClusterUploadBatch batch = layer.LiveBatch;
            int stride = layer.UseCustomData ? 20 : 16;

            for (int cIdx = 0; cIdx < RadialFloraClusterCount; cIdx++)
            {
                int count = batch.Counts[cIdx];
                if (count <= 0) continue;
                if (cIdx != slot.ClusterIdx)
                {
                    float clusterReach = batch.Radii[cIdx] + maxCheckRadius;
                    if (SVector3.DistanceSquared(batch.Centers[cIdx], slot.RootPos) > clusterReach * clusterReach) continue;
                }

                MultiMesh? mm = layer.MultiMeshes[cIdx];
                int baseOff = batch.Offsets[cIdx];
                for (int instIdx = 0; instIdx < count; instIdx++)
                {
                    int off = baseOff + (instIdx * stride);
                    if (off + stride > batch.Data.Length) break;

                    float row0LenSq = (batch.Data[off + 0] * batch.Data[off + 0]) +
                                      (batch.Data[off + 1] * batch.Data[off + 1]) +
                                      (batch.Data[off + 2] * batch.Data[off + 2]);
                    float row1LenSq = (batch.Data[off + 4] * batch.Data[off + 4]) +
                                      (batch.Data[off + 5] * batch.Data[off + 5]) +
                                      (batch.Data[off + 6] * batch.Data[off + 6]);
                    if (row0LenSq <= 0.0005f && row1LenSq <= 0.0005f) continue;

                    GVector3 instPos = new(batch.Data[off + 3], batch.Data[off + 7], batch.Data[off + 11]);
                    GVector3 delta = instPos - rootPos;
                    float axial = delta.Dot(upDir);
                    if (axial < minAxial || axial > maxAxial) continue;

                    float radialSq = (delta - (upDir * axial)).LengthSquared();
                    if (radialSq > lateralRSq) continue;

                    batch.Data[off + 0] = 0.01f; batch.Data[off + 1] = 0.0f;  batch.Data[off + 2] = 0.0f;  batch.Data[off + 3] = tuckedPos.X;
                    batch.Data[off + 4] = 0.0f;  batch.Data[off + 5] = 0.01f; batch.Data[off + 6] = 0.0f;  batch.Data[off + 7] = tuckedPos.Y;
                    batch.Data[off + 8] = 0.0f;  batch.Data[off + 9] = 0.0f;  batch.Data[off + 10] = 0.01f; batch.Data[off + 11] = tuckedPos.Z;
                    if (mm != null && (uint)instIdx < (uint)mm.InstanceCount)
                    {
                        mm.SetInstanceTransform(instIdx, tuckedXf);
                    }
                }
            }
        }
    }

    private void HideFelledTreeFoliage(in RadialFloraHarvestSlot slot)
    {
        // Keep strictly positive tiny scale (0.01f) buried at root so MultiMesh Basis.Determinant() remains > 0.0f.
        GVector3 tuckedPos = new GVector3(slot.RootPos.X, slot.RootPos.Y, slot.RootPos.Z) - new GVector3(slot.UpDir.X, slot.UpDir.Y, slot.UpDir.Z) * 0.8f;
        Basis tinyBasis = Basis.FromScale(new GVector3(0.01f, 0.01f, 0.01f));
        Transform3D tuckedXf = new(tinyBasis, tuckedPos);

        MultiMesh? canopyMm = GetRadialClusterMultiMesh(FloraLayerTreeCanopy, slot.ClusterIdx) ?? _radialTreeCanopyMultiMesh;
        if (canopyMm != null)
        {
            for (int c = 0; c < slot.CanopyCount; c++)
            {
                int idx = slot.CanopyStartSlot + c;
                if ((uint)idx < (uint)canopyMm.InstanceCount)
                {
                    canopyMm.SetInstanceTransform(idx, tuckedXf);
                    SyncLiveClusterTransform(FloraLayerTreeCanopy, slot.ClusterIdx, idx, in tuckedXf);
                }
            }
        }

        MultiMesh? vineMm = GetRadialClusterMultiMesh(FloraLayerHangingVine, slot.ClusterIdx) ?? _radialHangingVineMultiMesh;
        if (vineMm != null)
        {
            for (int v = 0; v < slot.VineCount; v++)
            {
                int idx = slot.VineStartSlot + v;
                if ((uint)idx < (uint)vineMm.InstanceCount)
                {
                    vineMm.SetInstanceTransform(idx, tuckedXf);
                    SyncLiveClusterTransform(FloraLayerHangingVine, slot.ClusterIdx, idx, in tuckedXf);
                }
            }
        }

        if (slot.SecondarySlot >= 0)
        {
            int secLayer = slot.Archetype switch
            {
                RadialFloraArchetype.AlpineConiferPine => FloraLayerPineCanopy,
                RadialFloraArchetype.GiantRedwoodSpire => FloraLayerRedwoodCrown,
                RadialFloraArchetype.SpiralJunglePalm => FloraLayerPalmTrunk,
                _ => -1
            };
            MultiMesh? crownMm = secLayer >= 0
                ? (GetRadialClusterMultiMesh(secLayer, slot.ClusterIdx) ?? secLayer switch
                {
                    FloraLayerPineCanopy => _radialPineCanopyMultiMesh,
                    FloraLayerRedwoodCrown => _radialRedwoodCrownMultiMesh,
                    FloraLayerPalmTrunk => _radialPalmTrunkMultiMesh,
                    _ => null
                })
                : null;
            if (crownMm != null && (uint)slot.SecondarySlot < (uint)crownMm.InstanceCount)
            {
                crownMm.SetInstanceTransform(slot.SecondarySlot, tuckedXf);
                SyncLiveClusterTransform(secLayer, slot.ClusterIdx, slot.SecondarySlot, in tuckedXf);
            }
        }
    }

    private void ApplyHarvestedFloraVisual(in RadialFloraHarvestSlot slot)
    {
        if (slot.Archetype == RadialFloraArchetype.BioluminescentMushroom)
        {
            MultiMesh? mushCapMm = GetRadialClusterMultiMesh(FloraLayerMushroomCap, slot.ClusterIdx) ?? _radialMushroomCapMultiMesh;
            if (slot.MushroomCapSlot >= 0 && mushCapMm != null && (uint)slot.MushroomCapSlot < (uint)mushCapMm.InstanceCount)
            {
                GVector3 tuckedPos = new GVector3(slot.RootPos.X, slot.RootPos.Y, slot.RootPos.Z) - new GVector3(slot.UpDir.X, slot.UpDir.Y, slot.UpDir.Z) * 0.5f;
                Transform3D capTuckedXf = new(Basis.FromScale(new GVector3(0.01f, 0.01f, 0.01f)), tuckedPos);
                mushCapMm.SetInstanceTransform(slot.MushroomCapSlot, capTuckedXf);
                SyncLiveClusterTransform(FloraLayerMushroomCap, slot.ClusterIdx, slot.MushroomCapSlot, in capTuckedXf);
            }
            MultiMesh? stemMm = GetRadialClusterMultiMesh(FloraLayerMushroomStem, slot.ClusterIdx) ?? _radialMushroomStemMultiMesh;
            if (slot.TrunkSlot >= 0 && stemMm != null && (uint)slot.TrunkSlot < (uint)stemMm.InstanceCount)
            {
                Basis stubBasis = slot.BaseTrunkTransform.Basis.ScaledLocal(new GVector3(0.82f, 0.24f, 0.82f));
                Transform3D stubXf = new(stubBasis, slot.BaseTrunkTransform.Origin);
                stemMm.SetInstanceTransform(slot.TrunkSlot, stubXf);
                SyncLiveClusterTransform(FloraLayerMushroomStem, slot.ClusterIdx, slot.TrunkSlot, in stubXf);
            }
        }
        else if (slot.SecondarySlot >= 0)
        {
            int targetLayer = slot.Archetype switch
            {
                RadialFloraArchetype.MesaSaguaroCactus => FloraLayerCactus,
                RadialFloraArchetype.VolcanicBasaltVent => FloraLayerBasaltVent,
                RadialFloraArchetype.AmethystCrystalSpire => FloraLayerCrystalSpire,
                _ => FloraLayerFern
            };
            MultiMesh? targetMm = GetRadialClusterMultiMesh(targetLayer, slot.ClusterIdx) ?? targetLayer switch
            {
                FloraLayerCactus => _radialCactusMultiMesh,
                FloraLayerBasaltVent => _radialBasaltVentMultiMesh,
                FloraLayerCrystalSpire => _radialCrystalSpireMultiMesh,
                _ => _radialFernMultiMesh
            };
            if (targetMm != null && (uint)slot.SecondarySlot < (uint)targetMm.InstanceCount)
            {
                Basis trimmedBasis = slot.BaseSecondaryTransform.Basis.ScaledLocal(new GVector3(0.28f, 0.22f, 0.28f));
                Transform3D trimmedXf = new(trimmedBasis, slot.BaseSecondaryTransform.Origin);
                targetMm.SetInstanceTransform(slot.SecondarySlot, trimmedXf);
                targetMm.SetInstanceColor(slot.SecondarySlot, slot.BaseTint * 0.45f);
                SyncLiveClusterTransform(targetLayer, slot.ClusterIdx, slot.SecondarySlot, in trimmedXf);
            }
        }

        TuckAssociatedUnderstoryNearSlot(in slot);
    }

    private void ClearUprootedFloraVisual(in RadialFloraHarvestSlot slot)
    {
        GVector3 tuckedPos = new GVector3(slot.RootPos.X, slot.RootPos.Y, slot.RootPos.Z) - new GVector3(slot.UpDir.X, slot.UpDir.Y, slot.UpDir.Z) * 2.0f;
        Transform3D tuckedXf = new(Basis.FromScale(new GVector3(0.01f, 0.01f, 0.01f)), tuckedPos);

        if (slot.Archetype == RadialFloraArchetype.BioluminescentMushroom)
        {
            MultiMesh? mushCapMm = GetRadialClusterMultiMesh(FloraLayerMushroomCap, slot.ClusterIdx) ?? _radialMushroomCapMultiMesh;
            if (slot.MushroomCapSlot >= 0 && mushCapMm != null && (uint)slot.MushroomCapSlot < (uint)mushCapMm.InstanceCount)
            {
                mushCapMm.SetInstanceTransform(slot.MushroomCapSlot, tuckedXf);
                SyncLiveClusterTransform(FloraLayerMushroomCap, slot.ClusterIdx, slot.MushroomCapSlot, in tuckedXf);
            }
            MultiMesh? stemMm = GetRadialClusterMultiMesh(FloraLayerMushroomStem, slot.ClusterIdx) ?? _radialMushroomStemMultiMesh;
            if (slot.TrunkSlot >= 0 && stemMm != null && (uint)slot.TrunkSlot < (uint)stemMm.InstanceCount)
            {
                stemMm.SetInstanceTransform(slot.TrunkSlot, tuckedXf);
                SyncLiveClusterTransform(FloraLayerMushroomStem, slot.ClusterIdx, slot.TrunkSlot, in tuckedXf);
            }
        }
        else if (slot.SecondarySlot >= 0)
        {
            int targetLayer = slot.Archetype switch
            {
                RadialFloraArchetype.MesaSaguaroCactus => FloraLayerCactus,
                RadialFloraArchetype.VolcanicBasaltVent => FloraLayerBasaltVent,
                RadialFloraArchetype.AmethystCrystalSpire => FloraLayerCrystalSpire,
                _ => FloraLayerFern
            };
            MultiMesh? targetMm = GetRadialClusterMultiMesh(targetLayer, slot.ClusterIdx) ?? targetLayer switch
            {
                FloraLayerCactus => _radialCactusMultiMesh,
                FloraLayerBasaltVent => _radialBasaltVentMultiMesh,
                FloraLayerCrystalSpire => _radialCrystalSpireMultiMesh,
                _ => _radialFernMultiMesh
            };
            if (targetMm != null && (uint)slot.SecondarySlot < (uint)targetMm.InstanceCount)
            {
                targetMm.SetInstanceTransform(slot.SecondarySlot, tuckedXf);
                SyncLiveClusterTransform(targetLayer, slot.ClusterIdx, slot.SecondarySlot, in tuckedXf);
            }
        }

        TuckAssociatedUnderstoryNearSlot(in slot);
    }

    private void RevalidateRadialFloraClustersOnMainUnsafe(SVector3 mutationPos)
    {
        Chimera.Core.Voxels.VoxelWorld? world = _radialHollowVoxelWorld ?? _radialHollowLoop?.World;
        if (world == null) return;

        SVector3 sphereCenter = _radialHollowConfig.SphereCenter;
        float innerR = _radialHollowConfig.InnerRadius;
        const float maxCheckDist = 64.0f;
        const float maxCheckDistSq = maxCheckDist * maxCheckDist;

        ReadOnlySpan<int> groundLayers = stackalloc int[]
        {
            FloraLayerTreeTrunk,
            FloraLayerPalmTrunk,
            FloraLayerTreeCanopy,
            FloraLayerMushroomCap,
            FloraLayerMushroomStem,
            FloraLayerFern,
            FloraLayerHangingVine,
            FloraLayerPineCanopy,
            FloraLayerRedwoodCrown,
            FloraLayerCactus,
            FloraLayerBasaltVent,
            FloraLayerCrystalSpire,
            FloraLayerAmethystGeode,
            FloraLayerSurfaceBoulder,
            FloraLayerRootMound,
            FloraLayerSmallCacti,
            FloraLayerSmallMushroom,
            FloraLayerDropPod
        };

        for (int li = 0; li < groundLayers.Length; li++)
        {
            int layerIdx = groundLayers[li];
            RadialClusteredFloraLayer? layer = _radialFloraLayers[layerIdx];
            if (layer == null) continue;
            RadialClusterUploadBatch batch = layer.LiveBatch;
            int stride = layer.UseCustomData ? 20 : 16;

            for (int cIdx = 0; cIdx < RadialFloraClusterCount; cIdx++)
            {
                int count = batch.Counts[cIdx];
                if (count <= 0) continue;

                float clusterReach = batch.Radii[cIdx] + maxCheckDist;
                if (SVector3.DistanceSquared(batch.Centers[cIdx], mutationPos) > clusterReach * clusterReach) continue;

                int baseOff = batch.Offsets[cIdx];
                bool clusterChanged = false;
                for (int instIdx = 0; instIdx < count; instIdx++)
                {
                    int off = baseOff + (instIdx * stride);
                    if (off + stride > batch.Data.Length) break;

                    // Skip already-tucked instances (basis row length ~ 0.01f regardless of orientation)
                    float row0LenSq = (batch.Data[off + 0] * batch.Data[off + 0]) +
                                      (batch.Data[off + 1] * batch.Data[off + 1]) +
                                      (batch.Data[off + 2] * batch.Data[off + 2]);
                    float row1LenSq = (batch.Data[off + 4] * batch.Data[off + 4]) +
                                      (batch.Data[off + 5] * batch.Data[off + 5]) +
                                      (batch.Data[off + 6] * batch.Data[off + 6]);
                    if (row0LenSq <= 0.0005f && row1LenSq <= 0.0005f)
                    {
                        continue;
                    }

                    SVector3 origin = new(batch.Data[off + 3], batch.Data[off + 7], batch.Data[off + 11]);
                    if (SVector3.DistanceSquared(origin, mutationPos) > maxCheckDistSq) continue;

                    SVector3 radialOff = origin - sphereCenter;
                    float rSq = radialOff.LengthSquared();
                    if (rSq < 1e-4f) continue;
                    float r = MathF.Sqrt(rSq);
                    SVector3 dir = radialOff / r;

                    // Project shell flora/boulders onto the local shell surface; skip planetoid boulders unless near surface
                    SVector3 checkPos = origin;
                    SVector3 checkUp = -dir;
                    if (r >= innerR - 100.0f)
                    {
                        float surfR = HollowSphereGenerator.EvaluateLocalInnerRadius(in _radialHollowConfig, dir);
                        checkPos = sphereCenter + (dir * surfR);
                    }

                    if (!HasRadialVoxelGroundSupport(world, in _radialHollowConfig, checkPos, checkUp))
                    {
                        SVector3 tucked = checkPos + (dir * 2.0f);
                        batch.Data[off + 0] = 0.01f; batch.Data[off + 1] = 0.0f;  batch.Data[off + 2] = 0.0f;  batch.Data[off + 3] = tucked.X;
                        batch.Data[off + 4] = 0.0f;  batch.Data[off + 5] = 0.01f; batch.Data[off + 6] = 0.0f;  batch.Data[off + 7] = tucked.Y;
                        batch.Data[off + 8] = 0.0f;  batch.Data[off + 9] = 0.0f;  batch.Data[off + 10] = 0.01f; batch.Data[off + 11] = tucked.Z;
                        clusterChanged = true;
                    }
                }

                if (clusterChanged)
                {
                    UploadFloraLayerCluster(layerIdx, cIdx);
                }
            }
        }
    }

    private void EnsureRadialHarvestBurstMultiMesh()
    {
        if (_radialHollowRoot == null || !IsInstanceValid(_radialHollowRoot)) return;
        if (_radialHarvestBurstInst != null && IsInstanceValid(_radialHarvestBurstInst)) return;

        var mat = new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = "shader_type spatial;\nrender_mode blend_mix, depth_draw_opaque, cull_back, unshaded;\nvoid fragment() { ALBEDO = COLOR.rgb; EMISSION = COLOR.rgb * 1.4; }"
            }
        };
        _radialHarvestBurstMultiMesh = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseColors = true,
            InstanceCount = RadialHarvestBurstMaxParticles,
            VisibleInstanceCount = RadialHarvestBurstMaxParticles,
            Mesh = BuildProceduralRadialHarvestShardCwMesh()
        };
        Basis tiny = Basis.FromScale(new GVector3(0.01f, 0.01f, 0.01f));
        for (int i = 0; i < RadialHarvestBurstMaxParticles; i++)
        {
            _radialHarvestBurstMultiMesh.SetInstanceTransform(i, new Transform3D(tiny, GVector3.Zero));
            _radialHarvestBurstMultiMesh.SetInstanceColor(i, Colors.White);
        }
        _radialHarvestBurstInst = new MultiMeshInstance3D
        {
            Name = "RadialFloraHarvestBurst",
            Multimesh = _radialHarvestBurstMultiMesh,
            MaterialOverride = mat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
        _radialHollowRoot.AddChild(_radialHarvestBurstInst);
        _radialHarvestBurstInitialized = true;
    }

    private void SpawnRadialHarvestBurst(GVector3 worldPos, GColor accentColor, int count)
    {
        GVector3 center = new(_radialHollowConfig.SphereCenter.X, _radialHollowConfig.SphereCenter.Y, _radialHollowConfig.SphereCenter.Z);
        GVector3 toCenter = center - worldPos;
        GVector3 up = toCenter.LengthSquared() > 1e-6f ? toCenter.Normalized() : GVector3.Up;
        GVector3 refAxis = MathF.Abs(up.Y) < 0.9f ? GVector3.Forward : GVector3.Right;
        GVector3 tangentA = refAxis.Cross(up).Normalized();
        GVector3 tangentB = up.Cross(tangentA).Normalized();

        for (int i = 0; i < count; i++)
        {
            int idx = _radialHarvestBurstCursor++ % RadialHarvestBurstMaxParticles;
            float angle = (MathF.PI * 2.0f * i / count) + (idx * 0.37f);
            GVector3 radial = (tangentA * MathF.Cos(angle)) + (tangentB * MathF.Sin(angle));
            GVector3 vel = (radial * (1.8f + (i % 3) * 0.65f)) + (up * (2.6f + (i % 2) * 0.85f));
            _radialHarvestBurstParticles[idx] = new RadialHarvestBurstParticle
            {
                Position = worldPos + (up * 0.3f),
                Velocity = vel,
                UpDir = up,
                Age = 0.0f,
                Lifetime = 0.65f + (i % 3) * 0.12f,
                BaseScale = 0.22f + (i % 2) * 0.08f,
                Color = accentColor,
                Active = true
            };
            _radialHarvestBurstHasActive = true;
        }
    }

    private void UpdateRadialHarvestBurstParticles(float dt)
    {
        if (!_radialHarvestBurstHasActive || _radialHarvestBurstMultiMesh == null) return;
        Basis tiny = Basis.FromScale(new GVector3(0.01f, 0.01f, 0.01f));
        bool anyActive = false;

        for (int i = 0; i < RadialHarvestBurstMaxParticles; i++)
        {
            ref RadialHarvestBurstParticle p = ref _radialHarvestBurstParticles[i];
            if (!p.Active) continue;

            p.Age += dt;
            if (p.Age >= p.Lifetime)
            {
                p.Active = false;
                _radialHarvestBurstMultiMesh.SetInstanceTransform(i, new Transform3D(tiny, GVector3.Zero));
                continue;
            }

            anyActive = true;
            p.Velocity -= p.UpDir * (7.2f * dt);
            p.Position += p.Velocity * dt;
            float lifeFrac = 1.0f - (p.Age / p.Lifetime);
            float scale = MathF.Max(0.02f, p.BaseScale * lifeFrac);
            Basis b = new Basis(GVector3.Up, p.Age * 5.0f + i).ScaledLocal(new GVector3(scale, scale, scale));
            _radialHarvestBurstMultiMesh.SetInstanceTransform(i, new Transform3D(b, p.Position));
            _radialHarvestBurstMultiMesh.SetInstanceColor(i, p.Color);
        }

        _radialHarvestBurstHasActive = anyActive;
    }

    private static ArrayMesh BuildProceduralRadialHarvestShardCwMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        GVector3 top = new(0.0f, 1.0f, 0.0f);
        GVector3 bot = new(0.0f, -1.0f, 0.0f);
        GVector3 px = new(0.72f, 0.0f, 0.0f);
        GVector3 nx = new(-0.72f, 0.0f, 0.0f);
        GVector3 pz = new(0.0f, 0.0f, 0.72f);
        GVector3 nz = new(0.0f, 0.0f, -0.72f);

        static void EmitOctaTri(SurfaceTool s, GVector3 a, GVector3 b, GVector3 c)
        {
            GVector3 outDir = (a + b + c) / 3.0f;
            GVector3 cross = (b - a).Cross(c - a);
            if (cross.LengthSquared() < 1e-10f) return;
            if (cross.Dot(outDir) > 0.0f) (b, c) = (c, b);
            GVector3 n = outDir.Normalized();
            s.SetNormal(n); s.AddVertex(a);
            s.SetNormal(n); s.AddVertex(b);
            s.SetNormal(n); s.AddVertex(c);
        }

        EmitOctaTri(st, top, px, nz);
        EmitOctaTri(st, top, nz, nx);
        EmitOctaTri(st, top, nx, pz);
        EmitOctaTri(st, top, pz, px);
        EmitOctaTri(st, bot, nz, px);
        EmitOctaTri(st, bot, nx, nz);
        EmitOctaTri(st, bot, pz, nx);
        EmitOctaTri(st, bot, px, pz);

        return st.Commit();
    }
}
