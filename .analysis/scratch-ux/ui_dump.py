# Focused dump of gameplay.unity UI subtrees (Canvas, drawCardOverlay) for UX audit.
# Read-only. Usage: python ui_dump.py > ui_dump.txt
import re, sys, io
sys.stdout = io.TextIOWrapper(sys.stdout.buffer, encoding='utf-8')

SCENE = r"D:\Projects\dungeon-tower\Assets\Scenes\gameplay.unity"

docs = []
cur = None
buf = []
with open(SCENE, 'r', encoding='utf-8', errors='replace') as f:
    for line in f:
        m = re.match(r'^--- !u!(\d+) &(-?\d+)', line)
        if m:
            if cur is not None:
                docs.append((cur[0], cur[1], ''.join(buf)))
            cur = (int(m.group(1)), int(m.group(2)))
            buf = []
        else:
            if cur is not None:
                buf.append(line)
if cur is not None:
    docs.append((cur[0], cur[1], ''.join(buf)))

by_id = {fid: (cls, body) for cls, fid, body in docs}

def field(body, name):
    m = re.search(r'^\s*' + re.escape(name) + r':\s*(.*)$', body, re.M)
    return m.group(1).strip() if m else None

def vec(body, name):
    m = re.search(r'^\s*' + re.escape(name) + r':\s*\{x:\s*([-\d.eE]+),\s*y:\s*([-\d.eE]+)', body, re.M)
    return (round(float(m.group(1)), 2), round(float(m.group(2)), 2)) if m else None

def vec3(body, name):
    m = re.search(r'^\s*' + re.escape(name) + r':\s*\{x:\s*([-\d.eE]+),\s*y:\s*([-\d.eE]+),\s*z:\s*([-\d.eE]+)', body, re.M)
    return tuple(round(float(m.group(i)), 2) for i in range(1, 4)) if m else None

def color(body, name):
    m = re.search(r'^\s*' + re.escape(name) + r':\s*\{r:\s*([-\d.eE]+),\s*g:\s*([-\d.eE]+),\s*b:\s*([-\d.eE]+),\s*a:\s*([-\d.eE]+)', body, re.M)
    return tuple(round(float(m.group(i)), 2) for i in range(1, 5)) if m else None

KINDS = {1: 'GameObject', 4: 'Transform', 224: 'RectTransform', 223: 'Canvas',
         222: 'CanvasRenderer', 114: 'MonoBehaviour', 115: 'MonoScript',
         33: 'MeshRenderer', 212: 'SpriteRenderer', 20: 'Camera', 81: 'AudioListener',
         225: 'CanvasGroup', 226: 'CanvasScaler', 247: 'ScrollRect'}

script_name = {}
for cls, fid, body in docs:
    if cls == 115:
        m = re.search(r'm_ClassName:\s*(\S+)', body)
        if m:
            script_name[fid] = m.group(1)
comp_kind = {}
for cls, fid, body in docs:
    if cls in (114, 115):
        continue
    comp_kind[fid] = KINDS.get(cls, str(cls))
for cls, fid, body in docs:
    if cls != 114:
        continue
    m = re.search(r'm_EditorClassIdentifier:\s*(\S+)', body)
    if m:
        comp_kind[fid] = m.group(1).split('::')[-1].split('.')[-1]
    else:
        m = re.search(r'm_Script:\s*\{fileID:\s*(-?\d+)', body)
        if m and int(m.group(1)) in script_name:
            comp_kind[fid] = script_name[int(m.group(1))]

gobs = {}
for cls, fid, body in docs:
    if cls != 1:
        continue
    comps = [int(c) for c in re.findall(r'component:\s*\{fileID:\s*(-?\d+)\}', body)]
    gobs[fid] = {'name': field(body, 'm_Name'), 'active': field(body, 'm_IsActive'), 'comps': comps}

trans = {}
for cls, fid, body in docs:
    if cls not in (4, 224):
        continue
    m = re.search(r'm_GameObject:\s*\{fileID:\s*(-?\d+)\}', body)
    go = int(m.group(1)) if m else None
    m = re.search(r'm_Father:\s*\{fileID:\s*(-?\d+)\}', body)
    father = int(m.group(1)) if m else None
    children = [int(x) for x in re.findall(r'-\s*\{fileID:\s*(-?\d+)\}', body)]
    trans[fid] = {'go': go, 'father': father, 'children': children,
                  'anchorMin': vec(body, 'm_AnchorMin'), 'anchorMax': vec(body, 'm_AnchorMax'),
                  'anchored': vec(body, 'm_AnchoredPosition'), 'size': vec(body, 'm_SizeDelta'),
                  'pivot': vec(body, 'm_Pivot'), 'scale': vec3(body, 'm_LocalScale'),
                  'rot': vec3(body, 'm_LocalEulerAnglesHint'), 'body': body}

def tmp_text_decode(t):
    if t is None:
        return t
    t = t.strip()
    if t.startswith('"') and t.endswith('"'):
        t = t[1:-1]
    if '\\u' in t:
        try:
            t = t.encode('utf-8').decode('unicode_escape')
            t = t.encode('latin-1', 'ignore').decode('utf-8', 'ignore') or t
        except Exception:
            pass
    t = t.replace('\\n', ' / ')
    return t

lines = []
def describe(tfid):
    t = trans[tfid]
    go = gobs.get(t['go']) or {}
    name = go.get('name') or '<no-go>'
    active = go.get('active') or '?'
    parts = []
    if t['anchorMin'] is not None:
        parts.append('a=%s..%s' % (t['anchorMin'], t['anchorMax']))
    if t['size'] is not None:
        parts.append('size=%s' % (t['size'],))
    if t['anchored'] is not None:
        parts.append('pos=%s' % (t['anchored'],))
    if t['pivot'] and t['pivot'] != (0.5, 0.5):
        parts.append('pivot=%s' % (t['pivot'],))
    if t['scale'] and t['scale'] != (1.0, 1.0, 1.0):
        parts.append('scale=%s' % (t['scale'],))
    if t['rot'] and t['rot'] != (0.0, 0.0, 0.0):
        parts.append('rot=%s' % (t['rot'],))
    return name, active, ' '.join(parts)

def walk(tfid, depth):
    name, active, rect = describe(tfid)
    t = trans[tfid]
    go = gobs.get(t['go']) or {}
    lines.append('%s%s [act=%s] %s' % ('  ' * depth, name, active, rect))
    for c in go.get('comps', []):
        k = comp_kind.get(c)
        body = by_id[c][1] if c in by_id else ''
        if k in ('TextMeshProUGUI', 'TMP_Text'):
            txt = tmp_text_decode(field(body, 'm_text'))
            lines.append('%s  TMP size=%s color=%s h=%s v=%s wrap=%s overflow=%s auto=%s text=%r' % (
                '  ' * depth, field(body, 'm_fontSize'), color(body, 'm_fontColor'),
                field(body, 'm_HorizontalAlignment'), field(body, 'm_VerticalAlignment'),
                field(body, 'm_enableWordWrapping'), field(body, 'm_overflowMode'),
                field(body, 'm_enableAutoSizing'), (txt or '')[:300]))
        elif k == 'Image':
            lines.append('%s  IMG color=%s raycast=%s type=%s fill=%s sprite=%s' % (
                '  ' * depth, color(body, 'm_Color'), field(body, 'm_RaycastTarget'),
                field(body, 'm_Type'), field(body, 'm_FillAmount'), field(body, 'm_Sprite')))
        elif k == 'CanvasScaler':
            lines.append('%s  SCALER mode=%s ref=%s matMode=%s wh=%s factor=%s' % (
                '  ' * depth, field(body, 'm_UiScaleMode'), field(body, 'm_ReferenceResolution'),
                field(body, 'm_ScreenMatchMode'), field(body, 'm_MatchWidthOrHeight'),
                field(body, 'm_ScaleFactor')))
        elif k == 'Canvas':
            lines.append('%s  CANVAS render=%s sort=%s pixelPerfect=%s' % (
                '  ' * depth, field(body, 'm_RenderMode'), field(body, 'm_SortingOrder'),
                field(body, 'm_PixelPerfect')))
        elif k in ('CanvasGroup', 'Mask', 'RectMask2D', 'ScrollRect', 'GraphicRaycaster', 'Button', 'AudioSource'):
            if k == 'CanvasGroup':
                lines.append('%s  CANVASGROUP alpha=%s interact=%s blocks=%s' % (
                    '  ' * depth, field(body, 'm_Alpha'), field(body, 'm_Interactable'),
                    field(body, 'm_BlocksRaycasts')))
            else:
                lines.append('%s  %s' % ('  ' * depth, k))
        elif k and k not in ('RectTransform', 'Transform', 'CanvasRenderer', 'GameObject', 'MonoBehaviour'):
            lines.append('%s  %s' % ('  ' * depth, k))
    for ch in t['children']:
        walk(ch, depth + 1)

# find roots whose GameObject is named Canvas / drawCardOverlay
want = set()
for tfid, t in trans.items():
    go = gobs.get(t['go']) or {}
    if go.get('name') in ('Canvas', 'drawCardOverlay') and t['father'] in (None, 0):
        want.add(tfid)
lines.append('=== UI ROOTS ===')
for tfid in want:
    walk(tfid, 0)
    lines.append('')

with open(r"D:\Projects\dungeon-tower\.analysis\scratch-ux\ui_dump.txt", "w", encoding="utf-8") as out:
    out.write('\n'.join(lines))
print('wrote %d lines' % len(lines))
