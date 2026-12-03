# -*- coding: utf-8 -*-
"""修正版可达性：数组顺读边用索引标记 ('#idx', idx)，不用 nodeID 查找。"""
import json, os, glob
from collections import Counter, defaultdict

SE = r'D:\Projects\dungeon-tower\Assets\Scripts\StoryEngine'

stories = {}
for b in sorted(os.listdir(SE)):
    if not b.endswith('.json'):
        continue
    p = os.path.join(SE, b)
    try:
        d = json.load(open(p, encoding='utf-8'))
    except Exception:
        continue
    if isinstance(d, dict) and isinstance(d.get('nodes'), list) and d.get('storyID'):
        stories.setdefault(d['storyID'], (b, d))   # 与引擎一致：排序后先出现者胜

print('storyID -> file:', {k: v[0] for k, v in stories.items()})

def node_idx(story, nid):
    for i, n in enumerate(story['nodes']):
        if n.get('nodeID') == nid:
            return i
    return None

def parse_target(sid, text):
    """返回 (storyID, index) 或 None"""
    if not isinstance(text, str) or not text.strip():
        return None
    t = text.strip()
    if ':' in t:
        s, n = t.split(':', 1)
        s = s.strip()
        try:
            n = int(n)
        except ValueError:
            return None
        if s not in stories:
            return None
        i = node_idx(stories[s][1], n)
        return (s, i) if i is not None else None
    t2 = t.lstrip('#')
    if t2.isdigit():
        i = node_idx(stories[sid][1], int(t2))
        return (sid, i) if i is not None else None
    if t2 in stories:
        return (t2, node_idx(stories[t2][1], stories[t2][1]['nodes'][0].get('nodeID')) or 0)
    return None

def edges(sid, idx):
    nodes = stories[sid][1]['nodes']
    n = nodes[idx]
    def nxt_by_idx(i):
        return (sid, i) if i < len(nodes) else None
    if n.get('jumpNodeID') or n.get('jumpStoryID'):
        t = parse_target(sid, n.get('jumpNodeID') or n.get('jumpStoryID'))
        return [t] if t else []
    if n.get('drawCard'):
        if n.get('isEnd'):
            return []
        t = parse_target(sid, n.get('nextNodeID') or n.get('nextStoryID'))
        return [t] if t else [nxt_by_idx(idx + 1)]
    if n.get('options'):
        out = []
        for o in n['options']:
            t = parse_target(sid, o.get('jumpNodeID') or o.get('jumpStoryID'))
            if t:
                out.append(t)
        return out
    if n.get('check') and n['check'].get('against'):
        if not (n.get('roll') and n['roll'].get('ans')):
            return [nxt_by_idx(idx + 1)]
        out, empty = [], False
        for k in ('critSuccess', 'success', 'hard', 'fail', 'critFail'):
            t = parse_target(sid, n['check'].get(k))
            if t:
                out.append(t)
            else:
                empty = True
        if empty:
            out.append(nxt_by_idx(idx + 1))
        return [t for t in out if t]
    if n.get('isEnd'):
        return []
    if n.get('links'):
        out = []
        for l in n['links']:
            t = parse_target(sid, l.get('jumpNodeID') or l.get('jumpStoryID'))
            if t:
                out.append(t)
        return out
    t = parse_target(sid, n.get('nextNodeID') or n.get('nextStoryID'))
    return [t] if t else [nxt_by_idx(idx + 1)]

start = ('intro', 0)
reach, stack = set(), [start]
while stack:
    cur = stack.pop()
    if cur is None or cur in reach:
        continue
    reach.add(cur)
    for t in edges(*cur):
        if t and t not in reach:
            stack.append(t)

print('\n可达节点:')
for sid, (b, story) in sorted(stories.items()):
    got = sorted(i for (s, i) in reach if s == sid)
    print('  %-8s %-16s %2d/%-2d %s' % (sid, b, len(got), len(story['nodes']),
                                       [story['nodes'][i].get('nodeID') for i in got]))
print('\n不可达文件:', [b for sid, (b, _s) in stories.items() if not any(s == sid for (s, _i) in reach)])

# 可达节点上的机制统计 + 累积资源/金钱/SD 极值（不按选项分支求，只统计节点增量总和区间）
print('\n可达节点上的机制:')
cnt = Counter()
detail = defaultdict(list)
for sid, idx in sorted(reach):
    n = stories[sid][1]['nodes'][idx]
    for k in ('options', 'check', 'links', 'drawCard', 'adjust', 'money', 'addItem', 'npcAdjust', 'textRules'):
        if n.get(k):
            cnt[k] += 1
            detail[k].append('%s:%s' % (sid, n.get('nodeID')))
print(' ', dict(cnt))
for k in ('check', 'money', 'addItem', 'npcAdjust'):
    print('   %-9s %s' % (k, ','.join(detail.get(k, []))))

# 可达内容里的 adjust/money 明细
print('\n可达内容数值事件:')
for sid, idx in sorted(reach):
    n = stories[sid][1]['nodes'][idx]
    for a in n.get('adjust') or []:
        fields = {k: a[k] for k in a if k not in ('equipID', 'stat', 'addValue', 'mode')}
        print('  adjust %s:%s stat=%s add=%s equip=%s extra=%s' % (sid, n.get('nodeID'), a.get('stat'), a.get('addValue'), a.get('equipID'), fields))
    if n.get('money'):
        print('  money  %s:%s %+d' % (sid, n.get('nodeID'), n['money']))

# 判定概率再算一遍（可达的判定集合）
print('\n可达判定节点:')
for sid, idx in sorted(reach):
    n = stories[sid][1]['nodes'][idx]
    if n.get('check'):
        print('  %s:%s against=%s roll=%s' % (sid, n.get('nodeID'), n['check'].get('against'),
                                               {k: v for k, v in (n.get('roll') or {}).items() if k != 'ans'}))
