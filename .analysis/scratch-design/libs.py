# -*- coding: utf-8 -*-
"""审计辅助：装备库/物品库/剧情引用交叉核对。只读游戏数据。"""
import json, os, re, glob

ROOT = r'D:\Projects\dungeon-tower'

def L(p):
    return json.load(open(os.path.join(ROOT, p), encoding='utf-8'))

def stories():
    out = {}
    for f in glob.glob(os.path.join(ROOT, 'Assets/Scripts/StoryEngine/*.json')):
        base = os.path.basename(f)
        if base in ('flagLibrary.json', 'sampleIndex.json') or base.startswith('corpus'):
            continue
        d = json.load(open(f, encoding='utf-8'))
        if isinstance(d, dict) and isinstance(d.get('nodes'), list):
            out[base] = d
    return out

eq = L('Assets/Scripts/fightEngine/equipLibrary.json')
print('SLOTS:', [(s['slotID'], s['slotName']) for s in eq['slots']])
print('\nEFFECTS (%d):' % len(eq['effects']))
for e in eq['effects']:
    print('  ', e)
print('\nEQUIPS (%d):' % len(eq['equips']))
for e in eq['equips']:
    mods = ';'.join('%s:%s:%s' % (m['stat'], m['mode'], m['value']) for m in e.get('mods', []))
    eff = ';'.join('%s:%s' % (x.get('effectID'), x.get('value')) for x in e.get('effects', []))
    print('  %-26s | %-10s | slot=%-18s prop=%-8s | mods=[%s] | eff=[%s] | %s'
          % (e['equipID'], e['equipName'], e['slot'], e.get('prop'), mods, eff, e.get('desc', '')[:20]))

si = L('Assets/Scripts/PackageEngine/sampleItems.json')
print('\nITEM INDEX (%d):' % len(si['index']))
for it in si['index']:
    print('  ', it)
print('\nITEM DETAILS (%d):' % len(si['items']))
for it in si['items']:
    print('  ', json.dumps(it, ensure_ascii=False)[:200])

eqids = {e['equipID'] for e in eq['equips']}
si_equip = {it.get('itemID') for it in si['index'] if it.get('type') == 'Equipment'}
si_all = {it.get('itemID') for it in si['index']}
print('\n== 引用核对 ==')
st = stories()
used_equip = {}   # id -> [story:node]
used_item = {}
for fn, d in st.items():
    for n in d['nodes']:
        nid = n.get('nodeID')
        for a in n.get('adjust') or []:
            if a.get('equipID'):
                used_equip.setdefault(a['equipID'], []).append('%s:%s' % (d.get('storyID', fn), nid))
        for a in n.get('addItem') or []:
            if isinstance(a, dict) and a.get('id'):
                used_item.setdefault(a['id'], []).append('%s:%s' % (d.get('storyID', fn), nid))
    # textRules 里的 equipID 也统计
print('story adjust.equipID (%d):' % len(used_equip))
for k, v in sorted(used_equip.items()):
    flag = '' if k in eqids else '  <== 不在 equipLibrary'
    print('  %-28s %s%s' % (k, ','.join(v[:4]), flag))
print('\nstory addItem ids (%d):' % len(used_item))
for k, v in sorted(used_item.items()):
    flags = []
    if k not in eqids:
        flags.append('不在equipLibrary')
    if k not in si_all:
        flags.append('不在sampleItems')
    print('  %-26s %s %s' % (k, ','.join(v[:4]), (' <== ' + '/'.join(flags)) if flags else ''))
print('\nequipLibrary 未被剧情引用的装备:')
print('  ', sorted(eqids - set(used_equip) - set(used_item)))
print('\nsampleItems 未被剧情引用的条目:')
print('  ', sorted(si_all - set(used_item) - set(used_equip)))
