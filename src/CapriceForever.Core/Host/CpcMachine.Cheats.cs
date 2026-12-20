// CapriceForever.Core - "Cheats Mode": the joystick is shaken automatically for the games where it must be moved
// as fast as possible (TEmulator.cpp of Caprice Forever):
// - Decathlon: left / right in turn;
// - Combat School: left, up, right, down in turn.
// The left / right directions of joystick 1 then change the speed instead of moving.
namespace CapriceForever.Core.Host;

public unsafe partial class CpcMachine
{
    const int DecathlonPeriodStart = 8, DecathlonPeriodMin = 2, DecathlonPeriodMax = 15;
    const int CombatSchoolPeriodStart = 8, CombatSchoolPeriodMin = 1, CombatSchoolPeriodMax = 15;
    const byte KbdJ0Left = 0x92, KbdJ0Right = 0x93;

    CheatMode _cheatMode;
    int _decathlonPeriod = DecathlonPeriodStart, _combatSchoolPeriod = CombatSchoolPeriodStart;
    int _cheatCount;
    byte _cheatKey;

    public CheatMode CheatMode => _cheatMode;

    /// <summary>Frames between two moves of the joystick (smaller = faster).</summary>
    public int CheatPeriod => _cheatMode == CheatMode.CombatSchool ? _combatSchoolPeriod : _decathlonPeriod;

    public void SetCheatMode(CheatMode mode)
    {
        if (_cheatMode != CheatMode.None)
            ReleaseMatrixKey(_cheatKey);
        _cheatMode = mode;
        _cheatCount = 1;            // starts at once
        _cheatKey = KbdJ0Left;
    }

    /// <summary>Faster (+1) or slower (-1); returns false when no cheat mode is active.</summary>
    public bool AdjustCheatSpeed(int faster)
    {
        switch (_cheatMode)
        {
            case CheatMode.Decathlon:
                _decathlonPeriod = System.Math.Clamp(_decathlonPeriod - faster, DecathlonPeriodMin, DecathlonPeriodMax);
                return true;
            case CheatMode.CombatSchool:
                _combatSchoolPeriod = System.Math.Clamp(_combatSchoolPeriod - faster, CombatSchoolPeriodMin, CombatSchoolPeriodMax);
                return true;
            default:
                return false;
        }
    }

    /// <summary>
    /// Joystick 1 left / right while a cheat mode runs: speed of the mode instead of a move.
    /// Returns true when the key was used for that.
    /// </summary>
    public bool CheatModeTakesKey(ushort key, bool pressed)
    {
        if (_cheatMode == CheatMode.None || (key != KbdJ0Left && key != KbdJ0Right))
            return false;
        if (pressed)
            AdjustCheatSpeed(key == KbdJ0Right ? 1 : -1);
        return true;
    }

    /// <summary>Once per frame (RunFrame).</summary>
    void TickCheatMode()
    {
        if (_cheatMode == CheatMode.None || --_cheatCount > 0)
            return;
        _cheatCount = CheatPeriod;
        ReleaseMatrixKey(_cheatKey);
        _cheatKey = _cheatMode == CheatMode.Decathlon
            ? (_cheatKey == KbdJ0Left ? KbdJ0Right : KbdJ0Left)
            : _cheatKey switch
            {
                KbdJ0Left => KbdJ0Up,
                KbdJ0Up => KbdJ0Right,
                KbdJ0Right => KbdJ0Down,
                _ => KbdJ0Left
            };
        PressMatrixKey(_cheatKey);
    }
}
