"""从 DSH 版挂件的 9 张壁纸生成本应用需要的两种尺寸：
   wallpapers/ui/<id>.jpg   —— 设置界面背景（高斯模糊 + 白色薄雾，玻璃底）
   wallpapers/card/<id>.jpg —— 桌宠信息卡片背景（磨砂，深色文字可读）
用法：python tools/make-wallpapers.py [源壁纸目录]
默认源目录：../../dsh-ai-widget-hub/assets/wallpapers
"""
import os, sys
from PIL import Image, ImageFilter

here = os.path.dirname(os.path.abspath(__file__))
out = os.path.join(os.path.dirname(here), 'wallpapers')
src = sys.argv[1] if len(sys.argv) > 1 else os.path.join(os.path.dirname(os.path.dirname(here)), 'dsh-ai-widget-hub', 'assets', 'wallpapers')
if not os.path.isdir(src):
    raise SystemExit('source wallpapers not found: ' + src)

os.makedirs(os.path.join(out, 'ui'), exist_ok=True)
os.makedirs(os.path.join(out, 'card'), exist_ok=True)
ids = [f[:-4] for f in sorted(os.listdir(src)) if f.lower().endswith('.png')]
for wid in ids:
    im = Image.open(os.path.join(src, wid + '.png')).convert('RGB')
    w, h = im.size
    ui = im.resize((1440, int(h * 1440 / w)), Image.LANCZOS).filter(ImageFilter.GaussianBlur(14))
    ui = Image.blend(ui, Image.new('RGB', ui.size, (247, 249, 253)), 0.55)
    ui.save(os.path.join(out, 'ui', wid + '.jpg'), quality=84, optimize=True)
    card = im.resize((760, int(h * 760 / w)), Image.LANCZOS).filter(ImageFilter.GaussianBlur(6))
    card = Image.blend(card, Image.new('RGB', card.size, (255, 253, 247)), 0.78)
    card.save(os.path.join(out, 'card', wid + '.jpg'), quality=86, optimize=True)
print('generated', len(ids), 'wallpapers ->', out)
