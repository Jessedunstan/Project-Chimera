using System;
using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using Godot;
using Chimera.Core.Abyssal;
using Chimera.Core.Common;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Micro.Society;
using Chimera.Core.Presentation;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Presentation &amp; 60Hz simulation worker bridge for M3B (`REQ-PRT-04` .. `REQ-PRT-05`):
/// - REQ-PRT-04: WoW-style <see cref="RestCampfireEngine"/> (<c>RestCampfire</c> / <c>CampfireBuff</c> / <c>CampfireRest</c>)
///   with healing, mana/stamina restoration, nourishment, sleep credit, and stacked unique party buffs.
/// - REQ-PRT-05: 2+ mile <see cref="AbyssalManaLayerEngine"/> (<c>AbyssalMagma</c> / <c>PureManaLake</c> / <c>TripleBarrier</c>)
///   with glowing purple mana-rich magma pools above a pure mana lake and 3 impassable barrier walls spaced 2m apart 100m below magma.
/// Uses lock-free <see cref="DoubleBufferedSnapshot{T}"/>, pre-allocated scratch buffers (0-byte steady-state GC),
/// and procedural <c>ArrayMesh</c> geometry with <c>CullModeEnum.Back</c> + Godot CW winding (zero BoxMesh/SphereMesh).
/// </summary>
public partial class MainWorld
{
    private const ulong CampfireHeroEntityId = 1UL;
    private const ulong CampfireCompanionBaseEntityId = 9001UL;

    private enum CampfireAbyssRequestKind : byte
    {
        TogglePanel = 0,
        LightCampfireAtHero = 1,
        ToggleHeroRest = 2,
        AddCampfireFuel = 3,
        ExtinguishCampfire = 4,
        GatherPartyToFire = 5,
        ToggleAbyssDiorama = 6,
        SetAbyssProbeDepth = 7
    }

    private readonly record struct CampfireAbyssRequest(
        CampfireAbyssRequestKind Kind,
        float Value = 0.0f);

    [StructLayout(LayoutKind.Sequential)]
    public struct CampfireAndAbyssSnapshot
    {
        public RestCampfireSnapshot Campfire;
        public AbyssalManaLayerSnapshot Abyss;
        public AbyssalStratumSample AbyssProbeSample;
        public float HeroNourishment01;
        public float HeroSleepRest01;
        public float HeroHealthFraction01;
        public float HeroManaCurrent;
        public float HeroStaminaCurrent;
        public float AbyssProbeDepthMeters;
        public bool HeroWantsRest;
        public bool PanelVisible;
        public bool AbyssDioramaVisible;
        public bool IsInitialized;
    }

    public sealed class CampfireAndAbyssSnapshotFrame
    {
        public CampfireAndAbyssSnapshot Data;
    }

    // Pure C# Core engines + 0B-GC worker scratch buffers
    private readonly RestCampfireEngine _restCampfireEngine = new();
    private readonly AbyssalManaLayerEngine _abyssalManaLayerEngine = new();
    private RestCampfireSettings _restCampfireSettings = RestCampfireSettings.Default;
    private AbyssalManaLayerSettings _abyssalManaLayerSettings = AbyssalManaLayerSettings.Default;

    private readonly CampfireRestParticipant[] _campfireParticipantsScratch =
        new CampfireRestParticipant[RestCampfireEngine.MaxPartyParticipants];
    private readonly CampfireRest[] _campfireOutcomesScratch =
        new CampfireRest[RestCampfireEngine.MaxPartyParticipants];
    private readonly ConcurrentQueue<CampfireAbyssRequest> _pendingCampfireAbyssRequests = new();

    private readonly CampfireAndAbyssSnapshotFrame[] _campfireAbyssSnapshotBuffers =
    {
        new CampfireAndAbyssSnapshotFrame(),
        new CampfireAndAbyssSnapshotFrame()
    };
    private DoubleBufferedSnapshot<CampfireAndAbyssSnapshotFrame>? _campfireAbyssSnapshotBuffer;
    private int _campfireAbyssBufIdx;
    private bool _campfireAbyssInitialized;

    // Worker-owned Hero rest/nourishment state + presentation flags
    private float _heroNourishment01 = 0.72f;
    private float _heroSleepRest01 = 0.70f;
    private bool _heroWantsCampfireRest;
    private bool _partyGathersAtCampfire;
    private bool _campfireAbyssPanelDesiredVisible;
    private bool _abyssDioramaDesiredVisible;
    private float _abyssProbeDepthMeters = 3220.0f;

    // Main-thread Godot procedural visuals & UI (never touched from worker thread)
    private CanvasLayer? _campfireAbyssCanvas;
    private PanelContainer? _campfireAbyssPanel;
    private Label? _campfireStatusLabel;
    private Label? _campfireBuffsLabel;
    private Label? _abyssStatusLabel;
    private Button? _campfireLightBtn;
    private Button? _campfireRestBtn;
    private Button? _campfireFuelBtn;
    private Button? _abyssViewBtn;
    private Button? _campfireCloseBtn;

    private MeshInstance3D? _campfireHearthMesh;
    private MeshInstance3D? _campfireFlameMesh;
    private StandardMaterial3D? _campfireHearthMaterial;
    private StandardMaterial3D? _campfireFlameMaterial;
    private OmniLight3D? _campfireLight;

    private Node3D? _abyssStrataRoot;
    private MeshInstance3D? _abyssMagmaPoolMesh;
    private MeshInstance3D? _abyssManaLakeMesh;
    private MeshInstance3D? _abyssTripleBarrierMesh;
    private StandardMaterial3D? _abyssMagmaMaterial;
    private StandardMaterial3D? _abyssManaLakeMaterial;
    private StandardMaterial3D? _abyssTripleBarrierMaterial;
    private OmniLight3D? _abyssMagmaGlowLight;

    /// <summary>Latest lock-free snapshot of Campfire rest/buffs and Abyssal Magma/Mana Lake/Triple-Barrier state.</summary>
    public CampfireAndAbyssSnapshot LatestCampfireAndAbyssSnapshot =>
        _campfireAbyssSnapshotBuffer != null ? _campfireAbyssSnapshotBuffer.Current.Data : default;

    /// <summary>
    /// Startup hook: resets <see cref="RestCampfireEngine"/> and <see cref="AbyssalManaLayerEngine"/>
    /// with the active world seed, initializes the lock-free snapshot buffer, and ensures procedural visuals.
    /// </summary>
    public void InitCampfireAndAbyss()
    {
        ulong seed = _config.Seed != 0 ? _config.Seed : 0x3249654F4F44954UL;
        _restCampfireSettings = RestCampfireSettings.Default;
        _abyssalManaLayerSettings = AbyssalManaLayerSettings.Default;

        _restCampfireEngine.Reset(seed ^ 0xCA39F12EUL);
        _abyssalManaLayerEngine.Reset(seed ^ 0xAB755A10UL);

        _heroNourishment01 = 0.72f;
        _heroSleepRest01 = 0.70f;
        _heroWantsCampfireRest = false;
        _partyGathersAtCampfire = false;
        _abyssProbeDepthMeters = _abyssalManaLayerSettings.AbyssalMagmaDepthMeters;

        _campfireAbyssSnapshotBuffer ??= new DoubleBufferedSnapshot<CampfireAndAbyssSnapshotFrame>(_campfireAbyssSnapshotBuffers[0]);
        PublishCampfireAndAbyssSnapshot(0UL, default, default, default);
        _campfireAbyssInitialized = true;

        if (System.Environment.CurrentManagedThreadId == _mainThreadId)
        {
            EnsureCampfireAndAbyssVisuals();
        }
        else
        {
            Callable.From(EnsureCampfireAndAbyssVisuals).CallDeferred();
        }
    }

    /// <summary>
    /// 60Hz simulation worker hook: drains queued commands, steps <see cref="RestCampfireEngine"/>
    /// (applying heal/mana/stamina/nourish/sleep and stacked party buffs to Hero &amp; companions),
    /// steps <see cref="AbyssalManaLayerEngine"/> (enforcing the 3x2m <c>TripleBarrier</c> floor),
    /// and publishes the lock-free <see cref="DoubleBufferedSnapshot{T}"/>. Zero steady-state heap allocations.
    /// </summary>
    public void StepCampfireAndAbyss(ulong microTick)
    {
        if (!_campfireAbyssInitialized)
        {
            InitCampfireAndAbyss();
        }

        DrainCampfireAndAbyssRequests();

        if (_isRadialHollowEarthMode) return;

        SVector3 heroPos;
        SVector3 heroVel;
        lock (_heroInputLock)
        {
            heroPos = _heroKinematicBody.Position;
            heroVel = _heroKinematicBody.Velocity;
        }

        // Gentle baseline metabolic drain while active (1/60s dt)
        const float dt = SimulationConstants.FixedMicroDeltaTime;
        if (!_heroHealth.IsDead)
        {
            _heroNourishment01 = MathF.Max(0.0f, _heroNourishment01 - (0.00035f * dt));
            _heroSleepRest01 = MathF.Max(0.0f, _heroSleepRest01 - (0.00045f * dt));
        }

        // Populate party participants (Hero + pledged companions) into pre-allocated scratch span
        int participantCount = PopulateCampfireParticipants(_campfireParticipantsScratch, heroPos);
        Span<CampfireRestParticipant> partSpan = _campfireParticipantsScratch.AsSpan(0, participantCount);
        Span<CampfireRest> outSpan = _campfireOutcomesScratch.AsSpan(0, participantCount);

        _restCampfireEngine.StepMicroTick(microTick, in _restCampfireSettings, partSpan, outSpan);

        // Apply restorative effects back into authoritative Hero & companion simulation state
        CampfireRest heroOutcome = participantCount > 0 ? outSpan[0] : default;
        if (heroOutcome.IsRestingAtFire || heroOutcome.StackedUniqueBuffCount > 0)
        {
            if (heroOutcome.HealFractionDelta > 0.0f || heroOutcome.PainReliefDelta > 0.0f)
            {
                RestCampfireEngine.ApplyCampfireHealing(ref _heroHealth, heroOutcome.HealFractionDelta, heroOutcome.PainReliefDelta);
            }
            if (heroOutcome.ManaDelta > 0.0f)
            {
                _heroManaCurrent = MathF.Min(_heroManaMax, _heroManaCurrent + heroOutcome.ManaDelta);
            }
            if (heroOutcome.StaminaDelta > 0.0f)
            {
                _heroStaminaCurrent = MathF.Min(_heroStaminaMax, _heroStaminaCurrent + heroOutcome.StaminaDelta);
            }
            if (heroOutcome.NourishDelta > 0.0f)
            {
                _heroNourishment01 = MathF.Min(1.0f, _heroNourishment01 + heroOutcome.NourishDelta);
                _heroSecondsSinceLastDrink = MathF.Max(0.0f, _heroSecondsSinceLastDrink - (heroOutcome.NourishDelta * 120.0f));
            }
            if (heroOutcome.SleepRestDelta > 0.0f)
            {
                _heroSleepRest01 = MathF.Min(1.0f, _heroSleepRest01 + heroOutcome.SleepRestDelta);
            }
        }

        ApplyCompanionCampfireOutcomes(outSpan, participantCount);

        // Step 2+ mile Abyssal Mana Layer & enforce impassable 3x2m TripleBarrier floor
        int hx = (int)MathF.Floor(heroPos.X);
        int hz = (int)MathF.Floor(heroPos.Z);
        int surfaceY = _stratigraphy != null ? _stratigraphy.GetSurfaceElevation(hx, hz) : 64;

        SVector3 clampedPos = heroPos;
        SVector3 clampedVel = heroVel;
        AbyssalManaLayerSnapshot abyssSnap = _abyssalManaLayerEngine.StepMicroTick(
            microTick,
            ref clampedPos,
            ref clampedVel,
            surfaceY,
            in _abyssalManaLayerSettings,
            out AbyssalStratumSample heroAbyssSample);

        if (clampedPos != heroPos || clampedVel != heroVel)
        {
            lock (_heroInputLock)
            {
                _heroKinematicBody.Position = clampedPos;
                _heroKinematicBody.Velocity = clampedVel;
            }
        }

        int probeY = (int)MathF.Floor(surfaceY - _abyssProbeDepthMeters);
        AbyssalStratumSample probeSample = _abyssalManaLayerEngine.SampleStratum(
            hx, probeY, hz, surfaceY, in _abyssalManaLayerSettings);

        RestCampfireSnapshot fireSnap = _restCampfireEngine.BuildSnapshot(microTick, in _restCampfireSettings, in heroOutcome);
        PublishCampfireAndAbyssSnapshot(microTick, in fireSnap, in abyssSnap, in probeSample);
    }

    /// <summary>
    /// Godot main-thread hook (_Process): updates the Campfire &amp; Abyss HUD panel,
    /// renders the procedural voxel/stone/flame campfire geometry, and renders the
    /// procedural AbyssalMagma / PureManaLake / TripleBarrier strata mesh.
    /// </summary>
    public void RenderCampfireAndAbyss()
    {
        if (_campfireAbyssSnapshotBuffer == null) return;
        EnsureCampfireAndAbyssVisuals();

        CampfireAndAbyssSnapshot snap = _campfireAbyssSnapshotBuffer.Current.Data;
        if (!snap.IsInitialized) return;

        UpdateCampfireVisuals(in snap);
        UpdateAbyssStrataVisuals(in snap);
        UpdateCampfireAndAbyssHud(in snap);
    }

    /// <summary>
    /// Command chat handler for <c>/campfire</c>, <c>/camp</c>, and <c>/abyss</c>.
    /// </summary>
    public bool TryHandleCampfireAndAbyssCommand(string verb, string[] parts)
    {
        switch (verb)
        {
            case "/campfire":
            case "/camp":
            {
                string sub = parts.Length >= 2 ? parts[1].ToLowerInvariant() : "light";
                if (sub == "light" || sub == "place")
                {
                    _pendingCampfireAbyssRequests.Enqueue(new CampfireAbyssRequest(CampfireAbyssRequestKind.LightCampfireAtHero));
                    _commandChat?.AddLogMessage("[color=#ffab40]🔥 RestCampfire:[/color] Lighting party campfire at Hero position & beginning rest.");
                }
                else if (sub == "rest" || sub == "sleep")
                {
                    _pendingCampfireAbyssRequests.Enqueue(new CampfireAbyssRequest(CampfireAbyssRequestKind.ToggleHeroRest));
                    _commandChat?.AddLogMessage("[color=#ffd54f]⛺ CampfireRest:[/color] Toggled campfire resting / sleep state.");
                }
                else if (sub == "fuel")
                {
                    _pendingCampfireAbyssRequests.Enqueue(new CampfireAbyssRequest(CampfireAbyssRequestKind.AddCampfireFuel, 300.0f));
                    _commandChat?.AddLogMessage("[color=#ffb74d]🪵 RestCampfire:[/color] Added 300s fuel to campfire.");
                }
                else if (sub == "party" || sub == "gather")
                {
                    _pendingCampfireAbyssRequests.Enqueue(new CampfireAbyssRequest(CampfireAbyssRequestKind.GatherPartyToFire));
                    _commandChat?.AddLogMessage("[color=#a5d6a7]🛡️ CampfireBuff:[/color] Toggled party campfire gathering for unique stacked buffs.");
                }
                else if (sub == "extinguish" || sub == "out")
                {
                    _pendingCampfireAbyssRequests.Enqueue(new CampfireAbyssRequest(CampfireAbyssRequestKind.ExtinguishCampfire));
                    _commandChat?.AddLogMessage("[color=#b0bec5]💨 RestCampfire:[/color] Extinguished active campfire.");
                }
                else
                {
                    _pendingCampfireAbyssRequests.Enqueue(new CampfireAbyssRequest(CampfireAbyssRequestKind.TogglePanel));
                }
                return true;
            }
            case "/abyss":
            {
                string sub = parts.Length >= 2 ? parts[1].ToLowerInvariant() : "toggle";
                if (sub == "probe" && parts.Length >= 3 && float.TryParse(parts[2], out float depthM))
                {
                    _pendingCampfireAbyssRequests.Enqueue(new CampfireAbyssRequest(CampfireAbyssRequestKind.SetAbyssProbeDepth, depthM));
                    _commandChat?.AddLogMessage($"[color=#ce93d8]🌋 AbyssalMagma:[/color] Probing abyssal stratum at {depthM:F1}m depth.");
                }
                else if (sub == "view" || sub == "diorama" || sub == "strata")
                {
                    _pendingCampfireAbyssRequests.Enqueue(new CampfireAbyssRequest(CampfireAbyssRequestKind.ToggleAbyssDiorama));
                    _commandChat?.AddLogMessage("[color=#ba68c8]🔮 PureManaLake & TripleBarrier:[/color] Toggled 2+ mile abyssal strata diorama.");
                }
                else
                {
                    _pendingCampfireAbyssRequests.Enqueue(new CampfireAbyssRequest(CampfireAbyssRequestKind.TogglePanel));
                }
                return true;
            }
            default:
                return false;
        }
    }

    private void DrainCampfireAndAbyssRequests()
    {
        if (_isRadialHollowEarthMode) return;

        SVector3 heroPos;
        lock (_heroInputLock)
        {
            heroPos = _heroKinematicBody.Position;
        }

        while (_pendingCampfireAbyssRequests.TryDequeue(out CampfireAbyssRequest req))
        {
            switch (req.Kind)
            {
                case CampfireAbyssRequestKind.TogglePanel:
                    _campfireAbyssPanelDesiredVisible = !_campfireAbyssPanelDesiredVisible;
                    break;
                case CampfireAbyssRequestKind.LightCampfireAtHero:
                {
                    SVector3 firePos = heroPos + new SVector3(1.6f, 0.0f, 0.0f);
                    if (_stratigraphy != null)
                    {
                        int fx = (int)MathF.Floor(firePos.X);
                        int fz = (int)MathF.Floor(firePos.Z);
                        int surf = _stratigraphy.GetSurfaceElevation(fx, fz);
                        if (MathF.Abs(firePos.Y - surf) <= 6.0f)
                        {
                            firePos.Y = surf + 1.0f;
                        }
                    }
                    _restCampfireEngine.TryLightCampfire(firePos, CampfireHeroEntityId, in _restCampfireSettings, out _, voxelWorld: _voxelWorld);
                    _heroWantsCampfireRest = true;
                    _partyGathersAtCampfire = true;
                    _campfireAbyssPanelDesiredVisible = true;
                    break;
                }
                case CampfireAbyssRequestKind.ToggleHeroRest:
                    _heroWantsCampfireRest = !_heroWantsCampfireRest;
                    break;
                case CampfireAbyssRequestKind.AddCampfireFuel:
                {
                    var fires = _restCampfireEngine.GetCampfires();
                    if (fires.Length > 0)
                    {
                        _restCampfireEngine.TryAddFuel(fires[0].CampfireId, req.Value > 0.0f ? req.Value : 300.0f, in _restCampfireSettings);
                    }
                    break;
                }
                case CampfireAbyssRequestKind.ExtinguishCampfire:
                {
                    var fires = _restCampfireEngine.GetCampfires();
                    if (fires.Length > 0)
                    {
                        _restCampfireEngine.TryExtinguishCampfire(fires[0].CampfireId);
                    }
                    _heroWantsCampfireRest = false;
                    break;
                }
                case CampfireAbyssRequestKind.GatherPartyToFire:
                    _partyGathersAtCampfire = !_partyGathersAtCampfire;
                    break;
                case CampfireAbyssRequestKind.ToggleAbyssDiorama:
                    _abyssDioramaDesiredVisible = !_abyssDioramaDesiredVisible;
                    _campfireAbyssPanelDesiredVisible = true;
                    break;
                case CampfireAbyssRequestKind.SetAbyssProbeDepth:
                    _abyssProbeDepthMeters = Math.Clamp(req.Value, 0.0f, 4000.0f);
                    _campfireAbyssPanelDesiredVisible = true;
                    break;
            }
        }
    }

    private int PopulateCampfireParticipants(CampfireRestParticipant[] buffer, SVector3 heroPos)
    {
        int count = 0;
        buffer[count++] = new CampfireRestParticipant
        {
            EntityId = CampfireHeroEntityId,
            Position = heroPos,
            IsAlive = !_heroHealth.IsDead,
            IsPlayer = true,
            WantsToRest = _heroWantsCampfireRest,
            PreferredBuffKind = CampfireBuffKind.HearthWarmth,
            TraitSignature = 1U,
            HealthFraction01 = _heroHealth.GetOverallHealthFraction(),
            ManaCurrent = _heroManaCurrent,
            ManaMax = _heroManaMax,
            StaminaCurrent = _heroStaminaCurrent,
            StaminaMax = _heroStaminaMax,
            Nourishment01 = _heroNourishment01,
            SleepRest01 = _heroSleepRest01
        };

        if (_companionRoster != null)
        {
            var fires = _restCampfireEngine.GetCampfires();
            bool hasLitFire = fires.Length > 0 && fires[0].IsLit;
            SVector3 firePos = hasLitFire ? fires[0].Position : heroPos;

            int limit = Math.Min(_companionRoster.Count, buffer.Length - 1);
            for (int i = 0; i < limit; i++)
            {
                if (_companionRoster.GetOath(i) != CompanionOathState.Pledged) continue;
                var needs = _companionRoster.GetNeeds(i);
                SVector3 cPos = _partyGathersAtCampfire && hasLitFire
                    ? firePos + new SVector3(MathF.Cos(i * 1.1f) * 2.1f, 0.0f, MathF.Sin(i * 1.1f) * 2.1f)
                    : _companionRoster.GetPosition(i);

                bool wantsRest = _partyGathersAtCampfire || needs.RestEnergy < 0.75f || needs.FoodSaturation < 0.75f;
                buffer[count++] = new CampfireRestParticipant
                {
                    EntityId = CampfireCompanionBaseEntityId + (ulong)i,
                    Position = cPos,
                    IsAlive = !_companionRoster.GetHealth(i).IsDead,
                    IsPlayer = false,
                    WantsToRest = wantsRest,
                    PreferredBuffKind = (CampfireBuffKind)(2 + (i % 7)),
                    TraitSignature = (uint)(i + 17),
                    HealthFraction01 = _companionRoster.GetHealth(i).GetOverallHealthFraction(),
                    ManaCurrent = 50.0f,
                    ManaMax = 50.0f,
                    StaminaCurrent = 80.0f,
                    StaminaMax = 80.0f,
                    Nourishment01 = needs.FoodSaturation,
                    SleepRest01 = needs.RestEnergy
                };
            }
        }

        return count;
    }

    private void ApplyCompanionCampfireOutcomes(ReadOnlySpan<CampfireRest> outcomes, int count)
    {
        if (_companionRoster == null) return;
        for (int i = 1; i < count; i++)
        {
            ref readonly CampfireRest o = ref outcomes[i];
            if (!o.IsRestingAtFire) continue;
            if (o.EntityId < CampfireCompanionBaseEntityId) continue;

            int companionIdx = (int)(o.EntityId - CampfireCompanionBaseEntityId);
            if ((uint)companionIdx >= (uint)_companionRoster.Count) continue;

            ref var cHealth = ref _companionRoster.GetHealth(companionIdx);
            RestCampfireEngine.ApplyCampfireHealing(ref cHealth, o.HealFractionDelta, o.PainReliefDelta);
            RestCampfireEngine.ApplyCampfireRestToNeeds(
                _companionRoster.GetNeeds(companionIdx),
                o.NourishDelta,
                o.SleepRestDelta,
                o.CountsAsSleep);
        }
    }

    private void PublishCampfireAndAbyssSnapshot(
        ulong microTick,
        in RestCampfireSnapshot fireSnap,
        in AbyssalManaLayerSnapshot abyssSnap,
        in AbyssalStratumSample probeSample)
    {
        if (_campfireAbyssSnapshotBuffer == null) return;
        _campfireAbyssBufIdx = (_campfireAbyssBufIdx + 1) & 1;
        CampfireAndAbyssSnapshotFrame frame = _campfireAbyssSnapshotBuffers[_campfireAbyssBufIdx];

        frame.Data = new CampfireAndAbyssSnapshot
        {
            Campfire = fireSnap,
            Abyss = abyssSnap,
            AbyssProbeSample = probeSample,
            HeroNourishment01 = _heroNourishment01,
            HeroSleepRest01 = _heroSleepRest01,
            HeroHealthFraction01 = _heroHealth.GetOverallHealthFraction(),
            HeroManaCurrent = _heroManaCurrent,
            HeroStaminaCurrent = _heroStaminaCurrent,
            AbyssProbeDepthMeters = _abyssProbeDepthMeters,
            HeroWantsRest = _heroWantsCampfireRest,
            PanelVisible = _campfireAbyssPanelDesiredVisible,
            AbyssDioramaVisible = _abyssDioramaDesiredVisible,
            IsInitialized = true
        };

        _campfireAbyssSnapshotBuffer.Publish(frame);
    }

    private void EnsureCampfireAndAbyssVisuals()
    {
        if (_campfireAbyssCanvas == null)
        {
            _campfireAbyssCanvas = new CanvasLayer { Name = "CampfireAndAbyssCanvas", Layer = 18 };
            _campfireAbyssPanel = new PanelContainer
            {
                Name = "CampfireAndAbyssPanel",
                Position = new Vector2(18.0f, 340.0f),
                CustomMinimumSize = new Vector2(440.0f, 220.0f),
                Visible = false
            };

            var style = new StyleBoxFlat
            {
                BgColor = new Color(0.08f, 0.06f, 0.12f, 0.90f),
                BorderColor = new Color(0.85f, 0.50f, 0.25f, 0.95f),
                BorderWidthTop = 2,
                BorderWidthBottom = 2,
                BorderWidthLeft = 2,
                BorderWidthRight = 2,
                ContentMarginLeft = 12,
                ContentMarginRight = 12,
                ContentMarginTop = 10,
                ContentMarginBottom = 10
            };
            _campfireAbyssPanel.AddThemeStyleboxOverride("panel", style);

            var vbox = new VBoxContainer();
            vbox.AddThemeConstantOverride("separation", 6);
            vbox.AddChild(new Label { Text = "Campfire Rest & Abyssal Strata (REQ-PRT-04 / REQ-PRT-05)" });

            _campfireStatusLabel = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart };
            vbox.AddChild(_campfireStatusLabel);

            _campfireBuffsLabel = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart };
            vbox.AddChild(_campfireBuffsLabel);

            _abyssStatusLabel = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart };
            vbox.AddChild(_abyssStatusLabel);

            var row = new HBoxContainer();
            row.AddThemeConstantOverride("separation", 6);

            _campfireLightBtn = new Button { Text = "Light Fire" };
            _campfireLightBtn.Pressed += () =>
                _pendingCampfireAbyssRequests.Enqueue(new CampfireAbyssRequest(CampfireAbyssRequestKind.LightCampfireAtHero));
            row.AddChild(_campfireLightBtn);

            _campfireRestBtn = new Button { Text = "Rest / Sleep" };
            _campfireRestBtn.Pressed += () =>
                _pendingCampfireAbyssRequests.Enqueue(new CampfireAbyssRequest(CampfireAbyssRequestKind.ToggleHeroRest));
            row.AddChild(_campfireRestBtn);

            _campfireFuelBtn = new Button { Text = "+Fuel" };
            _campfireFuelBtn.Pressed += () =>
                _pendingCampfireAbyssRequests.Enqueue(new CampfireAbyssRequest(CampfireAbyssRequestKind.AddCampfireFuel, 300.0f));
            row.AddChild(_campfireFuelBtn);

            _abyssViewBtn = new Button { Text = "Abyss Strata" };
            _abyssViewBtn.Pressed += () =>
                _pendingCampfireAbyssRequests.Enqueue(new CampfireAbyssRequest(CampfireAbyssRequestKind.ToggleAbyssDiorama));
            row.AddChild(_abyssViewBtn);

            _campfireCloseBtn = new Button { Text = "Close" };
            _campfireCloseBtn.Pressed += () =>
                _pendingCampfireAbyssRequests.Enqueue(new CampfireAbyssRequest(CampfireAbyssRequestKind.TogglePanel));
            row.AddChild(_campfireCloseBtn);

            vbox.AddChild(row);
            _campfireAbyssPanel.AddChild(vbox);
            _campfireAbyssCanvas.AddChild(_campfireAbyssPanel);
            AddChild(_campfireAbyssCanvas);
        }

        if (_campfireHearthMesh == null)
        {
            _campfireHearthMaterial = new StandardMaterial3D
            {
                VertexColorUseAsAlbedo = true,
                Roughness = 0.85f,
                CullMode = BaseMaterial3D.CullModeEnum.Back
            };

            _campfireHearthMesh = new MeshInstance3D
            {
                Name = "RestCampfireHearthMesh",
                Mesh = BuildProceduralCampfireHearthMesh(),
                MaterialOverride = _campfireHearthMaterial,
                Visible = false
            };
            AddChild(_campfireHearthMesh);

            _campfireFlameMaterial = new StandardMaterial3D
            {
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                VertexColorUseAsAlbedo = true,
                EmissionEnabled = true,
                Emission = new Color(1.0f, 0.48f, 0.14f),
                EmissionEnergyMultiplier = 2.4f,
                CullMode = BaseMaterial3D.CullModeEnum.Back
            };

            _campfireFlameMesh = new MeshInstance3D
            {
                Name = "RestCampfireFlameMesh",
                Mesh = BuildProceduralCampfireFlameMesh(),
                MaterialOverride = _campfireFlameMaterial,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                Visible = false
            };
            AddChild(_campfireFlameMesh);

            _campfireLight = new OmniLight3D
            {
                Name = "RestCampfireOmniLight",
                LightColor = new Color(1.0f, 0.62f, 0.25f),
                LightEnergy = 2.6f,
                OmniRange = 9.0f,
                Visible = false
            };
            AddChild(_campfireLight);
        }

        if (_abyssStrataRoot == null)
        {
            _abyssStrataRoot = new Node3D { Name = "AbyssalManaLayerStrata", Visible = false };

            _abyssMagmaMaterial = new StandardMaterial3D
            {
                VertexColorUseAsAlbedo = true,
                EmissionEnabled = true,
                Emission = new Color(0.68f, 0.16f, 0.95f),
                EmissionEnergyMultiplier = 2.2f,
                Roughness = 0.35f,
                CullMode = BaseMaterial3D.CullModeEnum.Back
            };
            _abyssMagmaPoolMesh = new MeshInstance3D
            {
                Name = "AbyssalMagmaPoolMesh",
                Mesh = BuildProceduralAbyssalMagmaAndCrustMesh(),
                MaterialOverride = _abyssMagmaMaterial
            };
            _abyssStrataRoot.AddChild(_abyssMagmaPoolMesh);

            _abyssManaLakeMaterial = new StandardMaterial3D
            {
                VertexColorUseAsAlbedo = true,
                EmissionEnabled = true,
                Emission = new Color(0.40f, 0.22f, 1.0f),
                EmissionEnergyMultiplier = 2.6f,
                Roughness = 0.15f,
                CullMode = BaseMaterial3D.CullModeEnum.Back
            };
            _abyssManaLakeMesh = new MeshInstance3D
            {
                Name = "PureManaLakeMesh",
                Mesh = BuildProceduralPureManaLakeMesh(),
                MaterialOverride = _abyssManaLakeMaterial
            };
            _abyssStrataRoot.AddChild(_abyssManaLakeMesh);

            _abyssTripleBarrierMaterial = new StandardMaterial3D
            {
                VertexColorUseAsAlbedo = true,
                Roughness = 0.92f,
                Metallic = 0.25f,
                CullMode = BaseMaterial3D.CullModeEnum.Back
            };
            _abyssTripleBarrierMesh = new MeshInstance3D
            {
                Name = "TripleBarrierFloorMesh",
                Mesh = BuildProceduralTripleBarrierMesh(),
                MaterialOverride = _abyssTripleBarrierMaterial
            };
            _abyssStrataRoot.AddChild(_abyssTripleBarrierMesh);

            _abyssMagmaGlowLight = new OmniLight3D
            {
                Name = "AbyssalMagmaPurpleGlowLight",
                LightColor = new Color(0.72f, 0.22f, 1.0f),
                LightEnergy = 3.2f,
                OmniRange = 28.0f
            };
            _abyssStrataRoot.AddChild(_abyssMagmaGlowLight);

            AddChild(_abyssStrataRoot);
        }
    }

    private void UpdateCampfireVisuals(in CampfireAndAbyssSnapshot snap)
    {
        if (_campfireHearthMesh == null || _campfireFlameMesh == null || _campfireLight == null) return;

        bool hasFire = snap.Campfire.ActiveCampfireCount > 0;
        _campfireHearthMesh.Visible = hasFire;
        _campfireFlameMesh.Visible = hasFire && snap.Campfire.PrimaryIsLit;
        _campfireLight.Visible = hasFire && snap.Campfire.PrimaryIsLit;
        if (!hasFire) return;

        Vector3 firePos = new(
            snap.Campfire.PrimaryCampfirePosition.X,
            snap.Campfire.PrimaryCampfirePosition.Y,
            snap.Campfire.PrimaryCampfirePosition.Z);

        _campfireHearthMesh.Position = firePos;
        _campfireFlameMesh.Position = firePos + new Vector3(0.0f, 0.18f, 0.0f);
        float flicker = snap.Campfire.PrimaryFlameFlicker01;
        float flameScaleY = 0.75f + 0.55f * flicker;
        float flameScaleXZ = 0.85f + 0.25f * flicker;
        _campfireFlameMesh.Scale = new Vector3(flameScaleXZ, flameScaleY, flameScaleXZ);
        _campfireFlameMesh.Rotation = new Vector3(0.0f, (snap.Campfire.MicroTick % 240UL) * (MathF.Tau / 240.0f), 0.0f);

        _campfireLight.Position = firePos + new Vector3(0.0f, 1.15f, 0.0f);
        _campfireLight.LightEnergy = 1.6f + 1.8f * flicker;
    }

    private void UpdateAbyssStrataVisuals(in CampfireAndAbyssSnapshot snap)
    {
        if (_abyssStrataRoot == null) return;

        bool showWorldAbyss = snap.Abyss.IsInAbyssalZone;
        bool visible = showWorldAbyss || snap.AbyssDioramaVisible;
        _abyssStrataRoot.Visible = visible;
        if (!visible) return;

        if (showWorldAbyss)
        {
            if (_isRadialHollowEarthMode) return;

        SVector3 heroPos;
            lock (_heroInputLock) heroPos = _heroKinematicBody.Position;
            _abyssStrataRoot.Position = new Vector3(heroPos.X, snap.Abyss.AbyssalMagmaHorizonWorldY, heroPos.Z);
            _abyssStrataRoot.Scale = Vector3.One;
        }
        else
        {
            // Diorama cutaway preview near Hero (scaled 1:10 vertically so 100m magma->triple-barrier gap fits cleanly in view)
            if (_isRadialHollowEarthMode) return;

        SVector3 heroPos;
            lock (_heroInputLock) heroPos = _heroKinematicBody.Position;
            _abyssStrataRoot.Position = new Vector3(heroPos.X + 8.0f, heroPos.Y + 6.0f, heroPos.Z + 8.0f);
            _abyssStrataRoot.Scale = new Vector3(0.35f, 0.08f, 0.35f);
        }

        if (_abyssMagmaMaterial != null)
        {
            _abyssMagmaMaterial.EmissionEnergyMultiplier = 1.8f + 1.1f * snap.Abyss.MagmaPulsePhase01;
        }
    }

    private void UpdateCampfireAndAbyssHud(in CampfireAndAbyssSnapshot snap)
    {
        if (_campfireAbyssPanel == null) return;
        _campfireAbyssPanel.Visible = snap.PanelVisible || snap.Campfire.HeroIsRestingAtFire || snap.Abyss.IsInAbyssalZone;
        if (!_campfireAbyssPanel.Visible) return;

        if (_campfireStatusLabel != null)
        {
            string restState = snap.Campfire.HeroIsRestingAtFire
                ? (snap.Campfire.HeroCountsAsSleep ? "RESTING (Counts as Sleep)" : "RESTING")
                : (snap.HeroWantsRest ? "Seeking Lit Fire" : "Active");
            _campfireStatusLabel.Text =
                $"Campfire: {(snap.Campfire.PrimaryIsLit ? "LIT" : "OUT")} ({snap.Campfire.PrimaryFuelSecondsRemaining:F0}s fuel) | " +
                $"State: {restState} | Party at fire: {snap.Campfire.TotalRestingPartyMembers}\n" +
                $"Hero HP {snap.HeroHealthFraction01:P0} · Mana {snap.HeroManaCurrent:F0} · Stam {snap.HeroStaminaCurrent:F0} · " +
                $"Nourish {snap.HeroNourishment01:P0} · Sleep {snap.HeroSleepRest01:P0}";
        }

        if (_campfireBuffsLabel != null)
        {
            _campfireBuffsLabel.Text =
                $"Stacked Party Buffs: {snap.Campfire.PrimaryStackedBuffCount} unique (x{snap.Campfire.PrimaryBuffMultiplier:F2} potency) | " +
                $"Mask: 0x{snap.Campfire.PrimaryBuffMask:X2} | " +
                $"Rates/s: +HP {snap.Campfire.HeroHealRatePerSec * 100.0f:F1}% · +Mana {snap.Campfire.HeroManaRatePerSec:F1} · +Stam {snap.Campfire.HeroStaminaRatePerSec:F1}";
        }

        if (_abyssStatusLabel != null)
        {
            _abyssStatusLabel.Text =
                $"Abyssal Strata (2+ mi): Hero Depth {snap.Abyss.HeroDepthMeters:F1}m ({snap.Abyss.HeroZone}) | " +
                $"Probe@{snap.AbyssProbeDepthMeters:F0}m -> {snap.AbyssProbeSample.Zone} (Mana {snap.AbyssProbeSample.ManaConcentration01:P0})\n" +
                $"AbyssalMagma Y={snap.Abyss.AbyssalMagmaHorizonWorldY:F0} · PureManaLake Y={snap.Abyss.PureManaLakeTopWorldY:F0} · " +
                $"TripleBarrier (3x2m @ -100m) Y={snap.Abyss.TripleBarrierTopWorldY:F0}..{snap.Abyss.TripleBarrierBottomWorldY:F0} (Clamps: {snap.Abyss.TripleBarrierClampCount})";
        }
    }

    // --- Procedural Voxel / Strata Geometry Builders (zero BoxMesh/SphereMesh, strict CW winding + cull_back) ---

    private static ArrayMesh BuildProceduralCampfireHearthMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        Color stoneColor = new(0.45f, 0.43f, 0.46f);
        Color emberColor = new(0.92f, 0.34f, 0.10f);
        Color logColor = new(0.32f, 0.19f, 0.10f);

        // 8 radial stone hearth blocks on ground plane
        for (int i = 0; i < 8; i++)
        {
            float ang = i * (MathF.Tau / 8.0f);
            Vector3 center = new(MathF.Cos(ang) * 0.62f, 0.11f, MathF.Sin(ang) * 0.62f);
            EmitProceduralVoxelPrismCw(st, center, new Vector3(0.18f, 0.11f, 0.18f), stoneColor);
        }

        // Ember ash bed
        EmitProceduralVoxelPrismCw(st, new Vector3(0.0f, 0.05f, 0.0f), new Vector3(0.42f, 0.05f, 0.42f), emberColor);

        // Crossed timber logs
        EmitProceduralVoxelPrismCw(st, new Vector3(0.0f, 0.16f, 0.0f), new Vector3(0.46f, 0.07f, 0.09f), logColor);
        EmitProceduralVoxelPrismCw(st, new Vector3(0.0f, 0.22f, 0.0f), new Vector3(0.09f, 0.07f, 0.46f), logColor);

        return st.Commit();
    }

    private static ArrayMesh BuildProceduralCampfireFlameMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        Color outerFlame = new(1.0f, 0.42f, 0.08f);
        Color coreFlame = new(1.0f, 0.88f, 0.35f);

        EmitProceduralPyramidSpireCw(st, Vector3.Zero, radius: 0.34f, height: 0.78f, outerFlame);
        EmitProceduralPyramidSpireCw(st, new Vector3(0.0f, 0.05f, 0.0f), radius: 0.18f, height: 0.56f, coreFlame);

        return st.Commit();
    }

    private static ArrayMesh BuildProceduralAbyssalMagmaAndCrustMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        Color purpleMagma = new(0.76f, 0.22f, 0.98f);
        Color obsidianShelf = new(0.14f, 0.10f, 0.20f);

        // Magma horizon at local Y = 0..-14m (connected glowing purple magma pools + obsidian shelves)
        EmitProceduralVoxelPrismCw(st, new Vector3(0.0f, -7.0f, 0.0f), new Vector3(14.0f, 7.0f, 14.0f), purpleMagma);
        EmitProceduralVoxelPrismCw(st, new Vector3(-11.0f, -2.0f, -9.0f), new Vector3(3.5f, 2.5f, 3.5f), obsidianShelf);
        EmitProceduralVoxelPrismCw(st, new Vector3(10.5f, -1.8f, 10.0f), new Vector3(3.2f, 2.2f, 3.8f), obsidianShelf);

        return st.Commit();
    }

    private static ArrayMesh BuildProceduralPureManaLakeMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        Color manaLake = new(0.44f, 0.26f, 1.0f);
        // Pure mana lake sits beneath the magma layer (Y = -14m down to -98m)
        EmitProceduralVoxelPrismCw(st, new Vector3(0.0f, -56.0f, 0.0f), new Vector3(15.0f, 42.0f, 15.0f), manaLake);

        return st.Commit();
    }

    private static ArrayMesh BuildProceduralTripleBarrierMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        Color barrierColor = new(0.24f, 0.20f, 0.30f);
        // 3 impassable barrier walls spaced 2m apart at 100m below magma: Y = -100m, -102m, -104m
        for (int w = 0; w < 3; w++)
        {
            float y = -100.0f - (w * 2.0f);
            EmitProceduralVoxelPrismCw(st, new Vector3(0.0f, y, 0.0f), new Vector3(16.0f, 0.5f, 16.0f), barrierColor);
        }

        return st.Commit();
    }

    private static void EmitProceduralPyramidSpireCw(SurfaceTool st, Vector3 baseCenter, float radius, float height, Color col)
    {
        Vector3 apex = baseCenter + new Vector3(0.0f, height, 0.0f);
        Vector3 p0 = baseCenter + new Vector3(radius, 0.0f, 0.0f);
        Vector3 p1 = baseCenter + new Vector3(0.0f, 0.0f, radius);
        Vector3 p2 = baseCenter + new Vector3(-radius, 0.0f, 0.0f);
        Vector3 p3 = baseCenter + new Vector3(0.0f, 0.0f, -radius);

        EmitTriCw(st, apex, p0, p1, new Vector3(1.0f, 0.35f, 1.0f).Normalized(), col);
        EmitTriCw(st, apex, p1, p2, new Vector3(-1.0f, 0.35f, 1.0f).Normalized(), col);
        EmitTriCw(st, apex, p2, p3, new Vector3(-1.0f, 0.35f, -1.0f).Normalized(), col);
        EmitTriCw(st, apex, p3, p0, new Vector3(1.0f, 0.35f, -1.0f).Normalized(), col);
        EmitQuadCw(st, p0, p3, p2, p1, Vector3.Down, col);
    }

    private static void EmitProceduralVoxelPrismCw(SurfaceTool st, Vector3 center, Vector3 halfExtents, Color col)
    {
        Vector3 min = center - halfExtents;
        Vector3 max = center + halfExtents;

        Vector3 v000 = new(min.X, min.Y, min.Z);
        Vector3 v100 = new(max.X, min.Y, min.Z);
        Vector3 v110 = new(max.X, max.Y, min.Z);
        Vector3 v010 = new(min.X, max.Y, min.Z);
        Vector3 v001 = new(min.X, min.Y, max.Z);
        Vector3 v101 = new(max.X, min.Y, max.Z);
        Vector3 v111 = new(max.X, max.Y, max.Z);
        Vector3 v011 = new(min.X, max.Y, max.Z);

        EmitQuadCw(st, v010, v110, v111, v011, Vector3.Up, col);      // +Y
        EmitQuadCw(st, v001, v101, v100, v000, Vector3.Down, col);    // -Y
        EmitQuadCw(st, v100, v101, v111, v110, Vector3.Right, col);   // +X
        EmitQuadCw(st, v001, v000, v010, v011, Vector3.Left, col);    // -X
        EmitQuadCw(st, v001, v011, v111, v101, Vector3.Back, col);    // +Z
        EmitQuadCw(st, v100, v110, v010, v000, Vector3.Forward, col); // -Z
    }

    private static void EmitQuadCw(SurfaceTool st, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 outwardNormal, Color col)
    {
        EmitTriCw(st, a, b, c, outwardNormal, col);
        EmitTriCw(st, a, c, d, outwardNormal, col);
    }

    private static void EmitTriCw(SurfaceTool st, Vector3 a, Vector3 b, Vector3 c, Vector3 outwardNormal, Color col)
    {
        // Godot 4 uses clockwise (CW) front-face winding: (b - a) x (c - a) points OPPOSITE outwardNormal.
        Vector3 cross = (b - a).Cross(c - a);
        if (cross.Dot(outwardNormal) > 0.0f)
        {
            (b, c) = (c, b);
        }

        st.SetColor(col); st.SetNormal(outwardNormal); st.AddVertex(a);
        st.SetColor(col); st.SetNormal(outwardNormal); st.AddVertex(b);
        st.SetColor(col); st.SetNormal(outwardNormal); st.AddVertex(c);
    }
}
