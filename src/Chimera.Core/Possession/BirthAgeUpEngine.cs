using System;
using System.Runtime.InteropServices;
using Chimera.Core.MathEngine;
using Chimera.Core.Voxels;

namespace Chimera.Core.Possession;

/// <summary>
/// Canonical coming-of-age progression phases from fresh birth through orb bonding and open-world departure.
/// </summary>
public enum LifeProgressionStage : byte
{
    Birth = 0,
    Childhood = 1,
    Adolescence = 2,
    BondingAge = 3,
    OpenWorldAdulthood = 4
}

/// <summary>
/// Sequential AI-generated age-up slideshow stage during mandatory fresh birth intro.
/// </summary>
public enum AgeUpSlideKind : byte
{
    NewbornCradleAndLight = 0,
    ToddlerFirstSteps = 1,
    ChildhoodWonder = 2,
    ApprenticeTraining = 3,
    ComingOfAgeOrbBond = 4,
    OpenWorldDeparture = 5
}

/// <summary>
/// Continuous slider-backed settings for <see cref="BirthAgeUpEngine"/> (Law V compliant).
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public readonly struct BirthAgeUpSettings
{
    public const int TotalSlides = 6;
    public const float FixedDeltaSeconds = 1.0f / 60.0f;

    public readonly float AgeBond;
    public readonly float AgeOpenWorld;
    public readonly float SecondsPerStage;

    public BirthAgeUpSettings(float ageBond, float ageOpenWorld, float secondsPerStage)
    {
        AgeBond = Math.Clamp(ageBond, 1.0f, 30.0f);
        AgeOpenWorld = Math.Clamp(MathF.Max(ageOpenWorld, AgeBond), 1.0f, 40.0f);
        SecondsPerStage = Math.Clamp(secondsPerStage, 0.5f, 30.0f);
    }

    public static BirthAgeUpSettings Default => new(16.0f, 18.0f, 3.0f);

    public static BirthAgeUpSettings FromBank(ContinuousParameterBank bank)
    {
        ArgumentNullException.ThrowIfNull(bank);
        return new BirthAgeUpSettings(
            bank.GetSliderValue(SliderId.AgeBond),
            bank.GetSliderValue(SliderId.AgeOpenWorld),
            bank.GetSliderValue(SliderId.OrbBirthSlideshowSecondsPerStage));
    }

    public static BirthAgeUpSettings FromWorldAndBank(in WorldConfig config, ContinuousParameterBank? bank)
    {
        if (bank == null)
            return new BirthAgeUpSettings(config.AgeBond, config.AgeOpenWorld, 3.0f);

        float ageBond = bank.GetSliderValue(SliderId.AgeBond);
        float ageOpenWorld = bank.GetSliderValue(SliderId.AgeOpenWorld);
        float secs = bank.GetSliderValue(SliderId.OrbBirthSlideshowSecondsPerStage);
        // Honor explicit WorldConfig overrides if they differ from defaults while keeping sliders authoritative
        if (MathF.Abs(config.AgeBond - 16.0f) > 1e-3f) ageBond = config.AgeBond;
        if (MathF.Abs(config.AgeOpenWorld - 18.0f) > 1e-3f) ageOpenWorld = config.AgeOpenWorld;
        return new BirthAgeUpSettings(ageBond, ageOpenWorld, secs);
    }
}

/// <summary>
/// Lock-free unmanaged snapshot of the character's birth age-up state machine.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public struct BirthAgeUpSnapshot
{
    public float CurrentAgeYears;
    public float AgeBond;
    public float AgeOpenWorld;
    public float StageProgress01;
    public float SlideshowElapsedSeconds;
    public LifeProgressionStage Stage;
    public AgeUpSlideKind CurrentSlideKind;
    public byte CurrentSlideIndex;
    public byte TotalSlideCount;
    public ulong SlidePromptSeed;
    public bool IsFirstPlaythrough;
    public bool IsFreshBirthIntroActive;
    public bool IsOrbManifestedAtBirth;
    public bool IsOrbBondUnlocked;
    public bool IsOriginPortalQuestUnlocked;
    public bool IsOpenWorldUnlocked;
    public bool IsNarrativeDirectorUnlocked;
    public bool JustReachedBondAge;
    public bool JustReachedOpenWorldAge;
}

/// <summary>
/// Pure C# 60Hz deterministic birth-to-adulthood state machine (REQ-ORB-01).
/// Starts first playthrough from birth (age 0), advances through AI-generated age-up slideshow stages,
/// unlocks orb bonding &amp; the origin-portal quest at <see cref="BirthAgeUpSettings.AgeBond"/> (16),
/// and unlocks open-world departure &amp; Narrative Director activation at <see cref="BirthAgeUpSettings.AgeOpenWorld"/> (18).
/// Zero steady-state heap allocations; uses <see cref="DeterministicPrng"/>.
/// </summary>
public sealed class BirthAgeUpEngine
{
    private BirthAgeUpSettings _settings = BirthAgeUpSettings.Default;
    private DeterministicPrng _prng;
    private ulong _characterSeed;
    private ulong _slidePromptSeed;
    private float _currentAgeYears;
    private float _slideshowElapsedSeconds;
    private float _stageElapsedSeconds;
    private byte _currentSlideIndex;
    private bool _isFirstPlaythrough;
    private bool _isFreshBirthIntroActive;
    private bool _bondAgeTriggered;
    private bool _openWorldAgeTriggered;
    private bool _justReachedBondAge;
    private bool _justReachedOpenWorldAge;

    public bool IsFreshBirthIntroActive => _isFreshBirthIntroActive;
    public float CurrentAgeYears => _currentAgeYears;
    public LifeProgressionStage CurrentStage => ComputeStage(_currentAgeYears, _settings);

    public BirthAgeUpEngine()
    {
        StartFreshBirthIntro(1337UL, BirthAgeUpSettings.Default, isFirstPlaythrough: true);
    }

    public void StartFreshBirthIntro(ulong characterSeed, in BirthAgeUpSettings settings, bool isFirstPlaythrough = true)
    {
        _settings = settings;
        _characterSeed = characterSeed == 0 ? 1337UL : characterSeed;
        _prng = new DeterministicPrng(_characterSeed ^ 0xB1774001UL);
        _currentAgeYears = 0.0f;
        _slideshowElapsedSeconds = 0.0f;
        _stageElapsedSeconds = 0.0f;
        _currentSlideIndex = 0;
        _isFirstPlaythrough = isFirstPlaythrough;
        _isFreshBirthIntroActive = isFirstPlaythrough;
        _bondAgeTriggered = false;
        _openWorldAgeTriggered = false;
        _justReachedBondAge = false;
        _justReachedOpenWorldAge = false;
        _slidePromptSeed = ComputeSlideSeed(_currentSlideIndex);

        if (!isFirstPlaythrough)
        {
            CompleteIntroToOpenWorld();
        }
    }

    /// <summary>
    /// Advances immediately to the next slideshow milestone stage (e.g., player clicks Next / Spacebar).
    /// </summary>
    public bool AdvanceSlide()
    {
        if (!_isFreshBirthIntroActive) return false;
        if (_currentSlideIndex + 1 >= BirthAgeUpSettings.TotalSlides)
        {
            CompleteIntroToOpenWorld();
            return false;
        }

        _currentSlideIndex++;
        _stageElapsedSeconds = 0.0f;
        _currentAgeYears = TargetAgeForSlide(_currentSlideIndex, _settings);
        _slidePromptSeed = ComputeSlideSeed(_currentSlideIndex);
        EvaluateAgeThresholds();
        return true;
    }

    /// <summary>
    /// Jumps cleanly to <see cref="BirthAgeUpSettings.AgeOpenWorld"/> when intro completes or is bypassed.
    /// </summary>
    public void CompleteIntroToOpenWorld()
    {
        _currentSlideIndex = BirthAgeUpSettings.TotalSlides - 1;
        _currentAgeYears = MathF.Max(_currentAgeYears, _settings.AgeOpenWorld);
        _isFreshBirthIntroActive = false;
        _slidePromptSeed = ComputeSlideSeed(_currentSlideIndex);
        EvaluateAgeThresholds();
    }

    /// <summary>
    /// Sets exact character age (e.g. from world timeline/session load) without breaking milestone flags.
    /// </summary>
    public void SetAgeYears(float ageYears)
    {
        _currentAgeYears = MathF.Max(0.0f, ageYears);
        if (_currentAgeYears >= _settings.AgeOpenWorld)
        {
            _isFreshBirthIntroActive = false;
            _currentSlideIndex = BirthAgeUpSettings.TotalSlides - 1;
        }
        else if (_currentAgeYears >= _settings.AgeBond)
        {
            _currentSlideIndex = 4;
        }
        _slidePromptSeed = ComputeSlideSeed(_currentSlideIndex);
        EvaluateAgeThresholds();
    }

    public void StepMicroTick(ulong microTickIndex, in BirthAgeUpSettings settings)
    {
        _settings = settings;
        _justReachedBondAge = false;
        _justReachedOpenWorldAge = false;

        if (_isFreshBirthIntroActive)
        {
            _slideshowElapsedSeconds += BirthAgeUpSettings.FixedDeltaSeconds;
            _stageElapsedSeconds += BirthAgeUpSettings.FixedDeltaSeconds;

            float stageSpan = _settings.SecondsPerStage;
            if (_stageElapsedSeconds >= stageSpan)
            {
                _stageElapsedSeconds -= stageSpan;
                if (_currentSlideIndex + 1 < BirthAgeUpSettings.TotalSlides)
                {
                    _currentSlideIndex++;
                    _slidePromptSeed = ComputeSlideSeed(_currentSlideIndex);
                }
                else
                {
                    _currentAgeYears = MathF.Max(_currentAgeYears, _settings.AgeOpenWorld);
                    _isFreshBirthIntroActive = false;
                }
            }

            if (_isFreshBirthIntroActive)
            {
                float startAge = TargetAgeForSlide(_currentSlideIndex, _settings);
                float nextAge = _currentSlideIndex + 1 < BirthAgeUpSettings.TotalSlides
                    ? TargetAgeForSlide((byte)(_currentSlideIndex + 1), _settings)
                    : _settings.AgeOpenWorld;
                float t = Math.Clamp(_stageElapsedSeconds / stageSpan, 0.0f, 1.0f);
                _currentAgeYears = startAge + (nextAge - startAge) * t;
            }
        }
        else
        {
            // Gentle continuous aging during normal open-world gameplay (1 game-year per 24 game-hours ~ 86400s)
            _currentAgeYears += BirthAgeUpSettings.FixedDeltaSeconds / 86400.0f;
        }

        // Keep deterministic microTick alignment subtle jitter available for visual slideshow shimmer without allocating
        if ((microTickIndex & 63UL) == 0UL)
        {
            _ = _prng.NextUInt64();
        }

        EvaluateAgeThresholds();
    }

    public BirthAgeUpSnapshot CreateSnapshot()
    {
        float stageProgress = _isFreshBirthIntroActive
            ? Math.Clamp(_stageElapsedSeconds / MathF.Max(0.1f, _settings.SecondsPerStage), 0.0f, 1.0f)
            : 1.0f;

        return new BirthAgeUpSnapshot
        {
            CurrentAgeYears = _currentAgeYears,
            AgeBond = _settings.AgeBond,
            AgeOpenWorld = _settings.AgeOpenWorld,
            StageProgress01 = stageProgress,
            SlideshowElapsedSeconds = _slideshowElapsedSeconds,
            Stage = ComputeStage(_currentAgeYears, _settings),
            CurrentSlideKind = (AgeUpSlideKind)Math.Clamp((int)_currentSlideIndex, 0, BirthAgeUpSettings.TotalSlides - 1),
            CurrentSlideIndex = _currentSlideIndex,
            TotalSlideCount = BirthAgeUpSettings.TotalSlides,
            SlidePromptSeed = _slidePromptSeed,
            IsFirstPlaythrough = _isFirstPlaythrough,
            IsFreshBirthIntroActive = _isFreshBirthIntroActive,
            IsOrbManifestedAtBirth = true,
            IsOrbBondUnlocked = _currentAgeYears >= _settings.AgeBond,
            IsOriginPortalQuestUnlocked = _currentAgeYears >= _settings.AgeBond,
            IsOpenWorldUnlocked = _currentAgeYears >= _settings.AgeOpenWorld,
            IsNarrativeDirectorUnlocked = _currentAgeYears >= _settings.AgeOpenWorld,
            JustReachedBondAge = _justReachedBondAge,
            JustReachedOpenWorldAge = _justReachedOpenWorldAge
        };
    }

    private void EvaluateAgeThresholds()
    {
        if (!_bondAgeTriggered && _currentAgeYears >= _settings.AgeBond)
        {
            _bondAgeTriggered = true;
            _justReachedBondAge = true;
        }
        if (!_openWorldAgeTriggered && _currentAgeYears >= _settings.AgeOpenWorld)
        {
            _openWorldAgeTriggered = true;
            _justReachedOpenWorldAge = true;
        }
    }

    private ulong ComputeSlideSeed(byte slideIndex)
    {
        ulong x = _characterSeed ^ (0x9E3779B97F4A7C15UL * (ulong)(slideIndex + 1));
        x = (x ^ (x >> 30)) * 0xBF58476D1CE4E5B9UL;
        return x ^ (x >> 31);
    }

    private static float TargetAgeForSlide(byte slideIndex, in BirthAgeUpSettings settings)
    {
        return slideIndex switch
        {
            0 => 0.0f,
            1 => settings.AgeBond * 0.1875f,   // ~3 yrs
            2 => settings.AgeBond * 0.4375f,   // ~7 yrs
            3 => settings.AgeBond * 0.75f,     // ~12 yrs
            4 => settings.AgeBond,             // 16 yrs (Bonding & origin-portal quest)
            _ => settings.AgeOpenWorld         // 18 yrs (Open-world departure & Narrative Director)
        };
    }

    private static LifeProgressionStage ComputeStage(float ageYears, in BirthAgeUpSettings settings)
    {
        if (ageYears < 1.0f) return LifeProgressionStage.Birth;
        if (ageYears < settings.AgeBond * 0.5f) return LifeProgressionStage.Childhood;
        if (ageYears < settings.AgeBond) return LifeProgressionStage.Adolescence;
        if (ageYears < settings.AgeOpenWorld) return LifeProgressionStage.BondingAge;
        return LifeProgressionStage.OpenWorldAdulthood;
    }
}
