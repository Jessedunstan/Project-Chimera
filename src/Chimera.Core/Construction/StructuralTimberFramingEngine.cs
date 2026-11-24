// ============================================================================
// Project Chimera: Emergent Voxel Sandbox & Simulation Engine
// Subsystem: Chimera.Core.Construction
// File: StructuralTimberFramingEngine.cs
// Purpose: Tactile Voxel Construction: Structural Timber Framing, Diagonal
//          Cantilever Knee Braces & Voussoir Stone Arch Masonry.
//          Models structural compression, cantilever moment reduction,
//          and parabolic arch thrust lines with 0-byte GC allocation.
// ============================================================================

using System;
using System.Numerics;
using System.Runtime.InteropServices;
using Chimera.Core.Macro.Materials;
using Chimera.Core.Voxels;

namespace Chimera.Core.Construction
{
    /// <summary>
    /// Taxonomy of structural framing and masonry joint types.
    /// </summary>
    public enum FramingJointKind : byte
    {
        None = 0,
        VerticalPost = 1,       // Vertical load-bearing column (transmits compression to ground)
        HorizontalCrossBeam = 2,// Horizontal span beam subject to cantilever bending moment
        DiagonalKneeBrace = 3,  // 45-degree diagonal strut bisecting span (reduces moment by 75%)
        VoussoirArchKeystone = 4// Central keystone of a compressive stone masonry arch
    }

    /// <summary>
    /// Blittable unmanaged record tracking a physical framing joint and load tensor.
    /// Pack = 4, 32 bytes exact.
    /// </summary>
    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    public struct StructuralFramingJoint
    {
        /// <summary>3D world coordinate anchor of this structural joint.</summary>
        public Vector3 Position;               // 12 bytes

        /// <summary>Calculated compressive downward load in Newtons.</summary>
        public float CompressionLoadNewtons;   // 4 bytes

        /// <summary>Calculated cantilever bending moment in Newton-meters.</summary>
        public float BendingMomentNm;          // 4 bytes

        /// <summary>Structural safety factor (>= 1.0 safe, < 1.0 imminent shear failure).</summary>
        public float SafetyFactor;             // 4 bytes

        /// <summary>Effective unsupported horizontal span in meters.</summary>
        public float EffectiveSpanMeters;      // 4 bytes

        /// <summary>Physical material of this structural element.</summary>
        public MaterialId Material;            // 2 bytes

        /// <summary>Type of structural framing joint.</summary>
        public FramingJointKind JointKind;     // 1 byte

        /// <summary>1 if solidly anchored to bedrock/foundation, 0 otherwise.</summary>
        public byte IsGrounded;                // 1 byte

        public readonly bool IsStructurallySound => SafetyFactor >= 1.0f;
        public readonly bool HasBracedCantilever => JointKind == FramingJointKind.DiagonalKneeBrace;
    }

    /// <summary>
    /// Pure C# Structural Framing & Stone Arch Masonry Physics Engine.
    /// Enforces Law I (0 GC alloc, 60Hz discrete ticks, pure C#).
    /// </summary>
    public static class StructuralTimberFramingEngine
    {
        public const float Gravity = 9.81f;
        public const float DefaultBeamSectionModulusZ = 0.000667f; // m^3 (for 15cm x 20cm timber beam)
        public const float TimberYieldStrengthPascals = 40.0e6f;   // 40 MPa yield strength for Oak/Ironwood
        public const float StoneCompressiveStrengthPascals = 120.0e6f; // 120 MPa compressive for Granite

        /// <summary>
        /// Creates a default initialized structural joint.
        /// </summary>
        public static StructuralFramingJoint CreateJoint(
            Vector3 position,
            FramingJointKind kind,
            MaterialId material,
            bool isGrounded,
            float spanMeters = 1.0f)
        {
            var joint = new StructuralFramingJoint
            {
                Position = position,
                JointKind = kind,
                Material = material,
                IsGrounded = isGrounded ? (byte)1 : (byte)0,
                EffectiveSpanMeters = spanMeters,
                CompressionLoadNewtons = 0.0f,
                BendingMomentNm = 0.0f,
                SafetyFactor = 2.5f
            };

            return joint;
        }

        /// <summary>
        /// Evaluates structural load, cantilever bending moments, and safety factor for a timber or stone element.
        /// 0-byte GC alloc.
        /// </summary>
        public static void EvaluateJointStress(
            ref StructuralFramingJoint joint,
            float tributaryWeightNewtons,
            bool hasDiagonalKneeBrace,
            float archRiseMeters = 0.5f)
        {
            switch (joint.JointKind)
            {
                case FramingJointKind.VerticalPost:
                {
                    // Vertical posts carry direct compression: sigma = F / A
                    joint.CompressionLoadNewtons = tributaryWeightNewtons;
                    joint.BendingMomentNm = 0.0f;
                    float postAreaM2 = 0.04f; // 20cm x 20cm column
                    float compressiveStress = joint.CompressionLoadNewtons / postAreaM2;
                    float allowable = joint.Material == MaterialId.RockGranite ? StoneCompressiveStrengthPascals : TimberYieldStrengthPascals;
                    joint.SafetyFactor = compressiveStress > 10.0f ? allowable / compressiveStress : 10.0f;
                    break;
                }

                case FramingJointKind.HorizontalCrossBeam:
                {
                    // Cantilever / span bending moment: M = w * L^2 / 2 (cantilever) or w * L^2 / 8 (simply supported)
                    // If knee brace is installed, effective cantilever span is halved, reducing M by 75%!
                    float span = joint.EffectiveSpanMeters;
                    if (hasDiagonalKneeBrace)
                    {
                        span *= 0.5f; // Knee brace halves unsupported cantilever arm
                    }

                    joint.BendingMomentNm = (tributaryWeightNewtons * span * 0.5f);
                    float bendingStress = joint.BendingMomentNm / DefaultBeamSectionModulusZ;
                    joint.SafetyFactor = bendingStress > 10.0f ? TimberYieldStrengthPascals / bendingStress : 10.0f;
                    joint.CompressionLoadNewtons = tributaryWeightNewtons * 0.25f;
                    break;
                }

                case FramingJointKind.DiagonalKneeBrace:
                {
                    // Diagonal brace resolves bending moment into 45-degree axial thrust: F_brace = F_load * sqrt(2)
                    joint.CompressionLoadNewtons = tributaryWeightNewtons * 1.4142f;
                    joint.BendingMomentNm = 0.0f;
                    float braceAreaM2 = 0.0225f; // 15cm x 15cm brace
                    float axialStress = joint.CompressionLoadNewtons / braceAreaM2;
                    joint.SafetyFactor = axialStress > 10.0f ? TimberYieldStrengthPascals / axialStress : 10.0f;
                    break;
                }

                case FramingJointKind.VoussoirArchKeystone:
                {
                    // Parabolic voussoir masonry arch:
                    // Horizontal thrust H = (w * L^2) / (8 * r)
                    // Total compressive resultant R = sqrt(H^2 + (w*L/2)^2)
                    float span = joint.EffectiveSpanMeters;
                    float rise = MathF.Max(0.2f, archRiseMeters);
                    float horizontalThrust = (tributaryWeightNewtons * span) / (8.0f * rise);
                    float verticalHalfLoad = tributaryWeightNewtons * 0.5f;
                    float archResultantCompression = MathF.Sqrt(horizontalThrust * horizontalThrust + verticalHalfLoad * verticalHalfLoad);

                    joint.CompressionLoadNewtons = archResultantCompression;
                    joint.BendingMomentNm = 0.0f; // Pure masonry arches eliminate bending moments!
                    float voussoirAreaM2 = 0.09f; // 30cm x 30cm granite voussoir
                    float compressiveStress = archResultantCompression / voussoirAreaM2;
                    joint.SafetyFactor = compressiveStress > 10.0f ? StoneCompressiveStrengthPascals / compressiveStress : 15.0f;
                    break;
                }

                default:
                {
                    joint.SafetyFactor = 1.0f;
                    break;
                }
            }
        }
    }
}
