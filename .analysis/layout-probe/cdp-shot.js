// 用 Edge 的 CDP（Node 26 自带 WebSocket）给 story-editor 面板截图：
// 打开深链 → 等文件加载 → 点开「节点」页签 → 可选按若干次放大 → 截整窗。
// 用法: node cdp-shot.js <url> <out.png> [tabText] [zoomPlusClicks] [waitMs]
const fs = require('fs');

const url = process.argv[2];
const out = process.argv[3];
const tabText = process.argv[4] || '节点';
const zoomClicks = parseInt(process.argv[5] || '0', 10);
const waitMs = parseInt(process.argv[6] || '1500', 10);
const PORT = process.env.CDP_PORT || '9333';

function sleep(ms) { return new Promise(r => setTimeout(r, ms)); }

async function main() {
  const list = await (await fetch('http://127.0.0.1:' + PORT + '/json/list')).json();
  const page = list.find(t => t.type === 'page' && t.webSocketDebuggerUrl);
  if (!page) throw new Error('no page target; targets=' + JSON.stringify(list.map(t => t.type + ':' + t.url)));
  const ws = new WebSocket(page.webSocketDebuggerUrl);
  await new Promise((res, rej) => { ws.onopen = res; ws.onerror = rej; });
  let id = 0;
  const pending = new Map();
  ws.onmessage = (ev) => {
    const msg = JSON.parse(ev.data);
    if (msg.id && pending.has(msg.id)) {
      const { resolve, reject } = pending.get(msg.id);
      pending.delete(msg.id);
      if (msg.error) reject(new Error(JSON.stringify(msg.error)));
      else resolve(msg.result);
    }
  };
  function call(method, params) {
    const myId = ++id;
    ws.send(JSON.stringify({ id: myId, method: method, params: params || {} }));
    return new Promise((resolve, reject) => pending.set(myId, { resolve, reject }));
  }
  async function evaluate(expression) {
    const r = await call('Runtime.evaluate', { expression: expression, returnByValue: true, awaitPromise: true });
    if (r && r.exceptionDetails) throw new Error('JS error: ' + JSON.stringify(r.exceptionDetails).slice(0, 500));
    return r && r.result ? r.result.value : undefined;
  }
  await call('Runtime.enable');
  await call('Page.enable');
  await call('Emulation.setDeviceMetricsOverride', { width: 1600, height: 1000, deviceScaleFactor: 1, mobile: false });

  // 导航到面板深链
  await call('Page.navigate', { url: url });
  await sleep(2500);

  // 等 .sg-card 或表单出现
  for (let i = 0; i < 40; i++) {
    const state = await evaluate("(() => ({cards: document.querySelectorAll('.sg-card').length, tabs: [...document.querySelectorAll('button')].map(b=>b.textContent.trim()).filter(t=>t==='节点'||t==='基本信息'||t==='JSON').join('|')}))()");
    if (state && (state.cards > 0 || (state.tabs || '').length)) break;
    await sleep(400);
  }

  // 切到「节点」页签
  if (tabText) {
    const clicked = await evaluate("(() => { const b=[...document.querySelectorAll('button')].find(x=>x.textContent.trim()===" + JSON.stringify(tabText) + "); if(!b) return 'not-found'; b.click(); return 'clicked'; })()");
    console.log('tab:', clicked);
  }
  await sleep(waitMs);
  for (let i = 0; i < zoomClicks; i++) {
    await evaluate("(() => { const b=[...document.querySelectorAll('.sg-zoom button')].find(x=>x.textContent.trim()==='＋'); if(b){b.click(); return 'plus';} return 'no-plus'; })()");
    await sleep(220);
  }
  await sleep(600);

  const info = await evaluate("(() => { const c=document.querySelectorAll('.sg-card').length; const z=document.querySelector('.sg-zoom-value'); const scroll=document.querySelector('.sg-scroll')||document.querySelector('.sg-canvas'); return {cards:c, zoom: z?z.textContent.trim():'', scrollW: scroll?scroll.scrollWidth:0, scrollH: scroll?scroll.scrollHeight:0, dpr: window.devicePixelRatio}; })()");
  console.log('info:', JSON.stringify(info));

  const shot = await call('Page.captureScreenshot', { format: 'png' });
  fs.writeFileSync(out, Buffer.from(shot.data, 'base64'));
  console.log('saved', out, fs.statSync(out).size);
  ws.close();
}

main().catch(e => { console.error('FAILED', e); process.exit(1); });
