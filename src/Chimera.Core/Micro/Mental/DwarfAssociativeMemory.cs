using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Chimera.Core.Micro.Mental;

/// <summary>
/// Unmanaged 64-byte associative perceptron memory for an individual pawn or creature.
/// Strictly 0 GC allocations, blittable struct adhering to Law I & Law XI.
/// Connects learned experiences directly to spatial navigation and action choices.
/// Rather than rigid hardcoded avoidances, tiles and stimuli are dynamically evaluated
/// through continuous somatic valence weights [-1.0 .. +1.0].
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 4, Size = 64)]
public unsafe struct DwarfAssociativeMemory : IEquatable<DwarfAssociativeMemory>
{
    public const int MaxAssociations = 7;

    // Fixed circular associative cache of 7 sensory-somatic associations (7 * 4B = 28B)
    public fixed uint SensoryFeatureHashes[MaxAssociations];

    // Learned emotional/somatic valence weights [-1.0 .. +1.0] (7 * 4B = 28B)
    // Negative = Aversive / Pain / Fatigue; Positive = Attractive / Vigor / Reward
    public fixed float LearnedValenceWeights[MaxAssociations];

    // Association count [0..7] (1B)
    public byte AssociationCount;
    private fixed byte _padding[7]; // (7B) to align exactly to 64 bytes

    /// <summary>
    /// Creates a fresh, neutral associative memory with zero initial bias.
    /// </summary>
    public static DwarfAssociativeMemory CreateNeutral()
    {
        var mem = new DwarfAssociativeMemory();
        mem.AssociationCount = 0;
        return mem;
    }

    /// <summary>
    /// Computes a deterministic 32-bit sensory feature hash from environmental stimulus attributes.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static uint ComputeFeatureHash(ushort materialId, byte fluidDepth, byte mudSiltLevel)
    {
        unchecked
        {
            uint h = 2166136261u;
            h = (h ^ materialId) * 16777619u;
            h = (h ^ fluidDepth) * 16777619u;
            h = (h ^ mudSiltLevel) * 16777619u;
            return h;
        }
    }

    /// <summary>
    /// Records a somatic learning event via single-step gradient descent:
    /// Negative homeostatic change (exhaustion/burn/injury) drives valence towards -1.0.
    /// Positive homeostatic change (relief/warmth/hydration) drives valence towards +1.0.
    /// </summary>
    public void RecordExperience(uint sensoryHash, float homeostaticDelta, float learningRate = 0.25f)
    {
        fixed (uint* pHashes = SensoryFeatureHashes)
        fixed (float* pWeights = LearnedValenceWeights)
        {
            for (int i = 0; i < AssociationCount; i++)
            {
                if (pHashes[i] == sensoryHash)
                {
                    float current = pWeights[i];
                    pWeights[i] = Math.Clamp(current + (homeostaticDelta * learningRate), -1.0f, 1.0f);
                    return;
                }
            }

            int slot;
            if (AssociationCount < MaxAssociations)
            {
                slot = AssociationCount;
                AssociationCount++;
            }
            else
            {
                // Evict slot based on circular modulus
                slot = (int)(sensoryHash % MaxAssociations);
            }

            pHashes[slot] = sensoryHash;
            pWeights[slot] = Math.Clamp(homeostaticDelta * learningRate, -1.0f, 1.0f);
        }
    }

    /// <summary>
    /// Evaluates dynamic perceived pathfinding cost modifier based on learned valence:
    /// Negative valence (-1.0) inflates traversal cost up to 4.0x (strong avoidance).
    /// Positive valence (+1.0) discounts traversal cost down to 0.5x (preferred shortcut).
    /// Neutral valence (0.0) yields exactly 1.0x (unmodified baseline).
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public float GetPerceivedTileCostModifier(uint sensoryHash)
    {
        fixed (uint* pHashes = SensoryFeatureHashes)
        fixed (float* pWeights = LearnedValenceWeights)
        {
            for (int i = 0; i < AssociationCount; i++)
            {
                if (pHashes[i] == sensoryHash)
                {
                    float valence = pWeights[i];
                    if (valence < 0.0f)
                    {
                        // Aversion: 1.0 to 4.0x cost
                        return 1.0f - (valence * 3.0f);
                    }
                    else
                    {
                        // Attraction: 1.0 down to 0.5x cost
                        return 1.0f - (valence * 0.5f);
                    }
                }
            }
        }

        return 1.0f;
    }

    public bool Equals(DwarfAssociativeMemory other)
    {
        if (AssociationCount != other.AssociationCount) return false;
        fixed (DwarfAssociativeMemory* selfPtr = &this)
        {
            uint* aH = selfPtr->SensoryFeatureHashes;
            uint* bH = other.SensoryFeatureHashes;
            float* aW = selfPtr->LearnedValenceWeights;
            float* bW = other.LearnedValenceWeights;

            for (int i = 0; i < AssociationCount; i++)
            {
                if (aH[i] != bH[i] || MathF.Abs(aW[i] - bW[i]) > 1e-4f) return false;
            }
        }
        return true;
    }

    public override bool Equals(object? obj) => obj is DwarfAssociativeMemory other && Equals(other);
    public override int GetHashCode() => (int)AssociationCount;
    public static bool operator ==(DwarfAssociativeMemory left, DwarfAssociativeMemory right) => left.Equals(right);
    public static bool operator !=(DwarfAssociativeMemory left, DwarfAssociativeMemory right) => !left.Equals(right);
}
