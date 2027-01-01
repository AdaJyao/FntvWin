"""把飞牛影视原始图标（NAS trim.media ui/images/icon_256.png）转换为 Windows 多尺寸 ICO 与 PNG。"""
import os
import sys
from PIL import Image

src, outdir = sys.argv[1], sys.argv[2]
os.makedirs(outdir, exist_ok=True)
im = Image.open(src).convert("RGBA")
im.save(os.path.join(outdir, "app-icon.png"))
im.save(os.path.join(outdir, "app.ico"), sizes=[(16, 16), (24, 24), (32, 32), (48, 48), (64, 64), (128, 128), (256, 256)])
print("icon ok:", im.size, "->", outdir)
