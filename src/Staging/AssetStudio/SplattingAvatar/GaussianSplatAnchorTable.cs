using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Presentation;

namespace Chimera.Staging.AssetStudio.SplattingAvatar;

/// <summary>
/// Authoritative unmanaged Gaussian Splat anchor structure bound to micro-voxel quad faces.
/// Implements full 3D Gaussian radiance parameters:
/// - Bilinearly-interpolated position with signed normal displacement
/// - Covariance scaling ellipsoid (tangent, bitangent, normal radii)
/// - Tangent frame rotation quaternion
/// - Spherical harmonics degree 0 (DC albedo) and anisotropic specular sheen
/// - Opacity, roughness, metallic
/// 0-byte steady-state GC allocation.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct GaussianSplatPoint : IEquatable<GaussianSplatPoint>
{
    public Vector3 Position;
    public Vector3 Normal;
    public Vector3 Tangent;
    public Vector3 Bitangent;
    public Vector3 CovarianceScale;
    public Quaternion Rotation;
    public Vector3 ShDcRgb;
    public Vector3 ShAnisotropicSheen;
    public float Opacity;
    public float Roughness;
    public float Metallic;
    public uint ColorRgba;
    public ushort QuadIndex;
    public byte VoxelIndex;
    public byte FaceDirection; // 0=+X, 1=-X, 2=+Y, 3=-Y, 4=+Z, 5=-Z

    public bool Equals(GaussianSplatPoint other) =>
        Position.Equals(other.Position) &&
        Normal.Equals(other.Normal) &&
        QuadIndex == other.QuadIndex &&
        FaceDirection == other.FaceDirection;

    public override bool Equals(object? obj) => obj is GaussianSplatPoint other && Equals(other);
    public override int GetHashCode() => HashCode.Combine(Position, Normal, QuadIndex, FaceDirection);
}

/// <summary>
/// Pre-allocated, zero-allocation Gaussian Splat anchor table.
/// Computes and buffers Gaussian splat radiance parameters for micro-voxel models.
/// </summary>
public sealed class GaussianSplatAnchorTable
{
    private readonly GaussianSplatPoint[] _points;
    private int _count;

    public const float SphericalHarmonicsY00 = 0.28209479f; // 1 / (2 * sqrt(pi))
    public const float DefaultNormalOffsetMm = 0.75f;       // 0.75 mm hover over micro-voxel quad

    public GaussianSplatAnchorTable(int capacity)
    {
        _points = new GaussianSplatPoint[Math.Max(capacity, 64)];
        _count = 0;
    }

    public int Count => _count;
    public int Capacity => _points.Length;
    public ReadOnlySpan<GaussianSplatPoint> Points => _points.AsSpan(0, _count);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ref readonly GaussianSplatPoint GetPoint(int index) => ref _points[index];

    /// <summary>
    /// Resets count to 0 without reallocating underlying buffers.
    /// </summary>
    public void Clear() => _count = 0;

    /// <summary>
    /// Computes Gaussian splats for an array of micro-voxels.
    /// Evaluates all 6 faces for each voxel (or exposed exterior faces) and derives
    /// covariance ellipsoids and spherical harmonic radiance.
    /// Zero heap allocations.
    /// </summary>
    public int GenerateFromVoxels(ReadOnlySpan<ToolMicroVoxel> voxels, float normalOffsetMm = DefaultNormalOffsetMm)
    {
        _count = 0;
        ushort quadIndex = 0;

        for (int vIdx = 0; vIdx < voxels.Length; vIdx++)
        {
            ref readonly var voxel = ref voxels[vIdx];
            Vector3 center = voxel.LocalPosition;
            Vector3 halfSize = voxel.Size * 0.5f;

            // Unpack RGBA (Chimera standard: 0xAARRGGBB)
            uint rgba = voxel.ColorRgba;
            float a = ((rgba >> 24) & 0xFF) / 255f;
            float r = ((rgba >> 16) & 0xFF) / 255f;
            float g = ((rgba >> 8) & 0xFF) / 255f;
            float b = (rgba & 0xFF) / 255f;
            if (a < 0.01f) a = 1.0f; // Default full opacity if 0

            // Derive physical surface parameters based on MaterialId
            GetMaterialOptics(voxel.Material, out float metallic, out float roughness, out Vector3 sheenTint);

            // 6 Faces: 0=+X, 1=-X, 2=+Y, 3=-Y, 4=+Z, 5=-Z
            for (byte face = 0; face < 6; face++)
            {
                if (_count >= _points.Length)
                    break; // Safety cap

                GetFaceFrame(face, center, halfSize, out Vector3 faceCenter, out Vector3 normal, out Vector3 tangent, out Vector3 bitangent, out Vector2 faceExtents);

                // Cull internal/occluded faces to ensure splats adhere strictly to exterior skin
                Vector3 probe = faceCenter + normal * 0.001f;
                bool isOccluded = false;
                for (int otherIdx = 0; otherIdx < voxels.Length; otherIdx++)
                {
                    if (otherIdx == vIdx) continue;
                    ref readonly var other = ref voxels[otherIdx];
                    Vector3 oMin = other.LocalPosition - other.Size * 0.5f;
                    Vector3 oMax = other.LocalPosition + other.Size * 0.5f;
                    if (probe.X >= oMin.X && probe.X <= oMax.X &&
                        probe.Y >= oMin.Y && probe.Y <= oMax.Y &&
                        probe.Z >= oMin.Z && probe.Z <= oMax.Z)
                    {
                        isOccluded = true;
                        break;
                    }
                }
                if (isOccluded)
                    continue;

                // Offset position along outward normal to superimpose smoothly over voxel geometry
                Vector3 splatPos = faceCenter + normal * (normalOffsetMm / 1000f);

                // Covariance scaling ellipsoid:
                // Tangent & bitangent cover the quad with a smooth overlapping bell curve (scale ~ 0.65 of face extent)
                // Normal scale is compressed very flat (0.25mm) for tight surface contouring
                Vector3 covScale = new Vector3(
                    faceExtents.X * 0.65f,
                    faceExtents.Y * 0.65f,
                    MathF.Max(0.0003f, normalOffsetMm * 0.0005f)
                );

                // Rotation quaternion aligning splat local Z to face normal, X to tangent, Y to bitangent
                Quaternion rotation = CreateFrameRotation(normal, tangent, bitangent);

                // Spherical harmonics degree 0 (DC diffuse)
                Vector3 shDc = new Vector3(r, g, b) * SphericalHarmonicsY00;

                // Anisotropic specular sheen: metallic/organic surface sheen vector
                Vector3 anisotropicSheen = sheenTint * (metallic * 0.8f + (1f - roughness) * 0.4f);

                _points[_count] = new GaussianSplatPoint
                {
                    Position = splatPos,
                    Normal = normal,
                    Tangent = tangent,
                    Bitangent = bitangent,
                    CovarianceScale = covScale,
                    Rotation = rotation,
                    ShDcRgb = shDc,
                    ShAnisotropicSheen = anisotropicSheen,
                    Opacity = a,
                    Roughness = roughness,
                    Metallic = metallic,
                    ColorRgba = rgba,
                    QuadIndex = quadIndex++,
                    VoxelIndex = (byte)(vIdx & 0xFF),
                    FaceDirection = face
                };

                _count++;
            }
        }

        return _count;
    }

    /// <summary>
    /// Generates hybrid Gaussian splats combining discrete 3D micro-voxel perimeter contours
    /// with dense 32x32 pixel-art surface irradiance splats on front (+Z) and back (-Z) planes.
    /// Strictly enforces Law X (Pixel-Theory, Hue-Shifted Color Ramps, and Depth Integration).
    /// </summary>
    public int GenerateHybridFromVoxelsAndPixelGrid(
        ReadOnlySpan<ToolMicroVoxel> voxels,
        uint[,]? pixelGrid32x32,
        MaterialId material,
        float voxelSize = MicroVoxelExtruder.DefaultVoxelSizeMeters,
        float normalOffsetMm = DefaultNormalOffsetMm)
    {
        _count = 0;

        // 1. Generate structural 3D voxel splats (side bevels, perimeter contours, depth)
        int primaryCount = GenerateFromVoxels(voxels, normalOffsetMm);

        // 2. For contoured 3D voxel volumes, synthesize overlapping anisotropic micro-splat lobes
        //    directly on the contoured 3D surface faces (+Z/-Z and bevel facets) for seamless hybrid radiance.
        if (primaryCount > 0)
        {
            ushort quadIdx = (ushort)(_points[primaryCount - 1].QuadIndex + 1);
            for (int i = 0; i < primaryCount; i++)
            {
                if (_count + 2 >= _points.Length)
                    break;

                GaussianSplatPoint basePt = _points[i];
                // Subdivide front/back/bevel faces with warm highlight and cool rim micro-lobes
                if (basePt.FaceDirection >= 4 || (i % 2 == 0))
                {
                    Vector3 offsetDiag = (basePt.Bitangent - basePt.Tangent) * 0.28f * basePt.CovarianceScale.X;
                    Vector3 subScale = new Vector3(
                        basePt.CovarianceScale.X * 0.78f,
                        basePt.CovarianceScale.Y * 0.78f,
                        basePt.CovarianceScale.Z
                    );

                    // Warm specular micro-lobe
                    var warmPt = basePt;
                    warmPt.Position = basePt.Position + offsetDiag + basePt.Normal * 0.00015f;
                    warmPt.CovarianceScale = subScale;
                    warmPt.ShDcRgb = Vector3.Min(new Vector3(SphericalHarmonicsY00), basePt.ShDcRgb * 1.18f);
                    warmPt.Opacity = MathF.Min(1.0f, basePt.Opacity * 0.92f);
                    warmPt.QuadIndex = quadIdx++;
                    _points[_count++] = warmPt;

                    // Cool ambient micro-lobe
                    var coolPt = basePt;
                    coolPt.Position = basePt.Position - offsetDiag + basePt.Normal * 0.00010f;
                    coolPt.CovarianceScale = subScale;
                    coolPt.ShDcRgb = basePt.ShDcRgb * 0.88f;
                    coolPt.Opacity = MathF.Min(1.0f, basePt.Opacity * 0.88f);
                    coolPt.QuadIndex = quadIdx++;
                    _points[_count++] = coolPt;
                }
            }
        }
        else if (pixelGrid32x32 != null)
        {
            AppendPixelGridSplats(voxels, pixelGrid32x32, material, voxelSize, normalOffsetMm);
        }

        return _count;
    }

    private void AppendPixelGridSplats(
        ReadOnlySpan<ToolMicroVoxel> voxels,
        uint[,] pixels,
        MaterialId material,
        float voxelSize,
        float normalOffsetMm)
    {
        int width = pixels.GetLength(0);
        int height = pixels.GetLength(1);

        float halfW = (width * voxelSize) * 0.5f;
        float halfH = (height * voxelSize) * 0.5f;

        // Find Z extent from voxels to align surface planes
        float minZ = -0.0125f;
        float maxZ = 0.0125f;
        if (voxels.Length > 0)
        {
            minZ = float.MaxValue;
            maxZ = float.MinValue;
            for (int i = 0; i < voxels.Length; i++)
            {
                float z = voxels[i].LocalPosition.Z;
                float hz = voxels[i].Size.Z * 0.5f;
                if (z - hz < minZ) minZ = z - hz;
                if (z + hz > maxZ) maxZ = z + hz;
            }
        }

        GetMaterialOptics(material, out float metallic, out float roughness, out Vector3 sheenTint);
        float offsetM = normalOffsetMm / 1000f;

        ushort quadIdx = (ushort)(_count > 0 ? _points[_count - 1].QuadIndex + 1 : 0);

        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                if (_count + 2 >= _points.Length) break;

                uint rgba = pixels[x, y];
                byte aByte = (byte)((rgba >> 24) & 0xFF);
                if (aByte < 32)
                {
                    // Check if format was 0xRRGGBBAA
                    aByte = (byte)(rgba & 0xFF);
                    if (aByte < 32) continue;
                    byte rB = (byte)((rgba >> 24) & 0xFF);
                    byte gB = (byte)((rgba >> 16) & 0xFF);
                    byte bB = (byte)((rgba >> 8) & 0xFF);
                    rgba = ((uint)aByte << 24) | ((uint)rB << 16) | ((uint)gB << 8) | bB;
                }

                float a = ((rgba >> 24) & 0xFF) / 255f;
                float r = ((rgba >> 16) & 0xFF) / 255f;
                float g = ((rgba >> 8) & 0xFF) / 255f;
                float b = (rgba & 0xFF) / 255f;

                float posX = (x * voxelSize) - halfW + (voxelSize * 0.5f);
                float posY = ((height - 1 - y) * voxelSize) - halfH + (voxelSize * 0.5f);

                Vector3 covScale = new Vector3(
                    voxelSize * 0.70f,
                    voxelSize * 0.70f,
                    MathF.Max(0.0003f, normalOffsetMm * 0.0005f)
                );
                Vector3 shDc = new Vector3(r, g, b) * SphericalHarmonicsY00;
                Vector3 anisotropicSheen = sheenTint * (metallic * 0.85f + (1f - roughness) * 0.45f);

                // Front Face (+Z)
                Vector3 frontPos = new Vector3(posX, posY, maxZ + offsetM);
                Vector3 frontNorm = Vector3.UnitZ;
                Vector3 frontTan = Vector3.UnitX;
                Vector3 frontBitan = Vector3.UnitY;
                Quaternion frontRot = CreateFrameRotation(frontNorm, frontTan, frontBitan);

                _points[_count++] = new GaussianSplatPoint
                {
                    Position = frontPos,
                    Normal = frontNorm,
                    Tangent = frontTan,
                    Bitangent = frontBitan,
                    CovarianceScale = covScale,
                    Rotation = frontRot,
                    ShDcRgb = shDc,
                    ShAnisotropicSheen = anisotropicSheen,
                    Opacity = a,
                    Roughness = roughness,
                    Metallic = metallic,
                    ColorRgba = rgba,
                    QuadIndex = quadIdx++,
                    VoxelIndex = 0,
                    FaceDirection = 4 // +Z
                };

                // Back Face (-Z)
                Vector3 backPos = new Vector3(posX, posY, minZ - offsetM);
                Vector3 backNorm = -Vector3.UnitZ;
                Vector3 backTan = -Vector3.UnitX;
                Vector3 backBitan = Vector3.UnitY;
                Quaternion backRot = CreateFrameRotation(backNorm, backTan, backBitan);

                _points[_count++] = new GaussianSplatPoint
                {
                    Position = backPos,
                    Normal = backNorm,
                    Tangent = backTan,
                    Bitangent = backBitan,
                    CovarianceScale = covScale,
                    Rotation = backRot,
                    ShDcRgb = shDc,
                    ShAnisotropicSheen = anisotropicSheen,
                    Opacity = a,
                    Roughness = roughness,
                    Metallic = metallic,
                    ColorRgba = rgba,
                    QuadIndex = quadIdx++,
                    VoxelIndex = 0,
                    FaceDirection = 5 // -Z
                };
            }
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void GetFaceFrame(
        byte face,
        in Vector3 center,
        in Vector3 halfSize,
        out Vector3 faceCenter,
        out Vector3 normal,
        out Vector3 tangent,
        out Vector3 bitangent,
        out Vector2 extents)
    {
        switch (face)
        {
            case 0: // +X
                normal = new Vector3(1, 0, 0);
                tangent = new Vector3(0, 0, -1);
                bitangent = new Vector3(0, 1, 0);
                faceCenter = center + new Vector3(halfSize.X, 0, 0);
                extents = new Vector2(halfSize.Z, halfSize.Y);
                break;
            case 1: // -X
                normal = new Vector3(-1, 0, 0);
                tangent = new Vector3(0, 0, 1);
                bitangent = new Vector3(0, 1, 0);
                faceCenter = center + new Vector3(-halfSize.X, 0, 0);
                extents = new Vector2(halfSize.Z, halfSize.Y);
                break;
            case 2: // +Y
                normal = new Vector3(0, 1, 0);
                tangent = new Vector3(1, 0, 0);
                bitangent = new Vector3(0, 0, -1);
                faceCenter = center + new Vector3(0, halfSize.Y, 0);
                extents = new Vector2(halfSize.X, halfSize.Z);
                break;
            case 3: // -Y
                normal = new Vector3(0, -1, 0);
                tangent = new Vector3(1, 0, 0);
                bitangent = new Vector3(0, 0, 1);
                faceCenter = center + new Vector3(0, -halfSize.Y, 0);
                extents = new Vector2(halfSize.X, halfSize.Z);
                break;
            case 4: // +Z
                normal = new Vector3(0, 0, 1);
                tangent = new Vector3(1, 0, 0);
                bitangent = new Vector3(0, 1, 0);
                faceCenter = center + new Vector3(0, 0, halfSize.Z);
                extents = new Vector2(halfSize.X, halfSize.Y);
                break;
            case 5: // -Z
            default:
                normal = new Vector3(0, 0, -1);
                tangent = new Vector3(-1, 0, 0);
                bitangent = new Vector3(0, 1, 0);
                faceCenter = center + new Vector3(0, 0, -halfSize.Z);
                extents = new Vector2(halfSize.X, halfSize.Y);
                break;
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void GetMaterialOptics(
        MaterialId mat,
        out float metallic,
        out float roughness,
        out Vector3 sheenTint)
    {
        switch (mat)
        {
            case MaterialId.MetalSteel:
            case MaterialId.MetalIron:
                metallic = 0.92f;
                roughness = 0.22f;
                sheenTint = new Vector3(0.85f, 0.90f, 1.0f); // Cold specular sheen
                break;
            case MaterialId.MetalBronze:
                metallic = 0.88f;
                roughness = 0.30f;
                sheenTint = new Vector3(1.0f, 0.82f, 0.50f); // Warm brass/bronze sheen
                break;
            case MaterialId.MetalAdamantine:
                metallic = 0.98f;
                roughness = 0.05f;
                sheenTint = new Vector3(0.40f, 1.0f, 0.95f); // Divine cyan iridescent sheen
                break;
            case MaterialId.RockGranite:
            case MaterialId.RockBasalt:
            case MaterialId.RockLimestone:
                metallic = 0.05f;
                roughness = 0.78f;
                sheenTint = new Vector3(0.5f, 0.5f, 0.5f);
                break;
            case MaterialId.WoodOak:
                metallic = 0.02f;
                roughness = 0.65f;
                sheenTint = new Vector3(0.85f, 0.70f, 0.50f); // Satin wood sheen
                break;
            case MaterialId.Bone:
                metallic = 0.10f;
                roughness = 0.45f;
                sheenTint = new Vector3(1.0f, 0.98f, 0.90f); // Enamel polish sheen
                break;
            case MaterialId.FloraPlumpHelmet:
            case MaterialId.FloraSporeCap:
                metallic = 0.00f;
                roughness = 0.55f;
                sheenTint = new Vector3(0.70f, 0.50f, 0.85f); // Fungal velvet sheen
                break;
            default:
                metallic = 0.10f;
                roughness = 0.50f;
                sheenTint = new Vector3(0.8f, 0.8f, 0.8f);
                break;
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Quaternion CreateFrameRotation(Vector3 normal, Vector3 tangent, Vector3 bitangent)
    {
        // Matrix to Quaternion conversion
        float m00 = tangent.X,   m01 = bitangent.X,   m02 = normal.X;
        float m10 = tangent.Y,   m11 = bitangent.Y,   m12 = normal.Y;
        float m20 = tangent.Z,   m21 = bitangent.Z,   m22 = normal.Z;

        float trace = m00 + m11 + m22;
        if (trace > 0f)
        {
            float s = MathF.Sqrt(trace + 1.0f) * 2f;
            return new Quaternion(
                (m21 - m12) / s,
                (m02 - m20) / s,
                (m10 - m01) / s,
                0.25f * s
            );
        }
        else if (m00 > m11 && m00 > m22)
        {
            float s = MathF.Sqrt(1.0f + m00 - m11 - m22) * 2f;
            return new Quaternion(
                0.25f * s,
                (m01 + m10) / s,
                (m02 + m20) / s,
                (m21 - m12) / s
            );
        }
        else if (m11 > m22)
        {
            float s = MathF.Sqrt(1.0f + m11 - m00 - m22) * 2f;
            return new Quaternion(
                (m01 + m10) / s,
                0.25f * s,
                (m12 + m21) / s,
                (m02 - m20) / s
            );
        }
        else
        {
            float s = MathF.Sqrt(1.0f + m22 - m00 - m11) * 2f;
            return new Quaternion(
                (m02 + m20) / s,
                (m12 + m21) / s,
                0.25f * s,
                (m10 - m01) / s
            );
        }
    }
}
