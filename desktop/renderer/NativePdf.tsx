import { useEffect, useRef, useState, type CSSProperties } from 'react';
import { getDocument, GlobalWorkerOptions, TextLayer, type PDFDocumentProxy } from 'pdfjs-dist';
import worker from 'pdfjs-dist/build/pdf.worker.min.mjs?url';
import { Icon } from '../../src/ui/Icons';
import { SpeechButton } from '../../src/ui/SpeechButton';
import { SentenceAnalysis } from '../../src/ui/SentenceAnalysis';
import { LANGUAGES } from '../../src/core/languages';
import { extractParagraphs, splitForTranslation, type Paragraph } from './pdf-paragraphs';
import '../../src/ui/floating.css';
import './native-pdf.css';

GlobalWorkerOptions.workerSrc = worker;
interface Palette { dark: boolean; accent: string; base: string; top?: string; far?: string; low?: string; edge?: string; target: string }
interface PageInfo { number: number; blocks: Paragraph[]; warning?: string }
interface Answer { text?: string; error?: string }
interface Plan { pages: PageInfo[]; count: number; chars: number; missing: number }
interface Job { controller: AbortController; whole: boolean }
const host = (window as unknown as { flowwordDesktop: {
  invoke(command: string, value?: object): Promise<any>;
  subscribe(callback: (data: { pdfTheme?: Palette }) => void): () => void;
}}).flowwordDesktop;
const options = [{ code: 'zh-CN', name: '简体中文' }, { code: 'zh-TW', name: '繁體中文' }, ...LANGUAGES];
const key = (page: number, index: number) => page + '-' + index;
const errorText = (error: unknown) => error instanceof Error && /[\u3400-\u9fff]/.test(error.message)
  ? error.message : '操作未完成，请重试';
const isText = (text: string) => /\p{L}/u.test(text);

async function readPage(pdf: PDFDocumentProxy, number: number): Promise<PageInfo> {
  try {
    const page = await pdf.getPage(number);
    const content = await page.getTextContent();
    const items = content.items.filter(item => 'str' in item);
    if (items.reduce((n, item) => n + item.str.length, 0) > 150000)
      return { number, blocks: [], warning: '本页文字超过 15 万字，请先拆分页面。' };
    const blocks = extractParagraphs(items, page.getViewport({ scale: 1 }).height);
    return blocks.some(block => isText(block.text)) ? { number, blocks }
      : { number, blocks, warning: '本页没有可选文字。扫描页可使用屏幕取词。' };
  } catch { return { number, blocks: [], warning: '本页文字无法读取。' }; }
}

async function translateText(text: string, source: string, target: string, signal: AbortSignal) {
  const parts: string[] = [];
  for (const chunk of splitForTranslation(text)) {
    signal.throwIfAborted();
    if (!isText(chunk)) { parts.push(chunk); continue; }
    const id = crypto.randomUUID();
    const cancel = () => { void host.invoke('pdf:stop', { id }).catch(() => {}); };
    signal.addEventListener('abort', cancel, { once: true });
    try {
      const reply = await host.invoke('pdf:translate', { id, text:chunk, source, target });
      signal.throwIfAborted();
      if (!reply?.translation) throw new Error('当前段落没有返回译文');
      parts.push(reply.translation);
    } finally { signal.removeEventListener('abort', cancel); }
  }
  return parts.join('');
}

interface OriginalProps {
  pdf: PDFDocumentProxy;
  info: PageInfo;
  focus: number;
  zoom: number;
  select(text: string): void;
  pick(index: number): void;
}

// Canvas 负责原版图文，透明文字层只做选区和段落命中。缩放、换页后丢弃上一轮绘制。
function Original({pdf,info,focus,zoom,select,pick}: OriginalProps) {
  const frame = useRef<HTMLDivElement>(null);
  const sheet = useRef<HTMLDivElement>(null);
  const [width,setWidth] = useState(0);
  const [failed,setFailed] = useState(false);
  useEffect(() => {
    const watch = new ResizeObserver(([entry]) => { if (entry) setWidth(Math.floor(entry.contentRect.width)); });
    watch.observe(frame.current!);
    return () => watch.disconnect();
  }, []);
  useEffect(() => {
    if (!width || !sheet.current) return;
    const dest = sheet.current;
    let cancelled = false, draw: { cancel(): void } | undefined, layer: TextLayer | undefined;
    setFailed(false);
    void (async () => {
      const page = await pdf.getPage(info.number);
      if (cancelled) return;
      const size = page.getViewport({ scale: 1 });
      const scale = width * zoom / size.width;
      const viewport = page.getViewport({scale});
      const ratio = Math.min(window.devicePixelRatio || 1, 2, Math.sqrt(8_000_000 / (viewport.width * viewport.height)));
      const canvas = document.createElement('canvas');
      canvas.width = Math.max(1, Math.floor(viewport.width * ratio));
      canvas.height = Math.max(1, Math.floor(viewport.height * ratio));
      const pageLayer = document.createElement('div');
      pageLayer.className = 'textLayer';
      pageLayer.style.setProperty('--total-scale-factor', String(scale * page.userUnit));
      dest.style.width = viewport.width + 'px';
      dest.style.height = viewport.height + 'px';
      dest.replaceChildren(canvas, pageLayer);
      const render = page.render({ canvas, viewport, transform:[ratio,0,0,ratio,0,0], background:'#fff' });
      draw = render;
      await render.promise;
      if (cancelled || !info.blocks.length) return;
      const content = await page.getTextContent();
      if (cancelled) return;
      layer = new TextLayer({ textContentSource:content, container:pageLayer, viewport });
      await layer.render();
      if (cancelled) return;
      const spans = layer.textDivs;
      info.blocks.forEach((block,index) => block.spans.forEach(position => {
        const span = spans[position];
        if (span) span.dataset.block = String(index);
      }));
      dest.dataset.rendered = String(info.number);
    })().catch(() => { if (!cancelled) setFailed(true); });
    return () => { cancelled = true; draw?.cancel(); layer?.cancel(); delete dest.dataset.rendered; };
  }, [pdf, info, width, zoom]);

  function takeSelection() {
    const selection = getSelection();
    if (!selection || selection.isCollapsed || !selection.rangeCount || !sheet.current?.contains(selection.getRangeAt(0).commonAncestorContainer)) return false;
    const text = selection.toString().trim();
    if (!text) return false;
    select(text);
    return true;
  }
  return <div ref={frame} className="np-frame">
    {failed && <p role="alert">原页绘制失败，仍可在右侧查看文字。</p>}
    <div ref={sheet} className="np-paper" aria-label={'原版第 ' + info.number + ' 页'}
      data-focus={focus} onKeyUp={takeSelection} onMouseUp={event => {
        if (event.button !== 0 || takeSelection()) return;
        const index = (event.target as HTMLElement).closest<HTMLElement>('[data-block]')?.dataset.block;
        if (index != null) pick(Number(index));
      }} />
  </div>;
}

export function NativePdf() {
  const [palette,setPalette] = useState<Palette>({ dark:true, base:'#202124',accent:'#83b3ff',target:'zh-CN' });
  const [fileName,setFileName] = useState('');
  const doc = useRef<PDFDocumentProxy | null>(null);
  const revision = useRef(0);
  const [total,setTotal] = useState(0);
  const [page,setPage] = useState(1);
  const [info,setInfo] = useState<PageInfo>();
  const [zoom,setZoom] = useState(1);
  const [source,setSource] = useState('auto');
  const [target,setTarget] = useState('zh-CN');
  const [focus,setFocus] = useState(-1);
  const [picked,setPicked] = useState('');
  const [selectionResult,setSelectionResult] = useState('');
  const [status,setStatus] = useState('');
  const [loading,setLoading] = useState(false);
  const [working,setWorking] = useState(false);
  const [saving,setSaving] = useState(false);
  const [plan,setPlan] = useState<Plan>();
  const [printing,setPrinting] = useState<PageInfo[]>([]);
  const [activeKey,setActiveKey] = useState('');
  const [,redraw] = useState(0);
  const pages = useRef(new Map<number,Promise<PageInfo>>());
  // 同一份文件切换译向后可切回来，重看已有段落不再发请求。
  const versions = useRef(new Map<string, Map<string,Answer>>());
  const directionKey = source + '→' + target;
  if (!versions.current.has(directionKey)) versions.current.set(directionKey,new Map());
  const answers = versions.current.get(directionKey)!;
  const job = useRef<Job | null>(null);
  const confirm = useRef<HTMLDialogElement>(null);
  const original = useRef<HTMLDivElement>(null);
  const translated = useRef<HTMLDivElement>(null);
  const from = useRef<HTMLDivElement | null>(null);
  const pageInput = useRef<HTMLInputElement>(null);
  const chosen = useRef(false);
  const initialized = useRef(false);
  const [linked,setLinked] = useState(true);
  const [savedCount,setSavedCount] = useState(0);
  const same = source === target;

  useEffect(() => {
    let alive = true;
    const apply = (value:Palette) => {
      if (!alive) return;
      setPalette(value);
      if (!initialized.current && !chosen.current) setTarget(value.target);
      initialized.current = true;
    };
    const unsubscribe = host.subscribe(event => { if (event.pdfTheme) apply(event.pdfTheme); });
    void host.invoke('pdf:theme').then(apply).catch(() => {});
    return () => {
      alive = false;
      unsubscribe();
      revision.current++;
      job.current?.controller.abort();
      void doc.current?.loadingTask.destroy();
    };
  }, []);

  function stop(message = '已停止，完成的译文已保留') {
    job.current?.controller.abort();
    job.current = null;
    setWorking(false); setActiveKey(''); setStatus(message);
  }
  function start(whole:boolean) {
    stop('');
    const current = {controller:new AbortController(),whole};
    job.current = current;
    setWorking(true);
    return current.controller.signal;
  }
  function select(text:string) {
    setPicked(text); setSelectionResult('');
    if (text) translated.current?.scrollTo(0,0);
  }
  function getPage(number:number) {
    let data = pages.current.get(number);
    if (!data) { data = readPage(doc.current!,number); pages.current.set(number,data); }
    return data;
  }
  async function jump(number:number) {
    if (!doc.current || number < 1 || number > total || saving) return;
    if (!job.current?.whole) stop('');
    select(''); setFocus(-1);setPage(number);setInfo(undefined);
    const version = ++revision.current;
    const data = await getPage(number);
    if (version === revision.current) setInfo(data);
  }
  useEffect(() => {
    if (!info) return;
    if (pageInput.current) pageInput.current.value = String(info.number);
    original.current?.scrollTo(0,0);translated.current?.scrollTo(0,0);
  }, [info]);

  async function open(file?:File) {
    if (!file || saving) return;
    if (file.size > 20 * 1024 * 1024 || !/\.pdf$/i.test(file.name)) {
      setStatus('请选择 20 MiB 以内的 PDF 文件');return;
    }
    const ticket = ++revision.current;
    stop('');setPlan(undefined);setLoading(true);
    let replacement: PDFDocumentProxy | undefined;
    try {
      replacement = await getDocument({data:new Uint8Array(await file.arrayBuffer()),enableXfa:false,useSystemFonts:true}).promise;
      if (ticket !== revision.current) { await replacement.loadingTask.destroy();return; }
      if (replacement.numPages>1000) throw new Error('当前支持 1,000 页以内的 PDF');
      const previous = doc.current;
      doc.current = replacement;
      pages.current.clear(); versions.current.clear(); setSavedCount(0); setFocus(-1);
      select('');setFileName(file.name);setPage(1);setZoom(1);
      setTotal(replacement.numPages);setInfo(undefined);
      void previous?.loadingTask.destroy();
      const data = await getPage(1);
      if (ticket === revision.current) setInfo(data);
    } catch (error) {
      if (replacement && doc.current !== replacement) void replacement.loadingTask.destroy();
      if (ticket === revision.current) setStatus(error instanceof Error && error.name === 'PasswordException' ? '文件已加密，请先用本机阅读器解锁。' : '无法打开 PDF，请检查格式或文件页数。');
    } finally { if (ticket === revision.current) setLoading(false); }
  }

  function changeLanguage(side:'source'|'target', value:string) {
    chosen.current = true;
    const next = side==='source' ? value + '→' + target : source + '→' + value;
    const restored = [...(versions.current.get(next)?.values() ?? [])].filter(row=>!!row.text).length;
    stop(restored ? '已恢复这个译向的 ' + restored + ' 段译文。' : '已更换语言，点击段落或选择全文翻译。');
    setPlan(undefined); select(''); setFocus(-1); setSavedCount(restored);
    if (side === 'source') setSource(value);else setTarget(value);
  }

  function syncScroll(sender:HTMLDivElement,other:HTMLDivElement|null) {
    if (!linked || !other || from.current === other) return;
    const range = sender.scrollHeight - sender.clientHeight;
    if (range <= 0) return;
    from.current = sender;
    other.scrollTop = sender.scrollTop / range * (other.scrollHeight - other.clientHeight);
    requestAnimationFrame(() => { if (from.current === sender) from.current = null; });
  }
  function locate(index:number, side:'left'|'right') {
    setFocus(index);
    const parent = side === 'left' ? translated.current : original.current;
    const row = parent?.querySelector<HTMLElement>('[data-block="' + index + '"]');
    row?.scrollIntoView({block:'nearest',inline:'nearest'});
  }
  async function prepareAll() {
    if (!doc.current || working || saving) return;
    const signal = start(true);
    const data:Plan = {pages:[],count:0,chars:0,missing:0};
    try {
      for (let n=1;n<=total;n++) {
        signal.throwIfAborted();
        setStatus('正在本机统计第 ' + n + ' / ' + total + ' 页');
        const item=await getPage(n);
        signal.throwIfAborted();
        data.pages.push(item);
        if (item.warning) data.missing++;
        item.blocks.forEach((block,i) => {
          if (!answers.get(key(n,i))?.text && isText(block.text)) { data.count++;data.chars+=block.text.length; }
        });
      }
      if (!data.count) { stop(data.missing===total ? '没有可翻译的文字，原页仍可阅读。' : '可用文字已全部翻译。'); return; }
      stop(''); setPlan(data);
    } catch (error) { if (!signal.aborted) stop(errorText(error)); }
  }

  useEffect(() => {
    const dialog = confirm.current;
    if (!dialog) return;
    if (plan && !dialog.open) dialog.showModal();
    if (!plan && dialog.open) dialog.close();
  },[plan]);

  async function run(rows: PageInfo[], index?:number, whole=false) {
    if (working || saving || same) return;
    const signal = start(whole);
    setPlan(undefined); select('');
    let count=0, failed=0, consecutive=0;
    try {
      for (const row of rows) {
        for (const [i,block] of row.blocks.entries()) {
          const id = key(row.number,i);
          if ((index!=null && index!==i) || answers.get(id)?.text || !isText(block.text)) continue;
          signal.throwIfAborted();
          setActiveKey(id);
          setStatus('正在翻译第 ' + row.number + ' 页 · 已完成 ' + count + ' 段');
          try {
            const value = await translateText(block.text,source,target,signal);
            signal.throwIfAborted();
            answers.set(id,{ text:value });
            setSavedCount(v=>v+1);
            count++; consecutive=0;
          } catch (error) {
            if (signal.aborted) return;
            failed++;consecutive++;
            const warning = errorText(error);
            answers.set(id,{error:warning});
            if (consecutive>=3 || /设置|开启|权限|额度|配置|授权|429|401|403/.test(warning)) throw error;
          }
          redraw(value => value+1);
        }
      }
      stop(failed ? '有 ' + failed + ' 段未完成，点击对应段落重试。'
        : (whole ? '全文翻译完成' : '翻译完成') + ' · 本次新增 ' + count + ' 段');
    } catch (error) { if (!signal.aborted) stop(errorText(error)); }
  }

  function pick(index:number,side:'left'|'right') {
    if (!info || saving) return;
    locate(index,side);
    if (working || same || !isText(info.blocks[index]?.text ?? '')) return;
    if (!answers.get(key(info.number,index))?.text) void run([info],index);
  }
  async function requestSelection() {
    if (!picked || picked.length>6000 || working || same) return;
    const signal = start(false);
    try {
      const text = await translateText(picked,source,target,signal);
      if (!signal.aborted) { setSelectionResult(text);stop(''); }
    } catch (error) { if (!signal.aborted) stop(errorText(error)); }
  }

  async function savePdf() {
    if (!savedCount || working || saving) return;
    setSaving(true);
    try {
      const rows = (await Promise.all(pages.current.values()))
        .filter(row => row.blocks.some((_,i) => answers.get(key(row.number,i))?.text))
        .sort((a,b)=>a.number-b.number);
      setPrinting(rows);setStatus('请选择保存目录，重名会自动编号。');
      await new Promise<void>(resolve => requestAnimationFrame(() => requestAnimationFrame(() => resolve())));
      await document.fonts.ready;
      const saved = await host.invoke('pdf:export',{ name:fileName });
      setStatus(saved.cancelled ? '已取消保存' : '已另存 ' + saved.file + ' · 已译内容来自 ' + rows.length + ' 页');
    } catch (error) { setStatus(errorText(error)); }
    finally { setPrinting([]); setSaving(false); }
  }

  const style = {
    '--pdf-accent': palette.accent, '--pdf-base':palette.base,
    '--pdf-bg':palette.top ? 'linear-gradient(110deg,' + palette.top + ', transparent 70%), linear-gradient(235deg,' + palette.far + ', transparent 65%),linear-gradient(90deg,'+palette.low+','+palette.edge+')' : palette.base,
  } as CSSProperties;
  const fileInput = <label className={'np-upload' + (total ? '' : ' primary')}>
    <Icon name="pdf" size={19}/>{total ? '更换文件' : '打开本地 PDF'}
    <input aria-label="打开本地PDF" type="file" accept=".pdf,application/pdf" disabled={saving || loading}
      onClick={event => {event.currentTarget.value='';}} onChange={e=>void open(e.currentTarget.files?.[0])}/>
  </label>;
  function languages(type:'source'|'target'){
    return <select aria-label={type==='source'?'PDF 原文语言':'PDF 译文语言'} value={type==='source'?source:target}
      disabled={saving || loading || !!plan} onChange={e=>changeLanguage(type,e.target.value)}>
      {type==='source'&&<option value="auto">自动识别</option>}
      {options.map(o=><option key={o.code} value={o.code}>{o.name}</option>)}
    </select>;
  }

  return <>
    <main className="np-reader" data-dark={palette.dark} style={style}>
      <header>
        <h1 title={fileName||undefined}>{fileName||'PDF 阅读'}</h1>
        {total>0&&<div className="np-tools">
          <button onClick={()=>void jump(page-1)} aria-label="上一页" disabled={page<=1||saving||loading}><Icon name="back"/></button>
          <input ref={pageInput} aria-label="跳到页码" inputMode="numeric" defaultValue={page} disabled={saving||loading}
            onKeyDown={e=>{if(e.key==='Enter'){const n=Number(e.currentTarget.value);if(Number.isInteger(n)&&n>=1&&n<=total)void jump(n);else e.currentTarget.value=String(page);}}}
            onBlur={e=>{e.currentTarget.value=String(page);}}/>
          <span>/ {total}</span>
          <button onClick={()=>void jump(page+1)} aria-label="下一页" disabled={page>=total||saving||loading}><Icon name="forward"/></button>
        </div>}
        {total>0&&fileInput}
      </header>
      {!total&&<section className="np-empty" onDragOver={e=>e.preventDefault()} onDrop={e=>{e.preventDefault();void open(e.dataTransfer.files[0]);}}>
        <div className="np-book" aria-hidden="true">
          <span><b>Aa</b><i/><i/><i/></span><span><b>文</b><i/><i/><i/></span>
        </div>
        <h2>原版与译文，左右对照</h2>
        <p>拖入 PDF，点一段就译一段，也可以翻译全文。</p>
        {fileInput}
        <small>本机打开 · 最多 20 MiB、1,000 页</small>
      </section>}
      {total>0&&<>
        <div className="np-toolbar">
          <div className="np-tools">{languages('source')}<Icon name="arrow"/>{languages('target')}</div>
          <div className="np-tools">
            {working?<button className="primary" onClick={()=>stop()}><Icon name="close"/>停止翻译</button>:<>
              <button disabled={!info||!!info.warning||same||saving||loading} onClick={()=>info&&void run([info])}>翻译本页</button>
              <button className="primary" disabled={same||saving||loading} onClick={()=>void prepareAll()}>全部翻译</button>
            </>}
            <button title="选择文件夹，保留原文件，只导出已翻译的页面" disabled={!savedCount||working||saving||loading} onClick={()=>void savePdf()}>另存译文 PDF</button>
          </div>
        </div>
        <div className="np-comparison">
          <section>
            <div className="np-bar">
              <strong>原版</strong>
              <div className="np-tools">
                <button aria-label="缩小" disabled={zoom<=.75} onClick={()=>setZoom(v=>v-.25)}>−</button>
                <button aria-label="适合宽度" onClick={()=>setZoom(1)}>{zoom===1?'适宽':Math.round(zoom*100)+'%'}</button>
                <button aria-label="放大" disabled={zoom>=2.5} onClick={()=>setZoom(v=>v+.25)}>＋</button>
              </div>
            </div>
            <div className="np-scroll np-original" ref={original} onScroll={e=>syncScroll(e.currentTarget,translated.current)}>
              {info&&doc.current&&<Original key={info.number} info={info} pdf={doc.current} zoom={zoom} focus={focus}
                select={value=>{ if (!job.current?.whole && !saving) {stop('');select(value);} }} pick={i=>pick(i,'left')}/>}
            </div>
          </section>
          <section>
            <div className="np-bar">
              <strong>译文</strong>
              <label><input type="checkbox" checked={linked} onChange={e=>setLinked(e.target.checked)}/>同步滚动</label>
            </div>
            <div className="np-scroll np-result" ref={translated} onScroll={e=>syncScroll(e.currentTarget,original.current)}>
              {picked&&<div className="np-picked fw-app" data-theme={palette.dark?'dark':'light'}>
                <div className="np-bar"><strong>选中内容</strong><button aria-label="关闭选文" onClick={()=>{if(!job.current?.whole)stop('');select('');}}><Icon name="close"/></button></div>
                <p>{picked}</p>
                <div className="np-tools"><button className="primary" disabled={picked.length>6000||working||same||saving} onClick={()=>void requestSelection()}>翻译选文</button>
                  <SpeechButton text={picked}/></div>
                {picked.length>6000&&<p>请选择 6,000 字符以内的内容。</p>}
                {selectionResult&&<p>{selectionResult}</p>}
                {picked.length<=1500&&<SentenceAnalysis key={picked} text={picked}/>}
              </div>}
              {info?.warning&&<p>{info.warning}</p>}
              {!info?.warning&&info?.blocks.map((block,i)=>{
                const id=key(info.number,i), answer=answers.get(id);
                return <button className="np-paragraph" key={id} data-block={i} data-focus={i===focus}
                  data-ready={!!answer?.text} onClick={()=>pick(i,'right')} aria-label={'第 '+(i+1)+' 段'}>
                  <small>{i+1}</small>
                  <span>{answer?.text??block.text}
                    {isText(block.text)&&!answer?.text&&<em>{activeKey===id?'翻译中…':answer?.error?'重试 · '+answer.error:'点击翻译'}</em>}
                  </span>
                </button>;
              })}
            </div>
          </section>
        </div>
        {focus>=0&&<style>{'.np-paper [data-block="'+focus+'"] {background: #ffce3d66;}'}</style>}
      </>}
      <footer role="status">{loading?'正在本机读取文件…':status || (same ? '原文和译文语言相同，请选择不同的语言。'
        : total ? '点击原文或右侧段落翻译 · 仅向所选服务发送要翻译的文字' : '原文件保存在本机。点击翻译后才会发送相应文字。')}</footer>
      <dialog ref={confirm} onCancel={()=>setPlan(undefined)}>
        {plan&&<>
          <h2>翻译整份 PDF？</h2>
          <p>共 {plan.pages.length} 页，待译 {plan.count} 段，约 {plan.chars.toLocaleString()} 字符。已译段落会跳过。</p>
          {plan.missing>0&&<p>{plan.missing} 页没有可提取的文字，将保留原页并跳过。</p>}
          <p>这些文字会发给你配置的翻译服务，可能产生费用。不会上传 PDF 文件。</p>
          <div className="np-tools">
            <button onClick={()=>setPlan(undefined)}>取消</button>
            <button className="primary" onClick={()=>void run(plan.pages,undefined,true)}>开始全文翻译</button>
          </div>
        </>}
      </dialog>
    </main>
    <article className="np-print">
      {printing.map(row=><section key={row.number}>
        <h1>{fileName.replace(/\.pdf$/i,'')} · 第 {row.number} 页</h1>
        {row.blocks.map((block,i)=><p key={i}>{answers.get(key(row.number,i))?.text ?? (isText(block.text)?'〔此段尚未翻译〕':block.text)}</p>)}
      </section>)}
    </article>
  </>;
}
