import { test, expect } from 'playwright/test';
import { pathToFileURL } from 'node:url';
import { resolve } from 'node:path';

const site = process.env.FLOWORD_WEBSITE_DIR
  ? pathToFileURL(resolve(process.env.FLOWORD_WEBSITE_DIR, 'index.html')).href
  : new URL('../website/index.html', import.meta.url).href;

test.use({ offline: true, headless: true, launchOptions: { args: ['--mute-audio'] } });

test.beforeEach(async ({ page }) => {
  await page.goto(site);
  await expect(page.locator('.sky img')).toHaveJSProperty('complete', true);
  await expect.poll(() => page.locator('.sky img').evaluate(img => img.naturalWidth)).toBeGreaterThan(1000);
});

test('点词、移开、换词与键盘操作不会挪动原句', async ({ page }) => {
  const word = page.getByRole('button', { name: 'journey', exact: true });
  const tip = page.locator('#word-tip');
  await page.evaluate(() => document.fonts.ready);
  const original = await word.boundingBox();
  await word.hover();
  await expect(tip).toBeHidden();
  await word.click();
  await expect(tip).toContainText('旅程');
  await tip.hover();
  await page.waitForTimeout(230);
  await expect(tip).toBeVisible();
  await page.mouse.move(1, 1);
  await expect(tip).toBeHidden();
  for (const target of await page.locator('#reading .phrase button').all()) {
    await target.click();
    await expect(tip.locator('strong')).toHaveText(await target.textContent());
  }
  await page.keyboard.press('Escape');
  await expect(tip).toBeHidden();
  await word.focus();
  await page.keyboard.press('Enter');
  await expect(tip).toBeVisible();
  await page.keyboard.press('Escape');
  expect(await word.boundingBox()).toEqual(original);
});

test('七个词均可点读，切换词条会停止上一条朗读', async ({ page }) => {
  // 页面初始化时会取得 speechSynthesis，重载时提前注入离线语音。
  await page.addInitScript(() => {
    window.spoken = [];
    window.cancelled = 0;
    const voices = Object.assign(new EventTarget(), {
      getVoices: () => [{lang:'en-GB',localService:false},{lang:'en-US',localService:true}],
      speak: job => window.spoken.push([job.text,job.lang]),
      cancel: () => window.cancelled++,
    });
    Object.defineProperty(window, 'speechSynthesis', {value:voices});
    Object.defineProperty(window, 'SpeechSynthesisUtterance', {value:class { constructor(text){this.text=text;} }});
  });
  await page.reload();
  for (const word of await page.locator('#reading .phrase button').all()) {
    const key = (await word.textContent()).toLowerCase();
    await word.click();
    await page.getByRole('button', {name:'听 '+key+' 的发音'}).click();
    if (key==='journey') await expect.poll(()=>page.locator('#pronunciation').evaluate(a=>a.currentTime)).toBeGreaterThan(0);
    else expect(await page.evaluate(()=>window.spoken.at(-1))).toEqual([key,'en-US']);
  }
  await page.locator('.translation').click();
  expect(await page.evaluate(()=>window.cancelled)).toBe(6);
});

test('自包含版和扩展可直接下载，宣传片、五个示例与风景模式可用', async ({ page }, info) => {
  const errors = [];
  page.on('pageerror', err => errors.push(err.message));
  const download = await page.locator('.pill.primary').getAttribute('href');
  const release = 'https://github.com/fightingZane/FloWord/releases/download/v0.11.0-standalone.20261231/';
  expect(download).toBe(release + 'FloWord-0441aa42-win-x64-standalone.zip');
  const extension = release + 'FloWord-extension-0.10.3-379edc17.zip';
  await expect(page.locator('.actions a').last()).toHaveAttribute('href', extension);
  await expect(page.locator('#extension-steps a').first()).toHaveAttribute('href', extension);
  await expect(page.getByRole('link', {name:/看宣传片/})).toHaveAttribute('href','https://fightingzane.github.io/FloWord/#watch');
  await expect(page.locator('#windows-steps a').first()).toHaveAttribute('href',download);
  await expect(page.locator('#public-version')).toContainText('x64 自包含版');
  await page.screenshot({path:info.outputPath('homepage.png')});
  await page.locator('.play').click();
  await expect.poll(() => page.locator('#sentence').evaluate(audio => audio.currentTime)).toBeGreaterThan(0);
  await page.locator('#loop').click();
  await expect(page.locator('#sentence')).toHaveJSProperty('loop', true);
  await page.locator('nav [data-open="preview"]').click();
  await expect(page.locator('#sentence')).toHaveJSProperty('paused', true);
  const sample = page.locator('#preview');
  await expect(sample.locator('#preview-demos .release-note')).toContainText('自包含版');
  await page.locator('#movie-size').fill('28');
  await expect(page.locator('.movie-line')).toHaveCSS('font-size','28px');
  await sample.screenshot({path:info.outputPath('captions.png')});
  await page.locator('#movie-mode').click();
  await expect(page.locator('.movie-line')).toHaveAttribute('data-cinema','false');
  await page.locator('[data-demo="document"]').click();
  await page.locator('.fragment').first().click();
  await expect(page.locator('#translated-count')).toContainText('1 / 2');
  await page.locator('#ask-example').click();
  await expect(page.locator('#ask-answer')).toContainText('最后一段');
  await sample.screenshot({path:info.outputPath('pdf.png')});
  await page.locator('[data-demo="dictionary"]').click();
  await page.locator('.word-picks button').last().click();
  await expect(page.locator('.library mark')).toHaveText('step');
  await sample.screenshot({path:info.outputPath('dictionary.png')});
  await page.locator('[data-demo="recall"]').click();
  await page.locator('.study-answers button').nth(1).click();
  await expect(page.locator('.study [role=status]')).toContainText('答对');
  await page.locator('[data-demo="guide"]').click();
  await page.locator('.guide-choices button').nth(2).click();
  await expect(page.locator('.guide [role=status]')).toContainText('Ollama');
  await sample.screenshot({path:info.outputPath('guide.png')});
  await page.locator('#preview-mode').click();
  for (const key of ['home', 'live', 'pdf', 'review', 'words']) {
    await page.locator('[data-shot="' + key + '"]').click();
    await page.locator('.shot img').evaluate(img => img.decode());
    await expect(page.locator('.shot img')).toHaveAttribute('src', 'assets/' + key + (key === 'pdf' ? '.jpg' : '.png'));
  }
  await page.keyboard.press('Escape');
  await page.locator('.watch').click();
  for (const key of ['lake', 'desk', 'summit', 'hills']) {
    await page.locator('[data-view="' + key + '"]').click();
    await expect(page.locator('.scene.current')).toHaveAttribute('data-scene', key);
  }
  await expect(page.locator('.sky canvas')).toHaveCount(1);
  await page.keyboard.press('Escape');
  await expect(page.locator('.sky canvas')).toHaveCount(0);
  expect(errors).toEqual([]);
});

test.describe('触屏', () => {
  test.use({ viewport: { width: 390, height: 844 }, hasTouch: true, reducedMotion: 'reduce' });

  test('点空白收起，填空可纠错和返回，安装说明可切换', async ({ page }, info) => {
    await page.locator('.key-word').tap();
    await expect(page.locator('#word-tip')).toBeVisible();
    await page.locator('.translation').tap();
    await expect(page.locator('#word-tip')).toBeHidden();
    await page.locator('#practice').tap();
    await page.locator('.choices button').first().tap();
    await expect(page.locator('#feedback')).toContainText('再试');
    await page.locator('.choices button').nth(1).tap();
    await expect(page.locator('#feedback')).toContainText('答对');
    await page.locator('#practice').tap();
    await expect(page.locator('#reading')).toBeVisible();
    await page.locator('[data-open="extension"]').tap();
    await expect(page.locator('#extension-steps')).toBeVisible();
    await page.locator('[data-platform="windows"]').tap();
    await expect(page.locator('#windows-steps')).toBeVisible();
    await page.locator('#install .close').tap();
    await page.locator('nav [data-open="preview"]').tap();
    await page.locator('[data-demo="recall"]').tap();
    await page.screenshot({path:info.outputPath('mobile.png')});
    for (const width of [320, 390, 768]) {
      await page.setViewportSize({ width, height: 800 });
      expect(await page.evaluate(() => document.documentElement.scrollWidth)).toBeLessThanOrEqual(width);
      for (const tab of await page.locator('[data-demo]').all()) {
        await tab.tap();
        expect(await page.locator('#preview').evaluate(node=>node.scrollWidth-node.clientWidth)).toBeLessThanOrEqual(1);
      }
    }
  });
});
