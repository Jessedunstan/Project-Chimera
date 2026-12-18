using Chimera.Core.Macro.Anatomy;
using Godot;

namespace Chimera.Presentation.Godot.Voxel;

/// <summary>
/// Applies Core HumanoidMorphWeights onto Godot MeshInstance3D Blend Shapes
/// (exported from MakeHuman / MPFB2 / Godot Humanizer .glb rigs).
/// </summary>
public static class HumanoidMorphPresenter
{
    public static void ApplyToMesh(MeshInstance3D meshInstance, Node3D? rootNode, in HumanoidMorphWeights weights)
    {
        if (meshInstance != null && meshInstance.Mesh != null)
        {
            SetBlend(meshInstance, "brow_ridge", weights.BrowRidge);
            SetBlend(meshInstance, "nose_bridge", weights.NoseBridge);
            SetBlend(meshInstance, "jaw_width", weights.JawWidth);
            SetBlend(meshInstance, "cheekbones", weights.Cheekbones);
            SetBlend(meshInstance, "ear_point", weights.EarPoint);
            SetBlend(meshInstance, "muscularity", weights.Muscularity);
            SetBlend(meshInstance, "age", weights.Age);
            SetBlend(meshInstance, "female", weights.Sex == BiologicalSex.Female ? 1.0f : 0.0f);
        }

        if (rootNode != null)
        {
            float yScale = weights.HeightMeters / 1.75f;
            float xzScale = (weights.ShoulderScale + weights.HipScale) * 0.5f;
            rootNode.Scale = new Vector3(xzScale, yScale, xzScale);
        }
    }

    private static void SetBlend(MeshInstance3D meshInstance, string shapeName, float value)
    {
        int idx = meshInstance.FindBlendShapeByName(shapeName);
        if (idx >= 0)
        {
            meshInstance.SetBlendShapeValue(idx, value);
        }
    }
}
