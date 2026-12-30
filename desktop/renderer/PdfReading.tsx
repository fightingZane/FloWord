import { useEffect, useRef, useState } from 'react';
import { structure, type ReadingBlock } from './pdf-reading';

interface Appearance { size: number; compact: boolean; parallel: boolean }
type Answer = {text?:string; error?:string};
interface Props {
  blocks:ReadingBlock[];
  answers:Map<string,Answer>;
  active:string;
  focus:number;
  linked:boolean;
  busy:boolean;
  same:boolean;
  link:(value:boolean)=>void;
  onPick:(index:number)=>void;
  onAsk:(text:string)=>void;
  onHover:(index:number)=>void;
}

function loadStyle():Appearance {
  try {
    const saved=JSON.parse(localStorage.getItem('floword.pdf.readingStyle') || '{}');
    return {size:[14,15,16,17,18,19,20,21,22].includes(saved.size)?saved.size:16,
      compact:saved.compact===true,parallel:saved.parallel===true};
  } catch { return {size:16,compact:false,parallel:false}; }
}

function ParagraphText({text,kind}:{text:string;kind:ReadingBlock['kind']}) {
  const {lead,sub}=structure(text,kind);
  const topic=kind==='item' ? /^([^:：\n]{2,38}[:：])\s*(.+)$/u.exec(lead) : null;
  return <span className="np-content" dir="auto">
    {sub.length ? <strong>{lead}</strong> : topic?<><strong>{topic[1]}</strong>{' '}{topic[2]}</>:lead}
    {sub.map((item,i)=><span key={i} className="np-subline">{item}</span>)}
  </span>;
}

function Spark() {
  return <svg aria-hidden="true" width="16" height="16" viewBox="0 0 24 24" fill="currentColor">
    <path d="M10 4c1.4 5.5 2.6 6.7 8 8-5.4 1.3-6.6 2.5-8 8-1.3-5.5-2.5-6.7-8-8 5.5-1.3 6.7-2.5 8-8Zm9-3c.5 2.7 1.3 3.5 4 4-2.7.5-3.5 1.3-4 4-.6-2.7-1.3-3.5-4-4 2.7-.5 3.4-1.3 4-4Z"/>
  </svg>;
}

export function ReaderHeader({blocks,answers,linked,link,appearance,change}:Pick<Props,'blocks'|'answers'|'linked'|'link'> & {
  appearance:Appearance; change:(value:Appearance)=>void;
}){
  const [open,setOpen]=useState(false);
  const tools=useRef<HTMLDivElement>(null);
  const trigger=useRef<HTMLButtonElement>(null);
  const readable=blocks.filter(block=>/\p{L}/u.test(block.text));
  const done=readable.filter(block=>answers.get(block.id)?.text).length;
  useEffect(()=>{
    if(!open)return;
    const close=(event:PointerEvent)=>{if (!tools.current?.contains(event.target as Node))setOpen(false);};
    const escape=(event:KeyboardEvent)=>{if(event.key==='Escape'){event.preventDefault();event.stopPropagation();setOpen(false);trigger.current?.focus();}};
    document.addEventListener('pointerdown',close);
    document.addEventListener('keydown',escape,true);
    return ()=>{document.removeEventListener('pointerdown',close);document.removeEventListener('keydown',escape,true);};
  },[open]);
  return <div className="np-bar np-reading-head">
    <div className="np-reading-title">
      <strong>译文</strong>
      {readable.length>0&&<span className="np-progress" title="本页已翻译的段落" aria-live="polite">已译 {done} / {readable.length}</span>}
    </div>
    <div className="np-reading-actions" ref={tools}>
      <button ref={trigger} className="np-type" aria-label="阅读排版" title="调整字号、间距和对照方式" aria-expanded={open} onClick={()=>setOpen(!open)}>Aa</button>
      <label><input type="checkbox" checked={linked} onChange={e=>link(e.target.checked)}/>同步滚动</label>
      {open&&<div className="np-typeset" role="group" aria-label="阅读排版设置">
        <div><span>字号</span><div className="np-tools">
          <button aria-label="减小译文字号" disabled={appearance.size<=14} onClick={()=>change({...appearance,size:appearance.size-1})}>−</button>
          <button aria-label="恢复默认字号" onClick={()=>change({...appearance,size:16})}>{appearance.size}</button>
          <button aria-label="增大译文字号" disabled={appearance.size>=22} onClick={()=>change({...appearance,size:appearance.size+1})}>＋</button>
        </div></div>
        <div><span>间距</span><div className="np-tools">
          <button aria-pressed={appearance.compact} onClick={()=>change({...appearance,compact:true})}>紧凑</button>
          <button aria-pressed={!appearance.compact} onClick={()=>change({...appearance,compact:false})}>舒展</button>
        </div></div>
        <label><input type="checkbox" checked={appearance.parallel} onChange={e=>change({...appearance,parallel:e.target.checked})}/>译文下方保留原文</label>
      </div>}
    </div>
    {readable.length>0&&<i className="np-page-track" aria-hidden="true" style={{width:(100*done/readable.length)+'%'}}/>}
  </div>;
}

export function useReadingStyle() {
  const [style,setStyle]=useState<Appearance>(loadStyle);
  function set(value:Appearance){
    setStyle(value);
    try { localStorage.setItem('floword.pdf.readingStyle',JSON.stringify(value)); } catch { /* 仍然用于本次阅读 */ }
  }
  return [style,set] as const;
}

export function ReadingRows({blocks,answers,focus,active,busy,same,onPick,onAsk,onHover,appearance}:Omit<Props,'linked'|'link'> & {appearance:Appearance}){
  return <div className="np-prose" data-compact={appearance.compact} style={{fontSize:appearance.size}}>
    {blocks.map((block,i)=>{
      const answer=answers.get(block.id);
      const ready=!!answer?.text;
      const running=active===block.id;
      const canTranslate=/\p{L}/u.test(block.text)&&!same;
      const hint=ready ? '定位原文' : running?'翻译中…':answer?.error?'重试翻译':canTranslate?'点击翻译这段':'定位原文';
      return <div key={block.id} className="np-entry" data-kind={block.kind} data-selected={i===focus}
        data-translated={ready} onPointerEnter={()=>onHover(i)} onPointerLeave={()=>onHover(-1)}>
        <button className="np-paragraph" data-block={i} data-focus={i===focus}
          data-ready={ready} aria-label={'第 '+(i+1)+' 段'} aria-description={hint+' · '+(answer?.text??block.text)}
          aria-busy={running} onClick={()=>{
            const selected=window.getSelection();
            if(!selected?.isCollapsed && selected?.toString().trim() && selected.anchorNode?.parentElement?.closest('.np-paragraph'))return;
            onPick(i);
          }} title={hint}>
          <ParagraphText text={answer?.text??block.text} kind={block.kind}/>
          {ready && appearance.parallel && <span className="np-echo">{block.text.replace(/^[•●▪◆◦‣·]\s*/u,'')}</span>}
          {running&&<span className="np-work" role="status">正在翻译…</span>}
          {answer?.error&&!running&&<span className="np-error" role="alert">{answer.error} · 点此重试</span>}
        </button>
        {/\p{L}/u.test(block.text)&&<button className="np-ask-line" title="带上这段原文提问" aria-label={'问 AI · 第 '+(i+1)+' 段'}
          disabled={busy} onClick={()=>onAsk(block.text)}><Spark/></button>}
      </div>;
    })}
  </div>;
}
