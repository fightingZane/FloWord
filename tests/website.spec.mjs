import { test, expect } from 'playwright/test';
import { pathToFileURL } from 'node:url';
import { resolve } from 'node:path';

const site = process.env.FLOWORD_WEBSITE_DIR
  ? pathToFileURL(resolve(process.env.FLOWORD_WEBSITE_DIR, 'index.html')).href
  : new URL('../website/index.html', import.meta.url).href;

test.use({ offline: true });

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

test('离线播放和预览使用包内资源', async ({ page }) => {
  const errors = [];
  page.on('pageerror', err => errors.push(err.message));
  await page.locator('.play').click();
  await expect.poll(() => page.locator('#sentence').evaluate(audio => audio.currentTime)).toBeGreaterThan(0);
  await page.locator('#loop').click();
  await expect(page.locator('#sentence')).toHaveJSProperty('loop', true);
  await page.locator('[data-open="preview"]').click();
  await expect(page.locator('#sentence')).toHaveJSProperty('paused', true);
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

  test('点空白收起，填空可纠错和返回，安装说明可切换', async ({ page }) => {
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
    for (const width of [320, 390, 768]) {
      await page.setViewportSize({ width, height: 800 });
      expect(await page.evaluate(() => document.documentElement.scrollWidth)).toBeLessThanOrEqual(width);
    }
  });
});
