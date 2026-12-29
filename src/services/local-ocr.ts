import { browser } from 'wxt/browser';
import { createWorker } from 'tesseract.js';
import { IMAGE_LIMITS } from '../core/image-capture';
import type { OcrLineInput } from '../core/ocr-layout';

type OcrWorker = Awaited<ReturnType<typeof createWorker>>;
const WORKER_IDLE_MS = 20_000;
let idleWorker: OcrWorker | undefined;
const languageModels = { en: 'eng', fr: 'fra', de: 'deu', es: 'spa', ru: 'rus', ja: 'jpn', ko: 'kor' } as const;
type OcrCode = keyof typeof languageModels;
let idleLanguage: OcrCode = 'en';
const currentMode = new WeakMap<OcrWorker, string>();
let idleTimer: ReturnType<typeof setTimeout> | undefined;
let reusableWorkerBusy = false;

// 对高对比度横向截图检查有效字行，避免把单行韩文上方的笔画另识成一行。
function isSingleBand(canvas: HTMLCanvasElement): boolean {
  const { width, height } = canvas;
  if (width < height * 2 || height > 540) return false;
  const pixels = canvas.getContext('2d')?.getImageData(0, 0, width, height).data;
  if (!pixels) return false;
  let first = -1, last = -1, widestGap = 0;
  for (let y = 0; y < height; y++) {
    let ink = 0;
    for (let x = 0; x < width; x += 2) {
      if (pixels[(y * width + x) * 4]! < 145 && ++ink >= 4) break;
    }
    if (ink < 4) continue;
    if (first < 0) first = y;
    else widestGap = Math.max(widestGap, y - last - 1);
    last = y;
  }
  return first >= 0 && last - first >= 8 && widestGap <= Math.max(3, (last - first) * .08);
}

// recognizeLocalImage 识别本地canvas图片，canvas只能来自已校验截图裁剪，signal用于终止本次worker
// worker核心和eng训练数据全部指向扩展随包资源，禁用Blob脚本和持久训练缓存，不访问CDN
// keepWarm 用于桌面连续识别：短期复用空闲worker；有取消信号或遇到并发时用独立worker
export async function recognizeLocalImage(canvas: HTMLCanvasElement, signal?: AbortSignal, keepWarm = false, language: OcrCode = 'en'): Promise<{ text: string; confidence: number; lines: OcrLineInput[] }> {
  let worker: OcrWorker | undefined;
  let healthy = false;
  const reuse = keepWarm && !signal && !reusableWorkerBusy;
  if (reuse) {
    reusableWorkerBusy = true;
    clearTimeout(idleTimer);
    const prior = idleWorker;
    idleWorker = undefined;
    if (idleLanguage === language) worker = prior;
    else if (prior) await prior.terminate().catch(() => {});
  }
  // cancel 终止本次OCR计算，无参数，图片不写文件也不交翻译服务
  const cancel = () => { void worker?.terminate(); };
  try {
    if (signal?.aborted) throw new Error('图片识别已取消');
    signal?.addEventListener('abort', cancel, { once: true });
    if (!worker) {
      const base = browser.runtime.getURL('/'); const assets = new URL('ocr', base).href;
      const langPath = language === 'en' ? assets : new URL('native/ocr', base).href;
      worker = await createWorker(languageModels[language], 1, { workerPath: new URL('ocr/worker.min.js', base).href, corePath: assets, langPath, workerBlobURL: false, gzip: true, cacheMethod: 'none' });
      if (signal?.aborted) throw new Error('图片识别已取消');
    }
    const mode = language === 'en' ? '3' : language === 'ko' && isSingleBand(canvas) ? '7' : '6';
    if (currentMode.get(worker) !== mode) {
      await worker.setParameters({ tessedit_pageseg_mode: mode as import('tesseract.js').PSM, user_defined_dpi: '150' });
      currentMode.set(worker, mode);
    }
    const result = await worker.recognize(canvas, undefined, { blocks: true }); if (signal?.aborted) throw new Error('图片识别已取消');
    healthy = true;
    const text = result.data.text.replace(/\r/g, '').trim();
    if (!text || !(language === 'en' ? /[a-z]{2}/i : /\p{L}/u).test(text)) throw new Error('未识别到清晰文字，请调整框选或放大原图');
    if (text.length > IMAGE_LIMITS.text) throw new Error('识别文字过长，请缩小框选范围');
    const lines: OcrLineInput[] = [];
    for (const block of result.data.blocks ?? []) {
      for (const paragraph of block.paragraphs ?? []) {
        for (const line of paragraph.lines ?? []) {
          const clean = String(line.text ?? '').replace(/\r/g, '').trim();
          if (!clean) continue;
          const box = line.bbox;
          lines.push({
            text: clean,
            ...(box ? { left: box.x0, top: box.y0, width: Math.max(0, box.x1 - box.x0), height: Math.max(0, box.y1 - box.y0) } : {}),
          });
        }
      }
    }
    return { text, confidence: Math.max(0, Math.min(100, result.data.confidence)), lines };
  } finally {
    signal?.removeEventListener('abort', cancel);
    if (reuse) reusableWorkerBusy = false;
    if (reuse && healthy && worker) {
      idleLanguage = language;
      idleWorker = worker;
      idleTimer = setTimeout(() => {
        const expired = idleWorker;
        idleWorker = undefined;
        void expired?.terminate().catch(() => {});
      }, WORKER_IDLE_MS);
    } else await worker?.terminate();
  }
}
