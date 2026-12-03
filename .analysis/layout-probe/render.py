# -*- coding: utf-8 -*-
"""把 storyLayout 的输出画成 PNG，用于看清“自动布局长什么样”。
- 卡片按类型上色；textRules 挂在卡片下方虚线框里
- 连线画三次贝塞尔；穿过无关卡片的采样点标红
- 标签 96x20 估算框，压卡片的标橙
用法: python render.py chart_intro2.json out.png [scale]
"""
import json, sys, math
from PIL import Image, ImageDraw, ImageFont

src = sys.argv[1]
out = sys.argv[2]
scale = float(sys.argv[3]) if len(sys.argv) > 3 else 0.5

data = json.load(open(src, encoding='utf-8'))
chart = data['chart']
items = chart['items']
edges = chart['edges']
W = int(chart['width'] * scale) + 20
H = int(chart['height'] * scale) + 20

img = Image.new('RGB', (W, H), (18, 20, 24))
d = ImageDraw.Draw(img, 'RGBA')
try:
    font = ImageFont.truetype('C:/Windows/Fonts/msyh.ttc', max(9, int(11 * scale * 1.8)))
    font_small = ImageFont.truetype('C:/Windows/Fonts/msyh.ttc', max(8, int(9 * scale * 1.8)))
except Exception:
    font = ImageFont.load_default()
    font_small = font


def box(it):
    return [it['x'] * scale + 10, it['y'] * scale + 10,
            (it['x'] + it['w']) * scale + 10, (it['y'] + it['h']) * scale + 10]


def parse_path(p):
    nums = [float(x) for x in __import__('re').findall(r'-?\d+(?:\.\d+)?', p or '')]
    if len(nums) < 8:
        return None
    return [(nums[0], nums[1]), (nums[2], nums[3]), (nums[4], nums[5]), (nums[6], nums[7])]


def bez(p, t):
    mt = 1 - t
    a, b, c, e = mt**3, 3*mt*mt*t, 3*mt*t*t, t**3
    return (a*p[0][0] + b*p[1][0] + c*p[2][0] + e*p[3][0],
            a*p[0][1] + b*p[1][1] + c*p[2][1] + e*p[3][1])

# 先画连线
cross_pts = []
for e in edges:
    p = parse_path(e.get('path'))
    if not p:
        continue
    pts = [bez(p, i / 40) for i in range(41)]
    color = (120, 130, 145, 200)
    if 'option:' in str(e.get('field', '')):
        color = (90, 160, 220, 220)
    if str(e.get('field', '')).startswith('tier:'):
        color = (235, 170, 60, 230)
    if e.get('fallthrough'):
        color = (110, 115, 125, 190)
    d.line([(x * scale + 10, y * scale + 10) for x, y in pts], fill=color, width=max(1, int(2 * scale)))
    # 穿卡检测
    for x, y in pts[1:-1]:
        for it in items:
            if it in (items[e['fromIndex']], items[e['toIndex']] if e.get('toIndex', -1) >= 0 else None):
                continue
            if it['x'] + 3 < x < it['x'] + it['w'] - 3 and it['y'] + 3 < y < it['y'] + it['h'] - 3:
                cross_pts.append((x, y))
# 穿卡点标红
for x, y in cross_pts:
    d.ellipse([x*scale+10-3, y*scale+10-3, x*scale+10+3, y*scale+10+3], fill=(255, 70, 70, 240))

# 卡片
for it in items:
    b = box(it)
    node = it.get('node') or {}
    fill = (38, 43, 52, 255)
    outline = (120, 130, 150, 255)
    if node.get('isEnd'):
        fill, outline = (70, 32, 36, 255), (230, 120, 120, 255)
    if node.get('check'):
        fill, outline = (74, 56, 30, 255), (235, 170, 60, 255)
    if (node.get('options') or []):
        fill, outline = (30, 48, 66, 255), (90, 160, 220, 255)
    if it.get('orphan'):
        outline = (200, 120, 200, 255)
    d.rectangle(b, fill=fill, outline=outline, width=2)
    label = '#' + str(it.get('nodeID')) + '  ' + str((node.get('characterName') or ''))[:8]
    d.text((b[0] + 4, b[1] + 3), label, fill=(235, 238, 245, 255), font=font)
    txt = str(node.get('text') or '')[:26]
    d.text((b[0] + 4, b[1] + 3 + 12 * max(1, int(11 * scale))), txt, fill=(180, 188, 200, 255), font=font_small)

# 标签（96x20 中心框）
for e in edges:
    lx, ly = e.get('labelX'), e.get('labelY')
    if lx is None:
        continue
    bx = (lx - 48) * scale + 10
    by = (ly - 10) * scale + 10
    bw, bh = 96 * scale, 20 * scale
    d.rectangle([bx, by, bx + bw, by + bh], outline=(200, 140, 220, 180), width=1)
    d.text((bx + 2, by + 1), str(e.get('label') or '')[:8], fill=(210, 190, 240, 220), font=font_small)

img.save(out)
print('saved', out, img.size, 'edge-through-node points:', len(cross_pts))
