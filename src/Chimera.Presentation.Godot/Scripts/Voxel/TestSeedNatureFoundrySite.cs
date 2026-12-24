using System;
using System.Collections.Generic;
using System.Numerics;
using Chimera.Core.Macro.Geology;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Simulation;
using Chimera.Core.Voxels;
using Chimera.Presentation.Godot.World;
using Godot;
using GColor = Godot.Color;
using GQuaternion = Godot.Quaternion;
using GVector2 = Godot.Vector2;
using GVector3 = Godot.Vector3;
using SVector2 = System.Numerics.Vector2;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.Voxel;

/// <summary>
/// Option 1 Hybrid Nature Foundry Showcase (`/test nature_foundry`) on TEST SEED 3249654f4f44954.
/// Combines soil-fertility procedural genome trees (`ProceduralTreeGenomeEngine`),
/// `MicroVoxelBrick8x8x8` 12.5 cm tree-local micro-voxels animated in GPU wind space (`nature_microvoxel_tree.gdshader`),
/// inverse wind-deflection axe carving (`/chop`), live wind slider (`/tree_wind <m/s>`), and regrowth (`/tree_regrow`).
/// Zero steady-state heap allocations during 60Hz ticks unless a tree is actively chopped/regrown.
/// </summary>
public partial class TestSeedNatureFoundrySite : Node3D
{
    private const int MaxTrees = 6;
    private const int MaxSubVoxelInstancesPerTree = 24576;
    private const int MaxSplinterParticles = 384;

    private sealed class TreeInstanceState
    {
        public TreeGenomeParams Genome;
        public SoilFertilitySample Soil;
        public GVector3 RootWorldPos;
        public readonly TreeMicroVoxelNode[] Nodes = new TreeMicroVoxelNode[ProceduralTreeGenomeEngine.MaxNodesPerTree];
        public int NodeCount;
        public MultiMeshInstance3D MeshNode = null!;
        public MultiMesh MultiMesh = null!;
        public ShaderMaterial ShaderMat = null!;
        public bool DirtyMesh;
        public bool Felled;
        public int ChopCount;
        public float FallAngleRad;
        public float FallAngularVel;
        public GVector3 FallAxis = new(0.0f, 0.0f, 1.0f);
    }

    private struct SplinterParticle
    {
        public GVector3 Pos;
        public GVector3 Vel;
        public GColor Color;
        public float Life;
        public float MaxLife;
        public float Scale;
    }

    private sealed class SeveredTreeBody
    {
        public MeshInstance3D MeshNode = null!;
        public GVector3 FallAxis;
        public float FallAngleRad;
        public float FallAngularVel;
    }

    private readonly TreeInstanceState[] _trees = new TreeInstanceState[MaxTrees];
    private readonly List<SeveredTreeBody> _severedBodies = new(8);
    private readonly TreeMicroVoxelNode[] _detachedScratch = new TreeMicroVoxelNode[512];
    private readonly SplinterParticle[] _splinters = new SplinterParticle[MaxSplinterParticles];
    private int _splinterCursor;

    private MultiMesh? _splinterMultiMesh;
    private MultiMeshInstance3D? _splinterInstance;
    private Shader? _treeShader;
    private ArrayMesh? _microCubeMesh;

    private bool _siteStamped;
    private bool _siteBuilt;
    private int _siteOriginX;
    private int _siteOriginZ;
    private float _elapsed;
    private GVector2 _windVel = new(7.5f, 2.2f);
    private ulong _prngState = 44240UL;

    public string LastStatusSummary { get; private set; } = "Nature Foundry ready";

    private double NextPrngDouble01()
    {
        _prngState += 0x9E3779B97F4A7C15UL;
        ulong z = _prngState;
        z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
        z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
        z ^= z >> 31;
        return (z >> 11) * (1.0 / 9007199254740992.0);
    }

    public bool EnsureSiteBuilt(TestSiteDescriptor site, VoxelWorld voxelWorld, GeologicalStratigraphyGenerator stratigraphy)
    {
        if (site.Id != "nature_foundry") return false;
        bool stampedNew = false;

        if (!_siteStamped)
        {
            _siteStamped = true;
            _siteOriginX = site.WorldX;
            _siteOriginZ = site.WorldZ;

            // Level a clean 3-zone natural clearing on TEST SEED terrain across West (Fertile Loam),
            // Center (Boreal Silt), and East (Arid Wind-Exposed Sandstone).
            int anchorSurf = stratigraphy.GetSurfaceElevation(site.WorldX, site.WorldZ);
            for (int dz = -18; dz <= 6; dz++)
            {
                for (int dx = -14; dx <= 14; dx++)
                {
                    int wx = site.WorldX + dx;
                    int wz = site.WorldZ + dz;
                    int clearTop = anchorSurf + 20;

                    MaterialId soilMat = dx < -3
                        ? MaterialId.SoilLoam
                        : (dx <= 3 ? MaterialId.SoilSilt : MaterialId.SoilSand);
                    var vox = Chimera.Core.Voxels.Voxel.CreateSolid(soilMat);
                    if (dx < -3) vox = vox.WithFloraTurfGrowth(0.98f);
                    else if (dx <= 3) vox = vox.WithFloraTurfGrowth(0.55f);

                    // Fill sub-grade if terrain dips below anchorSurf so roots sit solidly
                    for (int y = anchorSurf - 3; y <= anchorSurf; y++)
                    {
                        MaterialId sub = (y == anchorSurf) ? soilMat : MaterialId.RockSandstone;
                        var subVox = (y == anchorSurf) ? vox : Chimera.Core.Voxels.Voxel.CreateSolid(sub);
                        voxelWorld.SetVoxel(wx, y, wz, in subVox);
                    }
                    for (int y = anchorSurf + 1; y <= clearTop; y++)
                    {
                        voxelWorld.SetVoxel(wx, y, wz, Chimera.Core.Voxels.Voxel.Air);
                    }
                }
            }

            // Guarantee hero standing pad at site spawn
            for (int dz = -1; dz <= 1; dz++)
            {
                for (int dx = -1; dx <= 1; dx++)
                {
                    var pad = Chimera.Core.Voxels.Voxel.CreateSolid(MaterialId.SoilLoam).WithFloraTurfGrowth(0.75f);
                    voxelWorld.SetVoxel(site.WorldX + dx, anchorSurf, site.WorldZ + dz, in pad);
                }
            }

            if (!_siteBuilt)
            {
                _siteBuilt = true;
                EnsureVisualNodes();
                GenerateGrove(stratigraphy, anchorSurf, seedOffset: 0UL);
            }

            stampedNew = true;
        }

        return stampedNew;
    }

    private void EnsureVisualNodes()
    {
        if (_treeShader == null)
        {
            _treeShader = ResourceLoader.Load<Shader>("res://Shaders/nature_microvoxel_tree.gdshader");
        }
        if (_microCubeMesh == null)
        {
            _microCubeMesh = BuildMicroCubeArrayMeshCW(MicroVoxelBrick8x8x8.SubVoxelSizeMeters);
        }

        for (int i = 0; i < MaxTrees; i++)
        {
            if (_trees[i] != null) continue;
            var mat = new ShaderMaterial { Shader = _treeShader };
            mat.SetShaderParameter("u_wind_vel", _windVel);

            var mm = new MultiMesh
            {
                TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
                UseColors = true,
                UseCustomData = true,
                Mesh = _microCubeMesh,
                InstanceCount = MaxSubVoxelInstancesPerTree,
                VisibleInstanceCount = 0
            };

            var mmi = new MultiMeshInstance3D
            {
                Name = $"ProceduralMicroVoxelTree_{i}",
                Multimesh = mm,
                MaterialOverride = mat,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.On
            };
            AddChild(mmi);

            _trees[i] = new TreeInstanceState
            {
                MeshNode = mmi,
                MultiMesh = mm,
                ShaderMat = mat
            };
        }

        if (_splinterMultiMesh == null)
        {
            _splinterMultiMesh = new MultiMesh
            {
                TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
                UseColors = true,
                Mesh = SingleVoxelBreakShapeMeshLibrary.GetMesh(SingleVoxelBreakShape.WoodChip),
                InstanceCount = MaxSplinterParticles,
                VisibleInstanceCount = 0
            };
            var splinterMat = new StandardMaterial3D
            {
                VertexColorUseAsAlbedo = true,
                Roughness = 0.72f,
                CullMode = BaseMaterial3D.CullModeEnum.Back
            };
            _splinterInstance = new MultiMeshInstance3D
            {
                Name = "NatureFoundryWoodSplinters",
                Multimesh = _splinterMultiMesh,
                MaterialOverride = splinterMat,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            };
            AddChild(_splinterInstance);
        }
    }

    private static ArrayMesh BuildMicroCubeArrayMeshCW(float s)
    {
        float h = s * 0.5f;
        var verts = new List<GVector3>(36);
        var norms = new List<GVector3>(36);

        void AddQuadCW(GVector3 a, GVector3 b, GVector3 c, GVector3 d, GVector3 n)
        {
            verts.Add(a); verts.Add(b); verts.Add(c);
            verts.Add(a); verts.Add(c); verts.Add(d);
            for (int i = 0; i < 6; i++) norms.Add(n);
        }

        GVector3 p000 = new(-h, -h, -h), p100 = new(h, -h, -h), p110 = new(h, h, -h), p010 = new(-h, h, -h);
        GVector3 p001 = new(-h, -h, h), p101 = new(h, -h, h), p111 = new(h, h, h), p011 = new(-h, h, h);

        AddQuadCW(p011, p111, p101, p001, GVector3.Back);
        AddQuadCW(p110, p010, p000, p100, GVector3.Forward);
        AddQuadCW(p111, p110, p100, p101, GVector3.Right);
        AddQuadCW(p010, p011, p001, p000, GVector3.Left);
        AddQuadCW(p010, p110, p111, p011, GVector3.Up);
        AddQuadCW(p001, p101, p100, p000, GVector3.Down);

        var arr = new global::Godot.Collections.Array();
        arr.Resize((int)Mesh.ArrayType.Max);
        arr[(int)Mesh.ArrayType.Vertex] = verts.ToArray();
        arr[(int)Mesh.ArrayType.Normal] = norms.ToArray();

        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arr);
        return mesh;
    }

    private void GenerateGrove(GeologicalStratigraphyGenerator stratigraphy, int groundSurfY, ulong seedOffset)
    {
        float groundTopY = groundSurfY + 1.0f;

        // 6 specimen trees across 3 contrasting SoilFertilitySamples visible directly forward (-Z) from spawn
        (int dx, int dz, SoilFertilitySample soil)[] layout = new[]
        {
            (-5, -8,  new SoilFertilitySample(0.90f, 0.92f, 3.4f, 0.10f, 3.0f)),  // Foreground Left: Prime Fertile Loam Oak
            (-8, -13, new SoilFertilitySample(0.84f, 0.88f, 3.0f, 0.15f, 5.0f)),  // Mid Left: Tall Loam Oak
            ( 0, -10, new SoilFertilitySample(0.60f, 0.56f, 1.9f, 0.34f, 9.0f)),  // Center: Boreal Conifer
            ( 2, -14, new SoilFertilitySample(0.54f, 0.50f, 1.6f, 0.40f, 12.0f)), // Mid Right-Center: Boreal Pine
            ( 6, -8,  new SoilFertilitySample(0.18f, 0.22f, 0.55f, 0.78f, 26.0f)),// Foreground Right: Arid Wind-Pruned Krummholz
            ( 9, -12, new SoilFertilitySample(0.12f, 0.16f, 0.40f, 0.86f, 32.0f)) // Far Right: Dwarfed Alpine Krummholz
        };

        ulong baseSeed = TestSeedSiteRegistry.CanonicalTestSeedHash ^ seedOffset;
        for (int i = 0; i < MaxTrees; i++)
        {
            var tree = _trees[i];
            int rx = _siteOriginX + layout[i].dx;
            int rz = _siteOriginZ + layout[i].dz;
            tree.Soil = layout[i].soil;
            tree.RootWorldPos = new GVector3(rx + 0.5f, groundTopY, rz + 0.5f);
            tree.Genome = ProceduralTreeGenomeEngine.GenerateGenome(baseSeed, rx, rz, in tree.Soil);
            tree.NodeCount = ProceduralTreeGenomeEngine.RasterizeTreeToMicroBricks(in tree.Genome, tree.Nodes);
            tree.Felled = false;
            tree.ChopCount = 0;
            tree.FallAngleRad = 0.0f;
            tree.FallAngularVel = 0.0f;
            tree.MeshNode.Position = tree.RootWorldPos;
            tree.MeshNode.Rotation = GVector3.Zero;
            tree.ShaderMat.SetShaderParameter("u_wind_vel", _windVel);
            tree.DirtyMesh = true;
            RebuildTreeMultiMesh(tree);
        }

        LastStatusSummary = $"Grove grown on 3 soil fertility zones (Tall Oak {_trees[0].Genome.TrunkHeightMeters:F1}m vs Arid {_trees[4].Genome.TrunkHeightMeters:F1}m)";
    }

    private void RebuildTreeMultiMesh(TreeInstanceState tree)
    {
        tree.DirtyMesh = false;
        int idx = 0;

        for (int n = 0; n < tree.NodeCount && idx < MaxSubVoxelInstancesPerTree; n++)
        {
            ref readonly var node = ref tree.Nodes[n];
            if (node.Brick.IsEmpty) continue;

            for (int sy = 0; sy < 8 && idx < MaxSubVoxelInstancesPerTree; sy++)
            {
                float ly = node.CellY + ((sy + 0.5f) * MicroVoxelBrick8x8x8.SubVoxelSizeMeters);
                for (int sz = 0; sz < 8 && idx < MaxSubVoxelInstancesPerTree; sz++)
                {
                    for (int sx = 0; sx < 8 && idx < MaxSubVoxelInstancesPerTree; sx++)
                    {
                        if (!node.Brick.GetSubVoxel(sx, sy, sz))
                            continue;

                        // Intra-brick 6-neighbor surface culling eliminates invisible interior core cubes while keeping
                        // every outer shell face & newly carved axe kerf exposed. Boundary sub-voxels (0 or 7) always render.
                        if (sx >= 1 && sx <= 6 && sy >= 1 && sy <= 6 && sz >= 1 && sz <= 6 &&
                            node.Brick.GetSubVoxel(sx - 1, sy, sz) && node.Brick.GetSubVoxel(sx + 1, sy, sz) &&
                            node.Brick.GetSubVoxel(sx, sy - 1, sz) && node.Brick.GetSubVoxel(sx, sy + 1, sz) &&
                            node.Brick.GetSubVoxel(sx, sy, sz - 1) && node.Brick.GetSubVoxel(sx, sy, sz + 1))
                        {
                            continue;
                        }

                        float lx = (node.CellX - 0.5f) + ((sx + 0.5f) * MicroVoxelBrick8x8x8.SubVoxelSizeMeters);
                        float lz = (node.CellZ - 0.5f) + ((sz + 0.5f) * MicroVoxelBrick8x8x8.SubVoxelSizeMeters);

                        var xform = new Transform3D(Basis.Identity, new GVector3(lx, ly, lz));
                        tree.MultiMesh.SetInstanceTransform(idx, xform);

                        // Hue-shifted color ramp based on height, species, and micro-variation
                        float noise = ((sx * 17 + sy * 31 + sz * 13) & 7) / 7.0f;
                        GColor col;
                        if (node.IsFoliage == 1)
                        {
                            col = tree.Genome.SpeciesId switch
                            {
                                0 => new GColor(0.18f + noise * 0.10f, 0.52f + noise * 0.16f, 0.18f + noise * 0.06f), // Rich Oak Canopy
                                1 => new GColor(0.11f + noise * 0.06f, 0.36f + noise * 0.12f, 0.22f + noise * 0.08f), // Deep Boreal Spruce
                                _ => new GColor(0.42f + noise * 0.10f, 0.44f + noise * 0.09f, 0.22f + noise * 0.06f)  // Olive Wind-Stressed Leaves
                            };
                        }
                        else
                        {
                            col = tree.Genome.SpeciesId switch
                            {
                                0 => new GColor(0.36f + noise * 0.08f, 0.23f + noise * 0.06f, 0.13f + noise * 0.04f), // Oak Bark
                                1 => new GColor(0.28f + noise * 0.07f, 0.17f + noise * 0.04f, 0.12f + noise * 0.03f), // Pine Bark
                                _ => new GColor(0.45f + noise * 0.08f, 0.38f + noise * 0.07f, 0.30f + noise * 0.05f)  // Weathered Krummholz Wood
                            };
                        }

                        tree.MultiMesh.SetInstanceColor(idx, col);
                        tree.MultiMesh.SetInstanceCustomData(idx, new GColor(
                            ly,
                            tree.Genome.TrunkHeightMeters,
                            tree.Genome.WoodStiffnessGpa,
                            node.IsFoliage));
                        idx++;
                    }
                }
            }
        }

        tree.MultiMesh.VisibleInstanceCount = idx;
    }

    /// <summary>
    /// Live [LMB] Active-Ragdoll physical axe swing entrypoint.
    /// Casts the hero's aim ray against standing trees' wind-deflected trunks and carves real 12.5 cm micro-voxels
    /// at the exact 3D contact point, returning wood hardness for Newton's 3rd Law arm recoil.
    /// </summary>
    public bool TryApplyPhysicalAxeSwing(
        GVector3 rayOrigin,
        GVector3 rayDir,
        float actualTipVelocityMs,
        float qualityFactor,
        out string feedback,
        out float struckHardness01)
    {
        feedback = string.Empty;
        struckHardness01 = 0.45f;
        if (!_siteBuilt) return false;

        GVector3 dirNorm = rayDir.LengthSquared() > 1e-5f ? rayDir.Normalized() : GVector3.Forward;
        SVector2 sWind = new(_windVel.X, _windVel.Y);
        const float MaxReachMeters = 4.8f;

        int bestTree = -1;
        float bestT = MaxReachMeters;
        GVector3 bestHitWorld = GVector3.Zero;

        for (int i = 0; i < MaxTrees; i++)
        {
            var tree = _trees[i];
            if (tree == null || tree.Felled) continue;

            // Sample trunk centerline in 0.4m vertical bands using live Euler-Bernoulli wind deflection
            float maxH = MathF.Min(4.5f, tree.Genome.TrunkHeightMeters);
            for (float h = 0.4f; h <= maxH; h += 0.4f)
            {
                SVector3 sway = ProceduralTreeGenomeEngine.EvaluateWindDeflection(h, tree.Genome.TrunkHeightMeters, tree.Genome.WoodStiffnessGpa, sWind);
                GVector3 trunkCenter = tree.RootWorldPos + new GVector3(sway.X, h + sway.Y, sway.Z);
                GVector3 toCenter = trunkCenter - rayOrigin;
                float proj = toCenter.Dot(dirNorm);
                if (proj < 0.3f || proj > bestT) continue;

                GVector3 closestOnRay = rayOrigin + (dirNorm * proj);
                float perpDist = (closestOnRay - trunkCenter).Length();
                float hitRadius = tree.Genome.TrunkRadiusMeters + 0.35f;
                if (perpDist <= hitRadius)
                {
                    bestT = proj;
                    bestTree = i;
                    bestHitWorld = closestOnRay;
                }
            }
        }

        if (bestTree < 0) return false;

        var hitTree = _trees[bestTree];
        SVector3 rootS = new(hitTree.RootWorldPos.X, hitTree.RootWorldPos.Y, hitTree.RootWorldPos.Z);
        SVector3 strikeS = new(bestHitWorld.X, bestHitWorld.Y, bestHitWorld.Z);
        float strikeRadius = Math.Clamp(0.32f + (actualTipVelocityMs * 0.012f * Math.Clamp(qualityFactor, 0.5f, 1.8f)), 0.30f, 0.58f);

        TreeChopResult res = ProceduralTreeGenomeEngine.ApplyAxeStrike(
            strikeS,
            rootS,
            sWind,
            strikeRadius,
            in hitTree.Genome,
            hitTree.Nodes,
            hitTree.NodeCount,
            out _);

        if (res.CarvedMicroVoxels > 0)
        {
            RebuildTreeMultiMesh(hitTree);
            SpawnWoodSplinters(bestHitWorld, res.CarvedMicroVoxels);
        }

        if (res.TreeFelled && !hitTree.Felled)
        {
            SeverTreeIntoTwoBodies(hitTree);
        }

        MaterialId woodMat = hitTree.Genome.SpeciesId == 1 ? MaterialId.WoodPine : MaterialId.WoodOak;
        var woodProps = MaterialRegistry.GetProperties(woodMat);
        struckHardness01 = Math.Clamp((MathF.Log10(MathF.Max(10.0f, woodProps.ShearYield)) - 1.0f) / 4.2f, 0.20f, 0.72f);

        LastStatusSummary = $"Physical Axe Swing on Tree #{bestTree} ({actualTipVelocityMs:F1} m/s): carved {res.CarvedMicroVoxels} 12.5cm micro-voxels | Trunk={res.RemainingTrunkCrossSection01 * 100.0f:F0}%{(res.TreeFelled ? " [FELLED!]" : "")}";
        feedback = LastStatusSummary;
        return res.CarvedMicroVoxels > 0 || res.TreeFelled;
    }

    public string ExecuteNatureCommand(string cmd, GVector3 heroPos, GVector3 aimDir)
    {
        if (!_siteBuilt) return "Nature Foundry site is not initialized yet. Travel to /test nature_foundry first.";
        string lower = cmd.Trim().ToLowerInvariant();

        if (lower.StartsWith("/chop"))
        {
            int targetIdx = FindTargetTreeIndex(heroPos, aimDir);
            if (targetIdx < 0) return "No live standing tree in range of axe chop.";
            var tree = _trees[targetIdx];

            float kerfLocalY = 1.45f;
            float lateralStepX = ((tree.ChopCount % 3) - 1) * (tree.Genome.TrunkRadiusMeters * 0.55f);
            float lateralStepZ = (((tree.ChopCount / 3) % 2) == 0 ? 0.0f : tree.Genome.TrunkRadiusMeters * 0.45f);
            tree.ChopCount++;
            SVector2 sWind = new(_windVel.X, _windVel.Y);
            SVector3 rootS = new(tree.RootWorldPos.X, tree.RootWorldPos.Y, tree.RootWorldPos.Z);
            SVector3 swayOffset = ProceduralTreeGenomeEngine.EvaluateWindDeflection(kerfLocalY, tree.Genome.TrunkHeightMeters, tree.Genome.WoodStiffnessGpa, sWind);
            SVector3 worldStrike = rootS + new SVector3(lateralStepX, kerfLocalY, lateralStepZ) + swayOffset;

            TreeChopResult res = ProceduralTreeGenomeEngine.ApplyAxeStrike(
                worldStrike,
                rootS,
                sWind,
                strikeRadiusMeters: 0.46f,
                in tree.Genome,
                tree.Nodes,
                tree.NodeCount,
                out _);

            if (res.CarvedMicroVoxels > 0)
            {
                RebuildTreeMultiMesh(tree);
                SpawnWoodSplinters(new GVector3(worldStrike.X, worldStrike.Y, worldStrike.Z), res.CarvedMicroVoxels);
            }

            if (res.TreeFelled && !tree.Felled)
            {
                SeverTreeIntoTwoBodies(tree);
            }

            LastStatusSummary = $"Axe strike on Tree #{targetIdx}: carved {res.CarvedMicroVoxels} 12.5cm micro-voxels | Trunk Cross-Section={res.RemainingTrunkCrossSection01 * 100.0f:F0}%{(res.TreeFelled ? " [FELLED!]" : "")}";
            return LastStatusSummary;
        }

        if (lower.StartsWith("/tree_wind"))
        {
            string arg = lower.Length > 10 ? lower.Substring(10).Trim() : "";
            float speed = float.TryParse(arg, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float parsed)
                ? Math.Clamp(parsed, 0.0f, 28.0f)
                : (_windVel.Length() > 10.0f ? 4.0f : 18.0f);
            _windVel = new GVector2(speed * 0.92f, speed * 0.38f);
            for (int i = 0; i < MaxTrees; i++)
            {
                if (_trees[i] != null && !_trees[i].Felled)
                    _trees[i].ShaderMat.SetShaderParameter("u_wind_vel", _windVel);
            }
            LastStatusSummary = $"Nature Foundry wind velocity set to {_windVel.Length():F1} m/s.";
            return LastStatusSummary;
        }

        if (lower.StartsWith("/tree_regrow"))
        {
            var strat = new GeologicalStratigraphyGenerator(TestSeedSiteRegistry.CanonicalTestSeedHash);
            int groundY = strat.GetSurfaceElevation(_siteOriginX, _siteOriginZ);
            GenerateGrove(strat, groundY, (ulong)(_elapsed * 1000.0f) + 777UL);
            return LastStatusSummary;
        }

        return "Unknown nature command. Use /chop, /tree_wind <m/s>, or /tree_regrow.";
    }

    private int FindTargetTreeIndex(GVector3 heroPos, GVector3 aimDir)
    {
        int best = -1;
        float bestScore = float.MinValue;
        for (int i = 0; i < MaxTrees; i++)
        {
            var t = _trees[i];
            if (t == null || t.Felled) continue;
            GVector3 toTree = t.RootWorldPos - heroPos;
            float dist = Math.Max(0.5f, toTree.Length());
            float align = (toTree / dist).Dot(aimDir.Normalized());
            float score = align * 12.0f - (dist * 0.25f);
            if (score > bestScore)
            {
                bestScore = score;
                best = i;
            }
        }
        return best;
    }

    private void SpawnWoodSplinters(GVector3 worldOrigin, int carvedCount)
    {
        int spawnCount = Math.Clamp(carvedCount / 2, 12, 48);
        for (int i = 0; i < spawnCount; i++)
        {
            int slot = _splinterCursor % MaxSplinterParticles;
            _splinterCursor++;
            float ang = (float)(NextPrngDouble01() * Math.PI * 2.0);
            float spd = 2.4f + (float)NextPrngDouble01() * 4.8f;
            float up = 1.6f + (float)NextPrngDouble01() * 3.8f;

            _splinters[slot] = new SplinterParticle
            {
                Pos = worldOrigin + new GVector3(((float)NextPrngDouble01() - 0.5f) * 0.35f, ((float)NextPrngDouble01() - 0.5f) * 0.35f, ((float)NextPrngDouble01() - 0.5f) * 0.35f),
                Vel = new GVector3(MathF.Cos(ang) * spd, up, MathF.Sin(ang) * spd),
                Color = new GColor(0.68f + (float)NextPrngDouble01() * 0.14f, 0.48f + (float)NextPrngDouble01() * 0.10f, 0.26f),
                Life = 1.85f,
                MaxLife = 1.85f,
                Scale = 0.85f + (float)NextPrngDouble01() * 0.65f
            };
        }
    }

    private void SeverTreeIntoTwoBodies(TreeInstanceState tree)
    {
        tree.Felled = true;
        tree.ShaderMat.SetShaderParameter("u_wind_vel", GVector2.Zero);

        int detachedVoxels = ProceduralTreeGenomeEngine.SplitTreeConnectedBodies(
            tree.Nodes,
            tree.NodeCount,
            _detachedScratch,
            out int detachedNodeCount);

        RebuildTreeMultiMesh(tree);
        if (detachedVoxels <= 0 || detachedNodeCount <= 0) return;

        MaterialId woodMat = tree.Genome.SpeciesId == 1 ? MaterialId.WoodPine : MaterialId.WoodOak;
        var smoothData = SmoothMeshFractureRemesher.BuildFromNodes(_detachedScratch, detachedNodeCount, woodMat);
        Mesh bodyMesh;
        if (smoothData.Mode == DetachedFractureMode.SingleVoxelShape)
        {
            bodyMesh = SingleVoxelBreakShapeMeshLibrary.GetMesh(smoothData.BreakShape);
        }
        else if (smoothData.Mode == DetachedFractureMode.SmoothManifoldRemesh && smoothData.Indices.Length > 0)
        {
            var gVerts = new GVector3[smoothData.Vertices.Length];
            var gNorms = new GVector3[smoothData.Normals.Length];
            for (int i = 0; i < gVerts.Length; i++)
            {
                gVerts[i] = new GVector3(smoothData.Vertices[i].X, smoothData.Vertices[i].Y, smoothData.Vertices[i].Z);
                gNorms[i] = new GVector3(smoothData.Normals[i].X, smoothData.Normals[i].Y, smoothData.Normals[i].Z);
            }
            // Convert CCW manifold triangles from Core remesher to strict Godot CW front-face winding for cull_back
            var cwIndices = new int[smoothData.Indices.Length];
            for (int i = 0; i + 2 < smoothData.Indices.Length; i += 3)
            {
                cwIndices[i] = smoothData.Indices[i];
                cwIndices[i + 1] = smoothData.Indices[i + 2];
                cwIndices[i + 2] = smoothData.Indices[i + 1];
            }
            var arr = new global::Godot.Collections.Array();
            arr.Resize((int)Mesh.ArrayType.Max);
            arr[(int)Mesh.ArrayType.Vertex] = gVerts;
            arr[(int)Mesh.ArrayType.Normal] = gNorms;
            arr[(int)Mesh.ArrayType.Index] = cwIndices;
            var am = new ArrayMesh();
            am.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arr);
            bodyMesh = am;
        }
        else
        {
            return;
        }

        var mat = new StandardMaterial3D
        {
            AlbedoColor = woodMat == MaterialId.WoodPine ? new GColor(0.32f, 0.21f, 0.14f) : new GColor(0.40f, 0.26f, 0.15f),
            Roughness = 0.78f,
            CullMode = BaseMaterial3D.CullModeEnum.Back
        };

        var node = new MeshInstance3D
        {
            Name = $"SeveredTreeTop_{_severedBodies.Count}",
            Mesh = bodyMesh,
            MaterialOverride = mat,
            Position = tree.RootWorldPos + new GVector3(smoothData.CenterOfMass.X, smoothData.CenterOfMass.Y, smoothData.CenterOfMass.Z)
        };
        AddChild(node);
        _severedBodies.Add(new SeveredTreeBody
        {
            MeshNode = node,
            FallAxis = new GVector3(-0.25f, 0.0f, 0.96f).Normalized(),
            FallAngularVel = 0.45f
        });
    }

    public void UpdateFrame(float dt)
    {
        if (!_siteBuilt) return;
        float safeDt = Math.Clamp(dt, 0.0f, 0.05f);
        _elapsed += safeDt;

        for (int i = 0; i < MaxTrees; i++)
        {
            var tree = _trees[i];
            if (tree != null) tree.ShaderMat.SetShaderParameter("u_wind_time", _elapsed);
        }

        for (int i = 0; i < _severedBodies.Count; i++)
        {
            var sb = _severedBodies[i];
            if (sb.FallAngleRad < 1.48f)
            {
                sb.FallAngularVel += 2.6f * safeDt;
                sb.FallAngleRad = Math.Min(1.48f, sb.FallAngleRad + sb.FallAngularVel * safeDt);
                sb.MeshNode.Quaternion = new GQuaternion(sb.FallAxis, sb.FallAngleRad);
            }
        }

        if (_splinterMultiMesh != null)
        {
            int visible = 0;
            for (int i = 0; i < MaxSplinterParticles; i++)
            {
                ref var p = ref _splinters[i];
                if (p.Life <= 0.0f) continue;

                p.Life -= safeDt;
                if (p.Life <= 0.0f) continue;

                p.Vel.Y -= 9.81f * safeDt;
                p.Pos += p.Vel * safeDt;

                var basis = new Basis(new GVector3(0.4f, 0.8f, 0.4f).Normalized(), _elapsed * 6.0f + i)
                    .Scaled(new GVector3(p.Scale, p.Scale, p.Scale));
                _splinterMultiMesh.SetInstanceTransform(visible, new Transform3D(basis, p.Pos));
                _splinterMultiMesh.SetInstanceColor(visible, p.Color);
                visible++;
            }
            _splinterMultiMesh.VisibleInstanceCount = visible;
        }
    }
}
