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
path.write_text(text, encoding="utf-8")
print("patches.py: DMA hooks in place")
