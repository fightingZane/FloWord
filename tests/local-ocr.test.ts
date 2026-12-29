import { afterEach, expect, it, vi } from 'vitest';
import type { createWorker as createTesseractWorker } from 'tesseract.js';

vi.mock('wxt/browser', () => ({ browser: { runtime: { getURL: () => 'https://fixture.test/' } } }));
vi.mock('tesseract.js', () => ({ createWorker: vi.fn() }));

import { createWorker } from 'tesseract.js';

const create = vi.mocked(createWorker);
const canvas = {} as HTMLCanvasElement;
const recognized = { data: { text: 'Fixed fixture', confidence: 90, blocks: [] } };

function worker() {
  return {
    setParameters: vi.fn().mockResolvedValue(undefined),
    recognize: vi.fn().mockResolvedValue(recognized),
    terminate: vi.fn().mockResolvedValue(undefined),
  };
}

type Worker = Awaited<ReturnType<typeof createTesseractWorker>>;

afterEach(async () => {
  await vi.runOnlyPendingTimersAsync();
  vi.useRealTimers();
  vi.resetModules();
  create.mockReset();
});

it('reuses a desktop worker for successive images and releases it on idle', async () => {
  vi.useFakeTimers();
  const engine = worker();
  create.mockResolvedValue(engine as unknown as Worker);
  const { recognizeLocalImage } = await import('../src/services/local-ocr');

  const first = await recognizeLocalImage(canvas, undefined, true);
  await vi.advanceTimersByTimeAsync(19_999);
  expect(await recognizeLocalImage(canvas, undefined, true)).toEqual(first);
  expect(create).toHaveBeenCalledTimes(1);
  expect(engine.recognize).toHaveBeenCalledTimes(2);
  expect(engine.setParameters).toHaveBeenCalledTimes(1);
  expect(engine.terminate).not.toHaveBeenCalled();

  await vi.advanceTimersByTimeAsync(20_000);
  expect(engine.terminate).toHaveBeenCalledTimes(1);
});

it('按语言复用 Windows 本机识别器，换语种时释放旧模型，日语不受英文规则过滤', async () => {
  vi.useFakeTimers();
  const english = worker();
  const japanese = worker();
  japanese.recognize.mockResolvedValue({ data: { ...recognized.data, text: '毎日勉強します。' } });
  create.mockResolvedValueOnce(english as unknown as Worker).mockResolvedValueOnce(japanese as unknown as Worker);
  const { recognizeLocalImage } = await import('../src/services/local-ocr');
  await recognizeLocalImage(canvas, undefined, true, 'en');
  expect((await recognizeLocalImage(canvas, undefined, true, 'ja')).text).toBe('毎日勉強します。');
  await recognizeLocalImage(canvas, undefined, true, 'ja');
  expect(english.terminate).toHaveBeenCalledTimes(1);
  expect(japanese.setParameters).toHaveBeenCalledTimes(1);
  expect(create).toHaveBeenCalledTimes(2);
  expect(create).toHaveBeenLastCalledWith('jpn', 1, expect.objectContaining({ langPath: 'https://fixture.test/native/ocr' }));
});

it('uses a separate worker for concurrent jobs and discards a failed desktop worker', async () => {
  vi.useFakeTimers();
  const failing = worker();
  const concurrent = worker();
  const replacement = worker();
  let fail!: (error: Error) => void;
  failing.recognize.mockImplementationOnce(() => new Promise((_, reject) => { fail = reject; }));
  create.mockResolvedValueOnce(failing as unknown as Worker)
    .mockResolvedValueOnce(concurrent as unknown as Worker)
    .mockResolvedValueOnce(replacement as unknown as Worker);
  const { recognizeLocalImage } = await import('../src/services/local-ocr');

  const failure = expect(recognizeLocalImage(canvas, undefined, true)).rejects.toThrow('worker failure');
  await recognizeLocalImage(canvas, undefined, true);
  expect(concurrent.terminate).toHaveBeenCalledTimes(1);
  fail(new Error('worker failure'));
  await failure;
  expect(failing.terminate).toHaveBeenCalledTimes(1);

  await recognizeLocalImage(canvas, undefined, true);
  expect(replacement.recognize).toHaveBeenCalledTimes(1);
  expect(create).toHaveBeenCalledTimes(3);
});
