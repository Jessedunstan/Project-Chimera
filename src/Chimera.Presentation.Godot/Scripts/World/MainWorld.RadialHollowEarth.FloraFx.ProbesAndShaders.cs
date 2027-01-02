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
}
