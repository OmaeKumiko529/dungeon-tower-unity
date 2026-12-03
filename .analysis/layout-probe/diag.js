const L=require('../../tools/story-editor/core/storyLayout.js');const fs=require('fs');const path=require('path');
const DIR=path.join(__dirname,'../../Assets/Scripts/StoryEngine');
const FILES=['intro2.json','town.json','hotel.json','room.json'];
function ov(a,b){return a.x<b.x+b.w&&a.x+a.w>b.x&&a.y<b.y+b.h&&a.y+a.h>b.y;}
function pin(p,r,inset){return p.x>r.x-inset&&p.x<r.x+r.w+inset&&p.y>r.y-inset&&p.y<r.y+r.h+inset;}
FILES.forEach(function(f){
  const doc=JSON.parse(fs.readFileSync(path.join(DIR,f),'utf8'));
  const chart=L.layout(doc.nodes);
  const items=chart.items;
  console.log('== '+f+' nodes '+items.length);
  // edge through cards
  chart.edges.forEach(function(e){
    const skip={};skip[e.fromIndex]=1;if(e.toIndex>=0)skip[e.toIndex]=1;
    for(let k=1;k<e.points.length;k++){
      const a=e.points[k-1],b=e.points[k];
      const len=Math.hypot(b.x-a.x,b.y-a.y);const n=Math.max(2,Math.round(len/6));
      for(let i=0;i<=n;i++){const p={x:a.x+(b.x-a.x)*i/n,y:a.y+(b.y-a.y)*i/n};
        const hit=items.find((it,j)=>!skip[j]&&pin(p,it,-2));
        if(hit){console.log('  EDGEHIT edge',e.fromIndex,'('+items[e.fromIndex].nodeID+')->',e.toIndex,'('+(items[e.toIndex]&&items[e.toIndex].nodeID)+') mode',e.mode,'label',e.label,'pt',p.x.toFixed(1),p.y.toFixed(1),'on item',hit.index,'id',hit.nodeID,'rect',JSON.stringify({x:hit.x,y:hit.y,w:hit.w,h:hit.h}));break;}
      }
    }
  });
  // label on foreign card
  const placed=[];
  chart.edges.forEach(function(e){
    if(!e.label)return;
    const r={x:e.labelX-(e.labelW||46)/2,y:e.labelY-9,w:e.labelW||46,h:18};
    items.forEach(function(it,j){if(j===e.fromIndex||j===e.toIndex)return;if(ov(r,it))console.log('  LABCARD edge',e.fromIndex,'->',e.toIndex,'label',e.label,'rect',JSON.stringify(r),'on item',it.index,'id',it.nodeID,JSON.stringify({x:it.x,y:it.y,w:it.w,h:it.h}));});
    placed.forEach(function(pr,pi){if(ov(r,pr.r))console.log('  LABPAIR edge',e.fromIndex,'->',e.toIndex,'label',e.label,'vs placed#',pi,pr.e.label,JSON.stringify(pr.r));});
    placed.push({r:r,e:e});
  });
  // siblings
  items.forEach(function(it){
    const outs=chart.edges.filter(e=>e.fromIndex===it.index&&e.toIndex>=0);
    if(outs.length<2)return;
    for(let k=0;k<outs.length-1;k++){const xa=items[outs[k].toIndex].x,xb=items[outs[k+1].toIndex].x;
      if(xa>xb+0.5)console.log('  SIB parent',it.index,'id',it.nodeID,'out',k,'x',xa,'vs out',k+1,'x',xb,'targets',items[outs[k].toIndex].nodeID,items[outs[k+1].toIndex].nodeID);}
  });
});
