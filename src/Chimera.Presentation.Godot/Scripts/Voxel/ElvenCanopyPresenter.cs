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
    private static readonly string[] ActivityLabels = { "Rests", "Forages", "Sings the wood", "Tends the tree", "Keeps watch", "Mourns" };
    private static readonly string[] ActivityIcons = { "💤", "🍃", "🎶", "🌿", "👁", "🕯" };

    private readonly HumanoidVoxelRigNode?[] _rigs = new HumanoidVoxelRigNode?[ElvenSettlementEngine.MaxElves];
    private readonly Vector3[] _lastPositions = new Vector3[ElvenSettlementEngine.MaxElves];
    private readonly float[] _walkPhases = new float[ElvenSettlementEngine.MaxElves];
    private readonly float[] _walkBlends = new float[ElvenSettlementEngine.MaxElves];
    private readonly byte[] _lastLabelKeys = new byte[ElvenSettlementEngine.MaxElves];
    private readonly int[] _slotElfIds = CreateFreeSlots(); // stable elf id that owns each rig slot, or -1
    private readonly bool[] _slotSeen = new bool[ElvenSettlementEngine.MaxElves];

    private static int[] CreateFreeSlots()
    {
        var ids = new int[ElvenSettlementEngine.MaxElves];
        Array.Fill(ids, -1);
        return ids;
    }

    /// <summary>Rig slot of a stable elf id, or -1. A rig follows its elf by id: an index moves when another elf dies.</summary>
    private int FindSlot(int elfId) => Array.IndexOf(_slotElfIds, elfId);

    /// <summary>Leg length as a fraction of stature (from the Core slider). One full leg swing covers two leg lengths.</summary>
    public float LegLengthRatio { get; set; }

    /// <summary>Elves farther than this from the camera are hidden (the streamed terrain radius).</summary>
    public float VisibleRangeM { get; set; }

    public int VisibleElfCount { get; private set; }

    /// <summary>Main thread, each frame.</summary>
    public void UpdateFromStates(ElfRenderState[] states, int count, Vector3 cameraPosition)
    {
        count = Math.Min(count, Math.Min(states.Length, _rigs.Length));
        float rangeSq = VisibleRangeM * VisibleRangeM;
        int visible = 0;

        Array.Clear(_slotSeen);
        for (int k = 0; k < count; k++)
        {
            ref readonly ElfRenderState state = ref states[k];
            var position = new Vector3(state.Position.X, state.Position.Y, state.Position.Z);
            int i = FindSlot(state.ElfId);
            if (i < 0)
            {
                // A new elf (a birth, or the first frame) takes a free slot; its old rig, if any, starts at the new place.
                i = FindSlot(-1);
                if (i < 0) continue;
                _slotElfIds[i] = state.ElfId;
                _lastPositions[i] = position;
                _lastLabelKeys[i] = byte.MaxValue;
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
                _lastLabelKeys[i] = byte.MaxValue;
            }

            float moved = position.DistanceTo(_lastPositions[i]);
            _lastPositions[i] = position;
            float strideM = MathF.Max(state.StatureM * LegLengthRatio * 2.0f, float.Epsilon);
            _walkPhases[i] = (_walkPhases[i] + (moved / strideM * MathF.Tau)) % MathF.Tau;
            // The simulation moves an elf at 60 Hz; a render frame with no new tick must not stop the legs.
            _walkBlends[i] = moved > 0.0f ? 1.0f : _walkBlends[i] * 0.5f;
            float swing = MathF.Sin(_walkPhases[i]) * (MathF.PI / 6.0f) * _walkBlends[i];

            float scale = state.StatureM / RigHeightAtUnitScaleM;
            SVector3 cloak = SVector3.Lerp(GrievingCloakRgb, CalmCloakRgb, Math.Clamp(state.Mood01, 0.0f, 1.0f));
            var pawn = new PawnRenderState(
                EntityId: (ulong)state.ElfId,
                Position: state.Position,
                RotationEuler: new SVector3(0.0f, state.YawRad, 0.0f),
                Scale: new SVector3(scale, scale, scale),
                BaseColor: new SVector4(cloak, 1.0f),
                BioluminescenceIntensity: state.IsSinging ? state.Mood01 : 0.0f,
                StressLevel: 1.0f - state.Mood01,
                IsInMentalBreak: false,
                LegSwingAngleRad: swing,
                ArmSwingAngleRad: state.IsClimbing ? MathF.PI / 2.0f : -swing,
                IsHumanoid: true,
                SpeciesId: 0);

            rig.Visible = true;
            rig.UpdateFromRenderState(in pawn);

            // The label text changes only when the activity or the mood band changes (no string each frame).
            byte activity = (byte)Math.Min((int)state.Activity, ActivityLabels.Length - 1);
            byte labelKey = (byte)((activity * 11) + (int)(Math.Clamp(state.Mood01, 0.0f, 1.0f) * 10.0f));
            if (labelKey != _lastLabelKeys[i])
            {
                _lastLabelKeys[i] = labelKey;
                rig.UpdateThoughtBubble(ActivityIcons[activity], ActivityLabels[activity], state.Mood01, false);
            }

            KeepTextAtAdultSize(rig, scale);
            visible++;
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
