using System;
using System.Numerics;
using Chimera.Core.Physics;
using Godot;

namespace Chimera.Presentation.Godot.Voxel;

/// <summary>
/// Presentation-layer bridge for REQ-VEC-01 &amp; REQ-VEC-02:
/// - Drives zero-allocation cloth/hair/mud/snow deformation via <see cref="HiddenSdfPrimitiveField"/>.
/// - Pushes active character/prop SDF contact spheres to terrain shader uniforms for soft SDF contact shadows.
/// </summary>
public static class HiddenSdfPresentationBridge
{
    public const int MaxShaderContactSpheres = 8;

    /// <summary>
    /// Deforms a Godot cloth or hair vertex span against hidden analytical SDF primitives.
    /// </summary>
    public static int DeformClothOrHairSpan(
        ReadOnlySpan<HiddenSdfPrimitive> primitives,
        Span<global::Godot.Vector3> positions,
        Span<global::Godot.Vector3> velocities,
        float thickness = 0.015f)
    {
        int totalContacts = 0;
        int count = Math.Min(positions.Length, velocities.Length);
        for (int i = 0; i < count; i++)
        {
            var p = new System.Numerics.Vector3(positions[i].X, positions[i].Y, positions[i].Z);
            var v = new System.Numerics.Vector3(velocities[i].X, velocities[i].Y, velocities[i].Z);
            totalContacts += HiddenSdfPrimitiveField.DeformBySdf(primitives, ref p, ref v, thickness);
            positions[i] = new global::Godot.Vector3(p.X, p.Y, p.Z);
            velocities[i] = new global::Godot.Vector3(v.X, v.Y, v.Z);
        }

        return totalContacts;
    }

    /// <summary>
    /// Uploads up to <see cref="MaxShaderContactSpheres"/> hidden SDF contact spheres to a terrain ShaderMaterial
    /// for analytical SDF ground-contact blending and soft contact shadows (REQ-VEC-02).
    /// </summary>
    public static void UploadContactSpheresToShader(ShaderMaterial? material, ReadOnlySpan<HiddenSdfPrimitive> primitives)
    {
        if (material == null)
        {
            return;
        }

        int count = Math.Min(primitives.Length, MaxShaderContactSpheres);
        var packed = new global::Godot.Vector4[MaxShaderContactSpheres];
        for (int i = 0; i < count; i++)
        {
            System.Numerics.Vector3 c = primitives[i].Shape == HiddenSdfShape.Sphere
                ? primitives[i].PointA
                : (primitives[i].PointA + primitives[i].PointB) * 0.5f;
            packed[i] = new global::Godot.Vector4(c.X, c.Y, c.Z, primitives[i].Radius);
        }

        material.SetShaderParameter("u_sdf_contact_count", count);
        material.SetShaderParameter("u_sdf_contact_spheres", packed);
    }
}
