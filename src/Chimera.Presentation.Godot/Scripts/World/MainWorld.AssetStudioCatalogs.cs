using System;
using System.Collections.Generic;
using System.IO;
using Godot;
using Chimera.Core.Ecology.Anatomy;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Presentation;
using Chimera.Core.Presentation.AssetStudio;
using Chimera.Presentation.Godot.Voxel;
using SVector3 = System.Numerics.Vector3;
using GVector3 = Godot.Vector3;
using GColor = Godot.Color;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Graduated AssetStudio P1/CD (25 models) and Stage 5 Iterative Refinement Queue (16 creature rigs)
/// catalog caches, mesh/node spawners, showcase rebuilders, Blockbench export, and Command Chat handlers.
/// Split from <see cref="MainWorld"/> (<c>MainWorld.AssetStudioGraduated.cs</c>) to stay below the
/// <c>MainWorldStructureTests</c> 1,500-line file limit.
/// </summary>
public partial class MainWorld
{
    /// <summary>Switches the active turntable catalog between Dwarven relics, P1/CD models, and Stage 5 creatures.</summary>
    public void SelectGraduatedCatalogKind(GraduatedStudioCatalogKind kind)
    {
        lock (_graduatedStudioLock)
        {
            _graduatedActiveCatalog = kind;
            _graduatedAssetRebuildPending = true;
        }
    }

    /// <summary>Live-queries any of the 25 graduated P1-A..P1-H / CD-5..CD-10 micro-voxel models by key (0B steady-state GC after init).</summary>
    public bool TryQueryGraduatedP1CdAsset(string key, out P1AndCdAssetSculptor.AssetSpec spec, out ToolMicroVoxel[] voxels)
    {
        int idx = P1AndCdAssetSculptor.GetAssetIndex(key);
        return TryQueryGraduatedP1CdAsset(idx, out spec, out voxels);
    }

    /// <summary>Live-queries any of the 25 graduated P1/CD micro-voxel models by index (0B steady-state GC after init).</summary>
    public bool TryQueryGraduatedP1CdAsset(int index, out P1AndCdAssetSculptor.AssetSpec spec, out ToolMicroVoxel[] voxels)
    {
        if ((uint)index >= (uint)P1AndCdAssetSculptor.AllAssets.Length)
        {
            spec = default;
            voxels = Array.Empty<ToolMicroVoxel>();
            return false;
        }

        lock (_graduatedStudioLock)
        {
            InitializeGraduatedCatalogCachesIfNeeded();
            spec = _graduatedP1CdSpecs![index];
            voxels = _graduatedP1CdVoxelCache![index];
            return true;
        }
    }

    /// <summary>Live-queries any of the 16 graduated Stage 5 creature rigs by species (0B steady-state GC after init).</summary>
    public bool TryQueryGraduatedStage5Creature(
        Stage5QueueSpecies species,
        out CreaturePipelineSpecimen specimen,
        out Stage5RefinementReport report)
    {
        int idx = (int)species;
        if ((uint)idx >= (uint)FiveStageCreaturePipeline.AllTemplates.Length)
        {
            specimen = null!;
            report = default;
            return false;
        }

        lock (_graduatedStudioLock)
        {
            InitializeGraduatedCatalogCachesIfNeeded();
            specimen = _graduatedStage5Specimens![idx];
            report = specimen.LastRefinementReport;
            return true;
        }
    }

    /// <summary>Live-queries any of the 16 graduated Stage 5 creature rigs by species name or canonical AssetId.</summary>
    public bool TryQueryGraduatedStage5CreatureByAssetId(
        string nameOrAssetId,
        out CreaturePipelineSpecimen specimen,
        out Stage5RefinementReport report)
    {
        if (FiveStageCreaturePipeline.TryResolveSpecies(nameOrAssetId, out var species))
            return TryQueryGraduatedStage5Creature(species, out specimen, out report);

        specimen = null!;
        report = default;
        return false;
    }

    /// <summary>Selects a P1/CD model by key onto both the P1/CD showcase pivot and the active turntable.</summary>
    public bool SelectGraduatedP1CdAsset(string key)
    {
        int idx = P1AndCdAssetSculptor.GetAssetIndex(key);
        if (idx < 0) return false;
        SelectGraduatedP1CdAsset(idx);
        return true;
    }

    /// <summary>Selects a P1/CD model by index (0..24) onto both the P1/CD showcase pivot and the active turntable.</summary>
    public void SelectGraduatedP1CdAsset(int index)
    {
        int count = P1AndCdAssetSculptor.AllAssets.Length;
        int wrapped = ((index % count) + count) % count;
        lock (_graduatedStudioLock)
        {
            InitializeGraduatedCatalogCachesIfNeeded();
            _graduatedActiveP1CdIndex = wrapped;
            _graduatedActiveCatalog = GraduatedStudioCatalogKind.P1AndCdModels;
            _graduatedP1CdRebuildPending = true;
            _graduatedAssetRebuildPending = true;
        }
    }

    /// <summary>Cycles through all 25 P1/CD models on the showcase pivot and active turntable.</summary>
    public void CycleGraduatedP1CdAsset(int delta)
    {
        int count = P1AndCdAssetSculptor.AllAssets.Length;
        lock (_graduatedStudioLock)
        {
            InitializeGraduatedCatalogCachesIfNeeded();
            _graduatedActiveP1CdIndex = ((_graduatedActiveP1CdIndex + delta) % count + count) % count;
            _graduatedActiveCatalog = GraduatedStudioCatalogKind.P1AndCdModels;
            _graduatedP1CdRebuildPending = true;
            _graduatedAssetRebuildPending = true;
        }
    }

    /// <summary>Selects a Stage 5 creature rig onto both the creature rig showcase pivot and the active turntable.</summary>
    public void SelectGraduatedStage5Creature(Stage5QueueSpecies species)
    {
        int idx = Math.Clamp((int)species, 0, FiveStageCreaturePipeline.AllTemplates.Length - 1);
        lock (_graduatedStudioLock)
        {
            InitializeGraduatedCatalogCachesIfNeeded();
            _graduatedActiveStage5Index = idx;
            _graduatedActiveCatalog = GraduatedStudioCatalogKind.Stage5Creatures;
            _graduatedStage5RebuildPending = true;
            _graduatedAssetRebuildPending = true;
        }
    }

    /// <summary>Selects a Stage 5 creature rig by species name or canonical AssetId.</summary>
    public bool SelectGraduatedStage5Creature(string nameOrAssetId)
    {
        if (!FiveStageCreaturePipeline.TryResolveSpecies(nameOrAssetId, out var species))
            return false;
        SelectGraduatedStage5Creature(species);
        return true;
    }

    /// <summary>Cycles through all 16 Stage 5 creature rigs on the creature rig pivot and active turntable.</summary>
    public void CycleGraduatedStage5Creature(int delta)
    {
        int count = FiveStageCreaturePipeline.AllTemplates.Length;
        lock (_graduatedStudioLock)
        {
            InitializeGraduatedCatalogCachesIfNeeded();
            _graduatedActiveStage5Index = ((_graduatedActiveStage5Index + delta) % count + count) % count;
            _graduatedActiveCatalog = GraduatedStudioCatalogKind.Stage5Creatures;
            _graduatedStage5RebuildPending = true;
            _graduatedAssetRebuildPending = true;
        }
    }

    /// <summary>Builds (and caches) a pure micro-voxel ArrayMesh for any of the 25 P1/CD models.</summary>
    public ArrayMesh BuildGraduatedP1CdMesh(string key)
    {
        int idx = P1AndCdAssetSculptor.GetAssetIndex(key);
        if (idx < 0)
            throw new ArgumentException($"Unknown P1/CD asset key '{key}'.", nameof(key));
        return BuildGraduatedP1CdMesh(idx);
    }

    /// <summary>Builds (and caches) a pure micro-voxel ArrayMesh for a P1/CD model by index (0..24).</summary>
    public ArrayMesh BuildGraduatedP1CdMesh(int index)
    {
        if (!TryQueryGraduatedP1CdAsset(index, out _, out var voxels))
            throw new ArgumentOutOfRangeException(nameof(index));

        _graduatedP1CdMeshCache ??= new ArrayMesh?[P1AndCdAssetSculptor.AllAssets.Length];
        return _graduatedP1CdMeshCache[index] ??= VoxelToolMeshBuilder.BuildMesh(voxels);
    }

    /// <summary>Builds (and caches) a pure micro-voxel ArrayMesh for any of the 16 Stage 5 creature rigs.</summary>
    public ArrayMesh BuildGraduatedStage5CreatureMesh(Stage5QueueSpecies species)
    {
        int idx = (int)species;
        if ((uint)idx >= (uint)FiveStageCreaturePipeline.AllTemplates.Length)
            throw new ArgumentOutOfRangeException(nameof(species));

        ToolMicroVoxel[] voxels;
        lock (_graduatedStudioLock)
        {
            InitializeGraduatedCatalogCachesIfNeeded();
            voxels = _graduatedStage5VoxelCache![idx];
        }

        _graduatedStage5MeshCache ??= new ArrayMesh?[FiveStageCreaturePipeline.AllTemplates.Length];
        return _graduatedStage5MeshCache[idx] ??= VoxelToolMeshBuilder.BuildMesh(voxels);
    }

    /// <summary>
    /// Spawns a live Law-IV micro-voxel Node3D (with socket markers, zero BoxMesh/SphereMesh mockups)
    /// for any of the 25 P1/CD assets.
    /// </summary>
    public Node3D? SpawnGraduatedP1CdNode(string key, Node3D? parent = null)
    {
        int idx = P1AndCdAssetSculptor.GetAssetIndex(key);
        if (idx < 0 || !TryQueryGraduatedP1CdAsset(idx, out var spec, out _))
            return null;

        var root = new Node3D { Name = $"P1Cd_{spec.Key}" };
        root.AddChild(new MeshInstance3D
        {
            Name = "MicroVoxelMesh",
            Mesh = BuildGraduatedP1CdMesh(idx)
        });

        var sockets = new Node3D { Name = "Sockets" };
        root.AddChild(sockets);
        AddMicroVoxelSocketMarkerTo(sockets, "GripSocket", spec.GripPivotMeters, 0xFF00FF44);
        AddMicroVoxelSocketMarkerTo(sockets, "SheathSocket", spec.MountPivotMeters, 0xFFFFCC00);
        AddMicroVoxelSocketMarkerTo(sockets, "PocketSocket", spec.AnchorPivotMeters, 0xFF3399FF);

        parent?.AddChild(root);
        return root;
    }

    /// <summary>
    /// Spawns a live Law-IV micro-voxel Node3D with hierarchical bone joints (including distal digits)
    /// and RigSocket markers for any of the 16 Stage 5 creature rigs.
    /// </summary>
    public Node3D? SpawnGraduatedStage5CreatureRigNode(Stage5QueueSpecies species, Node3D? parent = null)
    {
        if (!TryQueryGraduatedStage5Creature(species, out var specimen, out _))
            return null;

        var root = new Node3D { Name = $"Stage5Rig_{species}" };
        root.AddChild(new MeshInstance3D
        {
            Name = "MicroVoxelMesh",
            Mesh = BuildGraduatedStage5CreatureMesh(species)
        });

        var rigMarkers = new Node3D { Name = "RigMarkers" };
        root.AddChild(rigMarkers);
        PopulateStage5RigMarkers(rigMarkers, specimen);

        parent?.AddChild(root);
        return root;
    }

    /// <summary>
    /// Renders all 25 P1/CD micro-voxel models and all 16 Stage 5 creature rigs simultaneously
    /// inside _graduatedGalleryRoot (zero BoxMesh/SphereMesh/CylinderMesh mockups).
    /// </summary>
    public int RebuildGraduatedFullCatalogGallery(bool visible = true)
    {
        EnsureGraduatedPresentationNodes();
        if (_graduatedGalleryRoot == null) return 0;

        foreach (Node child in _graduatedGalleryRoot.GetChildren())
            child.QueueFree();

        int count = 0;
        const float p1CdSpacing = 2.6f;
        for (int i = 0; i < P1AndCdAssetSculptor.AllAssets.Length; i++)
        {
            var spec = P1AndCdAssetSculptor.AllAssets[i];
            int col = i % 9;
            int row = i / 9;
            var node = SpawnGraduatedP1CdNode(spec.Key, _graduatedGalleryRoot);
            if (node != null)
            {
                node.Position = new GVector3((col - 4) * p1CdSpacing, 0.0f, 3.5f + row * p1CdSpacing);
                count++;
            }
        }

        const float creatureSpacing = 3.2f;
        var allSpecies = FiveStageCreaturePipeline.AllTemplates;
        for (int i = 0; i < allSpecies.Length; i++)
        {
            int col = i % 8;
            int row = i / 8;
            var node = SpawnGraduatedStage5CreatureRigNode(allSpecies[i].Species, _graduatedGalleryRoot);
            if (node != null)
            {
                node.Position = new GVector3((col - 3.5f) * creatureSpacing, 0.0f, 12.0f + row * creatureSpacing);
                count++;
            }
        }

        _graduatedGalleryRoot.Visible = visible;
        return count;
    }

    /// <summary>Exports all 12 Dwarven relics, 25 P1/CD assets, and 16 Stage 5 creature rigs to Blockbench .bbmodel JSON files.</summary>
    public int ExportGraduatedAssetToBbmodel(string targetDir)
    {
        if (!Directory.Exists(targetDir))
            Directory.CreateDirectory(targetDir);

        int count = 0;
        foreach (var entry in DwarvenAssetCatalogRegistry.Entries)
        {
            ToolMicroVoxel[] voxels = entry.Builder();
            string outPath = Path.Combine(targetDir, $"{entry.Key}.bbmodel");
            BlockbenchModelExporter.SaveToFile(
                outPath,
                entry.Key,
                entry.DisplayName,
                voxels,
                entry.GripSocket,
                entry.SheathSocket,
                entry.PocketSocket);
            count++;
        }

        count += P1AndCdAssetSculptor.ExportAllBbmodels(Path.Combine(targetDir, "p1cd"));

        string creatureDir = Path.Combine(targetDir, "creatures");
        Directory.CreateDirectory(creatureDir);
        lock (_graduatedStudioLock)
        {
            InitializeGraduatedCatalogCachesIfNeeded();
            for (int i = 0; i < _graduatedStage5Specimens!.Length; i++)
            {
                var specimen = _graduatedStage5Specimens[i];
                var voxels = _graduatedStage5VoxelCache![i];
                string bbPath = Path.Combine(creatureDir, $"{specimen.AssetId}.bbmodel");
                BlockbenchModelExporter.SaveToFile(
                    bbPath,
                    specimen.AssetId,
                    specimen.Species.ToString(),
                    voxels,
                    new("GripSocket", new System.Numerics.Vector3(0, 0.5f, 0), System.Numerics.Vector3.Zero),
                    new("SheathSocket", new System.Numerics.Vector3(0, 0.8f, 0), System.Numerics.Vector3.Zero),
                    new("PocketSocket", System.Numerics.Vector3.Zero, System.Numerics.Vector3.Zero));
                count++;
            }
        }
        return count;
    }

    /// <summary>Optional Command Chat handler for live AssetStudio inspection, P1/CD &amp; Stage 5 switching, and Blockbench export.</summary>
    public bool TryHandleGraduatedAssetStudioCommand(string verb, string[] parts)
    {
        if (verb == "/assetstudio")
        {
            if (parts.Length >= 2 && parts[1].Equals("p1cd", StringComparison.OrdinalIgnoreCase))
            {
                if (parts.Length >= 3)
                {
                    if (parts[2].Equals("next", StringComparison.OrdinalIgnoreCase)) CycleGraduatedP1CdAsset(1);
                    else if (parts[2].Equals("prev", StringComparison.OrdinalIgnoreCase)) CycleGraduatedP1CdAsset(-1);
                    else if (int.TryParse(parts[2], out int idx)) SelectGraduatedP1CdAsset(idx);
                    else SelectGraduatedP1CdAsset(parts[2]);
                }
                else
                {
                    SelectGraduatedCatalogKind(GraduatedStudioCatalogKind.P1AndCdModels);
                }

                var spec = P1AndCdAssetSculptor.AllAssets[_graduatedActiveP1CdIndex];
                TryQueryGraduatedP1CdAsset(_graduatedActiveP1CdIndex, out _, out var p1Voxels);
                _commandChat?.AddLogMessage(
                    $"[color=#80deea]⚒️ AssetStudio P1/CD ({_graduatedActiveP1CdIndex + 1}/{GraduatedP1CdAssetCount}):[/color] " +
                    $"[b][{spec.MilestoneTag}] {spec.DisplayName}[/b] (key={spec.Key}, voxels={p1Voxels.Length}, mat={spec.PrimaryMaterial})");
                return true;
            }

            if (parts.Length >= 2 && parts[1].Equals("creature", StringComparison.OrdinalIgnoreCase))
            {
                if (parts.Length >= 3)
                {
                    if (parts[2].Equals("next", StringComparison.OrdinalIgnoreCase)) CycleGraduatedStage5Creature(1);
                    else if (parts[2].Equals("prev", StringComparison.OrdinalIgnoreCase)) CycleGraduatedStage5Creature(-1);
                    else if (int.TryParse(parts[2], out int idx))
                        SelectGraduatedStage5Creature((Stage5QueueSpecies)(((idx % GraduatedStage5CreatureCount) + GraduatedStage5CreatureCount) % GraduatedStage5CreatureCount));
                    else
                        SelectGraduatedStage5Creature(parts[2]);
                }
                else
                {
                    SelectGraduatedCatalogKind(GraduatedStudioCatalogKind.Stage5Creatures);
                }

                var species = (Stage5QueueSpecies)_graduatedActiveStage5Index;
                if (TryQueryGraduatedStage5Creature(species, out var specimen, out var report))
                {
                    _commandChat?.AddLogMessage(
                        $"[color=#80deea]🐉 Stage 5 Creature Rig ({_graduatedActiveStage5Index + 1}/{GraduatedStage5CreatureCount}):[/color] " +
                        $"[b]{species}[/b] ({specimen.AssetId}) | Bones={report.BoneCount} (Distal={report.DistalDigitBoneCount}) " +
                        $"Tendons={report.TendonCount} Voxels={report.VoxelCount} Stride={report.LocomotionStrideMeters:F2}m Checklist={report.PassedChecklist}");
                }
                return true;
            }

            if (parts.Length >= 2 && parts[1].Equals("gallery", StringComparison.OrdinalIgnoreCase))
            {
                bool nextVisible = _graduatedGalleryRoot == null || !_graduatedGalleryRoot.Visible;
                int spawned = RebuildGraduatedFullCatalogGallery(nextVisible);
                _commandChat?.AddLogMessage(
                    $"[color=#80deea]🏛️ AssetStudio Gallery:[/color] {(nextVisible ? "Shown" : "Hidden")} ({spawned} live micro-voxel rigs: {GraduatedP1CdAssetCount} P1/CD + {GraduatedStage5CreatureCount} Stage 5).");
                return true;
            }

            if (parts.Length >= 2 && parts[1].Equals("dwarven", StringComparison.OrdinalIgnoreCase))
            {
                if (parts.Length >= 3 && parts[2].Equals("next", StringComparison.OrdinalIgnoreCase)) CycleGraduatedDwarvenAsset(1);
                else if (parts.Length >= 3 && parts[2].Equals("prev", StringComparison.OrdinalIgnoreCase)) CycleGraduatedDwarvenAsset(-1);
                else SelectGraduatedCatalogKind(GraduatedStudioCatalogKind.DwarvenRelics);
            }
            else if (parts.Length >= 2 && parts[1].Equals("next", StringComparison.OrdinalIgnoreCase))
            {
                if (_graduatedActiveCatalog == GraduatedStudioCatalogKind.P1AndCdModels) CycleGraduatedP1CdAsset(1);
                else if (_graduatedActiveCatalog == GraduatedStudioCatalogKind.Stage5Creatures) CycleGraduatedStage5Creature(1);
                else CycleGraduatedDwarvenAsset(1);
            }
            else if (parts.Length >= 2 && parts[1].Equals("prev", StringComparison.OrdinalIgnoreCase))
            {
                if (_graduatedActiveCatalog == GraduatedStudioCatalogKind.P1AndCdModels) CycleGraduatedP1CdAsset(-1);
                else if (_graduatedActiveCatalog == GraduatedStudioCatalogKind.Stage5Creatures) CycleGraduatedStage5Creature(-1);
                else CycleGraduatedDwarvenAsset(-1);
            }
            else if (parts.Length >= 2 && int.TryParse(parts[1], out int modeNum) && modeNum is >= 1 and <= 3)
            {
                SetGraduatedSplatViewMode((GraduatedSplatViewMode)modeNum);
            }

            var entry = DwarvenAssetCatalogRegistry.Entries[_graduatedActiveAssetIndex];
            var snap = _graduatedStudioSnapshot;
            _commandChat?.AddLogMessage(
                $"[color=#80deea]⚒️ AssetStudio ({_graduatedActiveCatalog} / {_graduatedSplatMode}):[/color] [b]{entry.DisplayName}[/b] " +
                $"({entry.MassKg:F2} kg, Sharp={entry.Sharpness:F2}) | P1/CD={GraduatedP1CdAssetCount} | Stage5={GraduatedStage5CreatureCount} | " +
                $"Underfoot Moist={snap.UnderfootMoisture01:F2} Turf={snap.UnderfootTurf01:F2} Gravel={snap.UnderfootGravel01:F2} " +
                $"DullMult={snap.StrikerDullingMultiplier:F2}x | Fluid={snap.HydrologyFluidDepth01:F2} | Scour={snap.HydrologyScourEvents}");
            return true;
        }

        if (verb == "/bbmodel")
        {
            string outDir = Path.Combine(ProjectSettings.GlobalizePath("res://"), "..", "..", "docs", "exports", "bbmodel");
            int exported = ExportGraduatedAssetToBbmodel(outDir);
            _commandChat?.AddLogMessage($"[color=#ffd54f]📦 Blockbench Export:[/color] Exported {exported} sculpted .bbmodel files (12 Dwarven + 25 P1/CD + 16 Stage 5 creatures) to {outDir}.");
            return true;
        }

        return false;
    }

    private void InitializeGraduatedCatalogCachesIfNeeded()
    {
        if (_graduatedP1CdSpecs != null && _graduatedStage5Specimens != null)
            return;
        InitializeGraduatedCatalogCaches();
    }

    private void InitializeGraduatedCatalogCaches()
    {
        var p1Specs = P1AndCdAssetSculptor.AllAssets;
        _graduatedP1CdSpecs = p1Specs;
        _graduatedP1CdVoxelCache = new ToolMicroVoxel[p1Specs.Length][];
        _graduatedP1CdMeshCache = new ArrayMesh?[p1Specs.Length];
        for (int i = 0; i < p1Specs.Length; i++)
        {
            _graduatedP1CdVoxelCache[i] = p1Specs[i].Builder();
        }

        var templates = FiveStageCreaturePipeline.AllTemplates;
        _graduatedStage5Specimens = new CreaturePipelineSpecimen[templates.Length];
        _graduatedStage5VoxelCache = new ToolMicroVoxel[templates.Length][];
        _graduatedStage5MeshCache = new ArrayMesh?[templates.Length];
        for (int i = 0; i < templates.Length; i++)
        {
            var specimen = FiveStageCreaturePipeline.BuildCompleteStage5Specimen(templates[i].Species, refinementPass: 2);
            _graduatedStage5Specimens[i] = specimen;
            _graduatedStage5VoxelCache[i] = specimen.Voxels.ToArray();
        }
    }

    private void RebuildGraduatedActiveAssetPresentation()
    {
        if (_graduatedAssetMeshInstance == null || _graduatedAssetSplatMultiMesh == null || _graduatedSplatTable == null)
            return;

        GraduatedStudioCatalogKind catalog;
        int assetIdx;
        int p1CdIdx;
        int stage5Idx;
        lock (_graduatedStudioLock)
        {
            InitializeGraduatedCatalogCachesIfNeeded();
            catalog = _graduatedActiveCatalog;
            assetIdx = _graduatedActiveAssetIndex;
            p1CdIdx = _graduatedActiveP1CdIndex;
            stage5Idx = _graduatedActiveStage5Index;
        }

        ToolMicroVoxel[] voxels;
        ArrayMesh? prebuiltMesh = null;
        if (catalog == GraduatedStudioCatalogKind.P1AndCdModels)
        {
            voxels = _graduatedP1CdVoxelCache![p1CdIdx];
            prebuiltMesh = BuildGraduatedP1CdMesh(p1CdIdx);
        }
        else if (catalog == GraduatedStudioCatalogKind.Stage5Creatures)
        {
            voxels = _graduatedStage5VoxelCache![stage5Idx];
            prebuiltMesh = BuildGraduatedStage5CreatureMesh((Stage5QueueSpecies)stage5Idx);
        }
        else
        {
            var entry = DwarvenAssetCatalogRegistry.Entries[assetIdx];
            voxels = entry.Builder();
        }

        PopulateMicroVoxelAndSplatDisplay(_graduatedAssetMeshInstance, _graduatedAssetSplatMultiMesh, voxels, prebuiltMesh);

        lock (_graduatedStudioLock)
        {
            _graduatedStudioSnapshot.ActiveAssetVoxelCount = voxels.Length;
        }

        // Micro-voxel socket & rig markers (Law IV compliant: zero SphereMesh/BoxMesh mockups)
        if (_graduatedSocketMarkersRoot != null)
        {
            foreach (Node child in _graduatedSocketMarkersRoot.GetChildren())
                child.QueueFree();

            if (catalog == GraduatedStudioCatalogKind.P1AndCdModels)
            {
                var spec = _graduatedP1CdSpecs![p1CdIdx];
                AddMicroVoxelSocketMarkerTo(_graduatedSocketMarkersRoot, "GripSocket", spec.GripPivotMeters, 0xFF00FF44);
                AddMicroVoxelSocketMarkerTo(_graduatedSocketMarkersRoot, "SheathSocket", spec.MountPivotMeters, 0xFFFFCC00);
                AddMicroVoxelSocketMarkerTo(_graduatedSocketMarkersRoot, "PocketSocket", spec.AnchorPivotMeters, 0xFF3399FF);
            }
            else if (catalog == GraduatedStudioCatalogKind.Stage5Creatures)
            {
                PopulateStage5RigMarkers(_graduatedSocketMarkersRoot, _graduatedStage5Specimens![stage5Idx]);
            }
            else
            {
                var entry = DwarvenAssetCatalogRegistry.Entries[assetIdx];
                AddMicroVoxelSocketMarkerTo(_graduatedSocketMarkersRoot, entry.GripSocket.Name, entry.GripSocket.PivotMeters, 0xFF00FF44);
                AddMicroVoxelSocketMarkerTo(_graduatedSocketMarkersRoot, entry.SheathSocket.Name, entry.SheathSocket.PivotMeters, 0xFFFFCC00);
                AddMicroVoxelSocketMarkerTo(_graduatedSocketMarkersRoot, entry.PocketSocket.Name, entry.PocketSocket.PivotMeters, 0xFF3399FF);
            }
        }

        ApplyGraduatedSplatVisibility();
    }

    private void RebuildGraduatedP1CdShowcasePresentation()
    {
        if (_graduatedP1CdMeshInstance == null || _graduatedP1CdSplatMultiMesh == null || _graduatedSplatTable == null)
            return;

        int p1CdIdx;
        P1AndCdAssetSculptor.AssetSpec spec;
        ToolMicroVoxel[] voxels;
        lock (_graduatedStudioLock)
        {
            InitializeGraduatedCatalogCachesIfNeeded();
            p1CdIdx = _graduatedActiveP1CdIndex;
            spec = _graduatedP1CdSpecs![p1CdIdx];
            voxels = _graduatedP1CdVoxelCache![p1CdIdx];
        }

        PopulateMicroVoxelAndSplatDisplay(_graduatedP1CdMeshInstance, _graduatedP1CdSplatMultiMesh, voxels, BuildGraduatedP1CdMesh(p1CdIdx));

        if (_graduatedP1CdSocketMarkersRoot != null)
        {
            foreach (Node child in _graduatedP1CdSocketMarkersRoot.GetChildren())
                child.QueueFree();

            AddMicroVoxelSocketMarkerTo(_graduatedP1CdSocketMarkersRoot, "GripSocket", spec.GripPivotMeters, 0xFF00FF44);
            AddMicroVoxelSocketMarkerTo(_graduatedP1CdSocketMarkersRoot, "SheathSocket", spec.MountPivotMeters, 0xFFFFCC00);
            AddMicroVoxelSocketMarkerTo(_graduatedP1CdSocketMarkersRoot, "PocketSocket", spec.AnchorPivotMeters, 0xFF3399FF);
        }

        ApplyGraduatedSplatVisibility();
    }

    private void RebuildGraduatedStage5CreaturePresentation()
    {
        if (_graduatedStage5MeshInstance == null || _graduatedStage5SplatMultiMesh == null || _graduatedSplatTable == null)
            return;

        int stage5Idx;
        CreaturePipelineSpecimen specimen;
        ToolMicroVoxel[] voxels;
        lock (_graduatedStudioLock)
        {
            InitializeGraduatedCatalogCachesIfNeeded();
            stage5Idx = _graduatedActiveStage5Index;
            specimen = _graduatedStage5Specimens![stage5Idx];
            voxels = _graduatedStage5VoxelCache![stage5Idx];
        }

        PopulateMicroVoxelAndSplatDisplay(
            _graduatedStage5MeshInstance,
            _graduatedStage5SplatMultiMesh,
            voxels,
            BuildGraduatedStage5CreatureMesh(specimen.Species));

        if (_graduatedStage5RigMarkersRoot != null)
        {
            foreach (Node child in _graduatedStage5RigMarkersRoot.GetChildren())
                child.QueueFree();

            PopulateStage5RigMarkers(_graduatedStage5RigMarkersRoot, specimen);
        }

        ApplyGraduatedSplatVisibility();
    }

    private void PopulateMicroVoxelAndSplatDisplay(
        MeshInstance3D meshInstance,
        MultiMeshInstance3D splatMultiMesh,
        ToolMicroVoxel[] voxels,
        ArrayMesh? prebuiltMesh)
    {
        meshInstance.Mesh = prebuiltMesh ?? VoxelToolMeshBuilder.BuildMesh(voxels);

        if (_graduatedSplatTable == null) return;
        _graduatedSplatTable.Clear();
        int splatCount = _graduatedSplatTable.GenerateFromVoxels(voxels, normalOffsetMm: 0.35f);

        if (splatCount > 0)
        {
            var mm = new MultiMesh
            {
                TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
                UseColors = true,
                UseCustomData = true,
                Mesh = new QuadMesh { Size = new Vector2(1.0f, 1.0f) },
                InstanceCount = splatCount
            };

            for (int i = 0; i < splatCount; i++)
            {
                ref readonly var pt = ref _graduatedSplatTable.GetPoint(i);
                var tangent = new GVector3(pt.Tangent.X, pt.Tangent.Y, pt.Tangent.Z);
                var bitangent = new GVector3(pt.Bitangent.X, pt.Bitangent.Y, pt.Bitangent.Z);
                var normal = new GVector3(pt.Normal.X, pt.Normal.Y, pt.Normal.Z);

                var basis = new Basis(
                    tangent * (pt.CovarianceScale.X * 2.20f),
                    bitangent * (pt.CovarianceScale.Y * 2.20f),
                    normal * (pt.CovarianceScale.Z * 1.25f));
                var origin = new GVector3(pt.Position.X, pt.Position.Y, pt.Position.Z);
                mm.SetInstanceTransform(i, new Transform3D(basis, origin));

                mm.SetInstanceColor(i, new GColor(
                    Math.Clamp(pt.ShDcRgb.X / GaussianSplatAnchorTable.SphericalHarmonicsY00, 0f, 1f),
                    Math.Clamp(pt.ShDcRgb.Y / GaussianSplatAnchorTable.SphericalHarmonicsY00, 0f, 1f),
                    Math.Clamp(pt.ShDcRgb.Z / GaussianSplatAnchorTable.SphericalHarmonicsY00, 0f, 1f),
                    pt.Opacity));

                mm.SetInstanceCustomData(i, new GColor(
                    pt.ShAnisotropicSheen.X,
                    pt.ShAnisotropicSheen.Y,
                    pt.ShAnisotropicSheen.Z,
                    pt.Metallic));
            }
            splatMultiMesh.Multimesh = mm;
        }
        else
        {
            splatMultiMesh.Multimesh = null;
        }
    }

    private void PopulateStage5RigMarkers(Node3D root, CreaturePipelineSpecimen specimen)
    {
        var boneWorldPositions = new Dictionary<int, SVector3>(specimen.Bones.Length);
        for (int i = 0; i < specimen.Bones.Length; i++)
        {
            ref readonly var b = ref specimen.Bones[i];
            SVector3 pos = b.LocalOffset;
            if (b.ParentBoneId >= 0 && boneWorldPositions.TryGetValue(b.ParentBoneId, out var parentPos))
                pos += parentPos;
            boneWorldPositions[b.BoneId] = pos;

            bool isDistalDigit = b.BoneId >= 100;
            uint color = isDistalDigit ? 0xFF00E5FF : (b.HasVitalOrgan ? 0xFFFF5252 : 0xFFFFD54F);
            AddMicroVoxelSocketMarkerTo(root, $"Bone_{b.BoneId}", pos, color);
        }

        for (int i = 0; i < specimen.Sockets.Length; i++)
        {
            ref readonly var s = ref specimen.Sockets[i];
            SVector3 pos = s.LocalOffset;
            if (boneWorldPositions.TryGetValue(s.ParentBoneId, out var parentPos))
                pos += parentPos;
            AddMicroVoxelSocketMarkerTo(root, $"Socket_{s.Kind}_{s.SocketId}", pos, 0xFF00FF44);
        }
    }

    private static void AddMicroVoxelSocketMarkerTo(Node3D parent, string socketName, SVector3 pivotMeters, uint rgba)
    {
        ToolMicroVoxel[] markerVoxels =
        {
            new ToolMicroVoxel(SVector3.Zero, new SVector3(0.010f, 0.010f, 0.010f), rgba, MaterialId.MetalAdamantine)
        };
        var markerNode = new MeshInstance3D
        {
            Name = socketName,
            Position = new GVector3(pivotMeters.X, pivotMeters.Y, pivotMeters.Z),
            Mesh = VoxelToolMeshBuilder.BuildMesh(markerVoxels)
        };
        parent.AddChild(markerNode);
    }
}
