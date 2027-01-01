using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using Godot;
using Chimera.Core.Physics;
using Chimera.Core.Voxels;
using Chimera.Presentation.Godot.Camera;
using Chimera.Presentation.Godot.Voxel;
using GColor = Godot.Color;
using GVector2 = Godot.Vector2;
using GVector3 = Godot.Vector3;
using SVector2 = System.Numerics.Vector2;
using SVector3 = System.Numerics.Vector3;
using SVector4 = System.Numerics.Vector4;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// MacroChunk batching, merging, upload, visibility, shadow culling, and disposal helpers for overworld streaming.
/// </summary>
public partial class MainWorld
{
    private void SyncMacroChunkTransitionsOnCenterMove()
    {
        if (_streamingCenterChunkX == _macroLastCenterX && _streamingCenterChunkZ == _macroLastCenterZ)
        {
            return;
        }

        _macroLastCenterX = _streamingCenterChunkX;
        _macroLastCenterZ = _streamingCenterChunkZ;

        // 1. Near -> Distant: any presentation node outside 32m transitions into a distant macro-chunk
        _presentationScanScratch.Clear();
        foreach (ChunkCoord coord in _knownPresentationNodes)
        {
            if (!IsNearChunk(coord))
            {
                _presentationScanScratch.Add(coord);
            }
        }

        bool requestedRemesh = false;
        for (int i = 0; i < _presentationScanScratch.Count; i++)
        {
            ChunkCoord coord = _presentationScanScratch[i];
            if (_cachedChunkMeshes.ContainsKey(coord))
            {
                AssignChunkToMacro(coord);
            }
            else if (_macroCaptureRequested.Add(coord))
            {
                _voxelWorld?.MarkChunkDirty(coord);
                requestedRemesh = true;
            }
        }
        _presentationScanScratch.Clear();

        if (requestedRemesh)
        {
            RequestRemesh(RemeshWriter.ChunkStreaming);
        }

        // 2. Distant -> Near: any macro-chunk member now within 32m queues for promotion to VoxelChunkNode
        _distantScanScratch.Clear();
        foreach (ChunkCoord coord in _chunkToMacro.Keys)
        {
            if (IsNearChunk(coord) && _promoteToNearSet.Add(coord))
            {
                _distantScanScratch.Add(coord);
            }
        }
        for (int i = 0; i < _distantScanScratch.Count; i++)
        {
            _promoteToNearQueue.Enqueue(_distantScanScratch[i]);
        }
        _distantScanScratch.Clear();
    }

    private void PumpNearPromotions()
    {
        if (_promoteToNearQueue.Count == 0)
        {
            return;
        }

        int promoted = 0;
        bool requestedRemesh = false;
        while (_promoteToNearQueue.Count > 0 && promoted < NearPromoteBudgetPerFrame)
        {
            ChunkCoord coord = _promoteToNearQueue.Dequeue();
            _promoteToNearSet.Remove(coord);

            if (!IsNearChunk(coord))
            {
                continue;
            }

            if (_voxelPresentation.HasChunkNode(coord))
            {
                _knownPresentationNodes.Add(coord);
                RemoveChunkFromMacro(coord);
                continue;
            }

            if (_cachedChunkMeshes.TryGetValue(coord, out CachedChunkMesh? cached) && (cached.SolidVertexCount > 0 || cached.FluidVertexCount > 0))
            {
                ChunkMeshData meshData = ChunkMeshDataPool.Shared.Rent(coord);
                if (cached.TryCopyTo(meshData))
                {
                    _voxelPresentation.ApplyChunkMesh(meshData);
                    _knownPresentationNodes.Add(coord);
                    RemoveChunkFromMacro(coord);
                    promoted++;
                }
                else
                {
                    meshData.ReturnToPool();
                    if (_macroCaptureRequested.Add(coord))
                    {
                        _voxelWorld?.MarkChunkDirty(coord);
                        requestedRemesh = true;
                    }
                }
            }
            else
            {
                RemoveChunkFromMacro(coord);
            }
        }

        if (requestedRemesh)
        {
            RequestRemesh(RemeshWriter.ChunkStreaming);
        }
    }

    private void RetireChunkFromMacroSystem(ChunkCoord coord)
    {
        _macroCaptureRequested.Remove(coord);
        _promoteToNearSet.Remove(coord);
        if (_cachedChunkMeshes.Remove(coord, out CachedChunkMesh? oldCached))
        {
            _retiredCachedChunksPendingRecycle.Add(oldCached);
        }
        RemoveChunkFromMacro(coord);
    }

    private void AssignChunkToMacro(ChunkCoord coord)
    {
        if (_chunkToMacro.ContainsKey(coord))
        {
            // Already belongs to its macro-chunk: mark dirty so updated geometry re-merges
            MacroChunkKey existingKey = MacroChunkKey.FromChunk(coord);
            if (_macroChunks.TryGetValue(existingKey, out MacroChunkState? existingState))
            {
                MarkMacroDirty(existingState);
            }
            return;
        }

        MacroChunkKey key = MacroChunkKey.FromChunk(coord);
        if (!_macroChunks.TryGetValue(key, out MacroChunkState? state))
        {
            if (_macroChunkStatePool.Count > 0)
            {
                state = _macroChunkStatePool.Pop();
                state.Reset(key);
            }
            else
            {
                state = new MacroChunkState { Key = key };
            }
            _macroChunks[key] = state;
        }

        state.Members.Add(coord);
        _chunkToMacro[coord] = key;
        MarkMacroDirty(state);
    }

    private void RemoveChunkFromMacro(ChunkCoord coord)
    {
        if (!_chunkToMacro.Remove(coord, out MacroChunkKey key))
        {
            return;
        }
        if (!_macroChunks.TryGetValue(key, out MacroChunkState? state))
        {
            return;
        }

        for (int i = state.Members.Count - 1; i >= 0; i--)
        {
            if (state.Members[i].Equals(coord))
            {
                int last = state.Members.Count - 1;
                state.Members[i] = state.Members[last];
                state.Members.RemoveAt(last);
                break;
            }
        }

        if (state.Members.Count == 0)
        {
            RecycleMacroChunkRids(state);
            _macroChunks.Remove(key);
            state.Reset(default);
            _macroChunkStatePool.Push(state);
        }
        else
        {
            MarkMacroDirty(state);
        }
    }

    private void MarkMacroDirty(MacroChunkState state)
    {
        state.Version++;
        state.IsDirty = true;
        if (!state.IsQueued)
        {
            state.IsQueued = true;
            _dirtyMacroList.Add(state.Key);
        }
    }

    private void PumpMacroChunkMergePipeline()
    {
        if (_macroDisposed)
        {
            return;
        }

        if (_macroMergeReady)
        {
            _macroUploadWatch.Restart();
            while (_macroConsumeIndex < _macroActiveBatchCount)
            {
                MacroMergeSlot slot = _macroMergeSlots[_macroConsumeIndex++];
                UploadMergedMacroSlot(slot);
                if (_macroUploadWatch.Elapsed.TotalMilliseconds >= MacroUploadBudgetMs)
                {
                    break;
                }
            }

            if (_macroConsumeIndex >= _macroActiveBatchCount)
            {
                _macroConsumeIndex = 0;
                _macroActiveBatchCount = 0;
                _macroMergeReady = false;
                _macroMergeInFlight = false;
            }
        }

        DrainRetiredCachedChunks();

        if (!_macroMergeInFlight && _dirtyMacroList.Count > 0)
        {
            DispatchNextMacroMergeBatch();
        }
    }

    private void DispatchNextMacroMergeBatch()
    {
        int batchCount = 0;
        while (batchCount < MacroMergeBatchCap && _dirtyMacroList.Count > 0)
        {
            int bestIdx = PickNearestDirtyMacroIndex();
            MacroChunkKey key = _dirtyMacroList[bestIdx];
            int lastIdx = _dirtyMacroList.Count - 1;
            _dirtyMacroList[bestIdx] = _dirtyMacroList[lastIdx];
            _dirtyMacroList.RemoveAt(lastIdx);

            if (!_macroChunks.TryGetValue(key, out MacroChunkState? state))
            {
                continue;
            }

            state.IsQueued = false;
            if (!state.IsDirty || state.Members.Count == 0)
            {
                continue;
            }

            MacroMergeSlot slot = _macroMergeSlots[batchCount];
            slot.Key = key;
            slot.TargetVersion = state.Version;
            slot.Ready = false;
            slot.Inputs.Clear();

            for (int i = 0; i < state.Members.Count; i++)
            {
                ChunkCoord coord = state.Members[i];
                if (_cachedChunkMeshes.TryGetValue(coord, out CachedChunkMesh? cached) && (cached.SolidVertexCount > 0 || cached.FluidVertexCount > 0))
                {
                    slot.Inputs.Add((coord, cached));
                }
            }

            if (slot.Inputs.Count == 0)
            {
                state.IsDirty = false;
                RecycleMacroChunkRids(state);
                continue;
            }

            batchCount++;
        }

        if (batchCount == 0)
        {
            return;
        }

        _macroActiveBatchCount = batchCount;
        _macroConsumeIndex = 0;
        _macroMergeReady = false;
        _macroMergeInFlight = true;
        _macroMergeWorkItem ??= new MacroMergeWorkItem(this);
        ThreadPool.UnsafeQueueUserWorkItem(_macroMergeWorkItem, preferLocal: false);
    }

    private int PickNearestDirtyMacroIndex()
    {
        int count = _dirtyMacroList.Count;
        if (count <= 1) return 0;

        int centerMx = _streamingCenterChunkX >> MacroShiftX;
        int centerMy = _streamingCenterChunkY >> MacroShiftY;
        int centerMz = _streamingCenterChunkZ >> MacroShiftZ;

        int bestIdx = 0;
        int bestDistSq = int.MaxValue;
        for (int i = 0; i < count; i++)
        {
            MacroChunkKey k = _dirtyMacroList[i];
            int dx = k.Mx - centerMx;
            int dy = k.My - centerMy;
            int dz = k.Mz - centerMz;
            int dSq = (dx * dx) + (dz * dz) + (dy * dy);
            if (dSq < bestDistSq)
            {
                bestDistSq = dSq;
                bestIdx = i;
            }
        }
        return bestIdx;
    }

    private void RunMacroMergeBatch()
    {
        try
        {
            int count = _macroActiveBatchCount;
            for (int s = 0; s < count; s++)
            {
                MergeSingleMacroSlot(_macroMergeSlots[s]);
            }
        }
        finally
        {
            _macroMergeReady = true;
        }
    }

    private static void MergeSingleMacroSlot(MacroMergeSlot slot)
    {
        int totalSolidV = 0;
        int totalSolidI = 0;
        int totalFluidV = 0;
        int totalFluidI = 0;

        int inputCount = slot.Inputs.Count;
        for (int i = 0; i < inputCount; i++)
        {
            CachedChunkMesh m = slot.Inputs[i].Mesh;
            if (m.SolidVertexCount > 0 && m.SolidIndexCount > 0)
            {
                totalSolidV += m.SolidVertexCount;
                totalSolidI += m.SolidIndexCount;
            }
            if (m.FluidVertexCount > 0 && m.FluidIndexCount > 0)
            {
                totalFluidV += m.FluidVertexCount;
                totalFluidI += m.FluidIndexCount;
            }
        }

        slot.EnsureSolidCapacity(totalSolidV, totalSolidI);
        slot.EnsureFluidCapacity(totalFluidV, totalFluidI);
        slot.UploadedCoords.Clear();

        int macroOriginX = slot.Key.Mx * 64;
        int macroOriginY = slot.Key.My * 32;
        int macroOriginZ = slot.Key.Mz * 64;

        int sVBase = 0;
        int sIBase = 0;
        int fVBase = 0;
        int fIBase = 0;

        for (int i = 0; i < inputCount; i++)
        {
            (ChunkCoord coord, CachedChunkMesh mesh) = slot.Inputs[i];
            slot.UploadedCoords.Add(coord);

            float offX = (coord.X * VoxelChunk.SizeX) - macroOriginX;
            float offY = (coord.Y * VoxelChunk.SizeY) - macroOriginY;
            float offZ = (coord.Z * VoxelChunk.SizeZ) - macroOriginZ;

            int vc = mesh.SolidVertexCount;
            int ic = mesh.SolidIndexCount;
            if (vc > 0 && ic > 0)
            {
                SVector3[] srcV = mesh.SolidVerts;
                GVector3[] dstV = slot.SolidVerts;
                for (int v = 0; v < vc; v++)
                {
                    SVector3 sv = srcV[v];
                    dstV[sVBase + v] = new GVector3(sv.X + offX, sv.Y + offY, sv.Z + offZ);
                }

                MemoryMarshal.Cast<SVector3, GVector3>(mesh.SolidNormals.AsSpan(0, vc)).CopyTo(slot.SolidNormals.AsSpan(sVBase, vc));
                MemoryMarshal.Cast<SVector4, GColor>(mesh.SolidColors.AsSpan(0, vc)).CopyTo(slot.SolidColors.AsSpan(sVBase, vc));
                MemoryMarshal.Cast<SVector2, GVector2>(mesh.SolidUVs.AsSpan(0, vc)).CopyTo(slot.SolidUVs.AsSpan(sVBase, vc));
                MemoryMarshal.Cast<SVector2, GVector2>(mesh.SolidUV2s.AsSpan(0, vc)).CopyTo(slot.SolidUV2s.AsSpan(sVBase, vc));

                int[] srcIdx = mesh.SolidIndices;
                int[] dstIdx = slot.SolidIndices;
                for (int idx = 0; idx < ic; idx++)
                {
                    dstIdx[sIBase + idx] = srcIdx[idx] + sVBase;
                }

                sVBase += vc;
                sIBase += ic;
            }

            int fvc = mesh.FluidVertexCount;
            int fic = mesh.FluidIndexCount;
            if (fvc > 0 && fic > 0)
            {
                SVector3[] srcFV = mesh.FluidVerts;
                GVector3[] dstFV = slot.FluidVerts;
                for (int v = 0; v < fvc; v++)
                {
                    SVector3 fv = srcFV[v];
                    dstFV[fVBase + v] = new GVector3(fv.X + offX, fv.Y + offY, fv.Z + offZ);
                }

                MemoryMarshal.Cast<SVector3, GVector3>(mesh.FluidNormals.AsSpan(0, fvc)).CopyTo(slot.FluidNormals.AsSpan(fVBase, fvc));
                MemoryMarshal.Cast<SVector4, GColor>(mesh.FluidColors.AsSpan(0, fvc)).CopyTo(slot.FluidColors.AsSpan(fVBase, fvc));
                MemoryMarshal.Cast<SVector2, GVector2>(mesh.FluidUVs.AsSpan(0, fvc)).CopyTo(slot.FluidUVs.AsSpan(fVBase, fvc));

                int[] srcFIdx = mesh.FluidIndices;
                int[] dstFIdx = slot.FluidIndices;
                for (int idx = 0; idx < fic; idx++)
                {
                    dstFIdx[fIBase + idx] = srcFIdx[idx] + fVBase;
                }

                fVBase += fvc;
                fIBase += fic;
            }
        }

        slot.SolidVertCount = sVBase;
        slot.SolidIndexCount = sIBase;
        slot.FluidVertCount = fVBase;
        slot.FluidIndexCount = fIBase;
        slot.Inputs.Clear();
        slot.Ready = true;
    }

    private void UploadMergedMacroSlot(MacroMergeSlot slot)
    {
        if (!slot.Ready)
        {
            return;
        }
        slot.Ready = false;

        if (!_macroChunks.TryGetValue(slot.Key, out MacroChunkState? state))
        {
            slot.UploadedCoords.Clear();
            return;
        }

        if (state.Version != slot.TargetVersion)
        {
            // A chunk in this macro region changed while the background worker was merging: re-queue.
            if (state.Members.Count > 0 && !state.IsQueued)
            {
                state.IsDirty = true;
                state.IsQueued = true;
                _dirtyMacroList.Add(state.Key);
            }
            slot.UploadedCoords.Clear();
            return;
        }

        Rid scenario = GetWorld3D()?.Scenario ?? default;
        if (!scenario.IsValid)
        {
            slot.UploadedCoords.Clear();
            return;
        }

        Transform3D xform = new(Basis.Identity, new Vector3(slot.Key.Mx * 64f, slot.Key.My * 32f, slot.Key.Mz * 64f));
        bool visibleNow = ComputeMacroVisibilityForKey(slot.Key);
        bool castShadow = ComputeMacroShadowCastingForKey(slot.Key);
        var shadowSetting = castShadow ? RenderingServer.ShadowCastingSetting.On : RenderingServer.ShadowCastingSetting.Off;

        if (slot.SolidVertCount > 0 && slot.SolidIndexCount > 0)
        {
            if (!state.SolidInstanceRid.IsValid || !state.SolidMeshRid.IsValid)
            {
                (state.SolidMeshRid, state.SolidInstanceRid) = AcquireMacroRidPair(scenario);
            }

            RenderingServer.MeshClear(state.SolidMeshRid);
            using (Variant vVert = Variant.CreateFrom(slot.SolidVerts.AsSpan(0, slot.SolidVertCount)))
                s_macroSolidArrays[(int)Mesh.ArrayType.Vertex] = vVert;
            using (Variant vNorm = Variant.CreateFrom(slot.SolidNormals.AsSpan(0, slot.SolidVertCount)))
                s_macroSolidArrays[(int)Mesh.ArrayType.Normal] = vNorm;
            using (Variant vCol = Variant.CreateFrom(slot.SolidColors.AsSpan(0, slot.SolidVertCount)))
                s_macroSolidArrays[(int)Mesh.ArrayType.Color] = vCol;
            using (Variant vUv = Variant.CreateFrom(slot.SolidUVs.AsSpan(0, slot.SolidVertCount)))
                s_macroSolidArrays[(int)Mesh.ArrayType.TexUV] = vUv;
            using (Variant vUv2 = Variant.CreateFrom(slot.SolidUV2s.AsSpan(0, slot.SolidVertCount)))
                s_macroSolidArrays[(int)Mesh.ArrayType.TexUV2] = vUv2;
            using (Variant vIdx = Variant.CreateFrom(slot.SolidIndices.AsSpan(0, slot.SolidIndexCount)))
                s_macroSolidArrays[(int)Mesh.ArrayType.Index] = vIdx;

            RenderingServer.MeshAddSurfaceFromArrays(
                state.SolidMeshRid,
                RenderingServer.PrimitiveType.Triangles,
                s_macroSolidArrays,
                s_emptyMacroBlendShapes,
                s_emptyMacroLods);
            ClearMacroArraySlots(s_macroSolidArrays);

            RenderingServer.InstanceSetScenario(state.SolidInstanceRid, scenario);
            RenderingServer.InstanceSetBase(state.SolidInstanceRid, state.SolidMeshRid);
            RenderingServer.InstanceSetTransform(state.SolidInstanceRid, xform);
            RenderingServer.InstanceGeometrySetCastShadowsSetting(state.SolidInstanceRid, shadowSetting);
            RenderingServer.InstanceGeometrySetMaterialOverride(state.SolidInstanceRid, _voxelPresentation.TerrainMaterial.GetRid());
            RenderingServer.InstanceSetVisible(state.SolidInstanceRid, visibleNow);
            state.HasSolid = true;
            state.SolidCastsShadow = castShadow;
        }
        else
        {
            state.HasSolid = false;
            if (state.SolidInstanceRid.IsValid)
            {
                RenderingServer.InstanceSetVisible(state.SolidInstanceRid, false);
                RenderingServer.InstanceSetBase(state.SolidInstanceRid, default);
            }
            if (state.SolidMeshRid.IsValid)
            {
                RenderingServer.MeshClear(state.SolidMeshRid);
            }
        }

        if (slot.FluidVertCount > 0 && slot.FluidIndexCount > 0)
        {
            if (!state.FluidInstanceRid.IsValid || !state.FluidMeshRid.IsValid)
            {
                (state.FluidMeshRid, state.FluidInstanceRid) = AcquireMacroRidPair(scenario);
            }

            RenderingServer.MeshClear(state.FluidMeshRid);
            using (Variant vFVert = Variant.CreateFrom(slot.FluidVerts.AsSpan(0, slot.FluidVertCount)))
                s_macroFluidArrays[(int)Mesh.ArrayType.Vertex] = vFVert;
            using (Variant vFNorm = Variant.CreateFrom(slot.FluidNormals.AsSpan(0, slot.FluidVertCount)))
                s_macroFluidArrays[(int)Mesh.ArrayType.Normal] = vFNorm;
            using (Variant vFCol = Variant.CreateFrom(slot.FluidColors.AsSpan(0, slot.FluidVertCount)))
                s_macroFluidArrays[(int)Mesh.ArrayType.Color] = vFCol;
            using (Variant vFUv = Variant.CreateFrom(slot.FluidUVs.AsSpan(0, slot.FluidVertCount)))
                s_macroFluidArrays[(int)Mesh.ArrayType.TexUV] = vFUv;
            using (Variant vFIdx = Variant.CreateFrom(slot.FluidIndices.AsSpan(0, slot.FluidIndexCount)))
                s_macroFluidArrays[(int)Mesh.ArrayType.Index] = vFIdx;

            RenderingServer.MeshAddSurfaceFromArrays(
                state.FluidMeshRid,
                RenderingServer.PrimitiveType.Triangles,
                s_macroFluidArrays,
                s_emptyMacroBlendShapes,
                s_emptyMacroLods);
            ClearMacroArraySlots(s_macroFluidArrays);

            RenderingServer.InstanceSetScenario(state.FluidInstanceRid, scenario);
            RenderingServer.InstanceSetBase(state.FluidInstanceRid, state.FluidMeshRid);
            RenderingServer.InstanceSetTransform(state.FluidInstanceRid, xform);
            RenderingServer.InstanceGeometrySetCastShadowsSetting(state.FluidInstanceRid, shadowSetting);
            RenderingServer.InstanceGeometrySetMaterialOverride(state.FluidInstanceRid, _voxelPresentation.FluidMaterial.GetRid());
            RenderingServer.InstanceSetVisible(state.FluidInstanceRid, visibleNow);
            state.HasFluid = true;
            state.FluidCastsShadow = castShadow;
        }
        else
        {
            state.HasFluid = false;
            if (state.FluidInstanceRid.IsValid)
            {
                RenderingServer.InstanceSetVisible(state.FluidInstanceRid, false);
                RenderingServer.InstanceSetBase(state.FluidInstanceRid, default);
            }
            if (state.FluidMeshRid.IsValid)
            {
                RenderingServer.MeshClear(state.FluidMeshRid);
            }
        }

        state.IsDirty = false;

        // Unload near VoxelChunkNodes for all distant constituent chunks ONLY AFTER the macro-chunk is uploaded (zero holes/flicker)
        for (int i = 0; i < slot.UploadedCoords.Count; i++)
        {
            ChunkCoord c = slot.UploadedCoords[i];
            if (!IsNearChunk(c))
            {
                _voxelPresentation.UnloadChunkMesh(c);
                _knownPresentationNodes.Remove(c);
            }
        }
        slot.UploadedCoords.Clear();
    }

    private (Rid MeshRid, Rid InstanceRid) AcquireMacroRidPair(Rid scenario)
    {
        if (_recycledMacroRidPairs.Count > 0)
        {
            var pair = _recycledMacroRidPairs.Pop();
            if (pair.MeshRid.IsValid && pair.InstanceRid.IsValid)
            {
                RenderingServer.InstanceSetScenario(pair.InstanceRid, scenario);
                return pair;
            }
            if (pair.InstanceRid.IsValid) RenderingServer.FreeRid(pair.InstanceRid);
            if (pair.MeshRid.IsValid) RenderingServer.FreeRid(pair.MeshRid);
        }

        Rid meshRid = RenderingServer.MeshCreate();
        Rid instanceRid = RenderingServer.InstanceCreate();
        RenderingServer.InstanceSetScenario(instanceRid, scenario);
        return (meshRid, instanceRid);
    }

    private void RecycleMacroChunkRids(MacroChunkState state)
    {
        state.HasSolid = false;
        state.HasFluid = false;
        if (state.SolidInstanceRid.IsValid && state.SolidMeshRid.IsValid)
        {
            RenderingServer.InstanceSetVisible(state.SolidInstanceRid, false);
            RenderingServer.InstanceSetBase(state.SolidInstanceRid, default);
            RenderingServer.MeshClear(state.SolidMeshRid);
            _recycledMacroRidPairs.Push((state.SolidMeshRid, state.SolidInstanceRid));
        }
        else
        {
            if (state.SolidInstanceRid.IsValid) RenderingServer.FreeRid(state.SolidInstanceRid);
            if (state.SolidMeshRid.IsValid) RenderingServer.FreeRid(state.SolidMeshRid);
        }
        state.SolidInstanceRid = default;
        state.SolidMeshRid = default;

        if (state.FluidInstanceRid.IsValid && state.FluidMeshRid.IsValid)
        {
            RenderingServer.InstanceSetVisible(state.FluidInstanceRid, false);
            RenderingServer.InstanceSetBase(state.FluidInstanceRid, default);
            RenderingServer.MeshClear(state.FluidMeshRid);
            _recycledMacroRidPairs.Push((state.FluidMeshRid, state.FluidInstanceRid));
        }
        else
        {
            if (state.FluidInstanceRid.IsValid) RenderingServer.FreeRid(state.FluidInstanceRid);
            if (state.FluidMeshRid.IsValid) RenderingServer.FreeRid(state.FluidMeshRid);
        }
        state.FluidInstanceRid = default;
        state.FluidMeshRid = default;
    }

    private bool ComputeMacroVisibilityForKey(MacroChunkKey key)
    {
        if (IsRadialHollowEarthActive) return false;
        float heroY = _snapshotBuffer?.Current?.HeroKinematicState.Position.Y
            ?? _cameraController?.HeroPosition.Y
            ?? 60.0f;
        if (heroY <= 10.0f)
        {
            int heroChunkY = (int)MathF.Floor(heroY / 16.0f);
            int minCy = key.My * 2;
            int maxCy = minCy + 1;
            return maxCy >= (heroChunkY - 3) && minCy <= (heroChunkY + 2);
        }
        return true;
    }

    private void UpdateMacroChunkVisibility()
    {
        if (_macroChunks.Count == 0)
        {
            return;
        }

        bool radialHidden = IsRadialHollowEarthActive;
        float heroY = _snapshotBuffer?.Current?.HeroKinematicState.Position.Y
            ?? _cameraController?.HeroPosition.Y
            ?? 60.0f;
        bool underground = !radialHidden && heroY <= 10.0f;
        int heroChunkY = underground ? (int)MathF.Floor(heroY / 16.0f) : int.MinValue;

        if (radialHidden == _lastMacroRadialHidden &&
            underground == _lastMacroUnderground &&
            (!underground || heroChunkY == _lastMacroHeroChunkY))
        {
            return;
        }

        _lastMacroRadialHidden = radialHidden;
        _lastMacroUnderground = underground;
        _lastMacroHeroChunkY = heroChunkY;

        foreach (var state in _macroChunks.Values)
        {
            bool vis = !radialHidden && (!underground || (((state.Key.My * 2) + 1) >= (heroChunkY - 3) && (state.Key.My * 2) <= (heroChunkY + 2)));
            if (state.SolidInstanceRid.IsValid)
            {
                RenderingServer.InstanceSetVisible(state.SolidInstanceRid, vis && state.HasSolid);
            }
            if (state.FluidInstanceRid.IsValid)
            {
                RenderingServer.InstanceSetVisible(state.FluidInstanceRid, vis && state.HasFluid);
            }
        }
    }

    private Vector3 GetMacroShadowReferencePosition()
    {
        Camera3D? cam = GetViewport()?.GetCamera3D();
        if (cam != null && IsInstanceValid(cam))
        {
            return cam.GlobalPosition;
        }
        if (_cameraController != null)
        {
            return _cameraController.Mode == CameraMode.CommanderOrbit
                ? _cameraController.CommanderTarget
                : _cameraController.HeroPosition;
        }
        return new Vector3(_streamingCenterChunkX * 16.0f, _streamingCenterChunkY * 16.0f, _streamingCenterChunkZ * 16.0f);
    }

    private bool ComputeMacroShadowCastingForKey(MacroChunkKey key)
    {
        if (_sunLight == null)
        {
            return true;
        }
        return ComputeMacroShadowCastingForKey(key, GetMacroShadowReferencePosition(), _sunLight.DirectionalShadowMaxDistance);
    }

    private static bool ComputeMacroShadowCastingForKey(MacroChunkKey key, Vector3 refPos, float shadowMaxDist)
    {
        float cx = (key.Mx * 64.0f) + 32.0f;
        float cy = (key.My * 32.0f) + 16.0f;
        float cz = (key.Mz * 64.0f) + 32.0f;
        float dx = cx - refPos.X;
        float dy = cy - refPos.Y;
        float dz = cz - refPos.Z;
        float limit = shadowMaxDist + MacroBoundingSphereRadius;
        return ((dx * dx) + (dy * dy) + (dz * dz)) <= (limit * limit);
    }

    private void UpdateMacroChunkShadowCulling()
    {
        if (_macroChunks.Count == 0)
        {
            return;
        }

        bool hasSun = _sunLight != null;
        float maxDist = hasSun ? _sunLight!.DirectionalShadowMaxDistance : 0.0f;
        Vector3 refPos = hasSun ? GetMacroShadowReferencePosition() : Vector3.Zero;

        bool sunChanged = hasSun != _lastMacroHasSunLight;
        bool distChanged = hasSun && MathF.Abs(maxDist - _lastMacroShadowMaxDist) > 0.5f;
        bool movedEnough = false;
        if (hasSun)
        {
            if (float.IsNaN(_lastMacroShadowRefPos.X))
            {
                movedEnough = true;
            }
            else
            {
                float dx = refPos.X - _lastMacroShadowRefPos.X;
                float dy = refPos.Y - _lastMacroShadowRefPos.Y;
                float dz = refPos.Z - _lastMacroShadowRefPos.Z;
                movedEnough = ((dx * dx) + (dy * dy) + (dz * dz)) >= MacroShadowUpdateMoveThresholdSq;
            }
        }

        if (!sunChanged && !distChanged && !movedEnough)
        {
            return;
        }

        _lastMacroHasSunLight = hasSun;
        _lastMacroShadowMaxDist = maxDist;
        _lastMacroShadowRefPos = refPos;

        foreach (var state in _macroChunks.Values)
        {
            bool cast = !hasSun || ComputeMacroShadowCastingForKey(state.Key, refPos, maxDist);
            var setting = cast ? RenderingServer.ShadowCastingSetting.On : RenderingServer.ShadowCastingSetting.Off;

            if (state.HasSolid && state.SolidInstanceRid.IsValid && state.SolidCastsShadow != cast)
            {
                state.SolidCastsShadow = cast;
                RenderingServer.InstanceGeometrySetCastShadowsSetting(state.SolidInstanceRid, setting);
            }
            if (state.HasFluid && state.FluidInstanceRid.IsValid && state.FluidCastsShadow != cast)
            {
                state.FluidCastsShadow = cast;
                RenderingServer.InstanceGeometrySetCastShadowsSetting(state.FluidInstanceRid, setting);
            }
        }
    }

    private void DisposeOverworldMacroChunks()
    {
        _macroDisposed = true;
        foreach (var state in _macroChunks.Values)
        {
            if (state.SolidInstanceRid.IsValid) RenderingServer.FreeRid(state.SolidInstanceRid);
            if (state.SolidMeshRid.IsValid) RenderingServer.FreeRid(state.SolidMeshRid);
            if (state.FluidInstanceRid.IsValid) RenderingServer.FreeRid(state.FluidInstanceRid);
            if (state.FluidMeshRid.IsValid) RenderingServer.FreeRid(state.FluidMeshRid);
        }
        _macroChunks.Clear();
        _macroChunkStatePool.Clear();
        _chunkToMacro.Clear();
        _dirtyMacroList.Clear();

        while (_recycledMacroRidPairs.Count > 0)
        {
            var (meshRid, instRid) = _recycledMacroRidPairs.Pop();
            if (instRid.IsValid) RenderingServer.FreeRid(instRid);
            if (meshRid.IsValid) RenderingServer.FreeRid(meshRid);
        }

        _cachedChunkMeshes.Clear();
        _cachedChunkPoolSmall.Clear();
        _cachedChunkPoolMedium.Clear();
        _cachedChunkPoolLarge.Clear();
        _retiredCachedChunksPendingRecycle.Clear();
    }
}
