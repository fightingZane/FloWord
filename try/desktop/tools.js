"use strict";
const personalNotes=window.FloPaper;
researchPages.forEach((p,i)=>p.art='desktop/research-'+i+'.webp');
const toolActions={...actions};
let captureActive=false,askOnCapture=false,artObserver=null,liveRecord=false,liveRows=new Set(),liveLast=0,recordedClip=0;
let selectedLine=0,selectedText='',radioRunning=false,menuHover=0,fromManual=false,askStage=false;
function usePaper(study=true){
 localPDF?.loadingTask.destroy();localPDF=null;paperKind=study?'research':'notes';
 window.FloPaper=study?researchPages:personalNotes;
 pageNum=0;paraNo=0;paperShown=new Set();noteShown=false;
 if(study&&pref.remember&&pref.reading){pageNum=clamp(pref.reading.page,0,2);paperShown=new Set(pref.reading.shown||[])}
}
function researchTerm(n,j,i){
 const p=researchPages[n].paras[j],w=terms(p.en)[i];
 const key=norm(w);
 const context=key==='context'?['上下文，语境','名词','in context',p.note,'/ˈkɑːntekst/']:key==='light'&&j===1?positionMeanings[i<9?'ridge.2.3':'ridge.3.2']:
 key==='retrieval'?['从记忆中提取','名词','retrieval cue',p.note,'/rɪˈtriːvəl/']:null;
 return entry({kind:'pdf',origin:'research',word:w,en:p.en,zh:p.zh,pos:i,page:n,para:j,label:'Recall.pdf · 第 '+(n+1)+' 页',context})
}
function rememberPage(){
 if(pref.remember&&!localPDF&&paperKind==='research'){pref.reading={page:pageNum,shown:[...paperShown]};savePrefs()}
}
function nativeReader(){
 readView();const title=main.querySelector('.headline'),controls=title.querySelector('.group');
 title.innerHTML='<h1>PDF 阅读</h1>';title.append(controls);
 if(!localPDF){
  const mode=paperKind==='research';
  controls.querySelector('a').href=mode?'desktop/Recall.pdf':'lab/Field-Notes.pdf';
  $('.paperToolbar b').innerHTML=ico('pdf',16)+(mode?'Recall.pdf':'Field Notes.pdf');
  controls.insertAdjacentHTML('afterbegin',btn('切换文献','changePaper','book'));
  $('.paperToolbar').insertAdjacentHTML('afterend',`<div class="readingCommands">${btn('框选提问','paperCrop','crop')+btn('段落提问','paperAsk','spark')}
   <label><input id="rememberPDF" data-act="remember" type="checkbox" ${pref.remember?'checked':''}> 记住本文件</label>
   ${btn('搜索','pageFind','dict')}${mode?'<a class="wbtn" href="desktop/Recall-ZH.pdf" download>另存译文 PDF</a>':''}</div>`);
  const el=$('#paper');el.onpointerdown=e=>{
   if(!el.classList.contains('asking'))return;
   const a=el.getBoundingClientRect(),x=e.clientX-a.x,y=e.clientY-a.y;
   const mark=document.createElement('div');mark.className='askRect';el.append(mark);el.setPointerCapture(e.pointerId);
   el.onpointermove=ev=>{const w=ev.clientX-a.x-x,h=ev.clientY-a.y-y;Object.assign(mark.style,{left:x+Math.min(0,w)+'px',top:y+Math.min(0,h)+'px',width:Math.abs(w)+'px',height:Math.abs(h)+'px'})};
   el.onlostpointercapture=()=>{el.onpointermove=null;el.classList.remove('asking');mark.remove();paraNo=closestPara((y+mark.offsetHeight/2)/a.height);actions.paperAsk()}
  };
  $('.readerRight').insertAdjacentHTML('beforeend','<small class="demoNote">教学样张 · 译文与回答为预置示例</small>');
  rememberPage()
 }
}
function closestPara(y){
 const list=FloPaper[pageNum].paras;
 return list.map((a,j)=>[Math.abs(y-(a.top+30)/657),j]).sort((a,b)=>a[0]-b[0])[0][1]
}
function sampleQA(title,en,explanation,zh,word){
 const q=[['这个表达是什么意思？',explanation],['翻译这句话',zh||'自选文本只在本地查词，试用版没有连接翻译模型。'],['怎样记住它？','先遮住 '+word+'，读一遍剩下的句子。想起意思后再补回去，明天换一个句子来用。']];
 showDialog(`<div class="askTitle">${logomark} ${esc(title)}</div><blockquote>${esc(en)}</blockquote><div class="suggestions">${q.map(([k],i)=>`<button data-question="${i}">${k}</button>`).join('')}</div><div id="answerDemo" class="nativeBox"></div><p class="fineprint">预置问答演示，未发送文字或截图。Windows 完整版可输入自己的问题。</p>${btn('完成','close','check',true)}`);
 const choose=i=>{const a=$('#answerDemo');a.textContent=q[i][1];$$('[data-question]').forEach((el,n)=>el.classList.toggle('chosen',n===i));if(!reduced())a.animate([{opacity:0,transform:'translateY(4px)'},{opacity:1,transform:'none'}],230)};
 $$('[data-question]').forEach((el,i)=>el.onclick=()=>choose(i));choose(0)
}
function termChanged(v){
 if(v&&v.meaning&&!['book','review'].includes(route))familiar(v);
 if($('#floatCard #definition')&&!card.hidden){
  const old=$('#floatCard .extraTermTools');old?.remove();
  const d=$('#definition');
  d.insertAdjacentHTML('beforeend',`<div class="extraTermTools">${nlink('问这个词','ask')+nlink('朗读原句','whole')+nlink('复制原文','copySelection')}</div>`)
 }
 if(route==='dict'&&$('#searchText')&&v?.zh&&!$('#searchText .directTranslation')){
  $('#searchText').insertAdjacentHTML('beforeend',`<p class="directTranslation">${esc(v.zh)} <small>预置译文</small></p>`)
 }
 if(route==='pdf'&&activeTerm)requestAnimationFrame(()=>{if(route==='pdf'&&$('#definition')&&!$('#definition').hidden)focusCurrent()})
}
function releaseCard(){
 clearTimeout(menuHover);mediaCard='';card.hidden=true;artObserver?.disconnect();artObserver=null;
 const d=card.querySelector('.pile')?null:card.querySelector('#definition');
 if(d&&$('#park'))$('#park').append(d);
 const pile=card.querySelector('.pile');
 if(pile&&$('#park'))$('#park').append(pile);
 card.replaceChildren();placeDefault(card);card.style.maxHeight=''
}
function newFloat(title,content,type='term'){
 card.hidden=false;mediaCard=type;
 card.innerHTML=`<div class="cardHandle">${logomark}<b>${esc(title)}</b><span class="grow"></span>${ib('pinCard','cardpin','固定结果卡')+ib('dismiss','close','关闭结果卡')}</div><div class="cardScroll">${content}</div>`;
 drag(card,$('.cardHandle'));card.dataset.type=type;card.classList.toggle('pinnedCard',cardPinned);
 if(!reduced())card.animate([{opacity:0,transform:'translate(20px,18px) scale(.94)'},{opacity:1,transform:'none'}],{duration:265,easing:'cubic-bezier(.16,.75,.28,1)'});
 requestAnimationFrame(fitWindow)
}
function grammarInfo(){
 const row=unit(clip,line);
 if(clip===1&&line===0)return '<span>主语</span> I　<span>情态动词</span> can　<span>谓语</span> can　<span>宾语</span> peaches';
 const parts=[['主语 The lake · 系动词 was · 表语 crystal clear','主语 We · 情态动词 could · 谓语 see · 宾语 every stone','主语 A breeze · 动词 stirred · 宾语 the surface','主语 The mountains · 谓语 began · 不定式 to dance','时间 For a moment · 主语 the whole world · 谓语 stood still'],
 ['','主语 My grandmother · 动词 taught · 宾语 me','主语 We · 谓语 picked · 宾语 the fruit · 方式 by hand','主语 We · 谓语 sealed · 宾语 the jars','主语 The garden · 系表结构 was bare · 时间 by winter','One twist of the lid 是省略的动作，and 连接结果。'],
 ['主语 We · 谓语 set off · 时间 at dawn','主语 The trail · 谓语 wound · 路径 through the pines','主语 I · 谓语 carried · 宾语 a light pack','主语 The first light · 谓语 reached · 宾语 the summit','主语 We · 谓语 paused · 目的 to catch our breath','主语 Every journey · 谓语 begins · 介词短语 with a single step']];
 return esc(parts[clip][line]||row[6])
}
function showCaptionCard(idx=wordPos){
 track.pause();stopVoices();wordPos=idx;
 const row=unit(clip,line),rows=currentLesson().lines;
 let d=$('#definition');if(!d){d=document.createElement('aside');d.id='definition';d.className='definition'}
 const source=route==='radio'?'电脑声音转文字':'视频字幕';
 newFloat(source+'　'+clock(row[0]),`<div class="cardDirection">英语　→　简体中文 ${nlink('问 AI','ask')}</div>
 <div class="cardTranslation"><small>译文</small><p>${row[2]}</p><small>原文 · 点词查义</small>
 <p lang="en" id="cardEn">${tokenLine(row[1],'card-word',idx)}</p></div><div id="targetSlot"></div>
 <div class="cardFoot">${nlink('句子结构','grammar')+nlink('认识','familiar')+nlink('不认识','unfamiliar')+nlink('重听','repeatLive')}</div>
 <p id="grammarText" hidden>${grammarInfo()}</p>
 <details class="neighbors"><summary data-act="neighbors">上下句与时间微调</summary>${[line-1,line+1].filter(i=>rows[i]).map(i=>btn(rows[i][1],'otherLine','',false,'data-line="'+i+'"')).join('')}<div>字幕偏移 <input type="range" aria-label="字幕偏移" min="-1.5" max="1.5" step=".1" value="${pref.delay}" id="offset"><output id="seconds">${pref.delay}s</output></div></details>`,'caption');
 $('#targetSlot').append(d);d.hidden=false;
 $('#offset').oninput=e=>{pref.delay=+e.target.value;$('#seconds').textContent=pref.delay+'s';savePrefs()};
 showTerm(fromLesson(clip,line,idx));
 if($('#caption'))refreshCaption(true)
}
function nativeMedia(){
 listenView();
 const l=currentLesson();const player=$('#player');
 const title=`<div class="mediaHeader"><span>${ico('play',16)} 正在播放　·　${l.heading}</span><button data-act="choose-clip">切换视频 ${ico('down',13)}</button></div>`;
 main.insertAdjacentHTML('afterbegin',title);
 const park=document.createElement('div');park.hidden=true;park.id='park';main.append(park);
 for(const node of [$('#definition'),$('.other'),$('.scriptList')])park.append(node);
 $('.playHint').innerHTML=`<span>${ico('captions',15)} 内嵌英文字幕　·　点击悬浮球暂停取词</span>${nlink('字幕列表与导出','mediaList')}`;
 if(route==='radio'){
  main.classList.add('broadcast');$('#caption').hidden=true;
  player.insertAdjacentHTML('afterbegin',`<div class="radioCover"><div class="album"><img alt="" src="assets/${l.art}.webp"><strong>TRAIL<br>NOTES.</strong></div><div class="series"><small>FLOWORD　/　PODCAST</small><h2>${l.name}</h2><p>${l.heading}　·　英语播客</p>
  <div class="spectrum">${Array.from({length:47},(_,i)=>`<i style="--n:${i};height:${12+Math.sin(i*.53+3)**2*69}%;animation-delay:${-i*.123}s"></i>`).join('')}</div></div></div>`);
  $('.playHint').textContent='正在用预录播客模拟电脑声音，未获取系统音频。';
  $('#player').insertAdjacentHTML('beforeend',`<div id="liveBar" class="${pref.cinema?'cinema':''}">
  <div class="liveControls"><span class="grab">⠿</span> <span>英语　⇄　简中</span>
  ${ib('prev','back','上一句')+ib('next','arrow','下一句')}<button id="cinema" data-act="cinema">电影字幕</button>
  ${ib('radioStyle','settings','字幕外观')+ib('radio-star','star','收藏当前句')}<button data-act="stopRadio">停止</button></div><div id="liveWords"></div></div>`);
  const bar=$('#liveBar');bar.style.setProperty('--sub-size',pref.size+'px');bar.style.setProperty('--sub-alpha',pref.opacity/100);
  const grip=$('.grab');grip.onpointerdown=e=>{const y=e.clientY,original=bar.offsetTop;grip.setPointerCapture(e.pointerId);grip.onpointermove=ev=>{bar.style.bottom='auto';bar.style.top=clamp(original+ev.clientY-y,0,player.clientHeight-bar.offsetHeight)+'px'};grip.onlostpointercapture=()=>grip.onpointermove=null};
  updateRadio()
 }else main.classList.remove('broadcast');
}
function updateRadio(){
 if(route!=='radio'||!$('#liveWords'))return;
 if(liveRecord)liveRows.add(line);
 const r=unit(clip,line);
 $('#liveWords').innerHTML=`<div lang="en">${tokenLine(r[1],'liveTerm',-1)}</div>${mode===1?'':'<strong>'+r[2]+'</strong>'}`;
 const b=$('[data-act="radio-star"]');if(b)b.innerHTML=ico('star',18,hasItem(fromLesson(clip,line,r[3])))
}
function videoConfig(){
 main.innerHTML=`<div class="nativePage">${nativeTitle('视频字幕',btn('换肤','switchTheme','pal'))}
 <div class="nativeBox"><h3>悬浮双语字幕</h3><p>选择声音来源，开始后显示原文和译文。模拟桌面使用英语播客样本。</p>
 <div class="row"><select id="voiceSource" aria-label="实时翻译来源"><option>电脑声音转文字</option><option>字幕文件</option></select><select aria-label="播放设备"><option>默认播放设备（示例）</option><option>耳机（示例）</option></select><span>英语　→　简体中文</span></div>
 <label class="nativeCheck"><input type="checkbox" id="recordOpt" data-act="record" ${liveRecord?'checked':''}>本次保留字幕供导出</label>
 <div class="row">${btn('开始实时翻译','startRadio','play',true)+btn('仅听写原文','plainRadio','wave')+btn('字幕外观','radioStyle','settings')}</div></div>
 ${liveRows.size?settingTile('可导出的字幕',lessons[recordedClip].name+' · '+liveRows.size+' 句，关闭页面后清空。',btn('导出字幕','radioExport','download',true)):''}
 <h3 class="nSection">点悬浮球暂停查词</h3>
 ${settingTile('网页与视频','浏览器联动、字幕文件、本机听写、画面识别。',btn('播放示例','openMedia','play'))}
 ${settingTile('常用选项','悬浮球、字幕位置、语音识别与快捷键。',btn('全部选项','videoPrefs','settings'))}
 </div>`;
 $('#voiceSource').onchange=e=>{if(e.target.selectedIndex){toast('已载入示例字幕文件，开始后跟随原声');recordedClip=0}}
}
function startRadio(plain){
 clip=0;line=0;wordPos=unit(0,0)[3];mode=plain?1:0;liveRows.clear();recordedClip=clip;radioRunning=true;
 movingStep=true;desktopOpen('radio');movingStep=false;jump(0,true);updateRadio()
}
function screenConfig(){
 main.innerHTML=`<div class="nativePage">${nativeTitle('屏幕取词',btn('换肤','switchTheme','pal'))}
 <p>在应用上方框住一行英文，识别之后直接取词、朗读或提问。</p>
 <div class="row">${btn('开始框选翻译','capture','crop',true)+btn('框选提问','captureAsk','spark')+btn('翻译剪贴板','pasteDemo','copy')+btn('静默识别','silentOcr','list')}</div>
 <h3 class="nSection">当前状态</h3>${settingTile('本机文字识别','体验桌面只识别图片中的英文。完整版支持七门外语。',btn('语言设置','languages'))}
 ${settingTile('全局划词与悬浮查词','打开阅读样例，选中英文试一试。',btn('阅读网页','toWeb'))}
 ${settingTile('常用选项','自动翻译、悬浮查词和固定位置。',btn('设置','selectPrefs','settings'))}</div>`
}
function photoView(){
 cropView();const shell=$('.duo');
 const park=document.createElement('div');park.id='park';park.hidden=true;main.append(park);park.append($('.pile'));
 $('#main').classList.toggle('armed',captureActive);
 $('#cropStatus').textContent='点悬浮球后，在图片上拖动鼠标。';
 $('.cropCard .panelTitle h2').textContent=ownPicture?'本机图片':'湖畔明信片.png';
 const surface=$('#photo');
 surface.addEventListener('pointerdown',e=>{if(!captureActive){e.stopImmediatePropagation();toast('先点击右侧 FloWord 悬浮球，开始框选')}},true);
 surface.addEventListener('pointerup',()=>{if(captureActive&&box[2]-box[0]>.04)requestAnimationFrame(()=>{if(route==='crop'&&!$('#ocr').disabled)actions.ocr()})});
}
function armCapture(ask=false){
 if(route!=='crop')desktopOpen('crop');
 captureActive=true;askOnCapture=ask;main.classList.add('armed');
 $('#ocr').innerHTML=ico('crop',16)+(ask?'识别并提问':'识别选区');$('#cropStatus').textContent='拖动框选　·　按 A 切换提问　·　Esc 退出';releaseCard()
}
function openCropCard(){
 const pile=$('#park .pile');if(!pile)return;
 captureActive=false;main.classList.remove('armed');
 const translated=recognized.toLowerCase().includes('crystal clear')?'湖水清澈见底。':'';
 newFloat('框选翻译',`<div class="cardDirection">英语　→　简体中文 ${nlink('问 AI','ask')}</div>
 ${!ownPicture&&translated?`<div class="cardTranslation"><small>译文 · 示例</small><p>${recognized.toLowerCase().includes('breeze')?'一阵微风吹过水面。':''}${translated}</p></div>`:''}<div id="cropTarget"></div>`,'crop');
 $('#cropTarget').append(pile);if(activeTerm)termChanged(activeTerm)
}
const webParagraphs=[
 ['We seal summer in a jar.','我们把夏天封进罐子里。','seal 是动词，意思是密封。把夏天装进罐子，写的是把水果的味道留到冬天。'],
 ['Every August, my grandmother would pick the ripest peaches in the garden.','每年八月，外婆总会摘下园子里最熟的桃子。','这里的 would 描述过去反复发生的动作。'],
 ['By winter, the trees were bare. One twist of the lid, and August was back.','入冬后，树木光秃秃的。一拧开罐盖，八月就回来了。','一打开罐子，桃子的香气就带人回到采摘时的八月。']
];
function webView(){
 main.innerHTML=`<div class="webChrome"><div class="row">${ib('showApp','home','回到首页')}<input aria-label="网页地址" readonly value="本地示例　/　The Orchard · August">${btn('网站设置','sitePrefs','settings')}</div></div>
 <div id="webPage"><div class="webMast">The Orchard<span>FIELD NOTES　/　08</span></div>
 <img src="lab/peach.webp" class="webPeach" alt="桃子"><em>Summer Journal</em><h1>Peach season.</h1>
 <section id="webArticle">${webParagraphs.map(([en],j)=>`<p data-index="${j}">${tokenize(en,(w,i)=>`<span class="articleWord" data-word="${w}" role="button" tabindex="0" data-act="webWord" data-idx="${i}" data-line="${j}">${w}</span>`)}</p>`).join('')}</section>
 <div class="row">${btn('选中第一句','selectDemo','edit')+btn('粘贴翻译','pasteDemo','copy')}</div><small>鼠标悬停查词，或拖选文字。此阅读材料和讲解均为演示内容。</small></div>`;
 $$('.articleWord').forEach(b=>{
  b.onpointerenter=e=>{clearTimeout(menuHover);if(e.pointerType==='mouse'&&!e.buttons&&pref.hover&&pref.web&&picker.hidden)menuHover=setTimeout(()=>{if(!cardPinned&&!window.getSelection().toString().trim()&&b.isConnected){selectWord(+b.dataset.line,+b.dataset.idx);completed('webWord')}},370)};
  b.onpointerleave=()=>clearTimeout(menuHover);
  b.onkeydown=e=>{if(e.key==='Enter')b.click()}
 });
 $('#webArticle').onpointerup=e=>{const anchor=e.target.closest('p');setTimeout(()=>{
  const txt=window.getSelection().toString().trim();if(txt&&anchor&&route==='web'){selectedText=txt;selectedLine=+anchor.dataset.index;selectionToolbar(anchor);completed('selectDemo')}
 },0)}
}
function selectionToolbar(anchor){
 if(!pref.web){toast('当前网页已关闭授权，请先在网站设置中开启');return}
 if(pref.autotranslate){actions.translateSelection();return}
 openMiniMenu(anchor,miniRow('翻译','translateSelection','dict')+miniRow('讲解','explainSelection','spark')+miniRow('收藏','collectSelection','star'))
}
function selectWord(n,i,full=false){
 if(!pref.web){toast('请先在网站设置中授权当前网页');return}
 selectedLine=n;const [en,zh,note]=webParagraphs[n],w=terms(en)[i]||terms(en)[0];
 const v=entry({en,zh,word:w,pos:i,line:n,kind:'web',label:'The Orchard',context:w==='seal'?['密封，封住','动词','seal summer in a jar',note,'/siːl/']:undefined});
 $$('[data-word]').forEach(b=>b.classList.toggle('hot',+b.dataset.line===n&&+b.dataset.idx===i));
 newFloat(full?'划词翻译':'悬浮查词',`<div class="cardTranslation"><p lang="en">${tokenLine(en,'web-card-word',i)}</p>${full?`<p>${zh}</p>`:''}</div><div id="definition" class="definition"></div>`,'term');
 showTerm(v)
}
Object.assign(views,{listen:nativeMedia,radio:nativeMedia,video:videoConfig,pdf:nativeReader,crop:photoView,screen:screenConfig,web:webView});
Object.assign(actions,{
 orb:()=>{if(ballManuallyMoved)return;
  if(mainWin.hidden){desktopOpen('crop');armCapture();return}
  if(route==='listen'||route==='radio'){if(!card.hidden&&track.paused){if(!cardPinned)releaseCard();startAudio()}else showCaptionCard();return}
  if(route==='pdf'){actions.paperCrop();return}
  armCapture()
 },
 'caption-word':b=>showCaptionCard(+b.dataset.idx),'liveTerm':b=>showCaptionCard(+b.dataset.idx),
 'card-word':b=>{wordPos=+b.dataset.idx;$('#cardEn').innerHTML=tokenLine(unit(clip,line)[1],'card-word',wordPos);refreshCaption(true)},
 pinCard:()=>{cardPinned=!cardPinned;card.classList.toggle('pinnedCard',cardPinned);toast(cardPinned?'已固定结果卡':'已取消固定')},
 dismiss:()=>{releaseCard();cardPinned=false},
 whole:()=>{if(activeTerm?.origin==='clip')playSource(activeTerm.clip,activeTerm.line);else if(activeTerm)say(activeTerm.en)},
 ask:()=>{const v=activeTerm;if(!v)return;sampleQA('问 AI · '+v.word,v.en,v.context?.[3]||v.meaning||'请先选择一个英文单词。',v.zh,v.word)},
 copySelection:async()=>{try{await navigator.clipboard.writeText(activeTerm.en);toast('已复制原句')}catch{toast('请选中原句自行复制')}},
 grammar:()=>{$('#grammarText').hidden=!$('#grammarText').hidden;$('#grammarText').scrollIntoView({block:'nearest'})},
 familiar:()=>{local('fw.sim.known.'+activeTerm.word,'yes');toast('已标记认识，复习排期不变')},
 unfamiliar:()=>{local('fw.sim.known.'+activeTerm.word,'no');toast('已标记不认识，复习排期不变')},
 otherLine:b=>{jump(+b.dataset.line);showCaptionCard()},
 repeatLive:()=>{if(['listen','radio'].includes(route)){releaseCard();jump(line,true)}else launch('listen')},
 theatre:()=>actions.maximize(),
 mediaList:()=>showDialog(`<h2>逐句字幕</h2>${currentLesson().lines.map(([t,en,zh],i)=>`<button class="historyRow" data-act="mediaJump" data-line="${i}"><b>${clock(t)}　${en}</b><small>${zh}</small></button>`).join('')}${btn('导出双语字幕','export-sub','download',true)}`),
 mediaJump:b=>{modal.close();releaseCard();jump(+b.dataset.line,true)},
 record:b=>{liveRecord=b.checked;pref.record=liveRecord;savePrefs()},
 startRadio:()=>startRadio(false),plainRadio:()=>startRadio(true),
 stopRadio:()=>{radioRunning=false;movingStep=true;desktopOpen('video');movingStep=false},
 cinema:b=>{pref.cinema=!pref.cinema;savePrefs();$('#liveBar')?.classList.toggle('cinema',pref.cinema)},
 'radio-star':b=>{track.pause();const v=fromLesson(clip,line,unit(clip,line)[3]);
  if(hasItem(v)){beginStudy([v],'gap');return}
  book.unshift({...v,created:Date.now(),due:0,level:0,wrong:0});fly(b);persist();quiz=null;updateRadio();toast('已收藏，再点星标练习')},
 radioStyle:()=>{showDialog(`<h2>字幕外观</h2><label>字号 <input id="subPx" type="range" min="15" max="34" value="${pref.size}"></label><label>不透明度 <input id="subAlpha" type="range" min="20" max="100" value="${pref.opacity}"></label><div class="nativeBox" id="previewSub">The lake was crystal clear.<br>湖水清澈见底。</div>`);
  const change=()=>{pref.size=+$('#subPx').value;pref.opacity=+$('#subAlpha').value;savePrefs();$('#previewSub').style.fontSize=pref.size+'px';$('#previewSub').style.opacity=pref.opacity/100;$('#liveBar')?.style.setProperty('--sub-size',pref.size+'px');$('#liveBar')?.style.setProperty('--sub-alpha',pref.opacity/100)};
  $('#subPx').oninput=$('#subAlpha').oninput=change;change()},
 radioExport:()=>showDialog(`<h2>导出本场字幕</h2><p>${liveRows.size} 条已记录的双语字幕</p><div class="row">${btn('另存 SRT','exportLive','download',true,'data-type="srt"')+btn('另存 TXT','exportLive','download',false,'data-type="txt"')}</div>`),
 exportLive:b=>{const l=lessons[recordedClip],t=b.dataset.type;
  downloadText('FloWord-podcast.'+t,[...liveRows].sort((a,b)=>a-b).map((n,k)=>(t==='srt'?`${k+1}\n${asSrt(l.lines[n][0])} --> ${asSrt(endAt(l,n))}\n`:'')+l.lines[n].slice(1,3).join('\n')).join('\n\n'));modal.close()},
 capture:()=>armCapture(),captureAsk:()=>armCapture(true),silentOcr:()=>armCapture(),
 ocr:async()=>{if(!captureActive){armCapture();return}await recognize();if(route==='crop'&&recognized){openCropCard();completed('recognized');if(askOnCapture)actions.ask()}},
 'apply-ocr':()=>{toolActions['apply-ocr']();completed('edit-ocr')},
 paperAsk:()=>{if(localPDF)return toast('自选 PDF 支持提取和点词，问答请用示例文献');const p=FloPaper[pageNum].paras[paraNo];sampleQA('段落提问 · 第 '+(paraNo+1)+' 段',p.en,p.note,p.zh,p.phrase)},
 paperCrop:()=>{if(!$('#paper')||localPDF)return toast('框选提问使用示例文献');$('#paper').classList.toggle('asking');toast('在原页拖动框选需要解释的段落')},
 remember:b=>{pref.remember=b.checked;if(!b.checked)delete pref.reading;rememberPage();savePrefs();toast(b.checked?'已记住页码和译文':'已停止记忆本文件')},
 changePaper:()=>{usePaper(paperKind!=='research');nativeDraw()},
 pageFind:()=>{showDialog('<h2>搜索原文</h2><form id="paperSearch" class="row"><input value="context" placeholder="输入英文"><button class="wbtn accent">查找</button></form><div id="paperSearchResult"></div>');
  $('#paperSearch').onsubmit=e=>{e.preventDefault();const text=norm($('#paperSearch input').value);const hits=FloPaper.flatMap((p,i)=>p.paras.map((para,k)=>norm(para.en).includes(text)?`<button class="historyRow" data-act="openMatch" data-page-no="${i}" data-par="${k}">第 ${i+1} 页　${esc(para.en)}</button>`:'')).join('');$('#paperSearchResult').innerHTML=hits||'找不到匹配的段落'}},
 openMatch:b=>{pageNum=+b.dataset.pageNo;paraNo=+b.dataset.par;modal.close();nativeDraw()},
 translate:b=>{toolActions.translate(b);rememberPage()},'show-all':()=>{toolActions['show-all']();rememberPage()},
 webWord:b=>{if(!window.getSelection().toString().trim())selectWord(+b.dataset.line,+b.dataset.idx)},
 'web-card-word':b=>selectWord(selectedLine,+b.dataset.idx,true),
 selectDemo:()=>{selectedText=webParagraphs[0][0];selectedLine=0;const a=$('#webArticle p');const r=document.createRange();r.selectNodeContents(a);window.getSelection().removeAllRanges();window.getSelection().addRange(r);selectionToolbar(a)},
 translateSelection:()=>{window.getSelection().removeAllRanges();const en=webParagraphs[selectedLine][0];selectWord(selectedLine,selectedText===en&&selectedLine===0?1:Math.max(0,terms(en).findIndex(w=>norm(w)===norm(terms(selectedText)[0]||''))),true)},
 explainSelection:()=>{actions.translateSelection();actions.ask()},
 collectSelection:b=>{actions.translateSelection();if(!hasItem(activeTerm))saveTerm(activeTerm,b)},
 pasteDemo:()=>{showDialog(`<h2>翻译剪贴板</h2><p>请在下方粘贴英文，本页不会自动读取系统剪贴板。</p><textarea id="paste" rows="3" maxlength="1500">I can can peaches.</textarea>${btn('查词与翻译','pasteLookup','dict',true)}`)},
 pasteLookup:()=>submitLookup($('#paste').value),
 openMedia:()=>launch('listen')
});
track.addEventListener('timeupdate',()=>{if(route==='listen'&&guideOpen&&screenRoom==='listen'&&guideStep()?.[2]==='orb'&&track.currentTime>=endAt(currentLesson(),line)-.42)track.pause();if(route==='radio'&&liveLast!==line){liveLast=line;updateRadio()}});
