# Parse gameplay.unity YAML into a hierarchy dump for UI/UX audit.
# Read-only; no Unity API. Usage: python scene_dump.py > out.txt
import re, sys, io
sys.stdout = io.TextIOWrapper(sys.stdout.buffer, encoding='utf-8')

SCENE = r"D:\Projects\dungeon-tower\Assets\Scenes\gameplay.unity"

docs = []  # (class_num, file_id, body_text)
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

by_id = {}
for cls, fid, body in docs:
    by_id[fid] = (cls, body)

# kind name by class id
KINDS = {
    1: 'GameObject', 4: 'Transform', 224: 'RectTransform', 223: 'Canvas',
    222: 'CanvasRenderer', 114: 'MonoBehaviour', 115: 'MonoScript',
    33: 'MeshRenderer', 23: 'MeshRenderer2', 212: 'SpriteRenderer',
    20: 'Camera', 81: 'AudioListener', 225: 'CanvasGroup',
    226: 'CanvasScaler', 114: 'MonoBehaviour',
}

def field(body, name):
    m = re.search(r'^\s*' + re.escape(name) + r':\s*(.*)$', body, re.M)
    return m.group(1).strip() if m else None

def vec(body, name):
    m = re.search(r'^\s*' + re.escape(name) + r':\s*\{x:\s*([-\d.eE]+),\s*y:\s*([-\d.eE]+)', body, re.M)
    if m:
        return (float(m.group(1)), float(m.group(2)))
    return None

def vec3(body, name):
    m = re.search(r'^\s*' + re.escape(name) + r':\s*\{x:\s*([-\d.eE]+),\s*y:\s*([-\d.eE]+),\s*z:\s*([-\d.eE]+)', body, re.M)
    if m:
        return (float(m.group(1)), float(m.group(2)), float(m.group(3)))
    return None

def color(body, name):
    m = re.search(r'^\s*' + re.escape(name) + r':\s*\{r:\s*([-\d.eE]+),\s*g:\s*([-\d.eE]+),\s*b:\s*([-\d.eE]+),\s*a:\s*([-\d.eE]+)', body, re.M)
    if m:
        return tuple(round(float(m.group(i)), 3) for i in range(1, 5))
    return None

# ---- GameObjects ----
gobs = {}
for cls, fid, body in docs:
    if cls != 1:
        continue
    name = field(body, 'm_Name')
    active = field(body, 'm_IsActive')
    comps = re.findall(r'component:\s*\{fileID:\s*(-?\d+)\}', body)
    gobs[fid] = {'name': name, 'active': active, 'comps': [int(c) for c in comps]}

mono_meta = {}
scripts = {}
for cls, fid, body in docs:
    if cls == 114:  # MonoBehaviour
        clsname = None
        m = re.search(r'm_EditorClassIdentifier:\s*([^\s]+)', body)
        if m:
            clsname = m.group(1)
        scripts[fid] = clsname
    if cls == 115:
        m = re.search(r'm_ClassName:\s*(\S+)', body)
        scripts[fid] = m.group(1) if m else None

comp_kind = {}
for cls, fid, body in docs:
    if cls in (114, 115):
        continue
    comp_kind[fid] = KINDS.get(cls, str(cls))
# MonoBehaviour -> script class name
for fid, clsname in scripts.items():
    if clsname:
        # UnityEngine.UI::UnityEngine.UI.CanvasScaler -> CanvasScaler
        comp_kind[fid] = clsname.split('::')[-1].split('.')[-1]

# ---- Transforms ----
trans = {}
for cls, fid, body in docs:
    if cls not in (4, 224):
        continue
    go = None
    m = re.search(r'm_GameObject:\s*\{fileID:\s*(-?\d+)\}', body)
    if m: go = int(m.group(1))
    father = None
    m = re.search(r'm_Father:\s*\{fileID:\s*(-?\d+)\}', body)
    if m: father = int(m.group(1))
    children = [int(x) for x in re.findall(r'-\s*\{fileID:\s*(-?\d+)\}', body)]
    d = {'cls': cls, 'go': go, 'father': father, 'children': children,
         'pos': vec3(body, 'm_LocalPosition'), 'scale': vec3(body, 'm_LocalScale'),
         'rot': vec3(body, 'm_LocalEulerAnglesHint'),
         'anchorMin': vec(body, 'm_AnchorMin'), 'anchorMax': vec(body, 'm_AnchorMax'),
         'anchored': vec(body, 'm_AnchoredPosition'), 'size': vec(body, 'm_SizeDelta'),
         'pivot': vec(body, 'm_Pivot'), 'body': body}
    trans[fid] = d

# map go -> transform fid
go2trans = {}
for tfid, t in trans.items():
    if t['go'] is not None:
        go2trans[t['go']] = tfid

# ---- special components ----
def find_comp_of_type(go_fid, kind):
    go = gobs.get(go_fid)
    if not go: return None
    for c in go['comps']:
        if comp_kind.get(c) == kind:
            return c
    return None

def tmp_detail(cid):
    body = by_id[cid][1]
    txt = field(body, 'm_text')
    if txt is not None:
        txt = txt.replace('\\n', ' / ')
        txt = txt.encode().decode('unicode_escape') if '\\u' in txt else txt
    return {
        'text': txt,
        'size': field(body, 'm_fontSize'),
        'sizeBase': field(body, 'm_fontSizeBase'),
        'color': color(body, 'm_fontColor'),
        'align': field(body, 'm_HorizontalAlignment') + '/' + str(field(body, 'm_VerticalAlignment')),
        'overflow': field(body, 'm_overflowMode'),
        'wrap': field(body, 'm_enableWordWrapping'),
        'font': field(body, 'm_fontAsset'),
        'autoSize': field(body, 'm_enableAutoSizing'),
        'raycast': field(body, 'm_RaycastTarget'),
    }

def image_detail(cid):
    body = by_id[cid][1]
    return {'color': color(body, 'm_Color'), 'raycast': field(body, 'm_RaycastTarget'),
            'type': field(body, 'm_Type'), 'preserve': field(body, 'm_PreserveAspect'),
            'sprite': field(body, 'm_Sprite'), 'fillAmount': field(body, 'm_FillAmount')}

def canvas_detail(cid):
    body = by_id[cid][1]
    return {'renderMode': field(body, 'm_RenderMode'), 'sortOrder': field(body, 'm_SortingOrder'),
            'planeDistance': field(body, 'm_PlaneDistance'), 'pixelPerfect': field(body, 'm_PixelPerfect')}

def canvas_scaler(cid):
    body = by_id[cid][1]
    return {'uiScaleMode': field(body, 'm_UiScaleMode'),
            'ref': field(body, 'm_ReferenceResolution'),
            'match': field(body, 'm_ScreenMatchMode'),
            'matchWH': field(body, 'm_MatchWidthOrHeight'),
            'scaleFactor': field(body, 'm_ScaleFactor')}

def canvas_group(cid):
    body = by_id[cid][1]
    return {'alpha': field(body, 'm_Alpha'), 'interactable': field(body, 'm_Interactable'),
            'blocks': field(body, 'm_BlocksRaycasts')}

def rect_summary(tfid):
    t = trans[tfid]
    parts = []
    parts.append('size=%s' % (t['size'],))
    parts.append('anch=%s..%s' % (t['anchorMin'], t['anchorMax']))
    parts.append('pos=%s' % (t['anchored'],))
    if t['pivot'] and t['pivot'] != (0.5, 0.5):
        parts.append('pivot=%s' % (t['pivot'],))
    if t['scale'] and t['scale'] != (1.0, 1.0, 1.0):
        parts.append('scale=%s' % (t['scale'],))
    if t['rot'] and t['rot'] != (0.0, 0.0, 0.0):
        parts.append('rot=%s' % (t['rot'],))
    return ' '.join(parts)

lines = []
def walk(tfid, depth, parent_go_name):
    t = trans[tfid]
    go = gobs.get(t['go'])
    name = go['name'] if go else '<no-go>'
    active = go['active'] if go else '?'
    pads = '  ' * depth
    extra = []
    if go:
        for c in go['comps']:
            k = comp_kind.get(c)
            if k in ('RectTransform', 'Transform', 'CanvasRenderer', 'GameObject'):
                continue
            if k is None:
                continue
            if k == 'TextMeshProUGUI' or k == 'TMP_Text':
                d = tmp_detail(c)
                extra.append('TMP[size=%s color=%s align=%s alignV=%s wrap=%s overflow=%s auto=%s] text=%r' % (
                    d['size'], d['color'], d['align'], field(by_id[c][1], 'm_VerticalAlignment'),
                    d['wrap'], d['overflow'], d['autoSize'], (d['text'] or '')[:80]))
            elif k == 'Image':
                d = image_detail(c)
                extra.append('Image[color=%s raycast=%s type=%s fill=%s sprite=%s]' % (
                    d['color'], d['raycast'], d['type'], d['fillAmount'], d['sprite']))
            elif k == 'Canvas':
                d = canvas_detail(c)
                extra.append('Canvas[%s sort=%s]' % (d['renderMode'], d['sortOrder']))
            elif k == 'CanvasScaler':
                d = canvas_scaler(c)
                extra.append('CanvasScaler[mode=%s ref=%s matchMode=%s wh=%s]' % (d['uiScaleMode'], d['ref'], d['match'], d['matchWH']))
            elif k == 'CanvasGroup':
                d = canvas_group(c)
                extra.append('CanvasGroup[alpha=%s int=%s blocks=%s]' % (d['alpha'], d['interactable'], d['blocks']))
            elif k in ('Button',):
                extra.append('Button')
            elif k in ('GraphicRaycaster',):
                extra.append('GraphicRaycaster')
            elif k in ('AudioSource',):
                extra.append('AudioSource')
            elif k in ('ScrollRect',):
                extra.append('ScrollRect')
            elif k in ('Mask', 'RectMask2D'):
                extra.append(k)
            elif k in KINDS.values():
                extra.append(k)
            else:
                extra.append('Script:%s' % k)
    lines.append('%s%s [active=%s] %s' % (pads, name, active, rect_summary(tfid)))
    if extra:
        for e in extra:
            lines.append('%s  - %s' % (pads, e))
    for ch in t['children']:
        walk(ch, depth + 1, name)

roots = [fid for fid, t in trans.items() if t['father'] is None or t['father'] == 0]
for r in roots:
    walk(r, 0, '')

# stats
print('=== TRANSFORM ROOTS: %d ===' % len(roots))
for r in roots:
    print('root tfid=%s go=%s' % (r, gobs.get(trans[r]['go'], {}).get('name')))
print()
print('=== HIERARCHY ===')
print('\n'.join(lines))
print()
print('=== TMP FONT SIZE DISTRIBUTION ===')
sizes = {}
for cls, fid, body in docs:
    if cls != 114:
        continue
    if comp_kind.get(fid) in ('TextMeshProUGUI', 'TMP_Text'):
        s = field(body, 'm_fontSize')
        sizes[s] = sizes.get(s, 0) + 1
print(sorted(sizes.items(), key=lambda x: float(x[0] or 0)))
print()
print('=== TMP COLOR DISTRIBUTION ===')
cols = {}
for cls, fid, body in docs:
    if cls != 114:
        continue
    if comp_kind.get(fid) in ('TextMeshProUGUI', 'TMP_Text'):
        c = color(body, 'm_fontColor')
        cols[c] = cols.get(c, 0) + 1
print(sorted(cols.items(), key=lambda x: -x[1]))
print()
print('=== ALL TEXT CONTENTS ===')
for cls, fid, body in docs:
    if cls != 114:
        continue
    if comp_kind.get(fid) in ('TextMeshProUGUI', 'TMP_Text'):
        txt = field(body, 'm_text')
        if txt:
            try:
                txt = txt.encode().decode('unicode_escape')
            except Exception:
                pass
            print('  %s' % txt.replace('\n', ' / ')[:160])
