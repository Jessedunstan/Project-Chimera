using System;
using Chimera.Core.HollowEarthRadial;
using Godot;
using GColor = Godot.Color;
using GVector2 = Godot.Vector2;
using GVector3 = Godot.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// High-detail foreground flora shaders, 0–180m LOD0 octagonal leaf-cluster cards,
/// airborne low-crawling Amethyst Crystal Grove mist volumes, and
/// 24-light shadowless mushroom/amethyst ground-illumination pool for Radial Hollow Earth.
/// Allocates 0 bytes in steady-state frame updates.
/// </summary>
public partial class MainWorld
{
    private const int MushroomLightPoolSize = 24;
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
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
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
                light.LightEnergy = 0.0f;
                light.Visible = false;
                continue;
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
                    void vertex() {
                        v_uv = UV;
                        vec3 n = normalize(NORMAL);
                        vec3 up_ref = abs(n.y) < 0.92 ? vec3(0.0, 1.0, 0.0) : vec3(1.0, 0.0, 0.0);
                        vec3 tang = normalize(cross(up_ref, n));
                        vec3 bitang = normalize(cross(n, tang));
                        v_tang_view = normalize((MODELVIEW_MATRIX * vec4(tang, 0.0)).xyz);
                        v_bitang_view = normalize((MODELVIEW_MATRIX * vec4(bitang, 0.0)).xyz);
                    }
                    void fragment() {
                        float is_bio_stalk = smoothstep(0.45, 0.70, COLOR.b);
                        float u = v_uv.x;
                        float v = v_uv.y;
                        float warp = sin(v * 11.0) * 1.45;
                        float p1 = u * 37.6991 + warp;
                        float p2 = u * 75.3982 - cos(v * 23.0 + u * 6.28318) * 1.15;
                        float p3 = v * 48.0 + sin(p1) * 0.65;

                        float h1 = sin(p1);
                        float h2 = sin(p2) * 0.45;
                        float h3 = sin(p3) * 0.22;
                        float furrow01 = clamp(0.5 + 0.30 * h1 + 0.14 * h2 + 0.06 * h3, 0.0, 1.0);

                        // Analytical partial derivatives of the bark relief height function
                        float dh_du = cos(p1) * 37.6991
                                    + cos(p2) * (75.3982 + sin(v * 23.0 + u * 6.28318) * 1.15 * 6.28318) * 0.45
                                    + cos(p3) * (cos(p1) * 37.6991 * 0.65) * 0.22;
                        float dh_dv = cos(p1) * (cos(v * 11.0) * 11.0 * 1.45)
                                    + cos(p2) * (sin(v * 23.0 + u * 6.28318) * 23.0 * 1.15) * 0.45
                                    + cos(p3) * (48.0 + cos(p1) * cos(v * 11.0) * 11.0 * 1.45 * 0.65) * 0.22;

                        float bump_amp = mix(0.011, 0.0025, is_bio_stalk);
                        vec3 t_v = normalize(v_tang_view);
                        vec3 b_v = normalize(v_bitang_view);
                        NORMAL = normalize(NORMAL - t_v * (dh_du * bump_amp) - b_v * (dh_dv * bump_amp * 0.65));

                        float cavity_shade = mix(mix(0.62, 1.14, furrow01), mix(0.84, 1.06, furrow01), is_bio_stalk);
                        ALBEDO = COLOR.rgb * cavity_shade;
                        EMISSION = COLOR.rgb * (0.14 * is_bio_stalk * (0.65 + 0.35 * furrow01));
                        ROUGHNESS = mix(mix(0.94, 0.78, furrow01), 0.48, is_bio_stalk);
                        SPECULAR = mix(0.14, 0.36, is_bio_stalk);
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
                        vec3 wpos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
                        v_world_n = normalize((MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz);
                        v_radial_up = normalize(u_sphere_center - wpos);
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
                        float pulse = 0.85 + 0.15 * sin(TIME * 1.8 + v_local_pos.x * 3.1 + v_local_pos.z * 2.7);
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
    {
        var mat = new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = """
                    shader_type spatial;
                    render_mode blend_mix, depth_draw_opaque, cull_back, diffuse_burley;
                    uniform vec3 u_sphere_center = vec3(0.0);
                    varying vec3 v_world_pos;
                    void vertex() {
                        v_world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
                    }
                    void fragment() {
                        float pulse = 0.84 + 0.16 * sin(TIME * 2.2 + UV.x * 6.28318);
                        float is_gill_zone = smoothstep(0.72, 0.78, UV.y);
                        float gill_rib = pow(0.5 + 0.5 * sin(UV.x * 24.0 * 6.28318), 2.0);
                        float cap_margin = smoothstep(0.45, 0.68, UV.y) * (1.0 - is_gill_zone);

                        // Velvety upper cap (EMISSION <= 0.18) + HDR 2.4-3.8 underside radial gill ribs + SSS cap margin
                        float upper_emit = (0.07 + 0.09 * cap_margin) * pulse;
                        float gill_hdr = mix(2.4, 3.8, gill_rib) * smoothstep(0.72, 0.96, UV.y) * pulse;

                        vec3 sun_world = normalize(u_sphere_center - v_world_pos);
                        vec3 sun_view = normalize((VIEW_MATRIX * vec4(sun_world, 0.0)).xyz);
                        float sss = pow(clamp(dot(normalize(-VIEW), sun_view), 0.0, 1.0), 2.6) * cap_margin;

                        ALBEDO = COLOR.rgb * mix(0.92, 1.05, is_gill_zone);
                        float cap_emit = min(0.18, upper_emit + sss * 0.04);
                        EMISSION = COLOR.rgb * mix(cap_emit, gill_hdr, is_gill_zone);
                        BACKLIGHT = COLOR.rgb * (0.55 + 1.15 * cap_margin);
                        ROUGHNESS = mix(0.62, 0.24, is_gill_zone);
                        SPECULAR = mix(0.22, 0.55, is_gill_zone);
                    }
                    """
            }
        };
        mat.SetShaderParameter("u_sphere_center", sphereCenter);
        _radialMushroomMaterial = mat;
        return mat;
    }

    private static ShaderMaterial CreateRadialBasaltVentShaderMaterial()
    {
        return new ShaderMaterial
        {
            Shader = new Shader
            {
                Code = """
                    shader_type spatial;
                    render_mode blend_mix, depth_draw_opaque, cull_back, diffuse_burley;
                    varying vec3 v_local_pos;
                    varying vec3 v_local_n;

                    vec3 hash33_v(vec3 p) {
                        p = vec3(dot(p, vec3(127.1, 311.7, 74.7)), dot(p, vec3(269.5, 183.3, 246.1)), dot(p, vec3(113.5, 271.9, 124.6)));
                        return fract(sin(p) * 43758.5453123);
                    }

                    vec2 voronoi_f1_f2(vec3 x) {
                        vec3 n = floor(x);
                        vec3 f = fract(x);
                        float f1 = 8.0;
                        float f2 = 8.0;
                        for (int k = -1; k <= 1; k++) {
                            for (int j = -1; j <= 1; j++) {
                                for (int i = -1; i <= 1; i++) {
                                    vec3 g = vec3(float(i), float(j), float(k));
                                    vec3 o = hash33_v(n + g);
                                    vec3 r = g + o - f;
                                    float d = dot(r, r);
                                    if (d < f1) { f2 = f1; f1 = d; }
                                    else if (d < f2) { f2 = d; }
                                }
                            }
                        }
                        return vec2(sqrt(f1), sqrt(f2));
                    }

                    vec3 blackbody_magma(float t) {
                        vec3 crust = vec3(0.05, 0.04, 0.05);
                        vec3 ember = vec3(0.62, 0.05, 0.01);
                        vec3 crimson = vec3(1.35, 0.18, 0.02);
                        vec3 gold_hdr = vec3(3.00, 2.05, 0.42);
                        vec3 c = mix(crust, ember, smoothstep(0.0, 0.30, t));
                        c = mix(c, crimson, smoothstep(0.30, 0.65, t));
                        c = mix(c, gold_hdr, smoothstep(0.65, 1.0, t));
                        return c;
                    }

                    void vertex() {
                        v_local_pos = VERTEX;
                        v_local_n = normalize(NORMAL);
                    }

                    void fragment() {
                        float is_pool = step(0.95, UV.y);
                        vec3 cell_coord = v_local_pos * mix(4.6, 5.4, is_pool) + vec3(0.0, is_pool * TIME * 0.25, 0.0);
                        vec2 vor = voronoi_f1_f2(cell_coord);
                        float edge = vor.y - vor.x;

                        // Confine fissures strictly to recessed throat & inner column crevices
                        float radial_len = length(v_local_pos.xz);
                        float inward_face = smoothstep(0.25, -0.55, dot(normalize(v_local_pos.xz + vec2(1e-4)), normalize(v_local_n.xz + vec2(1e-4))));
                        float recess_zone = clamp(max(inward_face, smoothstep(0.62, 0.32, radial_len)) * smoothstep(0.08, 0.32, v_local_pos.y) * smoothstep(1.02, 0.56, v_local_pos.y), 0.0, 1.0);
                        float fissure_mask = (1.0 - smoothstep(0.015, 0.13, edge)) * recess_zone;
                        float pool_heat = mix(0.62, 1.0, 1.0 - smoothstep(0.04, 0.26, edge));
                        float pulse = 0.86 + 0.14 * sin(TIME * 2.4 + vor.x * 6.0);
                        float heat = clamp(max(fissure_mask * 0.94, is_pool * pool_heat) * pulse, 0.0, 1.0);

                        vec3 basalt_col = COLOR.rgb * mix(0.55, 0.92, clamp(v_local_pos.y, 0.0, 1.0));
                        vec3 magma_hdr = blackbody_magma(heat);

                        ALBEDO = mix(basalt_col, min(magma_hdr, vec3(1.0)), smoothstep(0.18, 0.55, heat));
                        EMISSION = magma_hdr * smoothstep(0.14, 0.28, heat);
                        ROUGHNESS = mix(0.90, 0.26, smoothstep(0.18, 0.72, heat));
                        SPECULAR = mix(0.12, 0.45, heat);
                    }
                    """
            }
        };
    }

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

                    void vertex() {
                        v_local_pos = VERTEX;
                        v_local_n = normalize(NORMAL);
                        v_local_cam = (inverse(MODEL_MATRIX) * vec4(CAMERA_POSITION_WORLD, 1.0)).xyz;
                    }

                    void fragment() {
                        float is_crystal = smoothstep(0.18, 0.22, UV.y);
                        float ndv = clamp(dot(normalize(NORMAL), normalize(VIEW)), 0.0, 1.0);
                        float fresnel = 0.04 + 0.96 * pow(1.0 - ndv, 5.0);

                        // Faux refraction parallax into an internal glowing quartz core (IOR 1.544)
                        vec3 view_local = normalize(v_local_pos - v_local_cam);
                        vec3 refr_dir = refract(view_local, normalize(v_local_n), 1.0 / 1.544);
                        vec3 inner_p = v_local_pos + refr_dir * 0.24;
                        float axis_dist = length(inner_p.xz);
                        float striation = 0.5 + 0.5 * sin(inner_p.y * 28.0 + inner_p.x * 9.0 + inner_p.z * 7.0);
                        float core_mask = smoothstep(0.46, 0.06, axis_dist) * (0.68 + 0.32 * striation);
                        float pulse = 0.86 + 0.14 * sin(TIME * 1.9 + UV.x * 6.28318);
                        float hdr_core = mix(0.45, 1.05, core_mask) * clamp(0.45 + 0.55 * UV.y, 0.0, 1.0) * pulse;

                        vec3 basalt_collar = COLOR.rgb * 0.78;
                        vec3 crystal_albedo = mix(COLOR.rgb * 0.55, vec3(0.56, 0.24, 0.92), fresnel * 0.38);
                        vec3 crystal_emit = COLOR.rgb * hdr_core + vec3(0.58, 0.24, 0.92) * (fresnel * 0.38);

                        ALBEDO = mix(basalt_collar, crystal_albedo, is_crystal);
                        EMISSION = crystal_emit * is_crystal;
                        ROUGHNESS = mix(0.90, 0.06, is_crystal);
                        SPECULAR = mix(0.10, 0.95, is_crystal);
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

                        float alpha = radial_fade * vert_fade * angle_fade * wisp * v_inst_data.b * v_inst_data.a * COLOR.a;
                        ALBEDO = mist_col;
                        ALPHA = clamp(alpha, 0.0, 0.16);
                    }
                    """
            }
        };
    }
}
