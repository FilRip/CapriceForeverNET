# Hooks added to the generated C# for the debugging tools (run after c2cs.py, idempotent).
# - DMA of the CPC+ (ASIC): the 3 writes of a channel into the PSG go through Native.AsicDmaWriteAY
#   (CpcMachine.Asic.cs), which follows the level of each channel and can mute it.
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
path.write_text(text, encoding="utf-8")
print("patches.py: DMA and FDC head hooks in place")
