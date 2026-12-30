import { browser } from 'wxt/browser';
import { isTextLanguage, type TextDirection } from '../../src/core/translation-direction';
import { effectiveProvider } from '../../src/services/learning-background';
import { requestCloud } from '../../src/services/cloud';
import { requestCodex } from '../../src/services/codex-cli';
import { requestTranslation, splitTranslation } from '../../src/services/translation';
import { RequestScheduler } from '../../src/services/request-scheduler';
import type { ProviderConfig } from '../../src/storage/provider';

// 桌面上的临时互译共用原有服务和授权。只在内存复用近期译文，不把字幕或 PDF 正文写进查询历史。
const recent = new Map<string, string>();
let cacheHits = 0;
export function translationHits(clear = false) { if(clear) cacheHits=0; return cacheHits; }
const requests = new Map<string, AbortController>();
// 当前句与两条预译需要三个槽位，另外保留两个前台位置，避免第二条预译被调度器跳过。
const scheduler = new RequestScheduler(5, 16);
let basicQueue = Promise.resolve();
export function clearTextTranslations() {
  for (const request of requests.values()) request.abort();
  recent.clear();
}

async function translate(config: ProviderConfig, text: string, pair: TextDirection, signal: AbortSignal) {
  signal.throwIfAborted();
  if (config.mode === 'cloud') return (await requestCloud(config, text, [], 'translate', fetch, signal, undefined, pair)).translation;
  if (config.mode === 'codex-cli') return (await requestCodex(config, text, [], 'translate', fetch, signal, pair)).translation;
  if (config.mode !== 'mymemory') throw new Error('请在翻译服务中启用联网翻译');
  const chunks = splitTranslation(text, pair.source);
  const runs: string[] = [];
  for (const chunk of chunks) {
    const next = basicQueue.then(async () => {
      signal.throwIfAborted();
      if ((await effectiveProvider()).mode !== 'mymemory') throw new Error('翻译服务已切换');
      return requestTranslation(chunk, fetch, signal, pair);
    });
    basicQueue = next.catch(() => undefined).then(() => new Promise<void>(resolve => setTimeout(resolve, 250)));
    runs.push(await next);
  }
  return runs.join(/^(zh-|ja|ko)/.test(pair.target) ? '' : ' ');
}

export async function handleTextTranslation(message: Record<string, unknown>) {
  const { requestId, source, target } = message;
  if (typeof requestId !== 'string' || !/^[a-zA-Z0-9-]{1,80}$/.test(requestId)) throw new Error('翻译请求编号无效');
  if (message.type === 'DESKTOP_TRANSLATE_CANCEL') {
    requests.get(requestId)?.abort();
    return { ok: true };
  }
  const text = typeof message.text === 'string' ? message.text.trim() : '';
  if (!text || text.length > 6000 || !isTextLanguage(source) || !isTextLanguage(target) || source === target)
    throw new Error('请检查原文和翻译方向');
  if (requests.has(requestId)) throw new Error('翻译请求重复');
  const control = new AbortController();
  requests.set(requestId, control);
  try {
    const config = await effectiveProvider();
    if (config.mode === 'off') throw new Error('请先在设置中开启联网翻译');
    if (config.mode !== 'mymemory') {
      if (!config.apiKey) throw new Error('请先配置翻译服务');
      if (!await browser.permissions.contains({ origins: [new URL(config.endpoint).origin + '/*'] })) throw new Error('请先授权翻译服务地址');
    }
    control.signal.throwIfAborted();
    const key = JSON.stringify([config.mode,config.endpoint,config.model,config.protocol,source,target,text]);
    const cached = recent.get(key);
    if (cached) { cacheHits++; return { ok: true, translation: cached, cached: true }; }
    const result = await scheduler.run(async () => {
      const latest = await effectiveProvider();
      if (latest.mode !== config.mode || latest.endpoint !== config.endpoint || latest.apiKey !== config.apiKey ||
          latest.model !== config.model || latest.protocol !== config.protocol) throw new Error('翻译设置已变化，请重试');
      return translate(config, text, { source, target }, control.signal);
    }, message.prefetch === true ? 'prefetch' : 'foreground', control.signal);
    control.signal.throwIfAborted();
    if (result && typeof result === 'object' && result.skipped) return { ok: false, skipped: true };
    if (typeof result !== 'string' || !result.trim()) throw new Error('未收到有效译文');
    if (recent.size >= 256) recent.delete(recent.keys().next().value!);
    recent.set(key, result);
    return { ok: true, translation: result, cached: false };
  } catch (error) {
    if (control.signal.aborted) return { ok: false, cancelled: true, error: '已停止翻译' };
    throw error;
  } finally {
    requests.delete(requestId);
  }
}
