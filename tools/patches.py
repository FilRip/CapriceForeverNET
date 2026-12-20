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

path.write_text(text, encoding="utf-8")
print("patches.py: DMA, FDC head, speech, M4 and YM hooks in place")
