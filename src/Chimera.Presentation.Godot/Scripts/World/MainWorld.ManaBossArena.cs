using System;
using System.Collections.Concurrent;
using System.Globalization;
using Godot;
using Chimera.Core.Abyssal;
using Chimera.Core.Common;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Micro.Anatomy;
using Chimera.Core.Physics;
using Chimera.Core.Presentation;
using Chimera.Core.Voxels;
using SQuat = System.Numerics.Quaternion;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Presentation &amp; 60Hz simulation worker bridge for M4A (`REQ-PRT-06` .. `REQ-PRT-07`):
/// - REQ-PRT-06: <see cref="ManaPoisoningAndBossArenaEngine"/> depth mana poisoning (<c>DepthManaDrain</c> /
///   <c>ManaPoisoning</c>) and Spirit Beast <c>ManaAbsorptionRate</c> upgrades extending safe depth and dwell time.
/// - REQ-PRT-07: <c>AdolescentBoss</c> lifecycle (<c>ManaLakeMetamorphosis</c> in <c>PureManaLake</c> ->
///   emergence to <c>AbyssalMagma</c> territorial arenas -> &lt;50% HP retreat -> opportunistic <c>RivalArenaInvasion</c>
///   strictly when a real player is fighting in a rival arena).
/// Uses lock-free <see cref="DoubleBufferedSnapshot{T}"/>, pre-allocated scratch arrays (0-byte steady-state GC),
/// and procedural <c>ArrayMesh</c> geometry with <c>CullModeEnum.Back</c> + Godot CW winding (zero BoxMesh/SphereMesh).
/// </summary>
public partial class MainWorld
{
    private enum ManaBossArenaRequestKind : byte
    {
        TogglePanel = 0,
        UpgradeSpiritBeast = 1,
        StrikeNearestBoss = 2,
        ParryNearestBoss = 3,
        ToggleSimulatedAbyssDepth = 4,
        SetSimulatedDepth = 5,
        ToggleDiorama = 6,
        EnterArenaCombat = 7,
        ResetSimulation = 8
    }

    private readonly record struct ManaBossArenaRequest(
        ManaBossArenaRequestKind Kind,
        float Value = 0.0f,
        int Index = -1);

    public sealed class ManaBossArenaSnapshotFrame
    {
        public ManaPoisoningAndBossArenaSnapshot Summary;
        public readonly TerritorialBossArena[] Arenas = new TerritorialBossArena[ManaPoisoningAndBossArenaEngine.MaxBosses];
        public readonly ManaLakeMetamorphosis[] Metamorphoses = new ManaLakeMetamorphosis[ManaPoisoningAndBossArenaEngine.MaxBosses];
        public readonly AdolescentBoss[] Bosses = new AdolescentBoss[ManaPoisoningAndBossArenaEngine.MaxBosses];
        public float HeroManaCurrent;
        public float HeroHealthFraction01;
        public float EffectiveEvalDepthMeters;
        public bool UsingSimulatedDepth;
        public bool PanelVisible;
        public bool DioramaVisible;
        public bool IsInitialized;
    }

    // Pure C# Core engine & lock-free DoubleBufferedSnapshot
    private readonly ManaPoisoningAndBossArenaEngine _manaBossArenaEngine = new();
    private ManaPoisoningSettings _manaPoisoningSettings = ManaPoisoningSettings.Default;
    private BossArenaSettings _bossArenaSettings = BossArenaSettings.Default;
    private readonly ConcurrentQueue<ManaBossArenaRequest> _pendingManaBossRequests = new();

    private readonly ManaBossArenaSnapshotFrame[] _manaBossSnapshotBuffers =
    {
        new ManaBossArenaSnapshotFrame(),
        new ManaBossArenaSnapshotFrame()
    };
    private DoubleBufferedSnapshot<ManaBossArenaSnapshotFrame>? _manaBossSnapshotBuffer;
    private int _manaBossSnapshotBufIdx;
    private bool _manaBossInitialized;

    private bool _manaBossPanelDesiredVisible;
    private bool _manaBossDioramaDesiredVisible;
    private bool _manaBossDioramaAnchorCaptured;
    private SVector3 _manaBossDioramaAnchorWorld;
    private bool _manaBossUseSimulatedDepth;
    private float _manaBossSimulatedDepthMeters = 3222.0f;
    private int _manaBossSimulatedArenaIndex = -1;
    private VoxelWorld? _manaBossArenaWorld;

    // Main-thread Godot procedural nodes (strict CW winding + cull_back; zero BoxMesh/SphereMesh)
    private CanvasLayer? _manaBossCanvas;
    private PanelContainer? _manaBossPanel;
    private Label? _manaPoisonStatusLabel;
    private Label? _bossArenaStatusLabel;
    private Label? _bossInvasionLabel;

    private Node3D? _manaBossWorldRoot;
    private MeshInstance3D? _spiritBeastManaConduitMesh;
    private StandardMaterial3D? _spiritBeastManaConduitMaterial;
    private OmniLight3D? _spiritBeastManaLight;

    private readonly MeshInstance3D?[] _bossBodyMeshes = new MeshInstance3D?[ManaPoisoningAndBossArenaEngine.MaxBosses];
    private readonly StandardMaterial3D?[] _bossBodyMaterials = new StandardMaterial3D?[ManaPoisoningAndBossArenaEngine.MaxBosses];
    private readonly MeshInstance3D?[] _bossChrysalisMeshes = new MeshInstance3D?[ManaPoisoningAndBossArenaEngine.MaxBosses];
    private readonly StandardMaterial3D?[] _bossChrysalisMaterials = new StandardMaterial3D?[ManaPoisoningAndBossArenaEngine.MaxBosses];
    private readonly MeshInstance3D?[] _arenaPerimeterMeshes = new MeshInstance3D?[ManaPoisoningAndBossArenaEngine.MaxBosses];
    private StandardMaterial3D? _arenaPerimeterMaterial;

    /// <summary>Latest lock-free snapshot of depth mana poisoning and territorial adolescent boss arenas.</summary>
    public ManaBossArenaSnapshotFrame? LatestManaBossArenaSnapshot =>
        _manaBossSnapshotBuffer?.Current;

    /// <summary>
    /// Startup hook: initializes <see cref="ManaPoisoningAndBossArenaEngine"/> from world seed &amp; surface elevation,
    /// binds lock-free <see cref="DoubleBufferedSnapshot{T}"/>, and schedules procedural visual creation.
    /// </summary>
    public void InitManaBossArena()
    {
        ulong seed = _config.Seed != 0 ? _config.Seed : 0x3249654F4F44954UL;
        _manaPoisoningSettings = ManaPoisoningSettings.Default;
        _bossArenaSettings = BossArenaSettings.Default;

        SVector3 heroPos;
        lock (_heroInputLock)
        {
            heroPos = _heroKinematicBody.Position;
        }

        int hx = (int)MathF.Floor(heroPos.X);
        int hz = (int)MathF.Floor(heroPos.Z);
        int surfaceY = _stratigraphy != null ? _stratigraphy.GetSurfaceElevation(hx, hz) : 64;

        _manaBossArenaEngine.Reset(
            seed ^ 0xA8755B05UL,
            new SVector3(heroPos.X, 0.0f, heroPos.Z),
            surfaceY,
            in _abyssalManaLayerSettings,
            in _manaPoisoningSettings,
            in _bossArenaSettings,
            initialSpiritBeastLevel: 0);

        _manaBossUseSimulatedDepth = false;
        _manaBossSimulatedArenaIndex = -1;
        _manaBossDioramaAnchorCaptured = false;
        EnsureManaBossArenaVoxelWorldBuilt();
        _manaBossSnapshotBuffer ??= new DoubleBufferedSnapshot<ManaBossArenaSnapshotFrame>(_manaBossSnapshotBuffers[0]);

        ManaPoisoningAndBossArenaSnapshot initialSummary = new()
        {
            ArenaCount = _manaBossArenaEngine.ArenaCount,
            BossCount = _manaBossArenaEngine.BossCount,
            HeroCurrentArenaId = -1
        };
        PublishManaBossArenaSnapshot(in initialSummary, surfaceY - heroPos.Y);
        _manaBossInitialized = true;

        if (System.Environment.CurrentManagedThreadId == _mainThreadId)
        {
            EnsureManaBossArenaVisuals();
        }
        else
        {
            Callable.From(EnsureManaBossArenaVisuals).CallDeferred();
        }
    }

    /// <summary>
    /// 60Hz simulation worker hook: drains commands, evaluates depth mana poisoning against Hero mana &amp;
    /// <see cref="PawnHealthSet"/>, steps <see cref="ManaLakeMetamorphosis"/>, <see cref="AdolescentBoss"/>
    /// combat/&lt;50% HP retreat, and opportunistic <see cref="RivalArenaInvasion"/>, then publishes lock-free snapshot.
    /// Zero steady-state heap allocations.
    /// </summary>
    public void StepManaBossArena(ulong microTick)
    {
        if (_isRadialHollowEarthMode) return;

        if (!_manaBossInitialized)
        {
            InitManaBossArena();
        }

        SVector3 heroPos;
        lock (_heroInputLock)
        {
            heroPos = _heroKinematicBody.Position;
        }

        int hx = (int)MathF.Floor(heroPos.X);
        int hz = (int)MathF.Floor(heroPos.Z);
        int surfaceY = _stratigraphy != null ? _stratigraphy.GetSurfaceElevation(hx, hz) : 64;

        DrainManaBossArenaRequests(microTick, heroPos, surfaceY);

        SVector3 evalPos = heroPos;
        if (_manaBossUseSimulatedDepth)
        {
            if (_manaBossSimulatedArenaIndex >= 0 && _manaBossSimulatedArenaIndex < _manaBossArenaEngine.ArenaCount)
            {
                evalPos = _manaBossArenaEngine.GetArenas()[_manaBossSimulatedArenaIndex].CenterPosition;
            }
            else
            {
                evalPos = new SVector3(heroPos.X, surfaceY - _manaBossSimulatedDepthMeters, heroPos.Z);
            }
        }

        int ex = (int)MathF.Floor(evalPos.X);
        int ey = (int)MathF.Floor(evalPos.Y);
        int ez = (int)MathF.Floor(evalPos.Z);
        AbyssalStratumSample evalStratum = _abyssalManaLayerEngine.SampleStratum(
            ex, ey, ez, surfaceY, in _abyssalManaLayerSettings);

        bool realPlayerActive = !_heroHealth.IsDead;
        ManaPoisoningAndBossArenaSnapshot summary = _manaBossArenaEngine.StepMicroTick(
            microTick,
            evalPos,
            realPlayerActive,
            surfaceY,
            in _abyssalManaLayerSettings,
            in evalStratum,
            in _manaPoisoningSettings,
            in _bossArenaSettings,
            ref _heroManaCurrent,
            _heroManaMax,
            ref _heroHealth,
            out int strikingBossIdx,
            out float bossStrikeDamage);

        if (strikingBossIdx >= 0 && bossStrikeDamage > 0.0f && !_heroHealth.IsDead)
        {
            _heroHealth.InflictDamage(PawnBodyPartIndex.Torso, bossStrikeDamage);
        }

        PublishManaBossArenaSnapshot(in summary, surfaceY - evalPos.Y);
    }

    /// <summary>
    /// Godot main-thread hook (_Process): renders Spirit Beast absorption aura, PureManaLake metamorphosis
    /// chrysalis pods, TerritorialBossArena obsidian pillars, AdolescentBoss bodies, and interactive HUD.
    /// Zero steady-state heap allocations.
    /// </summary>
    public void RenderManaBossArena()
    {
        if (_manaBossSnapshotBuffer == null) return;
        EnsureManaBossArenaVisuals();

        ManaBossArenaSnapshotFrame snap = _manaBossSnapshotBuffer.Current;
        if (!snap.IsInitialized) return;

        UpdateSpiritBeastConduitVisuals(in snap.Summary);
        UpdateBossArena3DVisuals(snap);
        UpdateManaBossArenaHud(snap);
    }

    /// <summary>
    /// Command Chat handler for <c>/manaboss</c>, <c>/bossarena</c>, and <c>/poison</c>.
    /// </summary>
    public bool TryHandleManaBossArenaCommand(string verb, string[] parts)
    {
        if (verb != "/manaboss" && verb != "/bossarena" && verb != "/poison")
        {
            return false;
        }

        string sub = parts.Length >= 2 ? parts[1].ToLowerInvariant() : "panel";
        switch (sub)
        {
            case "upgrade":
            case "absorb":
                _pendingManaBossRequests.Enqueue(new ManaBossArenaRequest(ManaBossArenaRequestKind.UpgradeSpiritBeast));
                _commandChat?.AddLogMessage("[color=#4dd0e1]🐾 SpiritBeast:[/color] Upgrading ManaAbsorptionRate to extend safe abyssal depth & dwell time.");
                return true;

            case "strike":
            case "hit":
            {
                float dmg = parts.Length >= 3 && float.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float parsed)
                    ? Math.Clamp(parsed, 10.0f, 5000.0f)
                    : 260.0f;
                _pendingManaBossRequests.Enqueue(new ManaBossArenaRequest(ManaBossArenaRequestKind.StrikeNearestBoss, Value: dmg));
                _commandChat?.AddLogMessage($"[color=#ff8a65]⚔️ AdolescentBoss:[/color] Delivering {dmg:F0} gauntlet damage to active arena boss.");
                return true;
            }

            case "parry":
            {
                float err = parts.Length >= 3 && float.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float parsed)
                    ? parsed
                    : 0.03f;
                _pendingManaBossRequests.Enqueue(new ManaBossArenaRequest(ManaBossArenaRequestKind.ParryNearestBoss, Value: err));
                _commandChat?.AddLogMessage("[color=#81c784]🛡️ MomentumParry:[/color] Executing boss parry timing exchange.");
                return true;
            }

            case "dive":
            case "depth":
            {
                float depthM = parts.Length >= 3 && float.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float parsed)
                    ? Math.Clamp(parsed, 0.0f, 4000.0f)
                    : 3230.0f;
                _pendingManaBossRequests.Enqueue(new ManaBossArenaRequest(ManaBossArenaRequestKind.SetSimulatedDepth, Value: depthM));
                _commandChat?.AddLogMessage($"[color=#ce93d8]🌊 DepthManaDrain:[/color] Evaluating mana poisoning at {depthM:F0}m depth.");
                return true;
            }

            case "enter":
            case "arena":
            {
                int arenaIdx = parts.Length >= 3 && int.TryParse(parts[2], out int parsed) ? parsed : 0;
                _pendingManaBossRequests.Enqueue(new ManaBossArenaRequest(ManaBossArenaRequestKind.EnterArenaCombat, Index: arenaIdx));
                _commandChat?.AddLogMessage($"[color=#ba68c8]🌋 TerritorialArena:[/color] Entering territorial arena #{arenaIdx} for live boss combat.");
                return true;
            }

            case "diorama":
            case "view":
                _pendingManaBossRequests.Enqueue(new ManaBossArenaRequest(ManaBossArenaRequestKind.ToggleDiorama));
                _commandChat?.AddLogMessage("[color=#b39ddb]🔮 ManaBossArena:[/color] Toggled 3D metamorphosis & boss arena diorama.");
                return true;

            case "reset":
                _pendingManaBossRequests.Enqueue(new ManaBossArenaRequest(ManaBossArenaRequestKind.ResetSimulation));
                _commandChat?.AddLogMessage("[color=#b0bec5]↺ ManaBossArena:[/color] Resetting mana poisoning and boss arenas from seed.");
                return true;

            default:
                _pendingManaBossRequests.Enqueue(new ManaBossArenaRequest(ManaBossArenaRequestKind.TogglePanel));
                return true;
        }
    }

    private void DrainManaBossArenaRequests(ulong microTick, SVector3 heroPos, int surfaceY)
    {
        while (_pendingManaBossRequests.TryDequeue(out ManaBossArenaRequest req))
        {
            switch (req.Kind)
            {
                case ManaBossArenaRequestKind.TogglePanel:
                    _manaBossPanelDesiredVisible = !_manaBossPanelDesiredVisible;
                    break;

                case ManaBossArenaRequestKind.UpgradeSpiritBeast:
                {
                    if (!_manaBossArenaEngine.TryUpgradeSpiritBeastAbsorption(ref _heroManaCurrent, in _manaPoisoningSettings, out _))
                    {
                        _manaBossArenaEngine.GrantSpiritBeastAbsorptionUpgrade(in _manaPoisoningSettings);
                    }
                    _manaBossPanelDesiredVisible = true;
                    break;
                }

                case ManaBossArenaRequestKind.StrikeNearestBoss:
                {
                    int targetIdx = FindNearestActiveBossIndex(heroPos);
                    if (targetIdx >= 0)
                    {
                        _manaBossArenaEngine.TryStrikeBoss(
                            targetIdx,
                            req.Value > 0.0f ? req.Value : 240.0f,
                            staggerDelta: 45.0f,
                            microTick,
                            in _bossArenaSettings,
                            out _);
                    }
                    _manaBossPanelDesiredVisible = true;
                    break;
                }

                case ManaBossArenaRequestKind.ParryNearestBoss:
                {
                    int targetIdx = FindNearestActiveBossIndex(heroPos);
                    if (targetIdx >= 0)
                    {
                        _manaBossArenaEngine.TryParryBossStrike(
                            targetIdx,
                            req.Value,
                            parryWindowSeconds: 0.22f,
                            microTick,
                            out _);
                    }
                    break;
                }

                case ManaBossArenaRequestKind.ToggleSimulatedAbyssDepth:
                    _manaBossUseSimulatedDepth = !_manaBossUseSimulatedDepth;
                    if (!_manaBossUseSimulatedDepth) _manaBossSimulatedArenaIndex = -1;
                    _manaBossPanelDesiredVisible = true;
                    break;

                case ManaBossArenaRequestKind.SetSimulatedDepth:
                    _manaBossUseSimulatedDepth = true;
                    _manaBossSimulatedArenaIndex = -1;
                    _manaBossSimulatedDepthMeters = Math.Clamp(req.Value, 0.0f, 4000.0f);
                    _manaBossPanelDesiredVisible = true;
                    break;

                case ManaBossArenaRequestKind.EnterArenaCombat:
                {
                    int arenaIdx = Math.Clamp(req.Index, 0, Math.Max(0, _manaBossArenaEngine.ArenaCount - 1));
                    _manaBossUseSimulatedDepth = true;
                    _manaBossSimulatedArenaIndex = arenaIdx;
                    _manaBossDioramaDesiredVisible = true;
                    _manaBossPanelDesiredVisible = true;
                    break;
                }

                case ManaBossArenaRequestKind.ToggleDiorama:
                    _manaBossDioramaDesiredVisible = !_manaBossDioramaDesiredVisible;
                    if (!_manaBossDioramaDesiredVisible) _manaBossDioramaAnchorCaptured = false;
                    _manaBossPanelDesiredVisible = true;
                    break;

                case ManaBossArenaRequestKind.ResetSimulation:
                {
                    ulong seed = _config.Seed != 0 ? _config.Seed : 0x3249654F4F44954UL;
                    _manaBossArenaEngine.Reset(
                        seed ^ 0xA8755B05UL,
                        new SVector3(heroPos.X, 0.0f, heroPos.Z),
                        surfaceY,
                        in _abyssalManaLayerSettings,
                        in _manaPoisoningSettings,
                        in _bossArenaSettings,
                        initialSpiritBeastLevel: 0);
                    _manaBossUseSimulatedDepth = false;
                    _manaBossSimulatedArenaIndex = -1;
                    _manaBossDioramaAnchorCaptured = false;
                    EnsureManaBossArenaVoxelWorldBuilt();
                    break;
                }
            }
        }
    }

    private int FindNearestActiveBossIndex(SVector3 heroPos)
    {
        SVector3 refPos = heroPos;
        if (_manaBossUseSimulatedDepth && _manaBossSimulatedArenaIndex >= 0 && _manaBossSimulatedArenaIndex < _manaBossArenaEngine.ArenaCount)
        {
            refPos = _manaBossArenaEngine.GetArenas()[_manaBossSimulatedArenaIndex].CenterPosition;
        }

        ReadOnlySpan<AdolescentBoss> bosses = _manaBossArenaEngine.GetBosses();
        int best = -1;
        float bestDistSq = float.MaxValue;
        for (int i = 0; i < bosses.Length; i++)
        {
            if (bosses[i].State is AdolescentBossState.MetamorphosingInManaLake
                or AdolescentBossState.RecoveringInManaLake
                or AdolescentBossState.Defeated)
            {
                continue;
            }

            float dSq = SVector3.DistanceSquared(refPos, bosses[i].Position);
            if (dSq < bestDistSq)
            {
                bestDistSq = dSq;
                best = i;
            }
        }
        return best;
    }

    private void PublishManaBossArenaSnapshot(in ManaPoisoningAndBossArenaSnapshot summary, float evalDepthMeters)
    {
        if (_manaBossSnapshotBuffer == null) return;
        _manaBossSnapshotBufIdx = (_manaBossSnapshotBufIdx + 1) & 1;
        ManaBossArenaSnapshotFrame frame = _manaBossSnapshotBuffers[_manaBossSnapshotBufIdx];

        frame.Summary = summary;
        ReadOnlySpan<TerritorialBossArena> arenas = _manaBossArenaEngine.GetArenas();
        ReadOnlySpan<ManaLakeMetamorphosis> metas = _manaBossArenaEngine.GetMetamorphoses();
        ReadOnlySpan<AdolescentBoss> bosses = _manaBossArenaEngine.GetBosses();

        for (int i = 0; i < arenas.Length; i++) frame.Arenas[i] = arenas[i];
        for (int i = 0; i < metas.Length; i++) frame.Metamorphoses[i] = metas[i];
        for (int i = 0; i < bosses.Length; i++) frame.Bosses[i] = bosses[i];

        frame.HeroManaCurrent = _heroManaCurrent;
        frame.HeroHealthFraction01 = _heroHealth.GetOverallHealthFraction();
        frame.EffectiveEvalDepthMeters = evalDepthMeters;
        frame.UsingSimulatedDepth = _manaBossUseSimulatedDepth;
        frame.PanelVisible = _manaBossPanelDesiredVisible;
        frame.DioramaVisible = _manaBossDioramaDesiredVisible;
        frame.IsInitialized = true;

        _manaBossSnapshotBuffer.Publish(frame);
    }

    private void EnsureManaBossArenaVisuals()
    {
        if (_manaBossCanvas == null)
        {
            _manaBossCanvas = new CanvasLayer { Name = "ManaBossArenaCanvas", Layer = 19 };
            _manaBossPanel = new PanelContainer
            {
                Name = "ManaBossArenaPanel",
                Position = new Vector2(18.0f, 575.0f),
                CustomMinimumSize = new Vector2(490.0f, 225.0f),
                Visible = false
            };

            var style = new StyleBoxFlat
            {
                BgColor = new Color(0.06f, 0.05f, 0.13f, 0.92f),
                BorderColor = new Color(0.55f, 0.30f, 0.95f, 0.95f),
                BorderWidthTop = 2,
                BorderWidthBottom = 2,
                BorderWidthLeft = 2,
                BorderWidthRight = 2,
                ContentMarginLeft = 12,
                ContentMarginRight = 12,
                ContentMarginTop = 10,
                ContentMarginBottom = 10
            };
            _manaBossPanel.AddThemeStyleboxOverride("panel", style);

            var vbox = new VBoxContainer();
            vbox.AddThemeConstantOverride("separation", 5);
            vbox.AddChild(new Label { Text = "Abyssal Mana Poisoning & Territorial Boss Arenas (REQ-PRT-06 / REQ-PRT-07)" });

            _manaPoisonStatusLabel = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart };
            vbox.AddChild(_manaPoisonStatusLabel);

            _bossArenaStatusLabel = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart };
            vbox.AddChild(_bossArenaStatusLabel);

            _bossInvasionLabel = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart };
            vbox.AddChild(_bossInvasionLabel);

            var row = new HBoxContainer();
            row.AddThemeConstantOverride("separation", 6);

            var upgradeBtn = new Button { Text = "Upgrade Absorption" };
            upgradeBtn.Pressed += () =>
                _pendingManaBossRequests.Enqueue(new ManaBossArenaRequest(ManaBossArenaRequestKind.UpgradeSpiritBeast));
            row.AddChild(upgradeBtn);

            var enterBtn = new Button { Text = "Enter Arena #0" };
            enterBtn.Pressed += () =>
                _pendingManaBossRequests.Enqueue(new ManaBossArenaRequest(ManaBossArenaRequestKind.EnterArenaCombat, Index: 0));
            row.AddChild(enterBtn);

            var strikeBtn = new Button { Text = "Strike Boss" };
            strikeBtn.Pressed += () =>
                _pendingManaBossRequests.Enqueue(new ManaBossArenaRequest(ManaBossArenaRequestKind.StrikeNearestBoss, Value: 260.0f));
            row.AddChild(strikeBtn);

            var dioramaBtn = new Button { Text = "3D Diorama" };
            dioramaBtn.Pressed += () =>
                _pendingManaBossRequests.Enqueue(new ManaBossArenaRequest(ManaBossArenaRequestKind.ToggleDiorama));
            row.AddChild(dioramaBtn);

            var closeBtn = new Button { Text = "Close" };
            closeBtn.Pressed += () =>
                _pendingManaBossRequests.Enqueue(new ManaBossArenaRequest(ManaBossArenaRequestKind.TogglePanel));
            row.AddChild(closeBtn);

            vbox.AddChild(row);
            _manaBossPanel.AddChild(vbox);
            _manaBossCanvas.AddChild(_manaBossPanel);
            AddChild(_manaBossCanvas);
        }

        if (_spiritBeastManaConduitMesh == null)
        {
            _spiritBeastManaConduitMaterial = new StandardMaterial3D
            {
                VertexColorUseAsAlbedo = true,
                EmissionEnabled = true,
                Emission = new Color(0.28f, 0.88f, 0.96f),
                EmissionEnergyMultiplier = 1.9f,
                Roughness = 0.25f,
                CullMode = BaseMaterial3D.CullModeEnum.Back
            };

            _spiritBeastManaConduitMesh = new MeshInstance3D
            {
                Name = "SpiritBeastManaConduitMesh",
                Mesh = BuildProceduralSpiritBeastConduitMesh(),
                MaterialOverride = _spiritBeastManaConduitMaterial,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                Visible = true
            };
            AddChild(_spiritBeastManaConduitMesh);

            _spiritBeastManaLight = new OmniLight3D
            {
                Name = "SpiritBeastManaLight",
                LightColor = new Color(0.32f, 0.88f, 1.0f),
                LightEnergy = 1.2f,
                OmniRange = 6.5f
            };
            AddChild(_spiritBeastManaLight);
        }

        if (_manaBossWorldRoot == null)
        {
            _manaBossWorldRoot = new Node3D { Name = "ManaBossArenaRoot", Visible = false };
            _arenaPerimeterMaterial = new StandardMaterial3D
            {
                VertexColorUseAsAlbedo = true,
                Roughness = 0.82f,
                Metallic = 0.15f,
                CullMode = BaseMaterial3D.CullModeEnum.Back
            };

            ArrayMesh pillarRingMesh = BuildProceduralArenaPillarRingMesh();
            ArrayMesh chrysalisMesh = BuildProceduralMetamorphosisChrysalisMesh();
            ArrayMesh bossMesh = BuildProceduralAdolescentBossMesh();

            for (int i = 0; i < ManaPoisoningAndBossArenaEngine.MaxBosses; i++)
            {
                var arenaMesh = new MeshInstance3D
                {
                    Name = $"TerritorialBossArena_{i}",
                    Mesh = pillarRingMesh,
                    MaterialOverride = _arenaPerimeterMaterial,
                    Visible = false
                };
                _arenaPerimeterMeshes[i] = arenaMesh;
                _manaBossWorldRoot.AddChild(arenaMesh);

                var chrysMat = new StandardMaterial3D
                {
                    VertexColorUseAsAlbedo = true,
                    EmissionEnabled = true,
                    Emission = new Color(0.45f, 0.25f, 1.0f),
                    EmissionEnergyMultiplier = 2.1f,
                    Roughness = 0.22f,
                    CullMode = BaseMaterial3D.CullModeEnum.Back
                };
                var chrysMesh = new MeshInstance3D
                {
                    Name = $"ManaLakeMetamorphosisChrysalis_{i}",
                    Mesh = chrysalisMesh,
                    MaterialOverride = chrysMat,
                    Visible = false
                };
                _bossChrysalisMaterials[i] = chrysMat;
                _bossChrysalisMeshes[i] = chrysMesh;
                _manaBossWorldRoot.AddChild(chrysMesh);

                var bossMat = new StandardMaterial3D
                {
                    VertexColorUseAsAlbedo = true,
                    EmissionEnabled = true,
                    Emission = new Color(0.85f, 0.24f, 0.95f),
                    EmissionEnergyMultiplier = 1.6f,
                    Roughness = 0.35f,
                    CullMode = BaseMaterial3D.CullModeEnum.Back
                };
                var bodyMesh = new MeshInstance3D
                {
                    Name = $"AdolescentBossBody_{i}",
                    Mesh = bossMesh,
                    MaterialOverride = bossMat,
                    Visible = false
                };
                _bossBodyMaterials[i] = bossMat;
                _bossBodyMeshes[i] = bodyMesh;
                _manaBossWorldRoot.AddChild(bodyMesh);
            }

            AddChild(_manaBossWorldRoot);
        }
    }

    private void UpdateSpiritBeastConduitVisuals(in ManaPoisoningAndBossArenaSnapshot summary)
    {
        if (_spiritBeastManaConduitMesh == null || _spiritBeastManaLight == null || _spiritBeastManaConduitMaterial == null)
        {
            return;
        }

        SVector3 heroPos;
        lock (_heroInputLock) heroPos = _heroKinematicBody.Position;

        float angle = (summary.MicroTick % 360UL) * (MathF.Tau / 360.0f);
        Vector3 orbitPos = new(
            heroPos.X + MathF.Cos(angle) * 0.95f,
            heroPos.Y + 1.85f + (MathF.Sin(angle * 2.0f) * 0.12f),
            heroPos.Z + MathF.Sin(angle) * 0.95f);

        _spiritBeastManaConduitMesh.Position = orbitPos;
        _spiritBeastManaConduitMesh.Rotation = new Vector3(0.0f, -angle * 1.5f, 0.0f);
        float tierScale = 0.72f + (summary.Poisoning.SpiritBeastAbsorptionLevel * 0.08f);
        _spiritBeastManaConduitMesh.Scale = new Vector3(tierScale, tierScale, tierScale);
        _spiritBeastManaLight.Position = orbitPos;

        if (summary.Poisoning.IsFatalExposure)
        {
            Color danger = new(1.0f, 0.18f, 0.36f);
            _spiritBeastManaConduitMaterial.Emission = danger;
            _spiritBeastManaLight.LightColor = danger;
            _spiritBeastManaConduitMaterial.EmissionEnergyMultiplier = 3.2f;
        }
        else if (summary.Poisoning.IsSpiritBeastOverloaded || summary.Poisoning.IsPoisoned)
        {
            Color warn = new(0.88f, 0.35f, 1.0f);
            _spiritBeastManaConduitMaterial.Emission = warn;
            _spiritBeastManaLight.LightColor = warn;
            _spiritBeastManaConduitMaterial.EmissionEnergyMultiplier = 2.4f;
        }
        else
        {
            Color calm = new(0.28f, 0.88f, 0.96f);
            _spiritBeastManaConduitMaterial.Emission = calm;
            _spiritBeastManaLight.LightColor = calm;
            _spiritBeastManaConduitMaterial.EmissionEnergyMultiplier = 1.6f + (summary.Poisoning.SpiritBeastAbsorptionLevel * 0.15f);
        }
    }

    private void EnsureManaBossArenaVoxelWorldBuilt()
    {
        if (_manaBossArenaWorld != null) return;

        var world = new VoxelWorld { Stratigraphy = null };
        const int radius = 22;
        using (world.BeginStructureStamp())
        {
            for (int x = -radius; x <= radius; x++)
            {
                for (int z = -radius; z <= radius; z++)
                {
                    int distSq = x * x + z * z;
                    if (distSq > radius * radius) continue;

                    world.SetVoxel(x, -2, z, Chimera.Core.Voxels.Voxel.CreateSolid(MaterialId.RockSlade));
                    world.SetVoxel(x, -1, z, Chimera.Core.Voxels.Voxel.CreateSolid(MaterialId.RockObsidian));
                    for (int y = 0; y <= 12; y++)
                    {
                        world.SetVoxel(x, y, z, Chimera.Core.Voxels.Voxel.Air);
                    }
                }
            }

            // 8 obsidian monolith pillars matching BuildProceduralArenaPillarRingMesh()
            for (int k = 0; k < 8; k++)
            {
                float ang = k * (MathF.Tau / 8.0f);
                int px = (int)MathF.Round(MathF.Cos(ang) * 20.0f);
                int pz = (int)MathF.Round(MathF.Sin(ang) * 20.0f);
                for (int dx = -1; dx <= 1; dx++)
                {
                    for (int dz = -1; dz <= 1; dz++)
                    {
                        for (int py = 0; py <= 6; py++)
                        {
                            world.SetVoxel(px + dx, py, pz + dz, Chimera.Core.Voxels.Voxel.CreateSolid(MaterialId.RockObsidian));
                        }
                        if (dx == 0 && dz == 0)
                        {
                            world.SetVoxel(px, 7, pz, Chimera.Core.Voxels.Voxel.CreateSolid(MaterialId.GemCrystal));
                        }
                    }
                }
            }
        }
        _manaBossArenaWorld = world;
    }

    /// <summary>
    /// Steps Hero 60Hz <see cref="AabbVoxelCollider.Step"/> against <see cref="_manaBossArenaWorld"/>
    /// when physically inside a deep-layer <see cref="TerritorialBossArena"/> (0-byte steady-state GC).
    /// </summary>
    internal bool TryStepHeroInManaBossArena(in KinematicInput intent, ref KinematicBodyState heroBody)
    {
        if (!_manaBossInitialized || _manaBossSnapshotBuffer == null || _manaBossArenaWorld == null)
        {
            return false;
        }

        ManaBossArenaSnapshotFrame snap = _manaBossSnapshotBuffer.Current;
        if (!snap.IsInitialized || snap.EffectiveEvalDepthMeters < AbyssalManaLayerSettings.TwoMilesMeters * 0.95f)
        {
            return false;
        }

        int count = Math.Min(snap.Summary.ArenaCount, ManaPoisoningAndBossArenaEngine.MaxBosses);
        for (int i = 0; i < count; i++)
        {
            ref readonly TerritorialBossArena arena = ref snap.Arenas[i];
            SVector3 localFeet = heroBody.Position - arena.CenterPosition;
            float r = arena.RadiusMeters + 4.0f;
            if ((localFeet.X * localFeet.X) + (localFeet.Z * localFeet.Z) <= r * r &&
                localFeet.Y >= -3.0f && localFeet.Y <= 16.0f)
            {
                var localBody = new KinematicBodyState(localFeet, heroBody.HalfExtents)
                {
                    Velocity = heroBody.Velocity,
                    Flags = heroBody.Flags
                };
                AabbVoxelCollider.Step(
                    _manaBossArenaWorld,
                    ref localBody,
                    in intent,
                    stratigraphy: null,
                    carriedMalachorMassKg: ComputeCarriedMalachorMassKg(),
                    liftMalachorMassKg: ComputeMalachorLiftKg());
                heroBody.Position = arena.CenterPosition + localBody.Position;
                heroBody.Velocity = localBody.Velocity;
                heroBody.Flags = localBody.Flags;
                return true;
            }
        }
        return false;
    }

    /// <summary>
    /// Resolves Hero physical collisions against active <see cref="TerritorialBossArena"/> plinths,
    /// 8 perimeter monolith pillars, <see cref="ManaLakeMetamorphosis"/> chrysalis pods, and
    /// <see cref="AdolescentBoss"/> bodies (both full-scale and grounded diorama, 0B GC).
    /// </summary>
    internal void ResolveManaBossArenaCollisions()
    {
        if (!_manaBossInitialized || _manaBossSnapshotBuffer == null) return;
        ManaBossArenaSnapshotFrame snap = _manaBossSnapshotBuffer.Current;
        if (!snap.IsInitialized) return;

        bool inDeepLayer = snap.EffectiveEvalDepthMeters >= AbyssalManaLayerSettings.TwoMilesMeters * 0.95f;
        bool diorama = !inDeepLayer && snap.DioramaVisible && _manaBossDioramaAnchorCaptured;
        if (!inDeepLayer && !diorama) return;

        float scaleFactor = diorama ? 0.14f : 1.0f;
        SVector3 anchorOffset = SVector3.Zero;
        if (diorama && snap.Summary.ArenaCount > 0)
        {
            SVector3 refArena = snap.Arenas[0].CenterPosition;
            anchorOffset = _manaBossDioramaAnchorWorld - (refArena * scaleFactor);
        }

        int count = Math.Min(snap.Summary.BossCount, ManaPoisoningAndBossArenaEngine.MaxBosses);
        for (int i = 0; i < count; i++)
        {
            ref readonly TerritorialBossArena arena = ref snap.Arenas[i];
            ref readonly ManaLakeMetamorphosis meta = ref snap.Metamorphoses[i];
            ref readonly AdolescentBoss boss = ref snap.Bosses[i];

            SVector3 arenaWorldPos = (arena.CenterPosition * scaleFactor) + anchorOffset;
            float rScale = (arena.RadiusMeters / 20.0f) * scaleFactor;

            if (diorama)
            {
                ResolveHeroObbPlatformCollision(
                    arenaWorldPos - new SVector3(0.0f, 0.25f * scaleFactor, 0.0f),
                    SQuat.Identity,
                    new SVector3(arena.RadiusMeters * scaleFactor, 0.25f * scaleFactor, arena.RadiusMeters * scaleFactor),
                    SVector3.Zero,
                    stepUpHeight: 0.65f);
            }

            // 8 obsidian monolith pillars around each arena perimeter
            for (int k = 0; k < 8; k++)
            {
                float ang = k * (MathF.Tau / 8.0f);
                SVector3 pillarPos = arenaWorldPos + new SVector3(
                    MathF.Cos(ang) * 20.0f * rScale,
                    3.0f * scaleFactor,
                    MathF.Sin(ang) * 20.0f * rScale);
                ResolveHeroObbPlatformCollision(
                    pillarPos,
                    SQuat.Identity,
                    new SVector3(0.55f * rScale, 2.15f * scaleFactor, 0.55f * rScale),
                    SVector3.Zero,
                    stepUpHeight: 0.65f);
            }

            bool showChrysalis = boss.State is AdolescentBossState.MetamorphosingInManaLake or AdolescentBossState.RecoveringInManaLake;
            if (showChrysalis)
            {
                SVector3 cWorld = (meta.LakeOriginPosition * scaleFactor) + anchorOffset;
                float pulse = 0.85f + (0.35f * meta.ChrysalisPulsePhase01);
                float cScale = pulse * scaleFactor;
                ResolveHeroHorizontalEntitySeparation(
                    cWorld - new SVector3(0.0f, 1.7f * cScale, 0.0f),
                    MathF.Max(0.22f, 1.8f * cScale),
                    MathF.Max(0.50f, 3.4f * cScale));
            }

            bool showBoss = boss.State is not AdolescentBossState.MetamorphosingInManaLake and not AdolescentBossState.Defeated;
            if (showBoss)
            {
                SVector3 bWorld = (boss.Position * scaleFactor) + anchorOffset;
                float bScale = boss.BodyScale * scaleFactor;
                ResolveHeroHorizontalEntitySeparation(
                    bWorld - new SVector3(0.0f, 1.2f * bScale, 0.0f),
                    MathF.Max(0.26f, 1.35f * bScale),
                    MathF.Max(0.60f, 2.8f * bScale));
            }
        }
    }

    private void UpdateBossArena3DVisuals(ManaBossArenaSnapshotFrame snap)
    {
        if (_manaBossWorldRoot == null) return;

        bool inDeepLayer = snap.EffectiveEvalDepthMeters >= AbyssalManaLayerSettings.TwoMilesMeters * 0.95f;
        bool visible = inDeepLayer || snap.DioramaVisible;
        _manaBossWorldRoot.Visible = visible;
        if (!visible)
        {
            _manaBossDioramaAnchorCaptured = false;
            return;
        }

        SVector3 heroPos;
        lock (_heroInputLock) heroPos = _heroKinematicBody.Position;

        bool diorama = !inDeepLayer && snap.DioramaVisible;
        Vector3 anchorOffset = Vector3.Zero;
        float scaleFactor = 1.0f;
        if (diorama && snap.Summary.ArenaCount > 0)
        {
            if (!_manaBossDioramaAnchorCaptured)
            {
                float ax = heroPos.X + 12.0f;
                float az = heroPos.Z + 12.0f;
                float groundY = heroPos.Y;
                if (_voxelWorld != null && VoxelRaycast.Cast(_voxelWorld, new SVector3(ax, heroPos.Y + 24.0f, az), -SVector3.UnitY, 64.0f, out var hit))
                {
                    groundY = hit.VoxelY + 1.0f;
                }
                else if (_stratigraphy != null)
                {
                    groundY = _stratigraphy.GetSurfaceElevation((int)MathF.Floor(ax), (int)MathF.Floor(az)) + 1.0f;
                }
                _manaBossDioramaAnchorWorld = new SVector3(ax, groundY + 0.35f, az);
                _manaBossDioramaAnchorCaptured = true;
            }

            SVector3 refArena = snap.Arenas[0].CenterPosition;
            scaleFactor = 0.14f;
            anchorOffset = new Vector3(_manaBossDioramaAnchorWorld.X, _manaBossDioramaAnchorWorld.Y, _manaBossDioramaAnchorWorld.Z) -
                           new Vector3(refArena.X, refArena.Y, refArena.Z) * scaleFactor;
        }

        int count = Math.Min(snap.Summary.BossCount, ManaPoisoningAndBossArenaEngine.MaxBosses);
        for (int i = 0; i < ManaPoisoningAndBossArenaEngine.MaxBosses; i++)
        {
            bool active = i < count;
            MeshInstance3D? arenaMesh = _arenaPerimeterMeshes[i];
            MeshInstance3D? chrysMesh = _bossChrysalisMeshes[i];
            MeshInstance3D? bossMesh = _bossBodyMeshes[i];

            if (!active)
            {
                if (arenaMesh != null) arenaMesh.Visible = false;
                if (chrysMesh != null) chrysMesh.Visible = false;
                if (bossMesh != null) bossMesh.Visible = false;
                continue;
            }

            ref readonly TerritorialBossArena arena = ref snap.Arenas[i];
            ref readonly ManaLakeMetamorphosis meta = ref snap.Metamorphoses[i];
            ref readonly AdolescentBoss boss = ref snap.Bosses[i];

            if (arenaMesh != null)
            {
                arenaMesh.Visible = true;
                Vector3 aPos = new(arena.CenterPosition.X, arena.CenterPosition.Y, arena.CenterPosition.Z);
                arenaMesh.Position = diorama ? (aPos * scaleFactor) + anchorOffset : aPos;
                float rScale = (arena.RadiusMeters / 20.0f) * scaleFactor;
                arenaMesh.Scale = new Vector3(rScale, scaleFactor, rScale);
            }

            if (chrysMesh != null)
            {
                bool showChrysalis = boss.State is AdolescentBossState.MetamorphosingInManaLake or AdolescentBossState.RecoveringInManaLake;
                chrysMesh.Visible = showChrysalis;
                if (showChrysalis)
                {
                    Vector3 cPos = new(meta.LakeOriginPosition.X, meta.LakeOriginPosition.Y, meta.LakeOriginPosition.Z);
                    chrysMesh.Position = diorama ? (cPos * scaleFactor) + anchorOffset : cPos;
                    float pulse = 0.85f + (0.35f * meta.ChrysalisPulsePhase01);
                    chrysMesh.Scale = new Vector3(pulse * scaleFactor, pulse * scaleFactor, pulse * scaleFactor);
                }
            }

            if (bossMesh != null)
            {
                bool showBoss = boss.State is not AdolescentBossState.MetamorphosingInManaLake and not AdolescentBossState.Defeated;
                bossMesh.Visible = showBoss;
                if (showBoss)
                {
                    Vector3 bPos = new(boss.Position.X, boss.Position.Y, boss.Position.Z);
                    bossMesh.Position = diorama ? (bPos * scaleFactor) + anchorOffset : bPos;
                    float pitch = boss.State == AdolescentBossState.RetreatingBelowHalfHp ? -0.65f : 0.0f;
                    bossMesh.Rotation = new Vector3(pitch, boss.HeadingRadians, 0.0f);
                    float bScale = boss.BodyScale * scaleFactor;
                    bossMesh.Scale = new Vector3(bScale, bScale, bScale);

                    StandardMaterial3D? bMat = _bossBodyMaterials[i];
                    if (bMat != null)
                    {
                        bMat.Emission = boss.State switch
                        {
                            AdolescentBossState.RivalArenaInvasion => new Color(1.0f, 0.22f, 0.22f),
                            AdolescentBossState.RetreatingBelowHalfHp => new Color(0.30f, 0.65f, 1.0f),
                            AdolescentBossState.EngagedWithPlayer => new Color(1.0f, 0.50f, 0.15f),
                            _ => new Color(0.75f, 0.25f, 0.96f)
                        };
                    }
                }
            }
        }
    }

    private void UpdateManaBossArenaHud(ManaBossArenaSnapshotFrame snap)
    {
        if (_manaBossPanel == null) return;
        ref readonly DepthManaDrain p = ref snap.Summary.Poisoning;
        bool autoShow = p.IsPoisoned || snap.Summary.HeroInCombatWithBoss || snap.Summary.ActiveInvasion.IsActive;
        _manaBossPanel.Visible = snap.PanelVisible || autoShow;
        if (!_manaBossPanel.Visible) return;

        if (_manaPoisonStatusLabel != null)
        {
            string dwell = p.SafeDwellTimeRemainingSeconds >= ManaPoisoningAndBossArenaEngine.MaxDwellDisplaySeconds * 0.9f
                ? "Safe (∞)"
                : $"{p.SafeDwellTimeRemainingSeconds:F1}s";
            _manaPoisonStatusLabel.Text =
                $"Depth: {p.DepthMeters:F0}m {(snap.UsingSimulatedDepth ? "[Sim]" : "")} | SafeDepth: {p.SafeDepthMeters:F0}m | Dwell: {dwell}\n" +
                $"SpiritBeast Lv.{p.SpiritBeastAbsorptionLevel} (ManaAbsorptionRate: {p.ManaAbsorptionRate:F1}/s) | " +
                $"RawDrain: {p.RawManaDrainPerSec:F1}/s · NetDrain: {p.NetManaDrainPerSec:F1}/s · ManaPoisoning: {p.ManaPoisoning01:P0}\n" +
                $"Hero Mana: {snap.HeroManaCurrent:F0} · HP: {snap.HeroHealthFraction01:P0} · Reservoir: {p.AbsorbedManaReservoir:F1}";
        }

        if (_bossArenaStatusLabel != null)
        {
            if (snap.Summary.BossCount > 0)
            {
                ref readonly AdolescentBoss b0 = ref snap.Bosses[0];
                float hp0 = b0.Gauntlet.CurrentHp / MathF.Max(1.0f, b0.Gauntlet.MaxHp);
                _bossArenaStatusLabel.Text =
                    $"Bosses: {snap.Summary.EmergedBossCount}/{snap.Summary.BossCount} Emerged | Retreating(<50%HP): {snap.Summary.RetreatingBossCount} | Defeated: {snap.Summary.DefeatedBossCount}\n" +
                    $"Boss #0 [{b0.State}] HP {hp0:P0} ({b0.Gauntlet.CurrentHp:F0}/{b0.Gauntlet.MaxHp:F0}) · Meta {b0.MetamorphosisProgress01:P0} · Retreats: {b0.RetreatCount}";
            }
        }

        if (_bossInvasionLabel != null)
        {
            if (snap.Summary.ActiveInvasion.IsActive)
            {
                _bossInvasionLabel.Text =
                    $"RIVAL ARENA INVASION: Boss #{snap.Summary.ActiveInvasion.InvaderBossId} invading Arena #{snap.Summary.ActiveInvasion.TargetArenaId} " +
                    $"(dist {snap.Summary.ActiveInvasion.DistanceRemainingMeters:F1}m)!";
            }
            else
            {
                _bossInvasionLabel.Text = snap.Summary.HeroInCombatWithBoss
                    ? $"In Combat in Territorial Arena #{snap.Summary.HeroCurrentArenaId} (Rival invasion armed for healthy rivals)"
                    : "Rival Arena Invasion: Dormant (triggers only when a real player fights inside a rival arena)";
            }
        }
    }

    // --- Procedural Voxel/Crystal Geometry Builders (zero BoxMesh/SphereMesh, strict CW winding + cull_back) ---

    private static ArrayMesh BuildProceduralSpiritBeastConduitMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        Color coreCyan = new(0.32f, 0.92f, 1.0f);
        Color wingGold = new(0.95f, 0.82f, 0.35f);

        // Central bi-pyramid crystal core + 4 orbiting absorption vanes
        EmitOctahedronCrystalCw(st, Vector3.Zero, radius: 0.22f, height: 0.32f, coreCyan);
        for (int i = 0; i < 4; i++)
        {
            float ang = i * (MathF.Tau / 4.0f);
            Vector3 c = new(MathF.Cos(ang) * 0.38f, 0.0f, MathF.Sin(ang) * 0.38f);
            EmitVoxelPrismCw(st, c, new Vector3(0.06f, 0.14f, 0.06f), wingGold);
        }

        return st.Commit();
    }

    private static ArrayMesh BuildProceduralArenaPillarRingMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        Color basalt = new(0.22f, 0.16f, 0.28f);
        Color runeGlow = new(0.68f, 0.25f, 0.95f);

        // 8 obsidian/slade perimeter monolith pillars at normalized radius = 20m (scaled by Arena.RadiusMeters)
        for (int i = 0; i < 8; i++)
        {
            float ang = i * (MathF.Tau / 8.0f);
            Vector3 p = new(MathF.Cos(ang) * 20.0f, 3.0f, MathF.Sin(ang) * 20.0f);
            EmitVoxelPrismCw(st, p, new Vector3(1.1f, 3.5f, 1.1f), basalt);
            EmitVoxelPrismCw(st, p + new Vector3(0.0f, 3.9f, 0.0f), new Vector3(0.7f, 0.45f, 0.7f), runeGlow);
        }

        return st.Commit();
    }

    private static ArrayMesh BuildProceduralMetamorphosisChrysalisMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        Color shell = new(0.38f, 0.22f, 0.85f);
        Color core = new(0.75f, 0.55f, 1.0f);

        EmitOctahedronCrystalCw(st, Vector3.Zero, radius: 1.8f, height: 3.4f, shell);
        EmitVoxelPrismCw(st, new Vector3(0.0f, 0.0f, 0.0f), new Vector3(1.05f, 2.1f, 1.05f), core);

        return st.Commit();
    }

    private static ArrayMesh BuildProceduralAdolescentBossMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        Color hide = new(0.26f, 0.14f, 0.38f);
        Color crest = new(0.88f, 0.26f, 0.96f);
        Color jaw = new(0.95f, 0.68f, 0.30f);

        // Articulated voxel leviathan-wyrm: torso, armored head, horns, dorsal fins, wings, tail segments
        EmitVoxelPrismCw(st, new Vector3(0.0f, 0.0f, 0.0f), new Vector3(1.35f, 1.05f, 2.4f), hide);
        EmitVoxelPrismCw(st, new Vector3(0.0f, 0.45f, 2.9f), new Vector3(1.0f, 0.85f, 1.3f), hide);
        EmitVoxelPrismCw(st, new Vector3(-0.75f, 1.45f, 2.5f), new Vector3(0.22f, 0.75f, 0.28f), crest);
        EmitVoxelPrismCw(st, new Vector3(0.75f, 1.45f, 2.5f), new Vector3(0.22f, 0.75f, 0.28f), crest);
        EmitVoxelPrismCw(st, new Vector3(0.0f, -0.35f, 3.6f), new Vector3(0.75f, 0.25f, 0.75f), jaw);

        // Dorsal mana-spines + lateral wing fins + tapering tail
        EmitVoxelPrismCw(st, new Vector3(0.0f, 1.4f, 0.6f), new Vector3(0.22f, 0.85f, 1.1f), crest);
        EmitVoxelPrismCw(st, new Vector3(-2.6f, 0.35f, 0.4f), new Vector3(1.6f, 0.18f, 1.1f), crest);
        EmitVoxelPrismCw(st, new Vector3(2.6f, 0.35f, 0.4f), new Vector3(1.6f, 0.18f, 1.1f), crest);
        EmitVoxelPrismCw(st, new Vector3(0.0f, -0.1f, -3.2f), new Vector3(0.85f, 0.65f, 1.5f), hide);
        EmitVoxelPrismCw(st, new Vector3(0.0f, -0.2f, -5.0f), new Vector3(0.45f, 0.40f, 1.2f), crest);

        return st.Commit();
    }

    private static void EmitOctahedronCrystalCw(SurfaceTool st, Vector3 center, float radius, float height, Color col)
    {
        Vector3 top = center + new Vector3(0.0f, height, 0.0f);
        Vector3 bot = center + new Vector3(0.0f, -height, 0.0f);
        Vector3 p0 = center + new Vector3(radius, 0.0f, 0.0f);
        Vector3 p1 = center + new Vector3(0.0f, 0.0f, radius);
        Vector3 p2 = center + new Vector3(-radius, 0.0f, 0.0f);
        Vector3 p3 = center + new Vector3(0.0f, 0.0f, -radius);

        EmitTriBossCw(st, top, p0, p1, new Vector3(1.0f, 0.6f, 1.0f).Normalized(), col);
        EmitTriBossCw(st, top, p1, p2, new Vector3(-1.0f, 0.6f, 1.0f).Normalized(), col);
        EmitTriBossCw(st, top, p2, p3, new Vector3(-1.0f, 0.6f, -1.0f).Normalized(), col);
        EmitTriBossCw(st, top, p3, p0, new Vector3(1.0f, 0.6f, -1.0f).Normalized(), col);

        EmitTriBossCw(st, bot, p1, p0, new Vector3(1.0f, -0.6f, 1.0f).Normalized(), col);
        EmitTriBossCw(st, bot, p2, p1, new Vector3(-1.0f, -0.6f, 1.0f).Normalized(), col);
        EmitTriBossCw(st, bot, p3, p2, new Vector3(-1.0f, -0.6f, -1.0f).Normalized(), col);
        EmitTriBossCw(st, bot, p0, p3, new Vector3(1.0f, -0.6f, -1.0f).Normalized(), col);
    }

    private static void EmitVoxelPrismCw(SurfaceTool st, Vector3 center, Vector3 halfExtents, Color col)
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

        EmitQuadBossCw(st, v010, v110, v111, v011, Vector3.Up, col);
        EmitQuadBossCw(st, v001, v101, v100, v000, Vector3.Down, col);
        EmitQuadBossCw(st, v100, v101, v111, v110, Vector3.Right, col);
        EmitQuadBossCw(st, v001, v000, v010, v011, Vector3.Left, col);
        EmitQuadBossCw(st, v001, v011, v111, v101, Vector3.Back, col);
        EmitQuadBossCw(st, v100, v110, v010, v000, Vector3.Forward, col);
    }

    private static void EmitQuadBossCw(SurfaceTool st, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 outwardNormal, Color col)
    {
        EmitTriBossCw(st, a, b, c, outwardNormal, col);
        EmitTriBossCw(st, a, c, d, outwardNormal, col);
    }

    private static void EmitTriBossCw(SurfaceTool st, Vector3 a, Vector3 b, Vector3 c, Vector3 outwardNormal, Color col)
    {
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
