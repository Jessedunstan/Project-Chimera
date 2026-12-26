using System;
using Chimera.Core.HollowEarthRadial;
using Godot;
using GColor = Godot.Color;
using GVector3 = Godot.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Smooth organic radial flora rendering for Hollow Earth (<c>--radial-hollow-earth</c>) and
/// Floating Planetoids. Consumes <see cref="RadialFloraField"/> and orients every tree strictly
/// along <c>up = tree.UpDirection</c> (<c>-gDir</c> toward Dragon Sun on the Hollow Earth shell,
/// outward <c>+normalize(pos - planet.Center)</c> on planetoids). Zero blocky cubes.
/// </summary>
public partial class MainWorld
{
    private RadialFloraField? _radialFloraField;
    private MultiMesh? _radialTreeTrunkMultiMesh;
    private MultiMeshInstance3D? _radialTreeTrunkMultiMeshInst;
    private MultiMesh? _radialTreeCanopyMultiMesh;
    private MultiMeshInstance3D? _radialTreeCanopyMultiMeshInst;

    private void EnsureRadialTreesInitializedUnsafe()
    {
        if (_radialHollowRoot == null || !IsInstanceValid(_radialHollowRoot) || _radialHollowLoop == null) return;

        if (_radialFloraField == null)
        {
            _radialFloraField = new RadialFloraField(
                in _radialHollowConfig,
                in _radialPlanetoidField,
                _radialHollowLoop.DragonSun,
                microTickIndex: 0);
        }

        int treeCount = _radialFloraField.Count;
        if (treeCount <= 0) return;

        if (_radialTreeTrunkMultiMeshInst == null || !IsInstanceValid(_radialTreeTrunkMultiMeshInst))
        {
            var trunkMat = new StandardMaterial3D
            {
                AlbedoColor = new GColor(0.38f, 0.25f, 0.15f),
                Roughness = 0.88f,
                CullMode = BaseMaterial3D.CullModeEnum.Back
            };
            _radialTreeTrunkMultiMesh = new MultiMesh
            {
                TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
                InstanceCount = treeCount,
                VisibleInstanceCount = treeCount,
                Mesh = BuildCwTaperedTrunkArrayMesh(baseRadius: 0.36f, topRadius: 0.14f, height: 1.0f, radialSegs: 8)
            };
            _radialTreeTrunkMultiMeshInst = new MultiMeshInstance3D
            {
                Name = "RadialOrganicTreeTrunks",
                Multimesh = _radialTreeTrunkMultiMesh,
                MaterialOverride = trunkMat
            };
            _radialHollowRoot.AddChild(_radialTreeTrunkMultiMeshInst);
        }

        if (_radialTreeCanopyMultiMeshInst == null || !IsInstanceValid(_radialTreeCanopyMultiMeshInst))
        {
            var canopyMat = new StandardMaterial3D
            {
                AlbedoColor = new GColor(0.18f, 0.56f, 0.26f),
                Roughness = 0.78f,
                CullMode = BaseMaterial3D.CullModeEnum.Back
            };
            _radialTreeCanopyMultiMesh = new MultiMesh
            {
                TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
                InstanceCount = treeCount,
                VisibleInstanceCount = treeCount,
                Mesh = BuildCwUvSphereArrayMesh(1.0f, 8, 12)
            };
            _radialTreeCanopyMultiMeshInst = new MultiMeshInstance3D
            {
                Name = "RadialOrganicTreeCanopies",
                Multimesh = _radialTreeCanopyMultiMesh,
                MaterialOverride = canopyMat
            };
            _radialHollowRoot.AddChild(_radialTreeCanopyMultiMeshInst);
        }

        var trees = _radialFloraField.AllTrees;
        for (int i = 0; i < trees.Length; i++)
        {
            ref readonly RadialTreeInstance t = ref trees[i];
            GVector3 up = new(t.UpDirection.X, t.UpDirection.Y, t.UpDirection.Z);
            if (up.LengthSquared() < 1e-6f) up = GVector3.Up;
            up = up.Normalized();

            GVector3 fwd = new(t.ForwardDirection.X, t.ForwardDirection.Y, t.ForwardDirection.Z);
            if (fwd.LengthSquared() < 1e-6f || MathF.Abs(fwd.Normalized().Dot(up)) > 0.98f)
            {
                fwd = MathF.Abs(up.Y) < 0.9f ? GVector3.Up : GVector3.Forward;
            }
            GVector3 right = fwd.Cross(up).Normalized();
            GVector3 orthoFwd = up.Cross(right).Normalized();
            Basis orient = new(right, up, orthoFwd);

            float trunkScaleXZ = MathF.Max(0.25f, t.TrunkRadiusMeters / 0.36f);
            float trunkHeight = MathF.Max(1.8f, t.HeightMeters * 0.72f);
            Basis trunkBasis = orient.ScaledLocal(new GVector3(trunkScaleXZ, trunkHeight, trunkScaleXZ));
            GVector3 rootPos = new(t.RootPosition.X, t.RootPosition.Y, t.RootPosition.Z);
            _radialTreeTrunkMultiMesh!.SetInstanceTransform(i, new Transform3D(trunkBasis, rootPos));

            float canopyR = MathF.Max(0.9f, t.CanopyRadiusMeters);
            Basis canopyBasis = orient.ScaledLocal(new GVector3(canopyR, canopyR * 0.82f, canopyR));
            GVector3 canopyPos = new(t.CanopyCenter.X, t.CanopyCenter.Y, t.CanopyCenter.Z);
            _radialTreeCanopyMultiMesh!.SetInstanceTransform(i, new Transform3D(canopyBasis, canopyPos));
        }
    }

    private static ArrayMesh BuildCwTaperedTrunkArrayMesh(float baseRadius, float topRadius, float height, int radialSegs)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        for (int i = 0; i < radialSegs; i++)
        {
            float a0 = (2.0f * MathF.PI * i) / radialSegs;
            float a1 = (2.0f * MathF.PI * (i + 1)) / radialSegs;
            GVector3 b0 = new(MathF.Cos(a0) * baseRadius, 0f, MathF.Sin(a0) * baseRadius);
            GVector3 b1 = new(MathF.Cos(a1) * baseRadius, 0f, MathF.Sin(a1) * baseRadius);
            GVector3 t0 = new(MathF.Cos(a0) * topRadius, height, MathF.Sin(a0) * topRadius);
            GVector3 t1 = new(MathF.Cos(a1) * topRadius, height, MathF.Sin(a1) * topRadius);
            GVector3 n0 = new GVector3(MathF.Cos(a0), 0.12f, MathF.Sin(a0)).Normalized();
            GVector3 n1 = new GVector3(MathF.Cos(a1), 0.12f, MathF.Sin(a1)).Normalized();

            st.SetNormal(n0); st.AddVertex(b0);
            st.SetNormal(n1); st.AddVertex(b1);
            st.SetNormal(n1); st.AddVertex(t1);

            st.SetNormal(n0); st.AddVertex(b0);
            st.SetNormal(n1); st.AddVertex(t1);
            st.SetNormal(n0); st.AddVertex(t0);
        }
        return st.Commit();
    }
}
