# -*- coding: utf-8 -*-
"""dungeon-tower design audit scratch analysis. Read-only over game JSON."""
import json, os, re, sys, collections, statistics

ROOT = r"D:\Projects\dungeon-tower"
SE = os.path.join(ROOT, "Assets", "Scripts", "StoryEngine")
out = []
def p(*a):
    s = " ".join(str(x) for x in a)
    out.append(s)
    print(s)

files = [f for f in os.listdir(SE) if f.endswith(".json") and f not in ("flagLibrary.json",) and not f.startswith("corpus") and not f.startswith("sampleIndex")]
stories = {}
for f in files:
    try:
        d = json.load(open(os.path.join(SE, f), encoding="utf-8-sig"))
    except Exception as e:
        p("ERR", f, e); continue
    if isinstance(d, dict) and isinstance(d.get("nodes"), list):
        stories[d.get("storyID", f)] = (f, d["nodes"])

p("=== Story files ===")
tot = 0
for sid, (f, nodes) in stories.items():
    tot += len(nodes)
    ids = [n.get("nodeID") for n in nodes]
    dup = [k for k, v in collections.Counter(ids).items() if v > 1]
    p(f"{sid:12s} file={f:20s} nodes={len(nodes):3d} dupIDs={dup}")
p("total nodes", tot)

def node_text(n):
    parts = [n.get("text") or ""]
    for r in (n.get("textRules") or []):
        parts.append(r.get("text") or "")
    return "".join(parts)

def chars(s):
    return len(re.sub(r"\s", "", s))

p("\n=== Feature counts across story nodes ===")
feat = collections.Counter()
text_chars = 0
for sid, (f, nodes) in stories.items():
    for n in nodes:
        text_chars += chars(node_text(n))
        for k in ("options","roll","check","adjust","money","addItem","npcAdjust","adjustConditions","drawCard","links","textRules","setFlags","clearFlags","isEnd","isMask","jumpStoryID","jumpNodeID","nextStoryID","nextNodeID","artChanges","quality","drawCards"):
            v = n.get(k)
            if v is None or v == [] or v == "" or v is False: continue
            feat[k] += 1
p("text_chars total", text_chars)
for k, v in feat.most_common():
    p(f"  {k:18s} {v:4d}  ({v/tot*100:.1f}% of nodes)")

p("\n=== Options ===")
opt_counts = collections.Counter()
opt_total = 0
for sid, (f, nodes) in stories.items():
    for n in nodes:
        o = n.get("options") or []
        if o:
            opt_counts[len(o)] += 1
            opt_total += len(o)
p("nodes with options", sum(opt_counts.values()), "option instances", opt_total)
p("option-count distribution", dict(opt_counts))
# do options have any extra keys (conditions/costs)?
extra = collections.Counter()
for sid, (f, nodes) in stories.items():
    for n in nodes:
        for o in (n.get("options") or []):
            for k in o:
                extra[k] += 1
p("option keys", dict(extra))

p("\n=== Rolls ===")
dice = collections.Counter()
checks = []
for sid, (f, nodes) in stories.items():
    for n in nodes:
        r = n.get("roll")
        if r:
            dice[(r.get("q"), r.get("d"), r.get("ans"))] += 1
        c = n.get("check")
        if c:
            checks.append((sid, n.get("nodeID"), c.get("against"), r, c))
p("roll variants:")
for k, v in dice.most_common():
    p("  ", k, "x", v)
p("check nodes:", len(checks))
for c in checks:
    p("  ", c[0], "node", c[1], "against=", c[2], "dice=", (c[3] or {}).get("q"), "D", (c[3] or {}).get("d"))

p("\n=== checks against stats ===")
p(dict(collections.Counter(c[2] for c in checks)))

p("\n=== adjust / money / items / npc ===")
stat_deltas = collections.Counter()
stat_vals = collections.defaultdict(list)
money_vals = []
for sid, (f, nodes) in stories.items():
    for n in nodes:
        for a in (n.get("adjust") or []):
            if a.get("equipID"):
                stat_deltas["<equip>"] += 1
            else:
                stat_deltas[a.get("stat")] += 1
                stat_vals[a.get("stat")].append(a.get("value"))
        if n.get("money") not in (None, 0):
            money_vals.append(n.get("money"))
p("adjust targets:", dict(stat_deltas))
p("money deltas:", money_vals)
items = collections.Counter()
for sid, (f, nodes) in stories.items():
    for n in nodes:
        for a in (n.get("addItem") or []):
            items[a.get("id") or a.get("equipID")] += 1
p("addItem ids:", dict(items))
npcs = collections.Counter()
for sid, (f, nodes) in stories.items():
    for n in nodes:
        for a in (n.get("npcAdjust") or []):
            npcs[(a.get("npcID"), a.get("valueID"))] += 1
p("npcAdjust:", dict(npcs))

p("\n=== textRules / inline conditions usage ===")
tr = 0; inline = 0; inline_nodes = 0
for sid, (f, nodes) in stories.items():
    for n in nodes:
        if n.get("textRules"): tr += 1
        t = node_text(n)
        if "[" in t and "]" in t and "}{" not in t:
            pass
        m = re.findall(r"\{[^{}\n]+\}\[", t)
        if m:
            inline_nodes += 1; inline += len(m)
p("nodes with textRules", tr, "| nodes with inline cond", inline_nodes, "| inline cond total", inline)

p("\n=== Graph / reachability ===")
# build per file: inbound refs from jumpNodeID/jumpStoryID/next*/links/options/check targets
def refs_of_node(n):
    rs = []
    for k in ("jumpNodeID","nextNodeID"):
        if n.get(k): rs.append(("self", str(n[k])))
    for k in ("jumpStoryID","nextStoryID"):
        if n.get(k): rs.append(("other", str(n[k])))
    for l in (n.get("links") or []):
        for k in ("jumpNodeID","jumpStoryID"):
            if l.get(k): rs.append(("self" if k=="jumpNodeID" else "other", str(l[k])))
    for o in (n.get("options") or []):
        for k in ("jumpNodeID","jumpStoryID"):
            if o.get(k): rs.append(("self" if k=="jumpNodeID" else "other", str(o[k])))
    for k in ("critSuccess","success","hard","fail","critFail"):
        if (n.get("check") or {}).get(k): rs.append(("self", str(n["check"][k])))
    return rs

for sid, (f, nodes) in stories.items():
    ids = set(str(n.get("nodeID")) for n in nodes)
    wanted = set()
    for n in nodes:
        for typ, t in refs_of_node(n):
            if typ == "self":
                t2 = t.lstrip("#")
                if ":" in t2: continue
                wanted.add(t2)
            else:
                base = t.split(":")[0]
                if base in stories: wanted.add(base + ":*")
    missing = sorted(x for x in wanted if not x.endswith(":*") and x not in ids)
    p(f"{sid:12s} entry node0={'0' if '0' in ids else 'MISSING'} inbound-targets={len(wanted)} missing-local-refs={missing[:10]}")
    # loop closure: nodes with no outgoing and not isEnd
    dead = []
    for n in nodes:
        has_out = bool(n.get("options") or n.get("links") or n.get("check") or n.get("isEnd") or n.get("jumpNodeID") or n.get("jumpStoryID") or n.get("nextNodeID") or n.get("nextStoryID"))
        if not has_out:
            dead.append(n.get("nodeID"))
    p(f"   terminal nodes without isEnd/out ({len(dead)}): {dead[:20]}")

p("\n=== word counts ===")
for sid, (f, nodes) in stories.items():
    cs = sum(chars(node_text(n)) for n in nodes)
    p(f"{sid:12s} chars={cs:6d} avg/node={cs/max(1,len(nodes)):.0f}")
