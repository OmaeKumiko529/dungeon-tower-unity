# -*- coding: utf-8 -*-
"""审计辅助：判定概率分布 / 默认装备加成 / 可达性 / 数值使用率。只读。"""
import json, os, glob, re, itertools
from collections import Counter, defaultdict

ROOT = r'D:\Projects\dungeon-tower'
SE = os.path.join(ROOT, 'Assets/Scripts/StoryEngine')

def load_json(p):
    return json.load(open(p, encoding='utf-8'))

# ---------- 1) 判定概率 ----------
print('=' * 30, '5 档判定概率（当前值作为 against）')
def dice_dist(q, d):
    c = Counter({0: 1})
    for _ in range(q):
        nc = Counter()
        for s, n in c.items():
            for f in range(1, d + 1):
                nc[s + f] += n
        c = nc
    total = float(sum(c.values()))
    return {k: v / total for k, v in c.items()}

TIERS = [('critSuccess', 0.30), ('success', 0.45), ('hard', 0.65), ('fail', 0.85)]

def tier_probs(q, d, against):
    dist = dice_dist(q, d)
    p = defaultdict(float)
    for roll, pr in dist.items():
        ratio = roll / against
        name = 'critFail'
        for t, th in TIERS:
            if ratio <= th:
                name = t
                break
        p[name] += pr
    return p

checks = [
    ('intro2:2  瘦高男人  HP=20', 2, 10, 20),
    ('intro2:15 瘦高男人  Will=10', 2, 10, 10),
    ('intro2:35 巴兹尔    Beauty=1', 2, 4, 1),
    ('hotel:9   魁梧男人  Strength=10', 2, 10, 10),
    ('hotel:14  魁梧男人  Strength=10（roll.ans 为空）', 2, 10, 10),
]
for label, q, d, a in checks:
    p = tier_probs(q, d, a)
    print('%-42s 2D%-2d vs %-2d | ' % (label, d, a) +
          ' '.join('%s=%.1f%%' % (k, p.get(k, 0) * 100) for k in
                   ['critSuccess', 'success', 'hard', 'fail', 'critFail']))
print()
print('2D10 对 against=20 的分布（设计目标）:')
p = tier_probs(2, 10, 20)
print('   ', ' '.join('%s=%.1f%%' % (k, p.get(k, 0) * 100) for k in ['critSuccess', 'success', 'hard', 'fail', 'critFail']))
print('2D10 对 against=30（后期属性若成长到 30）:')
p = tier_probs(2, 10, 30)
print('   ', ' '.join('%s=%.1f%%' % (k, p.get(k, 0) * 100) for k in ['critSuccess', 'success', 'hard', 'fail', 'critFail']))

# ---------- 2) 默认出门装 + 装备加成 ----------
print('\n' + '=' * 30, '默认装备（intro1 node0 自动穿）的数值加成')
eq = load_json(os.path.join(ROOT, 'Assets/Scripts/fightEngine/equipLibrary.json'))
intro1 = load_json(os.path.join(SE, 'intro1.json'))
start_equips = [a['equipID'] for a in intro1['nodes'][0]['adjust'] if a.get('equipID')]
mods_max = defaultdict(int)
mods_cur = defaultdict(int)
by_id = {e['equipID']: e for e in eq['equips']}
for eid in start_equips:
    for m in by_id[eid].get('mods', []):
        (mods_max if m['mode'] == 'max' else mods_cur)[m['stat']] += m['value']
print('起始装备:', start_equips)
print('mode=max 合计:', dict(mods_max))
print('mode=current 合计:', dict(mods_cur))
print('→ 按 playerStats.cs:405-447：max 修正只对 maxBonus=true（HP/MP/SD）生效；current 修正只被 Temptation 特殊分支读取')
print('  静默失效的装备词条:', {s: v for s, v in mods_cur.items() if s != 'Temptation'})
print('  默认 Temptation = initial(1) + current 合计 =', 1 + mods_cur.get('Temptation', 0))
print('  默认 HP.max = 20 +', mods_max.get('HP', 0), '=', 20 + mods_max.get('HP', 0))
print('  默认 MP.max = 20 +', mods_max.get('MP', 0), '=', 20 + mods_max.get('MP', 0))
print('  默认 SD.max = 100 +', mods_max.get('SD', 0), '=', 100 + mods_max.get('SD', 0))
# 全部装备的可达 Temptation 上限
all_cur = defaultdict(int)
for e in eq['equips']:
    for m in e.get('mods', []):
        if m['mode'] == 'current':
            all_cur[m['stat']] += m['value']
print('全部 15 件装备 current 合计:', dict(all_cur), '→ Temptation 上限 100 被 clamp')

# ---------- 3) 可达性（含数组顺读兜底） ----------
print('\n' + '=' * 30, '可达性：从 storyID=intro node0 出发')
stories = {}
for f in glob.glob(os.path.join(SE, '*.json')):
    b = os.path.basename(f)
    if b in ('flagLibrary.json', 'sampleIndex.json') or b.startswith('corpus'):
        continue
    d = load_json(f)
    if isinstance(d, dict) and isinstance(d.get('nodes'), list) and d.get('storyID'):
        stories.setdefault(d['storyID'], d)  # 确定性：按目录扫描顺序，intro1 先于 sampleStory
        # 记录被忽略的同名文件
by_story = {}
for b in sorted(os.listdir(SE)):
    if not b.endswith('.json'):
        continue
    if b in ('flagLibrary.json', 'sampleIndex.json') or b.startswith('corpus'):
        continue
    d = load_json(os.path.join(SE, b))
    if isinstance(d, dict) and isinstance(d.get('nodes'), list) and d.get('storyID'):
        by_story.setdefault(d['storyID'], (b, d))
print('storyID 表:', {k: v[0] for k, v in sorted(by_story.items())})
# 同名 storyID 检测
seen = {}
dup = []
for b in sorted(os.listdir(SE)):
    if not b.endswith('.json'):
        continue
    if b in ('flagLibrary.json', 'sampleIndex.json') or b.startswith('corpus'):
        continue
    d = load_json(os.path.join(SE, b))
    if isinstance(d, dict) and isinstance(d.get('nodes'), list) and d.get('storyID'):
        if d['storyID'] in seen:
            dup.append((d['storyID'], seen[d['storyID']], b))
        seen[d['storyID']] = b
print('重复 storyID（后者被忽略）:', dup)

def node_index(story, nid):
    for i, n in enumerate(story['nodes']):
        if n.get('nodeID') == nid:
            return i
    return None

def target_of(text):
    """返回 (storyID, nodeID) 或 None；'home' 表示首节点"""
    if not isinstance(text, str) or not text.strip():
        return None
    t = text.strip()
    if ':' in t:
        s, n = t.split(':', 1)
        try:
            return (s.strip(), int(n))
        except ValueError:
            return None
    t2 = t.lstrip('#')
    try:
        return (None, int(t2))
    except ValueError:
        return (t2, 0)  # storyID 形式

def edges(story_id, idx):
    story = by_story[story_id][1]
    nodes = story['nodes']
    if idx < 0 or idx >= len(nodes):
        return []
    n = nodes[idx]
    out = []
    # 立即跳转：不显示本节点，直接 continue
    if n.get('jumpNodeID') or n.get('jumpStoryID'):
        t = target_of(n.get('jumpNodeID') or n.get('jumpStoryID'))
        return [(story_id, t)] if t else []
    if n.get('drawCard'):
        if n.get('isEnd'):
            return []
        t = target_of(n.get('nextNodeID') or n.get('nextStoryID'))
        return [(story_id, t)] if t else [(story_id, (None, idx + 1))]
    if n.get('options'):
        res = []
        for o in n['options']:
            t = target_of(o.get('jumpNodeID') or o.get('jumpStoryID'))
            if t:
                res.append((story_id, t))
        return res
    if n.get('check') and n['check'].get('against'):
        roll_ok = bool(n.get('roll') and n['roll'].get('ans'))
        if not roll_ok:
            return [(story_id, (None, idx + 1))] if idx + 1 < len(nodes) else []
        res = []
        empty = False
        for k in ('critSuccess', 'success', 'hard', 'fail', 'critFail'):
            t = target_of(n['check'].get(k))
            if t:
                res.append((story_id, t))
            else:
                empty = True
        if empty and idx + 1 < len(nodes):
            res.append((story_id, (None, idx + 1)))
        return res
    if n.get('isEnd'):
        return []
    if n.get('links'):
        res = []
        for l in n['links']:
            t = target_of(l.get('jumpNodeID') or l.get('jumpStoryID'))
            if t:
                res.append((story_id, t))
        return res  # 全不满足时停机（无数组兜底）
    t = target_of(n.get('nextNodeID') or n.get('nextStoryID'))
    if t:
        return [(story_id, t)]
    if idx + 1 < len(nodes):
        return [(story_id, (None, idx + 1))]
    return []

def resolve(sid, t):
    if t is None:
        return None
    tsid, nid = t
    sid2 = tsid or sid
    if sid2 not in by_story:
        return None
    if nid is None:
        return None
    idx = node_index(by_story[sid2][1], nid) if not isinstance(nid, int) else node_index(by_story[sid2][1], nid)
    if idx is None:
        return None
    return (sid2, idx)

reach = set()
start = resolve('intro', (None, 0))
stack = [start]
while stack:
    cur = stack.pop()
    if cur is None or cur in reach:
        continue
    reach.add(cur)
    for sid, t in edges(*cur):
        nxt = resolve(sid, t)
        if nxt and nxt not in reach:
            stack.append(nxt)

print('\n各文件可达节点（不重复计跳转透明节点）:')
for sid, (b, story) in sorted(by_story.items()):
    total = len(story['nodes'])
    got = sorted(idx for (s, idx) in reach if s == sid)
    ids = sorted(story['nodes'][i].get('nodeID') for i in got)
    print('  %-10s %-18s %2d/%-2d 可达  nodeIDs=%s' % (sid, b, len(got), total, ids))
print('\n完全不可达的剧情文件:')
for sid, (b, story) in sorted(by_story.items()):
    if not any(s == sid for (s, idx) in reach):
        print('  ', b, 'storyID=', sid, '节点数=', len(story['nodes']))

# 可达节点中的机制事件统计
print('\n可达节点中的机制:')
cnt = Counter()
detail = defaultdict(list)
for sid, idx in reach:
    story = by_story[sid][1]
    n = story['nodes'][idx]
    for k in ('options', 'check', 'links', 'drawCard', 'adjust', 'money', 'addItem', 'npcAdjust', 'textRules'):
        v = n.get(k)
        if v:
            cnt[k] += 1
            detail[k].append('%s:%s' % (sid, n.get('nodeID')))
    if n.get('roll'):
        cnt['roll'] += 1
        detail['roll'].append('%s:%s' % (sid, n.get('nodeID')))
print(' ', dict(cnt))
for k in detail:
    print('   %-10s %s' % (k, ','.join(detail[k])))

# ---------- 4) 剧情里实际使用到的数值 ----------
print('\n' + '=' * 30, '数值使用率（全部剧情文件）')
stat_mods = load_json(os.path.join(ROOT, 'Assets/Resources/statTable.json'))['stats']
ids = [s['id'].lower() for s in stat_mods]
used = Counter()
for sid, (b, story) in by_story.items():
    for n in story['nodes']:
        for a in n.get('adjust') or []:
            if a.get('stat'):
                used['adjust:' + a['stat']] += 1
        if n.get('check'):
            used['check:' + str(n['check'].get('against'))] += 1
        for r in n.get('textRules') or []:
            for c in r.get('conditions') or []:
                used['textRule:' + str(c.get('stat'))] += 1
        for l in n.get('links') or []:
            used['link:' + str((l.get('condition') or {}).get('left'))] += 1
        for c in n.get('adjustConditions') or []:
            used['adjustCond:' + str(c.get('left'))] += 1
for b in glob.glob(os.path.join(SE, 'corpus_*.json')):
    pass
for k, v in sorted(used.items()):
    print('  %-28s %d' % (k, v))
all_ids = {s['id'] for s in stat_mods}
hit = set()
for k in used:
    tail = k.split(':', 1)[1]
    for i in all_ids:
        if i.lower() == tail.lower():
            hit.add(i)
print('\nstatTable 中从未在剧情里被读写的数值:', sorted(all_ids - hit))
print('数值被使用数: %d / %d' % (len(hit), len(all_ids)))
