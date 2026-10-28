using System;
using System.Collections.Generic;
using Godot;
using Chimera.Core.Presentation;
using Chimera.Core.Voxels;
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
    private readonly Dictionary<ulong, Node3D> _pawnNodes = new();
    private ShaderMaterial _terrainMaterial = null!;
    private ulong _lastRenderedMicroTick;

    public DoubleBufferedSnapshot<WorldRenderSnapshot>? SnapshotBuffer { get; set; }

    public override void _Ready()
    {
        // Load terrain shader
        var shader = GD.Load<Shader>("res://Shaders/voxel_terrain.gdshader");
        _terrainMaterial = new ShaderMaterial
        {
            Shader = shader
        };
        _terrainMaterial.SetShaderParameter("chromatic_adaptation", 0.0f);
        _terrainMaterial.SetShaderParameter("bioluminescence_boost", 2.0f);
        _terrainMaterial.SetShaderParameter("global_ambient_color", new GColor(0.2f, 0.25f, 0.35f, 1.0f));
    }

    public override void _Process(double delta)
    {
        if (SnapshotBuffer == null)
        {
            return;
        }

        WorldRenderSnapshot snapshot = SnapshotBuffer.Current;
        if (snapshot == null || snapshot.MicroTickIndex == _lastRenderedMicroTick)
        {
            return;
        }

        // Apply dirty chunk mesh updates
        IReadOnlyList<ChunkMeshData> dirtyMeshes = snapshot.DirtyMeshes;
        if (dirtyMeshes != null && dirtyMeshes.Count > 0)
        {
            for (int i = 0; i < dirtyMeshes.Count; i++)
            {
                ChunkMeshData meshData = dirtyMeshes[i];
                if (!_chunkNodes.TryGetValue(meshData.Coord, out VoxelChunkNode? chunkNode))
                {
                    chunkNode = new VoxelChunkNode();
                    chunkNode.Name = $"Chunk_{meshData.Coord.X}_{meshData.Coord.Y}_{meshData.Coord.Z}";
                    AddChild(chunkNode);
                    _chunkNodes[meshData.Coord] = chunkNode;
                }

                chunkNode.UpdateMesh(meshData, _terrainMaterial);
            }
        }

        // Render active creatures and pawns
        IReadOnlyList<PawnRenderState> pawns = snapshot.Pawns;
        if (pawns != null)
        {
            var activeIds = new HashSet<ulong>();
            for (int i = 0; i < pawns.Count; i++)
            {
                var p = pawns[i];
                activeIds.Add(p.EntityId);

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
                            Mesh = new CapsuleMesh { Radius = 0.35f, Height = 1.2f }
                        };
                        var mat = new StandardMaterial3D();
                        pawnMesh.MaterialOverride = mat;
                        AddChild(pawnMesh);
                        _pawnNodes[p.EntityId] = pawnMesh;
                    }

                    pawnMesh.Position = new global::Godot.Vector3(p.Position.X, p.Position.Y, p.Position.Z);
                    pawnMesh.Rotation = new global::Godot.Vector3(p.RotationEuler.X, p.RotationEuler.Y, p.RotationEuler.Z);
                    pawnMesh.Scale = new global::Godot.Vector3(p.Scale.X, p.Scale.Y, p.Scale.Z);

                    if (pawnMesh.MaterialOverride is StandardMaterial3D pMat)
                    {
                        pMat.AlbedoColor = new global::Godot.Color(p.BaseColor.X, p.BaseColor.Y, p.BaseColor.Z, p.BaseColor.W);
                        if (p.BioluminescenceIntensity > 0f)
                        {
                            pMat.EmissionEnabled = true;
                            pMat.Emission = new global::Godot.Color(p.BaseColor.X, p.BaseColor.Y, p.BaseColor.Z);
                            pMat.EmissionEnergyMultiplier = p.BioluminescenceIntensity * 2.5f;
                        }
                        else
                        {
                            pMat.EmissionEnabled = false;
                        }
                    }
                }
            }

            // Remove despawned pawns
            List<ulong>? toRemove = null;
            foreach (var kvp in _pawnNodes)
            {
                if (!activeIds.Contains(kvp.Key))
                {
                    toRemove ??= new List<ulong>();
                    toRemove.Add(kvp.Key);
                }
            }

            if (toRemove != null)
            {
                for (int i = 0; i < toRemove.Count; i++)
                {
                    ulong id = toRemove[i];
                    if (_pawnNodes.Remove(id, out var node))
                    {
                        node.QueueFree();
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

    /// <summary>
    /// Explicitly updates or adds a mesh directly from the main thread (e.g. at startup).
    /// </summary>
    public void ApplyChunkMesh(ChunkMeshData meshData)
    {
        if (!_chunkNodes.TryGetValue(meshData.Coord, out VoxelChunkNode? chunkNode))
        {
            chunkNode = new VoxelChunkNode();
            chunkNode.Name = $"Chunk_{meshData.Coord.X}_{meshData.Coord.Y}_{meshData.Coord.Z}";
            AddChild(chunkNode);
            _chunkNodes[meshData.Coord] = chunkNode;
        }

        chunkNode.UpdateMesh(meshData, _terrainMaterial);
    }
}
