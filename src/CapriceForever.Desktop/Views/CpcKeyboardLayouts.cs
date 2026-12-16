// CPC keyboard labels by matrix code (line * 8 + bit), taken from Keyboard.c of Caprice Forever (graphic_*_keys_string).
namespace CapriceForever.Desktop.Views;

static class CpcKeyboardLayouts
{
    public static readonly string[] UK =
    {
        "", "", "", "f9", "f6", "f3", "ENTER", ".",
        "", "COPY", "f7", "f8", "f5", "f1", "f2", "f0",
        "CLR", "[", "RET", "]", "f4", "SHIFT", "\\", "CONTROL",
        "↑", "-", "@", "p", ";", ":", "/", ".",
        "0", "9", "o", "i", "l", "k", "m", ",",
        "8", "7", "u", "y", "h", "j", "n", "",
        "6", "5", "r", "t", "g", "f", "b", "v",
        "4", "3", "e", "w", "s", "d", "c", "x",
        "1", "2", "ESC", "q", "TAB", "a", "CAPS", "z",
        "", "", "", "", "F2", "F1", "", "DEL",
    };
    public static readonly string[] UKShift =
    {
        "", "", "", "f9", "f6", "f3", "ENTER", ".",
        "", "COPY", "f7", "f8", "f5", "f1", "f2", "f0",
        "CLR", "}", "RET", "{", "f4", "SHIFT", "`", "CONTROL",
        "£", "=", "|", "P", "+", "*", "?", ">",
        "_", ")", "O", "I", "L", "K", "M", "<",
        "(", "'", "U", "Y", "H", "J", "N", "",
        "&", "%", "R", "T", "G", "F", "B", "V",
        "$", "#", "E", "W", "S", "D", "C", "X",
        "!", "\"", "ESC", "Q", "TAB", "A", "CAPS", "Z",
        "", "", "", "", "F2", "F1", "", "DEL",
    };
    public static readonly string[] FR =
    {
        "", "", "", "f9", "f6", "f3", "ENTER", ".",
        "", "COPY", "f7", "f8", "f5", "f1", "f2", "f0",
        "CLR", "*", "RET", "#", "f4", "SHIFT", "$", "CONTROL",
        "-", ")", "^", "p", "ù", "m", "=", ":",
        "à", "ç", "o", "i", "l", "k", ",", ";",
        "!", "è", "u", "y", "h", "j", "n", "",
        "]", "(", "r", "t", "g", "f", "b", "v",
        "'", "\"", "e", "z", "s", "d", "c", "x",
        "&", "é", "ESC", "a", "TAB", "q", "CAPS", "w",
        "", "", "", "", "F2", "F1", "", "DEL",
    };
    public static readonly string[] FRShift =
    {
        "", "", "", "f9", "f6", "f3", "ENTER", ".",
        "", "COPY", "f7", "f8", "f5", "f1", "f2", "f0",
        "CLR", "<", "RET", ">", "f4", "SHIFT", "à", "CONTROL",
        "_", "[", "|", "P", "%", "M", "+", "/",
        "0", "9", "O", "I", "L", "K", "?", ".",
        "8", "7", "U", "Y", "H", "J", "N", "",
        "6", "5", "R", "T", "G", "F", "B", "V",
        "4", "3", "E", "Z", "S", "D", "C", "X",
        "1", "2", "ESC", "A", "TAB", "Q", "CAPS", "W",
        "", "", "", "", "F2", "F1", "", "DEL",
    };
    public static readonly string[] SP =
    {
        "", "", "", "f9", "f6", "f3", "INTRO", ".",
        "", "COPIA", "f7", "f8", "f5", "f1", "f2", "f0",
        "CLR", "[", "RET", "]", "f4", "MAYS", "\\", "CONTROL",
        "↑", "-", "@", "p", ";", "ñ", "/", ".",
        "0", "9", "o", "i", "l", "k", "m", ",",
        "8", "7", "u", "y", "h", "j", "n", "",
        "6", "5", "r", "t", "g", "f", "b", "v",
        "4", "3", "e", "w", "s", "d", "c", "x",
        "1", "2", "ESC", "q", "TAB", "a", "FIJA", "z",
        "", "", "", "", "F2", "F1", "", "BOR",
    };
    public static readonly string[] SPShift =
    {
        "", "", "", "f9", "f6", "f3", "INTRO", ".",
        "", "COPIA", "f7", "f8", "f5", "f1", "f2", "f0",
        "CLR", "*", "RET", "+", "f4", "MAYS", "`", "CONTROL",
        "Pt", "=", "|", "P", ":", "Ñ", "?", ">",
        "_", ")", "O", "I", "L", "K", "M", "<",
        "(", "'", "U", "Y", "H", "J", "N", "",
        "&", "%", "R", "T", "G", "F", "B", "V",
        "$", "#", "E", "W", "S", "D", "C", "X",
        "!", "\"", "ESC", "Q", "TAB", "A", "FIJA", "Z",
        "", "", "", "", "F2", "F1", "", "BOR",
    };
}
