// CapriceForever.Core - The clock (RTC) of the Symbiface II, a DS12887: &FD15 selects a register, &FD14 reads or
// writes it. Registers 0 to 9: seconds, alarm seconds, minutes, alarm minutes, hours, alarm hours, day of the week
// (1 = Sunday), day, month, year (from 2000); A to D: control and status (B: bit 2 binary instead of BCD, bit 1
// 24 hours; D: bit 7 the clock is valid); &0E to &7F: memory kept while the machine lives (SymbOS keeps its settings
// there). The time is that of the PC; a time written by the CPC is kept as a shift from it.
// SymbOS finds the Symbiface II (and so reads its mouse at &FD10) by writing then reading back registers &0B and &0F.
using System;

namespace CapriceForever.Core.Host;

public sealed class SymbifaceRtc
{
    readonly byte[] _registers = new byte[128];
    int _select;
    TimeSpan _shift;

    public SymbifaceRtc()
    {
        _registers[0x0A] = 0x26;                 // 32768 Hz crystal, 1024 Hz periodic rate
        _registers[0x0B] = 0x02;                 // BCD, 24 hours
        _registers[0x0D] = 0x80;                 // valid RAM and time
    }

    public void Select(byte register) => _select = register & 0x7F;

    public byte Read()
    {
        int r = _select;
        if (r is 0 or 2 or 4 or 6 or 7 or 8 or 9)
            return Encode(r, Now());
        if (r == 0x0A)
            return (byte)(_registers[0x0A] & 0x7F);      // no update in progress
        if (r == 0x0C)
        {
            byte c = _registers[0x0C];
            _registers[0x0C] = 0;                         // flags cleared by the reading
            return c;
        }
        if (r == 0x0D)
            return 0x80;
        return _registers[r];
    }

    public void Write(byte value)
    {
        int r = _select;
        if (r is 0 or 2 or 4 or 6 or 7 or 8 or 9)
        {
            SetTime(r, value);
            return;
        }
        if (r is 0x0C or 0x0D)
            return;                                       // read only
        _registers[r] = r == 0x0A ? (byte)(value & 0x7F) : value;
    }

    DateTime Now() => DateTime.Now + _shift;

    bool Binary => (_registers[0x0B] & 0x04) != 0;
    bool Hours24 => (_registers[0x0B] & 0x02) != 0;

    byte ToRegister(int v) => Binary ? (byte)v : (byte)(((v / 10) << 4) | (v % 10));

    int FromRegister(int v) => Binary ? v : ((v >> 4) & 0x0F) * 10 + (v & 0x0F);

    byte Encode(int register, DateTime t)
    {
        switch (register)
        {
            case 0:
                return ToRegister(t.Second);
            case 2:
                return ToRegister(t.Minute);
            case 4:
                if (Hours24)
                    return ToRegister(t.Hour);
                {
                    int h = t.Hour % 12;
                    return (byte)(ToRegister(h == 0 ? 12 : h) | (t.Hour >= 12 ? 0x80 : 0));
                }
            case 6:
                return (byte)((int)t.DayOfWeek + 1);
            case 7:
                return ToRegister(t.Day);
            case 8:
                return ToRegister(t.Month);
            default:
                return ToRegister(t.Year % 100);
        }
    }

    /// <summary>A part of the date or time written: the shift from the time of the PC follows it.</summary>
    void SetTime(int register, byte value)
    {
        DateTime now = Now();
        int v = FromRegister(register == 4 ? value & 0x7F : value);
        if (register == 4 && !Hours24)
            v = v % 12 + ((value & 0x80) != 0 ? 12 : 0);
        int year = now.Year, month = now.Month, day = now.Day, hour = now.Hour, minute = now.Minute, second = now.Second;
        switch (register)
        {
            case 0:
                second = v;
                break;
            case 2:
                minute = v;
                break;
            case 4:
                hour = v;
                break;
            case 6:
                return;                                   // the day of the week follows the date
            case 7:
                day = v;
                break;
            case 8:
                month = v;
                break;
            default:
                year = 2000 + v;
                break;
        }
        try
        {
            month = Math.Clamp(month, 1, 12);
            day = Math.Clamp(day, 1, DateTime.DaysInMonth(year, month));
            DateTime target = new(year, month, day, Math.Clamp(hour, 0, 23), Math.Clamp(minute, 0, 59), Math.Clamp(second, 0, 59));
            _shift += target - now;
        }
        catch (ArgumentException)
        {
        }
    }
}
