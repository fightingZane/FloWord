import { useEffect, useLayoutEffect, useState } from 'react';
import { browser } from 'wxt/browser';
import type { PageStatus, Settings } from '../../src/core/types';
import { DEFAULT_SETTINGS, readSettings, writeSetting } from '../../src/storage/settings';
import { FlowMark, Icon } from '../../src/ui/Icons';
import type { DesktopBridgeStatus } from '../../src/services/desktop-bridge';

type Connection = 'checking' | 'connected' | 'independent' | 'unknown';
const labels = { checking: '检查连接…', connected: '已连桌面版', independent: '独立使用', unknown: '连接状态未知' };

// 只读后台确认过的桌面握手状态。中转进程存活不代表桌面窗口已启动。
function useDesktopConnection() {
  const [connection, setConnection] = useState<Connection>('checking');
  useEffect(() => {
    let active = true;
    let timer: ReturnType<typeof setTimeout>;
    async function refresh() {
      if (!active) return;
      let timeout: ReturnType<typeof setTimeout> | undefined;
      try {
        const status: (DesktopBridgeStatus & { ok: boolean }) | null = await Promise.race([
          browser.runtime.sendMessage({ type: 'FLOWWORD_DESKTOP_BRIDGE_STATUS' }),
          new Promise<null>(resolve => { timeout = setTimeout(() => resolve(null), 2200); }),
        ]);
        if (active) setConnection(!status?.ok || typeof status.connected !== 'boolean' ? 'unknown'
          : status.enabled && status.hasPermission && status.hostReady && status.connected ? 'connected' : 'independent');
      } catch { if (active) setConnection('unknown'); }
      finally {
        clearTimeout(timeout);
        if (active) timer = setTimeout(refresh, 3000);
      }
    }
    void refresh();
    return () => { active = false; clearTimeout(timer); };
  }, []);
  return connection;
}

export function Popup() {
  const connection = useDesktopConnection();
  const [settings, setSettings] = useState<Settings>(DEFAULT_SETTINGS);
  const [page, setPage] = useState<PageStatus | null>(null);
  const [saving, setSaving] = useState(false);
  const [hint, setHint] = useState('正在连接当前页面');
  const [error, setError] = useState('');
  const [siteOrigin, setSiteOrigin] = useState('');
  const [due, setDue] = useState<string>('');
  const [imageKey, setImageKey] = useState('Alt+Shift+I');
  useLayoutEffect(() => { document.documentElement.dataset.theme = settings.appearance.panelTheme; }, [settings.appearance.panelTheme]);
  useEffect(() => { void browser.commands.getAll().then((commands) => { const command = commands.find((item) => item.name === 'flowword-image'); if (command) setImageKey(command.shortcut || ''); }).catch(() => {}); }, []);
  useEffect(() => { let active = true; void browser.runtime.sendMessage({ type: 'FLOWWORD_REVIEW_SUMMARY' }).then((response) => { if (active && response?.ok) setDue(response.capped ? '100+' : String(response.count)); }).catch(() => {}); return () => { active = false; }; }, []);

  useEffect(() => {
    let cancelled = false;
    async function initialize() {
      try {
        const saved = await readSettings();
        const [tab] = await browser.tabs.query({ active: true, currentWindow: true });
        if (cancelled) return;
        setSettings(saved);
        if (!tab?.id || !/^https?:\/\//.test(tab.url ?? '')) {
          setHint('打开英文网页或视频后启用FloWord');
          return;
        }
        if (!tab.url?.startsWith('https://www.youtube.com/')) setSiteOrigin(new URL(tab.url!).origin);
        try {
          const status = await browser.tabs.sendMessage(tab.id, { type: 'FLOWWORD_PING' }) as PageStatus;
          if (cancelled) return;
          setPage(status);
          setHint(!status.enabled ? '此网站已在「网站使用范围」中关闭' : status.isVideoPage ? '当前视频已就绪' : '当前网页已就绪 · 选中英文即可翻译');
        } catch {
          if (!cancelled) setHint(tab.url?.startsWith('https://www.youtube.com/') ? '首次安装后，请刷新页面再打开插件' : '授权此网站后，可使用划词翻译和视频字幕学习');
        }
      } catch {
        if (!cancelled) setError('设置读取失败，请关闭插件面板后重试');
      }
    }
    void initialize();
    return () => { cancelled = true; };
  }, []);

  async function resetPosition() {
    try {
      await writeSetting('position', DEFAULT_SETTINGS.position);
      setHint('悬浮球已回到右侧默认位置');
    } catch { setError('位置重置失败，请重试'); }
  }

  async function enableSite() {
    setSaving(true); setError('');
    try {
      const granted = await browser.permissions.request({ origins: [`${siteOrigin}/*`] });   // 只为用户选择的当前网站请求访问权限
      if (!granted) { setHint('没有授予网站权限'); return; }
      const response = await browser.runtime.sendMessage({ type: 'FLOWWORD_ENABLE_SITE', origin: siteOrigin });
      if (!response?.ok) throw new Error(response?.error || '站点启用失败');
      setHint('已授权此站，请刷新页面后选中英文或打开视频字幕');
    } catch (error) { setError(error instanceof Error ? error.message : '启用失败'); }
    finally { setSaving(false); }
  }

  // openPanel 优先在当前页悬浮面板打开，view选择模型或快捷词本，当前页不可用时改开独立页面
  async function openPanel(view: 'provider' | 'book' | 'scope') {
    try {
      const [tab] = await browser.tabs.query({ active: true, currentWindow: true });
      if (!tab?.id) throw new Error('请先打开英文网页或视频');
      const result = await browser.tabs.sendMessage(tab.id, { type: 'FLOWWORD_PANEL_OPEN', view });
      if (!result?.ok) throw new Error(result?.error || '请先开启FloWord并刷新页面');
      window.close();
    } catch {
      // 当前页没有悬浮面板时直接打开独立页面，不要求先授权网站
      await browser.tabs.create({ url: browser.runtime.getURL(view === 'book' ? '/wordbook.html' : '/settings.html') + (view === 'book' ? '' : `?view=${view === 'scope' ? 'scope' : 'model'}`) });
      window.close();
    }
  }

  // 嵌入网页的设置不显示桌面连接，必须进入扩展自己的完整页。
  async function openDesktopGuide(book: boolean) {
    try {
      const url = book ? browser.runtime.getURL('/wordbook.html') + '#desktop-transfer'
        : browser.runtime.getURL('/settings.html') + '?view=scope#desktop-bridge';
      await browser.tabs.create({ url });
      window.close();
    } catch { setError('打开失败，请重新打开扩展后重试。'); }
  }

  // openScope 优先在当前悬浮框打开总设置，未启用网站时使用扩展来源入口完成授权
  async function openScope() {
    try { const [tab] = await browser.tabs.query({ active: true, currentWindow: true }); if (!tab?.id) throw new Error(); const response = await browser.tabs.sendMessage(tab.id, { type: 'FLOWWORD_PANEL_OPEN', view: 'scope' }); if (!response?.ok) throw new Error(); window.close(); }
    catch { await browser.tabs.create({ url: browser.runtime.getURL('/settings.html') + '?view=scope' }); }
  }

  async function openReader(mode: 'bilingual' | 'chinese' | 'paragraph') {
    try {
      const [tab] = await browser.tabs.query({ active: true, currentWindow: true });
      if (tab?.id === undefined) throw new Error('没有可翻译的网页');
      const result = await browser.tabs.sendMessage(tab.id, { type: 'FLOWWORD_PAGE_READER', mode });
      if (!result?.ok) throw new Error(result?.error || '请先授权并开启此网站');
      window.close();
    } catch (failure) { setError(failure instanceof Error ? failure.message : '网页阅读模式未开启'); }
  }
  const host = siteOrigin ? new URL(siteOrigin).host : page ? 'youtube.com' : '';
  return <main className="popup">
    <header><span className="logo"><FlowMark size={23} /></span><span className="wordmark">FloWord</span><span className="version">{browser.runtime.getManifest().version}</span>
      <button type="button" className="desktop-link" data-state={connection} title="查看桌面连接设置"
        onClick={() => void openDesktopGuide(false)}><span aria-live="polite">{labels[connection]}</span><Icon name="settings" size={14} /></button>
    </header>
    <p className="page-hint" role="status"><span data-connected={Boolean(page?.enabled)} />{host && <b>{host}</b>}{hint}</p>
    {siteOrigin && !page && <button type="button" className="fw-primary popup-wide" disabled={saving} onClick={() => void enableSite()}>在此网站启用 · {siteOrigin}</button>}
    {error && <p className="error" role="alert">{error}</p>}
    {due && <button type="button" className={`popup-wide popup-review${due === '0' ? '' : ' fw-primary'}`} aria-label={`今日待复习 ${due} · 开始复习`} onClick={() => void browser.tabs.create({ url: browser.runtime.getURL('/wordbook.html') + '?review=1' })}><Icon name="review" size={18} /><span>今日待复习</span><strong>{due}</strong></button>}
    <div className="popup-grid">
      <button type="button" aria-label="打开单词本" onClick={() => void openPanel('book')}><Icon name="book" size={21} /><span>单词本</span></button>
      <button type="button" aria-label={`框选图片翻译${imageKey ? ` · ${imageKey}` : ''}`} title={imageKey || '未绑定快捷键'} onClick={() => void browser.runtime.sendMessage({ type: 'FLOWWORD_IMAGE_START' }).then((response) => { if (!response?.ok) setError(response?.error || '图片框选启动失败'); else window.close(); })}><Icon name="crop" size={21} /><span>框选图片</span></button>
      <button type="button" aria-label="打开本地PDF文字阅读" onClick={() => void browser.runtime.sendMessage({ type: 'FLOWWORD_PDF_OPEN' })}><Icon name="pdf" size={21} /><span>本地 PDF</span></button>
    </div>
    <div className="book-local"><span>扩展与桌面词本独立保存</span>
      <button type="button" onClick={() => void openDesktopGuide(true)}>如何合并？</button>
    </div>
    <footer>
      {page && <details className="howto"><summary>网页阅读</summary><div><button type="button" onClick={event => { if (event.isTrusted) void openReader('bilingual'); }}>双语网页</button><button type="button" onClick={event => { if (event.isTrusted) void openReader('chinese'); }}>仅显示译文</button><button type="button" onClick={event => { if (event.isTrusted) void openReader('paragraph'); }}>段落悬停翻译</button></div></details>}
      <button type="button" onClick={() => void openScope()}><Icon name="globe" size={18} /><span>总设置 · 网站使用范围</span></button>
      <button type="button" onClick={() => void openPanel('provider')}><Icon name="settings" size={18} /><span>云端模型与快捷键设置</span></button>
      <button type="button" onClick={() => void resetPosition()}><Icon name="refresh" size={18} /><span>重置悬浮球位置</span></button>
    </footer>
    <details className="howto" open={!page}><summary>怎么用</summary><ol><li>选中网页英文，或打开视频的 <b>English 字幕</b></li><li>点击「翻译」，或点击悬浮球暂停视频</li><li>收藏值得记住的词句，进入词本复习</li></ol><p>右键悬浮球配置外观{imageKey && <> · 框选图片 <kbd>{imageKey}</kbd></>}</p></details>
  </main>;
}
