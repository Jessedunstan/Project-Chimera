using System;
using System.Collections.Generic;
using Godot;
using Chimera.Core.Ecology;
using Chimera.Core.Ecology.Anatomy;
using Chimera.Core.Presentation;
using GColor = Godot.Color;
using GVector3 = Godot.Vector3;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.Voxel;

/// <summary>
/// Shift 2 (presentation) for Marine &amp; Deep Abyssal Rigged Creatures.
/// Consumes <see cref="WorldRenderSnapshot.MarineCreatures"/> and builds articulated discrete
/// micro-voxel bone meshes from <see cref="BasicCreatureRigCatalog"/> via <see cref="VoxelToolMeshBuilder"/>
/// (strict Law IV &amp; Law X compliance — zero BoxMesh/SphereMesh mockups), animated with sinusoidal
/// spine/wing undulation and dynamic bioluminescent lures.
/// </summary>
public partial class MarineCreaturePresenter : Node3D
{
    private sealed class MarineRigVisual
    {
        public Node3D Root = null!;
        public readonly List<(Node3D BoneNode, int BoneId, SVector3 BaseOffset)> Bones = new();
        public StandardMaterial3D LureMaterial = null!;
    }

    private readonly Dictionary<uint, MarineRigVisual> _visuals = new();
    private readonly Dictionary<CreatureSpeciesId, ArrayMesh[]> _speciesBoneMeshCache = new();
    private readonly HashSet<uint> _seenIds = new();
    private readonly List<uint> _removeList = new();

    public DoubleBufferedSnapshot<WorldRenderSnapshot>? SnapshotBuffer { get; set; }

    public override void _Process(double delta)
    {
        var snap = SnapshotBuffer?.Current;
        if (snap == null) return;
        ApplyMarineCreatures(snap.MarineCreatures);
    }

    public void ApplyMarineCreatures(IReadOnlyList<MarineCreatureRenderState>? creatures)
    {
        if (creatures == null) return;
        _seenIds.Clear();

        for (int i = 0; i < creatures.Count; i++)
        {
            var c = creatures[i];
            _seenIds.Add(c.EntityId);
            if (!_visuals.TryGetValue(c.EntityId, out var vis))
            {
                vis = BuildVisualForSpecies(c.EntityId, c.SpeciesId);
                _visuals[c.EntityId] = vis;
                AddChild(vis.Root);
            }

            vis.Root.Position = new GVector3(c.Position.X, c.Position.Y, c.Position.Z);
            vis.Root.Rotation = new GVector3(c.PitchRad, c.HeadingRad, 0f);
            float sc = Math.Clamp(c.Scale, 0.1f, 25.0f);
            vis.Root.Scale = new GVector3(sc, sc, sc);

            // Bioluminescent lure/crest emission from Core SliderId 1147
            vis.LureMaterial.EmissionEnergyMultiplier = Math.Clamp(c.BioluminescenceIntensity, 0.0f, 8.0f);

            // Articulated bone animation driven by Core SwimPhaseRad
            for (int b = 0; b < vis.Bones.Count; b++)
            {
                var (node, boneId, baseOff) = vis.Bones[b];
                if (c.SpeciesId == CreatureSpeciesId.ReefMantaRay && (boneId == 2 || boneId == 3))
                {
                    float sign = boneId == 2 ? -1f : 1f;
                    float flap = MathF.Sin(c.SwimPhaseRad) * 0.34f * sign;
                    node.Rotation = new GVector3(0f, 0f, flap);
                }
                else if (c.SpeciesId == CreatureSpeciesId.AbyssalLeviathan && (boneId == 4 || boneId == 5))
                {
                    float sway = MathF.Sin(c.SwimPhaseRad - boneId * 0.65f) * 0.24f;
                    node.Rotation = new GVector3(0f, sway, 0f);
                }
                else if (c.SpeciesId == CreatureSpeciesId.AbyssalAngler && boneId == 3)
                {
                    float sway = MathF.Sin(c.SwimPhaseRad * 1.4f) * 0.18f;
                    node.Rotation = new GVector3(sway, 0f, 0f);
                }
                else if (c.SpeciesId == CreatureSpeciesId.ArmoredTrenchCrab && boneId >= 4)
                {
                    float scuttle = MathF.Sin(c.SwimPhaseRad + boneId * 1.1f) * 0.22f;
                    node.Rotation = new GVector3(scuttle, 0f, 0f);
                }
                node.Position = new GVector3(baseOff.X, baseOff.Y, baseOff.Z);
            }
        }

        _removeList.Clear();
        foreach (var kv in _visuals)
        {
            if (!_seenIds.Contains(kv.Key)) _removeList.Add(kv.Key);
        }
        for (int i = 0; i < _removeList.Count; i++)
        {
            uint id = _removeList[i];
            _visuals[id].Root.QueueFree();
            _visuals.Remove(id);
        }
    }

    private MarineRigVisual BuildVisualForSpecies(uint entityId, CreatureSpeciesId speciesId)
    {
        var blueprint = ResolveBlueprint(speciesId);
        var boneMeshes = GetOrBuildSpeciesBoneMeshes(speciesId, blueprint);

        var root = new Node3D { Name = $"Marine_{speciesId}_{entityId}" };
        var bodyMat = new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true,
            Roughness = 0.42f,
            Metallic = 0.08f
        };
        var lureMat = new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true,
            EmissionEnabled = true,
            Emission = speciesId == CreatureSpeciesId.ArmoredTrenchCrab
                ? new GColor(1.0f, 0.72f, 0.20f)
                : new GColor(0.12f, 0.92f, 1.0f),
            EmissionEnergyMultiplier = 2.0f,
            Roughness = 0.25f
        };

        var vis = new MarineRigVisual { Root = root, LureMaterial = lureMat };
        var nodeByBoneId = new Dictionary<int, Node3D>();

        for (int i = 0; i < blueprint.Bones.Length; i++)
        {
            ref readonly var bone = ref blueprint.Bones[i];
            bool isLure = (speciesId == CreatureSpeciesId.AbyssalAngler && bone.BoneId == 3)
                       || (speciesId == CreatureSpeciesId.ArmoredTrenchCrab && bone.BoneId == 1)
                       || (speciesId == CreatureSpeciesId.AbyssalLeviathan && bone.BoneId == 2);

            var pivot = new Node3D
            {
                Name = $"Bone_{bone.BoneId}",
                Position = new GVector3(bone.LocalOffset.X, bone.LocalOffset.Y, bone.LocalOffset.Z)
            };
            var meshInst = new MeshInstance3D
            {
                Name = $"MicroVoxelMesh_{bone.BoneId}",
                Mesh = boneMeshes[i],
                MaterialOverride = isLure ? lureMat : bodyMat
            };
            pivot.AddChild(meshInst);
            nodeByBoneId[bone.BoneId] = pivot;
            vis.Bones.Add((pivot, bone.BoneId, bone.LocalOffset));
        }

        for (int i = 0; i < blueprint.Bones.Length; i++)
        {
            ref readonly var bone = ref blueprint.Bones[i];
            if (bone.ParentBoneId == -1 || !nodeByBoneId.TryGetValue(bone.ParentBoneId, out var parentNode))
            {
                root.AddChild(nodeByBoneId[bone.BoneId]);
            }
            else
            {
                parentNode.AddChild(nodeByBoneId[bone.BoneId]);
            }
        }

        return vis;
    }

    private ArrayMesh[] GetOrBuildSpeciesBoneMeshes(CreatureSpeciesId speciesId, CreatureRigBlueprint bp)
    {
        if (_speciesBoneMeshCache.TryGetValue(speciesId, out var cached)) return cached;

        var arr = new ArrayMesh[bp.Bones.Length];
        for (int i = 0; i < bp.Bones.Length; i++)
        {
            arr[i] = BuildMicroVoxelBoneMesh(speciesId, in bp.Bones[i]);
        }
        _speciesBoneMeshCache[speciesId] = arr;
        return arr;
    }

    private static ArrayMesh BuildMicroVoxelBoneMesh(CreatureSpeciesId speciesId, in BoneJointDef bone)
    {
        var voxels = new List<ToolMicroVoxel>(24);
        uint high = speciesId switch
        {
            CreatureSpeciesId.ReefMantaRay => 0xFF3CA2C8u,
            CreatureSpeciesId.AbyssalAngler => bone.BoneId == 3 ? 0xFF40F5FFu : 0xFF3E4B7Au,
            CreatureSpeciesId.AbyssalLeviathan => bone.BoneId == 2 ? 0xFF2FE8C8u : 0xFF325972u,
            CreatureSpeciesId.ArmoredTrenchCrab => bone.BoneId == 1 ? 0xFFFFC040u : 0xFF9C4E38u,
            _ => 0xFF4B8CA8u
        };
        uint shadow = speciesId switch
        {
            CreatureSpeciesId.ReefMantaRay => 0xFFD8ECF4u,
            CreatureSpeciesId.AbyssalAngler => 0xFF1F2642u,
            CreatureSpeciesId.AbyssalLeviathan => 0xFF1B2E3Fu,
            CreatureSpeciesId.ArmoredTrenchCrab => 0xFF5A2A1Eu,
            _ => 0xFF284D62u
        };

        float r = Math.Max(0.05f, bone.RadiusMeters);
        float len = Math.Max(0.10f, bone.LengthMeters);
        int slices = 3;
        float stepZ = len / slices;
        float stepY = r * 0.72f;

        for (int s = 0; s < slices; s++)
        {
            float zOff = (s - 1) * stepZ * 0.7f;
            float taper = 1.0f - MathF.Abs(s - 1) * 0.18f;
            var size = new SVector3(r * 1.45f * taper, r * 0.72f * taper, stepZ * 0.92f);
            voxels.Add(new ToolMicroVoxel(new SVector3(0f, stepY * 0.45f, zOff), size, high, 0));
            voxels.Add(new ToolMicroVoxel(new SVector3(0f, -stepY * 0.45f, zOff), size, shadow, 0));
        }

        return VoxelToolMeshBuilder.BuildMesh(voxels.ToArray());
    }

    private static CreatureRigBlueprint ResolveBlueprint(CreatureSpeciesId speciesId)
    {
        var all = BasicCreatureRigCatalog.AllBlueprints;
        for (int i = 0; i < all.Length; i++)
        {
            if (all[i].SpeciesId == speciesId) return all[i];
        }
        return all[2]; // ReefMantaRay fallback
    }

    // =========================================================================
    // M2: Abyssal Hydrothermal Vents (Micro-Voxel Black Smokers + Plume)
    // =========================================================================
    private sealed class VentVisual
    {
        public Node3D Root = null!;
        public CpuParticles3D Plume = null!;
    }

    private readonly Dictionary<uint, VentVisual> _ventVisuals = new();
    private ArrayMesh? _ventChimneyMesh;

    public void ApplyHydrothermalVents(ReadOnlySpan<HydrothermalVentState> vents)
    {
        if (vents.IsEmpty) return;
        _ventChimneyMesh ??= BuildVentChimneyMesh();

        for (int i = 0; i < vents.Length; i++)
        {
            ref readonly var v = ref vents[i];
            if (!_ventVisuals.TryGetValue(v.VentId, out var vis))
            {
                vis = BuildVentVisual(in v);
                _ventVisuals[v.VentId] = vis;
                AddChild(vis.Root);
            }
            vis.Root.Position = new GVector3(v.BasePosition.X, v.BasePosition.Y, v.BasePosition.Z);
            float pulse = 0.8f + 0.35f * MathF.Sin(v.EruptionPhaseRad);
            vis.Plume.InitialVelocityMin = 2.0f * pulse;
            vis.Plume.InitialVelocityMax = 4.6f * pulse;
        }
    }

    private VentVisual BuildVentVisual(in HydrothermalVentState v)
    {
        var root = new Node3D { Name = $"HydrothermalVent_{v.VentId}" };
        var chimney = new MeshInstance3D
        {
            Mesh = _ventChimneyMesh,
            MaterialOverride = new StandardMaterial3D
            {
                VertexColorUseAsAlbedo = true,
                Roughness = 0.82f,
                EmissionEnabled = true,
                Emission = new GColor(1.0f, 0.36f, 0.08f),
                EmissionEnergyMultiplier = 0.55f
            }
        };
        root.AddChild(chimney);

        var plumeVoxels = new ToolMicroVoxel[]
        {
            new(SVector3.Zero, new SVector3(0.32f, 0.32f, 0.32f), 0xFF3A444Eu, 0)
        };
        var plume = new CpuParticles3D
        {
            Name = "ThermalPlume",
            Position = new GVector3(0f, 2.8f, 0f),
            Amount = 24,
            Lifetime = Math.Clamp(v.PlumeHeightMeters * 0.25f, 1.5f, 4.5f),
            Direction = new GVector3(0f, 1f, 0f),
            Spread = 16.0f,
            Gravity = new GVector3(0f, 0.65f, 0f),
            Mesh = VoxelToolMeshBuilder.BuildMesh(plumeVoxels),
            MaterialOverride = new StandardMaterial3D
            {
                VertexColorUseAsAlbedo = true,
                Roughness = 0.9f,
                EmissionEnabled = true,
                Emission = new GColor(0.95f, 0.45f, 0.14f),
                EmissionEnergyMultiplier = 0.35f
            }
        };
        root.AddChild(plume);
        return new VentVisual { Root = root, Plume = plume };
    }

    private static ArrayMesh BuildVentChimneyMesh()
    {
        var voxels = new List<ToolMicroVoxel>(12);
        voxels.Add(new ToolMicroVoxel(new SVector3(0f, 0.45f, 0f), new SVector3(1.8f, 0.9f, 1.8f), 0xFF2B2428u, 0));
        voxels.Add(new ToolMicroVoxel(new SVector3(0f, 1.35f, 0f), new SVector3(1.25f, 0.95f, 1.25f), 0xFF3D332Eu, 0));
        voxels.Add(new ToolMicroVoxel(new SVector3(0f, 2.20f, 0f), new SVector3(0.82f, 0.85f, 0.82f), 0xFF6B4C2Cu, 0));
        voxels.Add(new ToolMicroVoxel(new SVector3(0f, 2.75f, 0f), new SVector3(0.55f, 0.35f, 0.55f), 0xFFB87828u, 0));
        return VoxelToolMeshBuilder.BuildMesh(voxels.ToArray());
    }

    // =========================================================================
    // M3: High-Density MultiMesh Boids (Reef Fish & Bioluminescent Krill)
    // =========================================================================
    private MultiMeshInstance3D? _boidsMultiMeshInstance;
    private MultiMesh? _boidsMultiMesh;

    public void ApplyBoids(ReadOnlySpan<BoidAgentState> boids)
    {
        if (boids.IsEmpty) return;
        EnsureBoidsMultiMesh(Math.Max(192, boids.Length));
        if (_boidsMultiMesh == null) return;

        int count = Math.Min(boids.Length, _boidsMultiMesh.InstanceCount);
        _boidsMultiMesh.VisibleInstanceCount = count;

        for (int i = 0; i < count; i++)
        {
            ref readonly var b = ref boids[i];
            GVector3 pos = new(b.Position.X, b.Position.Y, b.Position.Z);
            GVector3 vel = new(b.Velocity.X, b.Velocity.Y, b.Velocity.Z);
            float yaw = vel.LengthSquared() > 1e-4f ? MathF.Atan2(vel.X, vel.Z) : 0f;
            float wag = MathF.Sin(b.PhaseRad) * 0.14f;
            float sc = b.Kind == 1 ? 0.45f : 0.72f;
            var basis = Basis.FromEuler(new GVector3(0f, yaw + wag, 0f)).Scaled(new GVector3(sc, sc, sc));
            _boidsMultiMesh.SetInstanceTransform(i, new Transform3D(basis, pos));
            _boidsMultiMesh.SetInstanceColor(i, b.Kind == 1
                ? new GColor(0.28f, 0.92f, 1.0f)
                : new GColor(0.76f, 0.90f, 0.98f));
        }
    }

    private void EnsureBoidsMultiMesh(int capacity)
    {
        if (_boidsMultiMeshInstance != null && _boidsMultiMesh != null && _boidsMultiMesh.InstanceCount >= capacity)
        {
            return;
        }

        var fishVoxels = new ToolMicroVoxel[]
        {
            new(new SVector3(0f, 0f, 0.08f), new SVector3(0.14f, 0.16f, 0.34f), 0xFFFFFFFFu, 0),
            new(new SVector3(0f, 0.02f, -0.18f), new SVector3(0.06f, 0.22f, 0.16f), 0xFFCFE8F8u, 0)
        };
        _boidsMultiMesh = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseColors = true,
            InstanceCount = capacity,
            VisibleInstanceCount = 0,
            Mesh = VoxelToolMeshBuilder.BuildMesh(fishVoxels)
        };
        _boidsMultiMeshInstance = new MultiMeshInstance3D
        {
            Name = "MarineBoidsMultiMesh",
            Multimesh = _boidsMultiMesh,
            MaterialOverride = new StandardMaterial3D
            {
                VertexColorUseAsAlbedo = true,
                Roughness = 0.35f,
                EmissionEnabled = true,
                Emission = new GColor(0.12f, 0.45f, 0.58f),
                EmissionEnergyMultiplier = 0.40f
            }
        };
        AddChild(_boidsMultiMeshInstance);
    }
}
