using System;
using Chimera.Core.Macro.Settlements;
using Chimera.Core.Presentation;
using Chimera.Core.Voxels;
using Godot;
using SVector3 = System.Numerics.Vector3;
using SVector4 = System.Numerics.Vector4;

namespace Chimera.Presentation.Godot.Voxel;

/// <summary>
/// Draws the builders of a <see cref="HumanCastleSettlementEngine"/> as articulated humanoid voxel rigs
/// (<see cref="HumanoidVoxelRigNode"/>) plus a MultiMesh of carried stone/material blocks (zero primitive mesh mockups, Law IV).
/// </summary>
public partial class CastleWorkerPresenter : Node3D
{
    private const float BlockEdgeMeters = 0.36f; // matches BuilderCrewPresenter / ColonistLogisticsPresenter
    private const float StrideMeters = 1.4f;     // one full walk cycle per two steps

    private static readonly SVector3 IdleTunicRgb = new(0.50f, 0.52f, 0.56f);
    private static readonly SVector3 RestTunicRgb = new(0.36f, 0.42f, 0.72f);
    private static readonly SVector3 EatTunicRgb = new(0.28f, 0.66f, 0.44f);
    private static readonly SVector3 QuarryTunicRgb = new(0.30f, 0.54f, 0.78f);
    private static readonly SVector3 HaulTunicRgb = new(0.82f, 0.58f, 0.24f);
    private static readonly SVector3 LayTunicRgb = new(0.76f, 0.34f, 0.26f);

    private static readonly string[] ActivityLabels =
    {
        "Idle",
        "Resting",
        "Eating",
        "To Quarry",
        "Quarrying",
        "Hauling Stone",
        "Laying Masonry",
        "Waiting"
    };

    private static readonly string[] ActivityIcons =
    {
        "⏳",
        "💤",
        "🍞",
        "⛏",
        "⛏",
        "🪨",
        "🧱",
        "⏸"
    };

    private readonly HumanoidVoxelRigNode?[] _rigs = new HumanoidVoxelRigNode?[HumanCastleSettlementEngine.MaxHumans];
    private readonly Vector3[] _lastPositions = new Vector3[HumanCastleSettlementEngine.MaxHumans];
    private readonly float[] _lastYaws = new float[HumanCastleSettlementEngine.MaxHumans];
    private readonly float[] _walkPhases = new float[HumanCastleSettlementEngine.MaxHumans];
    private readonly float[] _walkBlends = new float[HumanCastleSettlementEngine.MaxHumans];
    private readonly float[] _workPhases = new float[HumanCastleSettlementEngine.MaxHumans];
    private readonly byte[] _lastActivityKeys = CreateUnsetKeys();
    private readonly int[] _slotWorkerIds = CreateFreeSlots();
    private readonly bool[] _slotSeen = new bool[HumanCastleSettlementEngine.MaxHumans];

    private MultiMesh? _carriedBlockMultiMesh;

    /// <summary>Optional main-thread poll callback invoked every frame in <see cref="_Process"/>.</summary>
    public Action<CastleWorkerPresenter>? FramePollCallback { get; set; }

    /// <summary>Builders farther than this from the camera are hidden.</summary>
    public float VisibleRangeM { get; set; } = 192.0f;

    public int VisibleWorkerCount { get; private set; }
    public int VisibleCarriedBlockCount { get; private set; }

    private static int[] CreateFreeSlots()
    {
        var ids = new int[HumanCastleSettlementEngine.MaxHumans];
        Array.Fill(ids, -1);
        return ids;
    }

    private static byte[] CreateUnsetKeys()
    {
        var keys = new byte[HumanCastleSettlementEngine.MaxHumans];
        Array.Fill(keys, byte.MaxValue);
        return keys;
    }

    private int FindSlot(int workerId) => Array.IndexOf(_slotWorkerIds, workerId);

    public override void _Ready()
    {
        _carriedBlockMultiMesh = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseColors = true,
            InstanceCount = HumanCastleSettlementEngine.MaxHumans,
            VisibleInstanceCount = 0,
            Mesh = ColonistLogisticsPresenter.BuildProceduralVoxelPrismMesh(BlockEdgeMeters, BlockEdgeMeters, BlockEdgeMeters)
        };

        AddChild(new MultiMeshInstance3D
        {
            Name = "CastleCarriedBlocksMultiMesh",
            Multimesh = _carriedBlockMultiMesh,
            MaterialOverride = new StandardMaterial3D { VertexColorUseAsAlbedo = true, Roughness = 0.86f },
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On
        });
    }

    public override void _Process(double delta)
    {
        FramePollCallback?.Invoke(this);
    }

    /// <summary>Main thread, each frame: updates humanoid rigs and carried stone blocks from Core snapshots.</summary>
    public void UpdateFromStates(HumanCastleRenderState[] states, int count, Vector3 cameraPosition)
    {
        count = Math.Min(count, Math.Min(states.Length, _rigs.Length));
        float rangeSq = VisibleRangeM * VisibleRangeM;
        int visible = 0;
        int carriedVisible = 0;

        Array.Clear(_slotSeen);
        for (int k = 0; k < count; k++)
        {
            ref readonly HumanCastleRenderState state = ref states[k];
            var position = new Vector3(state.Position.X, state.Position.Y, state.Position.Z);
            int i = FindSlot(state.Id);
            if (i < 0)
            {
                i = FindSlot(-1);
                if (i < 0) continue;
                _slotWorkerIds[i] = state.Id;
                _lastPositions[i] = position;
                _lastYaws[i] = 0.0f;
                _lastActivityKeys[i] = byte.MaxValue;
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
                rig = new HumanoidVoxelRigNode { Name = $"CastleWorkerSlot_{i}" };
                AddChild(rig);
                _rigs[i] = rig;
                _lastPositions[i] = position;
                _lastActivityKeys[i] = byte.MaxValue;
            }

            Vector3 deltaPos = position - _lastPositions[i];
            _lastPositions[i] = position;
            float horizSq = (deltaPos.X * deltaPos.X) + (deltaPos.Z * deltaPos.Z);
            if (horizSq > 1e-6f)
            {
                _lastYaws[i] = MathF.Atan2(deltaPos.X, deltaPos.Z);
            }

            float moved = deltaPos.Length();
            _walkPhases[i] = (_walkPhases[i] + (moved / StrideMeters * MathF.Tau)) % MathF.Tau;
            _walkBlends[i] = moved > 0.0f ? 1.0f : _walkBlends[i] * 0.5f;
            float legSwing = MathF.Sin(_walkPhases[i]) * (MathF.PI / 6.0f) * _walkBlends[i];

            float armSwing;
            if (state.Activity is HumanCastleActivity.Quarry or HumanCastleActivity.Lay)
            {
                _workPhases[i] = (_workPhases[i] + 0.14f) % MathF.Tau;
                armSwing = -0.75f + (MathF.Sin(_workPhases[i]) * 0.65f);
            }
            else if (state.CarriedUnits > 0)
            {
                armSwing = -0.85f;
            }
            else
            {
                armSwing = -legSwing;
            }

            bool isResting = state.Activity == HumanCastleActivity.Rest;
            rig.IsLyingDead = isResting;

            var pawn = new PawnRenderState(
                EntityId: (ulong)(900000 + state.Id),
                Position: state.Position,
                RotationEuler: new SVector3(0.0f, _lastYaws[i], 0.0f),
                Scale: new SVector3(1.0f, 1.0f, 1.0f),
                BaseColor: new SVector4(GetTunicColor(state.Activity), 1.0f),
                BioluminescenceIntensity: 0.0f,
                StressLevel: 0.0f,
                IsInMentalBreak: false,
                LegSwingAngleRad: isResting ? 0.0f : legSwing,
                ArmSwingAngleRad: isResting ? 0.0f : armSwing,
                IsHumanoid: true,
                SpeciesId: 0);

            rig.Visible = true;
            rig.UpdateFromRenderState(in pawn);

            byte actIdx = (byte)Math.Min((int)state.Activity, ActivityLabels.Length - 1);
            if (actIdx != _lastActivityKeys[i])
            {
                _lastActivityKeys[i] = actIdx;
                rig.UpdateThoughtBubble(ActivityIcons[actIdx], ActivityLabels[actIdx], 0.85f, false);
            }

            if (_carriedBlockMultiMesh != null && state.CarriedUnits > 0 && carriedVisible < _carriedBlockMultiMesh.InstanceCount)
            {
                float yaw = _lastYaws[i];
                var basis = Basis.FromEuler(new Vector3(0.0f, yaw, 0.0f));
                var forward = new Vector3(MathF.Sin(yaw), 0.0f, MathF.Cos(yaw));
                var rgb = VoxelColorPalette.GetBaseColor(state.CarriedMaterial);
                var origin = new Vector3(
                    position.X + (forward.X * 0.42f),
                    position.Y + 0.74f,
                    position.Z + (forward.Z * 0.42f));
                _carriedBlockMultiMesh.SetInstanceTransform(carriedVisible, new Transform3D(basis, origin));
                _carriedBlockMultiMesh.SetInstanceColor(carriedVisible, new Color(rgb.X, rgb.Y, rgb.Z));
                carriedVisible++;
            }

            visible++;
        }

        for (int i = 0; i < _slotWorkerIds.Length; i++)
        {
            if (_slotSeen[i]) continue;
            _slotWorkerIds[i] = -1;
            if (_rigs[i] != null) _rigs[i]!.Visible = false;
        }

        if (_carriedBlockMultiMesh != null)
        {
            _carriedBlockMultiMesh.VisibleInstanceCount = carriedVisible;
        }

        VisibleWorkerCount = visible;
        VisibleCarriedBlockCount = carriedVisible;
    }

    private static SVector3 GetTunicColor(HumanCastleActivity activity) => activity switch
    {
        HumanCastleActivity.Rest => RestTunicRgb,
        HumanCastleActivity.Eat => EatTunicRgb,
        HumanCastleActivity.WalkToQuarry or HumanCastleActivity.Quarry => QuarryTunicRgb,
        HumanCastleActivity.Haul => HaulTunicRgb,
        HumanCastleActivity.Lay => LayTunicRgb,
        _ => IdleTunicRgb
    };
}
