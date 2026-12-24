using System;
using System.Text;
using Godot;
using Chimera.Core.Macro.Items;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Micro.AI;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Floating Collector Orb (proto-familiar) + Unlimited Materials-Only Bag of Holding.
/// Steps on the simulation worker at 60Hz, publishes lock-free <see cref="CollectorOrbSnapshot"/>,
/// and renders a glowing arcane orb in Godot that vacuums mined micro-voxel debris around the hero.
/// </summary>
public partial class MainWorld
{
    private readonly MaterialBagOfHolding _materialBagOfHolding = new();
    private readonly CollectorOrbFamiliarEngine _collectorOrbEngine = new();
    private CollectorOrbSnapshot _publishedCollectorOrbSnapshot;
    private readonly object _collectorOrbSnapshotLock = new();
    private readonly MaterialBagEntry[] _materialBagSummaryScratch = new MaterialBagEntry[8];
    private readonly object _materialBagReadLock = new();
    private readonly StringBuilder _materialBagUiBuilder = new(256);

    private volatile bool _collectorOrbDesiredEnabled = true;
    private MeshInstance3D? _collectorOrbMeshInstance;
    private StandardMaterial3D? _collectorOrbMaterial;
    private OmniLight3D? _collectorOrbLight;

    /// <summary>
    /// Called on the simulation worker thread at 60Hz right after DetonateStructuralJointEngine.StepMicroTick.
    /// </summary>
    private void StepCollectorOrbOnWorker(ulong microTick, System.Numerics.Vector3 heroPosition)
    {
        _collectorOrbEngine.IsEnabled = _collectorOrbDesiredEnabled;
        lock (_materialBagReadLock)
        {
            _collectorOrbEngine.StepMicroTick(microTick, heroPosition, _detonateEngine, _materialBagOfHolding);
        }
        CollectorOrbSnapshot snap = _collectorOrbEngine.CreateSnapshot(microTick, _materialBagOfHolding);
        lock (_collectorOrbSnapshotLock)
        {
            _publishedCollectorOrbSnapshot = snap;
        }
    }

    /// <summary>
    /// Called on the Godot main thread in _Process to update the floating orb's 3D transform and glow.
    /// Zero steady-state heap allocations.
    /// </summary>
    private void UpdateCollectorOrbPresentation()
    {
        CollectorOrbSnapshot snap;
        lock (_collectorOrbSnapshotLock)
        {
            snap = _publishedCollectorOrbSnapshot;
        }
        EnsureCollectorOrbNodeInitialized();
        if (_collectorOrbMeshInstance == null || _collectorOrbMaterial == null) return;

        _collectorOrbMeshInstance.Visible = snap.IsEnabled;
        if (!snap.IsEnabled) return;

        float pulse = 0.92f + 0.08f * MathF.Sin(snap.PulsePhase01 * MathF.PI * 2.0f);
        float flashScale = 1.0f + snap.CollectionFlash01 * 0.35f;
        float radiusScale = 0.22f * pulse * flashScale;

        _collectorOrbMeshInstance.Position = new Vector3(snap.Position.X, snap.Position.Y, snap.Position.Z);
        _collectorOrbMeshInstance.Scale = new Vector3(radiusScale, radiusScale, radiusScale);

        Color baseCol = snap.State switch
        {
            CollectorOrbState.SeekingDebris => new Color(0.25f, 0.95f, 0.85f),
            CollectorOrbState.Vacuuming => new Color(0.65f, 1.0f, 0.55f),
            _ => new Color(0.35f, 0.78f, 1.0f)
        };
        float emissionEnergy = 2.2f + snap.CollectionFlash01 * 3.5f;
        _collectorOrbMaterial.AlbedoColor = baseCol;
        _collectorOrbMaterial.Emission = baseCol;
        _collectorOrbMaterial.EmissionEnergyMultiplier = emissionEnergy;

        if (_collectorOrbLight != null)
        {
            _collectorOrbLight.LightColor = baseCol;
            _collectorOrbLight.LightEnergy = 0.8f + snap.CollectionFlash01 * 1.4f;
        }
    }

    private void EnsureCollectorOrbNodeInitialized()
    {
        if (_collectorOrbMeshInstance != null) return;

        _collectorOrbMaterial = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            AlbedoColor = new Color(0.35f, 0.78f, 1.0f),
            EmissionEnabled = true,
            Emission = new Color(0.35f, 0.78f, 1.0f),
            EmissionEnergyMultiplier = 2.2f,
            CullMode = BaseMaterial3D.CullModeEnum.Back
        };

        _collectorOrbMeshInstance = new MeshInstance3D
        {
            Name = "HeroCollectorOrbFamiliar",
            Mesh = BuildProceduralSpellOrbArrayMesh(latSegs: 10, lonSegs: 14),
            MaterialOverride = _collectorOrbMaterial,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };

        _collectorOrbLight = new OmniLight3D
        {
            Name = "CollectorOrbGlow",
            LightColor = new Color(0.35f, 0.78f, 1.0f),
            LightEnergy = 0.8f,
            OmniRange = 5.5f
        };
        _collectorOrbMeshInstance.AddChild(_collectorOrbLight);
        AddChild(_collectorOrbMeshInstance);
    }

    private string BuildMaterialBagSummaryText()
    {
        _materialBagUiBuilder.Clear();
        long total;
        int distinct;
        int count;
        lock (_materialBagReadLock)
        {
            total = _materialBagOfHolding.TotalMaterialUnits;
            distinct = _materialBagOfHolding.DistinctMaterialCount;
            count = _materialBagOfHolding.CopyTopEntries(_materialBagSummaryScratch);
        }

        string orbState = _collectorOrbDesiredEnabled ? "ACTIVE" : "PAUSED";
        bool bonded = _orbBondAndFilterEngine.IsOrbBonded;
        string bondLabel = bonded ? _orbBondAndFilterEngine.BondRank.ToString() : "UnbondedProtoLight (AgeBond pending)";
        _materialBagUiBuilder.Append($"Orb Familiar: {orbState} [{bondLabel}] | Total Mined: {total:N0} ({distinct} types) | CliffDump Queue: {_orbBondAndFilterEngine.PendingDumpCount}\n");
        if (count == 0)
        {
            _materialBagUiBuilder.Append("Empty — mine terrain and the orb will vacuum up debris.");
            return _materialBagUiBuilder.ToString();
        }

        for (int i = 0; i < count; i++)
        {
            if (i > 0) _materialBagUiBuilder.Append(i % 2 == 0 ? "\n" : "  |  ");
            _materialBagUiBuilder.Append($"{_materialBagSummaryScratch[i].Material}: {_materialBagSummaryScratch[i].Count:N0}");
        }
        return _materialBagUiBuilder.ToString();
    }

    private bool TryHandleCollectorOrbCommand(string verb, string[] parts)
    {
        if (verb == "/orb")
        {
            if (parts.Length >= 2)
            {
                string sub = parts[1].ToLowerInvariant();
                if (sub == "bond" || sub == "tame")
                {
                    bool superior = parts.Length >= 3 && parts[2].Equals("superior", StringComparison.OrdinalIgnoreCase);
                    _pendingOrbProgressionRequests.Enqueue(new OrbProgressionRequest(
                        superior ? OrbProgressionRequestKind.TameOrbSuperior : OrbProgressionRequestKind.TameOrbEqual));
                    _commandChat?.AddLogMessage($"[color=#4dd0e1]🔮 OrbBond (TameOrb):[/color] Requested {(superior ? "Superior" : "Equal")} bond.");
                    return true;
                }
                if (sub == "filter" && parts.Length >= 4 && Enum.TryParse<MaterialId>(parts[3], true, out var filterMat))
                {
                    bool keep = !parts[2].Equals("dump", StringComparison.OrdinalIgnoreCase);
                    _pendingOrbProgressionRequests.Enqueue(new OrbProgressionRequest(
                        OrbProgressionRequestKind.SetKeepMaterial, Flag: keep, Material: filterMat));
                    _commandChat?.AddLogMessage($"[color=#80cbc4]🧹 OrbKeepFilter:[/color] {filterMat} -> {(keep ? "KEEP" : "DUMP")}.");
                    return true;
                }
                if (sub == "dump")
                {
                    _pendingOrbProgressionRequests.Enqueue(new OrbProgressionRequest(OrbProgressionRequestKind.ForceDumpPulse));
                    _commandChat?.AddLogMessage("[color=#ffab91]🌀 CliffDump (DumpPortal):[/color] Triggered idle-tick dump pulse.");
                    return true;
                }
            }

            bool nextState = !_collectorOrbDesiredEnabled;
            if (parts.Length >= 2)
            {
                string arg = parts[1].ToLowerInvariant();
                if (arg == "on" || arg == "enable") nextState = true;
                else if (arg == "off" || arg == "disable") nextState = false;
            }
            _collectorOrbDesiredEnabled = nextState;
            string status = nextState ? "ACTIVE (vacuuming mined micro-voxels)" : "PAUSED";
            _commandChat?.AddLogMessage($"[color=#4dd0e1]🔮 Collector Orb Familiar:[/color] {status}.");
            TriggerAlertBanner($"🔮 Collector Orb: {(nextState ? "ACTIVE" : "PAUSED")}", 2.5f, new Color(0.3f, 0.85f, 0.95f));
            return true;
        }

        if (verb == "/bag")
        {
            string summary = BuildMaterialBagSummaryText();
            _commandChat?.AddLogMessage($"[color=#80cbc4]🕳️ Material Bag of Holding (∞ Unlimited, Materials Only):[/color]\n{summary}");
            return true;
        }

        return false;
    }
}
