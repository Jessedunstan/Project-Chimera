using System;
using System.Threading.Tasks;
using Chimera.Core.Common;
using Chimera.Core.HollowEarthRadial;
using Chimera.Core.Voxels;
using Godot;
using GColor = Godot.Color;
using GVector2 = Godot.Vector2;
using GVector3 = Godot.Vector3;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Understory cluster evaluation and volcanic cushion rosette helpers for Radial Hollow Earth.
/// </summary>
public partial class MainWorld
{
    private void EnsureUnderstoryEvalCapacity(int treeCount)
    {
        if (_understoryHasMound.Length >= treeCount) return;
        int cap = Math.Max(256, treeCount);
        _understoryHasMound = new bool[cap];
        _understoryMoundXf = new Transform3D[cap];
        _understoryMoundCol = new GColor[cap];
        _understoryCactiCount = new byte[cap];
        _understoryCactiXf = new Transform3D[cap * 3];
        _understoryMushCount = new byte[cap];
        _understoryMushXf = new Transform3D[cap * 4];
        _understoryMushCol = new GColor[cap];
        _understoryPodCount = new byte[cap];
        _understoryPodXf = new Transform3D[cap * 2];
        _understoryPodCol = new GColor[cap];
    }

    private static bool HasRadialVoxelGroundSupport(
        VoxelWorld? world,
        in HollowSphereConfig config,
        SVector3 surfacePos,
        SVector3 upDir)
    {
        if (world == null) return true;

        float upLenSq = upDir.LengthSquared();
        if (upLenSq < 1e-6f) return true;
        SVector3 up = upDir / MathF.Sqrt(upLenSq);

        // Check fluid above root
        SVector3 abovePos = surfacePos + (up * 0.35f);
        int wxA = (int)MathF.Floor(abovePos.X);
        int wyA = (int)MathF.Floor(abovePos.Y);
        int wzA = (int)MathF.Floor(abovePos.Z);
        ChunkCoord ccA = VoxelWorld.WorldToChunk(wxA, wyA, wzA, out int lxA, out int lyA, out int lzA);
        if (world.TryGetChunk(ccA, out VoxelChunk? chunkA) && chunkA.GetVoxel(lxA, lyA, lzA).IsFluid)
        {
            return false;
        }

        bool isShellSurface = SVector3.Distance(surfacePos, config.SphereCenter) >= config.InnerRadius - 100.0f;
        bool anyLoaded = false;
        bool hasNearRootSolid = false;

        for (float d = 0.05f; d <= 1.50f; d += 0.35f)
        {
            SVector3 probe = surfacePos - (up * d);
            int wx = (int)MathF.Floor(probe.X);
            int wy = (int)MathF.Floor(probe.Y);
            int wz = (int)MathF.Floor(probe.Z);
            ChunkCoord cc = VoxelWorld.WorldToChunk(wx, wy, wz, out int lx, out int ly, out int lz);
            if (!world.TryGetChunk(cc, out VoxelChunk? chunk)) continue;

            anyLoaded = true;
            Chimera.Core.Voxels.Voxel v = chunk.GetVoxel(lx, ly, lz);
            if (v.IsFluid) return false;

            if (d <= 0.75f)
            {
                if (v.IsSolid)
                {
                    hasNearRootSolid = true;
                }
                else if (isShellSurface)
                {
                    SVector3 voxCenter = new(wx + 0.5f, wy + 0.5f, wz + 0.5f);
                    if (HollowSphereGenerator.EvaluateSdf(voxCenter, in config) <= 0.0f)
                    {
                        return false;
                    }
                }
            }
            else if (!v.IsSolid)
            {
                return false;
            }
        }

        return !anyLoaded || hasNearRootSolid;
    }

    private void EvaluateRadialUnderstoryData(
        RadialFloraField floraField,
        in HollowSphereConfig cfgSnapshot,
        GVector3 sphereCenter,
        float innerR,
        VoxelWorld? world = null)
    {
        float waterTableR = innerR + RadialWaterSurfaceOffsetMeters;
        int treeCount = floraField.Count;
        if (treeCount <= 0) return;

        EnsureUnderstoryEvalCapacity(treeCount);
        ulong seed = cfgSnapshot.Seed;
        HollowSphereConfig localCfg = cfgSnapshot;

        Parallel.For(0, treeCount, i =>
        {
            _understoryHasMound[i] = false;
            _understoryCactiCount[i] = 0;
            _understoryMushCount[i] = 0;
            _understoryPodCount[i] = 0;

            ref readonly RadialTreeInstance t = ref floraField.GetTree(i);
            GVector3 up = new(t.UpDirection.X, t.UpDirection.Y, t.UpDirection.Z);
            if (up.LengthSquared() < 1e-6f) return;
            up = up.Normalized();
            GVector3 rootPos = new(t.RootPosition.X, t.RootPosition.Y, t.RootPosition.Z);
            GVector3 fwd = new(t.ForwardDirection.X, t.ForwardDirection.Y, t.ForwardDirection.Z);
            GVector3 right = fwd.Cross(up);
            if (right.LengthSquared() < 1e-6f) right = up.Cross(MathF.Abs(up.Y) < 0.9f ? GVector3.Up : GVector3.Right);
            right = right.Normalized();
            GVector3 orthoFwd = right.Cross(up).Normalized();
            ulong h = SplitMixMist64((ulong)(i + 1) * 0x9E3779B97F4A7C15UL ^ seed);

            // Natural ground-join soil mound / root flare collar ONLY under larger single flora (not small ferns or grass)
            bool wantsRootMound = t.Archetype is RadialFloraArchetype.MegafaunaHomeTree
                or RadialFloraArchetype.GiantRedwoodSpire
                or RadialFloraArchetype.AlpineConiferPine
                or RadialFloraArchetype.SpiralJunglePalm
                or RadialFloraArchetype.MesaSaguaroCactus
                or RadialFloraArchetype.BioluminescentMushroom;
            if (wantsRootMound)
            {
                SVector3 rootOff = new(rootPos.X - sphereCenter.X, rootPos.Y - sphereCenter.Y, rootPos.Z - sphereCenter.Z);
                if (rootOff.LengthSquared() > 1e-4f)
                {
                    SVector3 rootDir = SVector3.Normalize(rootOff);
                    if (EvaluateRadialTerrainSurfaceAndNormal(
                        in localCfg,
                        sphereCenter,
                        rootDir,
                        out float rootSurfR,
                        out GVector3 rootSurfPos,
                        out GVector3 rootRadialUp,
                        out GVector3 rootNormal,
                        out float rootSlopeDot,
                        world) &&
                        rootSurfR <= waterTableR - 0.15f &&
                        rootSlopeDot >= RadialFloraMinSlopeDot)
                    {
                        float mr = Math.Clamp(MathF.Max(t.TrunkRadiusMeters * 2.1f, 0.55f), 0.50f, 2.2f);
                        float slopeTan = MathF.Sqrt(MathF.Max(0.0f, 1.0f - (rootSlopeDot * rootSlopeDot))) / MathF.Max(0.1f, rootSlopeDot);
                        GVector3 mUp = (rootRadialUp + rootNormal).Normalized();
                        GVector3 mRight = (right - mUp * right.Dot(mUp));
                        mRight = mRight.LengthSquared() > 1e-6f ? mRight.Normalized() : mUp.Cross(MathF.Abs(mUp.Y) < 0.9f ? GVector3.Up : GVector3.Right).Normalized();
                        GVector3 mFwd = mRight.Cross(mUp).Normalized();
                        float moundSink = MathF.Max(0.12f, t.TrunkRadiusMeters * slopeTan + 0.12f);
                        float moundScaleY = mr * (0.46f + 0.32f * slopeTan);
                        Basis mb = new Basis(mRight, mUp, mFwd).ScaledLocal(new GVector3(mr, moundScaleY, mr));
                        _understoryMoundXf[i] = new Transform3D(mb, rootSurfPos - mUp * moundSink);
                        _understoryMoundCol[i] = t.Archetype == RadialFloraArchetype.MesaSaguaroCactus
                            ? new GColor(0.62f, 0.34f, 0.16f)
                            : new GColor(0.18f, 0.14f, 0.09f);
                        _understoryHasMound[i] = true;
                    }
                }
            }

            if (t.Archetype == RadialFloraArchetype.MesaSaguaroCactus)
            {
                int clusterCount = 2 + (int)(h & 1UL);
                byte cc = 0;
                int baseOff = i * 3;
                for (int c = 0; c < clusterCount; c++)
                {
                    ulong ch = SplitMixMist64(h ^ ((ulong)c * 0x517CC1B727220A95UL));
                    float ang = ((ch & 0xFFFFUL) / 65535.0f) * TwoPiTrees;
                    float dist = 0.85f + (((ch >> 16) & 0xFFFFUL) / 65535.0f) * 1.45f;
                    float sc = 0.42f + (((ch >> 32) & 0xFFFFUL) / 65535.0f) * 0.52f;
                    GVector3 cand = rootPos + (right * MathF.Cos(ang) + orthoFwd * MathF.Sin(ang)) * dist;
                    SVector3 candOff = new(cand.X - sphereCenter.X, cand.Y - sphereCenter.Y, cand.Z - sphereCenter.Z);
                    if (candOff.LengthSquared() < 1e-4f) continue;
                    SVector3 cDir = SVector3.Normalize(candOff);
                    if (!EvaluateRadialTerrainSurfaceAndNormal(
                        in localCfg,
                        sphereCenter,
                        cDir,
                        out float surfR,
                        out GVector3 cPos,
                        out GVector3 cUp,
                        out GVector3 cNormal,
                        out float slopeDot,
                        world)) continue;

                    if (surfR > waterTableR - 0.15f || slopeDot < RadialFloraMinSlopeDot) continue;

                    float slopeTan = MathF.Sqrt(MathF.Max(0.0f, 1.0f - (slopeDot * slopeDot))) / MathF.Max(0.1f, slopeDot);
                    GVector3 cAlignUp = (cUp + cNormal * 0.5f).Normalized();
                    GVector3 cRight = (right - cAlignUp * right.Dot(cAlignUp));
                    cRight = cRight.LengthSquared() > 1e-6f ? cRight.Normalized() : cAlignUp.Cross(MathF.Abs(cAlignUp.Y) < 0.9f ? GVector3.Up : GVector3.Right).Normalized();
                    GVector3 cFwd = cRight.Cross(cAlignUp).Normalized();
                    Basis cb = new Basis(cRight, cAlignUp, cFwd).ScaledLocal(new GVector3(sc, sc * 0.92f, sc));
                    _understoryCactiXf[baseOff + cc] = new Transform3D(cb, cPos - cAlignUp * ((0.06f + 0.28f * slopeTan) * sc));
                    cc++;
                }
                _understoryCactiCount[i] = cc;
            }
            else if (t.Archetype == RadialFloraArchetype.BioluminescentMushroom)
            {
                int miniCount = 3 + (int)(h & 1UL);
                byte mc = 0;
                int mushOff = i * 4;
                for (int m = 0; m < miniCount; m++)
                {
                    ulong mh = SplitMixMist64(h ^ ((ulong)m * 0x94D049BB133111EBUL));
                    float ang = ((mh & 0xFFFFUL) / 65535.0f) * TwoPiTrees;
                    float dist = 0.55f + (((mh >> 16) & 0xFFFFUL) / 65535.0f) * MathF.Max(0.8f, t.CanopyRadiusMeters * 0.85f);
                    float ms = 0.28f + (((mh >> 32) & 0xFFFFUL) / 65535.0f) * 0.42f;
                    GVector3 cand = rootPos + (right * MathF.Cos(ang) + orthoFwd * MathF.Sin(ang)) * dist;
                    SVector3 candOff = new(cand.X - sphereCenter.X, cand.Y - sphereCenter.Y, cand.Z - sphereCenter.Z);
                    if (candOff.LengthSquared() < 1e-4f) continue;
                    SVector3 mDir = SVector3.Normalize(candOff);
                    if (!EvaluateRadialTerrainSurfaceAndNormal(
                        in localCfg,
                        sphereCenter,
                        mDir,
                        out float surfR,
                        out GVector3 mSurfPos,
                        out GVector3 mRadialUp,
                        out GVector3 mNormal,
                        out float slopeDot,
                        world)) continue;

                    if (surfR > waterTableR - 0.10f || slopeDot < RadialFloraMinSlopeDot) continue;

                    float mSlopeTan = MathF.Sqrt(MathF.Max(0.0f, 1.0f - (slopeDot * slopeDot))) / MathF.Max(0.1f, slopeDot);
                    GVector3 mUp = (mRadialUp + mNormal).Normalized();
                    GVector3 mRight = (right - mUp * right.Dot(mUp));
                    mRight = mRight.LengthSquared() > 1e-6f ? mRight.Normalized() : mUp.Cross(MathF.Abs(mUp.Y) < 0.9f ? GVector3.Up : GVector3.Right).Normalized();
                    GVector3 mFwd = mRight.Cross(mUp).Normalized();
                    GVector3 mPos = mSurfPos - mUp * (ms * (0.08f + 0.52f * mSlopeTan) + 0.04f);
                    Basis mb = new Basis(mRight, mUp, mFwd).ScaledLocal(new GVector3(ms, ms * (0.62f + 0.18f * mSlopeTan), ms));
                    _understoryMushXf[mushOff + mc] = new Transform3D(mb, mPos);
                    mc++;
                }
                _understoryMushCount[i] = mc;
                _understoryMushCol[i] = t.ColorHue01 > 0.65f ? new GColor(0.76f, 0.28f, 0.96f) : new GColor(0.14f, 0.82f, 0.94f);

                if (HasRadialVoxelGroundSupport(world, in localCfg, t.RootPosition, t.UpDirection))
                {
                    int podOff = i * 2;
                    for (int d = 0; d < 2; d++)
                    {
                        ulong dh = SplitMixMist64(h ^ ((ulong)(d + 7) * 0xBF58476D1CE4E5B9UL));
                        float ang = ((dh & 0xFFFFUL) / 65535.0f) * TwoPiTrees;
                        float rimR = Math.Clamp(t.CanopyRadiusMeters * 0.65f, 0.45f, 1.45f);
                        GVector3 pPos = rootPos + up * (t.HeightMeters * 0.72f) + (right * MathF.Cos(ang) + orthoFwd * MathF.Sin(ang)) * rimR;
                        float ps = 0.55f + (((dh >> 16) & 0xFFFFUL) / 65535.0f) * 0.55f;
                        _understoryPodXf[podOff + d] = new Transform3D(new Basis(right, up, orthoFwd).ScaledLocal(new GVector3(ps, ps, ps)), pPos);
                    }
                    _understoryPodCount[i] = 2;
                    _understoryPodCol[i] = new GColor(0.32f, 0.96f, 0.88f);
                }
            }
            else if (t.Archetype == RadialFloraArchetype.TropicalFernCluster && (h & 3UL) == 0UL &&
                     HasRadialVoxelGroundSupport(world, in localCfg, t.RootPosition, t.UpDirection))
            {
                float ang = ((h & 0xFFFFUL) / 65535.0f) * TwoPiTrees;
                float dist = Math.Clamp(t.CanopyRadiusMeters * 0.72f, 0.35f, 2.2f);
                GVector3 pPos = rootPos + up * Math.Clamp(t.HeightMeters * 0.52f, 0.32f, 2.8f) + (right * MathF.Cos(ang) + orthoFwd * MathF.Sin(ang)) * dist;
                float ps = Math.Clamp(0.45f + t.HeightMeters * 0.14f, 0.45f, 1.05f);
                _understoryPodXf[i * 2] = new Transform3D(new Basis(right, up, orthoFwd).ScaledLocal(new GVector3(ps, ps, ps)), pPos);
                _understoryPodCount[i] = 1;
                _understoryPodCol[i] = new GColor(0.55f, 0.98f, 0.42f);
            }
        });
    }

    private void PopulateRadialUnderstoryClustersUnsafe(GVector3 sphereCenter, float innerR)
    {
        if (_radialFloraField == null || _radialHollowRoot == null) return;
        EnsureGrassAndDetailLayersInitialized(sphereCenter);
        _grassAndDetailDirty = true;

        RadialFloraField floraField = _radialFloraField;
        int treeCount = floraField.Count;
        if (treeCount <= 0)
        {
            _radialRootMoundMultiMesh!.VisibleInstanceCount = 0;
            _radialSmallCactiMultiMesh!.VisibleInstanceCount = 0;
            _radialSmallMushroomsMultiMesh!.VisibleInstanceCount = 0;
            _radialDropPodMultiMesh!.VisibleInstanceCount = 0;
            return;
        }

        EvaluateRadialUnderstoryData(floraField, in _radialHollowConfig, sphereCenter, innerR, _radialHollowVoxelWorld ?? _radialHollowLoop?.World);

        int moundIdx = 0, smallCactiIdx = 0, smallMushIdx = 0, podIdx = 0;
        GColor cactiColor = new(0.24f, 0.52f, 0.24f);
        for (int i = 0; i < treeCount; i++)
        {
            if (_understoryHasMound[i] && moundIdx < MaxUnderstoryClusterInstances)
            {
                _radialRootMoundMultiMesh!.SetInstanceTransform(moundIdx, _understoryMoundXf[i]);
                _radialRootMoundMultiMesh.SetInstanceColor(moundIdx++, _understoryMoundCol[i]);
            }

            byte cc = _understoryCactiCount[i];
            if (cc > 0)
            {
                int baseOff = i * 3;
                for (int c = 0; c < cc && smallCactiIdx < MaxUnderstoryClusterInstances; c++)
                {
                    _radialSmallCactiMultiMesh!.SetInstanceTransform(smallCactiIdx, _understoryCactiXf[baseOff + c]);
                    _radialSmallCactiMultiMesh.SetInstanceColor(smallCactiIdx++, cactiColor);
                }
            }

            byte mc = _understoryMushCount[i];
            if (mc > 0)
            {
                int mushOff = i * 4;
                GColor mcCol = _understoryMushCol[i];
                for (int m = 0; m < mc && smallMushIdx < MaxUnderstoryClusterInstances; m++)
                {
                    _radialSmallMushroomsMultiMesh!.SetInstanceTransform(smallMushIdx, _understoryMushXf[mushOff + m]);
                    _radialSmallMushroomsMultiMesh.SetInstanceColor(smallMushIdx++, mcCol);
                }
            }

            byte pc = _understoryPodCount[i];
            if (pc > 0)
            {
                int podOff = i * 2;
                GColor pcCol = _understoryPodCol[i];
                for (int d = 0; d < pc && podIdx < MaxUnderstoryClusterInstances; d++)
                {
                    _radialDropPodMultiMesh!.SetInstanceTransform(podIdx, _understoryPodXf[podOff + d]);
                    _radialDropPodMultiMesh.SetInstanceColor(podIdx++, pcCol);
                }
            }
        }

        _radialRootMoundMultiMesh!.VisibleInstanceCount = moundIdx;
        _radialSmallCactiMultiMesh!.VisibleInstanceCount = smallCactiIdx;
        _radialSmallMushroomsMultiMesh!.VisibleInstanceCount = smallMushIdx;
        _radialDropPodMultiMesh!.VisibleInstanceCount = podIdx;
    }

    private static ulong HashRadialGrassCell3D(ulong seedSalt, int ix, int iy, int iz)
    {
        ulong h = SplitMixMist64(seedSalt ^ ((ulong)(uint)ix * 0xBF58476D1CE4E5B9UL));
        h = SplitMixMist64(h ^ ((ulong)(uint)iy * 0x94D049BB133111EBUL));
        return SplitMixMist64(h ^ ((ulong)(uint)iz * 0xD6E8FEB86659FD93UL));
    }

    private void UpdateRadialVolcanicRosettesUnsafe(
        GVector3 camPos,
        GVector3 sphereCenter,
        float innerR,
        float waterTableR,
        int domAxis,
        int domSignBit,
        float domSign,
        float camA,
        float camB,
        ulong seedSalt,
        long fxDeadlineTicks)
    {
        if (_radialVolcanicRosetteMultiMesh == null) return;

        if (!_rosetteSliceInProgress)
        {
            _lastRosetteCamPos = camPos;
            _rosetteSliceInProgress = true;
            _rosetteSliceNextDa = -RosetteGridHalfCells;
            _rosetteSliceNextDb = -RosetteGridHalfCells;
            _rosetteSliceBaseA = (int)MathF.Floor(camA / RosetteGridCellMeters);
            _rosetteSliceBaseB = (int)MathF.Floor(camB / RosetteGridCellMeters);
            _rosetteSliceDomAxis = domAxis;
            _rosetteSliceDomSignBit = domSignBit;
            _rosetteSliceDomSign = domSign;
            _rosetteSliceCamA = camA;
            _rosetteSliceCamB = camB;
            _rosetteSliceInnerR = innerR;
            _rosetteSliceWaterTableR = waterTableR;
            _rosetteSliceSeedSalt = seedSalt;
            _rosetteSliceCamPos = camPos;
            _rosetteSliceSphereCenter = sphereCenter;
            _rosetteSliceIdx = 0;
        }

        long startTicks = System.Diagnostics.Stopwatch.GetTimestamp();
        double budgetMs = _radialVolcanicRosetteMultiMesh.VisibleInstanceCount == 0 ? 0.35 : 0.15;
        long localDeadline = startTicks + (long)(budgetMs * System.Diagnostics.Stopwatch.Frequency / 1000.0);
        long deadlineTicks = Math.Min(localDeadline, fxDeadlineTicks);

        int baseA = _rosetteSliceBaseA;
        int baseB = _rosetteSliceBaseB;
        int rDomAxis = _rosetteSliceDomAxis;
        int rDomSignBit = _rosetteSliceDomSignBit;
        float rDomSign = _rosetteSliceDomSign;
        float rCamA = _rosetteSliceCamA;
        float rCamB = _rosetteSliceCamB;
        float rInnerR = _rosetteSliceInnerR;
        float rWaterTableR = _rosetteSliceWaterTableR;
        ulong rSeedSalt = _rosetteSliceSeedSalt;
        GVector3 rCamPos = _rosetteSliceCamPos;
        GVector3 rSphereCenter = _rosetteSliceSphereCenter;
        float maxDistSq = RosetteMaxDistanceMeters * RosetteMaxDistanceMeters;
        int rosetteIdx = _rosetteSliceIdx;
        int cellsChecked = 0;
        VoxelWorld? world = _radialHollowVoxelWorld ?? _radialHollowLoop?.World;

        for (; _rosetteSliceNextDa <= RosetteGridHalfCells && rosetteIdx < MaxVolcanicRosetteInstances; _rosetteSliceNextDa++, _rosetteSliceNextDb = -RosetteGridHalfCells)
        {
            int iA = baseA + _rosetteSliceNextDa;
            for (int dB = _rosetteSliceNextDb; dB <= RosetteGridHalfCells && rosetteIdx < MaxVolcanicRosetteInstances; dB++)
            {
                if (cellsChecked > 0 && (cellsChecked & 3) == 0 &&
                    System.Diagnostics.Stopwatch.GetTimestamp() >= deadlineTicks)
                {
                    _rosetteSliceNextDb = dB;
                    _rosetteSliceIdx = rosetteIdx;
                    return;
                }
                cellsChecked++;

                int iB = baseB + dB;
                ulong h = MixAmethystMistHash(rSeedSalt, rDomAxis, rDomSignBit, iA, iB);
                float u0 = (h & 0xFFFFUL) / 65535.0f;
                float u1 = ((h >> 16) & 0xFFFFUL) / 65535.0f;
                if (u1 <= 0.80f) continue;

                float cA = (iA + 0.12f + 0.76f * u0) * RosetteGridCellMeters;
                float cB = (iB + 0.12f + 0.76f * u1) * RosetteGridCellMeters;
                float dCA = cA - rCamA;
                float dCB = cB - rCamB;
                if ((dCA * dCA) + (dCB * dCB) > maxDistSq) continue;

                float remSq = (rInnerR * rInnerR) - (cA * cA) - (cB * cB);
                if (remSq <= 1.0f) continue;

                float u2 = ((h >> 32) & 0xFFFFUL) / 65535.0f;
                float u3 = ((h >> 48) & 0xFFFFUL) / 65535.0f;
                float cDom = rDomSign * MathF.Sqrt(remSq);
                SVector3 rawOff = rDomAxis switch
                {
                    0 => new SVector3(cDom, cA, cB),
                    1 => new SVector3(cA, cDom, cB),
                    _ => new SVector3(cA, cB, cDom)
                };
                SVector3 cellDir = SVector3.Normalize(rawOff);

                HollowBiomeKind biome = HollowSphereGenerator.EvaluateBiomeAt(in _radialHollowConfig, cellDir, out _, out _, out _);
                if (biome != HollowBiomeKind.VolcanicBasalt) continue;

                if (!EvaluateRadialTerrainSurfaceAndNormal(
                    in _radialHollowConfig,
                    rSphereCenter,
                    cellDir,
                    out float surfR,
                    out GVector3 wPos,
                    out GVector3 up,
                    out GVector3 terrainNormal,
                    out float slopeDot,
                    world)) continue;
                if (surfR > rWaterTableR - 0.15f) continue;
                if (slopeDot < RadialFloraMinSlopeDot) continue;

                float inwardH = rInnerR - surfR;
                if (inwardH <= 8.0f) continue;

                if (wPos.DistanceSquaredTo(rCamPos) > maxDistSq) continue;

                GVector3 alignUp = (up + terrainNormal).Normalized();
                GVector3 refAx = MathF.Abs(alignUp.Y) < 0.9f ? GVector3.Up : GVector3.Right;
                GVector3 right = refAx.Cross(alignUp).Normalized();
                float yaw = u2 * TwoPiTrees;
                GVector3 rotRight = (right * MathF.Cos(yaw) + alignUp.Cross(right) * MathF.Sin(yaw)).Normalized();
                GVector3 rotFwd = rotRight.Cross(alignUp).Normalized();
                Basis basis = new(rotRight, alignUp, rotFwd);

                float rs = 0.65f + u0 * 0.95f;
                float slopeTan = MathF.Sqrt(MathF.Max(0.0f, 1.0f - (slopeDot * slopeDot))) / MathF.Max(0.1f, slopeDot);
                Basis scaled = basis.ScaledLocal(new GVector3(rs, rs * 0.72f, rs));
                GVector3 origin = wPos - alignUp * ((0.06f + 0.24f * slopeTan) * rs);
                GColor col = new(0.32f + u2 * 0.12f, 0.46f + u3 * 0.14f, 0.20f);
                WriteMultiMeshInstance16(_rosetteStagingBuffer, rosetteIdx++ * 16, in scaled, in origin, in col);
            }
        }

        _rosetteSliceInProgress = false;
        _rosetteSliceIdx = rosetteIdx;
        (_rosetteLiveBuffer, _rosetteStagingBuffer) = (_rosetteStagingBuffer, _rosetteLiveBuffer);
        _radialVolcanicRosetteMultiMesh.VisibleInstanceCount = rosetteIdx;
        if (rosetteIdx > 0)
        {
            RenderingServer.MultimeshSetBuffer(_radialVolcanicRosetteMultiMesh.GetRid(), _rosetteLiveBuffer);
        }
    }
}
