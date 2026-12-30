using System;
using Chimera.Core.HollowEarthRadial;
using Chimera.Core.Voxels;
using Godot;
using GColor = Godot.Color;
using GVector2 = Godot.Vector2;
using GVector3 = Godot.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// High-detail foreground flora shaders, 0–180m LOD0 octagonal leaf-cluster cards,
/// airborne low-crawling Amethyst Crystal Grove mist volumes,
/// 24-light mushroom/amethyst ground-illumination pool (with closest-light shadows),
/// and radial creature/understory shadow + organic motion sync for Radial Hollow Earth.
/// Allocates 0 bytes in steady-state frame updates.
/// </summary>
public partial class MainWorld
{
    private const int MushroomLightPoolSize = 24;
    private const int MaxShadowedMushroomLights = 4;
    private const float MushroomLightShadowFadeStartMeters = 22.0f;
    private const float MushroomLightShadowMaxDistMeters = 34.0f;
    private const int MaxLod0LeafCards = 8192;
    private const int MaxActiveLod0LeafTrees = 256;
    private const int MaxAmethystMistVolumes = 640;
    private const float Lod0LeafDistanceMeters = 180.0f;
    private const float Lod0LeafFadeStartMeters = 148.0f;
    private const float MushroomLightFadeStartMeters = 36.0f;
    private const float MushroomLightFadeEndMeters = 54.0f;
    private const float AmethystMistGridCellMeters = 7.5f;
    private const int AmethystMistGridHalfCells = 10;
    private const float AmethystMistFadeStartMeters = 58.0f;
    private const float AmethystMistMaxDistanceMeters = 78.0f;
    private const float GoldenAngleRad = 2.39996323f;
    private static readonly StringName UniformSphereCenter = new("u_sphere_center");

    private MultiMesh? _radialLeafCardMultiMesh;
    private MultiMeshInstance3D? _radialLeafCardMultiMeshInst;
    private ShaderMaterial? _radialLeafCardMaterial;
    private ShaderMaterial? _radialCanopyMaterial;
    private ShaderMaterial? _radialMushroomMaterial;
    private MultiMesh? _radialAmethystMistMultiMesh;
    private MultiMeshInstance3D? _radialAmethystMistMultiMeshInst;
    private ShaderMaterial? _radialAmethystMistMaterial;
    private MultiMesh? _radialSurfaceBoulderMultiMesh;
    private MultiMeshInstance3D? _radialSurfaceBoulderMultiMeshInst;
    private ShaderMaterial? _radialSurfaceBoulderMaterial;
    private readonly OmniLight3D?[] _mushroomLightPool = new OmniLight3D?[MushroomLightPoolSize];

    private int[] _lod0LeafTreeSlots = Array.Empty<int>();
    private int _lod0LeafTreeSlotCount;
    private int[] _mushroomCapSlots = Array.Empty<int>();
    private int _mushroomCapSlotCount;
    private int[] _amethystCrystalSlots = Array.Empty<int>();
    private int _amethystCrystalSlotCount;
    private bool _amethystSlotsScanned;
    private readonly int[] _activeLod0TreeWatch = new int[MaxActiveLod0LeafTrees];
    private int _activeLod0TreeWatchCount;
    private GVector3 _lastLeafCardCamPos;
    private GVector3 _lastAmethystMistCamPos;
    private bool _floraFxDirty = true;
    private bool _amethystMistDirty = true;
    private ulong _upgradedMantaMatId;
    private ulong _upgradedSporeMoteMatId;
    private ulong _upgradedGrazerMatId;
    private ulong _upgradedTitanGrazerMatId;
    private ulong _upgradedPredatorMatId;
    private ulong _upgradedWyrmMatId;
    private ulong _upgradedStalkerMatId;
    private ulong _upgradedVineMatId;
    private ulong _upgradedMushroomMatId;
    private ulong _upgradedSmallMushroomMatId;

    private void ResetRadialFloraFxSlots(int maxTrees)
    {
        int cap = Math.Max(1, maxTrees);
        if (_lod0LeafTreeSlots.Length < cap) _lod0LeafTreeSlots = new int[cap];
        if (_mushroomCapSlots.Length < cap) _mushroomCapSlots = new int[cap];
        if (_amethystCrystalSlots.Length < cap) _amethystCrystalSlots = new int[cap];
        _lod0LeafTreeSlotCount = 0;
        _mushroomCapSlotCount = 0;
        _amethystCrystalSlotCount = 0;
        _amethystSlotsScanned = false;
        _activeLod0TreeWatchCount = 0;
        _floraFxDirty = true;
        _amethystMistDirty = true;
    }

    private void RegisterRadialFloraFxSlot(int floraSlotIdx, RadialFloraArchetype archetype)
    {
        if (floraSlotIdx < 0) return;
        if (archetype is RadialFloraArchetype.MegafaunaHomeTree
            or RadialFloraArchetype.GiantRedwoodSpire
            or RadialFloraArchetype.SpiralJunglePalm
            or RadialFloraArchetype.AlpineConiferPine)
        {
            if (_lod0LeafTreeSlotCount < _lod0LeafTreeSlots.Length)
            {
                _lod0LeafTreeSlots[_lod0LeafTreeSlotCount++] = floraSlotIdx;
            }
        }
        else if (archetype == RadialFloraArchetype.BioluminescentMushroom)
        {
            if (_mushroomCapSlotCount < _mushroomCapSlots.Length)
            {
                _mushroomCapSlots[_mushroomCapSlotCount++] = floraSlotIdx;
            }
        }
        else if (archetype == RadialFloraArchetype.AmethystCrystalSpire)
        {
            if (_amethystCrystalSlotCount < _amethystCrystalSlots.Length)
            {
                _amethystCrystalSlots[_amethystCrystalSlotCount++] = floraSlotIdx;
            }
        }
    }

    private void UpdateRadialFloraFx(System.Numerics.Vector3 playerPos)
    {
        if (_radialHollowRoot == null || !IsInstanceValid(_radialHollowRoot) || !_radialFloraTrackingReady) return;

        GVector3 camPos = _cameraController?.Camera != null && IsInstanceValid(_cameraController.Camera)
            ? _cameraController.Camera.GlobalPosition
            : new GVector3(playerPos.X, playerPos.Y, playerPos.Z);

        GVector3 sphereCenter = new(
            _radialHollowConfig.SphereCenter.X,
            _radialHollowConfig.SphereCenter.Y,
            _radialHollowConfig.SphereCenter.Z);

        EnsureAmethystCrystalSlotsScannedUnsafe();
        EnsureRadialLeafCardLayerInitialized(sphereCenter);
        EnsureRadialAmethystMistLayerInitialized();
        EnsureMushroomLightPoolInitialized();

        _radialLeafCardMaterial?.SetShaderParameter(UniformSphereCenter, sphereCenter);
        _radialCanopyMaterial?.SetShaderParameter(UniformSphereCenter, sphereCenter);
        _radialMushroomMaterial?.SetShaderParameter(UniformSphereCenter, sphereCenter);

        UpdateMushroomLightPoolUnsafe(camPos);
        UpdateRadialLeafCardsUnsafe(camPos);
        UpdateAmethystMistUnsafe(camPos, sphereCenter);
        UpdateRadialGrassAndDetailUnsafe(camPos, sphereCenter);
        SyncRadialCreatureAndUnderstoryShadowsAndMotionUnsafe(sphereCenter);
    }

    private void EnsureAmethystCrystalSlotsScannedUnsafe()
    {
        if (_amethystSlotsScanned) return;
        _amethystSlotsScanned = true;
        _amethystCrystalSlotCount = 0;
        int activeCount = _radialActiveFloraCount;
        if (_amethystCrystalSlots.Length < activeCount)
        {
            _amethystCrystalSlots = new int[Math.Max(1, activeCount)];
        }
        for (int i = 0; i < activeCount; i++)
        {
            if (_radialFloraSlots[i].Archetype == RadialFloraArchetype.AmethystCrystalSpire)
            {
                _amethystCrystalSlots[_amethystCrystalSlotCount++] = i;
            }
        }
    }

    private void EnsureRadialLeafCardLayerInitialized(GVector3 sphereCenter)
    {
        if (_radialLeafCardMultiMeshInst != null && IsInstanceValid(_radialLeafCardMultiMeshInst)) return;

        _radialLeafCardMaterial = CreateRadialLeafCardShaderMaterial(sphereCenter);
        _radialLeafCardMultiMesh = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseColors = true,
            UseCustomData = true,
            InstanceCount = MaxLod0LeafCards,
            VisibleInstanceCount = 0,
            Mesh = BuildOctagonalLeafCardMesh()
        };
        _radialLeafCardMultiMeshInst = new MultiMeshInstance3D
        {
            Name = "RadialForegroundLeafCards",
            Multimesh = _radialLeafCardMultiMesh,
            MaterialOverride = _radialLeafCardMaterial,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On
        };
        _radialHollowRoot!.AddChild(_radialLeafCardMultiMeshInst);
        _floraFxDirty = true;
    }

    private void EnsureRadialAmethystMistLayerInitialized()
    {
        if (_radialAmethystMistMultiMeshInst != null && IsInstanceValid(_radialAmethystMistMultiMeshInst)) return;

        _radialAmethystMistMaterial = CreateAmethystMistShaderMaterial();
        _radialAmethystMistMultiMesh = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseColors = true,
            UseCustomData = true,
            InstanceCount = MaxAmethystMistVolumes,
            VisibleInstanceCount = 0,
            Mesh = BuildAmethystMistVolumeMesh()
        };
        _radialAmethystMistMultiMeshInst = new MultiMeshInstance3D
        {
            Name = "RadialAmethystAirborneMist",
            Multimesh = _radialAmethystMistMultiMesh,
            MaterialOverride = _radialAmethystMistMaterial,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            ExtraCullMargin = 16.0f
        };
        _radialHollowRoot!.AddChild(_radialAmethystMistMultiMeshInst);
        _amethystMistDirty = true;
    }

    private void EnsureMushroomLightPoolInitialized()
    {
        for (int i = 0; i < MushroomLightPoolSize; i++)
        {
            if (_mushroomLightPool[i] != null && IsInstanceValid(_mushroomLightPool[i])) continue;

            var light = new OmniLight3D
            {
                Name = $"RadialMushroomGlowLight_{i}",
                ShadowEnabled = false,
                OmniShadowMode = OmniLight3D.ShadowMode.DualParaboloid,
                ShadowBias = 0.06f,
                ShadowNormalBias = 1.35f,
                ShadowBlur = 1.25f,
                ShadowOpacity = 0.88f,
                OmniRange = 18.0f,
                OmniAttenuation = 0.85f,
                LightEnergy = 0.0f,
                LightSpecular = 0.35f,
                LightBakeMode = Light3D.BakeMode.Disabled,
                Visible = false
            };
            _radialHollowRoot!.AddChild(light);
            _mushroomLightPool[i] = light;
        }
    }

    private void UpdateMushroomLightPoolUnsafe(GVector3 camPos)
    {
        Span<float> bestDistSq = stackalloc float[MushroomLightPoolSize];
        Span<int> bestSlots = stackalloc int[MushroomLightPoolSize];
        for (int k = 0; k < MushroomLightPoolSize; k++)
        {
            bestDistSq[k] = MushroomLightFadeEndMeters * MushroomLightFadeEndMeters;
            bestSlots[k] = -1;
        }

        int activeCount = _radialActiveFloraCount;
        for (int i = 0; i < _mushroomCapSlotCount; i++)
        {
            int slotIdx = _mushroomCapSlots[i];
            if ((uint)slotIdx >= (uint)activeCount) continue;
            ref readonly RadialFloraHarvestSlot slot = ref _radialFloraSlots[slotIdx];
            if (slot.State != RadialFloraHarvestState.Intact) continue;

            GVector3 up = new(slot.UpDir.X, slot.UpDir.Y, slot.UpDir.Z);
            if (up.LengthSquared() < 1e-6f) up = GVector3.Up;
            GVector3 rootPos = slot.TrunkSlot >= 0
                ? slot.BaseTrunkTransform.Origin
                : new GVector3(slot.RootPos.X, slot.RootPos.Y, slot.RootPos.Z);
            GVector3 capPos = rootPos + up * (slot.TrunkHeight * 0.96f);
            float dSq = capPos.DistanceSquaredTo(camPos);
            if (dSq >= bestDistSq[MushroomLightPoolSize - 1]) continue;

            int insertAt = MushroomLightPoolSize - 1;
            while (insertAt > 0 && dSq < bestDistSq[insertAt - 1])
            {
                bestDistSq[insertAt] = bestDistSq[insertAt - 1];
                bestSlots[insertAt] = bestSlots[insertAt - 1];
                insertAt--;
            }
            bestDistSq[insertAt] = dSq;
            bestSlots[insertAt] = slotIdx;
        }

        for (int i = 0; i < _amethystCrystalSlotCount; i++)
        {
            int slotIdx = _amethystCrystalSlots[i];
            if ((uint)slotIdx >= (uint)activeCount) continue;
            ref readonly RadialFloraHarvestSlot slot = ref _radialFloraSlots[slotIdx];
            if (slot.State != RadialFloraHarvestState.Intact) continue;

            GVector3 up = new(slot.UpDir.X, slot.UpDir.Y, slot.UpDir.Z);
            if (up.LengthSquared() < 1e-6f) up = GVector3.Up;
            GVector3 rootPos = slot.SecondarySlot >= 0
                ? slot.BaseSecondaryTransform.Origin
                : new GVector3(slot.RootPos.X, slot.RootPos.Y, slot.RootPos.Z);
            GVector3 glowAnchor = rootPos + up * Math.Clamp(slot.TrunkHeight * 0.36f, 0.75f, 2.40f);
            float dSq = glowAnchor.DistanceSquaredTo(camPos);
            if (dSq >= bestDistSq[MushroomLightPoolSize - 1]) continue;

            int insertAt = MushroomLightPoolSize - 1;
            while (insertAt > 0 && dSq < bestDistSq[insertAt - 1])
            {
                bestDistSq[insertAt] = bestDistSq[insertAt - 1];
                bestSlots[insertAt] = bestSlots[insertAt - 1];
                insertAt--;
            }
            bestDistSq[insertAt] = dSq;
            bestSlots[insertAt] = slotIdx;
        }

        for (int k = 0; k < MushroomLightPoolSize; k++)
        {
            OmniLight3D? light = _mushroomLightPool[k];
            if (light == null || !IsInstanceValid(light)) continue;

            int slotIdx = bestSlots[k];
            if (slotIdx < 0)
            {
                if (light.ShadowEnabled) light.ShadowEnabled = false;
                if (light.Visible)
                {
                    light.LightEnergy = 0.0f;
                    light.Visible = false;
                }
                continue;
            }

            ref readonly RadialFloraHarvestSlot slot = ref _radialFloraSlots[slotIdx];
            GVector3 up = new(slot.UpDir.X, slot.UpDir.Y, slot.UpDir.Z);
            if (up.LengthSquared() < 1e-6f) up = GVector3.Up;

            float dist = MathF.Sqrt(bestDistSq[k]);
            float t = Math.Clamp((dist - MushroomLightFadeStartMeters) / (MushroomLightFadeEndMeters - MushroomLightFadeStartMeters), 0.0f, 1.0f);
            float fade = 1.0f - (t * t * (3.0f - 2.0f * t));

            if (fade <= 0.01f)
            {
                if (light.ShadowEnabled) light.ShadowEnabled = false;
                light.LightEnergy = 0.0f;
                light.Visible = false;
                continue;
            }

            bool wantShadow = k < MaxShadowedMushroomLights && dist < MushroomLightShadowMaxDistMeters && fade > 0.04f;
            if (wantShadow)
            {
                float shT = Math.Clamp(
                    (dist - MushroomLightShadowFadeStartMeters) / (MushroomLightShadowMaxDistMeters - MushroomLightShadowFadeStartMeters),
                    0.0f, 1.0f);
                light.ShadowOpacity = 0.88f * (1.0f - (shT * shT * (3.0f - 2.0f * shT)));
                if (!light.ShadowEnabled) light.ShadowEnabled = true;
            }
            else if (light.ShadowEnabled)
            {
                light.ShadowEnabled = false;
            }

            if (slot.Archetype == RadialFloraArchetype.AmethystCrystalSpire)
            {
                GVector3 rootPos = slot.SecondarySlot >= 0
                    ? slot.BaseSecondaryTransform.Origin
                    : new GVector3(slot.RootPos.X, slot.RootPos.Y, slot.RootPos.Z);
                float undersideOffset = Math.Clamp(slot.TrunkHeight * 0.36f, 0.75f, 2.40f);
                light.Position = rootPos + up * undersideOffset;
                light.OmniRange = Math.Clamp(8.5f + slot.TrunkHeight * 0.75f, 9.5f, 14.5f);
                light.OmniAttenuation = 1.35f;
                light.LightColor = new GColor(
                    Math.Clamp(slot.BaseTint.R * 1.34f, 0.60f, 1.0f),
                    Math.Clamp(slot.BaseTint.G * 1.05f, 0.18f, 0.52f),
                    Math.Clamp(slot.BaseTint.B * 1.15f, 0.86f, 1.0f));
                light.LightEnergy = (0.90f + 0.42f * slot.Bioluminescence01) * fade;
            }
            else
            {
                GVector3 rootPos = slot.TrunkSlot >= 0
                    ? slot.BaseTrunkTransform.Origin
                    : new GVector3(slot.RootPos.X, slot.RootPos.Y, slot.RootPos.Z);
                GVector3 capPos = rootPos + up * (slot.TrunkHeight * 0.96f);
                float underCapDrop = Math.Clamp(slot.TrunkHeight * 0.30f, 0.75f, 2.15f);
                light.Position = capPos - up * underCapDrop;
                light.OmniRange = Math.Clamp(8.5f + slot.TrunkHeight * 0.85f, 9.5f, 14.5f);
                light.OmniAttenuation = 1.35f;
                bool isPinkMagenta = slot.BaseTint.R > 0.35f;
                float pinkEnergyBoost = isPinkMagenta ? 1.12f : 1.0f;
                light.LightColor = isPinkMagenta
                    ? new GColor(
                        Math.Clamp(slot.BaseTint.R * 1.28f, 0.72f, 1.0f),
                        Math.Clamp(slot.BaseTint.G * 1.06f, 0.16f, 0.52f),
                        Math.Clamp(slot.BaseTint.B * 1.18f, 0.78f, 1.0f))
                    : new GColor(
                        Math.Clamp(slot.BaseTint.R * 1.18f, 0.12f, 1.0f),
                        Math.Clamp(slot.BaseTint.G * 1.14f, 0.14f, 1.0f),
                        Math.Clamp(slot.BaseTint.B * 1.18f, 0.22f, 1.0f));
                light.LightEnergy = (0.96f * pinkEnergyBoost + 0.47f * slot.Bioluminescence01) * fade;
            }

            light.Visible = true;
        }
    }

    private void UpdateRadialLeafCardsUnsafe(GVector3 camPos)
    {
        if (_radialLeafCardMultiMesh == null) return;

        bool anyWatchedFelled = false;
        for (int w = 0; w < _activeLod0TreeWatchCount; w++)
        {
            int sIdx = _activeLod0TreeWatch[w];
            if ((uint)sIdx >= (uint)_radialActiveFloraCount || _radialFloraSlots[sIdx].State != RadialFloraHarvestState.Intact)
            {
                anyWatchedFelled = true;
                break;
            }
        }

        if (!_floraFxDirty && !anyWatchedFelled && camPos.DistanceSquaredTo(_lastLeafCardCamPos) < (0.35f * 0.35f))
        {
            return;
        }

        _lastLeafCardCamPos = camPos;
        _floraFxDirty = false;
        _activeLod0TreeWatchCount = 0;

        float maxDistSq = Lod0LeafDistanceMeters * Lod0LeafDistanceMeters;
        int cardIdx = 0;
        int activeCount = _radialActiveFloraCount;

        for (int i = 0; i < _lod0LeafTreeSlotCount && cardIdx < MaxLod0LeafCards; i++)
        {
            int slotIdx = _lod0LeafTreeSlots[i];
            if ((uint)slotIdx >= (uint)activeCount) continue;
            ref readonly RadialFloraHarvestSlot slot = ref _radialFloraSlots[slotIdx];
            if (slot.State != RadialFloraHarvestState.Intact) continue;

            GVector3 up = new(slot.UpDir.X, slot.UpDir.Y, slot.UpDir.Z);
            if (up.LengthSquared() < 1e-6f) up = GVector3.Up;
            GVector3 rootPos = slot.TrunkSlot >= 0
                ? slot.BaseTrunkTransform.Origin
                : new GVector3(slot.RootPos.X, slot.RootPos.Y, slot.RootPos.Z);
            bool isConical = slot.Archetype is RadialFloraArchetype.GiantRedwoodSpire or RadialFloraArchetype.AlpineConiferPine;
            float canopyCenterFactor = slot.Archetype switch
            {
                RadialFloraArchetype.GiantRedwoodSpire => 0.90f,
                RadialFloraArchetype.AlpineConiferPine => 0.80f,
                RadialFloraArchetype.SpiralJunglePalm => 0.96f,
                _ => 0.88f
            };
            GVector3 canopyCenter = rootPos + up * (slot.TrunkHeight * canopyCenterFactor);

            float dSq = canopyCenter.DistanceSquaredTo(camPos);
            if (dSq > maxDistSq) continue;

            if (_activeLod0TreeWatchCount < MaxActiveLod0LeafTrees)
            {
                _activeLod0TreeWatch[_activeLod0TreeWatchCount++] = slotIdx;
            }

            float dist = MathF.Sqrt(dSq);
            float fadeT = Math.Clamp((dist - Lod0LeafFadeStartMeters) / (Lod0LeafDistanceMeters - Lod0LeafFadeStartMeters), 0.0f, 1.0f);
            float distFadeScale = 1.0f - (fadeT * fadeT * (3.0f - 2.0f * fadeT));
            if (distFadeScale <= 0.02f) continue;

            int cardsForTree = slot.Archetype switch
            {
                RadialFloraArchetype.MegafaunaHomeTree => 56,
                RadialFloraArchetype.GiantRedwoodSpire => 48,
                RadialFloraArchetype.SpiralJunglePalm => 36,
                RadialFloraArchetype.AlpineConiferPine => 32,
                _ => 32
            };
            GVector3 refFwd = MathF.Abs(up.Y) < 0.9f ? GVector3.Forward : GVector3.Right;
            GVector3 t1 = refFwd.Cross(up).Normalized();
            GVector3 t2 = up.Cross(t1).Normalized();
            float radiusRatio = slot.Archetype switch
            {
                RadialFloraArchetype.MegafaunaHomeTree => 0.56f,
                RadialFloraArchetype.GiantRedwoodSpire => 0.54f,
                RadialFloraArchetype.AlpineConiferPine => 0.52f,
                _ => 0.62f
            };
            float baseCardSize = MathF.Max(0.95f, slot.CanopyRadius * radiusRatio) * distFadeScale;
            float vertSpan = isConical
                ? MathF.Max(slot.CanopyRadius * 0.78f, slot.TrunkHeight * 0.36f)
                : slot.CanopyRadius * 0.52f;

            for (int c = 0; c < cardsForTree && cardIdx < MaxLod0LeafCards; c++)
            {
                float frac = (c + 0.5f) / cardsForTree;
                float phi = c * GoldenAngleRad + slot.ColorHue01 * TwoPiTrees;
                float elev = isConical ? (-0.48f + frac * 1.10f) : (-0.32f + frac * 1.16f);
                float horizR = isConical
                    ? (1.08f - 0.72f * frac)
                    : MathF.Sqrt(MathF.Max(0.12f, 1.0f - elev * elev * 0.58f));

                GVector3 radialH = t1 * MathF.Cos(phi) + t2 * MathF.Sin(phi);
                float ringRadius = slot.CanopyRadius * (0.78f + ((c & 1) == 0 ? 0.34f : 0.14f)) * horizR;
                float vertOffset = vertSpan * elev;
                GVector3 cardPos = canopyCenter + radialH * ringRadius + up * vertOffset;

                GVector3 sphereN = (cardPos - canopyCenter + up * (slot.CanopyRadius * 0.18f)).Normalized();
                GVector3 toCam = (camPos - cardPos).Normalized();
                GVector3 cardZ = (sphereN * 0.62f + toCam * 0.38f).Normalized();
                if (cardZ.LengthSquared() < 1e-6f) cardZ = sphereN;

                GVector3 cardX = up.Cross(cardZ);
                if (cardX.LengthSquared() < 1e-5f) cardX = t1.Cross(cardZ);
                cardX = cardX.Normalized();
                GVector3 cardY = cardZ.Cross(cardX).Normalized();

                // Right-handed basis: det([cardX, cardY, cardZ]) = dot(cardX, cross(cardY, cardZ)) = +1
                float cardScale = baseCardSize * (0.82f + (c % 4) * 0.11f);
                Basis cardBasis = new Basis(cardX, cardY, cardZ).ScaledLocal(new GVector3(cardScale, cardScale, cardScale));

                float tintMul = 0.84f + 0.28f * frac;
                GColor cardCol = new(
                    Math.Clamp(slot.BaseTint.R * tintMul, 0.04f, 1.0f),
                    Math.Clamp(slot.BaseTint.G * tintMul, 0.04f, 1.0f),
                    Math.Clamp(slot.BaseTint.B * tintMul, 0.04f, 1.0f),
                    1.0f);
                float phase01 = ((c * 0.173f) + slot.ColorHue01) % 1.0f;

                _radialLeafCardMultiMesh.SetInstanceTransform(cardIdx, new Transform3D(cardBasis, cardPos));
                _radialLeafCardMultiMesh.SetInstanceColor(cardIdx, cardCol);
                _radialLeafCardMultiMesh.SetInstanceCustomData(cardIdx, new GColor(
                    sphereN.X * 0.5f + 0.5f,
                    sphereN.Y * 0.5f + 0.5f,
                    sphereN.Z * 0.5f + 0.5f,
                    phase01));
                cardIdx++;
            }
        }

        _radialLeafCardMultiMesh.VisibleInstanceCount = cardIdx;
    }

    private static ShaderMaterial CreateRadialBarkShaderMaterial()
    {
        return new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = """
                    shader_type spatial;
                    render_mode blend_mix, depth_draw_opaque, cull_back, diffuse_burley;
                    varying vec2 v_uv;
                    varying vec3 v_tang_view;
                    varying vec3 v_bitang_view;
                    varying float v_bark_style;
                    varying float v_bark_seed;
                    varying float v_is_bio_flag;

                    float eval_bark_height(vec2 uv, float style, float seed, out float lenticel_dark) {
                        float u = uv.x;
                        float v = uv.y;
                        float ph = seed * 6.28318;

                        // 0.00: Deep vertical-fissured Oak / Redwood / Giant Canopy bark
                        float warp = sin(v * 11.0 + ph) * 1.45;
                        float p1 = u * 37.6991 + warp;
                        float p2 = u * 75.3982 - cos(v * 23.0 + u * 6.28318 + ph) * 1.15;
                        float p3 = v * 48.0 + sin(p1) * 0.65;
                        float h_fissure = 0.5 + 0.30 * sin(p1) + 0.14 * sin(p2) + 0.06 * sin(p3);

                        // 0.33: Horizontal lenticel-banded Birch / Pale / Silverwood bark
                        float band_w = 0.5 + 0.5 * cos(v * 34.0 + sin(u * 12.56637 + ph) * 0.75);
                        float lent_wave = sin(v * 82.0 + cos(u * 18.84956 + ph * 1.7) * 1.45);
                        float lent_slit = pow(max(0.0, lent_wave), 5.0) * (0.45 + 0.55 * sin(u * 25.13274 + v * 14.0 + ph));
                        float h_birch = 0.62 + 0.16 * band_w - 0.42 * lent_slit + 0.05 * sin(v * 118.0);

                        // 0.67: Overlapping scaly / plated Conifer / Pine / Spruce bark
                        float su = u * 31.41592 + sin(v * 16.0 + ph) * 0.65;
                        float sv = v * 28.0 + ph;
                        float diamond = sin(su + sv) * sin(su - sv);
                        float plate = smoothstep(-0.32, 0.52, diamond);
                        float plate_grain = 0.5 + 0.5 * sin(v * 64.0 + u * 37.6991);
                        float h_conifer = 0.18 + 0.66 * plate + 0.16 * plate_grain;

                        // 1.00: Fibrous ringed / spiral Palm & Bioluminescent Mushroom stalk
                        float ring_p = v * 54.0 + u * 12.56637 + sin(v * 13.0 + ph) * 0.42;
                        float ring_ridge = pow(0.5 + 0.5 * sin(ring_p), 2.2);
                        float fiber = 0.5 + 0.5 * sin(u * 87.96459 + v * 18.0 + ph);
                        float h_palm = 0.25 + 0.55 * ring_ridge + 0.20 * fiber;

                        float w_fissure = 1.0 - smoothstep(0.0, 0.22, style);
                        float w_birch = (1.0 - smoothstep(0.22, 0.45, abs(style - 0.33))) * (1.0 - w_fissure);
                        float w_conifer = (1.0 - smoothstep(0.22, 0.45, abs(style - 0.67))) * (1.0 - w_birch);
                        float w_palm = clamp(1.0 - w_fissure - w_birch - w_conifer, 0.0, 1.0);

                        lenticel_dark = clamp(lent_slit * w_birch, 0.0, 1.0);
                        return h_fissure * w_fissure + h_birch * w_birch + h_conifer * w_conifer + h_palm * w_palm;
                    }

                    void vertex() {
                        v_uv = UV;
                        v_bark_style = INSTANCE_CUSTOM.r;
                        v_bark_seed = INSTANCE_CUSTOM.g;
                        v_is_bio_flag = INSTANCE_CUSTOM.a;
                        vec3 n = normalize(NORMAL);
                        vec3 up_ref = abs(n.y) < 0.92 ? vec3(0.0, 1.0, 0.0) : vec3(1.0, 0.0, 0.0);
                        vec3 tang = normalize(cross(up_ref, n));
                        vec3 bitang = normalize(cross(n, tang));
                        v_tang_view = normalize((MODELVIEW_MATRIX * vec4(tang, 0.0)).xyz);
                        v_bitang_view = normalize((MODELVIEW_MATRIX * vec4(bitang, 0.0)).xyz);
                    }
                    void fragment() {
                        float is_bio_stalk = max(step(0.5, v_is_bio_flag), smoothstep(0.45, 0.70, COLOR.b) * step(0.85, v_bark_style));
                        float eps = 0.004;
                        float lenticel_dark = 0.0;
                        float h0 = eval_bark_height(v_uv, v_bark_style, v_bark_seed, lenticel_dark);
                        float dummy1 = 0.0;
                        float dummy2 = 0.0;
                        float hu = eval_bark_height(v_uv + vec2(eps, 0.0), v_bark_style, v_bark_seed, dummy1);
                        float hv = eval_bark_height(v_uv + vec2(0.0, eps), v_bark_style, v_bark_seed, dummy2);

                        float dh_du = (hu - h0) / eps;
                        float dh_dv = (hv - h0) / eps;
                        float bump_amp = mix(0.013, 0.0035, is_bio_stalk);
                        vec3 t_v = normalize(v_tang_view);
                        vec3 b_v = normalize(v_bitang_view);
                        NORMAL = normalize(NORMAL - t_v * (dh_du * bump_amp) - b_v * (dh_dv * bump_amp * 0.80));

                        float furrow01 = clamp(h0, 0.0, 1.0);
                        float cavity_shade = mix(mix(0.72, 1.18, furrow01), mix(0.86, 1.08, furrow01), is_bio_stalk);
                        vec3 bark_col = COLOR.rgb * cavity_shade;
                        bark_col = mix(bark_col, bark_col * vec3(0.28, 0.24, 0.22), lenticel_dark * 0.82);
                        ALBEDO = bark_col;
                        EMISSION = COLOR.rgb * (0.14 * is_bio_stalk * (0.65 + 0.35 * furrow01));
                        ROUGHNESS = mix(mix(0.95, 0.82, furrow01), 0.50, is_bio_stalk);
                        SPECULAR = mix(0.11, 0.32, is_bio_stalk);
                    }
                    """
            }
        };
    }

    private ShaderMaterial CreateRadialCanopyShaderMaterial(GVector3 sphereCenter)
    {
        var mat = new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = """
                    shader_type spatial;
                    render_mode blend_mix, depth_draw_opaque, cull_back, diffuse_burley;
                    uniform vec3 u_sphere_center = vec3(0.0);
                    varying vec3 v_local_pos;
                    varying vec3 v_world_n;
                    varying vec3 v_radial_up;
                    varying vec3 v_tang_view;
                    varying vec3 v_bitang_view;
                    varying float v_inst_phase;

                    vec3 hash33_c(vec3 p) {
                        p = vec3(dot(p, vec3(127.1, 311.7, 74.7)), dot(p, vec3(269.5, 183.3, 246.1)), dot(p, vec3(113.5, 271.9, 124.6)));
                        return fract(sin(p) * 43758.5453123);
                    }
                    float voronoi_leaf_f1(vec3 x) {
                        vec3 n = floor(x);
                        vec3 f = fract(x);
                        float md = 4.0;
                        for (int k = -1; k <= 1; k++) {
                            for (int j = -1; j <= 1; j++) {
                                for (int i = -1; i <= 1; i++) {
                                    vec3 g = vec3(float(i), float(j), float(k));
                                    vec3 o = hash33_c(n + g);
                                    vec3 r = g + o - f;
                                    float d = dot(r, r);
                                    if (d < md) md = d;
                                }
                            }
                        }
                        return sqrt(md);
                    }

                    void vertex() {
                        v_local_pos = VERTEX;
                        v_inst_phase = dot(MODEL_MATRIX[3].xyz, vec3(0.17, 0.23, 0.19));
                        vec3 wpos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
                        v_radial_up = normalize(u_sphere_center - wpos);
                        vec3 ref_ax = abs(v_radial_up.y) < 0.9 ? vec3(0.0, 1.0, 0.0) : vec3(1.0, 0.0, 0.0);
                        vec3 ta = normalize(cross(ref_ax, v_radial_up));
                        vec3 tb = normalize(cross(v_radial_up, ta));
                        float edge_w = smoothstep(0.15, 0.95, length(VERTEX.xz));
                        wpos += (ta * sin(TIME * 1.45 + v_inst_phase + VERTEX.x * 0.9) + tb * cos(TIME * 1.15 + v_inst_phase * 1.3 + VERTEX.z * 0.9)) * (0.045 * edge_w);
                        VERTEX = (inverse(MODEL_MATRIX) * vec4(wpos, 1.0)).xyz;
                        v_world_n = normalize((MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz);
                        vec3 n = normalize(NORMAL);
                        vec3 up_ref = abs(n.y) < 0.92 ? vec3(0.0, 1.0, 0.0) : vec3(1.0, 0.0, 0.0);
                        vec3 tang = normalize(cross(up_ref, n));
                        vec3 bitang = normalize(cross(n, tang));
                        v_tang_view = normalize((MODELVIEW_MATRIX * vec4(tang, 0.0)).xyz);
                        v_bitang_view = normalize((MODELVIEW_MATRIX * vec4(bitang, 0.0)).xyz);
                    }

                    void fragment() {
                        vec3 vp = v_local_pos * 5.2;
                        float f1 = voronoi_leaf_f1(vp);
                        float fx = voronoi_leaf_f1(vp + vec3(0.08, 0.0, 0.0));
                        float fz = voronoi_leaf_f1(vp + vec3(0.0, 0.0, 0.08));
                        float bump_dx = (fx - f1) * 4.5;
                        float bump_dz = (fz - f1) * 4.5;
                        NORMAL = normalize(NORMAL + normalize(v_tang_view) * bump_dx + normalize(v_bitang_view) * bump_dz);

                        float cavity_ao = mix(0.62, 1.08, smoothstep(0.05, 0.72, 1.0 - f1 * 0.85));
                        float under_mask = smoothstep(0.25, -0.45, dot(normalize(v_world_n), normalize(v_radial_up)));
                        float pulse = 0.85 + 0.15 * sin(TIME * 1.8 + v_inst_phase + v_local_pos.x * 3.1 + v_local_pos.z * 2.7);
                        vec3 bio_glow_tint = mix(vec3(0.10, 0.82, 0.88), vec3(0.72, 0.24, 0.96), smoothstep(0.18, 0.46, COLOR.r));

                        ALBEDO = COLOR.rgb * cavity_ao * 0.96;
                        EMISSION = (COLOR.rgb * 0.05) + bio_glow_tint * (under_mask * (0.38 + 0.42 * (1.0 - f1)) * pulse);
                        ROUGHNESS = mix(0.86, 0.68, 1.0 - f1);
                        SPECULAR = 0.16;
                    }
                    """
            }
        };
        mat.SetShaderParameter("u_sphere_center", sphereCenter);
        _radialCanopyMaterial = mat;
        return mat;
    }

    private ShaderMaterial CreateRadialMushroomShaderMaterial(GVector3 sphereCenter)
        => CreateRadialMushroomShaderMaterialV2(sphereCenter);

    private static ShaderMaterial CreateRadialBasaltVentShaderMaterial()
        => CreateRadialBasaltVentShaderMaterialV2();

    private static ShaderMaterial CreateRadialCrystalShaderMaterial()
    {
        return new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = """
                    shader_type spatial;
                    render_mode blend_mix, depth_draw_opaque, cull_back;
                    varying vec3 v_local_pos;
                    varying vec3 v_local_n;
                    varying vec3 v_local_cam;
                    varying float v_inst_phase;

                    void vertex() {
                        v_local_pos = VERTEX;
                        v_local_n = normalize(NORMAL);
                        v_inst_phase = dot(MODEL_MATRIX[3].xyz, vec3(0.23, 0.17, 0.29));
                        v_local_cam = (inverse(MODEL_MATRIX) * vec4(CAMERA_POSITION_WORLD, 1.0)).xyz;
                    }

                    void fragment() {
                        float is_crystal = smoothstep(0.18, 0.22, UV.y);
                        float ndv = clamp(dot(normalize(NORMAL), normalize(VIEW)), 0.0, 1.0);
                        float fresnel = 0.04 + 0.96 * pow(1.0 - ndv, 5.0);

                        // Faux refraction parallax into deep violet internal fracture veins (IOR 1.544)
                        vec3 view_local = normalize(v_local_pos - v_local_cam);
                        vec3 refr_dir = refract(view_local, normalize(v_local_n), 1.0 / 1.544);
                        vec3 inner_p = v_local_pos + refr_dir * 0.24;
                        float axis_dist = length(inner_p.xz);
                        float striation = 0.5 + 0.5 * sin(inner_p.y * 28.0 + inner_p.x * 9.0 + inner_p.z * 7.0);
                        float fracture_vein = pow(0.5 + 0.5 * sin(inner_p.y * 24.0 + inner_p.x * 15.0 - inner_p.z * 13.0), 3.0);
                        float pulse = 0.86 + 0.14 * sin(TIME * 1.9 + v_inst_phase + UV.x * 6.28318);
                        float core_mask = smoothstep(0.46, 0.06, axis_dist) * (0.28 + 0.72 * max(striation * 0.45, fracture_vein)) * pulse;

                        vec3 basalt_collar = COLOR.rgb * 0.78;
                        vec3 crystal_albedo = COLOR.rgb * vec3(0.24, 0.07, 0.45);
                        vec3 crystal_emit = vec3(0.32, 0.05, 0.68) * core_mask * 0.85 + vec3(0.22, 0.04, 0.48) * fresnel * 0.35;

                        ALBEDO = mix(basalt_collar, crystal_albedo, is_crystal);
                        EMISSION = crystal_emit * is_crystal;
                        ROUGHNESS = mix(0.90, 0.08, is_crystal);
                        SPECULAR = mix(0.10, 0.90, is_crystal);
                    }
                    """
            }
        };
    }

    private static ShaderMaterial CreateRadialLeafCardShaderMaterial(GVector3 sphereCenter)
    {
        var mat = new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = """
                    shader_type spatial;
                    render_mode blend_mix, depth_draw_opaque, cull_disabled, diffuse_burley;
                    uniform vec3 u_sphere_center = vec3(0.0);
                    varying vec3 v_sphere_view_n;
                    varying vec3 v_sphere_world_n;
                    varying vec3 v_world_pos;
                    varying vec3 v_radial_up;
                    varying float v_phase;

                    vec2 hash22_l(vec2 p) {
                        p = vec2(dot(p, vec2(127.1, 311.7)), dot(p, vec2(269.5, 183.3)));
                        return fract(sin(p) * 43758.5453123);
                    }

                    vec2 voronoi2d_leaves(vec2 x) {
                        vec2 n = floor(x);
                        vec2 f = fract(x);
                        float f1 = 8.0;
                        float f2 = 8.0;
                        for (int j = -1; j <= 1; j++) {
                            for (int i = -1; i <= 1; i++) {
                                vec2 g = vec2(float(i), float(j));
                                vec2 o = hash22_l(n + g);
                                vec2 r = g + o - f;
                                float d = dot(r, r);
                                if (d < f1) { f2 = f1; f1 = d; }
                                else if (d < f2) { f2 = d; }
                            }
                        }
                        return vec2(sqrt(f1), sqrt(f2));
                    }

                    void vertex() {
                        vec3 sphere_n = normalize(INSTANCE_CUSTOM.rgb * 2.0 - 1.0);
                        v_phase = INSTANCE_CUSTOM.a * 6.28318;
                        vec3 wpos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
                        vec3 radial_up = normalize(u_sphere_center - wpos);

                        // Radial wind sway perpendicular to local radial-up
                        vec3 ref_ax = abs(radial_up.y) < 0.9 ? vec3(0.0, 1.0, 0.0) : vec3(1.0, 0.0, 0.0);
                        vec3 tang_a = normalize(cross(ref_ax, radial_up));
                        vec3 tang_b = normalize(cross(radial_up, tang_a));
                        float edge_w = clamp(length(UV - 0.5) * 2.0, 0.0, 1.0);
                        float gust = sin(TIME * 2.3 + v_phase + dot(wpos, vec3(0.27, 0.19, 0.31)));
                        float flutter = cos(TIME * 4.1 + v_phase * 2.0 + UV.x * 5.0) * 0.45;
                        vec3 world_sway = (tang_a * gust + tang_b * flutter) * (0.095 * edge_w);
                        wpos += world_sway;
                        VERTEX = (inverse(MODEL_MATRIX) * vec4(wpos, 1.0)).xyz;

                        v_world_pos = wpos;
                        v_radial_up = radial_up;
                        v_sphere_world_n = sphere_n;
                        v_sphere_view_n = normalize((VIEW_MATRIX * vec4(sphere_n, 0.0)).xyz);
                    }

                    void fragment() {
                        vec2 p = (UV - 0.5) * 2.0;
                        float oct_dist = max(max(abs(p.x), abs(p.y)), (abs(p.x) + abs(p.y)) * 0.70710678);
                        float oct_mask = 1.0 - smoothstep(0.92, 1.0, oct_dist);

                        vec2 leaf_uv = p * 2.85 + vec2(v_phase * 1.37, v_phase * 0.89);
                        vec2 vor = voronoi2d_leaves(leaf_uv);
                        float leaf_cell = 1.0 - smoothstep(0.18, 0.56, vor.x);
                        float leaf_vein_gap = smoothstep(0.03, 0.14, vor.y - vor.x);
                        float leaf_alpha = oct_mask * clamp(leaf_cell * (0.65 + 0.35 * leaf_vein_gap), 0.0, 1.0);

                        ALPHA = leaf_alpha;
                        ALPHA_SCISSOR_THRESHOLD = 0.48;

                        NORMAL = normalize(v_sphere_view_n);

                        vec3 sun_world = normalize(u_sphere_center - v_world_pos);
                        vec3 sun_view = normalize((VIEW_MATRIX * vec4(sun_world, 0.0)).xyz);
                        float sss = pow(clamp(dot(normalize(-VIEW), sun_view), 0.0, 1.0), 2.8) * (0.55 + 0.45 * (1.0 - vor.x));

                        float under_bio = smoothstep(0.25, -0.45, dot(normalize(v_sphere_world_n), normalize(v_radial_up)));
                        vec3 bio_tint = mix(vec3(0.10, 0.80, 0.86), vec3(0.72, 0.24, 0.96), smoothstep(0.18, 0.46, COLOR.r));

                        ALBEDO = COLOR.rgb * mix(0.84, 1.14, 1.0 - vor.x);
                        BACKLIGHT = COLOR.rgb * vec3(1.10, 1.35, 0.62) * 0.72;
                        EMISSION = COLOR.rgb * vec3(0.45, 0.74, 0.26) * (sss * 0.78) + bio_tint * (under_bio * 0.38);
                        ROUGHNESS = 0.68;
                        SPECULAR = 0.20;
                    }
                    """
            }
        };
        mat.SetShaderParameter("u_sphere_center", sphereCenter);
        return mat;
    }

    private void UpdateAmethystMistUnsafe(GVector3 camPos, GVector3 sphereCenter)
    {
        if (_radialAmethystMistMultiMesh == null) return;

        if (!_amethystMistDirty && camPos.DistanceSquaredTo(_lastAmethystMistCamPos) < (3.5f * 3.5f))
        {
            return;
        }

        _lastAmethystMistCamPos = camPos;
        _amethystMistDirty = false;

        GVector3 camOffset = camPos - sphereCenter;
        float camOffsetLenSq = camOffset.LengthSquared();
        if (camOffsetLenSq < 1e-4f)
        {
            _radialAmethystMistMultiMesh.VisibleInstanceCount = 0;
            return;
        }

        float innerR = _radialHollowConfig.InnerRadius;
        float waterTableR = innerR + 0.18f;
        GVector3 camDir = camOffset / MathF.Sqrt(camOffsetLenSq);
        float absX = MathF.Abs(camDir.X);
        float absY = MathF.Abs(camDir.Y);
        float absZ = MathF.Abs(camDir.Z);

        int domAxis;
        float domSign;
        float camA;
        float camB;
        if (absX >= absY && absX >= absZ)
        {
            domAxis = 0;
            domSign = camDir.X >= 0.0f ? 1.0f : -1.0f;
            camA = camOffset.Y;
            camB = camOffset.Z;
        }
        else if (absY >= absZ)
        {
            domAxis = 1;
            domSign = camDir.Y >= 0.0f ? 1.0f : -1.0f;
            camA = camOffset.X;
            camB = camOffset.Z;
        }
        else
        {
            domAxis = 2;
            domSign = camDir.Z >= 0.0f ? 1.0f : -1.0f;
            camA = camOffset.X;
            camB = camOffset.Y;
        }

        int baseA = (int)MathF.Floor(camA / AmethystMistGridCellMeters);
        int baseB = (int)MathF.Floor(camB / AmethystMistGridCellMeters);
        float maxDistSq = AmethystMistMaxDistanceMeters * AmethystMistMaxDistanceMeters;
        ulong seedSalt = _radialHollowConfig.Seed ^ 0xA3E74D19C82B510FUL;
        int mistIdx = 0;

        for (int dA = -AmethystMistGridHalfCells; dA <= AmethystMistGridHalfCells && mistIdx < MaxAmethystMistVolumes; dA++)
        {
            int iA = baseA + dA;
            for (int dB = -AmethystMistGridHalfCells; dB <= AmethystMistGridHalfCells && mistIdx < MaxAmethystMistVolumes; dB++)
            {
                int iB = baseB + dB;
                ulong h = MixAmethystMistHash(seedSalt, domAxis, domSign > 0.0f ? 1 : 0, iA, iB);
                float u0 = (h & 0xFFFFUL) / 65535.0f;
                float u1 = ((h >> 16) & 0xFFFFUL) / 65535.0f;
                float u2 = ((h >> 32) & 0xFFFFUL) / 65535.0f;
                float u3 = ((h >> 48) & 0xFFFFUL) / 65535.0f;
                ulong h2 = SplitMixMist64(h ^ 0x9E3779B97F4A7C15UL);
                float u4 = (h2 & 0xFFFFUL) / 65535.0f;
                float u5 = ((h2 >> 16) & 0xFFFFUL) / 65535.0f;

                float cA = (iA + 0.14f + 0.72f * u0) * AmethystMistGridCellMeters;
                float cB = (iB + 0.14f + 0.72f * u1) * AmethystMistGridCellMeters;
                float remSq = (innerR * innerR) - (cA * cA) - (cB * cB);
                if (remSq <= 1.0f) continue;

                float cDom = domSign * MathF.Sqrt(remSq);
                System.Numerics.Vector3 rawOffset = domAxis switch
                {
                    0 => new System.Numerics.Vector3(cDom, cA, cB),
                    1 => new System.Numerics.Vector3(cA, cDom, cB),
                    _ => new System.Numerics.Vector3(cA, cB, cDom)
                };

                float rawLenSq = rawOffset.LengthSquared();
                if (rawLenSq < 1e-4f) continue;
                System.Numerics.Vector3 cellDir = rawOffset / MathF.Sqrt(rawLenSq);

                HollowBiomeKind biome = HollowSphereGenerator.EvaluateBiomeAt(
                    in _radialHollowConfig, cellDir, out _, out float moisture01, out _);
                if (biome != HollowBiomeKind.AmethystCrystalGrove) continue;

                float localR = HollowSphereGenerator.EvaluateLocalInnerRadius(in _radialHollowConfig, cellDir);
                if (localR > waterTableR) continue;

                GVector3 groundPos = sphereCenter + new GVector3(cellDir.X * localR, cellDir.Y * localR, cellDir.Z * localR);
                float distSq = groundPos.DistanceSquaredTo(camPos);
                if (distSq > maxDistSq) continue;

                float dist = MathF.Sqrt(distSq);
                float farT = Math.Clamp((dist - AmethystMistFadeStartMeters) / (AmethystMistMaxDistanceMeters - AmethystMistFadeStartMeters), 0.0f, 1.0f);
                float distFade = 1.0f - (farT * farT * (3.0f - 2.0f * farT));
                float nearFade = Math.Clamp((dist - 1.2f) / 2.2f, 0.25f, 1.0f);
                float finalDistFade = distFade * nearFade;
                if (finalDistFade <= 0.02f) continue;

                GVector3 up = new(-cellDir.X, -cellDir.Y, -cellDir.Z);
                GVector3 refFwd = MathF.Abs(up.Y) < 0.9f ? GVector3.Forward : GVector3.Right;
                GVector3 t1 = refFwd.Cross(up).Normalized();
                GVector3 t2 = up.Cross(t1).Normalized();

                // Layer 0: dense low-crawling ground-hugging mist suspended 0.40m–1.35m above terrain along -gDir
                float h0 = 0.40f + u2 * 0.95f;
                float r0 = 5.4f + u3 * 3.8f;
                float thick0 = 1.15f + u4 * 0.65f;
                EmitAmethystMistInstance(
                    ref mistIdx,
                    groundPos + up * h0,
                    up, t1, t2,
                    yawRad: u5 * TwoPiTrees,
                    radiusXZ: r0,
                    heightY: thick0,
                    heightNorm01: Math.Clamp((h0 - 0.3f) / 2.9f, 0.0f, 1.0f),
                    phase01: u0,
                    density01: 0.78f + 0.22f * moisture01,
                    distFade: finalDistFade,
                    hueMix01: u3);

                // Layer 1: billowing upper violet veil suspended 1.45m–3.10m above terrain along -gDir
                if (mistIdx < MaxAmethystMistVolumes && u4 > 0.22f)
                {
                    float h1 = 1.45f + u4 * 1.65f;
                    float r1 = 4.6f + u5 * 3.4f;
                    float thick1 = 1.35f + u2 * 0.75f;
                    GVector3 driftOff = t1 * ((u3 - 0.5f) * 3.2f) + t2 * ((u5 - 0.5f) * 3.2f);
                    EmitAmethystMistInstance(
                        ref mistIdx,
                        groundPos + up * h1 + driftOff,
                        up, t1, t2,
                        yawRad: (u1 + 0.37f) * TwoPiTrees,
                        radiusXZ: r1,
                        heightY: thick1,
                        heightNorm01: Math.Clamp((h1 - 0.3f) / 2.9f, 0.0f, 1.0f),
                        phase01: u1,
                        density01: 0.64f + 0.24f * moisture01,
                        distFade: finalDistFade,
                        hueMix01: Math.Clamp(u4 + 0.25f, 0.0f, 1.0f));
                }
            }
        }

        // Extra swirling mist pockets curling around nearby AmethystCrystalSpire clusters
        int activeCount = _radialActiveFloraCount;
        for (int i = 0; i < _amethystCrystalSlotCount && mistIdx < MaxAmethystMistVolumes; i++)
        {
            int slotIdx = _amethystCrystalSlots[i];
            if ((uint)slotIdx >= (uint)activeCount) continue;
            ref readonly RadialFloraHarvestSlot slot = ref _radialFloraSlots[slotIdx];
            if (slot.State != RadialFloraHarvestState.Intact) continue;

            GVector3 rootPos = slot.SecondarySlot >= 0
                ? slot.BaseSecondaryTransform.Origin
                : new GVector3(slot.RootPos.X, slot.RootPos.Y, slot.RootPos.Z);
            float distSq = rootPos.DistanceSquaredTo(camPos);
            if (distSq > maxDistSq) continue;

            float dist = MathF.Sqrt(distSq);
            float farT = Math.Clamp((dist - AmethystMistFadeStartMeters) / (AmethystMistMaxDistanceMeters - AmethystMistFadeStartMeters), 0.0f, 1.0f);
            float distFade = (1.0f - (farT * farT * (3.0f - 2.0f * farT))) * Math.Clamp((dist - 1.2f) / 2.2f, 0.25f, 1.0f);
            if (distFade <= 0.02f) continue;

            GVector3 up = new(slot.UpDir.X, slot.UpDir.Y, slot.UpDir.Z);
            if (up.LengthSquared() < 1e-6f) up = GVector3.Up;
            GVector3 refFwd = MathF.Abs(up.Y) < 0.9f ? GVector3.Forward : GVector3.Right;
            GVector3 t1 = refFwd.Cross(up).Normalized();
            GVector3 t2 = up.Cross(t1).Normalized();

            float hCrystal = Math.Clamp(0.65f + slot.TrunkHeight * 0.24f, 0.65f, 2.45f);
            float rCrystal = Math.Clamp(3.8f + slot.TrunkHeight * 0.45f, 4.2f, 7.8f);
            EmitAmethystMistInstance(
                ref mistIdx,
                rootPos + up * hCrystal,
                up, t1, t2,
                yawRad: slot.ColorHue01 * TwoPiTrees,
                radiusXZ: rCrystal,
                heightY: 1.45f,
                heightNorm01: Math.Clamp((hCrystal - 0.3f) / 2.9f, 0.0f, 1.0f),
                phase01: slot.ColorHue01,
                density01: 0.85f,
                distFade: distFade,
                hueMix01: 0.72f);
        }

        _radialAmethystMistMultiMesh.VisibleInstanceCount = mistIdx;
    }

    private void EmitAmethystMistInstance(
        ref int mistIdx,
        GVector3 centerPos,
        GVector3 up,
        GVector3 t1,
        GVector3 t2,
        float yawRad,
        float radiusXZ,
        float heightY,
        float heightNorm01,
        float phase01,
        float density01,
        float distFade,
        float hueMix01)
    {
        if ((uint)mistIdx >= (uint)MaxAmethystMistVolumes || _radialAmethystMistMultiMesh == null) return;

        float cosY = MathF.Cos(yawRad);
        float sinY = MathF.Sin(yawRad);
        GVector3 right = (t1 * cosY + t2 * sinY).Normalized();
        GVector3 fwd = right.Cross(up).Normalized();
        Basis basis = new Basis(right, up, fwd).ScaledLocal(new GVector3(radiusXZ, heightY, radiusXZ));

        // Violet-magenta luminescence #9b4dff -> #d966ff
        GColor col = new(
            0.608f + 0.243f * hueMix01,
            0.302f + 0.098f * hueMix01,
            1.000f,
            0.52f);

        _radialAmethystMistMultiMesh.SetInstanceTransform(mistIdx, new Transform3D(basis, centerPos));
        _radialAmethystMistMultiMesh.SetInstanceColor(mistIdx, col);
        _radialAmethystMistMultiMesh.SetInstanceCustomData(mistIdx, new GColor(
            heightNorm01,
            phase01,
            density01,
            distFade));
        mistIdx++;
    }

    private static ulong MixAmethystMistHash(ulong seedSalt, int domAxis, int domSignBit, int iA, int iB)
    {
        ulong x = seedSalt;
        x ^= (ulong)(uint)(domAxis * 31 + domSignBit) * 0x9E3779B97F4A7C15UL;
        x = SplitMixMist64(x ^ (ulong)(uint)iA * 0xBF58476D1CE4E5B9UL);
        x = SplitMixMist64(x ^ (ulong)(uint)iB * 0x94D049BB133111EBUL);
        return x;
    }

    private static ulong SplitMixMist64(ulong z)
    {
        z += 0x9E3779B97F4A7C15UL;
        z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
        z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
        return z ^ (z >> 31);
    }

    private static ArrayMesh BuildAmethystMistVolumeMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        // 3 crossed vertical wisp planes (0, 60, 120 deg) + 1 tangent-aligned horizontal sheet
        // so low-crawling purple mist reads volumetrically from both hero eye level and overhead slopes.
        for (int p = 0; p < 3; p++)
        {
            float ang = p * (MathF.PI / 3.0f);
            float c = MathF.Cos(ang);
            float s = MathF.Sin(ang);
            GVector3 n = new(-s, 0.0f, c);
            GVector3 a = new(-c, -0.5f, -s);
            GVector3 b = new(c, -0.5f, s);
            GVector3 d = new(-c, 0.5f, -s);
            GVector3 e = new(c, 0.5f, s);

            EmitTriCwUv(st, a, d, e, n, n, n, Colors.White, Colors.White, Colors.White,
                new GVector2(0f, 0f), new GVector2(0f, 1f), new GVector2(1f, 1f));
            EmitTriCwUv(st, a, e, b, n, n, n, Colors.White, Colors.White, Colors.White,
                new GVector2(0f, 0f), new GVector2(1f, 1f), new GVector2(1f, 0f));
        }

        // Tangent-aligned horizontal mist sheet at local y = 0.0
        GVector3 hN = GVector3.Up;
        GVector3 hA = new(-1.0f, 0.0f, -1.0f);
        GVector3 hB = new(1.0f, 0.0f, -1.0f);
        GVector3 hC = new(1.0f, 0.0f, 1.0f);
        GVector3 hD = new(-1.0f, 0.0f, 1.0f);
        GColor hCol = new(1.0f, 1.0f, 1.0f, 0.78f);
        EmitTriCwUv(st, hA, hB, hC, hN, hN, hN, hCol, hCol, hCol,
            new GVector2(0f, 0f), new GVector2(1f, 0f), new GVector2(1f, 1f));
        EmitTriCwUv(st, hA, hC, hD, hN, hN, hN, hCol, hCol, hCol,
            new GVector2(0f, 0f), new GVector2(1f, 1f), new GVector2(0f, 1f));

        return st.Commit();
    }

    private static ShaderMaterial CreateAmethystMistShaderMaterial()
    {
        return new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = """
                    shader_type spatial;
                    render_mode blend_mix, depth_draw_never, unshaded, cull_disabled;

                    uniform sampler2D depth_tex : hint_depth_texture, filter_nearest;
                    varying vec3 v_world_pos;
                    varying vec3 v_local_n;
                    varying vec4 v_inst_data;

                    float mist_hash3(vec3 p) {
                        p = fract(p * vec3(0.1031, 0.1030, 0.0973));
                        p += dot(p, p.yxz + 33.33);
                        return fract((p.x + p.y) * p.z);
                    }

                    // C2-continuous quintic Hermite 3D value noise (6t^5 - 15t^4 + 10t^3)
                    float mist_c2_noise(vec3 x) {
                        vec3 i = floor(x);
                        vec3 f = fract(x);
                        vec3 u = f * f * f * (f * (f * 6.0 - 15.0) + 10.0);

                        float n000 = mist_hash3(i + vec3(0.0, 0.0, 0.0));
                        float n100 = mist_hash3(i + vec3(1.0, 0.0, 0.0));
                        float n010 = mist_hash3(i + vec3(0.0, 1.0, 0.0));
                        float n110 = mist_hash3(i + vec3(1.0, 1.0, 0.0));
                        float n001 = mist_hash3(i + vec3(0.0, 0.0, 1.0));
                        float n101 = mist_hash3(i + vec3(1.0, 0.0, 1.0));
                        float n011 = mist_hash3(i + vec3(0.0, 1.0, 1.0));
                        float n111 = mist_hash3(i + vec3(1.0, 1.0, 1.0));

                        float nx00 = mix(n000, n100, u.x);
                        float nx10 = mix(n010, n110, u.x);
                        float nx01 = mix(n001, n101, u.x);
                        float nx11 = mix(n011, n111, u.x);
                        float nxy0 = mix(nx00, nx10, u.y);
                        float nxy1 = mix(nx01, nx11, u.y);
                        return mix(nxy0, nxy1, u.z);
                    }

                    void vertex() {
                        v_inst_data = INSTANCE_CUSTOM;
                        v_local_n = NORMAL;
                        float phase = INSTANCE_CUSTOM.g * 6.28318;
                        vec3 wpos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
                        float drift = sin(TIME * 0.42 + phase + dot(wpos, vec3(0.13, 0.09, 0.11))) * 0.16;
                        float lift = cos(TIME * 0.34 + phase * 1.7 + dot(wpos, vec3(0.07, 0.15, 0.09))) * 0.08;
                        wpos += vec3(drift, lift, -drift * 0.6);
                        VERTEX = (inverse(MODEL_MATRIX) * vec4(wpos, 1.0)).xyz;
                        v_world_pos = wpos;
                    }

                    void fragment() {
                        vec2 p = (UV - 0.5) * 2.0;
                        float radial_fade = smoothstep(1.0, 0.16, length(p));
                        float is_horiz = step(0.5, abs(v_local_n.y));
                        float vert_fade = mix(
                            smoothstep(0.0, 0.24, UV.y) * smoothstep(1.0, 0.18, UV.y),
                            1.0,
                            is_horiz);

                        float ndv = abs(dot(normalize(NORMAL), normalize(VIEW)));
                        float angle_fade = smoothstep(0.08, 0.36, ndv);

                        vec3 np = v_world_pos * 0.24 + vec3(TIME * 0.10, -TIME * 0.03, TIME * 0.08) + vec3(v_inst_data.g * 19.7);
                        float n1 = mist_c2_noise(np);
                        float n2 = mist_c2_noise(np * 2.15 - vec3(TIME * 0.06, 0.0, TIME * 0.05));
                        float wisp = smoothstep(0.24, 0.78, n1 * 0.64 + n2 * 0.36);

                        // Deep saturated indigo-violet luminescence
                        vec3 col_violet = vec3(0.28, 0.09, 0.52);
                        vec3 col_magenta = vec3(0.48, 0.16, 0.72);
                        vec3 mist_col = mix(col_violet, col_magenta, clamp(n2 * 0.72 + v_inst_data.r * 0.35, 0.0, 1.0));
                        mist_col = mix(mist_col, COLOR.rgb, 0.32);

                        float raw_depth = texture(depth_tex, SCREEN_UV).x;
                        float ground_fade = 1.0;
                        if (raw_depth > 0.00001) {
                            vec4 sp = INV_PROJECTION_MATRIX * vec4(SCREEN_UV * 2.0 - 1.0, raw_depth, 1.0);
                            if (abs(sp.w) > 1e-6) {
                                ground_fade = smoothstep(0.0, 0.72, max(0.0, -(sp.z / sp.w) - (-VERTEX.z)));
                            }
                        }
                        float alpha = radial_fade * vert_fade * angle_fade * wisp * v_inst_data.b * v_inst_data.a * COLOR.a * ground_fade;
                        ALBEDO = mist_col;
                        ALPHA = clamp(alpha, 0.0, 0.16);
                    }
                    """
            }
        };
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
                    void vertex() {
                        vec3 w = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
                        v_world_pos = w;
                        v_world_n = normalize((MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz);
                        v_radial_up = normalize(u_sphere_center - w);
                    }
                    void fragment() {
                        vec3 p = v_world_pos * 1.85;
                        vec3 wn = normalize(v_world_n);
                        vec3 t = normalize(cross(abs(wn.y) < 0.9 ? vec3(0.0, 1.0, 0.0) : vec3(1.0, 0.0, 0.0), wn));
                        vec3 b = normalize(cross(wn, t));
                        float h0 = rock_noise(p) * 0.65 + rock_noise(p * 3.1) * 0.35;
                        float hx = rock_noise(p + t * 0.09) * 0.65 + rock_noise((p + t * 0.09) * 3.1) * 0.35;
                        float hz = rock_noise(p + b * 0.09) * 0.65 + rock_noise((p + b * 0.09) * 3.1) * 0.35;
                        vec3 w_pert = normalize(wn + t * ((h0 - hx) * 1.65) + b * ((h0 - hz) * 1.65));
                        NORMAL = normalize((VIEW_MATRIX * vec4(w_pert, 0.0)).xyz);
                        float strata = 0.86 + 0.24 * rock_noise(v_world_pos * vec3(1.4, 5.2, 1.4));
                        float top_moss = smoothstep(0.52, 0.86, dot(w_pert, normalize(v_radial_up))) * smoothstep(0.42, 0.76, h0);
                        vec3 rock_col = COLOR.rgb * strata * (0.86 + 0.26 * h0);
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
        EnsureCastShadowOn(_radialGrazerMultiMeshInst); EnsureCastShadowOn(_radialTitanGrazerMultiMeshInst);
        EnsureCastShadowOn(_radialPredatorMultiMeshInst); EnsureCastShadowOn(_radialWyrmMultiMeshInst);
        EnsureCastShadowOn(_radialStalkerMultiMeshInst); EnsureCastShadowOn(_radialSkyMantaInst);
        EnsureCastShadowOn(_radialFernMultiMeshInst); EnsureCastShadowOn(_radialSmallCactiMultiMeshInst);
        EnsureCastShadowOn(_radialSmallMushroomsMultiMeshInst); EnsureCastShadowOn(_radialVolcanicRosetteMultiMeshInst);
        EnsureCastShadowOn(_radialSurfaceBoulderMultiMeshInst);

        UpgradeRadialCreatureShaderOnce(_radialGrazerMultiMeshInst, ref _upgradedGrazerMatId);
        UpgradeRadialCreatureShaderOnce(_radialTitanGrazerMultiMeshInst, ref _upgradedTitanGrazerMatId);
        UpgradeRadialCreatureShaderOnce(_radialPredatorMultiMeshInst, ref _upgradedPredatorMatId);
        UpgradeRadialCreatureShaderOnce(_radialWyrmMultiMeshInst, ref _upgradedWyrmMatId);
        UpgradeRadialCreatureShaderOnce(_radialStalkerMultiMeshInst, ref _upgradedStalkerMatId);
        UpgradeRadialSkyMantaShaderOnce();
        UpgradeRadialSporeMoteShaderOnce(sphereCenter);
        PatchRadialVineShaderOnce();
        PatchRadialMushroomShaderOnce(_radialMushroomMaterial, ref _upgradedMushroomMatId);
        if (_radialSmallMushroomsMultiMeshInst?.MaterialOverride is ShaderMaterial sm && !ReferenceEquals(sm, _radialMushroomMaterial))
            PatchRadialMushroomShaderOnce(sm, ref _upgradedSmallMushroomMatId);
    }

    private static void EnsureCastShadowOn(MultiMeshInstance3D? inst)
    {
        if (inst != null && IsInstanceValid(inst) && inst.CastShadow != GeometryInstance3D.ShadowCastingSetting.On)
            inst.CastShadow = GeometryInstance3D.ShadowCastingSetting.On;
    }

    private static void UpgradeRadialCreatureShaderOnce(MultiMeshInstance3D? inst, ref ulong upgradedId)
    {
        if (inst == null || !IsInstanceValid(inst) || inst.MaterialOverride is not ShaderMaterial sm || sm.Shader == null) return;
        ulong id = sm.GetInstanceId();
        if (id == upgradedId) return;
        upgradedId = id;
        sm.Shader.Code = """
            shader_type spatial;
            render_mode blend_mix, depth_draw_opaque, cull_back, diffuse_burley, specular_schlick_ggx;
            void vertex() {
                float phase = INSTANCE_CUSTOM.r, move_amp = INSTANCE_CUSTOM.g, grazing = INSTANCE_CUSTOM.b, is_serpent = INSTANCE_CUSTOM.a;
                float w_phase = dot(MODEL_MATRIX[3].xyz, vec3(0.19, 0.23, 0.29)) + phase * 0.31;
                if (is_serpent > 0.5) {
                    float tail_w = smoothstep(0.10, -0.65, VERTEX.z);
                    VERTEX.x += sin(phase * 1.4 - VERTEX.z * 3.4) * 0.22 * (0.35 + move_amp) + sin(TIME * 2.1 + w_phase - VERTEX.z * 4.2) * 0.045 * tail_w;
                    VERTEX.y += cos(phase * 1.4 - VERTEX.z * 2.6) * 0.06 * (0.35 + move_amp) + sin(TIME * 3.0 + w_phase * 1.3) * 0.018;
                } else {
                    float limb_w = (1.0 - smoothstep(0.08, 0.22, VERTEX.y)) * smoothstep(0.06, 0.14, abs(VERTEX.x));
                    float diag = (VERTEX.x >= 0.0 ? 1.0 : -1.0) * (VERTEX.z >= 0.0 ? 1.0 : -1.0);
                    VERTEX.z += sin(phase + diag * 1.5707963) * 0.085 * (0.15 + move_amp) * limb_w;
                    VERTEX.y += max(0.0, cos(phase + diag * 1.5707963)) * 0.055 * (0.15 + move_amp) * limb_w;
                    float tail_w = smoothstep(-0.15, -0.55, VERTEX.z), head_w = smoothstep(0.15, 0.50, VERTEX.z);
                    VERTEX.x += sin(phase * 1.2 + VERTEX.z * 3.2) * 0.075 * (0.25 + move_amp) * tail_w + sin(TIME * 1.55 + w_phase) * 0.024 * (head_w * 0.65 + tail_w);
                    VERTEX.y -= grazing * 0.08 * smoothstep(0.15, 0.40, VERTEX.z);
                    float breathe = sin(TIME * 2.6 + w_phase);
                    VERTEX.y += breathe * 0.015 * (1.0 - limb_w) + cos(TIME * 1.9 + w_phase) * 0.012 * head_w;
                    VERTEX.x *= 1.0 + breathe * 0.022 * (1.0 - limb_w);
                }
            }
            void fragment() { ALBEDO = COLOR.rgb; ROUGHNESS = 0.52; METALLIC = 0.12; SPECULAR = 0.45; }
            """;
    }

    private void UpgradeRadialSkyMantaShaderOnce()
    {
        if (_radialSkyMantaInst == null || !IsInstanceValid(_radialSkyMantaInst) || _radialSkyMantaInst.MaterialOverride is not ShaderMaterial sm || sm.Shader == null) return;
        ulong id = sm.GetInstanceId();
        if (id == _upgradedMantaMatId) return;
        _upgradedMantaMatId = id;
        sm.Shader.Code = """
            shader_type spatial;
            render_mode blend_mix, depth_draw_opaque, cull_back, diffuse_burley;
            varying vec4 v_custom; varying float v_wphase;
            void vertex() {
                v_custom = INSTANCE_CUSTOM; v_wphase = dot(MODEL_MATRIX[3].xyz, vec3(0.07, 0.11, 0.09));
                float wingSpan = abs(VERTEX.x), tailW = smoothstep(-0.15, -0.90, VERTEX.z);
                VERTEX.y += sin(INSTANCE_CUSTOM.x - wingSpan * 1.65) * 0.28 * wingSpan + sin(TIME * 1.35 + v_wphase) * 0.055 + cos(TIME * 2.4 + v_wphase - VERTEX.z * 3.0) * 0.045 * tailW;
                VERTEX.x += sin(TIME * 1.85 + v_wphase - VERTEX.z * 2.5) * 0.055 * tailW;
            }
            void fragment() {
                ALBEDO = COLOR.rgb; ROUGHNESS = 0.42;
                EMISSION = COLOR.rgb * (0.28 + 0.45 * v_custom.y) * (0.84 + 0.16 * sin(TIME * 2.3 + v_wphase));
            }
            """;
    }

    private void UpgradeRadialSporeMoteShaderOnce(GVector3 sphereCenter)
    {
        if (_radialSporeMoteInst == null || !IsInstanceValid(_radialSporeMoteInst) || _radialSporeMoteInst.MaterialOverride is not ShaderMaterial sm || sm.Shader == null) return;
        ulong id = sm.GetInstanceId();
        if (id != _upgradedSporeMoteMatId)
        {
            _upgradedSporeMoteMatId = id;
            sm.Shader.Code = """
                shader_type spatial;
                render_mode blend_add, depth_draw_never, cull_back, unshaded;
                uniform vec3 u_sphere_center = vec3(0.0);
                varying float v_wphase;
                void vertex() {
                    vec3 ip = MODEL_MATRIX[3].xyz; v_wphase = dot(ip, vec3(0.29, 0.37, 0.41));
                    vec3 ru = normalize(u_sphere_center - ip);
                    vec3 ta = normalize(cross(abs(ru.y) < 0.9 ? vec3(0,1,0) : vec3(1,0,0), ru)), tb = normalize(cross(ru, ta));
                    vec3 wp = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz + ta * (sin(TIME * 0.85 + v_wphase) * 0.24) + tb * (cos(TIME * 0.72 + v_wphase * 1.3) * 0.24) + ru * (sin(TIME * 1.15 + v_wphase * 0.7) * 0.16);
                    VERTEX = (inverse(MODEL_MATRIX) * vec4(wp, 1.0)).xyz;
                }
                void fragment() {
                    float rim = pow(clamp(dot(normalize(NORMAL), VIEW), 0.0, 1.0), 2.5);
                    float pulse = 0.68 + 0.32 * sin(TIME * 2.4 + v_wphase + UV.x * 6.0);
                    float camFade = smoothstep(6.0, 12.0, length(VERTEX));
                    ALBEDO = COLOR.rgb * rim * 0.95 * pulse * camFade; ALPHA = rim * camFade * 0.28;
                }
                """;
        }
        sm.SetShaderParameter(UniformSphereCenter, sphereCenter);
    }

    private void PatchRadialVineShaderOnce()
    {
        if (_radialHangingVineMultiMeshInst == null || !IsInstanceValid(_radialHangingVineMultiMeshInst) || _radialHangingVineMultiMeshInst.MaterialOverride is not ShaderMaterial sm || sm.Shader == null) return;
        ulong id = sm.GetInstanceId();
        if (id == _upgradedVineMatId) return;
        _upgradedVineMatId = id;
        string code = sm.Shader.Code;
        if (!code.Contains("v_vine_phase", StringComparison.Ordinal))
        {
            code = code.Replace("v_hang_t = tipWeight;", "v_hang_t = tipWeight;\nfloat v_vine_phase = dot(MODEL_MATRIX[3].xyz, vec3(0.37, 0.29, 0.41));", StringComparison.Ordinal)
                .Replace("VERTEX.x += sin(TIME * 1.65 + tipWeight * 5.0 + VERTEX.z * 3.0) * 0.08 * tipWeight;", "VERTEX.x += sin(TIME * 1.65 + v_vine_phase + tipWeight * 5.0 + VERTEX.z * 3.0) * 0.095 * tipWeight;\nVERTEX.y += sin(TIME * 0.95 + v_vine_phase * 1.4 + tipWeight * 3.0) * 0.025 * tipWeight;", StringComparison.Ordinal)
                .Replace("VERTEX.z += cos(TIME * 1.25 + tipWeight * 4.0) * 0.05 * tipWeight;", "VERTEX.z += cos(TIME * 1.25 + v_vine_phase * 1.2 + tipWeight * 4.0) * 0.065 * tipWeight;", StringComparison.Ordinal);
            sm.Shader.Code = code;
        }
    }

    private static void PatchRadialMushroomShaderOnce(ShaderMaterial? sm, ref ulong upgradedId)
    {
        if (sm == null || sm.Shader == null) return;
        ulong id = sm.GetInstanceId();
        if (id == upgradedId) return;
        upgradedId = id;
        string code = sm.Shader.Code;
        if (!code.Contains("v_mush_phase", StringComparison.Ordinal))
        {
            code = code.Replace("varying vec3 v_bitang_view;", "varying vec3 v_bitang_view;\nvarying float v_mush_phase;", StringComparison.Ordinal)
                .Replace("v_local_pos = VERTEX;", "v_local_pos = VERTEX;\nv_mush_phase = dot(MODEL_MATRIX[3].xyz, vec3(0.27, 0.31, 0.23));\nfloat m_sway_w = smoothstep(-0.08, 0.40, VERTEX.y);\nVERTEX.x += sin(TIME * 1.35 + v_mush_phase) * 0.032 * m_sway_w;\nVERTEX.z += cos(TIME * 1.05 + v_mush_phase * 1.3) * 0.028 * m_sway_w;\nVERTEX.y += sin(TIME * 2.1 + v_mush_phase * 0.7) * 0.016 * m_sway_w;", StringComparison.Ordinal)
                .Replace("sin(TIME * 2.2 + UV.x * 6.28318)", "sin(TIME * 2.2 + v_mush_phase + UV.x * 6.28318)", StringComparison.Ordinal);
            sm.Shader.Code = code;
        }
    }
}
