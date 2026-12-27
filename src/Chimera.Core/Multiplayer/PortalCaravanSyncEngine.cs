using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Chimera.Core.Common;
using Chimera.Core.Macro.History;
using Chimera.Core.Macro.Materials;

namespace Chimera.Core.Multiplayer;

/// <summary>
/// Lifecycle and validation status for deterministic cross-world portal caravan transfers.
/// </summary>
public enum CaravanSyncStatus : byte
{
    InLocalStockpile = 0,
    InTransit = 1,
    Settled = 2,
    RejectedDuplicate = 3,
    RejectedInsufficientBalance = 4,
    RejectedHashMismatch = 5,
    RejectedWrongDestination = 6,
    RejectedCapacityFull = 7,
}

/// <summary>
/// Unmanaged commodity entry in a local stockpile or cross-seed portal caravan manifest.
/// Mass is tracked explicitly in kilograms so cross-world conservation holds across splits/merges.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct PortalCaravanGoodEntry
{
    public MaterialId Material;
    private ushort _pad0;
    public int QuantityUnits;
    public float MassKg;

    public readonly float UnitMassKg => QuantityUnits > 0 ? MassKg / QuantityUnits : 0.0f;
}

/// <summary>
/// Unmanaged colonist roster record carried in a local world or cross-seed caravan manifest.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 8)]
public struct PortalCaravanColonistEntry
{
    public ulong ColonistId;
    public FixedString64 Name;
    public float BodyMassKg;
    public float Vitality01;
    public ulong LineageHash;
    public byte IsInTransit;
}

[InlineArray(PortalCaravanSyncEngine.MaxGoodsPerCaravan)]
public struct CaravanGoodsFixedBuffer
{
    private PortalCaravanGoodEntry _element0;
}

[InlineArray(PortalCaravanSyncEngine.MaxColonistsPerCaravan)]
public struct CaravanColonistsFixedBuffer
{
    private PortalCaravanColonistEntry _element0;
}

/// <summary>
/// Unmanaged, deterministic, hash-authenticated cross-world caravan transfer manifest.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 8)]
public struct PortalCaravanManifest
{
    public ulong SequenceNumber;
    public ulong SourceSeed;
    public ulong DestinationSeed;
    public ulong ManifestHash;
    public ulong DispatchedMicroTick;
    public ulong SettledMicroTick;
    public int GoodCount;
    public int ColonistCount;
    public float TotalGoodsMassKg;
    public float TotalColonistMassKg;
    public CaravanSyncStatus Status;
    private byte _pad0;
    private ushort _pad1;
    private uint _pad2;
    public CaravanGoodsFixedBuffer Goods;
    public CaravanColonistsFixedBuffer Colonists;

    public readonly float TotalMassKg => TotalGoodsMassKg + TotalColonistMassKg;
}

/// <summary>
/// Unmanaged idempotency receipt tracking processed (SourceSeed, SequenceNumber) transfers.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 8)]
public struct ProcessedTransferReceipt
{
    public ulong SourceSeed;
    public ulong SequenceNumber;
    public ulong ManifestHash;
    public ulong ReceivedMicroTick;
}

/// <summary>
/// Unmanaged summary telemetry projected into <c>DoubleBufferedSnapshot</c> with 0B GC.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 8)]
public struct PortalCaravanSyncSnapshot
{
    public ulong LocalWorldSeed;
    public ulong LocalManifestHash;
    public ulong NextOutboundSequence;
    public ulong LastManifestHash;
    public ulong LastSyncMicroTick;
    public int LocalGoodSlotCount;
    public int LocalColonistCount;
    public int OutboundLedgerCount;
    public int SettledInboundCount;
    public int RejectedDuplicateCount;
    public int RejectedHashMismatchCount;
    public float LocalGoodsMassKg;
    public float LocalColonistMassKg;
    public float InTransitGoodsMassKg;
    public float InTransitColonistMassKg;
    public float CumulativeExportedMassKg;
    public float CumulativeImportedMassKg;

    public readonly float TotalLocalMassKg => LocalGoodsMassKg + LocalColonistMassKg;
    public readonly float TotalInTransitMassKg => InTransitGoodsMassKg + InTransitColonistMassKg;
}

/// <summary>
/// Pure C# 0-GC deterministic multiverse portal caravan ledger.
/// Provides deterministic seed-hash manifests (<see cref="ComputeSeedManifestHash"/>),
/// mass-conserving cross-world goods &amp; colonist transfers (<see cref="TryDispatchCaravan"/>,
/// <see cref="TryReceiveCaravan"/>), and idempotent sequence-number deduplication.
/// </summary>
public sealed class PortalCaravanSyncEngine
{
    public const int MaxGoodsPerCaravan = 8;
    public const int MaxColonistsPerCaravan = 4;
    public const int MaxLocalGoods = 64;
    public const int MaxLocalColonists = 64;
    public const int MaxOutboundLedger = 128;
    public const int MaxProcessedReceipts = 256;

    private const float FallbackUnitMassKg = 10.0f;
    private const float UnitVolumeCubicMeters = 0.05f;

    private readonly ContiguousBuffer<PortalCaravanGoodEntry> _localGoods = new(MaxLocalGoods);
    private readonly ContiguousBuffer<PortalCaravanColonistEntry> _localColonists = new(MaxLocalColonists);
    private readonly ContiguousBuffer<PortalCaravanManifest> _outboundLedger = new(MaxOutboundLedger);
    private readonly ProcessedTransferReceipt[] _receiptRing = new ProcessedTransferReceipt[MaxProcessedReceipts];

    private ulong _localWorldSeed;
    private ulong _localManifestHash;
    private ulong _nextOutboundSequence = 1UL;
    private ulong _lastManifestHash;
    private ulong _lastSyncMicroTick;
    private int _receiptWriteCursor;
    private int _receiptCount;
    private int _settledInboundCount;
    private int _rejectedDuplicateCount;
    private int _rejectedHashMismatchCount;
    private float _cumulativeExportedMassKg;
    private float _cumulativeImportedMassKg;
    private bool _initialized;

    public bool IsInitialized => _initialized;
    public ulong LocalWorldSeed => _localWorldSeed;
    public ulong NextOutboundSequence => _nextOutboundSequence;
    public ReadOnlySpan<PortalCaravanGoodEntry> LocalGoods => _localGoods.AsReadOnlySpan();
    public ReadOnlySpan<PortalCaravanColonistEntry> LocalColonists => _localColonists.AsReadOnlySpan();
    public ReadOnlySpan<PortalCaravanManifest> OutboundLedger => _outboundLedger.AsReadOnlySpan();

    public void Initialize(ulong localWorldSeed)
    {
        _localWorldSeed = localWorldSeed != 0UL ? localWorldSeed : 0x3249654F4F44954UL;
        _localGoods.Clear();
        _localColonists.Clear();
        _outboundLedger.Clear();
        Array.Clear(_receiptRing, 0, _receiptRing.Length);

        _nextOutboundSequence = 1UL;
        _lastManifestHash = 0UL;
        _lastSyncMicroTick = 0UL;
        _receiptWriteCursor = 0;
        _receiptCount = 0;
        _settledInboundCount = 0;
        _rejectedDuplicateCount = 0;
        _rejectedHashMismatchCount = 0;
        _cumulativeExportedMassKg = 0.0f;
        _cumulativeImportedMassKg = 0.0f;
        _initialized = true;
        _localManifestHash = ComputeLocalWorldManifestHash();
    }

    /// <summary>
    /// Computes the canonical deterministic 64-bit SplitMix64 seed-hash over a caravan manifest.
    /// Zero allocations and bit-exact across platforms.
    /// </summary>
    public static ulong ComputeSeedManifestHash(
        ulong sourceSeed,
        ulong destinationSeed,
        ulong sequenceNumber,
        in PortalCaravanManifest manifest)
    {
        ulong h = 0x9E3779B97F4A7C15UL;
        h = Mix64(h ^ sourceSeed);
        h = Mix64(h ^ destinationSeed);
        h = Mix64(h ^ sequenceNumber);
        h = Mix64(h ^ (ulong)(uint)manifest.GoodCount);
        h = Mix64(h ^ (ulong)(uint)manifest.ColonistCount);
        h = Mix64(h ^ BitConverter.SingleToUInt32Bits(manifest.TotalGoodsMassKg));
        h = Mix64(h ^ BitConverter.SingleToUInt32Bits(manifest.TotalColonistMassKg));

        int goodCount = Math.Clamp(manifest.GoodCount, 0, MaxGoodsPerCaravan);
        for (int i = 0; i < goodCount; i++)
        {
            PortalCaravanGoodEntry g = manifest.Goods[i];
            h = Mix64(h ^ (ulong)g.Material);
            h = Mix64(h ^ (ulong)(uint)g.QuantityUnits);
            h = Mix64(h ^ BitConverter.SingleToUInt32Bits(g.MassKg));
        }

        int colonistCount = Math.Clamp(manifest.ColonistCount, 0, MaxColonistsPerCaravan);
        for (int i = 0; i < colonistCount; i++)
        {
            PortalCaravanColonistEntry c = manifest.Colonists[i];
            h = Mix64(h ^ c.ColonistId);
            h = Mix64(h ^ c.LineageHash);
            h = Mix64(h ^ BitConverter.SingleToUInt32Bits(c.BodyMassKg));
            h = Mix64(h ^ BitConverter.SingleToUInt32Bits(c.Vitality01));

            ReadOnlySpan<byte> nameBytes = c.Name.AsSpan();
            for (int b = 0; b < nameBytes.Length; b++)
            {
                h = Mix64(h ^ nameBytes[b]);
            }
        }

        return h;
    }

    public ulong ComputeSeedManifestHash(in PortalCaravanManifest manifest) =>
        ComputeSeedManifestHash(manifest.SourceSeed, manifest.DestinationSeed, manifest.SequenceNumber, in manifest);

    /// <summary>
    /// Computes a deterministic 64-bit manifest hash covering the entire local world stockpile and roster.
    /// </summary>
    public ulong ComputeLocalWorldManifestHash()
    {
        ulong h = Mix64(0xD1B54A32D192ED03UL ^ _localWorldSeed);
        h = Mix64(h ^ _nextOutboundSequence);

        ReadOnlySpan<PortalCaravanGoodEntry> goods = _localGoods.AsReadOnlySpan();
        h = Mix64(h ^ (ulong)(uint)goods.Length);
        for (int i = 0; i < goods.Length; i++)
        {
            h = Mix64(h ^ (ulong)goods[i].Material);
            h = Mix64(h ^ (ulong)(uint)goods[i].QuantityUnits);
            h = Mix64(h ^ BitConverter.SingleToUInt32Bits(goods[i].MassKg));
        }

        ReadOnlySpan<PortalCaravanColonistEntry> colonists = _localColonists.AsReadOnlySpan();
        h = Mix64(h ^ (ulong)(uint)colonists.Length);
        for (int i = 0; i < colonists.Length; i++)
        {
            h = Mix64(h ^ colonists[i].ColonistId);
            h = Mix64(h ^ colonists[i].LineageHash);
            h = Mix64(h ^ BitConverter.SingleToUInt32Bits(colonists[i].BodyMassKg));
        }

        return h;
    }

    public bool TrySeedLocalGood(MaterialId material, int quantityUnits, float? overrideUnitMassKg = null)
    {
        if (!_initialized) Initialize(0UL);
        if (material == MaterialId.None || quantityUnits <= 0) return false;

        float unitMass = overrideUnitMassKg.HasValue && overrideUnitMassKg.Value > 0.0f
            ? overrideUnitMassKg.Value
            : ComputeDefaultUnitMassKg(material);
        float addedMassKg = unitMass * quantityUnits;

        Span<PortalCaravanGoodEntry> goods = _localGoods.AsSpan();
        for (int i = 0; i < goods.Length; i++)
        {
            if (goods[i].Material == material)
            {
                goods[i].QuantityUnits += quantityUnits;
                goods[i].MassKg += addedMassKg;
                _localManifestHash = ComputeLocalWorldManifestHash();
                return true;
            }
        }

        if (_localGoods.Count >= MaxLocalGoods) return false;

        _localGoods.Add(new PortalCaravanGoodEntry
        {
            Material = material,
            QuantityUnits = quantityUnits,
            MassKg = addedMassKg,
        });
        _localManifestHash = ComputeLocalWorldManifestHash();
        return true;
    }

    public bool TryRegisterLocalColonist(
        ulong colonistId,
        FixedString64 name,
        float bodyMassKg,
        float vitality01,
        ulong lineageHash)
    {
        if (!_initialized) Initialize(0UL);
        if (colonistId == 0UL || bodyMassKg <= 0.0f) return false;

        ReadOnlySpan<PortalCaravanColonistEntry> existing = _localColonists.AsReadOnlySpan();
        for (int i = 0; i < existing.Length; i++)
        {
            if (existing[i].ColonistId == colonistId) return false;
        }

        if (_localColonists.Count >= MaxLocalColonists) return false;

        _localColonists.Add(new PortalCaravanColonistEntry
        {
            ColonistId = colonistId,
            Name = name,
            BodyMassKg = bodyMassKg,
            Vitality01 = Math.Clamp(vitality01, 0.0f, 1.0f),
            LineageHash = lineageHash,
            IsInTransit = 0,
        });
        _localManifestHash = ComputeLocalWorldManifestHash();
        return true;
    }

    /// <summary>
    /// Atomically validates, deducts, and dispatches a mass-conserving caravan manifest toward
    /// <paramref name="destinationSeed"/>. Rejects overdrafts, duplicate colonist IDs, or empty manifests.
    /// </summary>
    public bool TryDispatchCaravan(
        ulong destinationSeed,
        ReadOnlySpan<PortalCaravanGoodEntry> goodsRequest,
        ReadOnlySpan<ulong> colonistIds,
        ulong microTickIndex,
        out PortalCaravanManifest dispatchedManifest)
    {
        if (!_initialized) Initialize(0UL);

        dispatchedManifest = default;
        if (destinationSeed == 0UL || destinationSeed == _localWorldSeed) return false;
        if (goodsRequest.Length == 0 && colonistIds.Length == 0) return false;
        if (goodsRequest.Length > MaxGoodsPerCaravan || colonistIds.Length > MaxColonistsPerCaravan) return false;

        // 1. Validate all goods balances atomically (accounting for repeated materials in goodsRequest).
        Span<PortalCaravanGoodEntry> localGoods = _localGoods.AsSpan();
        Span<int> plannedUnitsPerLocalSlot = stackalloc int[MaxLocalGoods];
        plannedUnitsPerLocalSlot.Clear();

        for (int i = 0; i < goodsRequest.Length; i++)
        {
            ref readonly PortalCaravanGoodEntry req = ref goodsRequest[i];
            if (req.Material == MaterialId.None || req.QuantityUnits <= 0) return false;

            int slotIdx = FindLocalGoodIndex(localGoods, req.Material);
            if (slotIdx < 0) return false;

            int nextTotal = plannedUnitsPerLocalSlot[slotIdx] + req.QuantityUnits;
            if (nextTotal > localGoods[slotIdx].QuantityUnits) return false;
            plannedUnitsPerLocalSlot[slotIdx] = nextTotal;
        }

        // 2. Validate all colonist IDs exist locally and have no duplicates in this dispatch.
        Span<PortalCaravanColonistEntry> localColonists = _localColonists.AsSpan();
        for (int i = 0; i < colonistIds.Length; i++)
        {
            ulong cid = colonistIds[i];
            if (cid == 0UL) return false;

            for (int j = i + 1; j < colonistIds.Length; j++)
            {
                if (colonistIds[j] == cid) return false;
            }

            int cIdx = FindLocalColonistIndex(localColonists, cid);
            if (cIdx < 0 || localColonists[cIdx].IsInTransit != 0) return false;
        }

        // 3. Commit exact mass-conserving deductions and populate the manifest.
        var manifest = new PortalCaravanManifest
        {
            SequenceNumber = _nextOutboundSequence++,
            SourceSeed = _localWorldSeed,
            DestinationSeed = destinationSeed,
            DispatchedMicroTick = microTickIndex,
            SettledMicroTick = 0UL,
            GoodCount = goodsRequest.Length,
            ColonistCount = colonistIds.Length,
            Status = CaravanSyncStatus.InTransit,
        };

        float goodsMassSum = 0.0f;
        for (int i = 0; i < goodsRequest.Length; i++)
        {
            ref readonly PortalCaravanGoodEntry req = ref goodsRequest[i];
            int slotIdx = FindLocalGoodIndex(localGoods, req.Material);
            ref PortalCaravanGoodEntry slot = ref localGoods[slotIdx];

            // Compute exact deducted mass so remaining + dispatched == initial mass.
            float deductedMassKg = req.QuantityUnits == slot.QuantityUnits
                ? slot.MassKg
                : (req.MassKg > 0.0f && req.MassKg <= slot.MassKg
                    ? req.MassKg
                    : slot.MassKg * (req.QuantityUnits / (float)slot.QuantityUnits));

            slot.QuantityUnits -= req.QuantityUnits;
            slot.MassKg = slot.QuantityUnits == 0 ? 0.0f : MathF.Max(0.0f, slot.MassKg - deductedMassKg);

            manifest.Goods[i] = new PortalCaravanGoodEntry
            {
                Material = req.Material,
                QuantityUnits = req.QuantityUnits,
                MassKg = deductedMassKg,
            };
            goodsMassSum += deductedMassKg;
        }

        // Remove emptied good slots cleanly via swap-back.
        for (int i = _localGoods.Count - 1; i >= 0; i--)
        {
            if (_localGoods[i].QuantityUnits <= 0)
            {
                RemoveLocalGoodAt(i);
            }
        }

        float colonistMassSum = 0.0f;
        for (int i = 0; i < colonistIds.Length; i++)
        {
            int cIdx = FindLocalColonistIndex(_localColonists.AsReadOnlySpan(), colonistIds[i]);
            PortalCaravanColonistEntry colonist = _localColonists[cIdx];
            colonist.IsInTransit = 1;
            manifest.Colonists[i] = colonist;
            colonistMassSum += colonist.BodyMassKg;
            RemoveLocalColonistAt(cIdx);
        }

        manifest.TotalGoodsMassKg = goodsMassSum;
        manifest.TotalColonistMassKg = colonistMassSum;
        manifest.ManifestHash = ComputeSeedManifestHash(
            manifest.SourceSeed,
            manifest.DestinationSeed,
            manifest.SequenceNumber,
            in manifest);

        RecordOutboundManifest(in manifest);
        _lastManifestHash = manifest.ManifestHash;
        _lastSyncMicroTick = microTickIndex;
        _localManifestHash = ComputeLocalWorldManifestHash();

        dispatchedManifest = manifest;
        return true;
    }

    /// <summary>
    /// Validates and receives an inbound <see cref="PortalCaravanManifest"/> idempotently.
    /// Guarantees hash integrity, sequence deduplication, and exact mass conservation.
    /// </summary>
    public bool TryReceiveCaravan(
        in PortalCaravanManifest incoming,
        ulong microTickIndex,
        out CaravanSyncStatus resultStatus)
    {
        if (!_initialized) Initialize(0UL);

        if (incoming.DestinationSeed != _localWorldSeed || incoming.SourceSeed == 0UL || incoming.SequenceNumber == 0UL)
        {
            resultStatus = CaravanSyncStatus.RejectedWrongDestination;
            return false;
        }

        if ((uint)incoming.GoodCount > MaxGoodsPerCaravan || (uint)incoming.ColonistCount > MaxColonistsPerCaravan)
        {
            resultStatus = CaravanSyncStatus.RejectedCapacityFull;
            return false;
        }

        ulong expectedHash = ComputeSeedManifestHash(
            incoming.SourceSeed,
            incoming.DestinationSeed,
            incoming.SequenceNumber,
            in incoming);
        if (expectedHash != incoming.ManifestHash)
        {
            _rejectedHashMismatchCount++;
            resultStatus = CaravanSyncStatus.RejectedHashMismatch;
            return false;
        }

        if (HasProcessedReceipt(incoming.SourceSeed, incoming.SequenceNumber))
        {
            _rejectedDuplicateCount++;
            resultStatus = CaravanSyncStatus.RejectedDuplicate;
            return false;
        }

        // Pre-flight capacity & duplicate-colonist check before mutating local state.
        int newGoodSlotsNeeded = 0;
        ReadOnlySpan<PortalCaravanGoodEntry> localGoods = _localGoods.AsReadOnlySpan();
        for (int i = 0; i < incoming.GoodCount; i++)
        {
            PortalCaravanGoodEntry g = incoming.Goods[i];
            if (g.Material == MaterialId.None || g.QuantityUnits <= 0 || g.MassKg < 0.0f)
            {
                resultStatus = CaravanSyncStatus.RejectedHashMismatch;
                return false;
            }
            if (FindLocalGoodIndex(localGoods, g.Material) < 0)
            {
                newGoodSlotsNeeded++;
            }
        }

        if (_localGoods.Count + newGoodSlotsNeeded > MaxLocalGoods ||
            _localColonists.Count + incoming.ColonistCount > MaxLocalColonists)
        {
            resultStatus = CaravanSyncStatus.RejectedCapacityFull;
            return false;
        }

        ReadOnlySpan<PortalCaravanColonistEntry> localColonists = _localColonists.AsReadOnlySpan();
        for (int i = 0; i < incoming.ColonistCount; i++)
        {
            PortalCaravanColonistEntry c = incoming.Colonists[i];
            if (c.ColonistId == 0UL || c.BodyMassKg <= 0.0f)
            {
                resultStatus = CaravanSyncStatus.RejectedHashMismatch;
                return false;
            }
            if (FindLocalColonistIndex(localColonists, c.ColonistId) >= 0)
            {
                _rejectedDuplicateCount++;
                resultStatus = CaravanSyncStatus.RejectedDuplicate;
                return false;
            }
        }

        // Credit goods & colonists conserving exact transferred mass.
        float importedMassKg = 0.0f;
        Span<PortalCaravanGoodEntry> mutableGoods = _localGoods.AsSpan();
        for (int i = 0; i < incoming.GoodCount; i++)
        {
            PortalCaravanGoodEntry g = incoming.Goods[i];
            int idx = FindLocalGoodIndex(mutableGoods, g.Material);
            if (idx >= 0)
            {
                mutableGoods[idx].QuantityUnits += g.QuantityUnits;
                mutableGoods[idx].MassKg += g.MassKg;
            }
            else
            {
                _localGoods.Add(g);
                mutableGoods = _localGoods.AsSpan();
            }
            importedMassKg += g.MassKg;
        }

        for (int i = 0; i < incoming.ColonistCount; i++)
        {
            PortalCaravanColonistEntry c = incoming.Colonists[i];
            c.IsInTransit = 0;
            _localColonists.Add(c);
            importedMassKg += c.BodyMassKg;
        }

        RecordProcessedReceipt(incoming.SourceSeed, incoming.SequenceNumber, incoming.ManifestHash, microTickIndex);
        _cumulativeImportedMassKg += importedMassKg;
        _settledInboundCount++;
        _lastManifestHash = incoming.ManifestHash;
        _lastSyncMicroTick = microTickIndex;
        _localManifestHash = ComputeLocalWorldManifestHash();

        resultStatus = CaravanSyncStatus.Settled;
        return true;
    }

    /// <summary>
    /// Marks a previously dispatched outbound caravan as settled by the destination world,
    /// moving its mass from InTransit to CumulativeExportedMassKg (idempotent).
    /// </summary>
    public bool TryMarkOutboundSettled(ulong sequenceNumber, ulong manifestHash, ulong microTickIndex)
    {
        Span<PortalCaravanManifest> ledger = _outboundLedger.AsSpan();
        for (int i = 0; i < ledger.Length; i++)
        {
            if (ledger[i].SequenceNumber == sequenceNumber && ledger[i].ManifestHash == manifestHash)
            {
                if (ledger[i].Status == CaravanSyncStatus.Settled)
                {
                    return false;
                }

                ledger[i].Status = CaravanSyncStatus.Settled;
                ledger[i].SettledMicroTick = microTickIndex;
                _cumulativeExportedMassKg += ledger[i].TotalMassKg;
                _lastSyncMicroTick = microTickIndex;
                return true;
            }
        }
        return false;
    }

    /// <summary>
    /// Deterministic 60 Hz simulation step (0B steady-state GC).
    /// </summary>
    public void Tick(ulong microTickIndex)
    {
        if (!_initialized) Initialize(0UL);
        _localManifestHash = ComputeLocalWorldManifestHash();
        _ = microTickIndex;
    }

    public PortalCaravanSyncSnapshot GetTelemetrySnapshot()
    {
        float localGoodsMass = 0.0f;
        ReadOnlySpan<PortalCaravanGoodEntry> goods = _localGoods.AsReadOnlySpan();
        for (int i = 0; i < goods.Length; i++) localGoodsMass += goods[i].MassKg;

        float localColonistMass = 0.0f;
        ReadOnlySpan<PortalCaravanColonistEntry> colonists = _localColonists.AsReadOnlySpan();
        for (int i = 0; i < colonists.Length; i++) localColonistMass += colonists[i].BodyMassKg;

        float inTransitGoods = 0.0f;
        float inTransitColonists = 0.0f;
        ReadOnlySpan<PortalCaravanManifest> ledger = _outboundLedger.AsReadOnlySpan();
        for (int i = 0; i < ledger.Length; i++)
        {
            if (ledger[i].Status == CaravanSyncStatus.InTransit)
            {
                inTransitGoods += ledger[i].TotalGoodsMassKg;
                inTransitColonists += ledger[i].TotalColonistMassKg;
            }
        }

        return new PortalCaravanSyncSnapshot
        {
            LocalWorldSeed = _localWorldSeed,
            LocalManifestHash = _localManifestHash,
            NextOutboundSequence = _nextOutboundSequence,
            LastManifestHash = _lastManifestHash,
            LastSyncMicroTick = _lastSyncMicroTick,
            LocalGoodSlotCount = goods.Length,
            LocalColonistCount = colonists.Length,
            OutboundLedgerCount = ledger.Length,
            SettledInboundCount = _settledInboundCount,
            RejectedDuplicateCount = _rejectedDuplicateCount,
            RejectedHashMismatchCount = _rejectedHashMismatchCount,
            LocalGoodsMassKg = localGoodsMass,
            LocalColonistMassKg = localColonistMass,
            InTransitGoodsMassKg = inTransitGoods,
            InTransitColonistMassKg = inTransitColonists,
            CumulativeExportedMassKg = _cumulativeExportedMassKg,
            CumulativeImportedMassKg = _cumulativeImportedMassKg,
        };
    }

    private bool HasProcessedReceipt(ulong sourceSeed, ulong sequenceNumber)
    {
        int count = _receiptCount;
        for (int i = 0; i < count; i++)
        {
            if (_receiptRing[i].SourceSeed == sourceSeed && _receiptRing[i].SequenceNumber == sequenceNumber)
            {
                return true;
            }
        }
        return false;
    }

    private void RecordProcessedReceipt(ulong sourceSeed, ulong sequenceNumber, ulong manifestHash, ulong microTick)
    {
        _receiptRing[_receiptWriteCursor] = new ProcessedTransferReceipt
        {
            SourceSeed = sourceSeed,
            SequenceNumber = sequenceNumber,
            ManifestHash = manifestHash,
            ReceivedMicroTick = microTick,
        };
        _receiptWriteCursor = (_receiptWriteCursor + 1) % MaxProcessedReceipts;
        if (_receiptCount < MaxProcessedReceipts) _receiptCount++;
    }

    private void RecordOutboundManifest(in PortalCaravanManifest manifest)
    {
        if (_outboundLedger.Count < MaxOutboundLedger)
        {
            _outboundLedger.Add(in manifest);
            return;
        }

        // Shift ring window in place when full (0B GC).
        Span<PortalCaravanManifest> span = _outboundLedger.AsSpan();
        for (int i = 1; i < span.Length; i++)
        {
            span[i - 1] = span[i];
        }
        span[span.Length - 1] = manifest;
    }

    private void RemoveLocalGoodAt(int index)
    {
        int last = _localGoods.Count - 1;
        if (index != last)
        {
            _localGoods[index] = _localGoods[last];
        }
        _localGoods.Count = last;
    }

    private void RemoveLocalColonistAt(int index)
    {
        int last = _localColonists.Count - 1;
        if (index != last)
        {
            _localColonists[index] = _localColonists[last];
        }
        _localColonists.Count = last;
    }

    private static int FindLocalGoodIndex(ReadOnlySpan<PortalCaravanGoodEntry> goods, MaterialId material)
    {
        for (int i = 0; i < goods.Length; i++)
        {
            if (goods[i].Material == material) return i;
        }
        return -1;
    }

    private static int FindLocalColonistIndex(ReadOnlySpan<PortalCaravanColonistEntry> colonists, ulong colonistId)
    {
        for (int i = 0; i < colonists.Length; i++)
        {
            if (colonists[i].ColonistId == colonistId) return i;
        }
        return -1;
    }

    public static float ComputeDefaultUnitMassKg(MaterialId material)
    {
        float density = MaterialRegistry.GetProperties(material).SolidDensity;
        return density > 0.0f ? density * UnitVolumeCubicMeters : FallbackUnitMassKg;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static ulong Mix64(ulong z)
    {
        z += 0x9E3779B97F4A7C15UL;
        z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
        z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
        return z ^ (z >> 31);
    }
}
