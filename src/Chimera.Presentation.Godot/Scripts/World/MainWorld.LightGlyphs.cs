using System;
using Chimera.Core.Common;
using Chimera.Core.HollowEarthRadial;
using Chimera.Presentation.Godot.Voxel;
using Godot;
using GVector2 = Godot.Vector2;
using GVector3 = Godot.Vector3;
using SVector3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// M2 (REQ-PRES-07 / REQ_VECTOR_GRAPHICS_AND_SDF.md §5.1-5.2):
/// Multi-State 1-Texture Light-Glyphs and Ground-Projected 14-Shell Parallax Grass.
/// Lazily generates a single deterministic RGBA8 Light-Glyph texture (Dormant / Mana-Pulse /
/// Corrupted + Height-Parallax mask) once at init and drives a ground-projected ParallaxGrass
/// MeshInstance3D oriented to local up in both Overworld and Hollow Earth with 0B steady-state GC.
/// </summary>
public partial class MainWorld
{
    private const int LightGlyphTexSize = 256;
    private const float ParallaxGrassPatchRadiusMeters = 14.0f;
    private const float ParallaxGrassUvFreq = 0.22f; // repeats per meter

    private static readonly StringName UniformLgGlyphTex = new("u_glyph_tex");
    private static readonly StringName UniformLgStateWeights = new("u_state_weights");
    private static readonly StringName UniformLgSimTime = new("u_sim_time");
    private static readonly StringName UniformLgHeroPos = new("u_hero_pos");
    private static readonly StringName UniformLgWindDir = new("u_wind_dir");
    private static readonly StringName UniformLgWindStrength = new("u_wind_strength");
    private static readonly StringName UniformLgUvScale = new("u_uv_scale");
    private static readonly StringName UniformLgUvOffset = new("u_uv_offset");
    private static readonly StringName UniformLgPatchRadius = new("u_patch_radius");
    private static readonly StringName UniformLgSliceY = new("u_slice_y");
    private static readonly StringName UniformLgIsRadial = new("u_is_radial");

    private MeshInstance3D? _parallaxGrassMeshInst;
    private ShaderMaterial? _parallaxGrassMat;
    private ImageTexture? _lightGlyphTexture;
    private ulong _lightGlyphBuiltSeed;
    private bool _hasLightGlyphRadialPrevPos;
    private GVector3 _lightGlyphLastRadialPos;
    private GVector2 _lightGlyphRadialUvOffset;

    private void EnsureLightGlyphParallaxGrassInitialized(ulong activeSeed)
    {
        if (_lightGlyphTexture == null || _lightGlyphBuiltSeed != activeSeed)
        {
            _lightGlyphTexture = BuildDeterministicLightGlyphTexture(activeSeed);
            _lightGlyphBuiltSeed = activeSeed;
            _parallaxGrassMat?.SetShaderParameter(UniformLgGlyphTex, _lightGlyphTexture);
        }

        if (_parallaxGrassMat == null)
        {
            Shader? shader = ResourceLoader.Load<Shader>("res://Shaders/light_glyph_parallax_grass.gdshader");
            if (shader == null) return;

            _parallaxGrassMat = new ShaderMaterial { Shader = shader };
            _parallaxGrassMat.SetShaderParameter(UniformLgGlyphTex, _lightGlyphTexture);
            _parallaxGrassMat.SetShaderParameter(UniformLgPatchRadius, ParallaxGrassPatchRadiusMeters);
            _parallaxGrassMat.SetShaderParameter(UniformLgUvScale, 2.0f * ParallaxGrassPatchRadiusMeters * ParallaxGrassUvFreq);
        }

        if (_parallaxGrassMeshInst == null || !IsInstanceValid(_parallaxGrassMeshInst))
        {
            _parallaxGrassMeshInst = new MeshInstance3D
            {
                Name = "ParallaxGrass",
                Mesh = BuildParallaxGrassPatchQuadMesh(ParallaxGrassPatchRadiusMeters),
                MaterialOverride = _parallaxGrassMat,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                ExtraCullMargin = 16.0f,
                Visible = false
            };
            AddChild(_parallaxGrassMeshInst);
        }
    }

    private void UpdateLightGlyphParallaxGrass(float delta)
    {
        if (_cameraController == null || !IsInsideTree()) return;

        bool isRadial = IsRadialHollowEarthActive;
        ulong activeSeed = isRadial
            ? (_radialHollowConfig.Seed != 0UL ? _radialHollowConfig.Seed : 0x3249654F4F44954UL)
            : (_config.Seed != 0UL ? _config.Seed : 0x3249654F4F44954UL);

        EnsureLightGlyphParallaxGrassInitialized(activeSeed);
        if (_parallaxGrassMeshInst == null || _parallaxGrassMat == null) return;

        GVector3 heroPos = _cameraController.HeroPosition;
        GVector3 groundPos;
        GVector3 localUp;
        GVector3 right;
        GVector3 forward;
        GVector2 uvOffset;
        float solarPulse = 0.0f;

        if (isRadial)
        {
            RadialBodyState body;
            lock (_radialSnapshotLock)
            {
                body = _radialHollowSnapshot.PlayerBody;
                solarPulse = _radialHollowSnapshot.PlayerSun.SolarPulse01;
            }

            if (heroPos.LengthSquared() < 1e-6f)
            {
                heroPos = new GVector3(body.Position.X, body.Position.Y, body.Position.Z);
            }

            GVector3 sphereCenter = new(_radialHollowConfig.SphereCenter.X, _radialHollowConfig.SphereCenter.Y, _radialHollowConfig.SphereCenter.Z);
            localUp = body.Up.LengthSquared() > 1e-6f
                ? new GVector3(body.Up.X, body.Up.Y, body.Up.Z).Normalized()
                : (sphereCenter - heroPos).LengthSquared() > 1e-6f
                    ? (sphereCenter - heroPos).Normalized()
                    : GVector3.Up;

            SVector3 outwardS = new(-localUp.X, -localUp.Y, -localUp.Z);
            float localInnerR = _radialHollowConfig.InnerRadius > 1.0f
                ? HollowSphereGenerator.EvaluateLocalInnerRadius(in _radialHollowConfig, outwardS)
                : 42.0f;

            float heroRadialR = (heroPos - sphereCenter).Length();
            if (MathF.Abs(heroRadialR - localInnerR) < 4.5f)
            {
                groundPos = sphereCenter + new GVector3(outwardS.X, outwardS.Y, outwardS.Z) * localInnerR + localUp * 0.03f;
            }
            else
            {
                groundPos = heroPos + localUp * 0.03f;
            }

            GVector3 refAxis = MathF.Abs(localUp.Y) < 0.92f ? GVector3.Up : GVector3.Right;
            right = refAxis.Cross(localUp).Normalized();
            forward = localUp.Cross(right).Normalized();

            if (!_hasLightGlyphRadialPrevPos)
            {
                _hasLightGlyphRadialPrevPos = true;
                _lightGlyphLastRadialPos = groundPos;
                _lightGlyphRadialUvOffset = GVector2.Zero;
            }
            else
            {
                GVector3 moveDelta = groundPos - _lightGlyphLastRadialPos;
                _lightGlyphLastRadialPos = groundPos;
                _lightGlyphRadialUvOffset = new GVector2(
                    WrapUnit01(_lightGlyphRadialUvOffset.X + moveDelta.Dot(right) * ParallaxGrassUvFreq),
                    WrapUnit01(_lightGlyphRadialUvOffset.Y + moveDelta.Dot(forward) * ParallaxGrassUvFreq));
            }
            uvOffset = _lightGlyphRadialUvOffset;
        }
        else
        {
            _hasLightGlyphRadialPrevPos = false;
            float surfY = _stratigraphy != null
                ? _stratigraphy.GetContinuousSurfaceElevation(heroPos.X, heroPos.Z)
                : heroPos.Y;

            bool underwater = heroPos.Y <= _config.WaterSeaLevelY + 0.25f && surfY <= _config.WaterSeaLevelY + 0.25f;
            bool slicedOut = _currentSliceY < VoxelSliceCapRenderer.SliceDisabledSentinel
                && surfY > _currentSliceY + 0.2f
                && heroPos.Y > _currentSliceY + 0.2f;
            if (underwater || slicedOut)
            {
                _parallaxGrassMeshInst.Visible = false;
                return;
            }

            float anchorY = heroPos.Y >= surfY - 3.5f ? surfY : heroPos.Y;
            groundPos = new GVector3(heroPos.X, anchorY + 0.025f, heroPos.Z);
            localUp = GVector3.Up;
            right = GVector3.Right;
            forward = GVector3.Back;
            uvOffset = new GVector2(
                WrapUnit01(groundPos.X * ParallaxGrassUvFreq),
                WrapUnit01(groundPos.Z * ParallaxGrassUvFreq));
        }

        _parallaxGrassMeshInst.Visible = true;
        _parallaxGrassMeshInst.GlobalTransform = new Transform3D(new Basis(right, localUp, forward), groundPos);

        ulong microTick = _snapshotBuffer?.Current?.MicroTickIndex ?? (ulong)_currentSimMicroTick;
        float simTime = microTick * SimulationConstants.FixedMicroDeltaTime;

        GVector2 windDir = new(0.85f, 0.52f);
        float windStrength = 0.90f;
        if (_snapshotBuffer != null)
        {
            var env = _snapshotBuffer.Current.Environment;
            GVector2 w = new(env.WindVelocityX, env.WindVelocityZ);
            float wLenSq = w.LengthSquared();
            if (wLenSq > 1e-4f)
            {
                float wLen = MathF.Sqrt(wLenSq);
                windDir = w / wLen;
                windStrength = Math.Clamp(0.45f + wLen * 0.10f, 0.55f, 1.85f);
            }
        }

        // Compute orthogonal Dormant / Mana-Pulse / Corrupted Light-Glyph weights from Core state
        float manaNorm = _latestElementalMagicSnapshot.MaxMana > 0.01f
            ? Math.Clamp(_latestElementalMagicSnapshot.Mana / _latestElementalMagicSnapshot.MaxMana, 0.0f, 1.0f)
            : 0.0f;
        float magicSurge = (_latestElementalMagicSnapshot.IsLevitating != 0 ? 0.30f : 0.0f)
            + (_latestElementalMagicSnapshot.Anchor.IsBound != 0 ? 0.18f : 0.0f)
            + (_latestElementalMagicSnapshot.ActiveIceWallCount > 0 ? 0.22f : 0.0f);
        float crystalWeight = _currentCavernBiomeBlend.Weights.CrystallineGeode;
        float fungiWeight = _currentCavernBiomeBlend.Weights.AbyssalFungi;
        float magmaWeight = _currentCavernBiomeBlend.Weights.HydrothermalMagma;
        float sporeDensity = _currentCavernBiomeBlend.SporeDensity01;

        float wMana = 0.14f + manaNorm * 0.22f + magicSurge + crystalWeight * 0.72f + solarPulse * 0.18f;
        float wCorrupt = 0.05f + sporeDensity * 0.45f + fungiWeight * 0.58f + magmaWeight * 0.32f;
        float wDormant = Math.Clamp(0.78f - crystalWeight * 0.42f - fungiWeight * 0.38f - magicSurge * 0.35f, 0.12f, 0.90f);
        float wInv = 1.0f / MathF.Max(0.0001f, wDormant + wMana + wCorrupt);
        GVector3 stateWeights = new(wDormant * wInv, wMana * wInv, wCorrupt * wInv);

        _parallaxGrassMat.SetShaderParameter(UniformLgStateWeights, stateWeights);
        _parallaxGrassMat.SetShaderParameter(UniformLgSimTime, simTime);
        _parallaxGrassMat.SetShaderParameter(UniformLgHeroPos, heroPos);
        _parallaxGrassMat.SetShaderParameter(UniformLgWindDir, windDir);
        _parallaxGrassMat.SetShaderParameter(UniformLgWindStrength, windStrength);
        _parallaxGrassMat.SetShaderParameter(UniformLgUvOffset, uvOffset);
        _parallaxGrassMat.SetShaderParameter(UniformLgSliceY, _currentSliceY);
        _parallaxGrassMat.SetShaderParameter(UniformLgIsRadial, isRadial ? 1.0f : 0.0f);
    }

    private static float WrapUnit01(float value)
    {
        float f = value - MathF.Floor(value);
        return f < 0.0f ? f + 1.0f : f;
    }

    private static ArrayMesh BuildParallaxGrassPatchQuadMesh(float halfExtent)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        GVector3 n = GVector3.Up;
        GVector3 v0 = new(-halfExtent, 0.0f, -halfExtent);
        GVector3 v1 = new(halfExtent, 0.0f, -halfExtent);
        GVector3 v2 = new(halfExtent, 0.0f, halfExtent);
        GVector3 v3 = new(-halfExtent, 0.0f, halfExtent);

        GVector2 uv0 = new(0.0f, 0.0f);
        GVector2 uv1 = new(1.0f, 0.0f);
        GVector2 uv2 = new(1.0f, 1.0f);
        GVector2 uv3 = new(0.0f, 1.0f);

        EmitLightGlyphTriCw(st, v0, v1, v2, n, uv0, uv1, uv2);
        EmitLightGlyphTriCw(st, v0, v2, v3, n, uv0, uv2, uv3);
        st.GenerateTangents();
        return st.Commit();
    }

    private static void EmitLightGlyphTriCw(
        SurfaceTool st,
        GVector3 a, GVector3 b, GVector3 c,
        GVector3 n,
        GVector2 uvA, GVector2 uvB, GVector2 uvC)
    {
        // Godot 4 CW front-face convention: (b - a) x (c - a) points opposite outward normal (dot < 0).
        if ((b - a).Cross(c - a).Dot(n) > 0.0f)
        {
            (b, c) = (c, b);
            (uvB, uvC) = (uvC, uvB);
        }
        st.SetNormal(n); st.SetUV(uvA); st.AddVertex(a);
        st.SetNormal(n); st.SetUV(uvB); st.AddVertex(b);
        st.SetNormal(n); st.SetUV(uvC); st.AddVertex(c);
    }

    private static ImageTexture BuildDeterministicLightGlyphTexture(ulong seed)
    {
        const int n = LightGlyphTexSize;
        byte[] rgba = new byte[n * n * 4];

        float p0 = ((SplitMixMist64(seed ^ 0x9E3779B97F4A7C15UL) & 0xFFFFUL) / 65535.0f) * TwoPiTrees;
        float p1 = ((SplitMixMist64(seed ^ 0xBF58476D1CE4E5B9UL) & 0xFFFFUL) / 65535.0f) * TwoPiTrees;

        for (int py = 0; py < n; py++)
        {
            float v = (float)py / n;
            float dy = v - 0.5f;
            float ay = TwoPiTrees * v;

            for (int px = 0; px < n; px++)
            {
                float u = (float)px / n;
                float dx = u - 0.5f;
                float ax = TwoPiTrees * u;

                // Seamless tileable periodic tuft & blade noise
                float tuftCoarse = 0.5f + 0.5f * MathF.Sin(ax * 5.0f + p0 + MathF.Cos(ay * 4.0f + p1))
                    * MathF.Cos(ay * 5.0f - p1 + MathF.Sin(ax * 3.0f));
                float tuftFine = 0.5f + 0.5f * MathF.Sin(ax * 19.0f + MathF.Cos(ay * 17.0f + p0))
                    * MathF.Cos(ay * 21.0f - MathF.Sin(ax * 13.0f + p1));
                float bladeHash = ((SplitMixMist64(seed ^ ((ulong)(uint)px * 0xD6E8FEB86659FD93UL) ^ ((ulong)(uint)py * 0xA5A3564E27F8862DUL)) >> 40) & 0xFFFFUL) / 65535.0f;

                // Dwarven Runic Ring, Octagonal Sigil & Axial Bars (deterministic geometric SDF)
                float rad = MathF.Sqrt(dx * dx + dy * dy);
                float ang = MathF.Atan2(dy, dx);
                float outerRing = MathF.Exp(-MathF.Pow((rad - 0.34f) / 0.022f, 2.0f));
                float innerRing = MathF.Exp(-MathF.Pow((rad - 0.19f) / 0.018f, 2.0f));
                float octDiamond = MathF.Exp(-MathF.Pow((MathF.Abs(dx) + MathF.Abs(dy) - 0.27f) / 0.020f, 2.0f));
                float tickSpokes = MathF.Exp(-MathF.Pow((rad - 0.265f) / 0.075f, 2.0f))
                    * MathF.Pow(MathF.Max(0.0f, MathF.Cos(ang * 8.0f)), 10.0f);
                float centerStar = MathF.Exp(-MathF.Pow(rad / 0.045f, 2.0f));
                float runeMask = Math.Clamp(MathF.Max(MathF.Max(outerRing, innerRing), MathF.Max(octDiamond, MathF.Max(tickSpokes * 0.85f, centerStar))), 0.0f, 1.0f);

                // R: Dormant grass/moss & carved rune silhouette
                float dormantMoss = Math.Clamp(tuftCoarse * 0.62f + tuftFine * 0.38f + runeMask * 0.22f, 0.0f, 1.0f);

                // G: Mana-Active glowing Dwarven rune & crystal shoot harmonic
                float crystalShoot = MathF.Pow(Math.Clamp(tuftFine * 0.72f + bladeHash * 0.28f, 0.0f, 1.0f), 1.4f);
                float manaChannel = Math.Clamp(runeMask * 0.94f + crystalShoot * 0.42f * (1.0f - runeMask * 0.5f), 0.0f, 1.0f);

                // B: Corrupted spore-vein & thorny bramble harmonic
                float veinWave = MathF.Abs(MathF.Sin(ax * 4.0f + MathF.Sin(ay * 6.0f + p1) * 1.6f));
                float sporeVein = MathF.Exp(-MathF.Pow(veinWave / 0.24f, 2.0f));
                float brambleNode = MathF.Pow(Math.Clamp(0.5f + 0.5f * MathF.Sin(ax * 11.0f + ay * 9.0f + p0), 0.0f, 1.0f), 3.0f);
                float corruptChannel = Math.Clamp(sporeVein * 0.78f + brambleNode * 0.42f + runeMask * 0.35f, 0.0f, 1.0f);

                // A: Height-parallax field (0..1), clearing slightly inside deep Dwarven rune grooves
                float rawHeight = tuftCoarse * 0.42f + tuftFine * 0.40f + bladeHash * 0.18f;
                float heightParallax = Math.Clamp(rawHeight * (1.0f - runeMask * 0.55f), 0.0f, 1.0f);

                int idx = (py * n + px) * 4;
                rgba[idx] = (byte)Math.Clamp((int)MathF.Round(dormantMoss * 255.0f), 0, 255);
                rgba[idx + 1] = (byte)Math.Clamp((int)MathF.Round(manaChannel * 255.0f), 0, 255);
                rgba[idx + 2] = (byte)Math.Clamp((int)MathF.Round(corruptChannel * 255.0f), 0, 255);
                rgba[idx + 3] = (byte)Math.Clamp((int)MathF.Round(heightParallax * 255.0f), 0, 255);
            }
        }

        Image img = Image.CreateFromData(n, n, false, Image.Format.Rgba8, rgba);
        img.GenerateMipmaps();
        return ImageTexture.CreateFromImage(img);
    }
}
