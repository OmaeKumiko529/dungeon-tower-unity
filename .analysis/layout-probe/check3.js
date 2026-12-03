const L=require('../../tools/story-editor/core/storyLayout.js');const fs=require('fs');
const doc=JSON.parse(fs.readFileSync('../../Assets/Scripts/StoryEngine/intro2.json','utf8'));const chart=L.layout(doc.nodes);
const items=chart.items;
function box(i){const it=items[i];return {idx:i,id:it.nodeID,x:it.x,y:it.y,w:it.w,h:it.h,cardH:it.cardH,depth:it.depth};}
const e=chart.edges.find(x=>x.fromIndex===4&&x.toIndex===5);
console.log('edge',e.fromIndex,'->',e.toIndex,'label',e.label,'mode',e.mode,'points',JSON.stringify(e.points));
console.log('from',JSON.stringify(box(4)));
console.log('to',JSON.stringify(box(5)));
console.log('label',e.labelX,e.labelY,e.labelW);
console.log('cards near:');
items.forEach(it=>{if(it.y>680&&it.y<820)console.log(' item',it.index,'id',it.nodeID,'x',it.x,'y',it.y,'w',it.w,'h',it.h,'cardH',it.cardH,'depth',it.depth);});
// same for label hit cases
console.log('\nlabel hits for intro2:');
function ov(a,b){return a.x<b.x+b.w&&a.x+a.w>b.x&&a.y<b.y+b.h&&a.y+a.h>b.y;}
chart.edges.forEach(e2=>{if(!e2.label||!e2.labelW)return;const lb={x:e2.labelX-e2.labelW/2,y:e2.labelY-9,w:e2.labelW,h:18};
 items.forEach(it=>{if(it.index===e2.fromIndex||it.index===e2.toIndex)return;if(ov(lb,{x:it.x,y:it.y,w:it.w,h:it.h}))console.log(' edge',e2.fromIndex,'->',e2.toIndex,'label',e2.label,'rect',JSON.stringify(lb),'on item',it.index,'id',it.nodeID,JSON.stringify({x:it.x,y:it.y,w:it.w,h:it.h}));});});
