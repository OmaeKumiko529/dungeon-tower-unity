// 把 CodeMirror 6 打成面板直接 <script> 引入的单个文件：../vendor/codemirror.js
// 用法（在 tools/story-editor/.build 里）：node build.mjs
// 产物是 IIFE，入口导出全部挂到 window.PanelCodeMirror，面板本身零依赖、不需要 node_modules。
import { build } from 'esbuild';
import { fileURLToPath } from 'node:url';
import path from 'node:path';
import fs from 'node:fs';

const here = path.dirname(fileURLToPath(import.meta.url));
const root = path.resolve(here, '..');
const outfile = path.join(root, 'vendor', 'codemirror.js');

// 把所有具名导出收成 window.PanelCodeMirror 的一个对象
const footer = `
var __exp = {};
Object.keys(import_codemirror).forEach(function (k) { __exp[k] = import_codemirror[k]; });
window.PanelCodeMirror = __exp;
`;

// 用 ESM 入口 + IIFE 输出时 esbuild 会把导出名放在内部模块上；
// 这里改成「入口直接写 window」，避免依赖 esbuild 包装细节。
fs.mkdirSync(path.join(root, 'vendor'), { recursive: true });

const entrySource = fs.readFileSync(path.join(here, 'entry.js'), 'utf8')
  // 结尾的 export {...} 换成一个真正挂 window 的对象
  .replace(/export \{\n([\s\S]*?)\n\};?\s*$/, (_m, names) => {
    const list = names
      .split(',')
      .map(function (s) { return s.trim(); })
      .filter(Boolean)
      .map(function (name) {
        const parts = name.split(/\s+as\s+/);
        const local = parts[0];
        const exposed = parts[1] || parts[0];
        return '  ' + exposed + ': ' + local;
      });
    return 'window.PanelCodeMirror = {\n' + list.join(',\n') + '\n};\n';
  });

const tmp = path.join(here, '.entry.generated.js');
fs.writeFileSync(tmp, entrySource);

try {
  const result = await build({
    entryPoints: [tmp],
    bundle: true,
    format: 'iife',
    target: ['chrome110'],
    minify: false,
    legalComments: 'none',
    outfile,
    write: false,
    logLevel: 'warning'
  });
  const code = result.outputFiles[0].text;
  if (code.indexOf('window.PanelCodeMirror') < 0) {
    throw new Error('打包结果里没找到 window.PanelCodeMirror，入口改写失败');
  }
  fs.writeFileSync(outfile, code);
  console.log('wrote ' + path.relative(process.cwd(), outfile) + ' (' + code.length + ' bytes)');
} finally {
  fs.unlinkSync(tmp);
}
