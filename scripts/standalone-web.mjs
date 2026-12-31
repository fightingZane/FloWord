// 在独立输出目录构建，避免改动浏览器正在加载的 .output 和桌面版正在使用的网页文件。
import { build as buildExtension } from 'wxt';
import { build as buildWeb } from 'vite';
import { copyFile, mkdir } from 'node:fs/promises';
import { join, resolve } from 'node:path';

if (!process.argv[2]) throw new Error('缺少构建目录');
const stage = resolve(process.argv[2]);
const web = join(stage, 'web');
const extensions = join(stage, 'extensions');
await mkdir(extensions);
await buildExtension({ browser: 'chrome', manifestVersion: 3, outDir: extensions });
await buildWeb({ configFile: 'desktop/vite.config.mjs', build: { outDir: web, emptyOutDir: false } });
await mkdir(join(web, 'content-scripts'), { recursive: true });
await copyFile(join(extensions, 'chrome-mv3/content-scripts/flowword.css'), join(web, 'content-scripts/flowword.css'));
