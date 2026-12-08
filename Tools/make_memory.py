# 记忆胶片：把 Tripo 生成的 X 光图做成游戏里的胶片（观片灯透过来的冷光、剪角、片边、颗粒）。
# 输入 ArtSource/Memory/raw/NN_名字/01_generated_image_url.png，输出 Art/UI/mfilmNN.png（带透明通道），
# 另外出 mem_edge.png（胶片外形的白色描边，被盯住时亮起来）和 mem_dot.png（选层页上的小胶片标记）。
# 用法：python3 -I Tools/make_memory.py
import site, sys, pathlib
sys.path.append(site.getusersitepackages())
import numpy as np
from PIL import Image, ImageDraw, ImageFilter
from scipy import ndimage as ndi
R = pathlib.Path(__file__).resolve().parents[1]
RAW = R/'ArtSource/Memory/raw'; DST = R/'Assets/_DLD/Art/UI'
W, H = 820, 1040; CUT = 70; E = 10
def shape(w, h, cut, e, ss=3):
    m = Image.new('L', (w*ss, h*ss), 0)
    pts = [(e + cut, e), (w - e, e), (w - e, h - e), (e, h - e), (e, e + cut)]
    ImageDraw.Draw(m).polygon([(x*ss, y*ss) for x, y in pts], fill=255)
    return np.asarray(m.resize((w, h), Image.LANCZOS)).astype(np.float32)/255
def content(img):
    # 原图最外面是一圈纯白边：所有“不是近白色”的像素的范围就是整张片子，再往里收 3%，片子内部的像素一个都不动
    a = np.asarray(img.convert('L')).astype(np.float32)/255
    m = a < .82
    rows = np.where(m.mean(1) > .3)[0]; cols = np.where(m.mean(0) > .3)[0]
    y0, y1, x0, x1 = rows.min(), rows.max(), cols.min(), cols.max()
    iy, ix = int((y1 - y0)*.03), int((x1 - x0)*.03)
    return img.convert('RGB').crop((x0 + ix, y0 + iy, x1 - ix, y1 - iy))
rng = np.random.default_rng(5)
def film(src, out, seed):
    r = np.random.default_rng(seed)
    a = shape(W, H, CUT, E)
    yy, xx = np.mgrid[0:H, 0:W].astype(np.float32)
    # 观片灯：光从后面偏中间透过来，四周掉下去一点
    cx, cy = W*r.uniform(.45, .55), H*r.uniform(.42, .52)
    lamp = np.clip(1.15 - np.sqrt(((xx - cx)/(W*.8))**2 + ((yy - cy)/(H*.9))**2), 0, 1)
    base = np.stack([.035 + .05*lamp, .045 + .065*lamp, .06 + .08*lamp], -1)
    # 片子上的图：放进片框里留边，屏幕叠加（X 光片是亮的地方透光）
    im = content(Image.open(src))
    iw, ih = W - 2*(E + 46), H - 2*(E + 56) - 40
    s = min(iw/im.width, ih/im.height); im = im.resize((int(im.width*s), int(im.height*s)), Image.LANCZOS)
    pic = np.zeros((H, W, 3), np.float32); ox, oy = (W - im.width)//2, (H - im.height)//2 + 10
    pic[oy:oy + im.height, ox:ox + im.width] = np.asarray(im).astype(np.float32)/255
    soft = np.zeros((H, W), np.float32); soft[oy:oy + im.height, ox:ox + im.width] = 1; soft = ndi.gaussian_filter(soft, 9)      # 片子上的图边缘柔一点，不是一块贴上去的矩形
    pic = pic*soft[..., None]*np.array([.86, .95, 1.0])*(.75 + .35*lamp[..., None])
    rgb = 1 - (1 - base)*(1 - pic)
    # 颗粒、细划痕、片边一圈稍亮
    g = ndi.gaussian_filter(r.standard_normal((H, W)), .8)*.018
    sc = np.clip(ndi.gaussian_filter(r.standard_normal((H, W)), (.45, 14))*8 - 2.4, 0, 1)*.05
    edge = np.clip(a - ndi.gaussian_filter((ndi.binary_erosion(a > .5, iterations=4)).astype(np.float32), 1.2), 0, 1)
    rgb = np.clip(rgb + g[..., None] + sc[..., None]*lamp[..., None] + edge[..., None]*np.array([.18, .22, .25]), 0, 1)
    alpha = a*.97
    Image.fromarray(np.dstack((rgb*255, alpha*255)).astype(np.uint8)).save(out)
def edge_tex(out):
    a = shape(W, H, CUT, E); inner = ndi.binary_erosion(a > .5, iterations=9).astype(np.float32)
    ring = np.clip(a - inner, 0, 1); ring = ndi.gaussian_filter(ring, 2.2); ring = np.clip(ring/ring.max()*1.4, 0, 1)
    im = Image.new('RGBA', (W, H), (255, 255, 255, 0)); im.putalpha(Image.fromarray((ring*255).astype(np.uint8))); im.save(out)
def dot(out):
    w, h = 64, 82; a = shape(w, h, 9, 3)
    inner = ndi.binary_erosion(a > .5, iterations=5).astype(np.float32)*.35
    al = np.clip(a - ndi.binary_erosion(a > .5, iterations=3).astype(np.float32) + inner, 0, 1)
    im = Image.new('RGBA', (w, h), (255, 255, 255, 0)); im.putalpha(Image.fromarray((al*255).astype(np.uint8))); im.save(out)
srcs = sorted(p for p in RAW.iterdir() if p.is_dir())
for i, d in enumerate(srcs):
    f = d/'01_generated_image_url.png'
    if not f.exists(): continue
    n = int(d.name.split('_')[0]); film(f, DST/f'mfilm{n}.png', 40 + n); print('film', n, d.name)
edge_tex(DST/'mem_edge.png'); dot(DST/'mem_dot.png'); print('ok')
