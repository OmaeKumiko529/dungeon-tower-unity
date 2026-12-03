// 验证面板视图层：低缩放芯片模式 / 迷你地图跳转 / 视口记忆
// 用法: node verify-ui.js  (需要 Edge 已开 --remote-debugging-port=9334)
const fs = require('fs');

const PORT = process.env.CDP_PORT || '9334';
const BASE = 'http://127.0.0.1:8735/';
const DEEP = 'Assets/Scripts/StoryEngine/intro2.json';
const OUT = __dirname;

function sleep(ms) { return new Promise(r => setTimeout(r, ms)); }

async function main() {
  const list = await (await fetch('http://127.0.0.1:' + PORT + '/json/list')).json();
  const page = list.find(t => t.type === 'page' && t.webSocketDebuggerUrl);
  if (!page) throw new Error('no page target');
  const ws = new WebSocket(page.webSocketDebuggerUrl);
  await new Promise((res, rej) => { ws.onopen = res; ws.onerror = rej; });
  let id = 0;
  const pending = new Map();
  ws.onmessage = (ev) => {
    const msg = JSON.parse(ev.data);
    if (msg.id && pending.has(msg.id)) {
      const p = pending.get(msg.id);
      pending.delete(msg.id);
      if (msg.error) p.reject(new Error(JSON.stringify(msg.error)));
      else p.resolve(msg.result);
    }
  };
  function call(method, params) {
    const myId = ++id;
    ws.send(JSON.stringify({ id: myId, method: method, params: params || {} }));
    return new Promise((resolve, reject) => pending.set(myId, { resolve, reject }));
  }
  async function evaluate(expression) {
    const r = await call('Runtime.evaluate', { expression: expression, returnByValue: true, awaitPromise: true });
    if (r && r.exceptionDetails) throw new Error('JS: ' + JSON.stringify(r.exceptionDetails).slice(0, 400));
    return r && r.result ? r.result.value : undefined;
  }
  async function shot(name) {
    const s = await call('Page.captureScreenshot', { format: 'png' });
    fs.writeFileSync(OUT + '\\' + name, Buffer.from(s.data, 'base64'));
    console.log('shot:', name);
  }
  async function openTab() {
    await evaluate("(() => { const b=[...document.querySelectorAll('button')].find(x=>x.textContent.trim()==='节点'); if(b) b.click(); return !!b; })()");
    await sleep(1200);
  }
  async function zoomState() {
    return await evaluate("(() => { const z=document.querySelector('.sg-zoom-value'); const sg=document.querySelector('.sg'); const c=document.querySelectorAll('.sg-card').length; return { zoom: z?z.textContent.trim():'', cards:c, lowZoom: sg?sg.classList.contains('low-zoom'):null, saved: (()=>{ try { return Object.keys(localStorage).filter(k=>k.indexOf('panel.view.')===0).length; } catch(e){ return -1; } })() }; })()");
  }

  await call('Runtime.enable');
  await call('Page.enable');
  await call('Emulation.setDeviceMetricsOverride', { width: 1600, height: 1000, deviceScaleFactor: 1, mobile: false });

  // 1) 干净打开：清掉已保存的视口，再打开 intro2
  await call('Page.navigate', { url: BASE + '#open=' + DEEP });
  await sleep(2600);
  await evaluate("(() => { try { Object.keys(localStorage).filter(k=>k.indexOf('panel.view.')===0).forEach(k=>localStorage.removeItem(k)); } catch(e){} return 'cleared'; })()");
  await call('Page.reload', {});
  await sleep(2600);
  await openTab();
  console.log('default:', JSON.stringify(await zoomState()));
  await shot('verify_default_fitwidth.png');

  // 2) 连点 5 次缩小 → 低缩放芯片模式
  for (let i = 0; i < 5; i++) {
    await evaluate("(() => { const b=[...document.querySelectorAll('.sg-zoom button')].find(x=>x.textContent.trim()==='－'); if(b) b.click(); return !!b; })()");
    await sleep(200);
  }
  await sleep(900);
  console.log('lowzoom:', JSON.stringify(await zoomState()));
  await shot('verify_lowzoom_chip.png');

  // 3) 迷你地图点击：把视口挪到地图上另一处（点右侧 1/4 处）
  const mm = await evaluate("(() => { const m=document.querySelector('.sg-minimap'); if(!m) return null; const r=m.getBoundingClientRect(); return {x:r.left+r.width*0.5, y:r.top+r.height*0.25, w:r.width, h:r.height}; })()");
  console.log('minimap rect:', JSON.stringify(mm));
  if (mm) {
    await call('Input.dispatchMouseEvent', { type: 'mousePressed', x: mm.x, y: mm.y, button: 'left', clickCount: 1 });
    await call('Input.dispatchMouseEvent', { type: 'mouseReleased', x: mm.x, y: mm.y, button: 'left', clickCount: 1 });
    await sleep(900);
    await shot('verify_minimap_jump.png');
    const after = await evaluate("(() => { const t=document.querySelector('.sg-canvas'); return t?t.style.transform:''; })()");
    console.log('canvas transform after minimap click:', after);
  }

  // 4) 视口记忆：点 3 次放大，等去抖写入，然后重新打开
  for (let i = 0; i < 3; i++) {
    await evaluate("(() => { const b=[...document.querySelectorAll('.sg-zoom button')].find(x=>x.textContent.trim()==='＋'); if(b) b.click(); return !!b; })()");
    await sleep(200);
  }
  await sleep(900);
  console.log('before reopen:', JSON.stringify(await zoomState()));
  await call('Page.navigate', { url: BASE + '?reopen=1#open=' + DEEP });
  await sleep(2600);
  await openTab();
  console.log('after reopen:', JSON.stringify(await zoomState()));
  await shot('verify_view_restored.png');

  // 5) 点“适应”= 整图 fit
  await evaluate("(() => { const b=[...document.querySelectorAll('.sg-zoom button')].find(x=>x.textContent.trim()==='适应'); if(b) b.click(); return !!b; })()");
  await sleep(1200);
  console.log('fit-all:', JSON.stringify(await zoomState()));
  await shot('verify_fitall.png');

  ws.close();
}

main().catch(err => { console.error('FAILED:', err.message); process.exit(1); });
