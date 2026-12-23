using System;
using System.Collections.Generic;

namespace CapriceForever.Core.Debug;

public static partial class DisassemblyAssistant
{
    /// <summary>
    /// The values of the registers A, B, C, D, E, H, L known along the lines (LD r,n; LD rr,nn; LD r,r'; INC; DEC;
    /// XOR A...), from the top of the view or from the real registers at the PC. A jump, a call, a return forget
    /// everything (the code can come from elsewhere).
    /// </summary>
    sealed class Tracker
    {
        readonly int?[] _r = new int?[7];             // a, b, c, d, e, h, l
        const string Names = "abcdehl";

        /// <summary>The CRTC register selected by the last OUT to the CRTC (-1: unknown).</summary>
        public int CrtcRegister = -1;

        public int? Get(char r) => Names.IndexOf(r) is int i and >= 0 ? _r[i] : null;

        public int? Pair(string rr)
        {
            if (rr.Length != 2 || Get(rr[0]) is not int hi || Get(rr[1]) is not int lo)
                return null;
            return hi << 8 | lo;
        }

        void Set(char r, int? v)
        {
            int i = Names.IndexOf(r);
            if (i >= 0)
                _r[i] = v & 0xFF;
        }

        void SetPair(string rr, int? v)
        {
            Set(rr[0], v >> 8);
            Set(rr[1], v);
        }

        public void Forget() => Array.Clear(_r);

        public void Load(ushort af, ushort bc, ushort de, ushort hl)
        {
            Set('a', af >> 8);
            SetPair("bc", bc);
            SetPair("de", de);
            SetPair("hl", hl);
        }

        static bool IsReg(string s) => s.Length == 1 && Names.Contains(s[0]);
        static bool IsPair(string s) => s is "bc" or "de" or "hl";

        /// <summary>The effect of an instruction (mnemonic and operands in lower case) on the registers known.</summary>
        public void Step(string mnemonic, IReadOnlyList<string> ops)
        {
            string a = ops.Count > 0 ? ops[0] : "", b = ops.Count > 1 ? ops[1] : "";
            switch (mnemonic)
            {
                case "ld" when IsReg(a) && TryNumber(b, out int n):
                    Set(a[0], n);
                    return;
                case "ld" when IsReg(a) && IsReg(b):
                    Set(a[0], Get(b[0]));
                    return;
                case "ld" when IsPair(a) && TryNumber(b, out int nn):
                    SetPair(a, nn);
                    return;
                case "ld" when IsReg(a) || IsPair(a):
                    if (IsReg(a))
                        Set(a[0], null);
                    else
                        SetPair(a, null);
                    return;
                case "ld":
                    return;                                   // a write to the memory, I, R, SP, IX, IY
                case "xor" when a == "a" && ops.Count == 1:
                case "sub" when a == "a" && ops.Count == 1:
                    Set('a', 0);
                    return;
                case "inc" or "dec" when IsReg(a):
                    Set(a[0], Get(a[0]) + (mnemonic == "inc" ? 1 : -1));
                    return;
                case "inc" or "dec" when IsPair(a):
                    SetPair(a, Pair(a) is int p ? (p + (mnemonic == "inc" ? 1 : -1)) & 0xFFFF : null);
                    return;
                case "ex" when a == "de" && b == "hl":
                    {
                        int? de = Pair("de");
                        SetPair("de", Pair("hl"));
                        SetPair("hl", de);
                        return;
                    }
                case "cp" or "out" or "push" or "nop" or "di" or "ei" or "scf" or "ccf" or "bit":
                    return;
                case "call" or "jp" or "jr" or "djnz" or "ret" or "reti" or "retn" or "rst" or "halt" or "exx" or "ex"
                    or "db" or "dw" or "ds":                  // data: what follows is reached from elsewhere
                    Forget();
                    return;
                case "ldir" or "lddr" or "ldi" or "ldd" or "cpir" or "cpdr" or "cpi" or "cpd":
                    SetPair("bc", null);
                    SetPair("de", null);
                    SetPair("hl", null);
                    return;
                case "inir" or "indr" or "otir" or "otdr" or "ini" or "ind" or "outi" or "outd":
                    Set('b', null);
                    SetPair("hl", null);
                    return;
            }
            // anything else: what it writes is no longer known (A for the arithmetic, the register of a rotation...)
            if (ops.Count == 0 || mnemonic is "add" or "adc" or "sub" or "sbc" or "and" or "or" or "xor" or "neg" or "cpl" or "daa")
            {
                if (IsPair(a))
                    SetPair(a, null);
                else
                    Set('a', null);
                return;
            }
            string target = ops[ops.Count - 1];
            if (IsReg(a))
                Set(a[0], null);
            else if (IsPair(a))
                SetPair(a, null);
            else if (IsReg(target))
                Set(target[0], null);
        }
    }
}
