using System;
using System.Collections.Generic;
using Godot;

namespace Chimera.Presentation.Godot.Voxel;

/// <summary>
/// Runtime loader & cache for verified CC0 1.0 PBR assets in res://Assets/:
/// - MakeHuman morphable humanoid GLB (8 glTF morph targets)
/// - Poly Haven 1K PBR glTF models (ornate_medieval_dagger, ornate_war_hammer, kite_shield, Lantern_01)
/// - TheBaseMesh (M3-org/base-meshes) CC0 GLB tools/weapons/armor
/// - AmbientCG CC0 1K PBR texture sets (Metal049A, Wood066, Leather037, Fabric060)
/// </summary>
public static class Cc0PbrAssetLibrary
{
    private static readonly Dictionary<string, StandardMaterial3D> _materialCache = new(StringComparer.OrdinalIgnoreCase);
    private static readonly Dictionary<string, (ArrayMesh Mesh, Material? Mat)> _itemCache = new(StringComparer.OrdinalIgnoreCase);

    private static readonly Dictionary<string, (string ResPath, string AmbientCgPack, Color Tint, float Metallic, float TargetExtentM)> ItemAssetMap =
        new(StringComparer.OrdinalIgnoreCase)
        {
            // Poly Haven 1K PBR Models (embedded textures)
            ["carving_dagger"] = ("res://Assets/Models/PolyHaven/ornate_medieval_dagger/ornate_medieval_dagger_1k.gltf", "", Colors.White, 0f, 0.42f),
            ["warhammer"] = ("res://Assets/Models/PolyHaven/ornate_war_hammer/ornate_war_hammer_1k.gltf", "", Colors.White, 0f, 0.68f),
            ["safety_torch"] = ("res://Assets/Models/PolyHaven/Lantern_01/Lantern_01_1k.gltf", "", Colors.White, 0f, 0.40f),
            ["round_shield"] = ("res://Assets/Models/PolyHaven/kite_shield/kite_shield_1k.gltf", "", Colors.White, 0f, 0.65f),

            // TheBaseMesh CC0 GLBs + AmbientCG PBR Materials
            ["iron_pickaxe"] = ("res://Assets/Models/Items/iron_pickaxe.glb", "Metal049A", new Color(0.78f, 0.80f, 0.84f), 0.85f, 0.62f),
            ["steel_battleaxe"] = ("res://Assets/Models/Items/steel_battleaxe.glb", "Metal049A", new Color(0.84f, 0.86f, 0.90f), 0.90f, 0.72f),
            ["axe"] = ("res://Assets/Models/Items/axe.glb", "Metal049A", new Color(0.76f, 0.78f, 0.82f), 0.80f, 0.58f),
            ["iron_shovel"] = ("res://Assets/Models/Items/iron_shovel.glb", "Metal049A", new Color(0.72f, 0.74f, 0.78f), 0.75f, 0.68f),
            ["smithing_hammer"] = ("res://Assets/Models/Items/smithing_hammer.glb", "Metal049A", new Color(0.68f, 0.70f, 0.74f), 0.85f, 0.48f),
            ["gladius_sword"] = ("res://Assets/Models/Items/gladius_sword.glb", "Metal049A", new Color(0.88f, 0.90f, 0.94f), 0.92f, 0.62f),
            ["adamantine_blade"] = ("res://Assets/Models/Items/adamantine_blade.glb", "Metal049A", new Color(0.45f, 0.88f, 0.82f), 0.95f, 0.75f),
            ["iron_spear"] = ("res://Assets/Models/Items/iron_spear.glb", "Metal049A", new Color(0.80f, 0.82f, 0.86f), 0.88f, 0.65f),
            ["quiver_bolts"] = ("res://Assets/Models/Items/quiver_bolts.glb", "Wood066", new Color(0.88f, 0.80f, 0.70f), 0.15f, 0.45f),
            ["firefoam_flask"] = ("res://Assets/Models/Items/firefoam_flask.glb", "Leather037", new Color(0.85f, 0.35f, 0.25f), 0.05f, 0.32f),
            ["alchemical_flask"] = ("res://Assets/Models/Items/alchemical_flask.glb", "Fabric060", new Color(0.45f, 0.82f, 0.95f), 0.05f, 0.32f),
            ["water_bucket"] = ("res://Assets/Models/Items/water_bucket.glb", "Wood066", new Color(0.85f, 0.78f, 0.68f), 0.10f, 0.38f),
            ["anvil"] = ("res://Assets/Models/Items/anvil.glb", "Metal049A", new Color(0.45f, 0.47f, 0.50f), 0.90f, 0.52f),
            ["breastplate_armour"] = ("res://Assets/Models/Items/breastplate_armour.glb", "Metal049A", new Color(0.80f, 0.82f, 0.86f), 0.90f, 0.55f),
        };

    public static bool IsGodotRuntimeActive()
    {
        try
        {
            return Engine.GetMainLoop() != null;
        }
        catch
        {
            return false;
        }
    }

    public static StandardMaterial3D LoadAmbientCgMaterial(
        string packName,
        Color tint,
        float metallic = 0.0f,
        float roughness = 0.85f)
    {
        string cacheKey = $"{packName}|{tint.ToHtml()}|{metallic:F2}|{roughness:F2}";
        if (_materialCache.TryGetValue(cacheKey, out var cached))
            return cached;

        var mat = new StandardMaterial3D
        {
            AlbedoColor = tint,
            Metallic = metallic,
            Roughness = roughness
        };

        if (IsGodotRuntimeActive() && !string.IsNullOrEmpty(packName))
        {
            string basePrefix = $"res://Assets/Materials/{packName}/{packName}_1K-JPG";
            if (ResourceLoader.Exists(basePrefix + "_Color.jpg"))
                mat.AlbedoTexture = ResourceLoader.Load<Texture2D>(basePrefix + "_Color.jpg");
            if (ResourceLoader.Exists(basePrefix + "_NormalGL.jpg"))
            {
                mat.NormalEnabled = true;
                mat.NormalTexture = ResourceLoader.Load<Texture2D>(basePrefix + "_NormalGL.jpg");
            }
            if (ResourceLoader.Exists(basePrefix + "_Roughness.jpg"))
                mat.RoughnessTexture = ResourceLoader.Load<Texture2D>(basePrefix + "_Roughness.jpg");
            if (ResourceLoader.Exists(basePrefix + "_Metalness.jpg"))
                mat.MetallicTexture = ResourceLoader.Load<Texture2D>(basePrefix + "_Metalness.jpg");
        }

        _materialCache[cacheKey] = mat;
        return mat;
    }

    public static Node3D? InstantiateHumanoid(out MeshInstance3D? meshInstance, out StandardMaterial3D skinMaterial)
    {
        meshInstance = null;
        skinMaterial = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.86f, 0.69f, 0.56f),
            Roughness = 0.62f,
            Metallic = 0.0f
        };

        if (!IsGodotRuntimeActive()) return null;

        const string resPath = "res://Assets/Models/Characters/humanoid_base.glb";
        if (!ResourceLoader.Exists(resPath)) return null;

        var packed = ResourceLoader.Load<PackedScene>(resPath);
        if (packed == null) return null;

        var instance = packed.Instantiate<Node3D>();
        meshInstance = FindFirstMeshInstance(instance);
        if (meshInstance != null)
        {
            // Apply subtle micro-normal & roughness detail from Fabric/Leather/Skin PBR if desired, keeping clean skin albedo
            string normPath = "res://Assets/Materials/Leather037/Leather037_1K-JPG_NormalGL.jpg";
            if (ResourceLoader.Exists(normPath))
            {
                skinMaterial.NormalEnabled = true;
                skinMaterial.NormalScale = 0.18f;
                skinMaterial.NormalTexture = ResourceLoader.Load<Texture2D>(normPath);
            }
            meshInstance.MaterialOverride = skinMaterial;
        }

        var animPlayer = FindFirstNode<AnimationPlayer>(instance);
        if (animPlayer != null && animPlayer.HasAnimation("Idle"))
        {
            var anim = animPlayer.GetAnimation("Idle");
            if (anim != null)
            {
                anim.LoopMode = Animation.LoopModeEnum.Linear;
            }
            animPlayer.Play("Idle");
        }

        return instance;
    }

    public static bool TryGetItemMesh(string itemKey, out ArrayMesh? mesh, out Material? material)
    {
        mesh = null;
        material = null;
        if (!IsGodotRuntimeActive()) return false;

        if (_itemCache.TryGetValue(itemKey, out var cached))
        {
            mesh = cached.Mesh;
            material = cached.Mat;
            return true;
        }

        if (!ItemAssetMap.TryGetValue(itemKey, out var spec))
            return false;

        if (!ResourceLoader.Exists(spec.ResPath))
            return false;

        var packed = ResourceLoader.Load<PackedScene>(spec.ResPath);
        if (packed == null) return false;

        var tempRoot = packed.Instantiate();
        try
        {
            var mi = FindFirstMeshInstance(tempRoot);
            if (mi == null || mi.Mesh is not ArrayMesh srcMesh)
                return false;

            var normalized = NormalizeArrayMesh(srcMesh, spec.TargetExtentM);
            Material? resolvedMat = null;
            if (!string.IsNullOrEmpty(spec.AmbientCgPack))
            {
                resolvedMat = LoadAmbientCgMaterial(spec.AmbientCgPack, spec.Tint, spec.Metallic, 0.72f);
            }
            else
            {
                resolvedMat = mi.GetActiveMaterial(0);
            }

            _itemCache[itemKey] = (normalized, resolvedMat);
            mesh = normalized;
            material = resolvedMat;
            return true;
        }
        finally
        {
            tempRoot.QueueFree();
        }
    }

    private static MeshInstance3D? FindFirstMeshInstance(Node root)
    {
        if (root is MeshInstance3D mi && mi.Mesh != null) return mi;
        foreach (Node child in root.GetChildren())
        {
            var found = FindFirstMeshInstance(child);
            if (found != null) return found;
        }
        return null;
    }

    private static T? FindFirstNode<T>(Node root) where T : Node
    {
        if (root is T match) return match;
        foreach (Node child in root.GetChildren())
        {
            var found = FindFirstNode<T>(child);
            if (found != null) return found;
        }
        return null;
    }

    private static ArrayMesh NormalizeArrayMesh(ArrayMesh src, float targetExtentMeters)
    {
        var aabb = src.GetAabb();
        float maxDim = MathF.Max(0.001f, MathF.Max(aabb.Size.X, MathF.Max(aabb.Size.Y, aabb.Size.Z)));
        float scale = targetExtentMeters / maxDim;
        Vector3 center = aabb.GetCenter();

        var dst = new ArrayMesh();
        for (int s = 0; s < src.GetSurfaceCount(); s++)
        {
            var arrays = src.SurfaceGetArrays(s);
            var verts = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
            for (int i = 0; i < verts.Length; i++)
            {
                verts[i] = (verts[i] - center) * scale;
            }
            arrays[(int)Mesh.ArrayType.Vertex] = verts;
            var mat = src.SurfaceGetMaterial(s);
            dst.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
            if (mat != null)
            {
                dst.SurfaceSetMaterial(s, mat);
            }
        }
        return dst;
    }
}
