import { createReadStream, existsSync, readFileSync, statSync, writeFileSync } from 'node:fs';
import { createServer } from 'node:http';
import { createServer as createHttpsServer } from 'node:https';
import { setTimeout as delay } from 'node:timers/promises';
import { basename, join } from 'node:path';
// 原生版端到端检查用的本机测试页：/ 是一段英文；/video.html 是会动的「视频」画面 + 英文字幕 + 一段可划词的英文，并播放一段几乎无声的音频，让浏览器向系统报告「正在播放」
const page = '<!doctype html><title>FlowWord fixture</title><body style="font:24px Georgia;padding:40px"><p id="p">Engineers take it for granted that thermal design must balance weight, cost and comfort.</p></body>';
const video = `<!doctype html><title>FlowWord video fixture</title>
<body style="margin:0;background:#111;color:#eee;font:22px Georgia">
<div id="stage" style="position:relative;width:960px;height:540px;margin:24px auto 0;overflow:hidden;background:#203040">
  <canvas id="c" width="960" height="540" style="position:absolute;inset:0"></canvas>
  <div style="position:absolute;left:0;right:0;bottom:44px;text-align:center"><span id="cap" style="background:rgba(0,0,0,.75);color:#fff;font:600 34px Arial,sans-serif;padding:4px 12px">We should take advantage of this opportunity</span></div>
</div>
<p id="para" style="width:900px;margin:22px auto;line-height:1.6">The committee will carefully evaluate every proposal before making a final decision.</p>
<button id="start-timeline" hidden>Start caption timeline fixture</button>
<audio id="a" loop></audio>
<script>
const c = document.getElementById('c').getContext('2d'); let t = 0;
(function draw() { t += 1; for (let i = 0; i < 12; i++) { c.fillStyle = 'hsl(' + ((t * 3 + i * 30) % 360) + ',55%,' + (30 + i * 3) + '%)'; c.fillRect(((t * 7 + i * 80) % 1040) - 80, i * 45, 120, 45); } requestAnimationFrame(draw); })();
// 生成 60 秒几乎无声的音频（振幅极小），浏览器会把它当作正在播放的媒体
const rate = 8000, seconds = 60, n = rate * seconds, buffer = new ArrayBuffer(44 + n * 2), view = new DataView(buffer);
const text = (o, s) => [...s].forEach((ch, i) => view.setUint8(o + i, ch.charCodeAt(0)));
text(0, 'RIFF'); view.setUint32(4, 36 + n * 2, true); text(8, 'WAVEfmt '); view.setUint32(16, 16, true); view.setUint16(20, 1, true); view.setUint16(22, 1, true); view.setUint32(24, rate, true); view.setUint32(28, rate * 2, true); view.setUint16(32, 2, true); view.setUint16(34, 16, true); text(36, 'data'); view.setUint32(40, n * 2, true);
for (let i = 0; i < n; i++) view.setInt16(44 + i * 2, Math.round(Math.sin(i / 3) * 6), true);
const audio = document.getElementById('a'); audio.src = URL.createObjectURL(new Blob([buffer], { type: 'audio/wav' })); audio.volume = 0.05;
const run = new URLSearchParams(location.search).get('run');
if (run) document.title += ' ' + run;
navigator.mediaSession.metadata = new MediaMetadata({ title: document.title });
navigator.mediaSession.setActionHandler('seekto', ({ seekTime }) => { audio.currentTime = seekTime; });
audio.addEventListener('timeupdate', () => {
  if (Number.isFinite(audio.duration)) navigator.mediaSession.setPositionState({ duration: audio.duration, position: Math.min(audio.currentTime, audio.duration), playbackRate: audio.playbackRate });
});
if (location.hash === '#input') {
  const button = document.getElementById('start-timeline');
  const labels = [
    'We should take advantage of this opportunity', 'The engineers discuss the new design',
    'A quiet room is better for studying', 'The museum is closed on Monday',
    'Please remember to bring the tickets', 'The bridge connects the two villages',
    'Learning together makes the work easier', 'The train arrives before noon',
  ];
  const caption = document.getElementById('cap');
  button.hidden = false;
  button.addEventListener('click', () => {
    audio.currentTime = 0;
    const render = () => caption.textContent = labels[Math.min(labels.length - 1, Math.floor(audio.currentTime / 4.3))];
    render(); audio.addEventListener('timeupdate', render, { passive: true });
    void audio.play();
  }, { once: true });
}
audio.play().catch(() => document.title = 'autoplay blocked');
window.state = () => ({ paused: audio.paused, time: audio.currentTime });
if (location.hash === '#select') getSelection().selectAllChildren(document.getElementById('para'));   // 自动化检查读取选区用
</script></body>`;
const vtt = `WEBVTT

00:00:00.000 --> 00:00:03.200
So I bought more

00:00:03.250 --> 00:00:06.800
than we originally planned.

00:00:07.200 --> 00:00:11.500
We should take advantage of this opportunity.
`;
const trackPage = `<!doctype html><title>FlowWord track video fixture</title>
<body style="margin:0;background:#111;color:#eee;font:20px Georgia">
<video id="v" controls width="960" height="540" style="display:block;margin:20px auto;background:#000">
  <track kind="subtitles" srclang="en" label="English" src="/fixture.vtt" default>
</video>
</body>`;
// 应用内更新的本机发布源（FLOWWORD_UPDATE_FIXTURE_ROOT 里放 floword-update.json 与安装包）：
// /update/releases 仿 GitHub 发布列表，夹带一个草稿和一个没有更新清单的发布，验证会被跳过；/update/assets/<名称> 像 GitHub 一样先 302 跳到下载地址
const updateRoot = process.env.FLOWWORD_UPDATE_FIXTURE_ROOT;
const origin = 'http://127.0.0.1:18631';
function serveUpdate(request, response) {
  const path = new URL(request.url ?? '/', origin).pathname;
  const fail = (status) => { response.writeHead(status); response.end(); };
  if (!updateRoot) return fail(404);
  const asset = (name) => ({ name, size: statSync(join(updateRoot, name)).size, browser_download_url: `${origin}/update/assets/${encodeURIComponent(name)}` });
  if (path === '/update/releases') {
    const manifestPath = join(updateRoot, 'floword-update.json');
    const releases = [{ tag_name: 'extension-v0.10.2', draft: false, prerelease: false, html_url: `${origin}/update/page`, body: '', assets: [] }];
    if (existsSync(manifestPath)) {
      const manifest = JSON.parse(readFileSync(manifestPath, 'utf8'));
      const assets = [asset('floword-update.json'), ...(existsSync(join(updateRoot, manifest.package)) ? [asset(manifest.package)] : [])];
      releases.unshift({ tag_name: 'v999.0.0', draft: true, prerelease: false, html_url: `${origin}/update/page`, body: 'draft', assets });
      releases.push({ tag_name: `v${manifest.version}`, draft: false, prerelease: false, html_url: `${origin}/update/page`, published_at: '2026-12-01T08:00:00Z', body: 'fixture release body', assets });
    }
    response.writeHead(200, { 'Content-Type': 'application/json; charset=utf-8' });
    response.end(JSON.stringify(releases));
    return;
  }
  const [, kind, raw] = path.match(/^\/update\/(assets|blob)\/(.+)$/) ?? [];
  const name = raw ? decodeURIComponent(raw) : '';
  if (!kind || name !== basename(name) || !existsSync(join(updateRoot, name))) return fail(404);
  if (kind === 'assets') { response.writeHead(302, { Location: `/update/blob/${encodeURIComponent(name)}` }); response.end(); return; }
  response.writeHead(200, { 'Content-Type': 'application/octet-stream', 'Content-Length': statSync(join(updateRoot, name)).size });
  createReadStream(join(updateRoot, name)).pipe(response);
}

// 仅为本机失败恢复用例制造可重复的整批失败和首次补译失败。
const retryLines = new Set(['Read a second example.', 'Take another short break.']);
const rejectedOnce = new Set();
async function serveModel(request, response) {
  if (request.method !== 'POST' || request.url !== '/chat') { response.writeHead(404).end(); return; }
  let raw = '';
  for await (const chunk of request.setEncoding('utf8')) raw += chunk;
  const body = JSON.parse(raw);
  const data = JSON.parse(body.messages[1].content);
  const system = String(body.messages[0]?.content ?? '');
  const locale = /English|French|German|Spanish|Russian|Japanese|Korean/.exec(system)?.[0] ?? '';
  const traditional = system.includes('Traditional Chinese');
  if (!body.stream) {
    const unit = String(data.current ?? '').trim();
    const failBatch = Array.isArray(data.items) && data.items.some(item => retryLines.has(item.text));
    const failSingle = !system.includes('expressions') && retryLines.has(unit) && !rejectedOnce.has(unit);
    if (failBatch || failSingle) {
      if (failSingle) rejectedOnce.add(unit);
      response.writeHead(400, { 'Content-Type': 'application/json' }).end(JSON.stringify({ error: { message: 'fixture retry needed' } }));
      return;
    }
    const sample = data.current?.includes('Rubber Duck Thursdays');
    const focused = (data.current || '').toLowerCase().includes('deepseek harness');
    const foreign = /Translate only the value of current from [A-Za-z ]+ into (English|French|Spanish|German|Japanese|Korean|Russian)\./.exec(system)?.[1];
    if (unit === 'Waiting for an old translation.') await delay(1150);
    const subtitles = {
      'The red fox is running across the green field.': '红狐狸正跑过绿色的田野。',
      'Welcome to the library. We are going to learn a new language today.': '欢迎来到图书馆。今天我们将学习一门新语言。',
      'READING / 01': '阅读练习 01', 'READING / 02': '阅读练习 02',
      'A small beginning': '从小事开始', 'Finding your rhythm': '找到自己的节奏',
      'One clear sentence.': '一句清楚的话。', 'The next line.': '下一行。', 'Almost done.': '快结束了。', 'The end.': '结束了。',
      'Hello': '你好', 'Waiting for an old translation.': '过期译文。', 'Keep this line.': '保留这一句。',
    };
    const translation = foreign ? ({ English:'Hello', French:'Bonjour', Spanish:'Hola', German:'Hallo', Japanese:'こんにちは', Korean:'안녕하세요', Russian:'Привет' })[foreign]
      : subtitles[unit] ?? (unit === 'I can can peaches.' ? '我会把桃子做成罐头。' : focused ? 'DeepSeek 测试框架' : sample
      ? traditional ? '歡迎參加「橡皮鴨星期四」！這是一場輕鬆隨意的直播，我們會一起做專案、現場寫程式。'
        : '欢迎参加「橡皮鸭星期四」！这是一场轻松随意的直播，我们会一起做项目、现场写代码。'
      : traditional ? '這是一句測試譯文' : '这是一句测试译文');
    const phrases = [
      ['Rubber Duck Thursdays', '橡皮鸭星期四，这里指一个固定的直播活动。', '专有名词', '活动名可保留原文，再用中文说明内容。'],
      ['lighthearted', '轻松愉快的，形容氛围不严肃、没有压力。', '形容词', '用来描述轻松的谈话、气氛或娱乐节目。'],
      ['informal', '非正式的，指场合或方式比较随意。', '形容词', '和正式表达 formal 对照记忆。'],
      ['work on some projects', '做一些项目，这里指一起动手实践。', '动词短语', 'work on 表示花时间处理某件事。'],
      ['live coding', '现场写代码，观众可以看到编程过程。', '名词短语', 'live 在这里表示实时进行。'],
    ];
    const output = data.items ? { translations: data.items.map((item,index) => ({
      id: item.id, translation: item.text === 'A bank is nearby.' ? (index === 0 ? '附近有银行。' : '附近有河岸。') : translation,
    })) }
      : system.includes('expressions') ? { expressions: focused ? [{text:'deepseek harness',meaning:'DeepSeek 的评测工具，检查模型表现。',partOfSpeech:'名词短语',reason:'技术语境'}] : sample ? phrases.map(([text, meaning, partOfSpeech, reason]) => ({ text, meaning, partOfSpeech, reason })) : [] }
      : { translation };
    response.writeHead(200, { 'Content-Type': 'application/json' }).end(JSON.stringify({ choices: [{ message: { content: JSON.stringify(output) } }] }));
    return;
  }
  response.writeHead(200, { 'Content-Type': 'text/event-stream' });
  response.flushHeaders();
  const prompt = String(body.messages[0]?.content ?? '');
  const inspect = data.question?.includes('所点词在原文中的用法');
  if (inspect && data.term === 'delayed') await delay(1800);
  const explanations = {
    harness: ['测试框架', '名词，作短语的中心词。DeepSeek 限定了这套框架要测试的模型。', '马具，也可作动词表示利用'],
    deepseek: ['DeepSeek 模型', '专有名词，作前置修饰语，说明 harness 的测试对象。', '模型名称'],
    can: data.question?.includes('第 2 处') ? ['把水果装罐', '动词原形，前面是情态动词 can，后面接 peaches。', '能，罐头，装罐']
      : ['能、可以', '情态动词，修饰后面的动词 can。', '能，罐头，装罐'],
    lighthearted: ['轻松愉快的', '形容词，和 informal 一起修饰 stream，说明直播的氛围。', '愉快的，无忧无虑的'],
    bank: ['河岸', '名词，是 river bank 的中心词。', '银行，也可指河岸'],
    livre: ['书', '名词，作动词的宾语。', '书籍'],
  };
  const parts = inspect ? (()=>{
    const k = String(data.term).toLowerCase();
    if (!data.sentence?.includes(data.term) || data.passage || data.history?.length) return ['原句传递错误'];
    const [sense,role,general] = explanations[k] ?? ['模拟词义', locale+' 的本句用法', '常见词义'];
    return ['一句话：'+sense,'\n作用：'+role,'\n常见义：'+general];
  })() : data.passage
    ? ['一句话：这是原文问答的本机模拟回复。', '\n\n原文语言 ' + locale + '，译文为' + (traditional ? '繁體中文' : '简体中文') + '。', '\n\n全文长度 ' + data.passage.length + '，历史 ' + data.history.length + ' 轮。']
    : prompt.includes('French terms')
    ? ['一句话：法语术语说明。', '\n\n这是按法语', '生成的本机测试回答。', '\n\n讲解结束。']
    : prompt.includes('Japanese terms')
      ? ['一句话：日语术语说明。', '\n\n这是按日语', '生成的本机测试回答。', '\n\n讲解结束。']
      : ['一句话：注意力模型。', '\n\n这里的术语', '指原句中的技术概念。', '\n\n- 用于处理语言。', '\n- 支持并行。', '\n- 这是本地夹具。', '\n\n讲解结束。'];
  for (const content of parts) {
    if (response.destroyed) return;
    const frame = Buffer.from('data: ' + JSON.stringify({ choices: [{ delta: { content } }] }) + '\n\n');
    const split = frame.findIndex(byte => byte >= 0x80) + 1;
    response.write(frame.subarray(0, split));
    await delay(14);
    response.write(frame.subarray(split));
    if (data.term === 'Interrupted') { await delay(60); response.destroy(); return; }
    await delay(95);
  }
  response.end('data: [DONE]\n\n');
}

const [mode, certFile, keyFile, readyFile] = process.argv.slice(2);
if (mode === '--explain-tls') {
  const server = createHttpsServer({ cert: readFileSync(certFile), key: readFileSync(keyFile) }, (request, response) => {
    void serveModel(request, response).catch(() => response.destroy());
  });
  server.listen(0, '127.0.0.1', () => writeFileSync(readyFile, String(server.address().port)));
} else createServer((request, response) => {
  if (request.url?.startsWith('/update/')) { serveUpdate(request, response); return; }
  if (request.url?.startsWith('/fixture.vtt')) {
    response.writeHead(200, { 'Content-Type': 'text/vtt; charset=utf-8' });
    response.end(vtt);
    return;
  }
  response.writeHead(200, { 'Content-Type': 'text/html; charset=utf-8' });
  response.end(request.url?.startsWith('/video-track') ? trackPage : request.url?.startsWith('/video') ? video : page);
}).listen(18631, '127.0.0.1', () => console.log('fixture ready'));
