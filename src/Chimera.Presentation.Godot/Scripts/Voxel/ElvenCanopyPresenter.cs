using System;
using Chimera.Core.Macro.Settlements;
using Chimera.Core.Presentation;
using Godot;
using SVector3 = System.Numerics.Vector3;
using SVector4 = System.Numerics.Vector4;

namespace Chimera.Presentation.Godot.Voxel;

/// <summary>
/// Draws the elves of an <see cref="ElvenSettlementEngine"/> as articulated humanoid voxel rigs (no primitive mesh
/// mockups, Law IV). Body height comes from the stature of each elf (Core phenotype, slider-driven). The walk
/// cycle comes from the distance that the elf moved. A singing elf glows and shows its activity above its head.
/// </summary>
public partial class ElvenCanopyPresenter : Node3D
{
    /// <summary>Height of the humanoid rig mesh at scale 1 (a property of the rig art).</summary>
    public const float RigHeightAtUnitScaleM = 1.8f;

    private static readonly SVector3 CalmCloakRgb = new(0.22f, 0.50f, 0.30f);    // leaf-green cloak (art colour)
    private static readonly SVector3 GrievingCloakRgb = new(0.42f, 0.42f, 0.46f); // ash-grey cloak (art colour)
    private static readonly SVector3 ForageCloakTint = new(0.28f, 0.58f, 0.24f); // moss-green accent while foraging
    private static readonly SVector3 TendCloakTint = new(0.32f, 0.62f, 0.42f);   // sap-emerald accent while tending
    private static readonly string[] ActivityLabels = { "Rests", "Forages", "Sings the wood", "Tends the tree", "Keeps watch", "Mourns" };
    private static readonly string[] ActivityIcons = { "💤", "🍃", "🎶", "🌿", "👁", "🕯" };

    private readonly HumanoidVoxelRigNode?[] _rigs = new HumanoidVoxelRigNode?[ElvenSettlementEngine.MaxElves];
    private readonly Vector3[] _lastPositions = new Vector3[ElvenSettlementEngine.MaxElves];
    private readonly float[] _walkPhases = new float[ElvenSettlementEngine.MaxElves];
    private readonly float[] _walkBlends = new float[ElvenSettlementEngine.MaxElves];
    private readonly int[] _lastLabelKeys = CreateInitialLabelKeys();
    private readonly int[] _slotElfIds = CreateFreeSlots(); // stable elf id that owns each rig slot, or -1
    private readonly bool[] _slotSeen = new bool[ElvenSettlementEngine.MaxElves];
    private readonly int[] _activityCounts = new int[ElvenSettlementEngine.ActivityCount];

    // Unified [V] Commander Mode designation state (main thread only)
    private int _commanderOrderCount;
    private string _commanderSummary = string.Empty;
    private int _commanderFocusTalanY = int.MinValue;
    private ElvenActivity? _commanderOrderedActivity;
    private int _commanderFocusTree = -1;
    private Label3D? _commanderStatusLabel;
    private Vector3 _lastFocusAnchor;

    private static int[] CreateFreeSlots()
    {
        var ids = new int[ElvenSettlementEngine.MaxElves];
        Array.Fill(ids, -1);
        return ids;
    }

    private static int[] CreateInitialLabelKeys()
    {
        var keys = new int[ElvenSettlementEngine.MaxElves];
        Array.Fill(keys, -1);
        return keys;
    }

    /// <summary>Rig slot of a stable elf id, or -1. A rig follows its elf by id: an index moves when another elf dies.</summary>
    private int FindSlot(int elfId) => Array.IndexOf(_slotElfIds, elfId);

    /// <summary>Leg length as a fraction of stature (from the Core slider). One full leg swing covers two leg lengths.</summary>
    public float LegLengthRatio { get; set; }

    /// <summary>Elves farther than this from the camera are hidden (the streamed terrain radius).</summary>
    public float VisibleRangeM { get; set; }

    public int VisibleElfCount { get; private set; }
    public int CommanderOrderCount => _commanderOrderCount;
    public string CommanderFocusSummary => _commanderSummary;

    /// <summary>
    /// Main thread: binds unified [V] Commander Mode designations (talan/room orders, song-shaping, tending, foraging)
    /// so live Elven rigs display active Commander focus without per-frame string allocation.
    /// </summary>
    public void ApplyCommanderDesignations(
        int activeOrderCount,
        string focusSummary,
        int focusTalanY,
        ElvenActivity? orderedActivity,
        int focusTreeIndex = -1)
    {
        _commanderOrderCount = Math.Max(0, activeOrderCount);
        _commanderSummary = focusSummary ?? string.Empty;
        _commanderFocusTalanY = focusTalanY;
        _commanderOrderedActivity = orderedActivity;
        _commanderFocusTree = focusTreeIndex;

        if (_commanderStatusLabel != null)
        {
            bool show = _commanderOrderCount > 0 && !string.IsNullOrEmpty(_commanderSummary);
            _commanderStatusLabel.Visible = show;
            if (show)
            {
                _commanderStatusLabel.Text =
                    $"🌲 {_commanderSummary}\n" +
                    $"Constructing: {_activityCounts[(int)ElvenActivity.SongShape]} | " +
                    $"Tending: {_activityCounts[(int)ElvenActivity.Tend]} | " +
                    $"Foraging: {_activityCounts[(int)ElvenActivity.Forage]}";
                if (_lastFocusAnchor != Vector3.Zero)
                {
                    _commanderStatusLabel.GlobalPosition = _lastFocusAnchor + new Vector3(0.0f, 3.2f, 0.0f);
                }
            }
        }
    }

    /// <summary>Reads the latest frame's live Elven treehouse follower counts by activity (zero-alloc).</summary>
    public void GetLiveActivityBreakdown(
        out int songShaping,
        out int tending,
        out int foraging,
        out int resting,
        out int watching,
        out int mourning)
    {
        songShaping = _activityCounts[(int)ElvenActivity.SongShape];
        tending = _activityCounts[(int)ElvenActivity.Tend];
        foraging = _activityCounts[(int)ElvenActivity.Forage];
        resting = _activityCounts[(int)ElvenActivity.Rest];
        watching = _activityCounts[(int)ElvenActivity.Watch];
        mourning = _activityCounts[(int)ElvenActivity.Mourn];
    }

    /// <summary>Main thread, each frame.</summary>
    public void UpdateFromStates(ElfRenderState[] states, int count, Vector3 cameraPosition)
    {
        count = Math.Min(count, Math.Min(states.Length, _rigs.Length));
        float rangeSq = VisibleRangeM * VisibleRangeM;
        int visible = 0;
        float animTime = Time.GetTicksMsec() * 0.001f;

        Array.Clear(_slotSeen);
        Array.Clear(_activityCounts);
        Vector3 focusAccum = Vector3.Zero;
        int focusMatches = 0;

        for (int k = 0; k < count; k++)
        {
            ref readonly ElfRenderState state = ref states[k];
            var position = new Vector3(state.Position.X, state.Position.Y, state.Position.Z);
            byte activity = (byte)Math.Min((int)state.Activity, ActivityLabels.Length - 1);
            _activityCounts[activity]++;

            int i = FindSlot(state.ElfId);
            if (i < 0)
            {
                // A new elf (a birth, or the first frame) takes a free slot; its old rig, if any, starts at the new place.
                i = FindSlot(-1);
                if (i < 0) continue;
                _slotElfIds[i] = state.ElfId;
                _lastPositions[i] = position;
                _lastLabelKeys[i] = -1;
                _rigs[i]?.GetNodeOrNull<Node3D>("ElfSpeech")?.QueueFree();
            }

            _slotSeen[i] = true;
            HumanoidVoxelRigNode? rig = _rigs[i];
            if (position.DistanceSquaredTo(cameraPosition) > rangeSq)
            {
                if (rig != null) rig.Visible = false;
                continue;
            }

            if (rig == null)
            {
                rig = new HumanoidVoxelRigNode { Name = $"ElfSlot_{i}" };
                AddChild(rig);
                _rigs[i] = rig;
                _lastPositions[i] = position;
                _lastLabelKeys[i] = -1;
            }

            float moved = position.DistanceTo(_lastPositions[i]);
            _lastPositions[i] = position;
            float strideM = MathF.Max(state.StatureM * LegLengthRatio * 2.0f, float.Epsilon);
            _walkPhases[i] = (_walkPhases[i] + (moved / strideM * MathF.Tau)) % MathF.Tau;
            // The simulation moves an elf at 60 Hz; a render frame with no new tick must not stop the legs.
            _walkBlends[i] = moved > 0.0f ? 1.0f : _walkBlends[i] * 0.5f;
            float swing = MathF.Sin(_walkPhases[i]) * (MathF.PI / 6.0f) * _walkBlends[i];

            float scale = state.StatureM / RigHeightAtUnitScaleM;
            float mood01 = Math.Clamp(state.Mood01, 0.0f, 1.0f);
            SVector3 cloak = SVector3.Lerp(GrievingCloakRgb, CalmCloakRgb, mood01);
            var actEnum = (ElvenActivity)activity;
            float gesturePhase = (animTime * 5.0f) + (state.ElfId * 0.73f);
            float armSwing = state.IsClimbing ? MathF.PI / 2.0f : -swing;
            float glow = state.IsSinging ? mood01 : 0.0f;

            if (actEnum == ElvenActivity.SongShape)
            {
                if (!state.IsClimbing && moved < 0.01f)
                {
                    armSwing = (MathF.PI * 0.34f) + (MathF.Sin(gesturePhase) * 0.22f);
                }
                glow = MathF.Max(glow, 0.35f * MathF.Max(0.4f, mood01));
            }
            else if (actEnum == ElvenActivity.Tend)
            {
                cloak = SVector3.Lerp(cloak, TendCloakTint, 0.45f);
                if (!state.IsClimbing && moved < 0.01f)
                {
                    armSwing = (MathF.PI * 0.24f) + (MathF.Sin(gesturePhase * 1.2f) * 0.26f);
                }
                glow = MathF.Max(glow, 0.22f);
            }
            else if (actEnum == ElvenActivity.Forage)
            {
                cloak = SVector3.Lerp(cloak, ForageCloakTint, 0.40f);
                if (!state.IsClimbing)
                {
                    armSwing = (-swing * 1.25f) + (moved < 0.01f ? MathF.Sin(gesturePhase) * 0.18f : 0.0f);
                }
            }

            bool matchesCommander = _commanderOrderCount > 0 &&
                ((_commanderOrderedActivity.HasValue && _commanderOrderedActivity.Value == actEnum) ||
                 (_commanderFocusTalanY != int.MinValue && MathF.Abs(position.Y - _commanderFocusTalanY) <= 4.0f));
            if (matchesCommander)
            {
                glow = MathF.Max(glow, 0.55f);
                focusAccum += position;
                focusMatches++;
            }

            var pawn = new PawnRenderState(
                EntityId: (ulong)state.ElfId,
                Position: state.Position,
                RotationEuler: new SVector3(0.0f, state.YawRad, 0.0f),
                Scale: new SVector3(scale, scale, scale),
                BaseColor: new SVector4(cloak, 1.0f),
                BioluminescenceIntensity: glow,
                StressLevel: 1.0f - mood01,
                IsInMentalBreak: false,
                LegSwingAngleRad: swing,
                ArmSwingAngleRad: armSwing,
                IsHumanoid: true,
                SpeciesId: 0);

            rig.Visible = true;
            rig.UpdateFromRenderState(in pawn);

            // The label text changes only when the activity, mood band, or Commander badge changes (no string each frame).
            int labelKey = (activity * 11) + (int)(mood01 * 10.0f) + (matchesCommander ? 1024 : 0);
            if (labelKey != _lastLabelKeys[i])
            {
                _lastLabelKeys[i] = labelKey;
                string labelText = matchesCommander
                    ? $"[CMD] {ActivityLabels[activity]}"
                    : ActivityLabels[activity];
                rig.UpdateThoughtBubble(ActivityIcons[activity], labelText, state.Mood01, false);
            }

            KeepTextAtAdultSize(rig, scale);
            visible++;
        }

        if (focusMatches > 0)
        {
            _lastFocusAnchor = focusAccum / focusMatches;
            if (_commanderStatusLabel == null && _commanderOrderCount > 0)
            {
                _commanderStatusLabel = new Label3D
                {
                    Name = "ElvenCommanderOrderTag",
                    Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
                    FixedSize = true,
                    PixelSize = 0.0014f,
                    NoDepthTest = true,
                    FontSize = 24,
                    OutlineSize = 8,
                    Modulate = new Color(0.45f, 0.95f, 0.65f),
                    OutlineModulate = new Color(0.03f, 0.08f, 0.05f, 0.92f)
                };
                AddChild(_commanderStatusLabel);
            }
            if (_commanderStatusLabel != null && _commanderOrderCount > 0)
            {
                _commanderStatusLabel.GlobalPosition = _lastFocusAnchor + new Vector3(0.0f, 3.2f, 0.0f);
            }
        }
        else if (_commanderStatusLabel != null && _commanderOrderCount == 0)
        {
            _commanderStatusLabel.Visible = false;
        }

        // The slot of an elf that is gone (dead) is free again; its rig hides.
        for (int i = 0; i < _slotElfIds.Length; i++)
        {
            if (_slotSeen[i]) continue;
            _slotElfIds[i] = -1;
            if (_rigs[i] != null) _rigs[i]!.Visible = false;
        }

        VisibleElfCount = visible;
    }

    /// <summary>
    /// A child has a small body, but its label and speech keep the adult text size: the text nodes take the inverse of
    /// the body scale. The label stays over the small head; the speech stays the same distance above the label.
    /// </summary>
    private static void KeepTextAtAdultSize(Node3D rig, float bodyScale)
    {
        float inverse = 1.0f / MathF.Max(bodyScale, float.Epsilon);
        if (rig.GetNodeOrNull<Node3D>("PawnThoughtBubbleLabel") is { } label)
        {
            label.Scale = new Vector3(inverse, inverse, inverse);
        }
        if (rig.GetNodeOrNull<Node3D>("ElfSpeech") is { } holder)
        {
            holder.Scale = new Vector3(inverse, inverse, inverse);
            holder.Position = new Vector3(0.0f, HumanoidVoxelRigNode.ThoughtLabelHeightM * (1.0f - inverse), 0.0f);
        }
    }

    /// <summary>
    /// Main thread: shows a speech bubble over the elf with stable id <paramref name="elfId"/> (the same bubble node that
    /// colonists use). A new line replaces the old one. Returns false when that elf has no visible rig.
    /// </summary>
    public bool ShowSpeech(int elfId, string text, string tone, float durationS)
    {
        int index = FindSlot(elfId);
        if (index < 0 || _rigs[index] is not { Visible: true } rig)
        {
            return false;
        }

        var holder = rig.GetNodeOrNull<Node3D>("ElfSpeech");
        if (holder == null)
        {
            holder = new Node3D { Name = "ElfSpeech" };
            rig.AddChild(holder);
        }

        foreach (Node child in holder.GetChildren())
        {
            child.QueueFree();
        }

        var bubble = new UI.SocialSpeechBubbleNode3D();
        bubble.Setup(text, tone, durationS);
        holder.AddChild(bubble);
        return true;
    }
}
