# Hooks added to the generated C# for the debugging tools (run after c2cs.py, idempotent).
# - DMA of the CPC+ (ASIC): the 3 writes of a channel into the PSG go through Native.AsicDmaWriteAY
#   (CpcMachine.Asic.cs), which follows the level of each channel and can mute it.
# - (more hooks below: drive noises, speech synthesizers, YM recording)
import pathlib, re, sys

root = pathlib.Path(__file__).resolve().parent.parent / "src" / "CapriceForever.Core" / "Generated"
path = root / "Native_CPCExecute.g.cs"
text = path.read_text(encoding="utf-8")
count = 0
for channel, var in ((0, "instruction"), (1, "instruction_2"), (2, "instruction_3")):
    old = (f"audio_set_AY_Register(NativeCPC->PSG, ((uint)(((((int){var}) >> (int)8)) & 15)), "
           f"((byte)((((int){var}) & 255))));")
    new = (f"AsicDmaWriteAY(NativeCPC, {channel}, ((uint)(((((int){var}) >> (int)8)) & 15)), "
           f"((byte)((((int){var}) & 255))));")
    if old in text:
        text = text.replace(old, new, 1)
        count += 1
    elif new in text:
        count += 1
if count != 3:
    sys.exit("patches.py: DMA writes to the PSG not found in Native_CPCExecute.g.cs")

# - Disk drive noises: each step of the FDC head (one track) calls Native.FdcHeadStepSound
#   (CpcMachine.DriveSound.cs), which places the "clac" of the head at that moment of the sound.
old = "  public static void fdc_head_step(tFDC* FDC)\n  {\n    unchecked\n    {\n"
new = old + "        FdcHeadStepSound(FDC);\n"
if new not in text:
    if old not in text:
        sys.exit("patches.py: fdc_head_step not found in Native_CPCExecute.g.cs")
    text = text.replace(old, new, 1)

# - Speech synthesizers with the SP0256 (dk'tronics, Amstrad SSA-1): the reads and writes of the ports go
#   through Native.SpeechIn / Native.SpeechOut (CpcMachine.Speech.cs) when one is plugged; the writes also go
#   through Native.M4Out (CpcMachine.M4.cs) when the ROM of an M4 Board is there.
old = ("  public static byte z80_IN_handler(tNativeCPC* NativeCPC, tLittleEndianRegister port)\n  {\n    unchecked\n    {\n"
       "        byte ret_val = default;\n        byte val_update = default;\n        ret_val = ((byte)255);\n"
       "        val_update = ((byte)0);\n")
new = old + "        if (SpeechPortsActive) SpeechIn(NativeCPC, port.UShort.l, &ret_val, &val_update);\n"
if new not in text:
    if old not in text:
        sys.exit("patches.py: z80_IN_handler not found in Native_CPCExecute.g.cs")
    text = text.replace(old, new, 1)
start = text.index("  public static void z80_OUT_handler(tNativeCPC* NativeCPC, tLittleEndianRegister port, uint val)")
old = "        NativeCPC->io_val = ((byte)val);\n"
speech = "        if (SpeechPortsActive) SpeechOut(NativeCPC, port.UShort.l, ((byte)val));\n"
m4 = "        if (M4PortsActive) M4Out(NativeCPC, port.UShort.l, ((byte)val));\n"
at = text.find(old, start)
if at < 0:
    sys.exit("patches.py: z80_OUT_handler not found in Native_CPCExecute.g.cs")
at += len(old)
if not text.startswith(speech, at):
    text = text[:at] + speech + text[at:]
at += len(speech)
if not text.startswith(m4, at):
    text = text[:at] + m4 + text[at:]

# - YM recording (Son > Enregistrer le son dans un fichier YM): each write of a PSG register calls
#   Native.YmRegisterWrite (CpcMachine.YmRecord.cs) while a recording runs, to know when register 13
#   (shape of the envelope, which restarts it) was written during a frame.
old = ("  public static void audio_set_AY_Register(tPSG* PSG, uint Num, byte Value)\n  {\n    unchecked\n    {\n")
new = old + "        if (YmHookActive) YmRegisterWrite(PSG, Num);\n"
if new not in text:
    if old not in text:
        sys.exit("patches.py: audio_set_AY_Register not found in Native_CPCExecute.g.cs")
    text = text.replace(old, new, 1)

# - USIfAC II (CpcMachine.Usifac.cs): the PIC of the board serves its upper ROM, so the reads of the CPU there go to
#   Native.UsifacRead; the ports go to Native.UsifacOut (which can change the value: ROM 7 selected in direct mode)
#   and Native.UsifacIn.
usifac_read = ("        if (UsifacRomData != null && (&NativeCPC->membank_read_0)[3] == UsifacRomData && addr >= 49152u)\n"
               "          return UsifacRead(NativeCPC, addr);\n")
for fn in ("read_mem", "read_mem_plus"):
    head = f"  public static byte {fn}(tNativeCPC* NativeCPC, uint addr)\n  {{\n    unchecked\n    {{\n"
    at = text.find(head)
    if at < 0:
        sys.exit(f"patches.py: {fn} not found in Native_CPCExecute.g.cs")
    at += len(head)
    if fn == "read_mem_plus":
        # after the register page of the ASIC
        end = text.find("      }\n", text.find("ASIC_register_page_read", at)) + len("      }\n")
        at = end
    if not text.startswith(usifac_read, at):
        text = text[:at] + usifac_read + text[at:]
    # - Cartridges that switch their content (CpcMachine.CartridgeBus.cs: XPR, CRO, extended CPR): every read of
    #   the CPU in the cartridge (its pages are seen at &0000, &4000 or &C000) goes to Native.CartridgeRead.
    cartridge_read = ("        if (CartridgeBusActive)\n"
                      "          return CartridgeRead(NativeCPC, addr);\n")
    if fn == "read_mem_plus" and not text.startswith(cartridge_read, at + len(usifac_read)):
        at += len(usifac_read)
        text = text[:at] + cartridge_read + text[at:]
old = ("  public static void z80_OUT_handler(tNativeCPC* NativeCPC, tLittleEndianRegister port, uint val)\n  {\n    unchecked\n    {\n")
new = old + "        if (UsifacPortsActive) val = UsifacOut(NativeCPC, port.UShort.l, val);\n"
if new not in text:
    if old not in text:
        sys.exit("patches.py: z80_OUT_handler not found in Native_CPCExecute.g.cs")
    text = text.replace(old, new, 1)
old = "        if (SpeechPortsActive) SpeechIn(NativeCPC, port.UShort.l, &ret_val, &val_update);\n"
new = old + "        if (UsifacPortsActive) UsifacIn(NativeCPC, port.UShort.l, &ret_val, &val_update);\n"
if new not in text:
    text = text.replace(old, new, 1)

# - Symbiface II (CpcMachine.Symbiface.cs): its clock at &FD14 / &FD15.
old = "        if (UsifacPortsActive) val = UsifacOut(NativeCPC, port.UShort.l, val);\n"
new = old + "        if (SymbifacePortsActive) SymbifaceOut(NativeCPC, port.UShort.l, (byte)val);\n"
if new not in text:
    text = text.replace(old, new, 1)
old = "        if (UsifacPortsActive) UsifacIn(NativeCPC, port.UShort.l, &ret_val, &val_update);\n"
new = old + "        if (SymbifacePortsActive) SymbifaceIn(NativeCPC, port.UShort.l, &ret_val, &val_update);\n"
if new not in text:
    text = text.replace(old, new, 1)

# - Net4CPC (CpcMachine.Net4Cpc.cs): the W5100S at &FD20-&FD23.
old = "        if (SymbifacePortsActive) SymbifaceOut(NativeCPC, port.UShort.l, (byte)val);\n"
new = old + "        if (Net4CpcPortsActive) Net4CpcOut(NativeCPC, port.UShort.l, (byte)val);\n"
if new not in text:
    text = text.replace(old, new, 1)
old = "        if (SymbifacePortsActive) SymbifaceIn(NativeCPC, port.UShort.l, &ret_val, &val_update);\n"
new = old + "        if (Net4CpcPortsActive) Net4CpcIn(NativeCPC, port.UShort.l, &ret_val, &val_update);\n"
if new not in text:
    text = text.replace(old, new, 1)

# - Dobbertin HD20 (CpcMachine.Hd20.cs): its SASI controller at &FBE0-&FBE4.
old = "        if (Net4CpcPortsActive) Net4CpcOut(NativeCPC, port.UShort.l, (byte)val);\n"
new = old + "        if (Hd20PortsActive) Hd20Out(NativeCPC, port.UShort.l, (byte)val);\n"
if new not in text:
    text = text.replace(old, new, 1)
old = "        if (Net4CpcPortsActive) Net4CpcIn(NativeCPC, port.UShort.l, &ret_val, &val_update);\n"
new = old + "        if (Hd20PortsActive) Hd20In(NativeCPC, port.UShort.l, &ret_val, &val_update);\n"
if new not in text:
    text = text.replace(old, new, 1)

# - Read of a port that nothing answers (IO_PORT_PATCH_1 gives the last value of the bus): &FF when no chip of the
#   CPC is selected (A15 to A10 at 1), as on a real CPC. Else SymbOS finds a Symbiface 3 at &FD4F (it writes there
#   and reads the value back) and does not look for the mouse of the Symbiface II.
expansion_ff = "if (!(val_update != 0) && (((int)(port.UShort.l)) & 0xFC00) != 0xFC00)"
if expansion_ff not in text:
    text, n = re.subn(r"if \(!\(val_update != 0\)\)(?=\s*\{?\s*ret_val = NativeCPC->io_val;)", lambda m: expansion_ff, text, count=1)
    if n != 1:
        sys.exit("patches.py: the read of the last value of the bus not found in z80_IN_handler")

# - Lightguns and lightpen (CpcMachine.LightgunProbe.cs): in the three video engines, each character drawn on the lines
#   around the aim is noted (address, column, pixels), before the beam detection of the GunStick / West Phaser.
probe = "if (LightgunProbeTop >= 0 && VDU->scrln >= LightgunProbeTop && VDU->scrln <= LightgunProbeBottom && VDU->flag_drawing != 0)"
if probe not in text:
    text, n = re.subn(r"(?m)^([ \t]*)if \(\(NativeCPC->lightgun_beam_detect != 0\)\)",
                      lambda m: f"{m.group(1)}{probe}\n{m.group(1)}  LightgunProbe(NativeCPC);\n{m.group(0)}", text)
    if n != 3:
        sys.exit(f"patches.py: {n} beam detections of the lightguns found in the video engines (3 expected)")

# - Breakpoints of the debugger on the ports (CpcMachine.Conditions.cs): the writes and reads of the ports go to
#   Native.PortBreakpointOut / PortBreakpointIn when there is one, and IsBreakpointDetected stops the engine before
#   the next instruction when a port of a breakpoint was reached.
old = "        if (Net4CpcPortsActive) Net4CpcOut(NativeCPC, port.UShort.l, (byte)val);\n"
new = old + "        if (PortBreakpointsActive) PortBreakpointOut(NativeCPC, port.UShort.l, (byte)val);\n"
if new not in text:
    if old not in text:
        sys.exit("patches.py: the Net4CPC hook of z80_OUT_handler not found")
    text = text.replace(old, new, 1)
old = "        if (Net4CpcPortsActive) Net4CpcIn(NativeCPC, port.UShort.l, &ret_val, &val_update);\n"
new = old + "        if (PortBreakpointsActive) PortBreakpointIn(NativeCPC, port.UShort.l);\n"
if new not in text:
    if old not in text:
        sys.exit("patches.py: the Net4CPC hook of z80_IN_handler not found")
    text = text.replace(old, new, 1)
old = "  public static byte IsBreakpointDetected(tNativeCPC* NativeCPC)\n  {\n    unchecked\n    {\n"
new = old + "        if (PortBreakpointHit) return 1;\n"
if new not in text:
    if old not in text:
        sys.exit("patches.py: IsBreakpointDetected not found in Native_CPCExecute.g.cs")
    text = text.replace(old, new, 1)

# - Execution history of the debugger (CpcMachine.History.cs): before each instruction, Native.RecordExecution
#   keeps its address, its bytes and the registers while the debugger is open.
if "RecordExecution(NativeCPC)" not in text:
    text, n = re.subn(r"(?m)^([ \t]*)Z80->Regs\.PrevPC\.(?:UShort\.)?l = Z80->Regs\.PC\.(?:UShort\.)?l;",
                      lambda m: f"{m.group(1)}if (ExecutionHistoryActive) RecordExecution(NativeCPC);\n{m.group(0)}", text)
    if n != 1:
        sys.exit(f"patches.py: {n} instruction fetches found in Native_CPCExecute.g.cs (1 expected)")

# - Rewritable ROMs of the Symbiface II (CpcMachine.Symbiface2.cs): after INP &FD17 the ROM selected by &DFxx is seen
#   at &4000-&7FFF (read and write); each new mapping of the memory puts it back there.
hook = "if (Symbiface2RomWindowActive) Symbiface2RomWindow(NativeCPC);"
if hook not in text:
    start = text.find("public static void ga_memory_manager(tNativeCPC* NativeCPC)")
    if start < 0:
        sys.exit("patches.py: ga_memory_manager not found in Native_CPCExecute.g.cs")
    stop = text.find("public static", start + 10)
    method_end = text.rfind("}", start, stop)                              # closing brace of the method
    unchecked_end = text.rfind("}", start, method_end)                     # closing brace of unchecked
    line = text.rfind("\n", start, unchecked_end) + 1
    indent = text[line:unchecked_end]
    text = text[:line] + indent + "    " + hook + "\n" + text[line:]

# - Extended RAM of 2 MB (RSF3): the 512 KB block chosen by the port &78xx-&7Fxx is masked (Ram4mBlockMask: 7 for the
#   4 MB expansion, 3 for 2 MB, the blocks 4-7 being the blocks 0-3 again).
import re as _re
_ram = _re.compile(r"(NativeCPC->ram_4mb_new_offset = \(\(uint\)\(\(\(7 - \(\(\(\(int\)\(port\.UChar\.h\)\) & 7\)\)\)\))( \* 524288\)\);)")
if "Ram4mBlockMask" not in text:
    if not _ram.search(text):
        sys.exit("patches.py: the 4 MB expansion offset was not found in Native_CPCExecute.g.cs")
    text = _ram.sub(lambda m: m.group(1)[:-1] + " & Ram4mBlockMask)" + m.group(2), text, count=1)

path.write_text(text, encoding="utf-8")
print("patches.py: DMA, FDC head, speech, M4, YM, USIfAC, Symbiface, Net4CPC, lightgun, port breakpoint, execution history and Symbiface II ROM hooks in place")

