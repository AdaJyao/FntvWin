"""开发验证用：抓取指定屏幕区域（物理像素），用于确认视频与透明控件层的合成效果。"""
import sys
import ctypes

try:
    ctypes.windll.user32.SetProcessDPIAware()
except Exception:
    pass

from PIL import ImageGrab

x, y, w, h, out = int(sys.argv[1]), int(sys.argv[2]), int(sys.argv[3]), int(sys.argv[4]), sys.argv[5]
im = ImageGrab.grab(bbox=(x, y, x + w, y + h), all_screens=True)
im.save(out)
print("saved", out, im.size)
