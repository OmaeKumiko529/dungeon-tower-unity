const L=require('../../tools/story-editor/core/storyLayout.js');const fs=require('fs');const path=require('path');
const DIR=path.join(__dirname,'../../Assets/Scripts/StoryEngine');
['intro2.json','town.json','room.json'].forEach(function(f){
  const doc=JSON.parse(fs.readFileSync(path.join(DIR,f),'utf8'));
  const chart=L.layout(doc.nodes);const items=chart.items;
  console.log('== '+f);
  chart.edges.forEach(function(e){
    if(!e.points||e.points.length<2)return;
    const skip={};skip[e.fromIndex]=1;if(e.toIndex>=0)skip[e.toIndex]=1;
    items.forEach(function(it,j){if(skip[j])return;
      for(let k=1;k<e.points.length;k++){const a=e.points[k-1],b=e.points[k];const len=Math.hypot(b.x-a.x,b.y-a.y);const n=Math.max(2,Math.round(len/6));
        for(let i=0;i<=n;i++){const p={x:a.x+(b.x-a.x)*i/n,y:a.y+(b.y-a.y)*i/n};
          if(p.x>it.x-2&&p.x<it.x+it.w+2&&p.y>it.y-2&&p.y<it.y+it.h+2){console.log(' HIT edge',e.fromIndex,'('+items[e.fromIndex].nodeID+') ->',e.toIndex,'('+(items[e.toIndex]&&items[e.toIndex].nodeID)+') mode',e.mode,'pts',JSON.stringify(e.points.map(q=>[+q.x.toFixed(1),+q.y.toFixed(1)])),'ON item',j,'id',it.nodeID,'rect',[it.x,it.y,it.w,it.h]);k=1e9;break;}}
      }});
  });
  // sibling depth detail
  items.forEach(function(it){
    const outs=chart.edges.filter(e=>e.fromIndex===it.index&&e.toIndex>=0);
    if(outs.length<2)return;
    const xs=outs.map(e=>({to:e.toIndex,id:items[e.toIndex].nodeID,x:items[e.toIndex].x,y:items[e.toIndex].y,depth:items[e.toIndex].depth,label:e.label}));
    if(xs.some((v,k)=>k>0&&xs[k-1].x>v.x+0.5))console.log(' SIB parent',it.index,'id',it.nodeID,'depth',it.depth,JSON.stringify(xs));
  });
});
