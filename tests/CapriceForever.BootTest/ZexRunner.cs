// Runs the ZEXDOC / ZEXALL Z80 instruction exerciser (CP/M .COM) on the emulated CPC:
// ROMs are disabled, the program is loaded at 0x0100 and the CP/M BDOS calls
// (CALL 5, functions 2 and 9) are intercepted with an engine breakpoint.
using System.IO;
using System.Text;
using CapriceForever.Core;
using CapriceForever.Core.Host;

static unsafe class ZexRunner
{
    public static int Run(CpcMachine cpc, string comFile, TextWriter log)
    {
        tNativeCPC* n = cpc.NativeCPC;
        // Disable lower and upper ROMs (Gate Array ROM configuration bits 2 and 3)
        n->GateArray->ROM_config |= 0x0C;
        Native.Engine_GAMemoryManager(n);

        byte[] prog = File.ReadAllBytes(comFile);
        for (int i = 0; i < 0x10000; i++)
            Native.Engine_WriteRAM(n, (uint)i, 0);
        for (int i = 0; i < prog.Length; i++)
            Native.Engine_WriteRAM(n, (uint)(0x100 + i), prog[i]);
        // 0x0000: HALT (program end = warm boot), 0x0005: JP 0xF000 (BDOS), 0xF000: RET
        Native.Engine_WriteRAM(n, 0x0000, 0x76);
        Native.Engine_WriteRAM(n, 0x0005, 0xC3);
        Native.Engine_WriteRAM(n, 0x0006, 0x00);
        Native.Engine_WriteRAM(n, 0x0007, 0xF0);
        Native.Engine_WriteRAM(n, 0xF000, 0xC9);
        Native.Engine_WriteRAM(n, 0x0038, 0xFB); // EI
        Native.Engine_WriteRAM(n, 0x0039, 0xC9); // RET

        tZ80* z = n->Z80;
        z->Regs.PC.ULong = 0x100;
        z->Regs.SP.ULong = 0xF000;
        z->Regs.IFF1 = 0;
        z->Regs.IFF2 = 0;
        z->Regs.HALT = 0;

        // Breakpoints on BDOS entry and on warm boot
        tBreakpoint* bp = Rt.Alloc<tBreakpoint>(2);
        bp[0].pc = 0x0005;
        bp[0].mem_read = 0xFFFFFFFF;
        bp[0].mem_write = 0xFFFFFFFF;
        bp[1].pc = 0x0000;
        bp[1].mem_read = 0xFFFFFFFF;
        bp[1].mem_write = 0xFFFFFFFF;
        n->Breakpoints = bp;
        n->nb_breakpoints = 2;

        StringBuilder line = new();
        int errors = 0;
        long calls = 0;
        while (true)
        {
            uint code = Native.Engine_CPCExecute(n);
            if ((code & Native.EC_SOUND_BUFFER) != 0)
                n->PSG->FilledBufferSize = 0;
            if ((code & Native.EC_BREAKPOINT) == 0)
                continue;
            uint pc = z->Regs.PC.ULong & 0xFFFF;
            if (pc == 0)
                break;
            calls++;
            byte c = z->Regs.BC.UChar.l;
            if (c == 2)
                Emit((char)z->Regs.DE.UChar.l);
            else if (c == 9)
            {
                uint a = z->Regs.DE.ULong & 0xFFFF;
                for (int i = 0; i < 4096; i++)
                {
                    byte ch = Native.Engine_ReadRAM(n, (a + (uint)i) & 0xFFFF);
                    if (ch == (byte)'$')
                        break;
                    Emit((char)ch);
                }
            }
        }
        if (line.Length > 0)
            log.WriteLine(line.ToString());
        return errors;

        void Emit(char ch)
        {
            if (ch == '\n')
            {
                string s = line.ToString().TrimEnd('\r');
                log.WriteLine(s);
                log.Flush();
                if (s.Contains("ERROR"))
                    errors++;
                line.Clear();
            }
            else
                line.Append(ch);
        }
    }
}
