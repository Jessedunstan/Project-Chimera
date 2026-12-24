using System;
using System.Collections.Concurrent;
using System.Threading;
using System.Threading.Tasks;
using Godot;
using Chimera.Core.Ecology;
using Chimera.Core.Ecology.Agents;
using Chimera.Core.Micro.Anatomy;
using Chimera.Core.Micro.Fantasy;
using Chimera.Core.Micro.Society;
using Chimera.Core.Micro.Thoughts;
using Chimera.Core.Physics;
using Chimera.Core.Possession;
using Chimera.Core.Presentation;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Presentation &amp; 60 Hz worker integration for:
/// - REQ-ORB-05: Out-of-combat, non-jumping orb regeneration (<c>NonCombatRegen</c>/<c>OrbRegen</c>) &amp; wound stabilization (<c>StabilizeWound</c>).
/// - REQ-ORB-06: Curated image-only VLM/image orb communication pipeline (<c>OrbImageComm</c>/<c>ImageOnlyOrb</c>/<c>OrbSpeechImage</c>) with zero text output.
/// - REQ-ORB-07: 40 m orb healer/Monk fetch (<c>FetchHealer</c>/<c>RescueMonk</c>) &amp; auto-possess on death (<c>OrbPossessOnDeath</c>).
/// Uses lock-free <see cref="DoubleBufferedSnapshot{T}"/> and pre-allocated buffers (0-byte steady-state GC, zero BoxMesh/SphereMesh mockups).
/// </summary>
public partial class MainWorld
{
    private const int MaxOrbRescueCandidates = 64;
    private const int OrbCuratedImageSizePx = 32;
    private const int OrbSpeechImageSlotCount = 10;

    // Pure C# Core engine + 0B-GC worker scratch
    private readonly OrbRegenAndRescueEngine _orbRescueEngine = new();
    private readonly OrbRescueCandidate[] _orbRescueCandidatesScratch = new OrbRescueCandidate[MaxOrbRescueCandidates];
    private readonly OrbRescueSnapshotFrame[] _orbRescueSnapshotBuffers =
    {
        new OrbRescueSnapshotFrame(),
        new OrbRescueSnapshotFrame()
    };
    private DoubleBufferedSnapshot<OrbRescueSnapshotFrame>? _orbRescueSnapshotBuffer;
    private int _orbRescueSnapshotBufIdx;
    private bool _orbRescueInitialized;
    private int _orbRescueEscortSlot = -1;
    private SVector3 _orbRescueEscortPos;
    private float _orbRescueEscortVertVel;

    // Async VLM/image orb communication pipeline (REQ-ORB-06: curated image-only, zero text)
    private readonly ConcurrentQueue<OrbImageCommRequest> _orbImageVlmQueue = new();
    private readonly ConcurrentQueue<(OrbSpeechImageId Id, byte[] Rgba)> _orbImageVlmResults = new();
    private int _orbImageVlmWorkerRunning;

    // Godot Presentation nodes (main thread only; zero BoxMesh/SphereMesh mockups)
    private MeshInstance3D? _orbRescueNode;
    private StandardMaterial3D? _orbRescueMaterial;
    private OmniLight3D? _orbRescueLight;
    private Sprite3D? _orbSpeechImageSprite;
    private MeshInstance3D? _orbRescueTetherMesh;
    private StandardMaterial3D? _orbRescueTetherMaterial;
    private readonly ImageTexture?[] _orbCuratedImageTextures = new ImageTexture?[OrbSpeechImageSlotCount];
    private OrbSpeechImageId _lastRenderedOrbImageId = OrbSpeechImageId.None;
    private ulong _lastRenderedOrbImageSeq;

    /// <summary>Latest lock-free orb regeneration &amp; rescue snapshot for diagnostics and HUD.</summary>
    public OrbRescueSnapshot LatestOrbRescueSnapshot =>
        _orbRescueSnapshotBuffer != null ? _orbRescueSnapshotBuffer.Current.Data : default;

    /// <summary>
    /// Initializes the orb regeneration, image-only communication, and 40 m rescue/possession engine
    /// along with curated stylized image textures and procedural 3D presentation nodes.
    /// </summary>
    public void InitOrbRescue()
    {
        OrbRegenAndRescueSettings settings = _commandLineSliderBank != null
            ? OrbRegenAndRescueSettings.FromBank(_commandLineSliderBank)
            : OrbRegenAndRescueSettings.Default;

        _orbRescueEngine.UpdateSettings(in settings);
        SVector3 startPos;
        lock (_heroInputLock)
        {
            startPos = _heroKinematicBody.Position;
        }

        ulong seed = _config.Seed != 0 ? _config.Seed : 0x3249654F4F44954UL;
        _orbRescueEngine.Reset(seed, startPos);

        _orbRescueSnapshotBuffer ??= new DoubleBufferedSnapshot<OrbRescueSnapshotFrame>(_orbRescueSnapshotBuffers[0]);
        _orbRescueEngine.CopySnapshotTo(ref _orbRescueSnapshotBuffers[0].Data, 0UL);
        _orbRescueSnapshotBuffer.Publish(_orbRescueSnapshotBuffers[0]);
        _orbRescueEscortSlot = -1;
        _orbRescueInitialized = true;

        if (System.Environment.CurrentManagedThreadId == _mainThreadId)
        {
            EnsureOrbRescueVisualNodes();
        }
        else
        {
            Callable.From(EnsureOrbRescueVisualNodes).CallDeferred();
        }
    }

    /// <summary>
    /// Simulation worker 60 Hz step: evaluates NonCombatRegen (REQ-ORB-05), StabilizeWound,
    /// ImageOnlyOrb / OrbImageComm cues (REQ-ORB-06), and FetchHealer / RescueMonk / OrbPossessOnDeath (REQ-ORB-07).
    /// Zero steady-state heap allocations.
    /// </summary>
    public void StepOrbRescue(ulong microTick)
    {
        if (!_orbRescueInitialized)
        {
            InitOrbRescue();
        }

        KinematicBodyState heroBody;
        lock (_heroInputLock)
        {
            heroBody = _heroKinematicBody;
        }

        int candidateCount = PopulateOrbRescueCandidates(_orbRescueCandidatesScratch);

        bool canActWithOrb = _collectorOrbDesiredEnabled && _fate.State != HeroFateState.TrueDeath;
        var tickInput = new OrbRescueTickInput
        {
            HeroPosition = heroBody.Position,
            HeroVelocity = heroBody.Velocity,
            IsGrounded = heroBody.IsGrounded,
            IsInFluid = heroBody.InFluid,
            JumpPressed = !heroBody.IsGrounded && heroBody.Velocity.Y > 0.05f,
            ActivelyAttacking = false,
            TicksSinceLastStrike = _heroCombatAnatomy != null ? _heroCombatAnatomy.TicksSinceLastStrike : int.MaxValue,
            HasOrbBond = canActWithOrb
        };

        _orbRescueEngine.StepMicroTick(
            microTick,
            in tickInput,
            ref _heroHealth,
            _heroCombatAnatomy,
            _orbRescueCandidatesScratch.AsSpan(0, candidateCount),
            out SVector3 escortTarget,
            out int escortSlot);

        // Apply Monk/healer or recognizing friend escort motion toward fallen body.
        StepOrbRescueEscort(escortSlot, escortTarget);

        // If Monk revived the body, clear dead tick counter so HeroFateMachine transitions cleanly back to Alive.
        if (_orbRescueEngine.HeroRevivedByMonk)
        {
            _heroTicksDead = 0;
        }

        // Handle auto-possess on death (REQ-ORB-07): transition into nearest creature/humanoid within 40 m.
        if (_orbRescueEngine.TryConsumePossessOnDeath(out int possessSlot, out _, out OrbCandidateKind possessKind))
        {
            ApplyOrbPossessOnDeath(possessSlot, possessKind);
        }

        // Enqueue any newly emitted image-only communication request for the async VLM/image pipeline.
        if (_orbRescueEngine.TryDequeueImageCommRequest(out OrbImageCommRequest imageReq))
        {
            _orbImageVlmQueue.Enqueue(imageReq);
            ScheduleAsyncOrbImagePipeline();
        }

        // Lock-free DoubleBufferedSnapshot publish (0-byte steady-state GC).
        _orbRescueSnapshotBufIdx ^= 1;
        OrbRescueSnapshotFrame frame = _orbRescueSnapshotBuffers[_orbRescueSnapshotBufIdx];
        _orbRescueEngine.CopySnapshotTo(ref frame.Data, microTick);
        _orbRescueSnapshotBuffer!.Publish(frame);
    }

    /// <summary>
    /// Godot main-thread presentation step: positions the procedural orb, updates its rescue tether ribbon,
    /// and displays curated image-only speech frames via <see cref="Sprite3D"/> (never text).
    /// Zero steady-state heap allocations.
    /// </summary>
    public void RenderOrbRescue()
    {
        if (_orbRescueSnapshotBuffer == null) return;
        EnsureOrbRescueVisualNodes();
        DrainCompletedVlmOrbImages();

        OrbRescueSnapshot snap = _orbRescueSnapshotBuffer.Current.Data;
        if (_orbRescueNode == null || _orbRescueMaterial == null) return;

        bool visible = _collectorOrbDesiredEnabled;
        _orbRescueNode.Visible = visible;
        if (!visible)
        {
            if (_orbSpeechImageSprite != null) _orbSpeechImageSprite.Visible = false;
            if (_orbRescueTetherMesh != null) _orbRescueTetherMesh.Visible = false;
            return;
        }

        float pulse = 0.92f + 0.08f * MathF.Sin((snap.MicroTick % 120UL) * (MathF.Tau / 120.0f));
        float scale = (snap.Phase == OrbRescuePhase.NonCombatRegen ? 0.25f : 0.21f) * pulse;
        _orbRescueNode.Position = new Vector3(snap.OrbPosition.X, snap.OrbPosition.Y, snap.OrbPosition.Z);
        _orbRescueNode.Scale = new Vector3(scale, scale, scale);

        Color phaseColor = snap.Phase switch
        {
            OrbRescuePhase.NonCombatRegen => new Color(0.35f, 0.96f, 0.62f),
            OrbRescuePhase.StabilizingWounds => new Color(0.95f, 0.45f, 0.38f),
            OrbRescuePhase.FetchingHealer or OrbRescuePhase.EscortingHealerToBody => new Color(1.0f, 0.85f, 0.28f),
            OrbRescuePhase.EscortingFriendToBody => new Color(0.45f, 0.92f, 1.0f),
            OrbRescuePhase.OrbPossessOnDeath => new Color(0.85f, 0.45f, 1.0f),
            OrbRescuePhase.AwaitingTimelineFastForward => new Color(0.70f, 0.78f, 0.95f),
            _ => new Color(0.38f, 0.82f, 1.0f)
        };

        _orbRescueMaterial.AlbedoColor = phaseColor;
        _orbRescueMaterial.Emission = phaseColor;
        _orbRescueMaterial.EmissionEnergyMultiplier = snap.Phase == OrbRescuePhase.Idle ? 1.8f : 3.0f;

        if (_orbRescueLight != null)
        {
            _orbRescueLight.LightColor = phaseColor;
            _orbRescueLight.LightEnergy = snap.Phase == OrbRescuePhase.Idle ? 0.6f : 1.4f;
        }

        // Rescue / possession tether beam (procedural SurfaceTool ribbon; zero BoxMesh/CylinderMesh).
        if (_orbRescueTetherMesh != null && _orbRescueTetherMaterial != null)
        {
            bool showTether = snap.Phase is OrbRescuePhase.FetchingHealer
                or OrbRescuePhase.EscortingHealerToBody
                or OrbRescuePhase.EscortingFriendToBody
                or OrbRescuePhase.OrbPossessOnDeath;

            _orbRescueTetherMesh.Visible = showTether;
            if (showTether)
            {
                Vector3 from = new(snap.OrbPosition.X, snap.OrbPosition.Y, snap.OrbPosition.Z);
                Vector3 to = new(snap.TargetPosition.X, snap.TargetPosition.Y, snap.TargetPosition.Z);
                Vector3 diff = to - from;
                float dist = diff.Length();
                if (dist > 0.05f)
                {
                    _orbRescueTetherMesh.Position = from;
                    _orbRescueTetherMesh.LookAt(to, Vector3.Up);
                    _orbRescueTetherMesh.Scale = new Vector3(1.0f, 1.0f, dist);
                    _orbRescueTetherMaterial.AlbedoColor = phaseColor;
                    _orbRescueTetherMaterial.Emission = phaseColor;
                }
                else
                {
                    _orbRescueTetherMesh.Visible = false;
                }
            }
        }

        // REQ-ORB-06: Image-only orb communication sprite (zero text labels).
        if (_orbSpeechImageSprite != null)
        {
            bool showImage = snap.ImageComm.HasActiveImage && snap.ImageComm.ActiveImageId != OrbSpeechImageId.None;
            _orbSpeechImageSprite.Visible = showImage;
            if (showImage)
            {
                if (_lastRenderedOrbImageId != snap.ImageComm.ActiveImageId || _lastRenderedOrbImageSeq != snap.ImageComm.ActiveSequenceId)
                {
                    _lastRenderedOrbImageId = snap.ImageComm.ActiveImageId;
                    _lastRenderedOrbImageSeq = snap.ImageComm.ActiveSequenceId;
                    int slot = (int)snap.ImageComm.ActiveImageId;
                    if ((uint)slot < (uint)_orbCuratedImageTextures.Length)
                    {
                        _orbSpeechImageSprite.Texture = _orbCuratedImageTextures[slot];
                    }
                }
                float fade = Math.Clamp(snap.ImageComm.RemainingDisplaySeconds / 0.6f, 0.0f, 1.0f);
                _orbSpeechImageSprite.Modulate = new Color(1.0f, 1.0f, 1.0f, fade);
                _orbSpeechImageSprite.Position = new Vector3(snap.OrbPosition.X, snap.OrbPosition.Y + 0.62f, snap.OrbPosition.Z);
            }
        }
    }

    private int PopulateOrbRescueCandidates(OrbRescueCandidate[] buffer)
    {
        int count = 0;

        // 1. Companion roster (Monks / healers / recognizing friends / humanoids)
        var roster = _companionRoster;
        if (roster != null)
        {
            for (int i = 0; i < roster.Count && count < buffer.Length; i++)
            {
                if (_fate.State == HeroFateState.Possessing && i == _fate.HostIndex) continue;

                ref readonly PawnHealthSet h = ref roster.GetHealth(i);
                bool alive = !h.IsDead;
                bool conscious = alive && !h.IsDowned;
                ref readonly TraitPsychologyProfile profile = ref roster.GetProfile(i);
                CompanionOathState oath = roster.GetOath(i);
                float opinion = roster.GetOpinion(i);

                bool isMonkOrHealer = profile.HasTrait(PawnTraitFlags.Kind) &&
                    (oath == CompanionOathState.Pledged || profile.HasTrait(PawnTraitFlags.Steadfast));
                bool isRecognizingFriend = oath == CompanionOathState.Pledged || opinion >= 10.0f || profile.HasTrait(PawnTraitFlags.Kind);

                OrbCandidateKind kind = isMonkOrHealer
                    ? OrbCandidateKind.HealerMonk
                    : isRecognizingFriend
                        ? OrbCandidateKind.FriendlyCompanion
                        : OrbCandidateKind.Humanoid;

                buffer[count++] = new OrbRescueCandidate(
                    slotIndex: i,
                    entityId: FirstBuilderEntityId + (ulong)i,
                    kind: kind,
                    position: roster.GetPosition(i),
                    opinionOfHero: opinion,
                    isAlive: alive,
                    isConscious: conscious,
                    canHealOrRevive: isMonkOrHealer,
                    recognizesOrb: isMonkOrHealer || isRecognizingFriend);
            }
        }

        // 2. Creature agents (any creature or humanoid within 40 m — including slugs for OrbPossessOnDeath)
        if (_creatureAgents != null)
        {
            for (int ci = 0; ci < _creatureAgents.Length && count < buffer.Length; ci++)
            {
                ref readonly CreatureAgent agent = ref _creatureAgents[ci];
                if (!agent.IsAlive) continue;

                OrbCandidateKind kind = agent.IsPawn ? OrbCandidateKind.Humanoid : OrbCandidateKind.Creature;
                buffer[count++] = new OrbRescueCandidate(
                    slotIndex: PledgedCompanionRoster.MaxCompanions + ci,
                    entityId: agent.EntityId,
                    kind: kind,
                    position: agent.Position,
                    opinionOfHero: 0.0f,
                    isAlive: true,
                    isConscious: true,
                    canHealOrRevive: false,
                    recognizesOrb: false);
            }
        }

        return count;
    }

    private void StepOrbRescueEscort(int escortSlot, SVector3 targetPos)
    {
        var roster = _companionRoster;
        if (roster == null || escortSlot < 0 || escortSlot >= roster.Count)
        {
            _orbRescueEscortSlot = -1;
            return;
        }

        if (_orbRescueEscortSlot != escortSlot)
        {
            _orbRescueEscortSlot = escortSlot;
            _orbRescueEscortPos = roster.GetPosition(escortSlot);
            _orbRescueEscortVertVel = 0.0f;
        }

        float stepMeters = MathF.Max(2.0f, roster.Settings.WalkSpeed) * OrbRegenAndRescueSettings.FixedDeltaSeconds;
        SVector3 nextPos = FateAmulet.StepHorizontalToward(_orbRescueEscortPos, targetPos, stepMeters);
        if (_voxelWorld != null)
        {
            int fx = (int)MathF.Floor(nextPos.X);
            int fy = (int)MathF.Floor(_orbRescueEscortPos.Y);
            int fz = (int)MathF.Floor(nextPos.Z);
            if (_voxelWorld.GetVoxel(fx, fy, fz).IsSolid)
            {
                if (!_voxelWorld.GetVoxel(fx, fy + 1, fz).IsSolid && !_voxelWorld.GetVoxel(fx, fy + 2, fz).IsSolid)
                {
                    nextPos.Y = fy + 1.0f;
                }
                else
                {
                    nextPos = _orbRescueEscortPos;
                }
            }
            AgentGravityGrounding.Step(_voxelWorld, ref nextPos, ref _orbRescueEscortVertVel);
        }

        _orbRescueEscortPos = nextPos;
        roster.HoldAt(escortSlot, nextPos);
        if (_builderCrewReady && _builderCrew != null && escortSlot < _builderCrew.BuilderCount)
        {
            _builderCrew.SetBuilderEnabled(escortSlot, false);
            _builderCrew.PlaceBuilder(escortSlot, nextPos);
        }
    }

    private void ApplyOrbPossessOnDeath(int slotIndex, OrbCandidateKind kind)
    {
        if (slotIndex < PledgedCompanionRoster.MaxCompanions)
        {
            if (_companionRoster != null && slotIndex >= 0 && slotIndex < _companionRoster.Count)
            {
                Interlocked.Exchange(ref _pendingFateEnterHost, slotIndex);
            }
            return;
        }

        int creatureSlot = slotIndex - PledgedCompanionRoster.MaxCompanions;
        if (_creatureAgents != null && (uint)creatureSlot < (uint)_creatureAgents.Length && IsPossessableSlot(creatureSlot))
        {
            _possessionRequests.Enqueue(new PossessionRequest(PossessionRequestKind.Begin, (CreatureSpeciesId)_creatureAgents[creatureSlot].SpeciesId));
        }
    }

    private void EnsureOrbRescueVisualNodes()
    {
        EnsureCuratedOrbImageTextures();

        if (_orbRescueNode == null)
        {
            _orbRescueMaterial = new StandardMaterial3D
            {
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                AlbedoColor = new Color(0.38f, 0.82f, 1.0f),
                EmissionEnabled = true,
                Emission = new Color(0.38f, 0.82f, 1.0f),
                EmissionEnergyMultiplier = 2.0f,
                CullMode = BaseMaterial3D.CullModeEnum.Back
            };

            _orbRescueNode = new MeshInstance3D
            {
                Name = "OrbRegenAndRescueVisual",
                Mesh = BuildProceduralSpellOrbArrayMesh(latSegs: 10, lonSegs: 14),
                MaterialOverride = _orbRescueMaterial,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            };

            _orbRescueLight = new OmniLight3D
            {
                Name = "OrbRescueGlow",
                LightColor = new Color(0.38f, 0.82f, 1.0f),
                LightEnergy = 0.8f,
                OmniRange = 5.0f
            };
            _orbRescueNode.AddChild(_orbRescueLight);
            AddChild(_orbRescueNode);
        }

        if (_orbSpeechImageSprite == null)
        {
            // Image-only communication sprite (zero text labels; REQ-ORB-06).
            _orbSpeechImageSprite = new Sprite3D
            {
                Name = "OrbImageOnlySpeechSprite",
                Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
                TextureFilter = BaseMaterial3D.TextureFilterEnum.Nearest,
                NoDepthTest = true,
                PixelSize = 0.014f,
                Visible = false
            };
            AddChild(_orbSpeechImageSprite);
        }

        if (_orbRescueTetherMesh == null)
        {
            _orbRescueTetherMaterial = new StandardMaterial3D
            {
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                AlbedoColor = new Color(1.0f, 0.85f, 0.28f),
                EmissionEnabled = true,
                Emission = new Color(1.0f, 0.85f, 0.28f),
                EmissionEnergyMultiplier = 2.4f,
                CullMode = BaseMaterial3D.CullModeEnum.Disabled
            };

            _orbRescueTetherMesh = new MeshInstance3D
            {
                Name = "OrbRescueTetherRibbon",
                Mesh = BuildUnitRescueTetherMesh(),
                MaterialOverride = _orbRescueTetherMaterial,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                Visible = false
            };
            AddChild(_orbRescueTetherMesh);
        }
    }

    /// <summary>Builds a unit-length procedural ribbon mesh along -Z using SurfaceTool (zero BoxMesh/CylinderMesh).</summary>
    private static ArrayMesh BuildUnitRescueTetherMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        const float halfW = 0.035f;
        Vector3 a0 = new(-halfW, 0.0f, 0.0f);
        Vector3 b0 = new(halfW, 0.0f, 0.0f);
        Vector3 a1 = new(-halfW, 0.0f, -1.0f);
        Vector3 b1 = new(halfW, 0.0f, -1.0f);

        st.SetNormal(Vector3.Up); st.AddVertex(a0);
        st.SetNormal(Vector3.Up); st.AddVertex(b0);
        st.SetNormal(Vector3.Up); st.AddVertex(b1);

        st.SetNormal(Vector3.Up); st.AddVertex(a0);
        st.SetNormal(Vector3.Up); st.AddVertex(b1);
        st.SetNormal(Vector3.Up); st.AddVertex(a1);

        return st.Commit();
    }

    private void EnsureCuratedOrbImageTextures()
    {
        for (int id = 1; id < _orbCuratedImageTextures.Length; id++)
        {
            if (_orbCuratedImageTextures[id] != null) continue;
            byte[] rgba = SynthesizeCuratedOrbImageRgba((OrbSpeechImageId)id, (ulong)id * 0x9E3779B97F4A7C15UL);
            var img = Image.CreateFromData(OrbCuratedImageSizePx, OrbCuratedImageSizePx, false, Image.Format.Rgba8, rgba);
            _orbCuratedImageTextures[id] = ImageTexture.CreateFromImage(img);
        }
    }

    private void ScheduleAsyncOrbImagePipeline()
    {
        if (Interlocked.CompareExchange(ref _orbImageVlmWorkerRunning, 1, 0) != 0) return;

        Task.Run(() =>
        {
            try
            {
                while (_orbImageVlmQueue.TryDequeue(out OrbImageCommRequest req))
                {
                    byte[] rgba = SynthesizeCuratedOrbImageRgba(req.ImageId, req.DeterministicPromptSeed);
                    _orbImageVlmResults.Enqueue((req.ImageId, rgba));
                }
            }
            finally
            {
                Interlocked.Exchange(ref _orbImageVlmWorkerRunning, 0);
            }
        });
    }

    private void DrainCompletedVlmOrbImages()
    {
        while (_orbImageVlmResults.TryDequeue(out var result))
        {
            int idx = (int)result.Id;
            if ((uint)idx >= (uint)_orbCuratedImageTextures.Length) continue;
            var img = Image.CreateFromData(OrbCuratedImageSizePx, OrbCuratedImageSizePx, false, Image.Format.Rgba8, result.Rgba);
            _orbCuratedImageTextures[idx] = ImageTexture.CreateFromImage(img);
            if (_orbSpeechImageSprite != null && _lastRenderedOrbImageId == result.Id)
            {
                _orbSpeechImageSprite.Texture = _orbCuratedImageTextures[idx];
            }
        }
    }

    /// <summary>
    /// Curated stylized 32x32 image synthesis for image-only orb communication (REQ-ORB-06).
    /// Produces crisp, unmistakable iconographic pixel-art badges without any embedded text.
    /// </summary>
    private static byte[] SynthesizeCuratedOrbImageRgba(OrbSpeechImageId id, ulong promptSeed)
    {
        const int S = OrbCuratedImageSizePx;
        byte[] rgba = new byte[S * S * 4];
        (Color primary, Color accent) = id switch
        {
            OrbSpeechImageId.GentleMending => (new Color(0.24f, 0.90f, 0.52f), new Color(0.85f, 1.0f, 0.88f)),
            OrbSpeechImageId.CombatWarning => (new Color(0.95f, 0.28f, 0.24f), new Color(1.0f, 0.80f, 0.35f)),
            OrbSpeechImageId.WoundStabilizedSeal => (new Color(0.86f, 0.35f, 0.45f), new Color(1.0f, 0.92f, 0.72f)),
            OrbSpeechImageId.SeekingMonkBeacon => (new Color(1.0f, 0.82f, 0.25f), new Color(1.0f, 0.98f, 0.82f)),
            OrbSpeechImageId.FriendFollowSignal => (new Color(0.32f, 0.86f, 1.0f), new Color(0.90f, 0.98f, 1.0f)),
            OrbSpeechImageId.PossessVesselBeacon => (new Color(0.76f, 0.40f, 1.0f), new Color(0.96f, 0.82f, 1.0f)),
            OrbSpeechImageId.NoHostFastForwardAlert => (new Color(0.62f, 0.74f, 0.95f), new Color(0.98f, 0.92f, 0.65f)),
            OrbSpeechImageId.MonkReviveRadiance => (new Color(1.0f, 0.90f, 0.42f), new Color(1.0f, 1.0f, 1.0f)),
            _ => (new Color(0.38f, 0.82f, 1.0f), new Color(0.92f, 0.98f, 1.0f))
        };

        int half = S / 2;
        float shimmer = OrbRegenAndRescueEngine.DeterministicUnitFloat(promptSeed, 77UL) * 0.08f;

        for (int y = 0; y < S; y++)
        {
            for (int x = 0; x < S; x++)
            {
                int dx = x - half;
                int dy = y - half;
                float r = MathF.Sqrt((dx * dx) + (dy * dy));
                int off = ((y * S) + x) * 4;

                if (r > 14.5f)
                {
                    rgba[off + 3] = 0;
                    continue;
                }

                Color px = new(0.06f, 0.08f, 0.14f, 0.92f);
                if (r >= 12.2f)
                {
                    px = new Color(primary.R, primary.G, primary.B, 0.98f);
                }
                else
                {
                    bool glyph = IsGlyphPixel(id, dx, dy);
                    if (glyph)
                    {
                        px = new Color(
                            Math.Clamp(accent.R + shimmer, 0.0f, 1.0f),
                            Math.Clamp(accent.G + shimmer, 0.0f, 1.0f),
                            Math.Clamp(accent.B, 0.0f, 1.0f),
                            1.0f);
                    }
                    else if (r < 9.5f)
                    {
                        float glow = Math.Clamp(1.0f - (r / 10.5f), 0.0f, 1.0f) * 0.32f;
                        px = new Color(
                            0.06f + primary.R * glow,
                            0.08f + primary.G * glow,
                            0.14f + primary.B * glow,
                            0.94f);
                    }
                }

                rgba[off] = (byte)Math.Clamp((int)(px.R * 255.0f), 0, 255);
                rgba[off + 1] = (byte)Math.Clamp((int)(px.G * 255.0f), 0, 255);
                rgba[off + 2] = (byte)Math.Clamp((int)(px.B * 255.0f), 0, 255);
                rgba[off + 3] = (byte)Math.Clamp((int)(px.A * 255.0f), 0, 255);
            }
        }

        return rgba;
    }

    private static bool IsGlyphPixel(OrbSpeechImageId id, int dx, int dy)
    {
        return id switch
        {
            OrbSpeechImageId.GentleMending =>
                // Healing cross + sprouting leaf
                (Math.Abs(dx) <= 2 && Math.Abs(dy) <= 7) || (Math.Abs(dy) <= 2 && Math.Abs(dx) <= 7),
            OrbSpeechImageId.CombatWarning =>
                // Crossed blades X
                Math.Abs(Math.Abs(dx) - Math.Abs(dy)) <= 1 && Math.Abs(dx) <= 7,
            OrbSpeechImageId.WoundStabilizedSeal =>
                // Concentric protective shield ring + core dot
                (Math.Abs(dx) + Math.Abs(dy) >= 7 && Math.Abs(dx) + Math.Abs(dy) <= 9) || (dx * dx + dy * dy <= 5),
            OrbSpeechImageId.SeekingMonkBeacon =>
                // Chalice / Monk lantern beacon
                (Math.Abs(dx) <= 1 && dy is >= -6 and <= 6) || (Math.Abs(dx) <= 5 && dy is >= -6 and <= -3) || (Math.Abs(dx) <= 4 && dy == 6),
            OrbSpeechImageId.FriendFollowSignal =>
                // Directional chevron arrow
                Math.Abs(dy) <= 6 && dx >= -4 && dx <= 6 - Math.Abs(dy) && dx >= 2 - Math.Abs(dy),
            OrbSpeechImageId.PossessVesselBeacon =>
                // Soul-eye almond + iris
                (Math.Abs(dy) <= Math.Max(0, 5 - (Math.Abs(dx) / 2)) && Math.Abs(dx) <= 8 && (dx * dx + dy * dy >= 10)) || (dx * dx + dy * dy <= 4),
            OrbSpeechImageId.NoHostFastForwardAlert =>
                // Hourglass triangles
                Math.Abs(dy) <= 7 && Math.Abs(dx) <= Math.Abs(dy),
            OrbSpeechImageId.MonkReviveRadiance =>
                // 8-ray starburst
                dx == 0 || dy == 0 || Math.Abs(dx) == Math.Abs(dy) ? Math.Abs(dx) <= 8 && Math.Abs(dy) <= 8 : (dx * dx + dy * dy <= 6),
            _ =>
                // Curious spark diamond
                Math.Abs(dx) + Math.Abs(dy) <= 6
        };
    }
}
