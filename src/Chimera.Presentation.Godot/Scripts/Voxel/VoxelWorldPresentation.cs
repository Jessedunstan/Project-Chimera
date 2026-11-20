using System;
using System.Collections.Generic;
using Godot;
using Chimera.Core.Ecology;
using Chimera.Core.Presentation;
using Chimera.Core.Voxels;
using Chimera.Core.Micro.Anatomy;
using Chimera.Core.Micro.Fantasy;
using Chimera.Staging.AssetStudio.SplattingAvatar;
using GColor = Godot.Color;

namespace Chimera.Presentation.Godot.Voxel;

/// <summary>
/// Root presentation manager for the voxel world.
/// Subscribes to the thread-safe <see cref="DoubleBufferedSnapshot{WorldRenderSnapshot}"/>,
/// consuming completed chunk meshes and pawn render states without blocking the simulation worker thread.
/// </summary>
public partial class VoxelWorldPresentation : Node3D
{
    private readonly Dictionary<ChunkCoord, VoxelChunkNode> _chunkNodes = new();
    private readonly Queue<VoxelChunkNode> _recycledNodes = new();
    private readonly Dictionary<ChunkCoord, ChunkMeshData> _pendingMeshUploads = new();
    private readonly List<ChunkCoord> _uploadOrder = new();
    private readonly Dictionary<ulong, Node3D> _pawnNodes = new();
    private readonly HashSet<ulong> _activePawnIds = new();
    private readonly List<ulong> _pawnIdsToRemove = new();
    private static readonly Dictionary<CreatureSpeciesId, Mesh> _speciesMeshCache = new();

    private static Mesh GetOrCreatePawnSpeciesMesh(CreatureSpeciesId speciesId)
    {
        if (_speciesMeshCache.TryGetValue(speciesId, out var existing))
            return existing;

        var voxels = CreatureMicroVoxelSculptor.BuildCreatureModel(speciesId);
        var mesh = VoxelToolMeshBuilder.BuildMesh(voxels);
        _speciesMeshCache[speciesId] = mesh;
        return mesh;
    }
    private ShaderMaterial _terrainMaterial = null!;
    private ShaderMaterial _fluidMaterial = null!;
    private Shader? _severedCapShader;
    private VoxelSliceCapRenderer? _sliceCapRenderer;
    private bool _hasRenderedAtLeastOnce;
    private ulong _lastRenderedMicroTick = ulong.MaxValue;

    /// <summary>Maximum chunk meshes uploaded to GPU scene graph per frame to prevent framerate hitching (Future-Proofing Invariant).</summary>
    public int MaxGpuUploadsPerFrame { get; set; } = 24;

    /// <summary>Number of pending chunk meshes waiting to be uploaded to GPU.</summary>
    public int PendingMeshUploadCount => _pendingMeshUploads.Count;

    /// <summary>Underlying voxel volume used for dynamic slice cap generation.</summary>
    public IVoxelVolume? VoxelWorldVolume { get; set; }

    /// <summary>Optional 3D Subterranean Fog of War engine for anti-cheat Z-slice cap occlusion.</summary>
    public SubterraneanFogOfWarEngine? FogOfWarEngine { get; set; }

    /// <summary>Number of recyclable mesh nodes currently sitting idle in the presentation pool.</summary>
    public int RecycledNodeCount => _recycledNodes.Count;

    /// <summary>Number of active chunk nodes currently rendering in the scene graph.</summary>
    public int ActiveChunkNodeCount => _chunkNodes.Count;

    public ShaderMaterial TerrainMaterial
    {
        get
        {
            EnsureMaterialLoaded();
            return _terrainMaterial;
        }
    }

    public ShaderMaterial FluidMaterial
    {
        get
        {
            EnsureMaterialLoaded();
            return _fluidMaterial;
        }
    }

    public DoubleBufferedSnapshot<WorldRenderSnapshot>? SnapshotBuffer { get; set; }

    public override void _Ready()
    {
        EnsureMaterialLoaded();

        // Load severed tissue cap shader
        _severedCapShader = ResourceLoader.Load<Shader>("res://Shaders/severed_tissue_cap.gdshader");
    }

    private void EnsureMaterialLoaded()
    {
        if (_terrainMaterial != null) return;

        var shader = GD.Load<Shader>("res://Shaders/voxel_terrain.gdshader");
        _terrainMaterial = new ShaderMaterial
        {
            Shader = shader
        };
        _terrainMaterial.SetShaderParameter("chromatic_adaptation", 0.0f);
        _terrainMaterial.SetShaderParameter("bioluminescence_boost", 2.0f);
        _terrainMaterial.SetShaderParameter("global_ambient_color", new GColor(0.2f, 0.25f, 0.35f, 1.0f));
        _terrainMaterial.SetShaderParameter("u_slice_y", 256.0f);
        _terrainMaterial.SetShaderParameter("u_slice_cap_darkness", 0.28f);
        _terrainMaterial.SetShaderParameter("u_focus_alpha", 0.0f);
        _terrainMaterial.SetShaderParameter("u_focus_radius", 12.0f);
        _terrainMaterial.SetShaderParameter("u_focus_height", 10.0f);

        var fluidShader = GD.Load<Shader>("res://Shaders/voxel_fluid.gdshader");
        _fluidMaterial = new ShaderMaterial
        {
            Shader = fluidShader
        };
        _fluidMaterial.SetShaderParameter("u_slice_y", 256.0f);
    }

    /// <summary>
    /// Sets the active Z-level slicing height in world units.
    /// Terrain voxels with Y &gt; sliceY are clipped instantly by the GPU spatial shader.
    /// </summary>
    public void SetSliceY(float sliceY, global::Godot.Vector3? centerPos = null)
    {
        EnsureMaterialLoaded();
        _terrainMaterial.SetShaderParameter("u_slice_y", sliceY);
        _fluidMaterial.SetShaderParameter("u_slice_y", sliceY);

        if (centerPos.HasValue)
        {
            UpdateSliceCap(sliceY, centerPos.Value);
        }
    }

    /// <summary>
    /// Renders authentic solid cap faces for cut solid voxels at the slice boundary (Game Mash standard).
    /// </summary>
    public void UpdateSliceCap(float sliceY, global::Godot.Vector3 centerPos)
    {
        EnsureMaterialLoaded();
        if (_sliceCapRenderer == null && _terrainMaterial != null)
        {
            _sliceCapRenderer = new VoxelSliceCapRenderer(this, _terrainMaterial);
        }

        if (VoxelWorldVolume != null)
        {
            _sliceCapRenderer?.UpdateCap(VoxelWorldVolume, sliceY, centerPos, FogOfWarEngine);
        }
    }

    /// <summary>
    /// Flags the slice cap mesh for an immediate rebuild (e.g., when voxels are mined, placed, or remeshed).
    /// </summary>
    public void InvalidateSliceCap()
    {
        _sliceCapRenderer?.MarkDirty();
    }

    /// <summary>
    /// Sets camera-to-target cutaway uniforms for dissolving front walls and roofs via 4x4 Bayer dithering.
    /// </summary>
    public void SetCutawayFocus(global::Godot.Vector3 focusPos, float alpha, float radius, float height, global::Godot.Vector3 cameraPos)
    {
        EnsureMaterialLoaded();
        _terrainMaterial.SetShaderParameter("u_focus_pos", focusPos);
        _terrainMaterial.SetShaderParameter("u_focus_alpha", alpha);
        _terrainMaterial.SetShaderParameter("u_focus_radius", radius);
        _terrainMaterial.SetShaderParameter("u_focus_height", height);
        _terrainMaterial.SetShaderParameter("u_camera_pos", cameraPos);
    }

    public override void _Process(double delta)
    {
        // 1. Process queued throttled GPU mesh uploads (MaxGpuUploadsPerFrame)
        ProcessQueuedMeshUploads();

        if (SnapshotBuffer == null)
        {
            return;
        }

        WorldRenderSnapshot snapshot = SnapshotBuffer.Current;
        if (snapshot == null || (_hasRenderedAtLeastOnce && snapshot.MicroTickIndex == _lastRenderedMicroTick))
        {
            return;
        }

        _hasRenderedAtLeastOnce = true;
        _lastRenderedMicroTick = snapshot.MicroTickIndex;

        // Apply dirty chunk mesh updates via frame-budgeted upload queue
        IReadOnlyList<ChunkMeshData> dirtyMeshes = snapshot.DirtyMeshes;
        if (dirtyMeshes != null && dirtyMeshes.Count > 0)
        {
            // If it's a small batch (player block edits, local cave-ins, breach seals), apply immediately!
            if (dirtyMeshes.Count <= 8)
            {
                for (int i = 0; i < dirtyMeshes.Count; i++)
                {
                    ApplyChunkMesh(dirtyMeshes[i]);
                }
            }
            else
            {
                for (int i = 0; i < dirtyMeshes.Count; i++)
                {
                    EnqueueMeshUpload(dirtyMeshes[i]);
                }
                // Trigger uploads for this frame within budget
                ProcessQueuedMeshUploads();
            }
        }

        // Render active creatures and pawns
        IReadOnlyList<PawnRenderState> pawns = snapshot.Pawns;
        if (pawns != null)
        {
            _activePawnIds.Clear();
            for (int i = 0; i < pawns.Count; i++)
            {
                var p = pawns[i];
                _activePawnIds.Add(p.EntityId);

                if (p.IsHumanoid)
                {
                    if (!_pawnNodes.TryGetValue(p.EntityId, out Node3D? node) || node is not HumanoidVoxelRigNode humanoidRig)
                    {
                        if (node != null)
                        {
                            node.QueueFree();
                            _pawnNodes.Remove(p.EntityId);
                        }
                        humanoidRig = new HumanoidVoxelRigNode
                        {
                            Name = $"Humanoid_{p.EntityId}"
                        };
                        AddChild(humanoidRig);
                        humanoidRig.ApplyRunicGraftAndAlchemy(
                            RunicAugmentationKind.DwarvenClockworkArm,
                            FantasySubstanceKind.CinderTincture,
                            0.82f);
                        _pawnNodes[p.EntityId] = humanoidRig;
                    }

                    humanoidRig.UpdateFromRenderState(in p);
                }
                else
                {
                    if (!_pawnNodes.TryGetValue(p.EntityId, out Node3D? node) || node is not MeshInstance3D pawnMesh)
                    {
                        if (node != null)
                        {
                            node.QueueFree();
                            _pawnNodes.Remove(p.EntityId);
                        }
                        pawnMesh = new MeshInstance3D
                        {
                            Name = $"Pawn_{p.EntityId}",
                            Mesh = GetOrCreatePawnSpeciesMesh((CreatureSpeciesId)p.SpeciesId)
                        };
                        AddChild(pawnMesh);
                        _pawnNodes[p.EntityId] = pawnMesh;
                    }

                    pawnMesh.Position = new global::Godot.Vector3(p.Position.X, p.Position.Y, p.Position.Z);
                    pawnMesh.Rotation = new global::Godot.Vector3(p.RotationEuler.X, p.RotationEuler.Y, p.RotationEuler.Z);
                    pawnMesh.Scale = new global::Godot.Vector3(p.Scale.X, p.Scale.Y, p.Scale.Z);

                    if (p.BioluminescenceIntensity > 0f)
                    {
                        if (pawnMesh.MaterialOverride is not StandardMaterial3D pMat)
                        {
                            pMat = VoxelToolMeshBuilder.CreateMaterial();
                            pawnMesh.MaterialOverride = pMat;
                        }
                        pMat.EmissionEnabled = true;
                        pMat.Emission = new global::Godot.Color(p.BaseColor.X, p.BaseColor.Y, p.BaseColor.Z);
                        pMat.EmissionEnergyMultiplier = p.BioluminescenceIntensity * 2.5f;
                    }
                    else if (pawnMesh.MaterialOverride is StandardMaterial3D pMat)
                    {
                        pMat.EmissionEnabled = false;
                    }
                }
            }

            // Remove despawned pawns
            _pawnIdsToRemove.Clear();
            foreach (var kvp in _pawnNodes)
            {
                if (!_activePawnIds.Contains(kvp.Key))
                {
                    _pawnIdsToRemove.Add(kvp.Key);
                }
            }

            for (int i = 0; i < _pawnIdsToRemove.Count; i++)
            {
                ulong id = _pawnIdsToRemove[i];
                if (_pawnNodes.Remove(id, out var node))
                {
                    node.QueueFree();
                }
            }

            // Clear prior frame IK targets on humanoid rigs
            foreach (var node in _pawnNodes.Values)
            {
                if (node is HumanoidVoxelRigNode rig)
                {
                    rig.ClearIkTargets();
                }
            }

            // Apply procedural contact combat IK targets
            if (snapshot.CombatIkTargets != null && snapshot.CombatIkTargets.Count > 0)
            {
                for (int i = 0; i < snapshot.CombatIkTargets.Count; i++)
                {
                    var ik = snapshot.CombatIkTargets[i];
                    if (_pawnNodes.TryGetValue(ik.AttackerEntityId, out var attackerNode) &&
                        attackerNode is HumanoidVoxelRigNode attackerRig &&
                        _pawnNodes.TryGetValue(ik.TargetEntityId, out var targetNode) &&
                        targetNode is HumanoidVoxelRigNode targetRig)
                    {
                        var socketPos = targetRig.GetSocketPosition(ik.TargetSocket);
                        if (ik.Effector == ProceduralIkEffectorType.Jaw)
                        {
                            attackerRig.SetJawBiteContactIk(socketPos, bitePhase: 0.5f, ik.Weight);
                        }
                        else
                        {
                            attackerRig.SetHandContactIk(ik.Effector, socketPos, ik.Weight);
                        }
                    }
                }
            }

            // Process dynamic dismemberment events (DfWoundOutcome.SeveredLimb)
            if (snapshot.SeveredLimbs != null && snapshot.SeveredLimbs.Count > 0)
            {
                for (int i = 0; i < snapshot.SeveredLimbs.Count; i++)
                {
                    var limbEvt = snapshot.SeveredLimbs[i];
                    if (_pawnNodes.TryGetValue(limbEvt.VictimEntityId, out var victimNode) &&
                        victimNode is HumanoidVoxelRigNode victimRig)
                    {
                        if (victimRig.TrySeverLimb(limbEvt.PartId, out var detachedPos, out var detachedExtents, out var limbColor))
                        {
                            if (_severedCapShader != null)
                            {
                                var flyingLimb = new SeveredVoxelLimbNode();
                                flyingLimb.Initialize(
                                    limbEvt.VictimEntityId,
                                    limbEvt.PartId,
                                    detachedPos,
                                    new Vector3(limbEvt.LinearVelocity.X, limbEvt.LinearVelocity.Y, limbEvt.LinearVelocity.Z),
                                    new Vector3(limbEvt.AngularVelocity.X, limbEvt.AngularVelocity.Y, limbEvt.AngularVelocity.Z),
                                    detachedExtents,
                                    limbColor,
                                    _severedCapShader);
                                AddChild(flyingLimb);
                            }
                        }
                    }
                }
            }
        }

        // Environmental hazard & lighting feedback
        var env = snapshot.Environment;
        if (_terrainMaterial != null)
        {
            // If lethal crushing rain is active, darken ambient and increase rain tint
            if (env.LethalCrushingRainActive)
            {
                _terrainMaterial.SetShaderParameter("global_ambient_color", new GColor(0.08f, 0.10f, 0.15f, 1.0f));
            }
            else
            {
                float rainFactor = Math.Clamp(env.RainIntensity, 0.0f, 1.0f);
                var ambient = new GColor(0.2f - (rainFactor * 0.08f), 0.25f - (rainFactor * 0.08f), 0.35f - (rainFactor * 0.1f), 1.0f);
                _terrainMaterial.SetShaderParameter("global_ambient_color", ambient);
            }
        }

        _lastRenderedMicroTick = snapshot.MicroTickIndex;
    }

    private VoxelChunkNode GetOrCreateChunkNode(ChunkCoord coord)
    {
        if (_chunkNodes.TryGetValue(coord, out VoxelChunkNode? chunkNode))
        {
            return chunkNode;
        }

        if (_recycledNodes.Count > 0)
        {
            chunkNode = _recycledNodes.Dequeue();
            chunkNode.Visible = true;
        }
        else
        {
            chunkNode = new VoxelChunkNode();
            AddChild(chunkNode);
        }

        chunkNode.Name = $"Chunk_{coord.X}_{coord.Y}_{coord.Z}";
        _chunkNodes[coord] = chunkNode;
        return chunkNode;
    }

    /// <summary>
    /// Displays an in-world 3D billboard speech bubble above the specified pawn entity.
    /// Follows Law I (Pure presentation consumption) and Law VIII (Tactile social feedback).
    /// </summary>
    public void DisplaySpeechBubble(ulong entityId, string text, string tone = "Normal", float duration = 4.0f)
    {
        if (!_pawnNodes.TryGetValue(entityId, out var pawnNode) || pawnNode == null)
        {
            return;
        }

        // Clean up any existing bubble on this pawn to avoid overlapping text
        for (int i = pawnNode.GetChildCount() - 1; i >= 0; i--)
        {
            if (pawnNode.GetChild(i) is UI.SocialSpeechBubbleNode3D oldBubble)
            {
                oldBubble.QueueFree();
            }
        }

        var bubble = new UI.SocialSpeechBubbleNode3D();
        bubble.Setup(text, tone, duration);
        pawnNode.AddChild(bubble);
    }

    /// <summary>
    /// Enqueues a chunk mesh into the throttled upload queue, avoiding duplicate uploads for the same chunk.
    /// Always stores the latest remeshed data for the coordinate.
    /// </summary>
    public void EnqueueMeshUpload(ChunkMeshData meshData)
    {
        if (!_pendingMeshUploads.ContainsKey(meshData.Coord))
        {
            _uploadOrder.Add(meshData.Coord);
        }
        _pendingMeshUploads[meshData.Coord] = meshData;
    }

    /// <summary>
    /// Processes up to <see cref="MaxGpuUploadsPerFrame"/> chunk mesh uploads to the GPU scene graph.
    /// Prevents GPU upload bottlenecks and frame hitching when streaming large volumes of terrain.
    /// </summary>
    public void ProcessQueuedMeshUploads()
    {
        if (_uploadOrder.Count == 0) return;

        EnsureMaterialLoaded();
        int uploadsThisFrame = 0;
        while (_uploadOrder.Count > 0 && uploadsThisFrame < MaxGpuUploadsPerFrame)
        {
            ChunkCoord coord = _uploadOrder[0];
            _uploadOrder.RemoveAt(0);

            if (_pendingMeshUploads.Remove(coord, out ChunkMeshData? meshData))
            {
                var chunkNode = GetOrCreateChunkNode(coord);
                chunkNode.UpdateMesh(meshData, _terrainMaterial, _fluidMaterial);
                uploadsThisFrame++;
            }
        }

        if (uploadsThisFrame > 0)
        {
            InvalidateSliceCap();
        }
    }

    /// <summary>
    /// Explicitly updates or adds a mesh directly from the main thread (e.g. at startup or immediate player edits),
    /// optionally overriding the terrain shader material (e.g. for custom Fog of War 3D texture shaders).
    /// </summary>
    public void ApplyChunkMesh(ChunkMeshData meshData, Material? customTerrainMaterial = null)
    {
        EnsureMaterialLoaded();
        _pendingMeshUploads.Remove(meshData.Coord);
        _uploadOrder.Remove(meshData.Coord);
        var chunkNode = GetOrCreateChunkNode(meshData.Coord);
        chunkNode.UpdateMesh(meshData, customTerrainMaterial ?? _terrainMaterial, _fluidMaterial);
        InvalidateSliceCap();
    }

    /// <summary>
    /// Removes and recycles the visual GPU mesh node for an unloaded chunk into the node pool.
    /// </summary>
    public void UnloadChunkMesh(ChunkCoord coord)
    {
        _pendingMeshUploads.Remove(coord);
        _uploadOrder.Remove(coord);
        if (_chunkNodes.TryGetValue(coord, out VoxelChunkNode? node))
        {
            _chunkNodes.Remove(coord);
            if (node != null && IsInstanceValid(node))
            {
                node.Visible = false;
                node.MeshInstance.Mesh = null;
                node.FluidMeshInstance.Mesh = null;
                node.CollisionShape.Shape = null;
                _recycledNodes.Enqueue(node);
                InvalidateSliceCap();
            }
        }
    }

    public override void _ExitTree()
    {
        _pendingMeshUploads.Clear();
        _uploadOrder.Clear();
        while (_recycledNodes.Count > 0)
        {
            var node = _recycledNodes.Dequeue();
            if (node != null && IsInstanceValid(node))
            {
                node.QueueFree();
            }
        }
        foreach (var node in _chunkNodes.Values)
        {
            if (node != null && IsInstanceValid(node))
            {
                node.QueueFree();
            }
        }
        _chunkNodes.Clear();
    }
}
