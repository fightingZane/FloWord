import { useEffect, useRef, useState, type CSSProperties } from 'react';
import { getDocument, GlobalWorkerOptions, TextLayer, type PDFDocumentProxy } from 'pdfjs-dist';
import worker from 'pdfjs-dist/build/pdf.worker.min.mjs?url';
import { Icon } from '../../src/ui/Icons';
import { SpeechButton } from '../../src/ui/SpeechButton';
import { SentenceAnalysis } from '../../src/ui/SentenceAnalysis';
import { LANGUAGES } from '../../src/core/languages';
import { splitForTranslation } from './pdf-paragraphs';
import '../../src/ui/floating.css';
import './native-pdf.css';
import { readingBlocks, type ReadingBlock } from './pdf-reading';
import { ReaderHeader, ReadingRows, useReadingStyle } from './PdfReading';
import { rectangle, relative, selectedRegion, type Point, type Question } from './pdf-region';
import { identifyPdf, loadPdf, savePdfProgress, forgetPdf, type SavedPage } from './pdf-memory';
import { wordAt, containingSentence, matchingParagraphs } from './pdf-study';

GlobalWorkerOptions.workerSrc = worker;
interface Palette { dark: boolean; accent: string; base: string; top?: string; far?: string; low?: string; edge?: string; target: string }
interface PageInfo { number: number; blocks: ReadingBlock[]; warning?: string }
interface Answer { text?: string; error?: string }
interface Plan { pages: PageInfo[]; count: number; chars: number; missing: number }
interface Job { controller: AbortController; whole: boolean }
const host = (window as unknown as { flowwordDesktop: {
  invoke(command: string, value?: object): Promise<any>;
  subscribe(callback: (data: { pdfTheme?: Palette }) => void): () => void;
}}).flowwordDesktop;
const options = [{ code: 'zh-CN', name: '简体中文' }, { code: 'zh-TW', name: '繁體中文' }, ...LANGUAGES];
const errorText = (error: unknown) => error instanceof Error && /[\u3400-\u9fff]/.test(error.message)
  ? error.message : '操作未完成，请重试';
const isText = (text: string) => /\p{L}/u.test(text);

async function readPage(pdf: PDFDocumentProxy, number: number, saved: ReadonlySet<string>): Promise<PageInfo> {
  try {
    const page = await pdf.getPage(number);
    const content = await page.getTextContent();
    const items = content.items.filter(item => 'str' in item);
    if (items.reduce((n, item) => n + item.str.length, 0) > 150000)
      return { number, blocks: [], warning: '本页文字超过 15 万字，请先拆分页面。' };
    const blocks = readingBlocks(items, page.getViewport({ scale: 1 }).height, number, saved);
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
  select(text: string, index?: number): void;
  wordMode: boolean;
  drawing:boolean;
  ask:(question:Question)=>void;
  warn:(message:string)=>void;
  pick(index: number): void;
}

// Canvas 负责原版图文，透明文字层只做选区和段落命中。缩放、换页后丢弃上一轮绘制。
function Original({pdf,info,focus,zoom,select,pick,wordMode,drawing,ask,warn}: OriginalProps) {
  const frame = useRef<HTMLDivElement>(null);
  const suppressClick=useRef(false);
  const drag=useRef<{id:number;start:Point;shape:HTMLDivElement}|undefined>(undefined);
  const clearDrag=()=>{drag.current?.shape.remove();drag.current=undefined;};
  useEffect(()=>{
    const cancel=(e:KeyboardEvent)=>{if(e.key==='Escape')clearDrag();};
    window.addEventListener('keydown',cancel);
    return ()=>{window.removeEventListener('keydown',cancel);clearDrag();};
  },[drawing,zoom]);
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
      if (cancelled) return;
      if (!info.blocks.length) { dest.dataset.rendered=String(info.number); return; }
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
    const node=selection.getRangeAt(0).startContainer;
    const span=(node instanceof Element ? node : node.parentElement)?.closest<HTMLElement>('[data-block]');
    select(text,span ? Number(span.dataset.block) : undefined);
    return true;
  }
  return <div ref={frame} className="np-frame">
    {failed && <p role="alert">原页绘制失败，仍可在右侧查看文字。</p>}
    <div ref={sheet} className="np-paper" aria-label={'原版第 ' + info.number + ' 页'}
      data-focus={focus} data-drawing={drawing}
      onPointerDown={event=>{
        suppressClick.current=drawing;
        if(!drawing||event.button!==0||!event.isPrimary)return;
        event.preventDefault();
        const el=event.currentTarget;
        if(!el.dataset.rendered){warn('原页正在绘制，请稍后框选');return;}
        clearDrag();
        window.getSelection()?.removeAllRanges();
        const start=relative(el,event.clientX,event.clientY);
        const shape=document.createElement('div');shape.className='np-region';
        el.appendChild(shape);
        el.setPointerCapture(event.pointerId);
        drag.current={id:event.pointerId,start,shape};
      }}
      onPointerMove={event=>{
        if(!drag.current||drag.current.id!==event.pointerId)return;
        const box=rectangle(drag.current.start,relative(event.currentTarget,event.clientX,event.clientY));
        Object.assign(drag.current.shape.style,{left:box.x+'px',top:box.y+'px',width:box.width+'px',height:box.height+'px'});
      }}
      onPointerUp={event=>{
        if(!drawing||!drag.current||drag.current.id!==event.pointerId)return;
        const el=event.currentTarget;
        const area=rectangle(drag.current.start,relative(el,event.clientX,event.clientY));
        const valid=drag.current.shape.isConnected;clearDrag();
        if(!valid)return;
        try{ask(selectedRegion(el,area));}
        catch(error){warn(errorText(error));}
      }}
      onPointerCancel={clearDrag} onLostPointerCapture={clearDrag}
      onKeyUp={()=>{if(!drawing)takeSelection();}} onMouseUp={event => {
        if(drawing||suppressClick.current)return;
        if (event.button !== 0 || takeSelection()) return;
        const index = (event.target as HTMLElement).closest<HTMLElement>('[data-block]')?.dataset.block;
        if (index == null) return;
        if (wordMode || event.altKey) {
          const range = document.caretRangeFromPoint(event.clientX,event.clientY);
          if (!range || !sheet.current?.contains(range.startContainer)) return;
          const term=wordAt(range.startContainer.textContent ?? '',range.startOffset);
          if (term) select(term,Number(index));
        } else pick(Number(index));
      }} />
  </div>;
}

export function NativePdf() {
  const [palette,setPalette] = useState<Palette>({ dark:true, base:'#202124',accent:'#83b3ff',target:'zh-CN' });
  const [fileName,setFileName] = useState('');
  const doc = useRef<PDFDocumentProxy | null>(null);
  const fileId=useRef('');
  const remember=useRef(false);
  const [kept,setKept]=useState(false);
  const [updatingMemory,setUpdatingMemory]=useState(false);
  const [memoryError,setMemoryError]=useState('');
  const clearDialog=useRef<HTMLDialogElement>(null);
  const position=useRef(1);
  const revision = useRef(0);
  const [total,setTotal] = useState(0);
  const [page,setPage] = useState(1);
  const [info,setInfo] = useState<PageInfo>();
  const [zoom,setZoom] = useState(1);
  const [source,setSource] = useState('auto');
  const [target,setTarget] = useState('zh-CN');
  const [focus,setFocus] = useState(-1);
  const [picked,setPicked] = useState('');
  const [wordMode,setWordMode] = useState(false);
  const [drawing,setDrawing] = useState(false);
  const [asking,setAsking]=useState(false);
  const [over,setOver]=useState(-1);
  const [appearance,setAppearance]=useReadingStyle();
  const savedBlocks=useRef(new Set<string>());
  const [night,setNight] = useState(false);
  const [find,setFind] = useState(false);
  const [query,setQuery] = useState('');
  const [withinPage,setWithinPage] = useState(false);
  const [found,setFound] = useState<{page:number;index:number}[]>([]);
  const [hit,setHit] = useState(-1);
  const [scanning,setScanning] = useState(false);
  const searchBox=useRef<HTMLInputElement>(null);
  const seek=useRef(-1);
  const [gloss,setGloss]=useState('');
  const [paragraph,setParagraph]=useState('');
  const [star,setStar]=useState<'ready'|'saving'|'saved'>('ready');
  const selectionId=useRef(0);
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

  function metadata() {return {id:fileId.current,page:position.current,source,target};}
  function persist(records:SavedPage[]=[]) {
    if (!remember.current) return;
    const file=metadata();
    void savePdfProgress(file, records).catch(()=>{
      if(file.id===fileId.current)setMemoryError('缓存写入失败。本轮译文仍可另存。');
    });
  }
  async function toggleMemory(enable:boolean, all=false){
    if(updatingMemory || working || saving || loading)return;
    setUpdatingMemory(true);
    setMemoryError('');
    try{
      if(enable){
        const records:SavedPage[]=[];
        for(const [direction,parts] of versions.current)
          for(const [block,answer] of parts)
            if(answer.text)records.push({id:fileId.current,direction,block,text:answer.text});
        await savePdfProgress(metadata(),records,true);
      } else await forgetPdf(all ? undefined : fileId.current);
      remember.current=enable;setKept(enable);
      setStatus(enable?'已记住此 PDF 的页码和译文，仅存本机。':'已清除本机缓存，已打开的译文仍可阅读。');
    } catch {setMemoryError('缓存修改失败，请检查磁盘空间。');}
    finally {setUpdatingMemory(false);}
  }
  useEffect(()=>{if(total && !loading && !updatingMemory)persist();},[page,source,target,loading,total,updatingMemory]);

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
  function select(text:string, index?:number) {
    const id=++selectionId.current;
    setPicked(text); setSelectionResult('');setStar('ready');setGloss('');
    setParagraph(containingSentence(info?.blocks[index??-1]?.text??'',text));
    if (text && text.length<=80)
      void host.invoke('pdf:define',{text,source,target}).then(result=>{
        if (id===selectionId.current) setGloss(result.meaning??'');
      }).catch(()=>{});
    if (text) translated.current?.scrollTo(0,0);
  }
  async function bookmark(){
    if (!picked || picked.length>2000 || star!=='ready') return;
    const ticket=selectionId.current;
    setStar('saving');
    try {
      await host.invoke('pdf:bookmark',{text:picked,answer:selectionResult,source,target,paragraph,page,name:fileName});
      if (ticket===selectionId.current) { setStar('saved'); setStatus('已收藏 · 保留所在句和 PDF 页码'); }
    } catch(error) {
      if(ticket===selectionId.current){setStar('ready');setStatus(errorText(error));}
    }
  }

  async function ask(question:Question) {
    if (asking || saving || !doc.current)return;
    const ticket=revision.current;
    setDrawing(false);setAsking(true);
    setStatus(question.image?'正在本机识别选区…':'正在打开提问框…');
    try {
      const result=await host.invoke('pdf:ask',{...question,source,page});
      if(ticket===revision.current)setStatus(result?.explain?'已请求讲解选中文字。':'已打开提问框。输入问题或直接回车讲解。');
    } catch(error) {if(ticket===revision.current)setStatus(errorText(error));}
    finally {setAsking(false);}
  }

  function getPage(number:number) {
    let data = pages.current.get(number);
    if (!data) { data = readPage(doc.current!,number,savedBlocks.current); pages.current.set(number,data); }
    return data;
  }
  async function jump(number:number) {
    if (!doc.current || number < 1 || number > total || saving || loading || updatingMemory || asking)return;
    setOver(-1);setDrawing(false);position.current=number;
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

  function showHit(index:number, results=found) {
    if(!results.length || saving || loading)return;
    const offset=(index+results.length)%results.length;
    const result=results[offset]!;
    setHit(offset);
    if(result.page===page && info){setFocus(result.index);locate(result.index,'right');}
    else {seek.current=result.index;void jump(result.page);}
  }

  useEffect(()=>{
    if(!info || seek.current<0)return;
    setFocus(seek.current);seek.current=-1;
  },[info]);

  useEffect(()=>{
    const root=original.current;
    if(!root || focus<0 || !find || !info)return;
    const scroll=()=>{
      const row=root.querySelector<HTMLElement>('[data-block="'+focus+'"]');
      if(!row)return false;
      row.scrollIntoView({block:'center',inline:'nearest'});return true;
    };
    if(scroll()) return;
    const watcher=new MutationObserver(()=>{if(scroll())watcher.disconnect();});
    watcher.observe(root,{subtree:true,childList:true,attributes:true,attributeFilter:['data-block']});
    return ()=>watcher.disconnect();
  },[info,focus,find,zoom]);

  const localPage=withinPage?page:0;
  useEffect(()=>{
    setFound([]);setHit(-1);setScanning(false);
    if(!find || !query.trim() || loading || !total)return;
    let cancelled=false;
    setScanning(true);
    const timer=setTimeout(async()=>{
      const results:{page:number;index:number}[]=[];
      for(let n=localPage||1;n<=(localPage||total);n++){
        if(cancelled)return;
        const row=await getPage(n);
        if(cancelled)return;
        for(const index of matchingParagraphs(row.blocks,query)) results.push({page:n,index});
        if(n%16===0) await new Promise<void>(done=>setTimeout(done,0));
      }
      if(cancelled)return;
      setFound(results);setScanning(false);
      if(results.length && !job.current && !saving)showHit(0,results);
    },220);
    return ()=>{cancelled=true;clearTimeout(timer);};
  },[find,query,localPage,loading,total]);

  useEffect(()=>{
    function keys(e:KeyboardEvent){
      if(!total || saving || loading || confirm.current?.open || clearDialog.current?.open || e.isComposing)return;
      const k=e.key.toLowerCase();
      if(k==='escape' && drawing){e.preventDefault();setDrawing(false);setStatus('');return;}
      if(e.ctrlKey && k==='f'){
        e.preventDefault();setFind(true);
        requestAnimationFrame(()=>{searchBox.current?.focus();searchBox.current?.select();});return;
      }
      if(k==='escape' && find){setFind(false);setFocus(-1);return;}
      if((e.target as HTMLElement)?.closest('input,textarea,select,[contenteditable="true"]'))return;
      if(e.ctrlKey && ['=','+','-','0'].includes(k)) {
        e.preventDefault();setZoom(v=>k==='0'?1:Math.min(2.5,Math.max(.75,v+(k==='-'?-.25:.25))));return;
      }
      if(e.altKey || e.ctrlKey || e.shiftKey)return;
      if(['arrowleft','arrowright','pageup','pagedown'].includes(k)){
        e.preventDefault();void jump(page+(['arrowleft','pageup'].includes(k)?-1:1));
      }
    }
    window.addEventListener('keydown',keys);return ()=>window.removeEventListener('keydown',keys);
  });

  async function open(file?:File) {
    if (!file || saving || updatingMemory || loading) return;
    if (file.size > 20 * 1024 * 1024 || !/\.pdf$/i.test(file.name)) {
      setStatus('请选择 20 MiB 以内的 PDF 文件');return;
    }
    const ticket = ++revision.current;
    stop('');setPlan(undefined);setLoading(true);
    let replacement: PDFDocumentProxy | undefined;
    try {
      const bytes=await file.arrayBuffer();
      const hash=await identifyPdf(bytes);
      replacement = await getDocument({data:new Uint8Array(bytes),enableXfa:false,useSystemFonts:true}).promise;
      const saved=await loadPdf(hash).catch(()=>null);
      if (ticket !== revision.current) { await replacement.loadingTask.destroy();return; }
      if (replacement.numPages>1000) throw new Error('当前支持 1,000 页以内的 PDF');
      const previous = doc.current;
      doc.current = replacement;
      setFind(false);setQuery('');seek.current=-1;
      setDrawing(false);setOver(-1);
      savedBlocks.current=new Set(saved?.answers.map(row=>row.block)??[]);
      pages.current.clear(); versions.current.clear(); setSavedCount(0); setFocus(-1);
      fileId.current=hash;
      remember.current=!!saved?.file;setKept(remember.current);
      setMemoryError(saved ? '' : '暂时无法读取本地缓存，仍可阅读和翻译。');
      const initial=Math.max(1,Math.min(replacement.numPages,saved?.file?.page||1));
      if(saved?.file){
        for(const row of saved.answers){
          if(!versions.current.has(row.direction))versions.current.set(row.direction,new Map());
          versions.current.get(row.direction)!.set(row.block,{text:row.text});
        }
        const {source:from,target:to}=saved.file;
        const count=versions.current.get(from+'→'+to)?.size??0;
        setSource(from);setTarget(to);chosen.current=true;
        setSavedCount(count);
        setStatus('已恢复至第 '+initial+' 页 · '+count+' 段译文');
      }
      position.current=initial;
      select('');setFileName(file.name);setPage(initial);setZoom(1);
      setTotal(replacement.numPages);setInfo(undefined);
      void previous?.loadingTask.destroy();
      const data = await getPage(initial);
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
    if(!row || !parent)return;
    const driving=side==='left'?original.current:translated.current;
    from.current=driving;
    row.scrollIntoView({block:'nearest',inline:'nearest'});
    requestAnimationFrame(()=>{ if(from.current===driving)from.current=null; });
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
          if (!answers.get(block.id)?.text && isText(block.text)) { data.count++;data.chars+=block.text.length; }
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
          const id = block.id;
          if ((index!=null && index!==i) || answers.get(id)?.text || !isText(block.text)) continue;
          signal.throwIfAborted();
          setActiveKey(id);
          setStatus('正在翻译第 ' + row.number + ' 页 · 已完成 ' + count + ' 段');
          try {
            const value = await translateText(block.text,source,target,signal);
            signal.throwIfAborted();
            answers.set(id,{ text:value });
            persist([{id:fileId.current,direction:directionKey,block:id,text:value}]);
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
    if (!answers.get(info.blocks[index]!.id)?.text) void run([info],index);
  }
  async function requestSelection() {
    if (!picked || picked.length>6000 || working || same) return;
    const signal = start(false);
    try {
      const text = await translateText(picked,source,target,signal);
      if (!signal.aborted) { setSelectionResult(text);setStar('ready');stop(''); }
    } catch (error) { if (!signal.aborted) stop(errorText(error)); }
  }

  async function savePdf() {
    if (!savedCount || working || saving) return;
    setSaving(true);
    try {
      const completedPages = [...new Set([...answers.keys()].filter(k=>answers.get(k)?.text).map(k=>Number(k.split('-')[0])))];
      const rows = (await Promise.all(completedPages.map(n=>getPage(n))))
        .filter(row => row.blocks.some(block => answers.get(block.id)?.text))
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
    <input aria-label="打开本地PDF" type="file" accept=".pdf,application/pdf" disabled={saving || loading || updatingMemory || asking}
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
        <div className="np-tools">
          {total>0&&<label title="只保留本机译文和页码，取消勾选清除本文件缓存">
            <input type="checkbox" checked={kept} disabled={working||loading||saving||updatingMemory}
              onChange={e=>void toggleMemory(e.target.checked)}/>记住本文件</label>}
          <button title="清除全部 PDF 译文缓存" disabled={working||loading||saving||updatingMemory} onClick={()=>clearDialog.current?.showModal()}>清缓存</button>
          {total>0&&fileInput}
        </div>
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
          <div className="np-tools">{languages('source')}<Icon name="arrow"/>{languages('target')}
            <button aria-pressed={find} title="查找原文 Ctrl + F" onClick={()=>setFind(v=>!v)}>搜索</button>
            <button className="np-ask" disabled={asking||saving||loading||!info} aria-pressed={drawing} title="在左边框出文字或图片，松手后输入问题。截图只在本机识别。" onClick={()=>{setDrawing(v=>!v);setStatus('');}}>✦ {drawing?'取消框选':'框选提问'}</button>
            <button aria-pressed={wordMode} title="点原文单词查义。按 Alt 点击也可查词" onClick={()=>{setDrawing(false);setWordMode(v=>!v);}}>点词</button>
            <button aria-pressed={night} title="仅调整原页显示，不修改 PDF" onClick={()=>setNight(v=>!v)}>夜读</button>
          </div>
          <div className="np-tools">
            {working?<button className="primary" onClick={()=>stop()}><Icon name="close"/>停止翻译</button>:<>
              <button disabled={!info||!!info.warning||same||saving||loading} onClick={()=>info&&void run([info])}>翻译本页</button>
              <button className="primary" disabled={same||saving||loading} onClick={()=>void prepareAll()}>全部翻译</button>
            </>}
            <button title="选择文件夹，保留原文件，只导出已翻译的页面" disabled={!savedCount||working||saving||loading} onClick={()=>void savePdf()}>另存译文 PDF</button>
          </div>
        </div>
        {find&&<div className="np-tools np-find">
          <input ref={searchBox} value={query} aria-label="搜索原文" autoFocus maxLength={160} placeholder="搜索 PDF 原文"
            onChange={e=>setQuery(e.target.value)} onKeyDown={e=>{if(e.key==='Enter'&&!e.nativeEvent.isComposing)showHit(hit+(e.shiftKey?-1:1));}}/>
          <label><input type="checkbox" checked={withinPage} onChange={e=>setWithinPage(e.target.checked)}/>仅本页</label>
          <span role="status">{scanning?'查找中…':found.length?(hit+1)+' / '+found.length+' 段':query?'未找到':'请输入文字'}</span>
          <button aria-label="上一个匹配段" disabled={!found.length} onClick={()=>showHit(hit-1)}>↑</button>
          <button aria-label="下一个匹配段" disabled={!found.length} onClick={()=>showHit(hit+1)}>↓</button>
          <button aria-label="关闭搜索" onClick={()=>{setFind(false);setFocus(-1);}}>×</button>
        </div>}
        <div className="np-comparison" data-night={night}>
          <section>
            <div className="np-bar">
              <strong>{drawing?'拖动框选要提问的区域':'原版'}</strong>
              <div className="np-tools">
                <button aria-label="缩小" disabled={zoom<=.75} onClick={()=>setZoom(v=>v-.25)}>−</button>
                <button aria-label="适合宽度" onClick={()=>setZoom(1)}>{zoom===1?'适宽':Math.round(zoom*100)+'%'}</button>
                <button aria-label="放大" disabled={zoom>=2.5} onClick={()=>setZoom(v=>v+.25)}>＋</button>
              </div>
            </div>
            <div className="np-scroll np-original" ref={original} onScroll={e=>syncScroll(e.currentTarget,translated.current)}>
              {info&&doc.current&&<Original key={info.number} info={info} pdf={doc.current} zoom={zoom} focus={focus}
                drawing={drawing} ask={q=>void ask(q)} warn={setStatus} wordMode={wordMode} select={(value,index)=>{ if (!job.current?.whole && !saving) {stop('');select(value,index);} }} pick={i=>pick(i,'left')}/>}
            </div>
          </section>
          <section className="np-reading">
            <ReaderHeader blocks={info?.blocks??[]} answers={answers} linked={linked} link={setLinked} appearance={appearance} change={setAppearance}/>
            <div className="np-scroll np-result" ref={translated} onScroll={e=>syncScroll(e.currentTarget,original.current)}>
              {picked&&<div className="np-picked fw-app" data-theme={palette.dark?'dark':'light'}>
                <div className="np-bar"><strong>选中内容</strong><button aria-label="关闭选文" onClick={()=>{if(!job.current?.whole)stop('');select('');}}><Icon name="close"/></button></div>
                <p>{picked}</p>
                {gloss&&<p className="np-gloss">{gloss} · 离线词典</p>}
                <div className="np-tools">
                  <button className="np-ask" disabled={asking||saving||picked.length>6000} title="直接发送选中文字，请 AI 讲解" onClick={()=>void ask({text:picked,explain:true})}>✦ AI 讲解</button>
                  <button disabled={asking||saving} onClick={()=>void ask({text:picked})}>自定义提问</button>
                  <button className="primary" disabled={picked.length>6000||working||same||saving} onClick={()=>void requestSelection()}>翻译选文</button>
                  <button disabled={picked.length>2000||working||star!=='ready'} onClick={()=>void bookmark()}>
                    {star==='saved'?'已收藏':star==='saving'?'收藏中…':'加入单词本'}</button>
                  <SpeechButton text={picked}/></div>
                {picked.length>2000&&<p>收藏请缩短到 2,000 字符以内。</p>}
                {picked.length>6000&&<p>请选择 6,000 字符以内的内容。</p>}
                {selectionResult&&<p>{selectionResult}</p>}
                {picked.length<=1500&&<SentenceAnalysis key={picked} text={picked}/>}
              </div>}
              {info?.warning&&<p>{info.warning}</p>}
              {info && !info.warning && <ReadingRows blocks={info.blocks} answers={answers} focus={focus} active={activeKey}
                busy={asking||saving} same={same} appearance={appearance} onHover={setOver}
                onPick={i=>pick(i,'right')} onAsk={text=>void ask({text})}/>}
            </div>
          </section>
        </div>
        {!drawing&&(over>=0||focus>=0)&&<style>{'.np-paper [data-block="'+(over>=0?over:focus)+'"] {background: #ffce3d66;}'}</style>}
      </>}
      {memoryError&&<div role="alert">{memoryError}</div>}
      <footer role="status">{drawing?(status||'在左侧原页拖动框选，松手直接提问 · Esc 取消 · 图片仅在本机识别'):loading?'正在本机读取文件…':status || (same ? '原文和译文语言相同，请选择不同的语言。'
        : total ? '点击原文或右侧段落翻译 · 仅向所选服务发送要翻译的文字' : '原文件保存在本机。点击翻译后才会发送相应文字。')}</footer>
      <dialog ref={clearDialog}><h2>清除所有 PDF 缓存？</h2>
        <p>移除本机记住的页码和译文。原文件、已导出的文件和词本都保留。</p>
        <div className="np-tools"><button onClick={()=>clearDialog.current?.close()}>取消</button>
        <button className="primary" onClick={()=>{clearDialog.current?.close();void toggleMemory(false,true);}}>确认清除</button></div>
      </dialog>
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
        {row.blocks.map((block,i)=><p key={i}>{answers.get(block.id)?.text ?? (isText(block.text)?'〔此段尚未翻译〕':block.text)}</p>)}
      </section>)}
    </article>
  </>;
}
