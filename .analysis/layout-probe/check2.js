const L=require('../../tools/story-editor/core/storyLayout.js');const fs=require('fs');
const dir='../../Assets/Scripts/StoryEngine/';
function overlap(a,b){return a.x<b.x+b.w&&a.x+a.w>b.x&&a.y<b.y+b.h&&a.y+a.h>b.y;}
for(const f of ['intro2.json','room.json','hotel.json','town.json']){
  const doc=JSON.parse(fs.readFileSync(dir+f,'utf8'));const chart=L.layout(doc.nodes||[]);
  const items=chart.items;const cards=items.map(it=>({index:it.index,x:it.x,y:it.y,w:it.w,h:it.h,id:it.nodeID}));
  console.log('\n###',f,'w',chart.width,'h',chart.height);
  // edge through card
  chart.edges.forEach(e=>{
    if(!e.points)return;
    let skip={};skip[e.fromIndex]=1;if(e.toIndex>=0)skip[e.toIndex]=1;let hit=null;
    for(let k=1;k<e.points.length;k++){const a=e.points[k-1],b=e.points[k];
      const len=Math.hypot(b.x-a.x,b.y-a.y);const n=Math.max(1,Math.ceil(len/6));
      for(let s=0;s<=n;s++){const p={x:a.x+(b.x-a.x)*s/n,y:a.y+(b.y-a.y)*s/n};
        for(const c of cards){if(skip[c.index])continue;if(p.x>c.x+2&&p.x<c.x+c.w-2&&p.y>c.y+2&&p.y<c.y+c.h-2){hit={seg:k,pt:p,card:c};break;}}
        if(hit)break;}
      if(hit)break;}
    if(hit)console.log('  edgeHit',e.fromIndex,'->',e.toIndex,e.kind,'mode',e.mode,'via card#',hit.card.id,'at seg',hit.seg,JSON.stringify(hit.pt));
  });
  // labels on foreign cards
  chart.edges.forEach(e=>{if(!e.label||!e.labelW)return;const lb={x:e.labelX-e.labelW/2,y:e.labelY-9,w:e.labelW,h:18};
    for(const c of cards){if(c.index===e.fromIndex||c.index===e.toIndex)continue;if(overlap(lb,c)){console.log('  labelOnCard',e.fromIndex,'->',e.toIndex,e.label,'card#',c.id,'label',JSON.stringify(lb),'mode',e.mode);break;}}});
}
