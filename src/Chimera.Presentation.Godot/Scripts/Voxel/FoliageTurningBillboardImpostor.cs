using System;
using Godot;
using GColor = Godot.Color;
using GVector2 = Godot.Vector2;
using GVector3 = Godot.Vector3;

namespace Chimera.Presentation.Godot.Voxel;

/// <summary>
/// Distant (&gt; 25m / LOD2+) 1-Quad Turning-Billboard Foliage Impostor builder (REQ-ECO-06).
/// Constructs a strict 1-quad (4-vertex, 2 CW-wound triangle) <see cref="ArrayMesh"/>,
/// a deterministic 2x2 botanical Light-Glyph <see cref="ImageTexture"/> atlas
/// (broadleaf leaves, conifer boughs, jungle palm fronds, swamp willow),
/// and the <see cref="ShaderMaterial"/> bound to <c>foliage_turning_billboard_impostor.gdshader</c>.
/// Zero BoxMesh/SphereMesh mockups and 0-byte steady-state GC after initialization.
/// </summary>
public static class FoliageTurningBillboardImpostor
{
    public const string ImpostorShaderPath = "res://Shaders/foliage_turning_billboard_impostor.gdshader";
    public const int AtlasSize = 512;
    public const int AtlasTileSize = 256;
    public const int AtlasCols = 2;
    public const int AtlasRows = 2;
    public const ulong DefaultSeed = 0x3249654F4F44954UL;

    public static readonly StringName UniformFoliageAtlas = new("u_foliage_atlas");
    public static readonly StringName UniformSimTime = new("u_sim_time");
    public static readonly StringName UniformWindVel = new("u_wind_vel");
    public static readonly StringName UniformSunDir = new("u_sun_dir");
    public static readonly StringName UniformSunPulse = new("u_sun_pulse");
    public static readonly StringName UniformSliceY = new("u_slice_y");
    public static readonly StringName UniformSeasonShed = new("u_season_shed");
    public static readonly StringName UniformAtlasCols = new("u_atlas_cols");
    public static readonly StringName UniformAtlasRows = new("u_atlas_rows");

    /// <summary>
    /// Builds an exact 1-quad (4 vertices, 2 Godot CW-wound triangles) root-anchored billboard mesh
    /// spanning X in [-0.5, +0.5], Y in [0.0, 1.0], Z = 0, facing +Z. Zero BoxMesh/SphereMesh mockups.
    /// </summary>
    public static ArrayMesh BuildSingleQuadImpostorMesh()
    {
        GVector3 p0 = new(-0.5f, 0.0f, 0.0f);
        GVector3 p1 = new(0.5f, 0.0f, 0.0f);
        GVector3 p2 = new(0.5f, 1.0f, 0.0f);
        GVector3 p3 = new(-0.5f, 1.0f, 0.0f);

        GVector3 normal = GVector3.Back;
        GVector3[] verts = { p0, p1, p2, p3 };
        GVector3[] norms = { normal, normal, normal, normal };
        GVector2[] uvs =
        {
            new(0.0f, 0.0f),
            new(1.0f, 0.0f),
            new(1.0f, 1.0f),
            new(0.0f, 1.0f)
        };
        GColor[] colors =
        {
            GColor.Color8(255, 255, 255),
            GColor.Color8(255, 255, 255),
            GColor.Color8(255, 255, 255),
            GColor.Color8(255, 255, 255)
        };

        // Godot 4 CW front-face convention for +Z normal: (vb - va) x (vc - va) points toward -Z.
        int[] indices =
        {
            0, 2, 1,
            0, 3, 2
        };

        var arrays = new global::Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = verts;
        arrays[(int)Mesh.ArrayType.Normal] = norms;
        arrays[(int)Mesh.ArrayType.TexUV] = uvs;
        arrays[(int)Mesh.ArrayType.Color] = colors;
        arrays[(int)Mesh.ArrayType.Index] = indices;

        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        return mesh;
    }

    /// <summary>
    /// Creates a configured turning-billboard foliage impostor <see cref="ShaderMaterial"/>
    /// with a deterministic foliage Light-Glyph atlas bound.
    /// </summary>
    public static ShaderMaterial CreateImpostorMaterial()
    {
        return CreateImpostorMaterial(foliageAtlas: null, seed: DefaultSeed);
    }

    /// <summary>
    /// Creates a configured turning-billboard foliage impostor <see cref="ShaderMaterial"/>
    /// bound to <paramref name="foliageAtlas"/> (or generates a deterministic atlas for <paramref name="seed"/>).
    /// </summary>
    public static ShaderMaterial CreateImpostorMaterial(Texture2D? foliageAtlas, ulong seed = DefaultSeed)
    {
        Shader? shader = ResourceLoader.Load<Shader>(ImpostorShaderPath);
        Texture2D atlas = foliageAtlas ?? BuildFoliageLightGlyphAtlas(seed);

        var mat = new ShaderMaterial();
        if (shader != null)
        {
            mat.Shader = shader;
        }
        mat.SetShaderParameter(UniformFoliageAtlas, atlas);
        mat.SetShaderParameter(UniformAtlasCols, (float)AtlasCols);
        mat.SetShaderParameter(UniformAtlasRows, (float)AtlasRows);
        mat.SetShaderParameter(UniformSimTime, 0.0f);
        mat.SetShaderParameter(UniformWindVel, new GVector2(4.2f, 1.4f));
        mat.SetShaderParameter(UniformSunDir, new GVector3(0.45f, 0.78f, 0.42f).Normalized());
        mat.SetShaderParameter(UniformSunPulse, 0.5f);
        mat.SetShaderParameter(UniformSliceY, 256.0f);
        mat.SetShaderParameter(UniformSeasonShed, 0.0f);
        return mat;
    }

    /// <summary>
    /// Builds a deterministic 512x512 RGBA8 2x2 botanical Light-Glyph atlas <see cref="ImageTexture"/>:
    /// Tile (0,0) = Broadleaf Leaves, Tile (1,0) = Conifer Boughs,
    /// Tile (0,1) = Jungle Palm Fronds, Tile (1,1) = Swamp Willow.
    /// Channels: R = silhouette/foliage density, G = sun-dappled vein/Light-Glyph energy,
    /// B = depth bulge for view-rotated normal perturbation, A = crisp alpha-cutout mask.
    /// </summary>
    public static ImageTexture BuildFoliageLightGlyphAtlas(ulong seed = DefaultSeed)
    {
        byte[] rgba = new byte[AtlasSize * AtlasSize * 4];
        float p0 = ((SplitMix64(seed ^ 0x9E3779B97F4A7C15UL) & 0xFFFFUL) / 65535.0f) * MathF.Tau;
        float p1 = ((SplitMix64(seed ^ 0xBF58476D1CE4E5B9UL) & 0xFFFFUL) / 65535.0f) * MathF.Tau;

        for (int tileY = 0; tileY < AtlasRows; tileY++)
        {
            for (int tileX = 0; tileX < AtlasCols; tileX++)
            {
                int glyphKind = tileY * AtlasCols + tileX; // 0=Leaves, 1=Conifer, 2=PalmFronds, 3=SwampWillow
                int baseX = tileX * AtlasTileSize;
                int baseY = tileY * AtlasTileSize;

                for (int ly = 0; ly < AtlasTileSize; ly++)
                {
                    // Image row 0 = crown top, row AtlasTileSize-1 = crown base
                    float vTopDown = (ly + 0.5f) / AtlasTileSize;
                    float ny = (vTopDown - 0.5f) * 2.0f; // [-1 top .. +1 bottom]

                    for (int lx = 0; lx < AtlasTileSize; lx++)
                    {
                        float u = (lx + 0.5f) / AtlasTileSize;
                        float nx = (u - 0.5f) * 2.0f; // [-1 left .. +1 right]

                        EvaluateFoliageTileSample(
                            glyphKind,
                            nx,
                            ny,
                            p0,
                            p1,
                            out float densityR,
                            out float glyphEnergyG,
                            out float depthBulgeB,
                            out float alphaA);

                        int px = baseX + lx;
                        int py = baseY + ly;
                        int idx = (py * AtlasSize + px) * 4;
                        rgba[idx] = ToByte(densityR);
                        rgba[idx + 1] = ToByte(glyphEnergyG);
                        rgba[idx + 2] = ToByte(depthBulgeB);
                        rgba[idx + 3] = ToByte(alphaA);
                    }
                }
            }
        }

        Image img = Image.CreateFromData(AtlasSize, AtlasSize, false, Image.Format.Rgba8, rgba);
        img.GenerateMipmaps();
        return ImageTexture.CreateFromImage(img);
    }

    private static void EvaluateFoliageTileSample(
        int glyphKind,
        float nx,
        float ny,
        float p0,
        float p1,
        out float densityR,
        out float glyphEnergyG,
        out float depthBulgeB,
        out float alphaA)
    {
        float leafMicro = 0.5f + 0.5f * MathF.Sin(nx * 22.0f + p0 + MathF.Cos(ny * 19.0f + p1))
                                       * MathF.Cos(ny * 24.0f - p1 + MathF.Sin(nx * 17.0f));
        float edgeRuffle = 0.065f * MathF.Sin(nx * 14.0f + ny * 18.0f + p0)
                         + 0.040f * MathF.Cos(nx * 25.0f - ny * 21.0f + p1);

        if (glyphKind == 0)
        {
            // Broadleaf / Oak Leaves: overlapping 5-lobe organic foliage crown
            float d0 = EllipseDist(nx, ny + 0.14f, 0.56f, 0.54f);
            float d1 = EllipseDist(nx + 0.36f, ny + 0.02f, 0.44f, 0.40f);
            float d2 = EllipseDist(nx - 0.36f, ny + 0.04f, 0.44f, 0.40f);
            float d3 = EllipseDist(nx + 0.22f, ny - 0.26f, 0.42f, 0.36f);
            float d4 = EllipseDist(nx - 0.22f, ny - 0.24f, 0.42f, 0.36f);
            float minD = MathF.Min(d0, MathF.Min(MathF.Min(d1, d2), MathF.Min(d3, d4))) + edgeRuffle;

            alphaA = SmoothStep(1.08f, 0.88f, minD);
            float dome = MathF.Sqrt(Math.Clamp(1.0f - minD * minD * 0.72f, 0.0f, 1.0f));
            depthBulgeB = Math.Clamp(dome * 0.78f + leafMicro * 0.22f, 0.0f, 1.0f);
            densityR = Math.Clamp((1.0f - minD * 0.45f) * (0.68f + 0.32f * leafMicro), 0.0f, 1.0f);
            float sunTip = Math.Clamp(0.55f - ny * 0.42f, 0.0f, 1.0f);
            glyphEnergyG = Math.Clamp(sunTip * 0.55f + leafMicro * 0.45f, 0.0f, 1.0f);
        }
        else if (glyphKind == 1)
        {
            // Conifer Boughs: stepped conical evergreen tiers with needle spikes
            float hTop = Math.Clamp((ny + 0.88f) / 1.72f, 0.0f, 1.0f); // 0=apex .. 1=base
            float tierWave = 1.0f + 0.20f * MathF.Sin(hTop * 22.0f + p0 * 0.25f);
            float needleFringe = 0.055f * MathF.Abs(MathF.Sin(nx * 36.0f + ny * 28.0f));
            float halfW = (0.08f + hTop * 0.76f) * tierWave;
            float dist = (ny < -0.88f || ny > 0.84f) ? 2.0f : (MathF.Abs(nx) + needleFringe) / MathF.Max(0.06f, halfW);

            alphaA = SmoothStep(1.05f, 0.82f, dist);
            float coneDome = MathF.Sqrt(Math.Clamp(1.0f - dist * dist * 0.80f, 0.0f, 1.0f));
            float boughShelf = 0.5f + 0.5f * MathF.Sin(hTop * 22.0f);
            depthBulgeB = Math.Clamp(coneDome * 0.72f + boughShelf * 0.16f + leafMicro * 0.12f, 0.0f, 1.0f);
            densityR = Math.Clamp((0.62f + 0.38f * boughShelf) * (0.72f + 0.28f * leafMicro), 0.0f, 1.0f);
            glyphEnergyG = Math.Clamp((1.0f - hTop * 0.48f) * 0.65f + leafMicro * 0.35f, 0.0f, 1.0f);
        }
        else if (glyphKind == 2)
        {
            // Jungle Palm Fronds: radiating arching pinnate fronds from crown hub
            float dx = nx;
            float dy = ny + 0.10f;
            float r = MathF.Sqrt(dx * dx + dy * dy);
            float ang = MathF.Atan2(dy, dx);
            float frondArms = MathF.Pow(Math.Clamp(MathF.Cos(ang * 4.5f + r * 2.2f + p0 * 0.15f) * 0.5f + 0.5f, 0.0f, 1.0f), 0.65f);
            float leaflets = 0.5f + 0.5f * MathF.Sin(r * 34.0f - MathF.Abs(ang) * 10.0f);
            float umbrellaMask = EllipseDist(nx, ny + 0.15f, 0.88f, 0.62f);
            float frondDist = umbrellaMask - frondArms * 0.22f + (1.0f - leaflets) * 0.07f;

            alphaA = SmoothStep(1.02f, 0.78f, frondDist);
            float frondRib = Math.Clamp(frondArms * 0.70f + leaflets * 0.30f, 0.0f, 1.0f);
            depthBulgeB = Math.Clamp(MathF.Sqrt(Math.Clamp(1.0f - r * 0.65f, 0.0f, 1.0f)) * 0.65f + frondRib * 0.35f, 0.0f, 1.0f);
            densityR = Math.Clamp(frondRib * 0.80f + leafMicro * 0.20f, 0.0f, 1.0f);
            glyphEnergyG = Math.Clamp(frondArms * 0.55f + (0.5f - ny * 0.45f) * 0.45f, 0.0f, 1.0f);
        }
        else
        {
            // Swamp Willow: domed crown + cascading vertical weeping vine curtains
            float topDome = EllipseDist(nx, ny + 0.32f, 0.78f, 0.50f) + edgeRuffle * 0.7f;
            float strandWave = 0.5f + 0.5f * MathF.Sin(nx * 32.0f + MathF.Sin(ny * 7.0f + p1) * 1.4f);
            float curtainEnvelope = EllipseDist(nx, ny - 0.18f, 0.82f, 0.88f);
            float weepingDist = curtainEnvelope + (1.0f - strandWave) * 0.24f;
            float minD = MathF.Min(topDome, weepingDist);

            alphaA = SmoothStep(1.04f, 0.80f, minD);
            float dome = MathF.Sqrt(Math.Clamp(1.0f - minD * minD * 0.68f, 0.0f, 1.0f));
            depthBulgeB = Math.Clamp(dome * 0.68f + strandWave * 0.22f + leafMicro * 0.10f, 0.0f, 1.0f);
            densityR = Math.Clamp(strandWave * 0.64f + leafMicro * 0.36f, 0.0f, 1.0f);
            glyphEnergyG = Math.Clamp((0.55f - ny * 0.38f) * 0.58f + strandWave * 0.42f, 0.0f, 1.0f);
        }
    }

    private static float EllipseDist(float dx, float dy, float rx, float ry)
    {
        float x = dx / rx;
        float y = dy / ry;
        return MathF.Sqrt(x * x + y * y);
    }

    private static float SmoothStep(float edge0, float edge1, float x)
    {
        float t = Math.Clamp((x - edge0) / (edge1 - edge0), 0.0f, 1.0f);
        return t * t * (3.0f - 2.0f * t);
    }

    private static byte ToByte(float v)
    {
        return (byte)Math.Clamp((int)MathF.Round(v * 255.0f), 0, 255);
    }

    private static ulong SplitMix64(ulong x)
    {
        x += 0x9E3779B97F4A7C15UL;
        x = (x ^ (x >> 30)) * 0xBF58476D1CE4E5B9UL;
        x = (x ^ (x >> 27)) * 0x94D049BB133111EBUL;
        return x ^ (x >> 31);
    }
}
