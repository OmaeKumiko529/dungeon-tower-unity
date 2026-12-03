# -*- coding: utf-8 -*-
import json, os, collections
ROOT = r"D:\Projects\dungeon-tower"
SE = os.path.join(ROOT, "Assets", "Scripts", "StoryEngine")

def load(f):
    return json.load(open(os.path.join(SE, f), encoding="utf-8-sig"))

def show(nodes, sid, filt, label, keys=None):
    print(f"--- {label} [{sid}] ---")
    for n in nodes:
        if not filt(n): continue
        print("node", n.get("nodeID"), {k: (v if not isinstance(v, list) or len(v) < 6 else f"list[{len(v)}]") for k, v in n.items() if k not in ("text",) and v not in (None, [], "", 0, False)})
        t = (n.get("text") or "")[:120].replace("\n", " ")
        print("   text:", t)

for f in ("intro2.json", "hotel.json", "room.json", "town.json", "sampleStory.json"):
    d = load(f); sid = d["storyID"]; nodes = d["nodes"]
    print(f"\n===== {sid} ({f}) keys ===== ", sorted({k for n in nodes for k in n}))
    show(nodes, sid, lambda n: n.get("addItem"), "addItem")
    show(nodes, sid, lambda n: n.get("money"), "money")
    show(nodes, sid, lambda n: n.get("check"), "check")
    show(nodes, sid, lambda n: n.get("roll") and not n.get("check"), "roll-only")
    show(nodes, sid, lambda n: n.get("options"), "options")
    show(nodes, sid, lambda n: n.get("adjust"), "adjust")
