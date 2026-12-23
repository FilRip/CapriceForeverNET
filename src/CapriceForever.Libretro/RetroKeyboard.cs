// The keys of the PC (RETROK_* codes of libretro.h) on the keyboard matrix of the CPC (line << 4 | bit), placed as
// in the emulator (Desktop/Input/KeyboardMapper.cs): the PC key where a CPC key is presses that key, the ROM of the
// CPC reads it with its own layout. The numeric keypad of the PC is the keypad of the CPC (f0-f9).
namespace CapriceForever.Libretro;

public static class RetroKeyboard
{
    static byte M(int line, int bit) => (byte)((line << 4) | bit);

    /// <summary>(RETROK code, CPC matrix code).</summary>
    public static readonly (int Key, byte Cpc)[] Map =
    [
        // line 0
        (273, M(0, 0)),   // UP
        (275, M(0, 1)),   // RIGHT
        (274, M(0, 2)),   // DOWN
        (265, M(0, 3)),   // KP9: f9
        (262, M(0, 4)),   // KP6: f6
        (259, M(0, 5)),   // KP3: f3
        (271, M(0, 6)),   // KP_ENTER: ENTER
        (266, M(0, 7)),   // KP_PERIOD: .
        // line 1
        (276, M(1, 0)),   // LEFT
        (308, M(1, 1)),   // LALT: COPY
        (263, M(1, 2)),   // KP7
        (264, M(1, 3)),   // KP8
        (261, M(1, 4)),   // KP5
        (257, M(1, 5)),   // KP1
        (258, M(1, 6)),   // KP2
        (256, M(1, 7)),   // KP0
        // line 2
        (127, M(2, 0)),   // DELETE: CLR
        (93, M(2, 1)),    // ]: [ {
        (13, M(2, 2)),    // RETURN
        (92, M(2, 3)),    // \: ] }
        (260, M(2, 4)),   // KP4
        (304, M(2, 5)),   // LSHIFT
        (303, M(2, 5)),   // RSHIFT
        (314, M(2, 6)),   // OEM_102 (left of Z on ISO keyboards): \ `
        (306, M(2, 7)),   // LCTRL
        (305, M(2, 7)),   // RCTRL
        // line 3
        (61, M(3, 0)),    // =: ^ £
        (45, M(3, 1)),    // -: - =
        (91, M(3, 2)),    // [: @ |
        (112, M(3, 3)),   // p
        (39, M(3, 4)),    // ': ; +
        (59, M(3, 5)),    // ;: : *
        (47, M(3, 6)),    // /
        (46, M(3, 7)),    // .
        // line 4
        (48, M(4, 0)),
        (57, M(4, 1)),
        (111, M(4, 2)),   // o
        (105, M(4, 3)),   // i
        (108, M(4, 4)),   // l
        (107, M(4, 5)),   // k
        (109, M(4, 6)),   // m
        (44, M(4, 7)),    // ,
        // line 5
        (56, M(5, 0)),
        (55, M(5, 1)),
        (117, M(5, 2)),   // u
        (121, M(5, 3)),   // y
        (104, M(5, 4)),   // h
        (106, M(5, 5)),   // j
        (110, M(5, 6)),   // n
        (32, M(5, 7)),    // SPACE
        // line 6
        (54, M(6, 0)),
        (53, M(6, 1)),
        (114, M(6, 2)),   // r
        (116, M(6, 3)),   // t
        (103, M(6, 4)),   // g
        (102, M(6, 5)),   // f
        (98, M(6, 6)),    // b
        (118, M(6, 7)),   // v
        // line 7
        (52, M(7, 0)),
        (51, M(7, 1)),
        (101, M(7, 2)),   // e
        (119, M(7, 3)),   // w
        (115, M(7, 4)),   // s
        (100, M(7, 5)),   // d
        (99, M(7, 6)),    // c
        (120, M(7, 7)),   // x
        // line 8
        (49, M(8, 0)),
        (50, M(8, 1)),
        (27, M(8, 2)),    // ESCAPE
        (113, M(8, 3)),   // q
        (9, M(8, 4)),     // TAB
        (97, M(8, 5)),    // a
        (301, M(8, 6)),   // CAPSLOCK
        (122, M(8, 7)),   // z
        // line 9
        (8, M(9, 7)),     // BACKSPACE: DEL
    ];

    /// <summary>
    /// The joysticks of the CPC: 0 on line 9, 1 on line 6 (it shares the keys 6, 5, R, T, G, F): up, down, left,
    /// right, fire 2, fire 1 on the bits 0 to 5.
    /// </summary>
    public static byte Joystick(int joystick, int bit) => M(joystick == 0 ? 9 : 6, bit);

    public const int JoyUp = 0, JoyDown = 1, JoyLeft = 2, JoyRight = 3, JoyFire2 = 4, JoyFire1 = 5;
}
