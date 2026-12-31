"use strict";
const $=s=>document.querySelector(s), $$=s=>[...document.querySelectorAll(s)];
const esc=x=>String(x??'').replace(/[&<>"']/g,c=>({'&':'&amp;','<':'&lt;','>':'&gt;','"':'&quot;',"'":'&#39;'}[c]));
const clamp=(x,a,b)=>Math.max(a,Math.min(b,x));
const clock=t=>String(Math.floor(t/60)).padStart(2,'0')+':'+String(Math.floor(t%60)).padStart(2,'0');
const svgPaths={
 listen:'M3 14v-2a9 9 0 0 1 18 0v2M3 14a2 2 0 0 1 2-2h2v8H5a2 2 0 0 1-2-2zM21 14a2 2 0 0 0-2-2h-2v8h2a2 2 0 0 0 2-2z',
 crop:'M3 8V5a2 2 0 0 1 2-2h3M16 3h3a2 2 0 0 1 2 2v3M3 16v3a2 2 0 0 0 2 2h3M16 21h3a2 2 0 0 0 2-2v-3M7 9h10M7 13h8M7 17h5',
 pdf:'M5 3h10l4 4v14H5zM14 3v6h5M9 13h6M9 17h5',
 dict:'M20.5 20.5l-5.1-5.1M17 10a7 7 0 1 1-14 0 7 7 0 0 1 14 0',
 book:'M12 6Q7 3 2 5v14q5-2 10 1 5-3 10-1V5q-5-2-10 1zM12 6v14',
 review:'M3 11a9 9 0 1 1 2 7M3 5v6h6m3-4v5l3 2',
 sound:'M3 9h4l5-4v14l-5-4H3zM16 8a6 6 0 0 1 0 8M19 5a10 10 0 0 1 0 14',
 play:'M6 4v16l14-8z',pause:'M6 5h4v14H6zM14 5h4v14h-4z',
 next:'M6 5v14l10-7zM18 5v14',prev:'M18 5v14L8 12zM6 5v14',
 repeat:'M3 11V9a4 4 0 0 1 4-4h12m-3-3 3 3-3 3m5 5v2a4 4 0 0 1-4 4H5m3 3-3-3 3-3',
 replay:'M3 5v6h6M3 11a9 9 0 1 1 2 7',
 max:'M4 9V4h5M15 4h5v5M4 15v5h5M20 15v5h-5',
 star:'M12 2.7l2.9 6 6.6 1-4.8 4.6 1.2 6.6-5.9-3.1-5.9 3.1 1.2-6.6-4.8-4.6 6.6-1Z',
 arrow:'M4 12h16m-6-6 6 6-6 6',back:'M20 12H4m6-6-6 6 6 6',up:'M12 20V4M5 11l7-7 7 7',down:'M6 9l6 6 6-6',check:'M4 12l5 5L20 6',close:'M5 5l14 14M19 5 5 19',
 spark:'M10 3c0 6-2 9-8 9 6 0 8 3 8 9 0-6 2-9 8-9-6 0-8-3-8-9zM19 2v6m-3-3h6m-2 11v5m-2.5-2.5h5',
 moon:'M20.8 14A9 9 0 0 1 10 3.2 9 9 0 1 0 20.8 14Z',sun:'M17 12a5 5 0 1 1-10 0 5 5 0 0 1 10 0M12 2v2m0 16v2M2 12h2m16 0h2M5 5l1 1m12 12 1 1M5 19l1-1M18 6l1-1',
 download:'M12 3v12m-5-5 5 5 5-5M3 16v4h18v-4',upload:'M12 16V4m-5 5 5-5 5 5M3 16v4h18v-4',
 shield:'M12 2 4 5v7q0 6 8 10 8-4 8-10V5zM8 12l3 3 5-6',
 edit:'M4 16l12-12a2.8 2.8 0 0 1 4 4L8 20l-5 1zM14 6l4 4',
 captions:'M4 4h16a2 2 0 0 1 2 2v12a2 2 0 0 1-2 2H4a2 2 0 0 1-2-2V6a2 2 0 0 1 2-2zM6 12h3m4 0h5M6 16h8m3 0h1',
 wave:'M2 10v4M6 6v12M10 3v18M14 8v8M18 5v14M22 10v4',
 settings:'M3 6h4m4 0h10M3 18h10m4 0h4M9 3v6m6 6v6M3 12h10m4 0h4m-2-3v6',
 plus:'M5 12h14M12 5v14',pin:'M12 22S4 14 4 9a8 8 0 0 1 16 0c0 5-8 13-8 13ZM15 9a3 3 0 1 1-6 0 3 3 0 0 1 6 0',
 list:'M4 6h1m4 0h11M4 12h1m4 0h11M4 18h1m4 0h11',
 trash:'M3 6h18M9 6V3h6v3M5 6l1 15h12l1-15M10 10v7m4-7v7',
 bulb:'M9 17h6M10 21h4m-5-4c0-3-4-4-4-8a7 7 0 1 1 14 0c0 4-4 5-4 8',
};
function ico(id,size=19,fill=false){return `<svg class="ico" width="${size}" height="${size}" viewBox="0 0 24 24" fill="${fill||['play','pause','prev','next'].includes(id)?'currentColor':'none'}" stroke="currentColor" stroke-width="1.85" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="${svgPaths[id]}"/></svg>`}
const ib=(act,ic,title,attr='')=>`<button class="ib" data-act="${act}" aria-label="${title}" title="${title}" ${attr}>${ico(ic)}</button>`;
const main=$('#main'),modal=$('#modal'),track=$('#track'),spoken=$('#spoken');
const pages={listen:'字幕精听',crop:'框选取词',pdf:'PDF 阅读',dict:'离线查词',book:'单词本',review:'复习'};
const actions={}, views={};
let route='',activeTerm=null,tipTimer,viewSerial=0,walk=-1,undoFn=null,dictState='pending',indexWords={},book=[],bookTab='all',bookFilter='';
const storageKey='floword.try.book.1';
const prefersNight=matchMedia('(prefers-color-scheme:dark)');
function readLocal(key){try{return localStorage.getItem(key)}catch{return null}}
function local(key,value){try{localStorage.setItem(key,value);return true}catch{return false}}
function readBook(){
 try{const a=JSON.parse(readLocal(storageKey)||'[]');if(!Array.isArray(a))return [];
 return a.filter(v=>v&&['id','word','en','zh','meaning','label'].every(k=>typeof v[k]==='string')&&Object.hasOwn(pages,v.kind))}
 catch{return []}
}
book=readBook();
const glyph=i=>`<span class="glyph">${ico(i,20)}</span>`;
const isNight=()=>document.documentElement.dataset.theme?document.documentElement.dataset.theme==='dark':prefersNight.matches;
function paintTheme(){
 document.documentElement.dataset.theme=isNight()?'dark':'light';
 $('#theme').innerHTML=ico(isNight()?'sun':'moon',20)
}
function toast(msg,fn=null,action='撤销'){
 const t=$('#toast');clearTimeout(tipTimer);undoFn=fn;t.innerHTML=ico('check',16)+esc(msg)+(fn?` <button data-act="toast-action">${action}</button>`:'');
 t.classList.add('show');tipTimer=setTimeout(()=>{t.classList.remove('show');undoFn=null},fn?5400:2700)
}
actions['toast-action']=()=>{const f=undoFn;$('#toast').classList.remove('show');undoFn=null;f?.()};
function renderNav(){
 if(window.FloDesk)return window.FloDesk.nav();
 $('#nav').innerHTML=Object.entries(pages).map(([key,name])=>`<a data-page="${key}" href="#${key}" ${key===route?'aria-current="page"':''}>${ico(key)}<span>${name}</span>${key==='book'?`<small id="count" ${book.length?'':'hidden'}>${book.length}</small>`:''}</a>`).join('')
}
function showDialog(content){
 if(modal.open)modal.close();
 modal.innerHTML=`<div class="sheet">${ib('close','close','关闭')}${content}</div>`;modal.showModal()
}
modal.addEventListener('click',e=>{if(e.target===modal)modal.close()});
function downloadText(filename,content,type='text/plain'){
 const link=document.createElement('a'),uri=URL.createObjectURL(new Blob(['\uFEFF',content],{type:type+';charset=utf-8'}));
 link.href=uri;link.download=filename;link.click();setTimeout(()=>URL.revokeObjectURL(uri),5000)
}
function routeLink(key){return location.hash.slice(1)===key}
function go(key,top=true){
 if(window.FloDesk)return window.FloDesk.open(key,top);
 if(!Object.hasOwn(pages,key))key='listen';
 if(modal.open)modal.close();stopVoices();track.pause();
 if(document.fullscreenElement)document.exitFullscreen().catch(()=>{});
 document.body.classList.remove('theatre');
 if(key!==route&&walk<0)history.pushState(null,'','#'+key);
 route=key;renderNav();renderView();if(top)scrollTo({top:0,behavior:'instant'})
}
function renderView(){
 if(window.FloDesk)return window.FloDesk.draw();
 scenicPlayer.detach();activeTerm=null;viewSerial++;views[route]();main.dataset.view=route;
 desktopNote();
 if(!matchMedia('(prefers-reduced-motion: reduce)').matches)main.animate([{opacity:.52,transform:'translateY(8px)'},{opacity:1,transform:'none'}],{duration:310,easing:'cubic-bezier(.18,.74,.26,1)'});
}
function desktopNote(){
 const copy={
  listen:['自己的视频没有字幕？','Windows 版可以听写电脑正在播放的声音，悬浮显示双语字幕。停在某个词上查义，点星标保存，再点一次就能练。'],
  crop:['遇到选不中的英文？','桌面版能跨窗口框选，保留多张结果卡。按 A 切换成提问，直接问这段话里的术语。截图留在电脑上。'],
  pdf:['读论文时不想来回翻页？','桌面版可按段、按页或全文翻译，记住每份 PDF 的进度和译文，也能另存译文 PDF。'],
  dict:['想查的是这句话里的意思？','Windows 版内置本机翻译和 AI 讲解，无需填写密钥就能开始。整句粘进去，点原词看本句义和语法作用。'],
  book:['想保留遇见这个词的那一秒？','桌面词本支持一个词对应多个来源，按标签筛选、批量整理，回到视频原位置，还能把选中的词导出到 Anki。'],
  review:['想知道今天该练什么？','Windows 版可以设置每日目标，提醒到期复习。也可以只练本轮错题，不影响原来的复习时间。']
 }[route];
 $('#desktopNote').innerHTML=`<div class="noteLogo"><img src="assets/floword.svg" alt="" width="34" height="34"></div><div><b>${copy[0]}</b><p>${copy[1]}</p></div><button class="textBtn" data-act="install">了解桌面版 ${ico('arrow',16)}</button>`;
}
function groupTitle(title,description,aside=''){
 return `<div class="headline"><div><h1>${esc(title)}</h1><p>${esc(description)}</p></div>${aside}</div>`
}
function tokenize(en,make){
 let result='',cursor=0,i=0;
 for(const m of en.matchAll(/[A-Za-z]+(?:['’-][A-Za-z]+)*/g)){
  result+=esc(en.slice(cursor,m.index))+make(m[0],i++);cursor=m.index+m[0].length
 }
 return result+esc(en.slice(cursor))
}
function tokenLine(en,act,idx=-1,attr=''){
 return tokenize(en,(w,i)=>`<button class="token ${i===idx?'on':''}" data-act="${act}" data-idx="${i}" ${attr}>${esc(w)}</button>`)
}
function marked(en,idx){return tokenize(en,(w,i)=>i===idx?`<mark>${esc(w)}</mark>`:esc(w))}
let speechRef=null,speechSeq=0;
function stopVoices(){speechSeq++;spoken.pause();if(speechRef)window.speechSynthesis?.cancel();speechRef=null}
function say(en,accent='en-US',fallback=null){
 track.pause();stopVoices();
 if(en.toLowerCase()==='journey'&&accent==='en-US'){spoken.src='assets/word.mp3';spoken.play().catch(()=>toast('录音暂时不可用'));return}
 const synth=window.speechSynthesis;
 const voices=synth?.getVoices().filter(v=>v.localService&&/^en[-_]/i.test(v.lang))||[];
 const voice=voices.find(x=>x.lang===accent)||voices[0];
 if(!voice){
  if(fallback){fallback();toast('没有本机英语语音，已改为播放原句')}
  else toast('本机缺少英语语音，请安装英语语音包后重试');
  return
 }
 const job=new SpeechSynthesisUtterance(en);job.voice=voice;job.lang=voice.lang;job.rate=.91;
 const id=speechSeq;job.onend=()=>{if(id===speechSeq)speechRef=null};
 job.onerror=()=>{if(id===speechSeq)toast('朗读未能开始，请检查系统语音')};
 speechRef=job;synth.speak(job)
}
window.speechSynthesis?.getVoices();
function captureVoice(v){return v.origin==='clip'?()=>playSource(v.clip,v.line):null}
function norm(s){return s.normalize('NFKC').trim().toLowerCase().replace(/[’]/g,"'").replace(/\s+/g,' ')}
const roots={was:'be',were:'be',is:'be',are:'be',could:'can',began:'begin',taught:'teach',stood:'stand',wound:'wind',does:'do',ran:'run',went:'go',better:'good',children:'child'};
function lookup(term){
 const word=norm(term);
 const suffixes=[word,roots[word]];
 for(const suf of ['ing','ies','ied','ed','es','s']){
  if(word.endsWith(suf)){const a=word.slice(0,-suf.length);suffixes.push(a,suf.startsWith('i')?a+'y':a,a+'e',a.endsWith(a.at(-2))?a.slice(0,-1):a)}
 }
 for(const w of suffixes){
  if(w&&Object.hasOwn(indexWords,w)&&indexWords[w].translation)return {...indexWords[w],lemma:w};
 }
 return null
}
function compactDefinition(d){
 const first=(d?.translation||'').trim().split(/\\r\\n|\\n|[\r\n]/).map(s=>s.replace(/^(?:[a-z]+\.|\[[^\]]+\])\s*/ig,'').trim()).find(s=>/[\u3400-\u9fff]/.test(s))||'';
 return first.split(/[,，、;；]/).slice(0,2).join('，').slice(0,46)
}
function voicesReady(){
 const el=$('#lexState');if(el)el.textContent=dictState==='ready'?'57,806 条 · 已载入本机':dictState==='pending'?'正在加载本机词典…':'词典加载失败，请刷新重试';
 if(activeTerm)showTerm(activeTerm, false);
 if(route==='dict'&&$('#q')?.value.trim())searchDict(false)
}
window.floLoadDictionary=async b64=>{
 try{
  const bytes=Uint8Array.from(atob(b64),ch=>ch.charCodeAt(0));
  const stream=new Blob([bytes]).stream().pipeThrough(new DecompressionStream('gzip'));
  indexWords=await new Response(stream).json();dictState='ready'
 }catch{dictState='failed'}
 voicesReady()
};
function fetchLexicon(){
 const sc=document.createElement('script');sc.src='lab/lexicon.js?v=57806';sc.onerror=()=>{dictState='failed';voicesReady()};document.head.append(sc)
}
function entry({word,en,zh='',pos=0,context,kind,label,clip,line,page,para,origin='text'}){
 const lower=norm(word);
 const known=context||((!en||en===word)&&Object.hasOwn(sampleLookup,lower)?sampleLookup[lower]:null);
 const dict=lookup(word);
 return {id:JSON.stringify([kind,clip,line,page,para,norm(en||word),pos]),kind,word,en:en||word,zh,pos,label,clip,line,page,para,origin,context:known||null,meaning:known?.[0]||compactDefinition(dict)}
}
function fromLesson(c,n,pos){
 const l=lessons[c],row=l.lines[n];
 return entry({word:terms(row[1])[pos],en:row[1],zh:row[2],pos,context:positionMeanings[l.id+'.'+n+'.'+pos],kind:'listen',clip:c,line:n,origin:'clip',label:l.name+' · '+clock(row[0])})
}
const hasItem=v=>book.some(b=>b.id===v.id);
function showTerm(v,animate=true){
 const panel=$('#definition'); if(!panel)return;
 const d=lookup(v.word),ctx=v.context, saved=hasItem(v);
 v.meaning=ctx?.[0]||compactDefinition(d)||v.meaning;
 activeTerm=v;
 const ipa=ctx?.[4]||d?.phonetic&&'/'+d.phonetic+'/'||'';
 const clean=(d?.translation||'').replace(/\\r\\n|\\n|\\r/g,'\n').trim();
 const isSentence=v.en!==v.word;
 panel.innerHTML=`<div class="defMain">
 <div class="defTop"><span class="eyebrow">${ico('book',16)} ${ctx&&isSentence?'本句释义':'词典释义'}</span>${!isSentence?'':`<small class="source">${esc(v.label)}</small>`}</div>
 <div class="wordTitle"><h2 lang="en">${esc(v.word)}</h2>${ib('speak','sound','朗读单词，按住 Shift 切换英音')}</div>
 <div class="phonetic">${esc(ipa)}${d&&d.lemma!==norm(v.word)?'　原形 '+esc(d.lemma):''}</div>
 <div class="gloss">${ctx?`<span class="pos">${esc(ctx[1])}</span>`:''}<strong>${esc(v.meaning|| (dictState==='pending'?'正在查词…':dictState==='failed'?'词典暂时不可用':'本机词典未收录'))}</strong></div>
 ${ctx?`<section class="contextHint"><b>${ico('bulb',17)} ${esc(ctx[2])}</b><p>${esc(ctx[3])}</p></section>`:''}
 ${!ctx&&isSentence?`<div class="contextHint"><p class="original" lang="en">${marked(v.en,v.pos)}</p>${v.zh?`<p>${esc(v.zh)}</p>`:''}</div>`:''}
 ${clean?`<details class="more" ${!ctx&&!isSentence?'open':''}><summary>${ctx?'更多词典义':'完整释义'} ${ico('down',15)}</summary><div>${esc(clean)}</div></details>`:''}
 ${!v.meaning&&dictState==='ready'?'<p class="muted">试试其他拼写，或点原句里的另一个词。</p>':''}
 </div><div class="defBtns">
 ${!saved?`<button class="btn primary full" id="keep" data-act="keep" ${v.meaning?'':'disabled'}>${ico('star')}${isSentence?'收藏单词和原句':'加入单词本'}</button>`:
 `<button class="btn soft" id="keep" data-act="keep" title="取消收藏">${ico('star',18,true)}已收藏</button><button class="btn primary grow" data-act="practice-active">练这个词 ${ico('arrow',17)}</button>`}
 </div>`;
 if(animate&&!reduced())panel.querySelector('.defMain').animate([{opacity:.15,transform:'translate(0,9px)'},{opacity:1,transform:'none'}],{duration:260,easing:'ease-out'});
 window.FloDesk?.term(v);
}
function reduced(){return matchMedia('(prefers-reduced-motion:reduce)').matches}
function persist(){
 const ok=local(storageKey,JSON.stringify(book));
 renderNav();
 if(!ok)setTimeout(()=>toast('浏览器无法存储，本次关闭页面后将丢失改动'),50)
 return ok
}
function fly(btn){
 if(reduced())return;
 const target=window.FloDesk?.destination()||$('#nav a[data-page="book"]'),b=btn.getBoundingClientRect(),a=target.getBoundingClientRect();
 const spark=document.createElement('div');spark.innerHTML=ico('star',24,true);spark.className='flying';
 const x=b.x+b.width*.5,y=b.y+b.height*.5,dx=a.x+a.width*.5-x,dy=a.y+a.height*.5-y;
 Object.assign(spark.style,{left:x+'px',top:y+'px'});document.body.append(spark);
 spark.animate([{transform:'translate(-50%,-50%) scale(.5)'},{transform:`translate(${dx*.36-48}px,${dy*.38-81}px) scale(1.2) rotate(24deg)`,offset:.42},{transform:`translate(${dx-17}px,${dy-17}px) scale(.38) rotate(180deg)`}],{duration:610,easing:'cubic-bezier(.18,.65,.57,1)'}).onfinish=()=>{
 spark.remove();$('#count')?.animate([{transform:'scale(1)'},{transform:'scale(1.52)'},{transform:'scale(1)'}],300)}
}
function saveTerm(v,btn){
 if(!v?.meaning)return;
 if(hasItem(v)){
  const dropped=book.find(x=>x.id===v.id);book=book.filter(x=>x.id!==v.id);
  toast('已取消收藏',()=>{if(!hasItem(dropped))book.unshift(dropped);persist();if(activeTerm)showTerm(activeTerm,false)})
 }else{
  if(book.length>=500)return toast('体验词本已满，请先导出并整理词条');
  book.unshift({...v,created:Date.now(),due:0,level:0,wrong:0});fly(btn);
  toast(v.word+' 已加入单词本',()=>go('book'),'查看')
 }
 quiz=null;persist();showTerm(v,false);updateStars();
 if(hasItem(v))advanceGuide('saved')
}
const baseRelease='https://github.com/fightingZane/FloWord/releases/download/v0.12.0/';
function connectInfo(){showDialog(`<h2>在网页和视频里使用</h2><p>打开 Windows 版，在首页粘贴网页或视频链接，进入内置学习浏览器。划词、字幕和收藏都能在这里使用。</p>
 <p>在 Chrome 或 Edge 里也能用桌面框选、划词和电脑声音听写。已安装的兼容扩展会自动联动。外部扩展首次启用需浏览器确认，商店版尚未上架。</p>
 <p>桌面与扩展词本独立保存。旧用户请先导出备份，保留原加载目录。</p>
 <button class="btn primary" data-act="install">下载桌面版</button>`)}
Object.assign(actions,{
 connect:connectInfo,
 keep:b=>saveTerm(activeTerm,b),
 speak:(_,e)=>activeTerm&&say(activeTerm.word,e.shiftKey?'en-GB':'en-US',captureVoice(activeTerm)),
 'practice-active':()=>activeTerm&&beginStudy([book.find(x=>x.id===activeTerm.id)||activeTerm],'gap'),
 close:()=>modal.close(),
 theme:()=>{document.documentElement.dataset.theme=isNight()?'light':'dark';paintTheme();local('fw.lab.theme',document.documentElement.dataset.theme)},
 install:()=>showDialog(`<h2>把 FloWord 带到桌面</h2><p>把网页或视频链接粘到首页，直接开始学习。电脑声音转双语字幕、跨窗口取词和 PDF 讲解都能在本机完成。</p>
 <a class="download" href="${baseRelease}FloWord-0.12.0-win-x64.exe">${glyph('download')}<div><b>下载 Windows 正式版 · v0.12.0</b><small>Windows 10 / 11 x64 · 约 1.89 GB · 首次运行预留 3 GB</small></div></a>
 <p>内置词典、文字识别、听写模型和本机 AI。默认无需账号和密钥。应用未签名，请在<a href="https://github.com/fightingZane/FloWord/releases/tag/v0.12.0" target="_blank" rel="noreferrer">发行页核对 SHA-256</a>。网页体验词本与应用独立。</p>
 <button class="textBtn" data-act="connect">如何在 Chrome 或 Edge 里用？</button>`),
 info:()=>showDialog(`<h2>这次可以试什么？</h2><p>点字幕里的词，保留当时的位置和释义。选一句循环重听，框选图片，在双栏样刊里翻页。试试把 I can can peaches. 里的两个 can 都存下来。</p><p>片段、样刊译文和讲解为预置内容。英语词典、图片 OCR、练习和导出都在浏览器中处理。自选文件只在本次页面使用，收藏会在本浏览器保留选中的词和原句。</p><p>接入电脑声音、任意窗口取词、云端翻译和 AI 追问需使用应用。复习间隔是网页示范，不改变桌面排期。</p><p>空格播放或暂停，← → 切句，R 重听，L 循环，Ctrl + K 查词。点音量图标使用本机语音。</p><p><a href="lab/ecdict-license.txt">ECDICT · MIT</a>　<a href="https://github.com/fightingZane/FloWord/blob/master/windows/README.md">桌面版指南 ↗</a></p>`)
});
document.addEventListener('click',e=>{
 const btn=e.target.closest('[data-act],[data-page]');
 if(!btn||btn.disabled)return;
 if(btn.dataset.page){e.preventDefault();if(walk>=0)endGuide();go(btn.dataset.page);return}
 actions[btn.dataset.act]?.(btn,e)
});
