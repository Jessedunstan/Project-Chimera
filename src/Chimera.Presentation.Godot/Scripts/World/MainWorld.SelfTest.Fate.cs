using Godot;
using Chimera.Core.Micro.Fantasy;
using Chimera.Presentation.Godot.Game;

namespace Chimera.Presentation.Godot.World;

/// <summary>
/// Self-test check <c>mortal_wound_offers_fate</c>: a mortal wound (/fate wound) leads to the dying state, then the
/// encounter with the Forge; [P] stops the encounter clock; /fate amulet mends the Hero, who wakes with the amulet on.
/// The player's session file must not change (a self-test never writes player files). Every wait has a time limit.
/// Check <c>possess_refused_while_not_alive</c>: /possess in the encounter is refused (only a living Hero possesses).
/// </summary>
public partial class MainWorld
{
    private const ulong SelfTestFateExtraWaitMs = 30000; // wall-clock margin over the slider times on a loaded machine
    private const ulong SelfTestFateSlowLimitMs = 120000; // hard wall-clock limit of a wait that still makes progress

    private long _selfTestFateSessionTime;
    private bool _selfTestFateReachedEncounter;
    private string _selfTestFatePause = "not run";
    private int _selfTestFateTicksMark;

    /// <summary>Self-test steps 10 to 14. True when the check is done (reported).</summary>
    private bool StepSelfTestFate(ulong now)
    {
        var fate = ReadFateView();
        ulong elapsed = now - _selfTestStepStartMs;
        switch (_selfTestStep)
        {
            case 10:
                _selfTestFateSessionTime = PlayerSessionPersistence.SessionWriteTimeTicks(_config.Seed);
                _commandChat.ExecuteDirectly("/fate wound");
                _selfTestStepStartMs = now;
                _selfTestStep = 11;
                return false;
            case 11:
                if (fate.State != HeroFateState.Encounter && elapsed < (fate.State == HeroFateState.Dying ? SelfTestFateSlowLimitMs : (ulong)(_fateSettings.DyingTicks * 1000L / HeroFateSettings.TicksPerSecond) + SelfTestFateExtraWaitMs)) return false;
                _selfTestFateReachedEncounter = fate.State == HeroFateState.Encounter;
                _commandChat.ExecuteDirectly("/possess white"); // refused: only a living Hero possesses a creature
                _selfTestFateTicksMark = -1;
                PressKeyForSelfTest(Key.P); // pause through the real key path
                _selfTestStepStartMs = now;
                _selfTestStep = 12;
                return false;
            case 12:
                if (_selfTestFateTicksMark < 0)
                {
                    // The mark is taken once the pause is on: the key event and a running tick land first.
                    if (elapsed < SelfTestPauseSettleMs || (!_isPaused && elapsed < SelfTestPauseWindowMs)) return false;
                    _selfTestFateTicksMark = fate.TicksInState;
                    _selfTestStepStartMs = now;
                    return false;
                }
                if (elapsed < SelfTestPauseWindowMs) return false;
                _selfTestFatePause = $"paused {_isPaused}, encounter clock {_selfTestFateTicksMark} -> {fate.TicksInState} ticks in {elapsed} ms";
                bool held = _isPaused && fate.TicksInState == _selfTestFateTicksMark;
                PressKeyForSelfTest(Key.P);
                if (!held) _selfTestFatePause = "FAILED: " + _selfTestFatePause;
                _commandChat.ExecuteDirectly("/fate amulet");
                _selfTestStepStartMs = now;
                _selfTestStep = 13;
                return false;
            case 13:
                bool woke = fate.State == HeroFateState.Alive && fate.AmuletHolder == AmuletHolder.Hero && !HeroHealthView().IsDead;
                if (!woke && elapsed < (fate.State == HeroFateState.Recovering ? SelfTestFateSlowLimitMs : (ulong)(_fateSettings.RecoveryTicks * 1000L / HeroFateSettings.TicksPerSecond) + SelfTestFateExtraWaitMs)) return false;
                long sessionTime = PlayerSessionPersistence.SessionWriteTimeTicks(_config.Seed);
                bool pauseHeld = !_selfTestFatePause.StartsWith("FAILED", System.StringComparison.Ordinal);
                SelfTestReport("mortal_wound_offers_fate", _selfTestFateReachedEncounter && pauseHeld && woke && sessionTime == _selfTestFateSessionTime,
                    $"encounter {_selfTestFateReachedEncounter}; {_selfTestFatePause}; after the amulet: {fate.State}, amulet {fate.AmuletHolder}, mends {fate.MendCount}, dead {HeroHealthView().IsDead}; session file unchanged {sessionTime == _selfTestFateSessionTime}");
                SelfTestReport("possess_refused_while_not_alive", _selfTestFateReachedEncounter && !_possessionView.Active,
                    $"/possess white in the encounter: possession active {_possessionView.Active} (must stay off)");
                if (_possessionView.Active) _commandChat.ExecuteDirectly("/possess off");
                return true;
        }
        return true;
    }

    /// <summary>Sends one key press and release through the input path of the game (_UnhandledInput).</summary>
    private static void PressKeyForSelfTest(Key key)
    {
        Input.ParseInputEvent(new InputEventKey { Keycode = key, Pressed = true });
        Input.ParseInputEvent(new InputEventKey { Keycode = key, Pressed = false });
    }
}
