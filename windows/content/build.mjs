// 打包原生版学习浏览器注入脚本：复用桌面版内容入口，只把扩展接口换成 WebView2 桥接
import { build } from 'esbuild';
import { copyFile, mkdir, writeFile } from 'node:fs/promises';
import { createRequire } from 'node:module';
import { dirname, join } from 'node:path';
const destination = process.argv[2] ?? 'windows/content/dist';
await mkdir(destination, { recursive: true });
await build({
  entryPoints: ['desktop/content/preload.ts'], outfile: join(destination, 'content.js'), bundle: true, platform: 'browser', format: 'iife', minify: true,
  loader: { '.css': 'empty' }, define: { 'process.env.NODE_ENV': '"production"' },
  alias: { 'wxt/browser': './windows/content/browser.ts', 'wxt/utils/define-content-script': './desktop/content/lifecycle.ts', 'wxt/utils/content-script-ui/shadow-root': './desktop/content/shadow.ts' },
});
await copyFile('windows/content/trusted-bridge.js', join(destination, 'trusted-bridge.js'));
// 额外训练数据只进入 WinUI 的 web/native/ocr，浏览器扩展继续使用原有资源。
const require = createRequire(import.meta.url);
const languageDir = join(destination, 'ocr');
await mkdir(languageDir, { recursive: true });
const languages = ['fra', 'deu', 'spa', 'rus', 'jpn', 'kor'];
for (const lang of languages) {
  const pkg = dirname(require.resolve('@tesseract.js-data/' + lang + '/package.json'));
  const file = lang + '.traineddata.gz';
  await copyFile(join(pkg, '4.0.0_best_int', file), join(languageDir, file));
}
await writeFile(join(languageDir, 'NOTICE.txt'),
  'Tesseract language data, 4.0.0_best_int via @tesseract.js-data 1.0.0\n' +
  'https://github.com/naptha/tessdata\nhttps://github.com/tesseract-ocr/tessdata_fast\n' +
  'Languages: ' + languages.join(', ') + '. Runtime and model licenses are included with the OCR resources.\n');
console.log('content bundle ok');
