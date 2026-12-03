const fs=require('fs'),path=require('path');
const L=require('D:/Projects/dungeon-tower/tools/story-editor/core/storyLayout.js');
const dir='D:/Projects/dungeon-tower/Assets/Scripts/StoryEngine';
const files=['intro1.json','intro2.json','town.json','hotel.json','room.json','sampleStory.json'];
for(const f of files){
  const data=JSON.parse(fs.readFileSync(path.join(dir,f),'utf8'));
  const nodes=data.nodes||[];
  const byId=new Map(nodes.map(n=>[String(n.nodeID),n]));
  const kind={}, tiers={};
  let cross=0, same=0, orphans=0, checks=0, optNodes=0, fan5=0, maxFan=0;
  const out=new Map();
  const add=(a,b,k)=>{ if(!a||!b)return; if(!byId.has(a)||!byId.has(b)){ same+= (a===b?1:0); if(a===b)return; } };
  for(const n of nodes){
    const ch=L.outgoing(n);
    const targets=new Set();
    for(const e of ch){ kind[e.kind]=(kind[e.kind]||0)+1; if(e.crossFile) cross++; }
    for(const e of ch) if(e.toIndex!==undefined) targets.add(e.toIndex);
    if(n.check){ checks++; const c=Object.keys(n.check.tiers||{}).filter(t=>n.check.tiers[t]).length; if(c>=5)fan5++; maxFan=Math.max(maxFan,c); }
    if(n.options&&n.options.length) optNodes++;
  }
  // depth distribution
  const laid=L.layout(nodes,{});
  const layerCount=laid.maxDepth+1;
  const layers={};
  for(const it of laid.items) layers[it.depth]=(layers[it.depth]||0)+1;
  const counts=Object.values(layers);
  console.log(JSON.stringify({file:f,nodes:nodes.length,edges:laid.edges.length,layers:layerCount,width:laid.width,height:laid.height,aspect:+(laid.width/laid.height).toFixed(2),kind,checks,fan5Nodes:fan5,optNodes,crossFileEdges:cross,ghosts:(laid.ghosts||[]).length,mainlineCol0:laid.items.filter(i=>i.col===0).length,cols:Math.max(...laid.items.map(i=>i.col))+1,layerCounts:counts.sort((a,b)=>a-b)}));
}
