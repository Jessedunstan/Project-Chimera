using System;
using Chimera.Core.Micro.AI;
using Chimera.Core.Voxels;
using Godot;

namespace Chimera.Presentation.Godot.Voxel;

/// <summary>
/// Draws the block that each builder of the <see cref="BlueprintBuilderCrew"/> carries (Commander Building Mode part 2).
/// The builder bodies are humanoid rigs from the pawn snapshot; this node adds the carried blocks only.
/// One MultiMesh, procedural voxel prism mesh (no primitive mesh mockups, Law IV), colour from the Core palette.
/// </summary>
public partial class BuilderCrewPresenter : Node3D
{
    // The pack shows at most this number of blocks for one builder (buffer capacity).
    private const int MaxVisibleBlocksPerBuilder = 4;
    private const float BlockEdgeMeters = 0.36f; // same carried-payload size as ColonistLogisticsPresenter

    private MultiMesh? _blockMultiMesh;

    public int VisibleBlockCount { get; private set; }

    public override void _Ready()
    {
        _blockMultiMesh = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseColors = true,
            InstanceCount = BlueprintBuilderCrew.MaxBuilders * MaxVisibleBlocksPerBuilder,
            VisibleInstanceCount = 0,
            Mesh = ColonistLogisticsPresenter.BuildProceduralVoxelPrismMesh(BlockEdgeMeters, BlockEdgeMeters, BlockEdgeMeters)
        };

        AddChild(new MultiMeshInstance3D
        {
            Name = "BuilderCarriedBlocksMultiMesh",
            Multimesh = _blockMultiMesh,
            MaterialOverride = new StandardMaterial3D { VertexColorUseAsAlbedo = true, Roughness = 0.86f },
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On
        });
    }

    /// <summary>Main thread, each frame: places one block instance for each carried unit (stacked at the chest).</summary>
    public void UpdateFromStates(BuilderCarryRenderState[] states, int count)
    {
        if (_blockMultiMesh == null) return;

        int visible = 0;
        count = Math.Min(count, states.Length);
        for (int i = 0; i < count; i++)
        {
            ref readonly BuilderCarryRenderState state = ref states[i];
            if (state.CarriedUnits <= 0) continue;

            var basis = Basis.FromEuler(new Vector3(0.0f, state.YawRad, 0.0f));
            var forward = new Vector3(MathF.Sin(state.YawRad), 0.0f, MathF.Cos(state.YawRad));
            var rgb = VoxelColorPalette.GetBaseColor(state.Material);
            var color = new Color(rgb.X, rgb.Y, rgb.Z);

            int blocks = Math.Min(state.CarriedUnits, MaxVisibleBlocksPerBuilder);
            for (int b = 0; b < blocks && visible < _blockMultiMesh.InstanceCount; b++)
            {
                // Same chest offset as the haul payload of ColonistLogisticsPresenter; more blocks stack up.
                var origin = new Vector3(
                    state.Position.X + (forward.X * 0.42f),
                    state.Position.Y + 0.74f + (b * BlockEdgeMeters),
                    state.Position.Z + (forward.Z * 0.42f));
                _blockMultiMesh.SetInstanceTransform(visible, new Transform3D(basis, origin));
                _blockMultiMesh.SetInstanceColor(visible, color);
                visible++;
            }
        }

        _blockMultiMesh.VisibleInstanceCount = visible;
        VisibleBlockCount = visible;
    }
}
