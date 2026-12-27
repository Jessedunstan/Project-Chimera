using System;
using System.Collections.Generic;
using Godot;
using Chimera.Core.Ecology;
using Chimera.Core.Ecology.Anatomy;
using Chimera.Core.Ecology.Behavior;
using Chimera.Core.Genetics;
using Chimera.Core.Presentation;
using Chimera.Core.Voxels;
using Chimera.Presentation.Godot.World;
using GColor = Godot.Color;
using GVector3 = Godot.Vector3;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.Voxel;

/// <summary>
/// Shift 2 (presentation) for Marine &amp; Deep Abyssal Rigged Creatures.
/// Consumes <see cref="WorldRenderSnapshot.MarineCreatures"/> and builds articulated discrete
/// micro-voxel bone meshes from <see cref="BasicCreatureRigCatalog"/> via <see cref="VoxelToolMeshBuilder"/>
/// (strict Law IV &amp; Law X compliance — zero BoxMesh/SphereMesh mockups), animated with sinusoidal
/// spine/wing undulation, somatic/ecological state posture &amp; genetic tinting, dynamic bioluminescent
/// lures, and VoxelWorld solid-terrain collision avoidance.
/// </summary>
public partial class MarineCreaturePresenter : Node3D
{
    private enum MarineEcologicalPhase : byte
    {
        Foraging = 0,
        Hunting = 1,
        Resting = 2,
        Fleeing = 3
    }

    private sealed class MarineRigVisual
    {
        public Node3D Root = null!;
        public readonly List<(Node3D BoneNode, int BoneId, SVector3 BaseOffset)> Bones = new();
        public StandardMaterial3D BodyMaterial = null!;
        public StandardMaterial3D LureMaterial = null!;
        public GColor BaseBodyTint;
        public float GeneticSizeFactor;
        public SVector3 PrevPosition;
        public bool HasPrevPosition;
        public float SmoothedSpeedMps;
        public MarineEcologicalPhase ActivityPhase;
    }

    private readonly Dictionary<uint, MarineRigVisual> _visuals = new();
    private readonly Dictionary<CreatureSpeciesId, ArrayMesh[]> _speciesBoneMeshCache = new();
    private readonly HashSet<uint> _seenIds = new();
    private readonly List<uint> _removeList = new();
    private readonly CreatureSomaticState[] _somaticContext = new CreatureSomaticState[64];
    private int _somaticCount;
    private MultiSpeciesGenome _genomeContext;
    private bool _hasGenomeContext;
    private float _daylight01 = 1.0f;

    public DoubleBufferedSnapshot<WorldRenderSnapshot>? SnapshotBuffer { get; set; }
    public VoxelWorld? VoxelWorld { get; set; }
    public float CurrentDaylight01 => _daylight01;

    /// <summary>
    /// Binds preallocated Core somatic states, MultiSpeciesGenome, and world Daylight01
    /// from the lock-free EcologyBridge snapshot (0-byte steady-state GC).
    /// </summary>
    public void SetSomaticContext(ReadOnlySpan<CreatureSomaticState> somatics, in MultiSpeciesGenome genome, float daylight01)
    {
        int n = Math.Min(somatics.Length, _somaticContext.Length);
        for (int i = 0; i < n; i++)
        {
            _somaticContext[i] = somatics[i];
        }
        _somaticCount = n;
        _genomeContext = genome;
        _hasGenomeContext = genome.Stature > 0.0f;
        _daylight01 = Math.Clamp(daylight01, 0.0f, 1.0f);
    }

    public override void _Process(double delta)
    {
        VoxelWorld ??= (GetParent() as MainWorld)?.WorldVoxels;
        var snap = SnapshotBuffer?.Current;
        if (snap == null) return;
        float dt = (float)Math.Clamp(delta, 1.0 / 120.0, 0.1);
        ApplyMarineCreatures(snap.MarineCreatures, dt);
    }

    public void ApplyMarineCreatures(IReadOnlyList<MarineCreatureRenderState>? creatures, float dtSeconds = 1.0f / 60.0f)
    {
        if (creatures == null) return;
        var world = VoxelWorld ??= (GetParent() as MainWorld)?.WorldVoxels;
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

            bool hasSomatic = (uint)i < (uint)_somaticCount;
            CreatureSomaticState somatic = hasSomatic ? _somaticContext[i] : default;

            float somaticScale = hasSomatic ? Math.Clamp(somatic.SizeScale, 0.60f, 1.75f) : 1.0f;
            float sc = Math.Clamp(c.Scale * vis.GeneticSizeFactor * somaticScale, 0.1f, 25.0f);
            float collisionRadius = c.SpeciesId == CreatureSpeciesId.AbyssalLeviathan ? 1.8f : (c.SpeciesId == CreatureSpeciesId.ArmoredTrenchCrab ? 0.55f : 0.85f);
            SVector3 resolvedPos = world != null
                ? ResolveMarineTerrainPosition(world, c.SpeciesId, c.Position, collisionRadius)
                : c.Position;

            if (vis.HasPrevPosition && dtSeconds > 1e-4f)
            {
                float instSpeed = SVector3.Distance(resolvedPos, vis.PrevPosition) / dtSeconds;
                vis.SmoothedSpeedMps = vis.SmoothedSpeedMps * 0.80f + instSpeed * 0.20f;
            }
            vis.PrevPosition = resolvedPos;
            vis.HasPrevPosition = true;

            // Derive somatic/ecological phase directly from Core CreatureSomaticState when available
            if (hasSomatic)
            {
                if (somatic.IsSleeping != 0 || somatic.BehaviorMode == CreatureBehaviorMode.Resting)
                    vis.ActivityPhase = MarineEcologicalPhase.Resting;
                else if (somatic.BehaviorMode == CreatureBehaviorMode.Fleeing || somatic.Fear01 > 0.55f)
                    vis.ActivityPhase = MarineEcologicalPhase.Fleeing;
                else if (somatic.BehaviorMode == CreatureBehaviorMode.Hunting)
                    vis.ActivityPhase = MarineEcologicalPhase.Hunting;
                else
                    vis.ActivityPhase = MarineEcologicalPhase.Foraging;
            }
            else
            {
                bool isHunting = c.TrophicLevel >= 3 && (vis.SmoothedSpeedMps > 2.8f || MathF.Abs(c.PitchRad) > 0.15f || c.BioluminescenceIntensity > 2.4f);
                bool isResting = !isHunting && vis.SmoothedSpeedMps < 0.65f;
                vis.ActivityPhase = isHunting ? MarineEcologicalPhase.Hunting : (isResting ? MarineEcologicalPhase.Resting : MarineEcologicalPhase.Foraging);
            }

            vis.Root.Position = new GVector3(resolvedPos.X, resolvedPos.Y, resolvedPos.Z);
            float pitchOffset = vis.ActivityPhase switch
            {
                MarineEcologicalPhase.Hunting => -0.10f,
                MarineEcologicalPhase.Fleeing => -0.14f,
                MarineEcologicalPhase.Resting => 0.04f,
                _ => 0f
            };
            vis.Root.Rotation = new GVector3(c.PitchRad + pitchOffset, c.HeadingRad, 0f);
            float restFlatY = vis.ActivityPhase == MarineEcologicalPhase.Resting ? sc * 0.86f : sc;
            vis.Root.Scale = new GVector3(sc, restFlatY, sc);

            // Apply genetic + depth + hunger + circadian somatic tint modulation to BodyMaterial
            float depthDim = 1.0f - Math.Clamp(c.DepthMeters / 220.0f, 0.0f, 0.35f);
            float hungerDim = hasSomatic ? (1.0f - somatic.Hunger01 * 0.18f) : 1.0f;
            float stateBoost = vis.ActivityPhase switch
            {
                MarineEcologicalPhase.Hunting => 1.12f,
                MarineEcologicalPhase.Fleeing => 1.18f,
                MarineEcologicalPhase.Resting => 0.80f,
                _ => 1.0f
            } * hungerDim;
            vis.BodyMaterial.AlbedoColor = new GColor(
                Math.Clamp(vis.BaseBodyTint.R * depthDim * stateBoost, 0.12f, 1.25f),
                Math.Clamp(vis.BaseBodyTint.G * (depthDim + 0.05f) * stateBoost, 0.12f, 1.25f),
                Math.Clamp(vis.BaseBodyTint.B * (0.95f + (1.0f - depthDim) * 0.2f) * stateBoost, 0.12f, 1.25f));

            // Bioluminescent lure/crest emission from Core SliderId 1147 modulated by somatic state, fear & Daylight01
            float lureMul = vis.ActivityPhase switch
            {
                MarineEcologicalPhase.Hunting => 1.35f,
                MarineEcologicalPhase.Fleeing => 1.55f,
                MarineEcologicalPhase.Resting => 0.22f,
                _ => 1.0f
            };
            float nightLureBoost = 1.0f + (1.0f - _daylight01) * 0.30f;
            bool hasBiolumGland = _hasGenomeContext && (_genomeContext.Morphology & MorphologicalFlags.BioluminescentDermalGland) != 0;
            if (hasBiolumGland) nightLureBoost += 0.25f;
            vis.LureMaterial.EmissionEnergyMultiplier = Math.Clamp(c.BioluminescenceIntensity * lureMul * nightLureBoost, 0.0f, 8.0f);

            // Articulated bone animation driven by Core SwimPhaseRad + stamina + ecological state amplitude
            float staminaAmp = hasSomatic ? Math.Clamp(0.45f + 0.55f * somatic.Stamina01, 0.35f, 1.0f) : 1.0f;
            float animAmp = (vis.ActivityPhase switch
            {
                MarineEcologicalPhase.Hunting => 1.30f,
                MarineEcologicalPhase.Fleeing => 1.50f,
                MarineEcologicalPhase.Resting => 0.25f,
                _ => 1.0f
            }) * staminaAmp;
            for (int b = 0; b < vis.Bones.Count; b++)
            {
                var (node, boneId, baseOff) = vis.Bones[b];
                if (c.SpeciesId == CreatureSpeciesId.ReefMantaRay && (boneId == 2 || boneId == 3))
                {
                    float sign = boneId == 2 ? -1f : 1f;
                    float flap = MathF.Sin(c.SwimPhaseRad) * 0.34f * animAmp * sign;
                    node.Rotation = new GVector3(0f, 0f, flap);
                }
                else if (c.SpeciesId == CreatureSpeciesId.AbyssalLeviathan && (boneId == 4 || boneId == 5))
                {
                    float sway = MathF.Sin(c.SwimPhaseRad - boneId * 0.65f) * 0.24f * animAmp;
                    node.Rotation = new GVector3(0f, sway, 0f);
                }
                else if (c.SpeciesId == CreatureSpeciesId.AbyssalAngler && boneId == 3)
                {
                    float sway = MathF.Sin(c.SwimPhaseRad * 1.4f) * 0.18f * animAmp;
                    node.Rotation = new GVector3(sway, 0f, 0f);
                }
                else if (c.SpeciesId == CreatureSpeciesId.ArmoredTrenchCrab && boneId >= 4)
                {
                    float scuttle = MathF.Sin(c.SwimPhaseRad + boneId * 1.1f) * 0.22f * animAmp;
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

        uint lineageMix = _hasGenomeContext
            ? (uint)(_genomeContext.LineageHash ^ (_genomeContext.LineageHash >> 32))
            : 0x9E3779B9u;
        uint h = entityId ^ lineageMix;
        h ^= h >> 16;
        h *= 0x85EBCA6Bu;
        float genomeScale = _hasGenomeContext
            ? Math.Clamp(_genomeContext.Stature * MathF.Cbrt(MathF.Max(0.25f, _genomeContext.BoneDensity)), 0.72f, 1.45f)
            : 1.0f;
        float keratinDarken = _hasGenomeContext
            ? 1.0f - Math.Clamp(_genomeContext.KeratinPlateThickness / 32.0f, 0.0f, 0.22f)
            : 1.0f;
        float geneticSize = Math.Clamp((0.88f + ((h & 0xFF) / 255.0f) * 0.24f) * genomeScale, 0.65f, 1.65f);
        float tintR = (0.88f + (((h >> 8) & 0xFF) / 255.0f) * 0.24f) * keratinDarken;
        float tintG = (0.88f + (((h >> 16) & 0xFF) / 255.0f) * 0.24f) * keratinDarken;
        float tintB = (0.88f + (((h >> 24) & 0xFF) / 255.0f) * 0.24f) * keratinDarken;
        var baseBodyTint = new GColor(tintR, tintG, tintB);

        var root = new Node3D { Name = $"Marine_{speciesId}_{entityId}" };
        var bodyMat = new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true,
            AlbedoColor = baseBodyTint,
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

        var vis = new MarineRigVisual
        {
            Root = root,
            BodyMaterial = bodyMat,
            LureMaterial = lureMat,
            BaseBodyTint = baseBodyTint,
            GeneticSizeFactor = geneticSize
        };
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
        var world = VoxelWorld ??= (GetParent() as MainWorld)?.WorldVoxels;

        for (int i = 0; i < vents.Length; i++)
        {
            ref readonly var v = ref vents[i];
            if (!_ventVisuals.TryGetValue(v.VentId, out var vis))
            {
                vis = BuildVentVisual(in v);
                _ventVisuals[v.VentId] = vis;
                AddChild(vis.Root);
            }
            SVector3 ventPos = world != null
                ? ResolveMarineTerrainPosition(world, CreatureSpeciesId.ArmoredTrenchCrab, v.BasePosition, 0.1f)
                : v.BasePosition;
            vis.Root.Position = new GVector3(ventPos.X, ventPos.Y, ventPos.Z);
            float pulse = 0.8f + 0.35f * MathF.Sin(v.EruptionPhaseRad);
            vis.Plume.InitialVelocityMin = 2.0f * pulse;
            vis.Plume.InitialVelocityMax = 4.6f * pulse;
        }
    }

    private static SVector3 ResolveMarineTerrainPosition(VoxelWorld world, CreatureSpeciesId speciesId, SVector3 rawPos, float clearanceRadius)
    {
        int bx = (int)MathF.Floor(rawPos.X);
        int by = (int)MathF.Floor(rawPos.Y);
        int bz = (int)MathF.Floor(rawPos.Z);

        // Benthic crabs settle directly atop solid seafloor rather than clipping into it
        if (speciesId == CreatureSpeciesId.ArmoredTrenchCrab)
        {
            if (world.GetVoxel(bx, by, bz).IsSolid)
            {
                for (int dy = 1; dy <= 5; dy++)
                {
                    if (!world.GetVoxel(bx, by + dy, bz).IsSolid)
                    {
                        return new SVector3(rawPos.X, by + dy + clearanceRadius, rawPos.Z);
                    }
                }
            }
            else
            {
                for (int dy = 1; dy <= 3; dy++)
                {
                    if (world.GetVoxel(bx, by - dy, bz).IsSolid)
                    {
                        return new SVector3(rawPos.X, (by - dy) + 1.0f + clearanceRadius, rawPos.Z);
                    }
                }
            }
            return rawPos;
        }

        // Pelagic swimmers avoid solid reefs/caverns by pushing out to the nearest free water/air cell
        if (!world.GetVoxel(bx, by, bz).IsSolid)
        {
            return rawPos;
        }

        for (int r = 1; r <= 5; r++)
        {
            if (!world.GetVoxel(bx, by + r, bz).IsSolid)
                return new SVector3(rawPos.X, by + r + clearanceRadius, rawPos.Z);
            if (!world.GetVoxel(bx + r, by, bz).IsSolid)
                return new SVector3(bx + r + clearanceRadius, rawPos.Y, rawPos.Z);
            if (!world.GetVoxel(bx - r, by, bz).IsSolid)
                return new SVector3(bx - r + 1.0f - clearanceRadius, rawPos.Y, rawPos.Z);
            if (!world.GetVoxel(bx, by, bz + r).IsSolid)
                return new SVector3(rawPos.X, rawPos.Y, bz + r + clearanceRadius);
            if (!world.GetVoxel(bx, by, bz - r).IsSolid)
                return new SVector3(rawPos.X, rawPos.Y, bz - r + 1.0f - clearanceRadius);
        }

        return rawPos;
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
        var world = VoxelWorld ??= (GetParent() as MainWorld)?.WorldVoxels;

        int count = Math.Min(boids.Length, _boidsMultiMesh.InstanceCount);
        _boidsMultiMesh.VisibleInstanceCount = count;
        float circadianSchoolMul = _daylight01 < 0.35f ? 0.60f : 1.0f;
        if (_boidsMultiMeshInstance?.MaterialOverride is StandardMaterial3D boidMat)
        {
            boidMat.EmissionEnergyMultiplier = 0.30f + (1.0f - _daylight01) * 0.55f;
        }

        for (int i = 0; i < count; i++)
        {
            ref readonly var b = ref boids[i];
            SVector3 bPos = world != null
                ? ResolveMarineTerrainPosition(world, CreatureSpeciesId.ReefMantaRay, b.Position, 0.25f)
                : b.Position;
            GVector3 pos = new(bPos.X, bPos.Y, bPos.Z);
            GVector3 vel = new(b.Velocity.X, b.Velocity.Y, b.Velocity.Z);
            float yaw = vel.LengthSquared() > 1e-4f ? MathF.Atan2(vel.X, vel.Z) : 0f;
            float wag = MathF.Sin(b.PhaseRad) * 0.14f * circadianSchoolMul;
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
