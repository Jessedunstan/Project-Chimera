using System;
using Chimera.Core.HollowEarthRadial;
using Chimera.Core.Voxels;
using Godot;
using GColor = Godot.Color;
using GVector2 = Godot.Vector2;
using GVector3 = Godot.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Reflection probes, heat-wave plumes, self-light pools, surface boulders, and shader helpers for Radial Hollow Earth flora FX.
/// </summary>
public partial class MainWorld
{
    private ShaderMaterial CreateRadialMushroomShaderMaterial(GVector3 sphereCenter)
        => CreateRadialMushroomShaderMaterialV2(sphereCenter);

    private static ShaderMaterial CreateRadialBasaltVentShaderMaterial()
        => CreateRadialBasaltVentShaderMaterialV2();

    private void EnsureRadialReflectionProbesInitialized()
    {
        if (_radialHollowRoot == null || !IsInstanceValid(_radialHollowRoot)) return;
        if (_radialHeroReflectionOrb == null || !IsInstanceValid(_radialHeroReflectionOrb))
        {
            _radialHeroReflectionOrb = new ReflectionProbe
            {
                Name = "RadialHeroCarriedReflectionOrb",
                Size = new GVector3(28f, 20f, 28f),
                BlendDistance = 6f,
                BoxProjection = true,
                AmbientMode = ReflectionProbe.AmbientModeEnum.Environment,
                EnableShadows = false,
                CullMask = ReflectionProbeSkyTerrainCullMask,
                UpdateMode = ReflectionProbe.UpdateModeEnum.Once
            };
            _lastRadialHeroProbeBakeTimeSec = double.NegativeInfinity;
            _radialHollowRoot.AddChild(_radialHeroReflectionOrb);
        }
        for (int i = 0; i < MaxRadialLocalReflectionOrbs; i++)
        {
            if (_radialLocalReflectionOrbs[i] != null && IsInstanceValid(_radialLocalReflectionOrbs[i])) continue;
            _radialLocalReflectionOrbs[i] = new ReflectionProbe
            {
                Name = $"RadialLocalReflectionOrb_{i}",
                Size = new GVector3(18f, 14f, 18f),
                BlendDistance = 4.5f,
                BoxProjection = true,
                AmbientMode = ReflectionProbe.AmbientModeEnum.Environment,
                EnableShadows = false,
                CullMask = ReflectionProbeSkyTerrainCullMask,
                UpdateMode = ReflectionProbe.UpdateModeEnum.Once,
                Visible = false
            };
            _radialLocalOrbRefreshPos[i] = new GVector3(float.NaN, 0f, 0f);
            _radialLocalOrbLastBakeTimeSec[i] = double.NegativeInfinity;
            _radialHollowRoot.AddChild(_radialLocalReflectionOrbs[i]);
        }
    }

    private static void TryScheduleRadialProbeBake(
        ReflectionProbe probe,
        ref GVector3 lastRefreshPos,
        ref double lastBakeTimeSec,
        GVector3 currentPos,
        double nowSec,
        bool isMovingFast,
        ref bool probeUpdatedThisFrame,
        ref bool anyDeferred)
    {
        if (!float.IsNaN(lastRefreshPos.X) && currentPos.DistanceSquaredTo(lastRefreshPos) < ReflectionProbeMoveHysteresisSq)
        {
            return;
        }

        if (!probeUpdatedThisFrame &&
            !isMovingFast &&
            (nowSec - lastBakeTimeSec) >= ReflectionProbeBakeCooldownSeconds)
        {
            lastRefreshPos = currentPos;
            lastBakeTimeSec = nowSec;
            probe.UpdateMode = ReflectionProbe.UpdateModeEnum.Once;
            probeUpdatedThisFrame = true;
        }
        else
        {
            anyDeferred = true;
        }
    }

    private void UpdateRadialReflectionProbesUnsafe(GVector3 camPos, System.Numerics.Vector3 playerPos, GVector3 sphereCenter)
    {
        GVector3 pPos = new(playerPos.X, playerPos.Y, playerPos.Z);
        bool movedEnough = _reflectionProbesDirty ||
            float.IsNaN(_lastReflectionProbesCamPos.X) ||
            camPos.DistanceSquaredTo(_lastReflectionProbesCamPos) >= (1.50f * 1.50f) ||
            pPos.DistanceSquaredTo(_lastReflectionProbesPlayerPos) >= (1.50f * 1.50f);

        if (!movedEnough && !_hasPendingReflectionProbeRefresh)
        {
            return;
        }

        System.Numerics.Vector3 playerVel = _radialHollowSnapshot.PlayerBody.Velocity;
        bool isMovingFast = playerVel.LengthSquared() > ReflectionProbeFastMoveSpeedSq ||
            (_cameraController != null && _cameraController.HeroVelocity.LengthSquared() > ReflectionProbeFastMoveSpeedSq);
        double nowSec = Time.GetTicksMsec() * 0.001;
        bool probeUpdatedThisFrame = false;
        bool anyDeferred = false;

        if (movedEnough)
        {
            _lastReflectionProbesCamPos = camPos;
            _lastReflectionProbesPlayerPos = pPos;
            _reflectionProbesDirty = false;

            Span<float> bestDistSq = stackalloc float[MaxRadialLocalReflectionOrbs];
            Span<int> bestSlots = stackalloc int[MaxRadialLocalReflectionOrbs];
            for (int k = 0; k < MaxRadialLocalReflectionOrbs; k++)
            {
                bestDistSq[k] = 110.0f * 110.0f;
                bestSlots[k] = -1;
            }

            int activeCount = _radialActiveFloraCount;
            for (int i = 0; i < _amethystCrystalSlotCount; i++)
            {
                int slotIdx = _amethystCrystalSlots[i];
                if ((uint)slotIdx >= (uint)activeCount) continue;
                ref readonly RadialFloraHarvestSlot slot = ref _radialFloraSlots[slotIdx];
                if (slot.State != RadialFloraHarvestState.Intact) continue;
                GVector3 pos = slot.SecondarySlot >= 0 ? slot.BaseSecondaryTransform.Origin : new GVector3(slot.RootPos.X, slot.RootPos.Y, slot.RootPos.Z);
                float dSq = pos.DistanceSquaredTo(camPos);
                if (dSq >= bestDistSq[MaxRadialLocalReflectionOrbs - 1]) continue;
                int ins = MaxRadialLocalReflectionOrbs - 1;
                while (ins > 0 && dSq < bestDistSq[ins - 1])
                {
                    bestDistSq[ins] = bestDistSq[ins - 1];
                    bestSlots[ins] = bestSlots[ins - 1];
                    ins--;
                }
                bestDistSq[ins] = dSq;
                bestSlots[ins] = slotIdx;
            }

            int activeOrbs = 0;
            for (int k = 0; k < MaxRadialLocalReflectionOrbs; k++)
            {
                ReflectionProbe? orb = _radialLocalReflectionOrbs[k];
                if (orb == null || !IsInstanceValid(orb)) continue;
                int slotIdx = bestSlots[k];
                if (slotIdx < 0)
                {
                    if (_localOrbAssignedSlot[k] != -1)
                    {
                        _localOrbAssignedSlot[k] = -1;
                        orb.Visible = false;
                    }
                    continue;
                }

                activeOrbs++;
                if (_localOrbAssignedSlot[k] != slotIdx)
                {
                    _localOrbAssignedSlot[k] = slotIdx;
                    ref readonly RadialFloraHarvestSlot slot = ref _radialFloraSlots[slotIdx];
                    GVector3 up = new(slot.UpDir.X, slot.UpDir.Y, slot.UpDir.Z);
                    up = up.LengthSquared() > 1e-6f ? up.Normalized() : GVector3.Up;
                    GVector3 rootPos = slot.SecondarySlot >= 0 ? slot.BaseSecondaryTransform.Origin : new GVector3(slot.RootPos.X, slot.RootPos.Y, slot.RootPos.Z);
                    GVector3 targetPos = rootPos + up * Math.Clamp(slot.TrunkHeight * 0.45f, 1.0f, 3.0f);
                    orb.GlobalPosition = targetPos;
                    orb.AmbientColor = new GColor(Math.Clamp(slot.BaseTint.R * 1.15f, 0.45f, 1f), Math.Clamp(slot.BaseTint.G * 0.85f, 0.16f, 0.52f), Math.Clamp(slot.BaseTint.B * 1.12f, 0.78f, 1f));
                    orb.Visible = true;
                }

                TryScheduleRadialProbeBake(
                    orb,
                    ref _radialLocalOrbRefreshPos[k],
                    ref _radialLocalOrbLastBakeTimeSec[k],
                    orb.GlobalPosition,
                    nowSec,
                    isMovingFast,
                    ref probeUpdatedThisFrame,
                    ref anyDeferred);
            }

            if (_radialHeroReflectionOrb != null && IsInstanceValid(_radialHeroReflectionOrb))
            {
                GVector3 toCenter = sphereCenter - pPos;
                GVector3 up = toCenter.LengthSquared() > 1e-4f ? toCenter.Normalized() : GVector3.Up;
                GVector3 orbPos = pPos + up * 1.45f;
                _radialHeroReflectionOrb.GlobalPosition = orbPos;
                float rSum = 0.25f, gSum = 0.28f, bSum = 0.36f, wSum = 1.0f;
                for (int k = 0; k < MaxRadialLocalReflectionOrbs; k++)
                {
                    ReflectionProbe? local = _radialLocalReflectionOrbs[k];
                    if (local == null || !local.Visible) continue;
                    float w = 6.0f / (4.0f + orbPos.DistanceSquaredTo(local.GlobalPosition));
                    rSum += local.AmbientColor.R * w;
                    gSum += local.AmbientColor.G * w;
                    bSum += local.AmbientColor.B * w;
                    wSum += w;
                }
                _radialHeroReflectionOrb.AmbientColor = new GColor(rSum / wSum, gSum / wSum, bSum / wSum);
                _radialHeroReflectionOrb.Intensity = Math.Clamp(0.95f + activeOrbs * 0.06f, 0.95f, 1.35f);
                TryScheduleRadialProbeBake(
                    _radialHeroReflectionOrb,
                    ref _lastRadialHeroProbeRefreshPos,
                    ref _lastRadialHeroProbeBakeTimeSec,
                    orbPos,
                    nowSec,
                    isMovingFast,
                    ref probeUpdatedThisFrame,
                    ref anyDeferred);
            }
        }
        else
        {
            for (int k = 0; k < MaxRadialLocalReflectionOrbs; k++)
            {
                ReflectionProbe? orb = _radialLocalReflectionOrbs[k];
                if (orb == null || !IsInstanceValid(orb) || !orb.Visible) continue;
                TryScheduleRadialProbeBake(
                    orb,
                    ref _radialLocalOrbRefreshPos[k],
                    ref _radialLocalOrbLastBakeTimeSec[k],
                    orb.GlobalPosition,
                    nowSec,
                    isMovingFast,
                    ref probeUpdatedThisFrame,
                    ref anyDeferred);
            }

            if (_radialHeroReflectionOrb != null && IsInstanceValid(_radialHeroReflectionOrb))
            {
                TryScheduleRadialProbeBake(
                    _radialHeroReflectionOrb,
                    ref _lastRadialHeroProbeRefreshPos,
                    ref _lastRadialHeroProbeBakeTimeSec,
                    _radialHeroReflectionOrb.GlobalPosition,
                    nowSec,
                    isMovingFast,
                    ref probeUpdatedThisFrame,
                    ref anyDeferred);
            }
        }

        _hasPendingReflectionProbeRefresh = anyDeferred;
    }

    private void EnsureRadialVentHeatWaveInitialized()
    {
        if (_radialHollowRoot == null || !IsInstanceValid(_radialHollowRoot)) return;
        if (_radialVentHeatWaveInst != null && IsInstanceValid(_radialVentHeatWaveInst)) return;
        _radialVentHeatWaveMaterial = CreateRadialHeatWaveShaderMaterial(22.0f, 82.0f, 1.15f, 0.0095f, 2.1f);
        _radialVentHeatWaveMultiMesh = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            InstanceCount = MaxRadialHeatWavePlumes,
            VisibleInstanceCount = 0,
            Mesh = BuildCwHeatWavePlumeMesh(0.85f, 1.35f, 2.6f, 10)
        };
        _radialVentHeatWaveInst = new MultiMeshInstance3D
        {
            Name = "RadialBasaltVentHeatWaves",
            Multimesh = _radialVentHeatWaveMultiMesh,
            MaterialOverride = _radialVentHeatWaveMaterial,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Layers = RadialFloraFxDetailLayerMask
        };
        _radialHollowRoot.AddChild(_radialVentHeatWaveInst);
    }

    private void UpdateRadialVentHeatWavesUnsafe(GVector3 camPos)
    {
        if (_radialVentHeatWaveMultiMesh == null) return;
        if (_lastVentHeatWaveAnchorCount == _basaltVentAnchorCount &&
            !float.IsNaN(_lastVentHeatWaveCamPos.X) &&
            camPos.DistanceSquaredTo(_lastVentHeatWaveCamPos) < 9.0f)
        {
            return;
        }
        _lastVentHeatWaveAnchorCount = _basaltVentAnchorCount;
        _lastVentHeatWaveCamPos = camPos;

        Span<float> bestDistSq = stackalloc float[MaxRadialHeatWavePlumes];
        Span<int> bestIndices = stackalloc int[MaxRadialHeatWavePlumes];
        for (int k = 0; k < MaxRadialHeatWavePlumes; k++)
        {
            bestDistSq[k] = 82.0f * 82.0f;
            bestIndices[k] = -1;
        }

        for (int i = 0; i < _basaltVentAnchorCount; i++)
        {
            ref readonly RadialGlowAnchor a = ref _basaltVentAnchors[i];
            float dSq = a.Pos.DistanceSquaredTo(camPos);
            if (dSq >= bestDistSq[MaxRadialHeatWavePlumes - 1]) continue;
            int ins = MaxRadialHeatWavePlumes - 1;
            while (ins > 0 && dSq < bestDistSq[ins - 1])
            {
                bestDistSq[ins] = bestDistSq[ins - 1];
                bestIndices[ins] = bestIndices[ins - 1];
                ins--;
            }
            bestDistSq[ins] = dSq;
            bestIndices[ins] = i;
        }

        int vis = 0;
        for (int k = 0; k < MaxRadialHeatWavePlumes; k++)
        {
            int idx = bestIndices[k];
            if (idx < 0) continue;
            ref readonly RadialGlowAnchor a = ref _basaltVentAnchors[idx];
            GVector3 up = a.Up.LengthSquared() > 1e-6f ? a.Up.Normalized() : GVector3.Up;
            GVector3 refFwd = MathF.Abs(up.Y) < 0.9f ? GVector3.Forward : GVector3.Right;
            GVector3 right = refFwd.Cross(up).Normalized();
            GVector3 fwd = right.Cross(up).Normalized();
            float sXZ = Math.Clamp(a.Radius * 1.10f, 0.85f, 3.2f);
            float sY = Math.Clamp(a.Height * 0.55f, 0.95f, 3.8f);
            Basis basis = new Basis(right, up, fwd).ScaledLocal(new GVector3(sXZ, sY, sXZ));
            _radialVentHeatWaveMultiMesh.SetInstanceTransform(vis++, new Transform3D(basis, a.Pos + up * (a.Height * 0.62f)));
        }
        _radialVentHeatWaveMultiMesh.VisibleInstanceCount = vis;
    }

    private void EnsureRadialSelfLightPoolInitialized()
    {
        if (_radialHollowRoot == null || !IsInstanceValid(_radialHollowRoot)) return;
        for (int i = 0; i < MaxRadialSelfLights; i++)
        {
            if (_radialSelfLightPool[i] != null && IsInstanceValid(_radialSelfLightPool[i])) continue;
            var l = new OmniLight3D
            {
                Name = $"RadialParitySelfLight_{i}",
                ShadowEnabled = false,
                OmniRange = 13.0f,
                OmniAttenuation = 1.35f,
                LightEnergy = 0.0f,
                LightBakeMode = Light3D.BakeMode.Disabled,
                Visible = false
            };
            _radialHollowRoot.AddChild(l);
            _radialSelfLightPool[i] = l;
        }
    }

    private void UpdateRadialSelfLightPoolUnsafe(GVector3 camPos, float simTime, bool simTimeChanged)
    {
        bool needRescan = _selfLightPoolDirty ||
            float.IsNaN(_lastSelfLightCamPos.X) ||
            camPos.DistanceSquaredTo(_lastSelfLightCamPos) >= (1.50f * 1.50f) ||
            (_radialSporeMoteCount > 0 && ++_selfLightSporeRescanCounter >= 20);

        if (needRescan)
        {
            _lastSelfLightCamPos = camPos;
            _selfLightPoolDirty = false;
            _selfLightSporeRescanCounter = 0;

            Span<float> bestDistSq = stackalloc float[MaxRadialSelfLights];
            Span<byte> bestKind = stackalloc byte[MaxRadialSelfLights];
            Span<int> bestIdx = stackalloc int[MaxRadialSelfLights];
            Span<GVector3> bestPos = stackalloc GVector3[MaxRadialSelfLights];
            for (int k = 0; k < MaxRadialSelfLights; k++)
            {
                bestDistSq[k] = 56.0f * 56.0f;
                bestKind[k] = 0;
                bestIdx[k] = -1;
            }

            static void TryInsertCandidate(
                float dSq,
                byte kind,
                int srcIdx,
                GVector3 pos,
                Span<float> bestDistSq,
                Span<byte> bestKind,
                Span<int> bestIdx,
                Span<GVector3> bestPos)
            {
                int ins = MaxRadialSelfLights - 1;
                while (ins > 0 && dSq < bestDistSq[ins - 1])
                {
                    bestDistSq[ins] = bestDistSq[ins - 1];
                    bestKind[ins] = bestKind[ins - 1];
                    bestIdx[ins] = bestIdx[ins - 1];
                    bestPos[ins] = bestPos[ins - 1];
                    ins--;
                }
                bestDistSq[ins] = dSq;
                bestKind[ins] = kind;
                bestIdx[ins] = srcIdx;
                bestPos[ins] = pos;
            }

            for (int i = 0; i < _basaltVentAnchorCount; i++)
            {
                ref readonly RadialGlowAnchor a = ref _basaltVentAnchors[i];
                GVector3 pos = a.Pos + a.Up * Math.Clamp(a.Height * 0.80f, 0.9f, 3.2f);
                float dSq = pos.DistanceSquaredTo(camPos);
                if (dSq >= bestDistSq[MaxRadialSelfLights - 1]) continue;
                TryInsertCandidate(dSq, 1, i, pos, bestDistSq, bestKind, bestIdx, bestPos);
            }

            int activeCount = _radialActiveFloraCount;
            for (int i = 0; i < _amethystCrystalSlotCount; i++)
            {
                int slotIdx = _amethystCrystalSlots[i];
                if ((uint)slotIdx >= (uint)activeCount) continue;
                ref readonly RadialFloraHarvestSlot slot = ref _radialFloraSlots[slotIdx];
                if (slot.State != RadialFloraHarvestState.Intact) continue;
                GVector3 up = new(slot.UpDir.X, slot.UpDir.Y, slot.UpDir.Z);
                if (up.LengthSquared() < 1e-6f) up = GVector3.Up;
                GVector3 rootPos = slot.SecondarySlot >= 0 ? slot.BaseSecondaryTransform.Origin : new GVector3(slot.RootPos.X, slot.RootPos.Y, slot.RootPos.Z);
                GVector3 pos = rootPos + up * Math.Clamp(slot.TrunkHeight * 0.48f, 0.9f, 2.8f);
                float dSq = pos.DistanceSquaredTo(camPos);
                if (dSq >= bestDistSq[MaxRadialSelfLights - 1]) continue;
                TryInsertCandidate(dSq, 2, slotIdx, pos, bestDistSq, bestKind, bestIdx, bestPos);
            }

            for (int i = 0; i < _radialSporeMoteCount; i++)
            {
                GVector3 pos = _radialSporeMotePositions[i];
                float dSq = pos.DistanceSquaredTo(camPos);
                if (dSq >= bestDistSq[MaxRadialSelfLights - 1]) continue;
                TryInsertCandidate(dSq, 3, i, pos, bestDistSq, bestKind, bestIdx, bestPos);
            }

            for (int k = 0; k < MaxRadialSelfLights; k++)
            {
                OmniLight3D? l = _radialSelfLightPool[k];
                if (l == null || !IsInstanceValid(l))
                {
                    _selfLightSlotValid[k] = false;
                    continue;
                }

                byte kind = bestKind[k];
                int srcIdx = bestIdx[k];
                if (kind == 0 || srcIdx < 0)
                {
                    if (_selfLightSlotValid[k] || l.Visible)
                    {
                        _selfLightSlotValid[k] = false;
                        l.LightEnergy = 0.0f;
                        l.Visible = false;
                    }
                    continue;
                }

                float dist = MathF.Sqrt(bestDistSq[k]);
                float fade = 1.0f - Math.Clamp((dist - 36.0f) / 20.0f, 0.0f, 1.0f);
                if (fade <= 0.01f)
                {
                    if (_selfLightSlotValid[k] || l.Visible)
                    {
                        _selfLightSlotValid[k] = false;
                        l.LightEnergy = 0.0f;
                        l.Visible = false;
                    }
                    continue;
                }

                GColor col;
                float range;
                float baseEnergy;
                float pulseBase;
                float pulseAmp;
                float pulseRate;
                float pulsePhase;

                if (kind == 1)
                {
                    ref readonly RadialGlowAnchor a = ref _basaltVentAnchors[srcIdx];
                    col = new GColor(1.0f, 0.42f, 0.10f);
                    range = Math.Clamp(10.0f + a.Height * 1.1f, 11.0f, 18.0f);
                    baseEnergy = 1.45f;
                    pulseBase = 0.85f;
                    pulseAmp = 0.20f;
                    pulseRate = 2.4f;
                    pulsePhase = srcIdx * 0.9f;
                }
                else if (kind == 2)
                {
                    ref readonly RadialFloraHarvestSlot slot = ref _radialFloraSlots[srcIdx];
                    col = new GColor(0.68f, 0.28f, 0.98f);
                    range = Math.Clamp(9.0f + slot.TrunkHeight * 0.8f, 10.0f, 16.0f);
                    baseEnergy = 1.15f;
                    pulseBase = 0.82f;
                    pulseAmp = 0.18f;
                    pulseRate = 2.1f;
                    pulsePhase = srcIdx * 0.7f;
                }
                else
                {
                    col = _radialSporeMoteColors[srcIdx];
                    range = 9.0f;
                    baseEnergy = 0.85f;
                    pulseBase = 0.76f;
                    pulseAmp = 0.24f;
                    pulseRate = 2.2f;
                    pulsePhase = srcIdx * 1.3f;
                }

                _selfLightSlotValid[k] = true;
                _selfLightCachedPos[k] = bestPos[k];
                _selfLightCachedCol[k] = col;
                _selfLightCachedRange[k] = range;
                _selfLightCachedBaseEnergy[k] = baseEnergy;
                _selfLightCachedPulseBase[k] = pulseBase;
                _selfLightCachedPulseAmp[k] = pulseAmp;
                _selfLightCachedPulseRate[k] = pulseRate;
                _selfLightCachedPulsePhase[k] = pulsePhase;
                _selfLightCachedFade[k] = fade;

                l.GlobalPosition = bestPos[k];
                l.LightColor = col;
                l.OmniRange = range;
                float pulse = pulseBase + pulseAmp * MathF.Sin(simTime * pulseRate + pulsePhase);
                l.LightEnergy = baseEnergy * pulse * fade;
                l.Visible = true;
            }
            return;
        }

        if (!simTimeChanged) return;

        for (int k = 0; k < MaxRadialSelfLights; k++)
        {
            if (!_selfLightSlotValid[k]) continue;
            OmniLight3D? l = _radialSelfLightPool[k];
            if (l == null) continue;
            float pulse = _selfLightCachedPulseBase[k] + _selfLightCachedPulseAmp[k] * MathF.Sin(simTime * _selfLightCachedPulseRate[k] + _selfLightCachedPulsePhase[k]);
            l.LightEnergy = _selfLightCachedBaseEnergy[k] * pulse * _selfLightCachedFade[k];
        }
    }

    private void EnsureRadialSurfaceBouldersUpdatedUnsafe(GVector3 sphereCenter)
    {
        if (_radialFloraField == null || _radialHollowRoot == null) return;
        ReadOnlySpan<RadialSurfaceBoulder> boulders = _radialFloraField.AllBoulders;
        int count = boulders.Length;
        _radialSurfaceBoulderMaterial ??= CreateRadialSurfaceBoulderShaderMaterial(sphereCenter);
        _radialSurfaceBoulderMaterial.SetShaderParameter(UniformSphereCenter, sphereCenter);
        int cap = Math.Max(1, count);
        if (_radialSurfaceBoulderMultiMeshInst == null || !IsInstanceValid(_radialSurfaceBoulderMultiMeshInst))
            (_radialSurfaceBoulderMultiMesh, _radialSurfaceBoulderMultiMeshInst) = CreateRadialFloraLayer(
                "RadialSurfaceBoulders", cap, BuildCraggySurfaceBoulderMesh(), _radialSurfaceBoulderMaterial);
        if (_radialSurfaceBoulderMultiMesh != null && _radialSurfaceBoulderMultiMesh.InstanceCount < cap) _radialSurfaceBoulderMultiMesh.InstanceCount = cap;
        for (int i = 0; i < count; i++)
        {
            ref readonly RadialSurfaceBoulder b = ref boulders[i];
            GVector3 up = new GVector3(b.UpDirection.X, b.UpDirection.Y, b.UpDirection.Z).Normalized();
            GVector3 fwd = new(b.ForwardDirection.X, b.ForwardDirection.Y, b.ForwardDirection.Z);
            GVector3 right = fwd.Cross(up);
            if (right.LengthSquared() < 1e-6f) right = up.Cross(MathF.Abs(up.Y) < 0.9f ? GVector3.Up : GVector3.Right);
            right = right.Normalized();
            GVector3 orthoFwd = right.Cross(up).Normalized();
            GVector3 scale = new(MathF.Max(0.15f, b.ScaleMeters.X), MathF.Max(0.15f, b.ScaleMeters.Y), MathF.Max(0.15f, b.ScaleMeters.Z));
            GVector3 pos = new GVector3(b.Position.X, b.Position.Y, b.Position.Z) + up * (scale.Y * 0.44f - b.EmbedDepthMeters);
            _radialSurfaceBoulderMultiMesh!.SetInstanceTransform(i, new Transform3D(new Basis(right, up, orthoFwd).ScaledLocal(scale), pos));
            System.Numerics.Vector3 rgb = VoxelColorPalette.GetBaseColor(b.Material);
            float shade = b.IsClusterRock ? 0.91f : 1.03f;
            _radialSurfaceBoulderMultiMesh.SetInstanceColor(i, new GColor(Math.Clamp(rgb.X * shade, 0f, 1f), Math.Clamp(rgb.Y * shade, 0f, 1f), Math.Clamp(rgb.Z * shade, 0f, 1f), 1.0f));
        }
        _radialSurfaceBoulderMultiMesh!.VisibleInstanceCount = count;
    }

    private static ShaderMaterial CreateRadialSurfaceBoulderShaderMaterial(GVector3 sphereCenter)
    {
        var mat = new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = """
                    shader_type spatial;
                    render_mode cull_back, depth_draw_opaque;
                    uniform vec3 u_sphere_center = vec3(0.0);
                    varying vec3 v_world_pos;
                    varying vec3 v_world_n;
                    varying vec3 v_radial_up;
                    float hash31(vec3 p) {
                        p = fract(p * 0.1031);
                        p += dot(p, p.yzx + 33.33);
                        return fract((p.x + p.y) * p.z);
                    }
                    float rock_noise(vec3 p) {
                        vec3 i = floor(p); vec3 f = fract(p); f = f * f * (3.0 - 2.0 * f);
                        return mix(mix(mix(hash31(i), hash31(i + vec3(1,0,0)), f.x), mix(hash31(i + vec3(0,1,0)), hash31(i + vec3(1,1,0)), f.x), f.y),
                                   mix(mix(hash31(i + vec3(0,0,1)), hash31(i + vec3(1,0,1)), f.x), mix(hash31(i + vec3(0,1,1)), hash31(i + vec3(1,1,1)), f.x), f.y), f.z);
                    }
                    float rock_fbm4(vec3 p) {
                        float ridge = 1.0 - abs(rock_noise(p * 2.45) * 2.0 - 1.0);
                        return rock_noise(p) * 0.44 + rock_noise(p * 2.17) * 0.24 + rock_noise(p * 4.63) * 0.14 + rock_noise(p * 9.81) * 0.08 + ridge * 0.10;
                    }
                    void vertex() {
                        vec3 w = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
                        v_world_pos = w;
                        v_world_n = normalize((MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz);
                        v_radial_up = normalize(u_sphere_center - w);
                    }
                    void fragment() {
                        vec3 wn = normalize(v_world_n);
                        vec3 w_pert = wn;
                        float h0 = 0.5;
                        float dist = length(v_world_pos - CAMERA_POSITION_WORLD);
                        float ndotv = abs(dot(NORMAL, VIEW));
                        if (dist < 56.0 && ndotv > 0.06) {
                            vec3 p = v_world_pos * 1.85;
                            h0 = rock_fbm4(p);
                            float dHdx = dFdx(h0);
                            float dHdy = dFdy(h0);
                            vec3 dPdx = dFdx(v_world_pos);
                            vec3 dPdy = dFdy(v_world_pos);
                            if (dist < 18.0) {
                                vec3 t = normalize(cross(abs(wn.y) < 0.9 ? vec3(0.0, 1.0, 0.0) : vec3(1.0, 0.0, 0.0), wn));
                                vec3 b = normalize(cross(wn, t));
                                float hx = rock_fbm4(p + t * 0.08);
                                float hz = rock_fbm4(p + b * 0.08);
                                w_pert = normalize(wn + t * ((h0 - hx) * 2.15) + b * ((h0 - hz) * 2.15));
                            } else {
                                vec3 r1 = cross(dPdy, wn);
                                vec3 r2 = cross(wn, dPdx);
                                float det = dot(dPdx, r1);
                                float det_abs = abs(det);
                                float bump_fade = (1.0 - smoothstep(46.0, 56.0, dist)) * smoothstep(0.06, 0.12, ndotv);
                                if (det_abs > 1e-8) {
                                    vec3 surf_grad = sign(det) * (dHdx * r1 + dHdy * r2);
                                    w_pert = normalize(det_abs * wn - surf_grad * (0.093 * bump_fade));
                                }
                            }
                            NORMAL = normalize((VIEW_MATRIX * vec4(w_pert, 0.0)).xyz);
                        }
                        float strata = 0.84 + 0.28 * rock_noise(v_world_pos * vec3(1.4, 5.2, 1.4));
                        float top_moss = smoothstep(0.52, 0.86, dot(w_pert, normalize(v_radial_up))) * smoothstep(0.42, 0.76, h0);
                        vec3 rock_col = COLOR.rgb * strata * (0.82 + 0.34 * h0);
                        ALBEDO = mix(rock_col, rock_col * vec3(0.62, 0.78, 0.48), top_moss * 0.32);
                        ROUGHNESS = 0.88;
                        SPECULAR = 0.14;
                    }
                    """
            }
        };
        mat.SetShaderParameter(UniformSphereCenter, sphereCenter);
        return mat;
    }

    private void SyncRadialCreatureAndUnderstoryShadowsAndMotionUnsafe(GVector3 sphereCenter)
    {
        const uint allSyncedMask = (1u << 25) - 1u;
        if (_radialAllShadowsShadersSynced) return;

        bool creaturesInitialized = _radialVisualNodesInitialized;
        bool floraFxInitialized = _floraFxNodesInitialized;
        bool grassInitialized = _grassAndDetailNodesInitialized;
        bool clusteredFloraReady = _radialInitialTreesBuilt || _radialFloraLayers[FloraLayerTreeTrunk] != null;

        void SyncShadow(MultiMeshInstance3D? inst, GeometryInstance3D.ShadowCastingSetting target, int bitIndex, bool ownerInitialized)
        {
            uint bit = 1u << bitIndex;
            if ((_radialShadowShaderSyncedMask & bit) != 0) return;
            if (inst == null || !IsInstanceValid(inst))
            {
                if (ownerInitialized) _radialShadowShaderSyncedMask |= bit;
                return;
            }
            if (inst.CastShadow != target) inst.CastShadow = target;
            _radialShadowShaderSyncedMask |= bit;
        }

        SyncShadow(_radialGrazerMultiMeshInst, GeometryInstance3D.ShadowCastingSetting.On, 0, creaturesInitialized);
        SyncShadow(_radialTitanGrazerMultiMeshInst, GeometryInstance3D.ShadowCastingSetting.On, 1, creaturesInitialized);
        SyncShadow(_radialPredatorMultiMeshInst, GeometryInstance3D.ShadowCastingSetting.On, 2, creaturesInitialized);
        SyncShadow(_radialWyrmMultiMeshInst, GeometryInstance3D.ShadowCastingSetting.On, 3, creaturesInitialized);
        SyncShadow(_radialStalkerMultiMeshInst, GeometryInstance3D.ShadowCastingSetting.On, 4, creaturesInitialized);
        SyncShadow(_radialSkyMantaInst, GeometryInstance3D.ShadowCastingSetting.On, 5, false);
        SyncShadow(_radialLeafCardMultiMeshInst, GeometryInstance3D.ShadowCastingSetting.Off, 6, floraFxInitialized);
        SyncShadow(_radialFernMultiMeshInst, GeometryInstance3D.ShadowCastingSetting.Off, 7, clusteredFloraReady);
        SyncShadow(_radialSmallCactiMultiMeshInst, GeometryInstance3D.ShadowCastingSetting.Off, 8, clusteredFloraReady || grassInitialized);
        SyncShadow(_radialSmallMushroomsMultiMeshInst, GeometryInstance3D.ShadowCastingSetting.Off, 9, clusteredFloraReady || grassInitialized);
        SyncShadow(_radialVolcanicRosetteMultiMeshInst, GeometryInstance3D.ShadowCastingSetting.Off, 10, grassInitialized);
        SyncShadow(_radialRootMoundMultiMeshInst, GeometryInstance3D.ShadowCastingSetting.Off, 11, clusteredFloraReady || grassInitialized);
        SyncShadow(_radialDropPodMultiMeshInst, GeometryInstance3D.ShadowCastingSetting.Off, 12, clusteredFloraReady || grassInitialized);
        SyncShadow(_radialSurfaceBoulderMultiMeshInst, GeometryInstance3D.ShadowCastingSetting.Off, 13, clusteredFloraReady);
        SyncShadow(_radialAmethystGeodeMultiMeshInst, GeometryInstance3D.ShadowCastingSetting.Off, 14, clusteredFloraReady);

        if ((_radialShadowShaderSyncedMask & (1u << 15)) == 0)
        {
            if (_radialGrazerMultiMeshInst != null && IsInstanceValid(_radialGrazerMultiMeshInst))
            { UpgradeRadialCreatureShaderOnce(_radialGrazerMultiMeshInst, ref _upgradedGrazerMatId); _radialShadowShaderSyncedMask |= 1u << 15; }
            else if (creaturesInitialized) _radialShadowShaderSyncedMask |= 1u << 15;
        }
        if ((_radialShadowShaderSyncedMask & (1u << 16)) == 0)
        {
            if (_radialTitanGrazerMultiMeshInst != null && IsInstanceValid(_radialTitanGrazerMultiMeshInst))
            { UpgradeRadialCreatureShaderOnce(_radialTitanGrazerMultiMeshInst, ref _upgradedTitanGrazerMatId); _radialShadowShaderSyncedMask |= 1u << 16; }
            else if (creaturesInitialized) _radialShadowShaderSyncedMask |= 1u << 16;
        }
        if ((_radialShadowShaderSyncedMask & (1u << 17)) == 0)
        {
            if (_radialPredatorMultiMeshInst != null && IsInstanceValid(_radialPredatorMultiMeshInst))
            { UpgradeRadialCreatureShaderOnce(_radialPredatorMultiMeshInst, ref _upgradedPredatorMatId); _radialShadowShaderSyncedMask |= 1u << 17; }
            else if (creaturesInitialized) _radialShadowShaderSyncedMask |= 1u << 17;
        }
        if ((_radialShadowShaderSyncedMask & (1u << 18)) == 0)
        {
            if (_radialWyrmMultiMeshInst != null && IsInstanceValid(_radialWyrmMultiMeshInst))
            { UpgradeRadialCreatureShaderOnce(_radialWyrmMultiMeshInst, ref _upgradedWyrmMatId); _radialShadowShaderSyncedMask |= 1u << 18; }
            else if (creaturesInitialized) _radialShadowShaderSyncedMask |= 1u << 18;
        }
        if ((_radialShadowShaderSyncedMask & (1u << 19)) == 0)
        {
            if (_radialStalkerMultiMeshInst != null && IsInstanceValid(_radialStalkerMultiMeshInst))
            { UpgradeRadialCreatureShaderOnce(_radialStalkerMultiMeshInst, ref _upgradedStalkerMatId); _radialShadowShaderSyncedMask |= 1u << 19; }
            else if (creaturesInitialized) _radialShadowShaderSyncedMask |= 1u << 19;
        }
        if ((_radialShadowShaderSyncedMask & (1u << 20)) == 0 && _radialSkyMantaInst != null && IsInstanceValid(_radialSkyMantaInst))
        { UpgradeRadialSkyMantaShaderOnce(); _radialShadowShaderSyncedMask |= 1u << 20; }
        if ((_radialShadowShaderSyncedMask & (1u << 21)) == 0 && _radialSporeMoteInst != null && IsInstanceValid(_radialSporeMoteInst))
        { UpgradeRadialSporeMoteShaderOnce(sphereCenter); _radialShadowShaderSyncedMask |= 1u << 21; }
        if ((_radialShadowShaderSyncedMask & (1u << 22)) == 0)
        {
            if (_radialHangingVineMultiMeshInst != null && IsInstanceValid(_radialHangingVineMultiMeshInst))
            { PatchRadialVineShaderOnce(); _radialShadowShaderSyncedMask |= 1u << 22; }
            else if (clusteredFloraReady) _radialShadowShaderSyncedMask |= 1u << 22;
        }
        if ((_radialShadowShaderSyncedMask & (1u << 23)) == 0)
        {
            if (_radialMushroomMaterial != null)
            { PatchRadialMushroomShaderOnce(_radialMushroomMaterial, ref _upgradedMushroomMatId); _radialShadowShaderSyncedMask |= 1u << 23; }
            else if (clusteredFloraReady || grassInitialized) _radialShadowShaderSyncedMask |= 1u << 23;
        }
        if ((_radialShadowShaderSyncedMask & (1u << 24)) == 0)
        {
            if (_radialSmallMushroomsMultiMeshInst != null && IsInstanceValid(_radialSmallMushroomsMultiMeshInst))
            {
                if (_radialSmallMushroomsMultiMeshInst.MaterialOverride is ShaderMaterial sm && !ReferenceEquals(sm, _radialMushroomMaterial))
                    PatchRadialMushroomShaderOnce(sm, ref _upgradedSmallMushroomMatId);
                _radialShadowShaderSyncedMask |= 1u << 24;
            }
            else if (clusteredFloraReady || grassInitialized) _radialShadowShaderSyncedMask |= 1u << 24;
        }

        if (_radialShadowShaderSyncedMask == allSyncedMask)
        {
            _radialAllShadowsShadersSynced = true;
        }
    }

    private static ShaderMaterial CreateSwampLushCanopyShaderMaterial(GVector3 sphereCenter)
    {
        var mat = new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = """
                    shader_type spatial;
                    render_mode depth_draw_opaque, cull_disabled, diffuse_burley;
                    uniform vec3 u_sphere_center = vec3(0.0);
                    uniform float u_sim_time = 0.0;
                    varying vec2 v_uv;
                    varying vec3 v_world_pos;
                    varying vec3 v_tang_view;
                    varying vec3 v_bitang_view;
                    float swamp_leaf_height(vec2 uv) {
                        float u_s = (uv.x - 0.5) * 2.0;
                        float midrib = exp(-abs(u_s) * 14.0) * 0.65;
                        float veins = pow(0.5 + 0.5 * cos((uv.y * 36.0 - abs(u_s) * 14.0) * 3.14159265), 2.2) * 0.45;
                        float micro = 0.18 * sin(uv.x * 52.0) * cos(uv.y * 46.0);
                        return midrib + veins + micro;
                    }
                    void vertex() {
                        v_uv = UV;
                        float tip_w = smoothstep(0.20, 1.0, UV.y);
                        float ph = dot(MODEL_MATRIX[3].xyz, vec3(0.19, 0.23, 0.17));
                        float t = max(TIME, u_sim_time);
                        VERTEX.x += sin(t * 1.45 + ph + UV.y * 2.8) * 0.032 * tip_w;
                        VERTEX.z += cos(t * 1.15 + ph * 1.3 + UV.x * 2.4) * 0.028 * tip_w;
                        v_world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
                        vec3 n = normalize(NORMAL);
                        vec3 up_r = abs(n.y) < 0.92 ? vec3(0.0, 1.0, 0.0) : vec3(1.0, 0.0, 0.0);
                        vec3 tang = normalize(cross(up_r, n));
                        v_tang_view = normalize((MODELVIEW_MATRIX * vec4(tang, 0.0)).xyz);
                        v_bitang_view = normalize((MODELVIEW_MATRIX * vec4(cross(n, tang), 0.0)).xyz);
                    }
                    void fragment() {
                        float u_s = (v_uv.x - 0.5) * 2.0;
                        float au = abs(u_s);
                        float t = clamp(v_uv.y, 0.0, 1.0);
                        float frond_comb = 0.5 + 0.5 * cos((t * 36.0 - au * 14.0) * 3.14159265);
                        float env = sin(clamp(t * 0.90 + 0.08, 0.0, 1.0) * 3.14159265);
                        float mask = (1.0 - smoothstep(env * 0.72, env + 0.05, au)) * (0.48 + 0.52 * frond_comb);
                        float rachis = (1.0 - smoothstep(0.05, 0.13, au)) * step(t, 0.94);
                        ALPHA = clamp(max(rachis, mask), 0.0, 1.0);
                        ALPHA_SCISSOR_THRESHOLD = 0.40;
                        float h0 = swamp_leaf_height(v_uv);
                        float hx = swamp_leaf_height(v_uv + vec2(0.012, 0.0));
                        float hy = swamp_leaf_height(v_uv + vec2(0.0, 0.012));
                        vec3 n_pert = normalize(NORMAL - normalize(v_tang_view) * ((hx - h0) * 2.2) - normalize(v_bitang_view) * ((hy - h0) * 2.2));
                        NORMAL = FRONT_FACING ? n_pert : -n_pert;
                        vec3 deep_moss = COLOR.rgb * vec3(0.42, 0.56, 0.36);
                        vec3 lush_fern = COLOR.rgb * vec3(0.88, 1.12, 0.64);
                        vec3 col = mix(deep_moss, lush_fern, smoothstep(0.18, 0.92, t));
                        ALBEDO = col * mix(0.84, 1.12, frond_comb);
                        BACKLIGHT = col * vec3(0.82, 1.15, 0.52) * 0.58;
                        EMISSION = col * 0.035;
                        ROUGHNESS = mix(0.76, 0.48, t);
                        SPECULAR = 0.22;
                    }
                    """
            }
        };
        mat.SetShaderParameter(UniformSphereCenter, sphereCenter);
        return mat;
    }

    private static ShaderMaterial CreateErdtreeLuminousCanopyShaderMaterial(GVector3 sphereCenter)
    {
        var mat = new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = """
                    shader_type spatial;
                    render_mode depth_draw_opaque, cull_disabled, diffuse_burley;
                    uniform vec3 u_sphere_center = vec3(0.0);
                    uniform float u_sim_time = 0.0;
                    varying vec2 v_uv;
                    varying vec4 v_inst;
                    varying vec3 v_tang_view;
                    varying vec3 v_bitang_view;
                    float erd_leaf_height(vec2 uv) {
                        float u_s = (uv.x - 0.5) * 2.0;
                        float mid = exp(-abs(u_s) * 12.0) * 0.72;
                        float leaf = pow(0.5 + 0.5 * cos((uv.y * 32.0 - abs(u_s) * 12.0) * 3.14159265), 2.0) * 0.50;
                        return mid + leaf + 0.14 * sin(uv.x * 42.0 + uv.y * 38.0);
                    }
                    void vertex() {
                        v_uv = UV;
                        v_inst = INSTANCE_CUSTOM;
                        float t = max(TIME, u_sim_time);
                        float tip_w = smoothstep(0.22, 1.0, UV.y);
                        float ph = dot(MODEL_MATRIX[3].xyz, vec3(0.11, 0.17, 0.13));
                        VERTEX.x += sin(t * 1.15 + ph + UV.y * 2.2) * 0.024 * tip_w;
                        VERTEX.z += cos(t * 0.95 + ph * 1.4 + UV.x * 2.0) * 0.020 * tip_w;
                        vec3 n = normalize(NORMAL);
                        vec3 up_r = abs(n.y) < 0.92 ? vec3(0.0, 1.0, 0.0) : vec3(1.0, 0.0, 0.0);
                        vec3 tang = normalize(cross(up_r, n));
                        v_tang_view = normalize((MODELVIEW_MATRIX * vec4(tang, 0.0)).xyz);
                        v_bitang_view = normalize((MODELVIEW_MATRIX * vec4(cross(n, tang), 0.0)).xyz);
                    }
                    void fragment() {
                        float u_s = (v_uv.x - 0.5) * 2.0;
                        float au = abs(u_s);
                        float t = clamp(v_uv.y, 0.0, 1.0);
                        float comb = 0.5 + 0.5 * cos((t * 32.0 - au * 12.0) * 3.14159265);
                        float env = sin(clamp(t * 0.90 + 0.08, 0.0, 1.0) * 3.14159265);
                        float leaf_mask = (1.0 - smoothstep(env * 0.72, env + 0.06, au)) * (0.55 + 0.45 * comb);
                        float rachis = (1.0 - smoothstep(0.05, 0.14, au)) * step(t, 0.95);
                        ALPHA = clamp(max(rachis, leaf_mask), 0.0, 1.0);
                        ALPHA_SCISSOR_THRESHOLD = 0.38;
                        float h0 = erd_leaf_height(v_uv);
                        float hx = erd_leaf_height(v_uv + vec2(0.012, 0.0));
                        float hy = erd_leaf_height(v_uv + vec2(0.0, 0.012));
                        vec3 n_pert = normalize(NORMAL - normalize(v_tang_view) * ((hx - h0) * 2.1) - normalize(v_bitang_view) * ((hy - h0) * 2.1));
                        NORMAL = FRONT_FACING ? n_pert : -n_pert;

                        float is_teal = v_inst.r;
                        float pulse = 0.78 + 0.22 * sin(max(TIME, u_sim_time) * 1.4 + v_inst.g * 6.28318 + t * 3.4);
                        vec3 gold_core = vec3(0.88, 0.56, 0.12);
                        vec3 gold_tip = vec3(1.00, 0.88, 0.38);
                        vec3 teal_core = vec3(0.08, 0.54, 0.58);
                        vec3 teal_tip = vec3(0.26, 0.98, 0.88);
                        vec3 c_core = mix(gold_core, teal_core, is_teal);
                        vec3 c_tip = mix(gold_tip, teal_tip, is_teal);
                        vec3 col = mix(c_core, c_tip, smoothstep(0.20, 0.95, t));
                        ALBEDO = col * mix(0.88, 1.16, comb);
                        BACKLIGHT = c_tip * 0.65;
                        EMISSION = c_tip * (0.28 + 0.52 * smoothstep(0.35, 1.0, t)) * pulse;
                        ROUGHNESS = mix(0.62, 0.34, t);
                        SPECULAR = 0.34;
                    }
                    """
            }
        };
        mat.SetShaderParameter(UniformSphereCenter, sphereCenter);
        return mat;
    }

    private static ShaderMaterial CreateCascadingVineCurtainShaderMaterial() => new()
    {
        Shader = new Shader
        {
            Code = """
                shader_type spatial;
                render_mode depth_draw_opaque, cull_disabled, diffuse_burley;
                uniform float u_sim_time = 0.0;
                varying vec2 v_uv;
                varying vec4 v_inst;
                varying vec3 v_tang_view;
                varying vec3 v_bitang_view;
                void vertex() {
                    v_uv = UV;
                    v_inst = INSTANCE_CUSTOM;
                    float t = max(TIME, u_sim_time);
                    float w = clamp(-VERTEX.y, 0.0, 1.0);
                    float ph = dot(MODEL_MATRIX[3].xyz, vec3(0.17, 0.23, 0.19)) + v_inst.g * 6.28318;
                    VERTEX.x += (sin(t * 1.35 + ph + w * 4.2) * 0.08 + sin(t * 2.6 + ph * 1.7 + w * 7.5) * 0.028) * w;
                    VERTEX.z += (cos(t * 1.12 + ph * 1.2 + w * 3.8) * 0.065) * w;
                    vec3 n = normalize(NORMAL);
                    vec3 up_r = abs(n.y) < 0.92 ? vec3(0.0, 1.0, 0.0) : vec3(1.0, 0.0, 0.0);
                    vec3 tang = normalize(cross(up_r, n));
                    v_tang_view = normalize((MODELVIEW_MATRIX * vec4(tang, 0.0)).xyz);
                    v_bitang_view = normalize((MODELVIEW_MATRIX * vec4(cross(n, tang), 0.0)).xyz);
                }
                void fragment() {
                    if (v_uv.y < -0.05) {
                        ALPHA = 1.0;
                        float s0 = 0.5 + 0.5 * sin(v_uv.x * 24.0 + v_uv.y * 26.0);
                        vec3 n_s = normalize(NORMAL - normalize(v_tang_view) * ((s0 - 0.5) * 1.2));
                        NORMAL = FRONT_FACING ? n_s : -n_s;
                        ALBEDO = COLOR.rgb * vec3(0.72, 0.70, 0.46) * mix(0.78, 1.12, s0);
                        ROUGHNESS = 0.86;
                    } else {
                        float t = clamp(v_uv.y, 0.0, 1.0);
                        float u_s = (v_uv.x - 0.5) * 2.0;
                        float blade_w = 0.90 * pow(sin(clamp((t - 0.04) / 0.96, 0.0, 1.0) * 3.14159265), 0.62);
                        float blade = step(0.04, t) * (1.0 - smoothstep(blade_w * 0.76, blade_w + 0.03, abs(u_s)));
                        ALPHA = blade;
                        ALPHA_SCISSOR_THRESHOLD = 0.42;
                        float rib = exp(-abs(u_s) * 16.0) + 0.35 * cos((t * 22.0 - abs(u_s) * 8.0) * 3.14159265);
                        vec3 n_l = normalize(NORMAL - normalize(v_tang_view) * (rib * 0.35));
                        NORMAL = FRONT_FACING ? n_l : -n_l;
                        float tip_glow = smoothstep(0.55, 1.0, t) * v_inst.r;
                        vec3 col = COLOR.rgb * mix(vec3(0.72, 0.82, 0.52), vec3(1.06, 1.16, 0.80), t);
                        ALBEDO = col;
                        BACKLIGHT = col * 0.55;
                        EMISSION = COLOR.rgb * (tip_glow * 0.62);
                        ROUGHNESS = mix(0.66, 0.40, t);
                    }
                }
                """
        }
    };

    private void BuildPlanetoidShadowAndCryoConformalMeshes(
        out ArrayMesh? shadowMesh,
        out ArrayMesh? shadeSnowMesh,
        out ArrayMesh? glacialIceMesh,
        out ArrayMesh? frozenRiverMesh,
        MultiMesh? rimMistMm,
        MultiMesh? godRayMm,
        MultiMesh? avalancheRibbonMm,
        MultiMesh? avalanchePowderMm)
    {
        shadowMesh = null;
        shadeSnowMesh = null;
        glacialIceMesh = null;
        frozenRiverMesh = null;

        int pCount = _radialPlanetoidField.Count;
        if (pCount <= 0 || _radialHollowConfig.InnerRadius < 40.0f)
        {
            if (rimMistMm != null) rimMistMm.VisibleInstanceCount = 0;
            if (godRayMm != null) godRayMm.VisibleInstanceCount = 0;
            if (avalancheRibbonMm != null) avalancheRibbonMm.VisibleInstanceCount = 0;
            if (avalanchePowderMm != null) avalanchePowderMm.VisibleInstanceCount = 0;
            return;
        }

        GVector3 sphereCenter = new(_radialHollowConfig.SphereCenter.X, _radialHollowConfig.SphereCenter.Y, _radialHollowConfig.SphereCenter.Z);
        System.Numerics.Vector3 sc = _radialHollowConfig.SphereCenter;
        float innerR = _radialHollowConfig.InnerRadius;
        float waterTableR = innerR + 0.35f;

        var stShadow = new SurfaceTool(); stShadow.Begin(Mesh.PrimitiveType.Triangles); int shTris = 0;
        var stSnow = new SurfaceTool(); stSnow.Begin(Mesh.PrimitiveType.Triangles); int snTris = 0;
        var stIce = new SurfaceTool(); stIce.Begin(Mesh.PrimitiveType.Triangles); int icTris = 0;
        var stRiver = new SurfaceTool(); stRiver.Begin(Mesh.PrimitiveType.Triangles); int rvTris = 0;
        int mistVis = 0, rayVis = 0, avRibVis = 0, avPowVis = 0;
        int maxMist = rimMistMm?.InstanceCount ?? 0, maxRay = godRayMm?.InstanceCount ?? 0;
        int maxAvRib = avalancheRibbonMm?.InstanceCount ?? 0, maxAvPow = avalanchePowderMm?.InstanceCount ?? 0;
        EnsureRadialPlanetoidCryoInitialized(prewarmTicks: 180);

        const int rings = 10, sectors = 24;
        var gridPosShadow = new GVector3[rings + 1, sectors];
        var gridPosSnow = new GVector3[rings + 1, sectors];
        var gridPosRiver = new GVector3[rings + 1, sectors];
        var gridLocalR = new float[rings + 1, sectors];
        var gridSlopeDot = new float[rings + 1, sectors];
        var gridUp = new GVector3[rings + 1, sectors];
        var gridDownhill = new GVector3[rings + 1, sectors];
        var gridCryo = new CryoColumnSample[rings + 1, sectors];

        for (int pIdx = 0; pIdx < pCount; pIdx++)
        {
            FloatingPlanetoidEntry p = _radialPlanetoidField.GetEntry(pIdx);
            GVector3 pCenter = new(p.Center.X, p.Center.Y, p.Center.Z);
            GVector3 toP = pCenter - sphereCenter;
            float distToP = toP.Length();
            if (distToP < 1.0f) continue;

            GVector3 rayDir = toP / distToP; // Dragon Sun -> Planetoid -> Hollow Earth shell
            System.Numerics.Vector3 sRayDir = new(rayDir.X, rayDir.Y, rayDir.Z);
            float centerShellR = HollowSphereGenerator.EvaluateLocalInnerRadius(in _radialHollowConfig, sRayDir);
            float pR = p.EffectiveOuterRadius;
            float projUmbraR = Math.Clamp(pR * (centerShellR / distToP), pR * 1.05f, innerR * 0.42f);
            float maxAngularRad = (projUmbraR * 1.48f) / MathF.Max(1.0f, centerShellR);

            GVector3 upCenter = -rayDir;
            GVector3 refFwd = MathF.Abs(upCenter.Y) < 0.9f ? GVector3.Forward : GVector3.Right;
            GVector3 t1 = refFwd.Cross(upCenter).Normalized();
            GVector3 t2 = upCenter.Cross(t1).Normalized();

            // 1) Rising Rim Mist plumes + 2) Volumetric God-Ray shafts streaming past planetoid rim toward shell
            if (rimMistMm != null)
            {
                const int mistPerPlanetoid = 12;
                for (int m = 0; m < mistPerPlanetoid && mistVis < maxMist; m++)
                {
                    float az = (TwoPiTrees * m) / mistPerPlanetoid + pIdx * 0.47f;
                    GVector3 rimDir = (t1 * MathF.Cos(az) + t2 * MathF.Sin(az)).Normalized();
                    GVector3 rimPos = pCenter + rimDir * (pR * 0.98f) + upCenter * (pR * ((m & 1) == 0 ? 0.08f : -0.14f));
                    GVector3 probe = rimPos + rayDir * (pR * 2.5f);
                    _radialPlanetoidField.EvaluatePlanetoidSunShadow01(new System.Numerics.Vector3(probe.X, probe.Y, probe.Z), _radialHollowConfig.SphereCenter, out float rimMist01, out _);
                    Basis mBasis = new Basis(rimDir.Cross(upCenter).Normalized(), upCenter, rimDir).ScaledLocal(new GVector3(pR * 0.62f, pR * 0.48f, pR * 0.62f));
                    rimMistMm.SetInstanceTransform(mistVis, new Transform3D(mBasis, rimPos));
                    rimMistMm.SetInstanceColor(mistVis, new GColor(0.76f, 0.90f, 0.98f, 0.35f + 0.45f * rimMist01));
                    rimMistMm.SetInstanceCustomData(mistVis++, new GColor((m % 6) / 6.0f, (pIdx % 5) * 0.2f, MathF.Max(0.45f, rimMist01), 1.0f));
                }
            }
            if (godRayMm != null)
            {
                const int raysPerPlanetoid = 10;
                float rayLen = MathF.Max(40.0f, centerShellR - distToP + pR * 0.35f), shaftW = Math.Clamp(pR * 0.38f, 6.0f, 48.0f);
                for (int g = 0; g < raysPerPlanetoid && rayVis < maxRay; g++)
                {
                    float az = (TwoPiTrees * g) / raysPerPlanetoid + pIdx * 0.33f;
                    GVector3 rimDir = (t1 * MathF.Cos(az) + t2 * MathF.Sin(az)).Normalized();
                    GVector3 rimAnchor = pCenter + rimDir * (pR * 1.02f);
                    GVector3 probe = rimAnchor + rayDir * (pR * 2.5f);
                    PlanetoidShadowAndCryoEngine.EvaluatePlanetoidSunShadow01(in _radialPlanetoidField, new System.Numerics.Vector3(probe.X, probe.Y, probe.Z), _radialHollowConfig.SphereCenter, out _, out float godRay01);
                    GVector3 bUp = -(rimAnchor - sphereCenter).Normalized();
                    GVector3 bSide = rimDir.Cross(bUp); bSide = (bSide.LengthSquared() < 1e-5f ? t1 : bSide).Normalized();
                    Basis rBasis = new Basis(bSide, bUp, bSide.Cross(bUp).Normalized()).ScaledLocal(new GVector3(shaftW, rayLen, shaftW));
                    godRayMm.SetInstanceTransform(rayVis, new Transform3D(rBasis, rimAnchor));
                    godRayMm.SetInstanceColor(rayVis, new GColor(1.0f, 0.88f, 0.58f, 0.28f + 0.42f * godRay01));
                    godRayMm.SetInstanceCustomData(rayVis++, new GColor((g % 5) * 0.2f, pR / 100.0f, MathF.Max(0.45f, godRay01), 1.0f));
                }
            }
            // 3) Sample terrain shell grid + PlanetoidShadowAndCryoEngine column states
            for (int r = 0; r <= rings; r++)
            {
                float rFrac = r / (float)rings, ang = rFrac * maxAngularRad, cosA = MathF.Cos(ang), sinA = MathF.Sin(ang);
                for (int s = 0; s < sectors; s++)
                {
                    float phi = (TwoPiTrees * s) / sectors;
                    GVector3 sampleDir = (rayDir * cosA + (t1 * MathF.Cos(phi) + t2 * MathF.Sin(phi)) * sinA).Normalized();
                    System.Numerics.Vector3 sDir = new(sampleDir.X, sampleDir.Y, sampleDir.Z);
                    float localR = HollowSphereGenerator.EvaluateLocalInnerRadius(in _radialHollowConfig, sDir);
                    GVector3 up = -sampleDir, surfPos = sphereCenter + sampleDir * localR;
                    System.Numerics.Vector3 sSurfPos = new(surfPos.X, surfPos.Y, surfPos.Z);
                    System.Numerics.Vector3 sNorm = HollowSphereGenerator.EvaluateSdfNormal(sSurfPos, in _radialHollowConfig);
                    GVector3 gNorm = new(sNorm.X, sNorm.Y, sNorm.Z);
                    float slopeDot = Math.Clamp(gNorm.Dot(up), 0.1f, 1.0f), slopeSin = MathF.Sqrt(MathF.Max(0f, 1f - slopeDot * slopeDot));
                    GVector3 tangent = gNorm - up * slopeDot, dh = tangent.LengthSquared() > 1e-5f ? tangent.Normalized() : t1;
                    gridLocalR[r, s] = localR; gridSlopeDot[r, s] = slopeDot; gridUp[r, s] = up; gridDownhill[r, s] = dh;
                    gridPosShadow[r, s] = surfPos + up * 0.42f;
                    gridPosSnow[r, s] = surfPos + up * (0.20f + (1.0f - rFrac) * 0.14f);
                    gridPosRiver[r, s] = sphereCenter + sampleDir * (waterTableR - 0.10f);
                    gridCryo[r, s] = _radialPlanetoidCryoEngine.EvaluateCryoColumn(sSurfPos, in _radialPlanetoidField, slopeSin, new System.Numerics.Vector3(dh.X, dh.Y, dh.Z), isRiverWaterway: localR > waterTableR - 0.55f);
                }
            }
            // Emit Shadow Projection, Shade-Snow, Glacial Ice Seracs, Frozen Rivers & Avalanches
            for (int r = 0; r < rings; r++)
            {
                float rf0 = r / (float)rings, rf1 = (r + 1) / (float)rings;
                for (int s = 0; s < sectors; s++)
                {
                    int sNext = (s + 1) % sectors;
                    float sf0 = s / (float)sectors, sf1 = (s + 1) / (float)sectors;
                    GVector3 shA = gridPosShadow[r, s], shB = gridPosShadow[r, sNext], shC = gridPosShadow[r + 1, sNext], shD = gridPosShadow[r + 1, s];
                    GVector3 nAvg = ((gridUp[r, s] + gridUp[r, sNext] + gridUp[r + 1, sNext] + gridUp[r + 1, s]) * 0.25f).Normalized();
                    float umbra0 = Math.Clamp(MathF.Max(gridCryo[r, s].Shadow01, (1.0f - rf0) * 0.25f), 0f, 1f);
                    float umbra1 = Math.Clamp(MathF.Max(gridCryo[r + 1, s].Shadow01, (1.0f - rf1) * 0.25f), 0f, 1f);
                    GColor shC0 = new(0.05f, 0.09f, 0.18f, umbra0 * 0.90f), shC1 = new(0.05f, 0.09f, 0.18f, umbra1 * 0.90f);
                    EmitTriCwUv(stShadow, shA, shC, shB, nAvg, nAvg, nAvg, shC0, shC1, shC0, new GVector2(rf0, sf0), new GVector2(rf1, sf1), new GVector2(rf0, sf1));
                    EmitTriCwUv(stShadow, shA, shD, shC, nAvg, nAvg, nAvg, shC0, shC1, shC1, new GVector2(rf0, sf0), new GVector2(rf1, sf0), new GVector2(rf1, sf1));
                    shTris += 2;
                    bool dry00 = gridLocalR[r, s] <= waterTableR + 0.15f, dry10 = gridLocalR[r, sNext] <= waterTableR + 0.15f;
                    bool dry11 = gridLocalR[r + 1, sNext] <= waterTableR + 0.15f, dry01 = gridLocalR[r + 1, s] <= waterTableR + 0.15f;
                    if ((gridCryo[r, s].SnowThicknessMeters > 0.05f || rf0 < 0.78f) && (dry00 || dry10 || dry11 || dry01))
                    {
                        float snow0 = Math.Clamp(MathF.Max(gridCryo[r, s].SnowThicknessMeters * 1.4f, (0.82f - rf0) * 1.25f), 0f, 1f) * (dry00 ? 1f : 0f);
                        float snow1 = Math.Clamp(MathF.Max(gridCryo[r + 1, s].SnowThicknessMeters * 1.4f, (0.82f - rf1) * 1.25f), 0f, 1f) * (dry01 ? 1f : 0f);
                        GColor sn00 = new(0.86f, 0.92f, 0.99f, snow0), sn10 = new(0.86f, 0.92f, 0.99f, dry10 ? snow0 : 0f);
                        GColor sn11 = new(0.86f, 0.92f, 0.99f, dry11 ? snow1 : 0f), sn01 = new(0.86f, 0.92f, 0.99f, snow1);
                        EmitTriCwUv(stSnow, gridPosSnow[r, s], gridPosSnow[r + 1, sNext], gridPosSnow[r, sNext], nAvg, nAvg, nAvg, sn00, sn11, sn10, new GVector2(rf0, sf0), new GVector2(rf1, sf1), new GVector2(rf0, sf1));
                        EmitTriCwUv(stSnow, gridPosSnow[r, s], gridPosSnow[r + 1, s], gridPosSnow[r + 1, sNext], nAvg, nAvg, nAvg, sn00, sn01, sn11, new GVector2(rf0, sf0), new GVector2(rf1, sf0), new GVector2(rf1, sf1));
                        snTris += 2;
                    }
                    if ((gridCryo[r, s].CompressedIceMeters > 0.02f || (r >= 1 && r <= 4 && gridCryo[r, s].Shadow01 > 0.50f)) && (s % 4) == 0 && dry00 && gridSlopeDot[r, s] > 0.55f)
                    {
                        GVector3 icePos = gridPosSnow[r, s] + gridUp[r, s] * 0.28f;
                        float iceW = Math.Clamp(projUmbraR * 0.09f, 1.4f, 6.5f);
                        float iceH = iceW * (0.65f + Math.Clamp(gridCryo[r, s].CompressedIceMeters, 0f, 1f) * 0.55f + (s % 3) * 0.16f);
                        EmitFacetedBoxCw(stIce, icePos, new GVector3(iceW, iceH, iceW * 0.72f), sf0 * TwoPiTrees + pIdx, 0.14f, new GColor(0.28f, 0.64f, 0.88f), new GColor(0.74f, 0.94f, 1.0f), 0.58f);
                        icTris += 12;
                    }
                    if (!dry00 || !dry10 || !dry11 || !dry01)
                    {
                        float crustA = Math.Clamp(MathF.Max(gridCryo[r, s].IceCrustThicknessMeters * 1.4f, gridCryo[r, s].Shadow01 * 0.92f), 0.25f, 0.96f);
                        GColor rCol = new(0.56f, 0.86f, 0.98f, crustA);
                        EmitTriCwUv(stRiver, gridPosRiver[r, s], gridPosRiver[r + 1, sNext], gridPosRiver[r, sNext], nAvg, nAvg, nAvg, rCol, rCol, rCol, new GVector2(rf0, sf0), new GVector2(rf1, sf1), new GVector2(rf0, sf1));
                        EmitTriCwUv(stRiver, gridPosRiver[r, s], gridPosRiver[r + 1, s], gridPosRiver[r + 1, sNext], nAvg, nAvg, nAvg, rCol, rCol, rCol, new GVector2(rf0, sf0), new GVector2(rf1, sf0), new GVector2(rf1, sf1));
                        rvTris += 2;
                    }
                    if ((gridCryo[r, s].AvalancheActive || (r >= 2 && r <= 6 && gridSlopeDot[r, s] < 0.84f)) && (s % 6) == 0 && dry00 && avRibVis < maxAvRib && avPowVis < maxAvPow)
                    {
                        GVector3 avUp = gridUp[r, s];
                        GVector3 dh = gridCryo[r, s].SlideDirection.LengthSquared() > 1e-5f ? new GVector3(gridCryo[r, s].SlideDirection.X, gridCryo[r, s].SlideDirection.Y, gridCryo[r, s].SlideDirection.Z).Normalized() : gridDownhill[r, s];
                        GVector3 avRight = dh.Cross(avUp).Normalized();
                        float chuteLen = Math.Clamp(projUmbraR * 0.26f, 6.0f, 34.0f), chuteW = Math.Clamp(chuteLen * 0.24f, 1.8f, 8.5f);
                        Basis avBasis = new Basis(avRight, avUp, dh).ScaledLocal(new GVector3(chuteW, chuteW * 0.42f, chuteLen));
                        GVector3 avOrigin = gridPosSnow[r, s] + avUp * 0.45f;
                        avalancheRibbonMm!.SetInstanceTransform(avRibVis, new Transform3D(avBasis, avOrigin));
                        avalancheRibbonMm.SetInstanceColor(avRibVis, new GColor(0.92f, 0.96f, 1.0f, 0.78f));
                        avalancheRibbonMm.SetInstanceCustomData(avRibVis++, new GColor((pIdx * 0.31f + sf0) % 1.0f, 1.0f, 0.0f, 1.0f));
                        Basis pBasis = new Basis(avRight, avUp, dh).ScaledLocal(new GVector3(chuteW * 1.15f, chuteW * 0.85f, chuteW * 1.35f));
                        avalanchePowderMm!.SetInstanceTransform(avPowVis, new Transform3D(pBasis, avOrigin + dh * (chuteLen * 0.45f) + avUp * (chuteW * 0.35f)));
                        avalanchePowderMm.SetInstanceColor(avPowVis, new GColor(0.94f, 0.98f, 1.0f, 0.65f));
                        avalanchePowderMm.SetInstanceCustomData(avPowVis++, new GColor((pIdx * 0.19f + sf0) % 1.0f, chuteLen * 0.35f, 1.0f, 1.0f));
                    }
                }
            }
        }

        if (shTris > 0) shadowMesh = stShadow.Commit();
        if (snTris > 0) shadeSnowMesh = stSnow.Commit();
        if (icTris > 0) glacialIceMesh = stIce.Commit();
        if (rvTris > 0) frozenRiverMesh = stRiver.Commit();
        if (rimMistMm != null) rimMistMm.VisibleInstanceCount = mistVis;
        if (godRayMm != null) godRayMm.VisibleInstanceCount = rayVis;
        if (avalancheRibbonMm != null) avalancheRibbonMm.VisibleInstanceCount = avRibVis;
        if (avalanchePowderMm != null) avalanchePowderMm.VisibleInstanceCount = avPowVis;
    }

    private static ArrayMesh BuildPlanetoidRimMistPlumeMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        for (int p = 0; p < 2; p++)
        {
            float yaw = p * (MathF.PI * 0.5f);
            Basis r = new(GVector3.Up, yaw);
            GVector3 a = r * new GVector3(-1f, -0.5f, 0f), b = r * new GVector3(1f, -0.5f, 0f);
            GVector3 c = r * new GVector3(1f, 0.7f, 0f), d = r * new GVector3(-1f, 0.7f, 0f);
            GVector3 n = (r * GVector3.Back).Normalized();
            EmitTriCwUv(st, a, c, b, n, n, n, Colors.White, Colors.White, Colors.White, new GVector2(0f, 0f), new GVector2(1f, 1f), new GVector2(1f, 0f));
            EmitTriCwUv(st, a, d, c, n, n, n, Colors.White, Colors.White, Colors.White, new GVector2(0f, 0f), new GVector2(0f, 1f), new GVector2(1f, 1f));
        }
        return st.Commit();
    }

    private static ArrayMesh BuildPlanetoidGodRayShaftMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        const int sides = 6;
        const float topR = 0.24f, botR = 0.62f;
        for (int s = 0; s < sides; s++)
        {
            float a0 = (TwoPiTrees * s) / sides, a1 = (TwoPiTrees * (s + 1)) / sides;
            GVector3 t0 = new(MathF.Cos(a0) * topR, 0f, MathF.Sin(a0) * topR);
            GVector3 t1 = new(MathF.Cos(a1) * topR, 0f, MathF.Sin(a1) * topR);
            GVector3 b0 = new(MathF.Cos(a0) * botR, -1f, MathF.Sin(a0) * botR);
            GVector3 b1 = new(MathF.Cos(a1) * botR, -1f, MathF.Sin(a1) * botR);
            GVector3 n0 = new(MathF.Cos(a0), 0f, MathF.Sin(a0)), n1 = new(MathF.Cos(a1), 0f, MathF.Sin(a1));
            float u0 = s / (float)sides, u1 = (s + 1) / (float)sides;
            EmitTriCwUv(st, t0, b1, t1, n0, n1, n1, Colors.White, Colors.White, Colors.White, new GVector2(u0, 0f), new GVector2(u1, 1f), new GVector2(u1, 0f));
            EmitTriCwUv(st, t0, b0, b1, n0, n0, n1, Colors.White, Colors.White, Colors.White, new GVector2(u0, 0f), new GVector2(u0, 1f), new GVector2(u1, 1f));
        }
        return st.Commit();
    }

    private static ArrayMesh BuildAvalancheSnowRibbonMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        const int segs = 6;
        for (int i = 0; i < segs; i++)
        {
            float z0 = i / (float)segs, z1 = (i + 1) / (float)segs;
            float w0 = 0.28f + 0.34f * MathF.Sin(z0 * MathF.PI), w1 = 0.28f + 0.34f * MathF.Sin(z1 * MathF.PI);
            float h0 = 0.22f * MathF.Sin(z0 * MathF.PI), h1 = 0.22f * MathF.Sin(z1 * MathF.PI);
            GVector3 a = new(-w0, h0, z0), b = new(w0, h0, z0), c = new(w1, h1, z1), d = new(-w1, h1, z1);
            EmitTriCwUv(st, a, c, b, GVector3.Up, GVector3.Up, GVector3.Up, Colors.White, Colors.White, Colors.White, new GVector2(0f, z0), new GVector2(1f, z1), new GVector2(1f, z0));
            EmitTriCwUv(st, a, d, c, GVector3.Up, GVector3.Up, GVector3.Up, Colors.White, Colors.White, Colors.White, new GVector2(0f, z0), new GVector2(0f, z1), new GVector2(1f, z1));
        }
        return st.Commit();
    }

    private static ArrayMesh BuildAvalanchePowderPuffMesh() => BuildPlanetoidRimMistPlumeMesh();

    private static ShaderMaterial CreatePlanetoidShadowVeilShaderMaterial() => new()
    {
        Shader = new Shader
        {
            Code = """
                shader_type spatial;
                render_mode blend_mix, depth_draw_never, cull_disabled, unshaded;
                uniform float u_sim_time = 0.0;
                varying vec3 v_world_pos;
                void vertex() { v_world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz; }
                void fragment() {
                    float t = max(TIME, u_sim_time);
                    float swirl = 0.88 + 0.12 * sin(v_world_pos.x * 0.025 + t * 0.18) * cos(v_world_pos.z * 0.025 - t * 0.14);
                    float penumbra = smoothstep(0.0, 0.85, COLOR.a) * swirl;
                    ALBEDO = vec3(0.03, 0.06, 0.13);
                    ALPHA = clamp(penumbra * 0.62, 0.0, 0.62);
                }
                """
        }
    };

    private const string CryoGlslNoise = """
        float cryo_hash(vec3 p) { p = fract(p * 0.1031); p += dot(p, p.yzx + 33.33); return fract((p.x + p.y) * p.z); }
        float cryo_noise(vec3 p) {
            vec3 i = floor(p), f = fract(p); f = f * f * (3.0 - 2.0 * f);
            return mix(mix(mix(cryo_hash(i), cryo_hash(i + vec3(1,0,0)), f.x), mix(cryo_hash(i + vec3(0,1,0)), cryo_hash(i + vec3(1,1,0)), f.x), f.y),
                       mix(mix(cryo_hash(i + vec3(0,0,1)), cryo_hash(i + vec3(1,0,1)), f.x), mix(cryo_hash(i + vec3(0,1,1)), cryo_hash(i + vec3(1,1,1)), f.x), f.y), f.z);
        }
        float cryo_fbm(vec3 p) { return cryo_noise(p) * 0.52 + cryo_noise(p * 2.21) * 0.28 + cryo_noise(p * 4.71) * 0.14 + cryo_noise(p * 9.53) * 0.06; }
        """;

    private static ShaderMaterial CreatePlanetoidShadeSnowShaderMaterial(GVector3 sphereCenter)
    {
        var mat = new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = $$"""
                    shader_type spatial;
                    render_mode blend_mix, depth_draw_opaque, cull_back, diffuse_burley;
                    uniform vec3 u_sphere_center = vec3(0.0);
                    uniform float u_sim_time = 0.0;
                    varying vec3 v_world_pos;
                    varying vec3 v_world_n;
                    {{CryoGlslNoise}}
                    void vertex() {
                        v_world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
                        v_world_n = normalize((MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz);
                    }
                    void fragment() {
                        vec3 wn = normalize(v_world_n);
                        vec3 t = normalize(cross(abs(wn.y) < 0.9 ? vec3(0.0, 1.0, 0.0) : vec3(1.0, 0.0, 0.0), wn));
                        vec3 b = normalize(cross(wn, t));
                        float h0 = cryo_fbm(v_world_pos * 0.42);
                        float hx = cryo_fbm(v_world_pos * 0.42 + t * 0.09);
                        float hz = cryo_fbm(v_world_pos * 0.42 + b * 0.09);
                        NORMAL = normalize((VIEW_MATRIX * vec4(normalize(wn + t * ((h0 - hx) * 1.9) + b * ((h0 - hz) * 1.9)), 0.0)).xyz);
                        float sparkle = pow(cryo_noise(v_world_pos * 3.8 + vec3(u_sim_time * 0.05)), 6.0);
                        float edge = smoothstep(0.08, 0.52, COLOR.a * (0.72 + 0.48 * h0));
                        ALBEDO = mix(vec3(0.68, 0.80, 0.95), vec3(0.95, 0.98, 1.0), h0 * 0.65 + 0.35);
                        EMISSION = vec3(0.55, 0.78, 0.98) * (sparkle * 0.35);
                        ROUGHNESS = mix(0.68, 0.34, sparkle);
                        SPECULAR = 0.45;
                        ALPHA = edge;
                    }
                    """
            }
        };
        mat.SetShaderParameter(UniformSphereCenter, sphereCenter);
        return mat;
    }

    private static ShaderMaterial CreatePlanetoidGlacialIceShaderMaterial(GVector3 sphereCenter)
    {
        var mat = new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = $$"""
                    shader_type spatial;
                    render_mode depth_draw_opaque, cull_back, diffuse_burley;
                    uniform vec3 u_sphere_center = vec3(0.0);
                    varying vec3 v_world_pos;
                    varying vec3 v_world_n;
                    {{CryoGlslNoise}}
                    void vertex() {
                        v_world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
                        v_world_n = normalize((MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz);
                    }
                    void fragment() {
                        vec3 wn = normalize(v_world_n);
                        vec3 t = normalize(cross(abs(wn.y) < 0.9 ? vec3(0.0, 1.0, 0.0) : vec3(1.0, 0.0, 0.0), wn));
                        vec3 b = normalize(cross(wn, t));
                        float h0 = cryo_fbm(v_world_pos * 0.65);
                        float hx = cryo_fbm(v_world_pos * 0.65 + t * 0.08);
                        float hz = cryo_fbm(v_world_pos * 0.65 + b * 0.08);
                        NORMAL = normalize((VIEW_MATRIX * vec4(normalize(wn + t * ((h0 - hx) * 2.3) + b * ((h0 - hz) * 2.3)), 0.0)).xyz);
                        float fres = pow(1.0 - clamp(dot(NORMAL, normalize(VIEW)), 0.0, 1.0), 2.4);
                        vec3 deep_ice = vec3(0.10, 0.42, 0.72);
                        vec3 frost_edge = vec3(0.76, 0.96, 1.0);
                        ALBEDO = mix(deep_ice, frost_edge, clamp(fres * 0.75 + h0 * 0.35, 0.0, 1.0));
                        EMISSION = vec3(0.08, 0.36, 0.58) * (0.18 + 0.32 * fres);
                        ROUGHNESS = mix(0.14, 0.36, h0);
                        SPECULAR = 0.85;
                    }
                    """
            }
        };
        mat.SetShaderParameter(UniformSphereCenter, sphereCenter);
        return mat;
    }

    private static ShaderMaterial CreatePlanetoidFrozenRiverShaderMaterial(GVector3 sphereCenter)
    {
        var mat = new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = $$"""
                    shader_type spatial;
                    render_mode blend_mix, depth_draw_opaque, cull_back, diffuse_burley;
                    uniform vec3 u_sphere_center = vec3(0.0);
                    uniform float u_sim_time = 0.0;
                    varying vec3 v_world_pos;
                    varying vec3 v_world_n;
                    {{CryoGlslNoise}}
                    void vertex() {
                        v_world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
                        v_world_n = normalize((MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz);
                    }
                    void fragment() {
                        vec3 wn = normalize(v_world_n);
                        vec3 t = normalize(cross(abs(wn.y) < 0.9 ? vec3(0.0, 1.0, 0.0) : vec3(1.0, 0.0, 0.0), wn));
                        vec3 b = normalize(cross(wn, t));
                        float n0 = cryo_noise(v_world_pos * 0.55);
                        float crack = pow(1.0 - abs(cryo_noise(v_world_pos * 1.15) * 2.0 - 1.0), 4.0);
                        float h0 = n0 * 0.6 + crack * 0.4;
                        float hx = cryo_noise(v_world_pos * 0.55 + t * 0.08) * 0.6;
                        float hz = cryo_noise(v_world_pos * 0.55 + b * 0.08) * 0.6;
                        NORMAL = normalize((VIEW_MATRIX * vec4(normalize(wn + t * ((h0 - hx) * 1.8) + b * ((h0 - hz) * 1.8)), 0.0)).xyz);
                        float glint = 0.86 + 0.14 * sin(max(TIME, u_sim_time) * 0.8 + v_world_pos.x * 0.12);
                        vec3 col = mix(vec3(0.24, 0.62, 0.88), vec3(0.84, 0.96, 1.0), clamp(crack * 0.72 + n0 * 0.35, 0.0, 1.0));
                        ALBEDO = col * glint;
                        EMISSION = vec3(0.14, 0.42, 0.64) * (0.12 + crack * 0.25);
                        ROUGHNESS = mix(0.12, 0.42, crack);
                        SPECULAR = 0.90;
                        ALPHA = clamp(COLOR.a * 0.88, 0.0, 0.92);
                    }
                    """
            }
        };
        mat.SetShaderParameter(UniformSphereCenter, sphereCenter);
        return mat;
    }

    private static ShaderMaterial CreatePlanetoidRimMistShaderMaterial() => new()
    {
        Shader = new Shader
        {
            Code = $$"""
                shader_type spatial;
                render_mode blend_mix, depth_draw_never, cull_disabled, unshaded;
                uniform float u_sim_time = 0.0;
                varying vec3 v_world_pos;
                varying vec4 v_inst;
                {{CryoGlslNoise}}
                void vertex() {
                    v_inst = INSTANCE_CUSTOM;
                    float t = max(TIME, u_sim_time);
                    VERTEX.y += fract(t * 0.18 + v_inst.r) * 0.45;
                    VERTEX.x += sin(t * 0.55 + v_inst.g * 6.28) * 0.18;
                    v_world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
                }
                void fragment() {
                    float t = max(TIME, u_sim_time);
                    float edge = smoothstep(0.0, 0.25, UV.x) * smoothstep(1.0, 0.75, UV.x) * smoothstep(0.0, 0.25, UV.y) * smoothstep(1.0, 0.35, UV.y);
                    float wisp = cryo_noise(v_world_pos * 0.08 + vec3(t * 0.15, -t * 0.22, t * 0.10));
                    float ndv = abs(dot(normalize(NORMAL), normalize(VIEW)));
                    ALBEDO = mix(COLOR.rgb, vec3(0.86, 0.96, 1.0), wisp * 0.55);
                    ALPHA = clamp(edge * wisp * smoothstep(0.10, 0.45, ndv) * 0.28, 0.0, 0.28);
                }
                """
        }
    };

    private static ShaderMaterial CreatePlanetoidGodRayShaderMaterial() => new()
    {
        Shader = new Shader
        {
            Code = """
                shader_type spatial;
                render_mode blend_add, depth_draw_never, cull_disabled, unshaded;
                uniform float u_sim_time = 0.0;
                varying vec3 v_world_pos;
                varying vec4 v_inst;
                void vertex() {
                    v_inst = INSTANCE_CUSTOM;
                    v_world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
                }
                void fragment() {
                    float t = max(TIME, u_sim_time);
                    float ndv = pow(clamp(abs(dot(normalize(NORMAL), normalize(VIEW))), 0.0, 1.0), 1.65);
                    float beam_len_fade = smoothstep(0.0, 0.14, UV.y) * smoothstep(1.0, 0.22, UV.y);
                    float shimmer = 0.68 + 0.32 * sin(UV.x * 18.8495 + t * 0.85 + v_inst.r * 6.28318);
                    float mote = 0.78 + 0.22 * sin(UV.y * 28.0 - t * 1.45 + v_inst.r * 9.0);
                    vec3 beam_col = mix(vec3(1.00, 0.86, 0.52), vec3(0.56, 0.88, 0.96), UV.y * 0.72);
                    ALBEDO = beam_col * shimmer * mote;
                    ALPHA = clamp(ndv * beam_len_fade * shimmer * 0.19, 0.0, 0.20);
                }
                """
        }
    };

    private static ShaderMaterial CreateAvalancheRibbonShaderMaterial() => new()
    {
        Shader = new Shader
        {
            Code = """
                shader_type spatial;
                render_mode blend_mix, depth_draw_never, cull_disabled, unshaded;
                uniform float u_sim_time = 0.0;
                varying vec4 v_inst;
                void vertex() {
                    v_inst = INSTANCE_CUSTOM;
                    float t = max(TIME, u_sim_time);
                    VERTEX.y += sin(UV.y * 9.42 - t * 4.5 + v_inst.r * 6.28) * 0.12;
                }
                void fragment() {
                    float t = max(TIME, u_sim_time);
                    float edge = smoothstep(0.0, 0.32, UV.x) * smoothstep(1.0, 0.68, UV.x) * smoothstep(0.0, 0.18, UV.y) * smoothstep(1.0, 0.72, UV.y);
                    float streak = 0.55 + 0.45 * sin(UV.y * 22.0 - t * 6.5 + sin(UV.x * 12.0));
                    ALBEDO = mix(vec3(0.82, 0.92, 1.0), vec3(1.0, 1.0, 1.0), streak);
                    ALPHA = clamp(edge * streak * 0.68, 0.0, 0.70);
                }
                """
        }
    };

    private static ShaderMaterial CreateAvalanchePowderShaderMaterial() => new()
    {
        Shader = new Shader
        {
            Code = """
                shader_type spatial;
                render_mode blend_mix, depth_draw_never, cull_disabled, unshaded;
                uniform float u_sim_time = 0.0;
                varying vec4 v_inst;
                void vertex() {
                    v_inst = INSTANCE_CUSTOM;
                    float t = max(TIME, u_sim_time);
                    float cycle = fract(t * 0.42 + v_inst.r);
                    VERTEX.z += (cycle - 0.5) * 1.4;
                    VERTEX.y += sin(cycle * 3.14159265) * 0.45;
                }
                void fragment() {
                    float radial = smoothstep(1.0, 0.18, length((UV - 0.5) * 2.0));
                    float ndv = smoothstep(0.08, 0.48, abs(dot(normalize(NORMAL), normalize(VIEW))));
                    ALBEDO = vec3(0.92, 0.97, 1.0);
                    ALPHA = clamp(radial * ndv * 0.36, 0.0, 0.38);
                }
                """
        }
    };
}
