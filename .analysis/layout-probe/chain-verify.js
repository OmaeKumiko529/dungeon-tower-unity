// 验证「选中节点高亮整条剧情链」
// 用法: node chain-verify.js  (需要 Edge 已开 --remote-debugging-port=9335 且打开面板)
const fs = require('fs');

const PORT = process.env.CDP_PORT || '9335';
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
    const r = await call('Runtime.evaluate', { expression, returnByValue: true, awaitPromise: true });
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
    await sleep(1400);
  }
  const stats = () => evaluate(`(() => {
    const sg = document.querySelector('.sg');
    const cards = [...document.querySelectorAll('.sg-card.chain')];
    return {
      hasChain: !!(sg && sg.classList.contains('has-chain')),
      chainCards: cards.length,
      chainEdges: document.querySelectorAll('.sg-edge.chain').length,
      chainLabels: document.querySelectorAll('.sg-edge-label.chain').length,
      chainFans: document.querySelectorAll('.sg-fan.chain').length,
      chainIds: cards.map(c => (c.querySelector('.sg-id') || {}).textContent || '').join(','),
      selId: (document.querySelector('.sg-card.sel .sg-id') || {}).textContent || '',
      dataIndexIds: [0,1,2,3,4,5,6,7,8].map(function (i) { var c = document.querySelector('.sg-card[data-index="' + i + '"]'); return c ? ((c.querySelector('.sg-id') || {}).textContent || '') : '-'; }).join(','),
      zoom: (document.querySelector('.sg-zoom-value') || {}).textContent || ''
    };
  })()`);
  async function clickCard(index) {
    return await evaluate(`(() => { const c = document.querySelector('.sg-card[data-index="${index}"]'); if(!c) return 'no-card'; c.click(); return 'ok'; })()`);
  }

  await call('Runtime.enable');
  await call('Page.enable');
  await call('Emulation.setDeviceMetricsOverride', { width: 1600, height: 1000, deviceScaleFactor: 1, mobile: false });

  await call('Page.navigate', { url: BASE + '?chain=2#open=' + DEEP });
  await sleep(3000);
  await openTab();
  await shot('chain_default.png');

  // 1) 选中判定节点 #2（分叉点本身）
  console.log('click #2:', await clickCard(2));
  await sleep(1200);
  console.log('chain on #2:', JSON.stringify(await stats()));
  await shot('chain_check_node.png');

  // 2) 选中其中一条分支的儿子 #3
  console.log('click #3:', await clickCard(3));
  await sleep(1200);
  console.log('chain on #3:', JSON.stringify(await stats()));
  await shot('chain_branch_child.png');

  // 3) 选中深层链尾 #33（住宿段的普通节点）
  console.log('click #33:', await clickCard(33));
  await sleep(1200);
  console.log('chain on #33:', JSON.stringify(await stats()));
  await shot('chain_tail.png');

  // 4) 关闭抽屉 → 高亮应清掉
  const closed = await evaluate("(() => { const d=document.querySelector('.sg-drawer'); if(!d) return 'no-drawer'; const b=[...d.querySelectorAll('button')].find(x=>x.textContent.trim()==='关闭'); if(!b) return 'no-btn'; b.click(); return 'ok'; })()");
  await sleep(900);
  console.log('close drawer:', closed, JSON.stringify(await stats()));
  await shot('chain_closed.png');

  ws.close();
}

main().catch(err => { console.error('FAILED:', err.message); process.exit(1); });
