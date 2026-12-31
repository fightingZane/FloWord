import { test, expect } from 'playwright/test';
import { resolve, sep } from 'node:path';
import { readFile } from 'node:fs/promises';

const root = resolve(process.env.FLOWORD_EXTENSION_DIR || '.output/chrome-mv3');
const origin = 'https://floword.invalid';
test.use({ headless: true, offline: true, viewport: { width: 360, height: 600 }, launchOptions: { args: ['--mute-audio'] } });

// 真实构建的扩展页面 + 内存里的消息接口。不会加载扩展、尝试连接桌面或访问浏览器资料。
test.beforeEach(async ({ page }) => {
  await page.route('**/*', async route => {
    const url = new URL(route.request().url());
    const file = resolve(root, '.' + url.pathname);
    if (url.origin !== origin || !file.startsWith(root + sep)) return route.abort();
    await route.fulfill({ path: file });
  });
  await page.addInitScript(() => {
    window.bridge = { ok:true, enabled:true, hasPermission:true, hostReady:true, connected:false };
    window.requests = [];
    window.opened = [];
    window.close = () => {};
    window.browser = {
      commands: { getAll: async () => [] },
      storage: { local: { get:async()=>({}), set:async()=>{} } },
      tabs: { query: async () => [], create: async ({url}) => window.opened.push(url) },
      runtime: {
        id:'fixture',
        onMessage: { addListener:()=>{}, removeListener:()=>{} },
        getURL: path => location.origin + path,
        getManifest: () => ({version:'0.10.3'}),
        sendMessage: async msg => {
          window.requests.push(msg);
          switch(msg.type) {
            case 'FLOWWORD_DESKTOP_BRIDGE_STATUS': return window.bridge;
            case 'FLOWWORD_REVIEW_SUMMARY': return {ok:true,count:3};
            case 'FLOWWORD_BOOK_QUERY': return {ok:true,total:0,entries:[]};
            case 'FLOWWORD_BOOK_SUMMARY': return {ok:true,total:0,videos:[]};
            case 'FLOWWORD_BOOK_EXPORT': return {ok:true,backup:{version:5,entries:[]}};
            default: throw Error(msg.type);
          }
        }
      }
    };
  });
});

test('中转进程单独运行时保持独立，桌面握手后显示已连并直达设置', async ({ page }, info) => {
  await page.goto(origin + '/popup.html');
  const link = page.locator('.desktop-link');
  await expect(link).toHaveText('独立使用');
  await page.evaluate(()=>{window.bridge.connected=true;});
  await expect(link).toHaveText('已连桌面版', {timeout:7000});
  await expect(page.locator('.book-local')).toContainText('独立保存');
  await page.screenshot({path:info.outputPath('popup.png'),fullPage:true});
  await link.click();
  expect(await page.evaluate(()=>window.opened)).toEqual([origin+'/settings.html?view=scope#desktop-bridge']);
  expect(await page.evaluate(()=>window.requests.some(m=>m.type.endsWith('_SET')))).toBe(false);
});

test('无法读状态时仍能查词本，不声称已连接', async ({ page }) => {
  await page.addInitScript(()=>{ window.addEventListener('DOMContentLoaded',()=>{ window.bridge={ok:false}; }); });
  await page.goto(origin+'/popup.html');
  await expect(page.locator('.desktop-link')).toHaveText('连接状态未知',{timeout:7000});
  await page.getByRole('button',{name:'如何合并？'}).click();
  expect(await page.evaluate(()=>window.opened)).toEqual([origin+'/wordbook.html#desktop-transfer']);
  await expect(page.locator('.popup-review')).toContainText('3');
});

test('合并链接展开两端操作说明，用户点击后才导出全部收藏', async ({ page }, info) => {
  await page.setViewportSize({width:1050,height:700});
  await page.goto(origin+'/wordbook.html#desktop-transfer');
  const help=page.locator('.book-transfer');
  await expect(help).toHaveJSProperty('open',true);
  await expect(help).toContainText('单词本 → 备份 → 导入备份');
  await expect(help).toContainText('不会自动同步');
  expect(await page.evaluate(()=>window.requests.some(m=>m.type==='FLOWWORD_BOOK_EXPORT'))).toBe(false);
  await page.screenshot({path:info.outputPath('transfer.png')});
  const download=page.waitForEvent('download');
  await help.getByRole('button').click();
  const file=await download;
  expect(file.suggestedFilename()).toBe('FloWord-单词本.json');
  expect(JSON.parse(await readFile(await file.path(),'utf8'))).toEqual({version:5,entries:[]});
  expect(await page.evaluate(()=>window.requests.filter(m=>m.type==='FLOWWORD_BOOK_EXPORT'))).toEqual([{type:'FLOWWORD_BOOK_EXPORT',query:{}}]);
});
