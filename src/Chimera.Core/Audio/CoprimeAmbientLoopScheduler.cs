using System;
using System.Runtime.CompilerServices;
using Chimera.Core.Common;

namespace Chimera.Core.Audio;

/// <summary>
/// Identifies an ambient environmental emitter channel driven by coprime audio/visual loop durations.
/// </summary>
public enum CoprimeAmbientChannel : byte
{
    Torch = 0,
    Campfire = 1,
    Waterfall = 2,
    CavernAmbience = 3
}

/// <summary>
/// Unmanaged pair of mismatched coprime audio and visual cycle durations (in seconds)
/// so audio foley and shader/particle cycles never lock into identical repetition.
/// </summary>
public struct CoprimeLoopPair
{
    public int AudioPeriodSeconds;
    public int VisualPeriodSeconds;
    public float AudioPhase01;
    public float VisualPhase01;
    public float AudioModulation01;
    public float VisualModulation01;

    /// <summary>Greatest common divisor of the audio and visual periods (1 for true coprime pairs).</summary>
    public readonly int Gcd => CoprimeAmbientLoopScheduler.GreatestCommonDivisor(AudioPeriodSeconds, VisualPeriodSeconds);

    /// <summary>Full non-repeating joint LCM cycle length in seconds (for coprime periods, AudioPeriod * VisualPeriod).</summary>
    public readonly long JointCycleSeconds
    {
        get
        {
            int gcd = Gcd;
            return gcd > 0 ? (long)AudioPeriodSeconds / gcd * VisualPeriodSeconds : 0L;
        }
    }

    public CoprimeLoopPair(int audioPeriodSeconds, int visualPeriodSeconds)
    {
        if (audioPeriodSeconds <= 0) throw new ArgumentOutOfRangeException(nameof(audioPeriodSeconds));
        if (visualPeriodSeconds <= 0) throw new ArgumentOutOfRangeException(nameof(visualPeriodSeconds));

        AudioPeriodSeconds = audioPeriodSeconds;
        VisualPeriodSeconds = visualPeriodSeconds;
        AudioPhase01 = 0f;
        VisualPhase01 = 0f;
        AudioModulation01 = 0.5f;
        VisualModulation01 = 0.5f;
    }

    /// <summary>Evaluates normalized [0, 1) audio and visual phases at <paramref name="elapsedSeconds"/> with zero allocations.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void EvaluateAt(double elapsedSeconds)
    {
        double t = elapsedSeconds >= 0.0 ? elapsedSeconds : 0.0;
        double audioMod = t % AudioPeriodSeconds;
        double visualMod = t % VisualPeriodSeconds;

        AudioPhase01 = (float)(audioMod / AudioPeriodSeconds);
        VisualPhase01 = (float)(visualMod / VisualPeriodSeconds);

        const float TwoPi = MathF.PI * 2.0f;
        AudioModulation01 = 0.5f + 0.5f * MathF.Sin(AudioPhase01 * TwoPi);
        VisualModulation01 = 0.5f + 0.5f * MathF.Sin(VisualPhase01 * TwoPi);
    }
}

/// <summary>
/// Pure-C# unmanaged scheduler pairing prime/coprime audio and visual loop durations
/// across torches (97s/44s), campfires (89s/37s), waterfalls (103s/53s), and cavern ambience (107s/47s).
/// Zero steady-state GC; deterministic under 60Hz discrete ticks.
/// </summary>
public struct CoprimeAmbientLoopScheduler
{
    public const int TorchAudioSeconds = 97;
    public const int TorchVisualSeconds = 44;

    public const int CampfireAudioSeconds = 89;
    public const int CampfireVisualSeconds = 37;

    public const int WaterfallAudioSeconds = 103;
    public const int WaterfallVisualSeconds = 53;

    public const int CavernAudioSeconds = 107;
    public const int CavernVisualSeconds = 47;

    public CoprimeLoopPair Torch;
    public CoprimeLoopPair Campfire;
    public CoprimeLoopPair Waterfall;
    public CoprimeLoopPair CavernAmbience;
    public ulong TotalTicks;

    /// <summary>Total elapsed simulation time in seconds derived deterministically from 60Hz ticks.</summary>
    public readonly double ElapsedSeconds => TotalTicks * (double)SimulationConstants.FixedMicroDeltaTime;

    /// <summary>Creates the canonical coprime ambient scheduler with all 4 environmental channels.</summary>
    public static CoprimeAmbientLoopScheduler CreateDefault()
    {
        var scheduler = new CoprimeAmbientLoopScheduler
        {
            Torch = new CoprimeLoopPair(TorchAudioSeconds, TorchVisualSeconds),
            Campfire = new CoprimeLoopPair(CampfireAudioSeconds, CampfireVisualSeconds),
            Waterfall = new CoprimeLoopPair(WaterfallAudioSeconds, WaterfallVisualSeconds),
            CavernAmbience = new CoprimeLoopPair(CavernAudioSeconds, CavernVisualSeconds),
            TotalTicks = 0
        };
        scheduler.EvaluateAt(0.0);
        return scheduler;
    }

    /// <summary>Advances by one discrete 60Hz micro-tick and updates all coprime phases.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void StepTick()
    {
        TotalTicks++;
        EvaluateAt(ElapsedSeconds);
    }

    /// <summary>Synchronizes the scheduler directly to an authoritative simulation micro-tick index.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void SyncToTick(ulong microTickIndex)
    {
        TotalTicks = microTickIndex;
        EvaluateAt(ElapsedSeconds);
    }

    /// <summary>Evaluates all coprime channel phases at <paramref name="elapsedSeconds"/>.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void EvaluateAt(double elapsedSeconds)
    {
        Torch.EvaluateAt(elapsedSeconds);
        Campfire.EvaluateAt(elapsedSeconds);
        Waterfall.EvaluateAt(elapsedSeconds);
        CavernAmbience.EvaluateAt(elapsedSeconds);
    }

    /// <summary>Returns the pair state for a given channel without heap allocation.</summary>
    public readonly CoprimeLoopPair GetChannel(CoprimeAmbientChannel channel) => channel switch
    {
        CoprimeAmbientChannel.Torch => Torch,
        CoprimeAmbientChannel.Campfire => Campfire,
        CoprimeAmbientChannel.Waterfall => Waterfall,
        _ => CavernAmbience
    };

    /// <summary>Computes the greatest common divisor via Euclidean algorithm.</summary>
    public static int GreatestCommonDivisor(int a, int b)
    {
        a = Math.Abs(a);
        b = Math.Abs(b);
        while (b != 0)
        {
            int r = a % b;
            a = b;
            b = r;
        }
        return a;
    }

    /// <summary>Returns true if <paramref name="a"/> and <paramref name="b"/> are strictly coprime (gcd == 1).</summary>
    public static bool AreCoprime(int a, int b) => a > 0 && b > 0 && GreatestCommonDivisor(a, b) == 1;
}
