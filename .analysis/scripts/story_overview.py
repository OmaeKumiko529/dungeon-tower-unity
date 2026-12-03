import json, os, sys

base = r'D:\Projects\dungeon-tower\Assets\Scripts\StoryEngine'
files = ['intro2.json', 'town.json', 'hotel.json', 'room.json', 'sampleStory.json']
for f in files:
    d = json.load(open(os.path.join(base, f), encoding='utf-8'))
    nodes = d['nodes']
    print('=' * 20, f, 'storyID=', d.get('storyID'), 'nodes=', len(nodes))
    for n in nodes[:16]:
        keys = [k for k in ['options', 'check', 'roll', 'drawCard', 'links', 'jumpStoryID',
                            'nextStoryID', 'isEnd', 'adjust', 'addItem', 'npcAdjust',
                            'setFlags', 'clearFlags', 'textRules', 'money'] if n.get(k)]
        txt = (n.get('text') or '')[:40].replace('\n', ' ')
        print(n.get('nodeID'), n.get('characterName'), '|', txt, '|', keys)
