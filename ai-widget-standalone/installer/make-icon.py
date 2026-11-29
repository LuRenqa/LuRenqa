"""把一张角色立绘做成安装包/快捷方式的 app.ico（多尺寸）。

用法：
  <bundled python> make-icon.py <源图.png> [输出.ico]
默认输出到本脚本同目录的 app.ico；裁切规则：取上半部分（帽子+兔耳+脸）并轻微内缩。
"""
import sys, os
from PIL import Image

src = sys.argv[1] if len(sys.argv) > 1 else ''
out = sys.argv[2] if len(sys.argv) > 2 else os.path.join(os.path.dirname(os.path.abspath(__file__)), 'app.ico')
if not src or not os.path.exists(src):
    raise SystemExit('usage: make-icon.py <source.png> [out.ico]')

im = Image.open(src).convert('RGBA')
w, h = im.size
side = w
top = int(h * 0.045)
canvas = Image.new('RGBA', (side, side), (0, 0, 0, 0))
canvas.paste(im.crop((0, top, side, min(h, top + side))), (0, 0))

z = int(side * 0.12)
final = canvas.crop((z, 0, side - z, side - z * 2)).resize((side, side), Image.LANCZOS)

final.save(out, format='ICO', sizes=[(256, 256), (128, 128), (64, 64), (48, 48), (32, 32), (16, 16)])
print('written:', out, os.path.getsize(out), 'bytes')
