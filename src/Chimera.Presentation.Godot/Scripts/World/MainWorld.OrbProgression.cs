using System;
using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using Godot;
using Chimera.Core.Combat;
using Chimera.Core.Macro.Items;
using Chimera.Core.Macro.Materials;
using Chimera.Core.MathEngine;
using Chimera.Core.Physics;
using Chimera.Core.Possession;
using Chimera.Presentation.Godot.UI;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Presentation &amp; worker bridge for REQ-ORB-01..04:
/// - REQ-ORB-01: Mandatory Fresh Birth Intro (<c>BirthIntro</c> / <c>AgeUpSlideshow</c>) from birth to <c>AgeBond</c> (16) and <c>AgeOpenWorld</c> (18).
/// - REQ-ORB-02: Birth orb manifestation &amp; age-16 orb bonding (<c>OrbBond</c> / <c>TameOrb</c>).
/// - REQ-ORB-03: Player-configured <c>KeepFilter</c> &amp; idle-tick <c>CliffDump</c> / <c>DumpPortal</c> ejection.
/// - REQ-ORB-04: Combinatorial <c>OrbSpellcraft</c> &amp; <c>NpcWizardSpell</c> <c>SpellcraftEfficiency</c> disparity.
/// </summary>
public partial class MainWorld
{
    private enum OrbProgressionRequestKind : byte
    {
        AdvanceSlide = 0,
        CompleteIntro = 1,
        TameOrbEqual = 2,
        TameOrbSuperior = 3,
        SetKeepCategory = 4,
        SetKeepMaterial = 5,
        ForceDumpPulse = 6,
        CastOrbSpell = 7,
        SimulateNpcWizardSpell = 8
    }

    private readonly record struct OrbProgressionRequest(
        OrbProgressionRequestKind Kind,
        byte ParamByte = 0,
        bool Flag = false,
        MaterialId Material = MaterialId.None,
        SpellAspectKind PrimaryAspect = SpellAspectKind.Thermal,
        SpellAspectKind SecondaryAspect = SpellAspectKind.Kinetic,
        SpellAspectKind TertiaryAspect = SpellAspectKind.Aether);

    [StructLayout(LayoutKind.Sequential)]
    private struct OrbProgressionSnapshot
    {
        public BirthAgeUpSnapshot Birth;
        public OrbBondAndFilterSnapshot FilterAndDump;
        public SpellcraftEvaluationResult LastPlayerSpell;
        public SpellcraftEvaluationResult LastNpcWizardSpell;
        public bool IsInitialized;
        public ulong Tick;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct CliffDumpVisualParticle
    {
        public SVector3 Position;
        public SVector3 Velocity;
        public MaterialId Material;
        public float LifeRemainingS;
        public bool IsActive;
    }

    private const int MaxCliffDumpVisualParticles = 64;

    private readonly BirthAgeUpEngine _birthAgeUpEngine = new();
    private readonly OrbBondAndFilterEngine _orbBondAndFilterEngine = new();
    private readonly OrbSpellcraftDisparityEngine _orbSpellcraftEngine = new();
    private readonly OrbFamiliarDialogueAndWayfinder _orbWayfinder = new();
    private readonly ConcurrentQueue<OrbProgressionRequest> _pendingOrbProgressionRequests = new();
    private readonly object _orbProgressionSnapshotLock = new();
    private readonly object _orbSpeechUiLock = new();
    private ImageTexture? _pendingOrbSpeechTexture;
    private float _orbSpeechBubbleTimerS;
    private CanvasLayer? _orbSpeechCanvas;
    private PanelContainer? _orbSpeechPanel;
    private TextureRect? _orbSpeechTextureRect;
    private LineEdit? _orbNameInput;
    private Button? _orbNameProposeBtn;

    private BirthAgeUpSettings _birthAgeUpSettings = BirthAgeUpSettings.Default;
    private OrbBondAndFilterSettings _orbBondAndFilterSettings = OrbBondAndFilterSettings.Default;
    private OrbSpellcraftSettings _orbSpellcraftSettings = OrbSpellcraftSettings.Default;
    private OrbProgressionSnapshot _publishedOrbProgressionSnapshot;

    // Main-thread visual & UI nodes (lazy-initialized on main thread only)
    private CanvasLayer? _birthIntroCanvas;
    private PanelContainer? _birthIntroPanel;
    private TextureRect? _ageUpSlideshowImage;
    private ImageTexture? _ageUpSlideTexture;
    private Label? _birthIntroTitleLabel;
    private Label? _birthIntroStageLabel;
    private Label? _birthIntroLoreLabel;
    private ProgressBar? _birthIntroProgressBar;
    private Button? _birthIntroNextBtn;
    private Button? _birthIntroBondEqualBtn;
    private Button? _birthIntroBondSuperiorBtn;
    private Button? _birthIntroEnterWorldBtn;
    private byte _renderedSlideIndex = byte.MaxValue;
    private ulong _renderedSlideSeed;

    private MeshInstance3D? _orbBondHaloMeshInstance;
    private StandardMaterial3D? _orbBondHaloMaterial;
    private MeshInstance3D? _cliffDumpPortalMeshInstance;
    private StandardMaterial3D? _cliffDumpPortalMaterial;
    private OmniLight3D? _cliffDumpPortalLight;
    private MultiMeshInstance3D? _cliffDumpEjectaInstance;
    private MultiMesh? _cliffDumpEjectaMultiMesh;
    private readonly CliffDumpVisualParticle[] _cliffDumpVisualParticles = new CliffDumpVisualParticle[MaxCliffDumpVisualParticles];
    private readonly OrbCliffEjectionEvent[] _ejectionTransferScratch = new OrbCliffEjectionEvent[16];
    private int _ejectionTransferCount;
    private readonly object _ejectionTransferLock = new();

    /// <summary>
    /// Startup hook: loads continuous slider &amp; WorldConfig thresholds and initializes BirthIntro,
    /// OrbBond/KeepFilter/CliffDump, and OrbSpellcraft engines.
    /// </summary>
    internal void InitOrbProgression()
    {
        ulong worldSeed = _config.Seed == 0 ? 1337UL : _config.Seed;
        _birthAgeUpSettings = BirthAgeUpSettings.FromWorldAndBank(_config, _commandLineSliderBank);
        _orbBondAndFilterSettings = OrbBondAndFilterSettings.FromBank(_commandLineSliderBank);
        _orbSpellcraftSettings = OrbSpellcraftSettings.FromBank(_commandLineSliderBank);

        _birthAgeUpEngine.StartFreshBirthIntro(worldSeed, in _birthAgeUpSettings, isFirstPlaythrough: true);
        _orbBondAndFilterEngine.Reset(worldSeed ^ 0xA1B2C3D4UL, _birthAgeUpEngine.CurrentAgeYears, OrbBondRank.UnbondedProtoLight);
        _orbSpellcraftEngine.Reset(worldSeed ^ 0x5EED9911UL);

        _collectorOrbEngine.AttachBondAndFilterEngine(_orbBondAndFilterEngine, enforceAgeBondGate: true);

        PublishOrbProgressionSnapshot(0UL);
    }

    /// <summary>
    /// 60Hz simulation worker hook: advances birth age-up state machine, syncs AgeBond state,
    /// runs idle-tick KeepFilter &amp; CliffDump DumpPortal scheduler, and publishes lock-free snapshot.
    /// </summary>
    internal void StepOrbProgression(ulong microTick)
    {
        DrainOrbProgressionRequests(microTick);

        _birthAgeUpEngine.StepMicroTick(microTick, in _birthAgeUpSettings);
        _orbBondAndFilterEngine.SyncAge(_birthAgeUpEngine.CurrentAgeYears);

        SVector3 heroPos = _heroKinematicBody.Position;
        if (microTick % 60UL == 0UL)
        {
            _orbWayfinder.RecordBreadcrumb(heroPos);
        }
        double workerMs = _sfoLastWorkerTickMs > 0.0 ? _sfoLastWorkerTickMs : 1.0;

        lock (_materialBagReadLock)
        {
            _orbBondAndFilterEngine.StepCliffDumpIdleTick(
                microTick,
                heroPos,
                workerMs,
                in _orbBondAndFilterSettings,
                (vx, vy, vz) => _voxelWorld != null && _voxelWorld.GetVoxel(vx, vy, vz).IsSolid,
                _materialBagOfHolding);
        }

        // Transfer any newly ejected cliff-dump packets to main-thread visual ring (bounded, zero alloc)
        lock (_ejectionTransferLock)
        {
            while (_ejectionTransferCount < _ejectionTransferScratch.Length &&
                   _orbBondAndFilterEngine.TryDequeueEjectionEvent(out OrbCliffEjectionEvent evt))
            {
                _ejectionTransferScratch[_ejectionTransferCount++] = evt;
            }
        }

        PublishOrbProgressionSnapshot(microTick);
    }

    /// <summary>
    /// Godot main-thread hook (_Process): updates BirthIntro/AgeUpSlideshow UI,
    /// orb bonding halo mesh, and cliff-facing DumpPortal + ejected debris MultiMesh.
    /// </summary>
    internal void RenderOrbProgression()
    {
        OrbProgressionSnapshot snap;
        lock (_orbProgressionSnapshotLock)
        {
            snap = _publishedOrbProgressionSnapshot;
        }
        if (!snap.IsInitialized) return;

        EnsureBirthIntroUiInitialized();
        UpdateBirthIntroSlideshowUi(in snap);
        UpdateOrbSpeechBubbleUi();
        UpdateOrbBondHaloMesh(in snap);
        UpdateCliffDumpPortalVisuals(in snap);
    }

    private string OrbSessionId => $"seed_{_config.Seed:X16}";

    private void ProposeOrbFamiliarName(string proposedName)
    {
        var result = _orbWayfinder.ProposeName(proposedName);
        var glyphs = result.SpeechGlyphs;
        string mood = result.Mood;
        string sessionId = OrbSessionId;

        ShowOrbSpeechBubble(DiegeticOrbForgeClient.BuildSpeechBubbleTexture(null, glyphs, mood), 4.5f);
        if (result.Accepted)
        {
            _commandChat?.AddLogMessage($"[color=#80e27e]✨ Orb Familiar accepted the name '{result.OrbName}'![/color]");
            SavePlayerSession();
        }
        else
        {
            _commandChat?.AddLogMessage($"[color=#ff8a80]🔮 Orb Familiar refused '{proposedName.Trim()}' (try another name).[/color]");
        }

        _ = System.Threading.Tasks.Task.Run(async () =>
        {
            var resp = await DiegeticOrbForgeClient.ProposeOrbNameAsync(
                proposedName, sessionId, result.Accepted, result.OrbName, mood).ConfigureAwait(false);
            if (!string.IsNullOrWhiteSpace(resp.PngPath))
            {
                var tex = DiegeticOrbForgeClient.BuildSpeechBubbleTexture(resp.PngPath, glyphs, mood);
                lock (_orbSpeechUiLock)
                {
                    _pendingOrbSpeechTexture = tex;
                }
            }
        });
    }

    internal bool TryHandleOrbNaturalLanguageQuery(string rawQuery)
    {
        if (!_orbWayfinder.TryParseWayfindingQuery(rawQuery, out OrbWayfindingIntent intent))
        {
            return false;
        }

        SVector3 heroPos = _cameraController != null
            ? new SVector3(_cameraController.HeroPosition.X, _cameraController.HeroPosition.Y, _cameraController.HeroPosition.Z)
            : _heroKinematicBody.Position;

        var waypoints = _orbWayfinder.ComputeReturnRouteBuffer(_voxelWorld, heroPos);
        _miniMapHud?.SetTunnelReturnRoute(waypoints, showTunnelMap: true);

        var glyphs = OrbFamiliarDialogueAndWayfinder.GetWayfindingGlyphs(intent);
        ShowOrbSpeechBubble(DiegeticOrbForgeClient.BuildSpeechBubbleTexture(null, glyphs, "wayfind"), 5.5f);
        _commandChat?.AddLogMessage($"[color=#80deea]🧭 {_orbWayfinder.OrbName}:[/color] Tunnel map & return path ({waypoints.Length} waypoints) displayed on radar.");

        string sessionId = OrbSessionId;
        string orbName = _orbWayfinder.OrbName;
        _ = System.Threading.Tasks.Task.Run(async () =>
        {
            var resp = await DiegeticOrbForgeClient.QueryOrbSpeechAsync(rawQuery, sessionId, orbName).ConfigureAwait(false);
            if (!string.IsNullOrWhiteSpace(resp.PngPath))
            {
                var tex = DiegeticOrbForgeClient.BuildSpeechBubbleTexture(resp.PngPath, glyphs, "wayfind");
                lock (_orbSpeechUiLock)
                {
                    _pendingOrbSpeechTexture = tex;
                }
            }
        });
        return true;
    }

    private void ShowOrbSpeechBubble(ImageTexture tex, float durationS)
    {
        if (_orbSpeechCanvas == null)
        {
            _orbSpeechCanvas = new CanvasLayer { Name = "OrbSpeechCanvas", Layer = 35 };
            _orbSpeechPanel = new PanelContainer
            {
                Name = "OrbSpeechBubblePanel",
                AnchorLeft = 0.5f,
                AnchorRight = 0.5f,
                AnchorTop = 0.0f,
                AnchorBottom = 0.0f,
                OffsetLeft = -140f,
                OffsetRight = 140f,
                OffsetTop = 24f,
                OffsetBottom = 132f
            };
            _orbSpeechTextureRect = new TextureRect
            {
                CustomMinimumSize = new Vector2(256f, 96f),
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered
            };
            _orbSpeechPanel.AddChild(_orbSpeechTextureRect);
            _orbSpeechCanvas.AddChild(_orbSpeechPanel);
            AddChild(_orbSpeechCanvas);
        }

        if (_orbSpeechTextureRect != null) _orbSpeechTextureRect.Texture = tex;
        if (_orbSpeechCanvas != null) _orbSpeechCanvas.Visible = true;
        _orbSpeechBubbleTimerS = durationS;
    }

    private void UpdateOrbSpeechBubbleUi()
    {
        ImageTexture? updated = null;
        lock (_orbSpeechUiLock)
        {
            if (_pendingOrbSpeechTexture != null)
            {
                updated = _pendingOrbSpeechTexture;
                _pendingOrbSpeechTexture = null;
            }
        }
        if (updated != null && _orbSpeechTextureRect != null)
        {
            _orbSpeechTextureRect.Texture = updated;
        }
        if (_orbSpeechCanvas != null && _orbSpeechCanvas.Visible)
        {
            _orbSpeechBubbleTimerS -= 1.0f / 60.0f;
            if (_orbSpeechBubbleTimerS <= 0.0f)
            {
                _orbSpeechCanvas.Visible = false;
            }
        }
    }

    internal bool TryHandleOrbProgressionCommand(string verb, string[] parts)
    {
        if (verb == "/birth_intro")
        {
            string arg = parts.Length >= 2 ? parts[1].ToLowerInvariant() : "next";
            if (arg == "complete" || arg == "skip")
                _pendingOrbProgressionRequests.Enqueue(new OrbProgressionRequest(OrbProgressionRequestKind.CompleteIntro));
            else
                _pendingOrbProgressionRequests.Enqueue(new OrbProgressionRequest(OrbProgressionRequestKind.AdvanceSlide));
            return true;
        }

        if (verb == "/orb_name")
        {
            if (parts.Length >= 2)
            {
                ProposeOrbFamiliarName(string.Join(" ", parts, 1, parts.Length - 1));
                return true;
            }
            return false;
        }

        if (verb == "/orb_bond" || verb == "/tame_orb")
        {
            bool superior = parts.Length >= 2 && parts[1].Equals("superior", StringComparison.OrdinalIgnoreCase);
            _pendingOrbProgressionRequests.Enqueue(new OrbProgressionRequest(
                superior ? OrbProgressionRequestKind.TameOrbSuperior : OrbProgressionRequestKind.TameOrbEqual));
            _commandChat?.AddLogMessage($"[color=#80deea]🔮 OrbBond:[/color] Requested {(superior ? "Superior" : "Equal")} bond at AgeBond ({_birthAgeUpSettings.AgeBond:F0}).");
            return true;
        }

        if (verb == "/orb_filter")
        {
            if (parts.Length >= 3 && Enum.TryParse<MaterialId>(parts[2], true, out MaterialId mat))
            {
                bool keep = !parts[1].Equals("dump", StringComparison.OrdinalIgnoreCase);
                _pendingOrbProgressionRequests.Enqueue(new OrbProgressionRequest(
                    OrbProgressionRequestKind.SetKeepMaterial,
                    Flag: keep,
                    Material: mat));
                _commandChat?.AddLogMessage($"[color=#80cbc4]🧹 KeepFilter:[/color] {mat} set to {(keep ? "KEEP" : "DUMP (CliffDump)")}.");
                return true;
            }
            return false;
        }

        if (verb == "/orb_dump")
        {
            _pendingOrbProgressionRequests.Enqueue(new OrbProgressionRequest(OrbProgressionRequestKind.ForceDumpPulse));
            _commandChat?.AddLogMessage("[color=#ffab91]🌀 DumpPortal:[/color] Scheduled idle-tick CliffDump ejection pulse.");
            return true;
        }

        if (verb == "/orb_spell")
        {
            bool npc = parts.Length >= 2 && parts[1].Equals("npc", StringComparison.OrdinalIgnoreCase);
            _pendingOrbProgressionRequests.Enqueue(new OrbProgressionRequest(
                npc ? OrbProgressionRequestKind.SimulateNpcWizardSpell : OrbProgressionRequestKind.CastOrbSpell,
                PrimaryAspect: SpellAspectKind.Thermal,
                SecondaryAspect: SpellAspectKind.Kinetic,
                TertiaryAspect: SpellAspectKind.Aether));
            return true;
        }

        return false;
    }

    private void DrainOrbProgressionRequests(ulong microTick)
    {
        while (_pendingOrbProgressionRequests.TryDequeue(out OrbProgressionRequest req))
        {
            switch (req.Kind)
            {
                case OrbProgressionRequestKind.AdvanceSlide:
                    _birthAgeUpEngine.AdvanceSlide();
                    break;

                case OrbProgressionRequestKind.CompleteIntro:
                    _birthAgeUpEngine.CompleteIntroToOpenWorld();
                    break;

                case OrbProgressionRequestKind.TameOrbEqual:
                    _orbBondAndFilterEngine.SyncAge(_birthAgeUpEngine.CurrentAgeYears);
                    _orbBondAndFilterEngine.TameOrb(OrbBondRank.BondedEqual, in _orbBondAndFilterSettings);
                    break;

                case OrbProgressionRequestKind.TameOrbSuperior:
                    _orbBondAndFilterEngine.SyncAge(_birthAgeUpEngine.CurrentAgeYears);
                    _orbBondAndFilterEngine.TameOrb(OrbBondRank.BondedSuperior, in _orbBondAndFilterSettings);
                    break;

                case OrbProgressionRequestKind.SetKeepCategory:
                    _orbBondAndFilterEngine.SetCategoryKeepFilter((OrbKeepCategory)req.ParamByte, req.Flag);
                    break;

                case OrbProgressionRequestKind.SetKeepMaterial:
                    _orbBondAndFilterEngine.SetMaterialKeepFilter(req.Material, req.Flag ? OrbKeepRule.Keep : OrbKeepRule.Dump);
                    break;

                case OrbProgressionRequestKind.ForceDumpPulse:
                    lock (_materialBagReadLock)
                    {
                        _orbBondAndFilterEngine.PurgeFilteredBagEntriesToDumpQueue(_materialBagOfHolding, 16);
                        _orbBondAndFilterEngine.StepCliffDumpIdleTick(
                            microTick + (ulong)_orbBondAndFilterSettings.CliffDumpIdleThresholdTicks,
                            _heroKinematicBody.Position,
                            0.5,
                            in _orbBondAndFilterSettings,
                            (vx, vy, vz) => _voxelWorld != null && _voxelWorld.GetVoxel(vx, vy, vz).IsSolid,
                            _materialBagOfHolding);
                    }
                    break;

                case OrbProgressionRequestKind.CastOrbSpell:
                    CastOrbAdaptedSpellOnWorker(req.PrimaryAspect, req.SecondaryAspect, req.TertiaryAspect);
                    break;

                case OrbProgressionRequestKind.SimulateNpcWizardSpell:
                    _orbSpellcraftEngine.EvaluateNpcWizardSpell(
                        req.PrimaryAspect,
                        req.SecondaryAspect,
                        3,
                        in _orbSpellcraftSettings);
                    break;
            }
        }
    }

    private void CastOrbAdaptedSpellOnWorker(SpellAspectKind primary, SpellAspectKind secondary, SpellAspectKind tertiary)
    {
        if (!_orbBondAndFilterEngine.IsOrbBonded) return;

        SpellcasterLineageKind lineage = _orbBondAndFilterEngine.BondRank == OrbBondRank.BondedSuperior
            ? SpellcasterLineageKind.OrbBondedPlayerSuperior
            : SpellcasterLineageKind.OrbBondedPlayerEqual;

        var recipe = new OrbSpellcraftRecipe
        {
            Lineage = lineage,
            BondRank = _orbBondAndFilterEngine.BondRank,
            GenerationDepth = 0,
            PrimaryAspect = primary,
            SecondaryAspect = secondary,
            TertiaryAspect = tertiary,
            AspectCount = 3,
            AmbientHumidity01 = 0.45f,
            TargetArmorResilience01 = 0.5f,
            EnableEnvironmentalAdaptation = true
        };

        SpellcraftEvaluationResult eval = _orbSpellcraftEngine.EvaluateSpellcraft(in recipe, in _orbSpellcraftSettings);
        SVector3 origin = _heroKinematicBody.Position + new SVector3(0.0f, 1.35f, 0.0f);
        SVector3 dir = new(0.0f, -0.15f, -1.0f);
        _physicalSpellEngine.CastOrbSpellcraft(in eval, origin, dir);
    }

    private void PublishOrbProgressionSnapshot(ulong microTick)
    {
        var snap = new OrbProgressionSnapshot
        {
            Birth = _birthAgeUpEngine.CreateSnapshot(),
            FilterAndDump = _orbBondAndFilterEngine.CreateSnapshot(in _orbBondAndFilterSettings),
            LastPlayerSpell = _orbSpellcraftEngine.LastPlayerEvaluation,
            LastNpcWizardSpell = _orbSpellcraftEngine.LastNpcWizardEvaluation,
            IsInitialized = true,
            Tick = microTick
        };

        lock (_orbProgressionSnapshotLock)
        {
            _publishedOrbProgressionSnapshot = snap;
        }
    }

    private void EnsureBirthIntroUiInitialized()
    {
        if (_birthIntroCanvas != null) return;

        _birthIntroCanvas = new CanvasLayer
        {
            Name = "BirthIntroCanvas",
            Layer = 30
        };

        _birthIntroPanel = new PanelContainer
        {
            Name = "BirthIntroAgeUpSlideshowPanel",
            AnchorLeft = 0.5f,
            AnchorRight = 0.5f,
            AnchorTop = 0.5f,
            AnchorBottom = 0.5f,
            OffsetLeft = -320f,
            OffsetRight = 320f,
            OffsetTop = -250f,
            OffsetBottom = 250f
        };

        var vbox = new VBoxContainer { Name = "SlideshowLayout" };
        vbox.AddThemeConstantOverride("separation", 10);

        _birthIntroTitleLabel = new Label
        {
            Text = "BirthIntro — AgeUpSlideshow",
            HorizontalAlignment = HorizontalAlignment.Center
        };
        vbox.AddChild(_birthIntroTitleLabel);

        _ageUpSlideshowImage = new TextureRect
        {
            CustomMinimumSize = new Vector2(600f, 240f),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered
        };
        vbox.AddChild(_ageUpSlideshowImage);

        _birthIntroStageLabel = new Label
        {
            Text = "Age 0.0 — Newborn & Floating Light",
            HorizontalAlignment = HorizontalAlignment.Center
        };
        vbox.AddChild(_birthIntroStageLabel);

        _birthIntroLoreLabel = new Label
        {
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            CustomMinimumSize = new Vector2(580f, 70f),
            Text = "A faint, seemingly useless orb of light hovers above your cradle."
        };
        vbox.AddChild(_birthIntroLoreLabel);

        _birthIntroProgressBar = new ProgressBar
        {
            MinValue = 0.0,
            MaxValue = 1.0,
            Value = 0.0
        };
        vbox.AddChild(_birthIntroProgressBar);

        var buttonRow = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        buttonRow.AddThemeConstantOverride("separation", 8);

        _birthIntroNextBtn = new Button { Text = "Next Age Stage" };
        _birthIntroNextBtn.Pressed += () =>
            _pendingOrbProgressionRequests.Enqueue(new OrbProgressionRequest(OrbProgressionRequestKind.AdvanceSlide));
        buttonRow.AddChild(_birthIntroNextBtn);

        _birthIntroBondEqualBtn = new Button { Text = "Bond Orb (Equal)" };
        _birthIntroBondEqualBtn.Pressed += () =>
            _pendingOrbProgressionRequests.Enqueue(new OrbProgressionRequest(OrbProgressionRequestKind.TameOrbEqual));
        buttonRow.AddChild(_birthIntroBondEqualBtn);

        _birthIntroBondSuperiorBtn = new Button { Text = "Bond Orb (Superior)" };
        _birthIntroBondSuperiorBtn.Pressed += () =>
            _pendingOrbProgressionRequests.Enqueue(new OrbProgressionRequest(OrbProgressionRequestKind.TameOrbSuperior));
        buttonRow.AddChild(_birthIntroBondSuperiorBtn);

        _birthIntroEnterWorldBtn = new Button { Text = "Enter Open World" };
        _birthIntroEnterWorldBtn.Pressed += () =>
            _pendingOrbProgressionRequests.Enqueue(new OrbProgressionRequest(OrbProgressionRequestKind.CompleteIntro));
        buttonRow.AddChild(_birthIntroEnterWorldBtn);

        vbox.AddChild(buttonRow);

        var nameRow = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        nameRow.AddThemeConstantOverride("separation", 6);
        _orbNameInput = new LineEdit
        {
            PlaceholderText = "Name your Orb Familiar...",
            CustomMinimumSize = new Vector2(240f, 0f)
        };
        _orbNameProposeBtn = new Button { Text = "Name Orb" };
        _orbNameProposeBtn.Pressed += () =>
        {
            if (_orbNameInput != null && !string.IsNullOrWhiteSpace(_orbNameInput.Text))
            {
                ProposeOrbFamiliarName(_orbNameInput.Text);
            }
        };
        nameRow.AddChild(_orbNameInput);
        nameRow.AddChild(_orbNameProposeBtn);
        vbox.AddChild(nameRow);
        _birthIntroPanel.AddChild(vbox);
        _birthIntroCanvas.AddChild(_birthIntroPanel);
        AddChild(_birthIntroCanvas);
    }

    private void UpdateBirthIntroSlideshowUi(in OrbProgressionSnapshot snap)
    {
        if (_birthIntroCanvas == null || _birthIntroPanel == null) return;

        bool show = snap.Birth.IsFreshBirthIntroActive && !_isRadialHollowEarthMode;
        _birthIntroCanvas.Visible = show;
        if (!show) return;

        if (_renderedSlideIndex != snap.Birth.CurrentSlideIndex || _renderedSlideSeed != snap.Birth.SlidePromptSeed)
        {
            _renderedSlideIndex = snap.Birth.CurrentSlideIndex;
            _renderedSlideSeed = snap.Birth.SlidePromptSeed;
            RegenerateAgeUpSlideTexture(snap.Birth.CurrentSlideKind, snap.Birth.SlidePromptSeed);
        }

        if (_birthIntroTitleLabel != null)
        {
            _birthIntroTitleLabel.Text = $"Fresh Birth Chronicle — Slide {snap.Birth.CurrentSlideIndex + 1}/{snap.Birth.TotalSlideCount}";
        }
        if (_birthIntroStageLabel != null)
        {
            string bondTag = snap.FilterAndDump.IsOrbBonded
                ? $"Orb Bonded ({snap.FilterAndDump.BondRank})"
                : snap.Birth.IsOrbBondUnlocked ? "Ready to Bond Orb!" : "Unbonded Birth Light";
            _birthIntroStageLabel.Text = $"Age {snap.Birth.CurrentAgeYears:F1} yrs  |  {snap.Birth.Stage}  |  {bondTag}";
        }
        if (_birthIntroLoreLabel != null)
        {
            _birthIntroLoreLabel.Text = GetSlideNarrativeText(snap.Birth.CurrentSlideKind, snap.Birth.AgeBond, snap.Birth.AgeOpenWorld);
        }
        if (_birthIntroProgressBar != null)
        {
            _birthIntroProgressBar.Value = snap.Birth.StageProgress01;
        }

        bool canBond = snap.FilterAndDump.CanTameOrbNow;
        if (_birthIntroBondEqualBtn != null) _birthIntroBondEqualBtn.Disabled = !canBond;
        if (_birthIntroBondSuperiorBtn != null) _birthIntroBondSuperiorBtn.Disabled = !canBond;
        if (_birthIntroEnterWorldBtn != null) _birthIntroEnterWorldBtn.Disabled = !snap.Birth.IsOrbBondUnlocked;
    }

    private void RegenerateAgeUpSlideTexture(AgeUpSlideKind kind, ulong promptSeed)
    {
        if (_ageUpSlideshowImage == null) return;

        const int width = 96;
        const int height = 48;
        var img = Image.CreateEmpty(width, height, false, Image.Format.Rgba8);
        var prng = new DeterministicPrng(promptSeed);

        Color skyTop = kind switch
        {
            AgeUpSlideKind.NewbornCradleAndLight => new Color(0.08f, 0.10f, 0.22f),
            AgeUpSlideKind.ToddlerFirstSteps => new Color(0.14f, 0.22f, 0.34f),
            AgeUpSlideKind.ChildhoodWonder => new Color(0.18f, 0.34f, 0.48f),
            AgeUpSlideKind.ApprenticeTraining => new Color(0.24f, 0.26f, 0.42f),
            AgeUpSlideKind.ComingOfAgeOrbBond => new Color(0.12f, 0.32f, 0.45f),
            _ => new Color(0.32f, 0.44f, 0.56f)
        };
        Color groundCol = new(0.14f + 0.04f * (int)kind, 0.12f, 0.10f);
        Color orbCol = kind >= AgeUpSlideKind.ComingOfAgeOrbBond
            ? new Color(0.45f, 0.95f, 1.0f)
            : new Color(0.95f, 0.92f, 0.68f);

        float orbCx = width * (0.35f + 0.3f * prng.NextFloat01());
        float orbCy = height * 0.38f;
        float orbR = kind >= AgeUpSlideKind.ComingOfAgeOrbBond ? 8.5f : 5.0f;

        for (int y = 0; y < height; y++)
        {
            float v = y / (float)(height - 1);
            Color rowBase = y > height * 0.68f ? groundCol : skyTop.Lerp(new Color(0.04f, 0.05f, 0.09f), v * 0.5f);
            for (int x = 0; x < width; x++)
            {
                float dx = x - orbCx;
                float dy = y - orbCy;
                float d = MathF.Sqrt(dx * dx + dy * dy);
                float glow = MathF.Exp(-d / orbR);
                float grain = (prng.NextFloat01() - 0.5f) * 0.03f;
                Color px = rowBase.Lerp(orbCol, Math.Clamp(glow, 0.0f, 1.0f));
                px.R = Math.Clamp(px.R + grain, 0.0f, 1.0f);
                px.G = Math.Clamp(px.G + grain, 0.0f, 1.0f);
                px.B = Math.Clamp(px.B + grain, 0.0f, 1.0f);
                img.SetPixel(x, y, px);
            }
        }

        _ageUpSlideTexture = ImageTexture.CreateFromImage(img);
        _ageUpSlideshowImage.Texture = _ageUpSlideTexture;
    }

    private void UpdateOrbBondHaloMesh(in OrbProgressionSnapshot snap)
    {
        if (_orbBondHaloMeshInstance == null)
        {
            _orbBondHaloMaterial = new StandardMaterial3D
            {
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                AlbedoColor = new Color(0.9f, 0.88f, 0.65f, 0.85f),
                EmissionEnabled = true,
                Emission = new Color(0.9f, 0.88f, 0.65f),
                EmissionEnergyMultiplier = 1.6f,
                Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                CullMode = BaseMaterial3D.CullModeEnum.Back
            };

            _orbBondHaloMeshInstance = new MeshInstance3D
            {
                Name = "OrbBondProgressionHalo",
                Mesh = BuildProceduralOrbHaloRingMesh(majorRadius: 0.34f, minorRadius: 0.035f, majorSegs: 20, minorSegs: 8),
                MaterialOverride = _orbBondHaloMaterial,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            };
            AddChild(_orbBondHaloMeshInstance);
        }

        if (_orbBondHaloMeshInstance == null || _orbBondHaloMaterial == null) return;

        SVector3 orbPos = _collectorOrbEngine.Position;
        _orbBondHaloMeshInstance.Visible = _collectorOrbDesiredEnabled;
        _orbBondHaloMeshInstance.Position = new Vector3(orbPos.X, orbPos.Y, orbPos.Z);
        float spin = (snap.Tick % 360UL) * (MathF.PI * 2.0f / 360.0f);
        _orbBondHaloMeshInstance.Rotation = new Vector3(0.35f, spin, 0.25f * MathF.Sin(spin));

        if (!snap.FilterAndDump.IsOrbBonded)
        {
            // Unbonded birth light: small pale wisp ring
            _orbBondHaloMeshInstance.Scale = new Vector3(0.55f, 0.55f, 0.55f);
            Color birthCol = new(0.96f, 0.92f, 0.72f, 0.65f);
            _orbBondHaloMaterial.AlbedoColor = birthCol;
            _orbBondHaloMaterial.Emission = birthCol;
            _orbBondHaloMaterial.EmissionEnergyMultiplier = 1.2f;
        }
        else if (snap.FilterAndDump.BondRank == OrbBondRank.BondedSuperior)
        {
            _orbBondHaloMeshInstance.Scale = new Vector3(1.25f, 1.25f, 1.25f);
            Color supCol = new(0.42f, 0.95f, 1.0f, 0.92f);
            _orbBondHaloMaterial.AlbedoColor = supCol;
            _orbBondHaloMaterial.Emission = supCol;
            _orbBondHaloMaterial.EmissionEnergyMultiplier = 2.8f;
        }
        else
        {
            _orbBondHaloMeshInstance.Scale = new Vector3(1.0f, 1.0f, 1.0f);
            Color eqCol = new(0.45f, 0.82f, 1.0f, 0.85f);
            _orbBondHaloMaterial.AlbedoColor = eqCol;
            _orbBondHaloMaterial.Emission = eqCol;
            _orbBondHaloMaterial.EmissionEnergyMultiplier = 2.1f;
        }
    }

    private void UpdateCliffDumpPortalVisuals(in OrbProgressionSnapshot snap)
    {
        if (_cliffDumpPortalMeshInstance == null)
        {
            _cliffDumpPortalMaterial = new StandardMaterial3D
            {
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                AlbedoColor = new Color(0.85f, 0.35f, 1.0f, 0.88f),
                EmissionEnabled = true,
                Emission = new Color(0.75f, 0.30f, 1.0f),
                EmissionEnergyMultiplier = 2.8f,
                Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                CullMode = BaseMaterial3D.CullModeEnum.Back
            };

            _cliffDumpPortalMeshInstance = new MeshInstance3D
            {
                Name = "CliffDumpPortalVortex",
                Mesh = BuildProceduralOrbHaloRingMesh(majorRadius: 0.72f, minorRadius: 0.08f, majorSegs: 24, minorSegs: 10),
                MaterialOverride = _cliffDumpPortalMaterial,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                Visible = false
            };

            _cliffDumpPortalLight = new OmniLight3D
            {
                Name = "CliffDumpPortalLight",
                LightColor = new Color(0.80f, 0.35f, 1.0f),
                LightEnergy = 1.6f,
                OmniRange = 7.0f
            };
            _cliffDumpPortalMeshInstance.AddChild(_cliffDumpPortalLight);
            AddChild(_cliffDumpPortalMeshInstance);
        }

        if (_cliffDumpEjectaMultiMesh == null)
        {
            var ejectaMat = new StandardMaterial3D
            {
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                VertexColorUseAsAlbedo = true,
                CullMode = BaseMaterial3D.CullModeEnum.Back
            };

            _cliffDumpEjectaMultiMesh = new MultiMesh
            {
                TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
                UseColors = true,
                InstanceCount = MaxCliffDumpVisualParticles,
                VisibleInstanceCount = 0,
                Mesh = BuildProceduralSpellOrbArrayMesh(latSegs: 6, lonSegs: 8)
            };

            _cliffDumpEjectaInstance = new MultiMeshInstance3D
            {
                Name = "CliffDumpPortalEjecta",
                Multimesh = _cliffDumpEjectaMultiMesh,
                MaterialOverride = ejectaMat,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            };
            AddChild(_cliffDumpEjectaInstance);
        }

        if (_cliffDumpPortalMeshInstance != null)
        {
            bool open = snap.FilterAndDump.IsDumpPortalOpen;
            _cliffDumpPortalMeshInstance.Visible = open;
            if (open)
            {
                SVector3 p = snap.FilterAndDump.PortalPosition;
                SVector3 n = snap.FilterAndDump.PortalNormal;
                _cliffDumpPortalMeshInstance.Position = new Vector3(p.X, p.Y, p.Z);
                float yaw = MathF.Atan2(n.X, n.Z);
                float spin = (snap.Tick % 180UL) * (MathF.PI * 2.0f / 180.0f);
                _cliffDumpPortalMeshInstance.Rotation = new Vector3(MathF.PI * 0.5f, yaw, spin);
            }
        }

        // Ingest newly queued cliff ejection events into visual ring
        lock (_ejectionTransferLock)
        {
            for (int i = 0; i < _ejectionTransferCount; i++)
            {
                OrbCliffEjectionEvent evt = _ejectionTransferScratch[i];
                SpawnVisualCliffDumpParticle(in evt);
            }
            _ejectionTransferCount = 0;
        }

        // Step visual particles smoothly and upload to MultiMesh (zero alloc)
        if (_cliffDumpEjectaMultiMesh != null)
        {
            const float dt = 1.0f / 60.0f;
            int vis = 0;
            for (int i = 0; i < MaxCliffDumpVisualParticles; i++)
            {
                ref var pt = ref _cliffDumpVisualParticles[i];
                if (!pt.IsActive) continue;

                pt.Velocity.Y -= 9.81f * dt;
                pt.Position += pt.Velocity * dt;
                pt.LifeRemainingS -= dt;
                if (pt.LifeRemainingS <= 0.0f)
                {
                    pt.IsActive = false;
                    continue;
                }

                var basis = Basis.Identity.Scaled(new Vector3(0.14f, 0.14f, 0.14f));
                var pos = new Vector3(pt.Position.X, pt.Position.Y, pt.Position.Z);
                _cliffDumpEjectaMultiMesh.SetInstanceTransform(vis, new Transform3D(basis, pos));
                _cliffDumpEjectaMultiMesh.SetInstanceColor(vis, new Color(0.85f, 0.55f, 1.0f, 1.0f));
                vis++;
            }
            _cliffDumpEjectaMultiMesh.VisibleInstanceCount = vis;
        }
    }

    private void SpawnVisualCliffDumpParticle(in OrbCliffEjectionEvent evt)
    {
        for (int i = 0; i < MaxCliffDumpVisualParticles; i++)
        {
            if (!_cliffDumpVisualParticles[i].IsActive)
            {
                _cliffDumpVisualParticles[i] = new CliffDumpVisualParticle
                {
                    Position = evt.PortalPosition,
                    Velocity = evt.EjectionVelocity,
                    Material = evt.Material,
                    LifeRemainingS = 2.4f,
                    IsActive = true
                };
                return;
            }
        }
    }

    private static ArrayMesh BuildProceduralOrbHaloRingMesh(float majorRadius, float minorRadius, int majorSegs, int minorSegs)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        for (int i = 0; i < majorSegs; i++)
        {
            float u0 = 2.0f * MathF.PI * i / majorSegs;
            float u1 = 2.0f * MathF.PI * (i + 1) / majorSegs;

            for (int j = 0; j < minorSegs; j++)
            {
                float v0 = 2.0f * MathF.PI * j / minorSegs;
                float v1 = 2.0f * MathF.PI * (j + 1) / minorSegs;

                Vector3 p00 = EvalTorusPoint(majorRadius, minorRadius, u0, v0, out Vector3 c00);
                Vector3 p10 = EvalTorusPoint(majorRadius, minorRadius, u1, v0, out Vector3 c10);
                Vector3 p11 = EvalTorusPoint(majorRadius, minorRadius, u1, v1, out Vector3 c11);
                Vector3 p01 = EvalTorusPoint(majorRadius, minorRadius, u0, v1, out Vector3 c01);

                EmitTorusTriCw(st, p00, p01, p11, (c00 + c01 + c11) / 3.0f);
                EmitTorusTriCw(st, p00, p11, p10, (c00 + c11 + c10) / 3.0f);
            }
        }

        return st.Commit();
    }

    private static Vector3 EvalTorusPoint(float R, float r, float u, float v, out Vector3 center)
    {
        float cosU = MathF.Cos(u);
        float sinU = MathF.Sin(u);
        center = new Vector3(R * cosU, 0.0f, R * sinU);
        float radial = R + r * MathF.Cos(v);
        return new Vector3(radial * cosU, r * MathF.Sin(v), radial * sinU);
    }

    private static void EmitTorusTriCw(SurfaceTool st, Vector3 a, Vector3 b, Vector3 c, Vector3 tubeCenter)
    {
        Vector3 cross = (b - a).Cross(c - a);
        if (cross.LengthSquared() < 1e-10f) return;
        Vector3 outwardHint = (a + b + c) / 3.0f - tubeCenter;
        if (cross.Dot(outwardHint) > 0.0f)
        {
            (b, c) = (c, b);
            cross = -cross;
        }
        Vector3 n = (-cross).Normalized();
        st.SetNormal(n); st.SetColor(Colors.White); st.AddVertex(a);
        st.SetNormal(n); st.SetColor(Colors.White); st.AddVertex(b);
        st.SetNormal(n); st.SetColor(Colors.White); st.AddVertex(c);
    }

    private static string GetSlideNarrativeText(AgeUpSlideKind kind, float ageBond, float ageOpenWorld) => kind switch
    {
        AgeUpSlideKind.NewbornCradleAndLight =>
            "At your birth, a quiet, seemingly useless orb of light coalesces above your cradle—silent and untamed.",
        AgeUpSlideKind.ToddlerFirstSteps =>
            "First steps on carved stone. The light drifts lazily behind your shoulder, ignoring blades and tools alike.",
        AgeUpSlideKind.ChildhoodWonder =>
            "Through childhood winters, elders mistake the wisp for an ordinary hearth-spark; only you feel its patient hum.",
        AgeUpSlideKind.ApprenticeTraining =>
            "As apprentice years sharpen your hands, the orb begins resonating with raw minerals and stray runes.",
        AgeUpSlideKind.ComingOfAgeOrbBond =>
            $"Age {ageBond:F0}: Coming of Age. Bond with the orb as an Equal or Superior to unlock active vacuuming, KeepFilters, CliffDump portals, combinatorial OrbSpellcraft, and the Origin-Portal quest.",
        _ =>
            $"Age {ageOpenWorld:F0}: Open-World Departure. Stepping beyond your homeland awakens the Narrative Director and seals your First-Soul lineage."
    };
}
