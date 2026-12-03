# -*- coding: utf-8 -*-
"""审计辅助：按数组顺序打印剧情结构 + flag 生命周期静态分析。只读。"""
import json, os, glob, re

ROOT = r'D:\Projects\dungeon-tower'

def load(fn):
    return json.load(open(os.path.join(ROOT, 'Assets/Scripts/StoryEngine', fn), encoding='utf-8'))

files = ['intro1.json', 'intro2.json', 'hotel.json', 'room.json', 'town.json', 'sampleStory.json']
for fn in files:
    d = load(fn)
    print('\n' + '=' * 30, fn, 'storyID=', d.get('storyID'), 'nodes=', len(d['nodes']))
    for n in d['nodes']:
        nid = n.get('nodeID')
        exit_ = []
        if n.get('nextNodeID'):
            exit_.append('next=' + str(n['nextNodeID']))
        if n.get('nextStoryID'):
            exit_.append('nextStory=' + str(n['nextStoryID']))
        if n.get('jumpNodeID'):
            exit_.append('jump=' + str(n['jumpNodeID']))
        if n.get('jumpStoryID'):
            exit_.append('jumpStory=' + str(n['jumpStoryID']))
        if n.get('options'):
            exit_.append('opts=' + ';'.join('%s->%s' % (o.get('optionText'), o.get('jumpNodeID')) for o in n['options']))
        if n.get('links'):
            exit_.append('links=' + ';'.join('%s%s->%s' % (l.get('condition', {}).get('left'), l.get('condition', {}).get('op'), l.get('jumpNodeID')) for l in n['links']))
        if n.get('roll'):
            exit_.append('roll=%sD%s:%s' % (n['roll'].get('q'), n['roll'].get('d'), n['roll'].get('ans')))
        if n.get('check'):
            exit_.append('check vs %s [%s/%s/%s/%s/%s]' % (n['check'].get('against'), n['check'].get('critSuccess'), n['check'].get('success'), n['check'].get('hard'), n['check'].get('fail'), n['check'].get('critFail')))
        if n.get('isEnd'):
            exit_.append('isEnd')
        if n.get('drawCard'):
            exit_.append('drawCard q=%s cards=%s' % (n.get('quality'), n.get('drawCards')))
        if n.get('adjust'):
            exit_.append('adjust=' + ','.join('%s%+d' % (a.get('stat'), a.get('value')) if not a.get('equipID') else 'equip:' + a['equipID'] for a in n['adjust']))
        if n.get('adjustConditions'):
            exit_.append('adjustCond=' + json.dumps(n['adjustConditions'], ensure_ascii=False)[:80])
        if n.get('money'):
            exit_.append('money=%+d' % n['money'])
        if n.get('addItem'):
            exit_.append('addItem=' + ','.join((a.get('id') if isinstance(a, dict) else str(a)) + ('' if not isinstance(a, dict) or not a.get('flag') else '[' + str(a.get('flag')) + ']') for a in n['addItem'])[:120])
        if n.get('setFlags'):
            exit_.append('set=' + ','.join(n['setFlags']))
        if n.get('clearFlags'):
            exit_.append('clear=' + ','.join(n['clearFlags']))
        if n.get('npcAdjust'):
            exit_.append('npc=' + json.dumps(n['npcAdjust'], ensure_ascii=False)[:100])
        if n.get('textRules'):
            exit_.append('textRules=%d' % len(n['textRules']))
        if n.get('isMask'):
            exit_.append('mask')
        txt = (n.get('text') or '').replace('\n', ' ')[:46]
        print('  [%s] %-6s %-110s | %s' % ('N' if not n.get('isMask') else 'M', nid, ' '.join(exit_)[:110], txt))

# flag 生命周期
print('\n' + '=' * 30, 'FLAG LIFECYCLE')
flags_def = json.load(open(os.path.join(ROOT, 'Assets/Scripts/StoryEngine/flagLibrary.json'), encoding='utf-8'))
print('defined:', [f.get('flagID') for f in flags_def['flags']])
set_flags, read_flags = {}, {}
for fn in files:
    d = load(fn)
    for n in d['nodes']:
        for k in ('setFlags',):
            for f in n.get(k) or []:
                set_flags.setdefault(f, []).append('%s:%s' % (fn, n.get('nodeID')))
        for f in n.get('clearFlags') or []:
            set_flags.setdefault('clear:' + f, []).append('%s:%s' % (fn, n.get('nodeID')))
        blobs = [json.dumps(n.get('links'), ensure_ascii=False), json.dumps(n.get('textRules'), ensure_ascii=False),
                 json.dumps(n.get('adjustConditions'), ensure_ascii=False), json.dumps(n.get('addItem'), ensure_ascii=False),
                 n.get('text') or '']
        for b in blobs:
            for m in re.findall(r'flag\.([A-Za-z0-9_]+)', b):
                read_flags.setdefault(m, []).append('%s:%s' % (fn, n.get('nodeID')))
print('\nsetFlags:', json.dumps(set_flags, ensure_ascii=False, indent=1))
print('\nread flag.* :', json.dumps(read_flags, ensure_ascii=False, indent=1))
allf = {f.get('flagID') for f in flags_def['flags']}
used_set = {k.replace('clear:', '') for k in set_flags}
print('\n登记但从未写入:', sorted(allf - used_set))
print('登记但从未读取:', sorted(allf - set(read_flags)))
print('写入但未登记:', sorted(used_set - allf))
print('读取但未登记:', sorted(set(read_flags) - allf))
