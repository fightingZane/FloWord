"use strict";
let guideIndex=0,guidePlan=[],movingStep=false,lastPick='',chosenFeature=-1,featureMode=false,ignoreNext=false,waitTimer=0;
const guideStep=()=>guidePlan[guideIndex];
const listRooms=['pdf','listen','radio','web','crop','dict','book','review','settings'];
const descriptions={
 pdf:'读一篇关于单词记忆的文献，点词、翻译、框选和提问。',listen:'电影正在播放，点 FloWord 悬浮球，暂停看字幕。',radio:'只有声音没有字幕，试试悬浮双语听写和导出。',web:'鼠标停在生词上，拖选一段英文，原地阅读翻译。',crop:'收到一张英文图片，框住文字，识别后再追问。',dict:'在已安装的 FloWord 里查词，分辨同一个词的不同意思。',book:'从原句找到来源、编辑标签，把词条带到 Anki。',review:'在原句中答题，慢听漏词，看看下次什么时候复习。',settings:'选择本机 AI、改快捷键、换肤，备份学习数据。',home:'从首页开始，自由探索每个窗口。'
};
function tileImage(k){
 if(k==='listen'||k==='web'||k==='crop')return `<img class="tilePic" src="assets/${k==='listen'?'lake':k==='web'?'desk':'hills'}.webp" alt="">${k==='web'?'<i>Article</i>':k==='crop'?'<b class="finderBox"></b>':ico('play',24)}`;
 if(k==='pdf')return '<img class="miniPaper" src="desktop/research-0.webp" alt=""><strong>PDF</strong>';
 if(k==='radio')return `<div class="waveGlyph">${Array.from({length:13},(_,j)=>'<i style="--delay:'+(j/9)+'s;height:'+(12+Math.abs(Math.sin(j*1.06))*67)+'%"></i>').join('')}</div>`;
 if(k==='dict')return '<i>Aa</i><span>词</span>';
 if(k==='book')return '<div class="tinyBook">A<span>★</span></div>';
 if(k==='review')return '<div class="tinyCard">A<span>✓</span></div>';
 return `<div class="wheel">${ico('gear',41)}</div>`
}
function launcher(){
 closeCoach();if(modal.open)modal.close();track.pause();stopVoices();picker.hidden=false;featureMode=false;$('#smallMenu').hidden=true;
 picker.innerHTML=`<div class="pickerPane"><div class="pickerCaption">${logomark}<strong>FloWord</strong> <span>Windows 桌面体验</span>${ib('leave-picker','close','进入模拟桌面')}</div>
 <div class="pickerBody"><div class="pickerIntro"><div><h1>想先试哪个场景？</h1><p>这台模拟电脑已经装好 FloWord。选一个场景，跟着指引亲手试。</p></div>
 <button class="indexBtn" data-act="catalog">${ico('list',18)} 功能索引 <small>${featureCards.length}</small></button></div>
 <div class="roomTiles">${listRooms.map((k,i)=>`<button data-act="scene" data-key="${k}" class="roomTile" aria-label="${rooms[k].title}"><div class="tileArt tile-${k}">${tileImage(k)}</div><div class="roomCopy"><b>${rooms[k].title}</b><span>${rooms[k].tag}</span><em>${rooms[k].steps.length} 步体验 ${ico('arrow',14)}</em></div></button>`).join('')}</div>
 <div class="pickerBottom"><span>${ico('shield',16)} 模拟场景使用示例材料，个人收藏仅存本浏览器。</span>${btn('直接打开 FloWord','scene','arrow',true,'data-key="home"')}</div></div></div>`;
 history.replaceState(null,'',location.pathname+location.search+'#scenes')
}
function catalog(){
 track.pause();stopVoices();picker.hidden=false;featureMode=true;$('#smallMenu').hidden=true;
 picker.innerHTML=`<div class="pickerPane"><div class="pickerCaption">${logomark} FloWord　/　功能索引 ${ib('leave-picker','close','关闭索引')}</div>
 <div class="catalogBody"><div class="split"><h2>查找一个功能</h2>${nlink('返回场景选择','launcher')}</div>
 <div class="catalogFilters"><input type="search" id="featureFind" aria-label="搜索功能" placeholder="例如：字幕导出、OCR、Anki、离线……"><select id="featureFilter" aria-label="按场景筛选"><option value="">全部场景</option>${Object.keys(rooms).map(k=>`<option value="${k}">${rooms[k].title}</option>`).join('')}</select></div>
 <p id="featureCount"></p><div id="featureList"></div></div></div>`;
 $('#featureFind').oninput=$('#featureFilter').onchange=paintFeatures;paintFeatures();if(innerWidth>760)$('#featureFind').focus()
}
function findFeature(i){
 let [key,at]=featureTargets[i].split(':');
 if([3,6,56].includes(i))return {key:'listen',idx:2};
 if([16,23,24,51].includes(i))return {key:'dict',idx:1};
 if(i===14)return {key:'web',idx:0};
 if(i===19)return {key:'crop',idx:0};
 if(i===20)return {key:'crop',idx:1};
 if(i===41)return {key:'settings',tab:'video',idx:0};
 if(i===60)return {key:'home',idx:0};
 if(i===53)return {key:'radio',idx:1};
 if(i===54)return {key:'crop',idx:4};
 return key==='prefs'?{key:'settings',tab:at,idx:0}:{key,idx:+at}
}
const featureExtras=[
 ['双语字幕导出 TXT / SRT','radio',0,'先开启字幕记录，再开始播放。停止后仍可按场次另存。'],
 ['听写漏词慢放','review',2,'在听写框里故意漏掉一个词，检查答案后慢速重听。'],
 ['回到视频原时间点','book',4,'打开一个收藏来源，回到当时的片段。'],
 ['PDF 段落提问','pdf',3,'从左栏选择一段，在右侧打开可追问的讲解。'],
 ['切换 20 套皮肤','settings',2,'在设置里选择一种配色，窗口会立即换肤。'],
 ['连同原句收藏','listen',3,'把词、例句和当时的播放位置一起保存。']
];
function paintFeatures(){
 const q=norm($('#featureFind').value),key=$('#featureFilter').value;
 const row=(n,t,c,d,k)=>`<button class="featureItem" data-act="tryFeature" data-index="${n}"><div><b>${esc(t)}</b><small>${esc(c)}</small><p>${esc(d)}</p></div><span>${rooms[k].title} ${ico('arrow',15)}</span></button>`;
 const list=featureCards.flatMap(([t,c,d],i)=>{
  const {key:k}=findFeature(i);
  if((key&&key!==k)||(q&&!norm([t,c,d,rooms[k].title,rooms[k].tag].join(' ')).includes(q)))return [];
  return row(i,t,c,d,k)
 });
 const tips=q?featureExtras.flatMap(([t,k,idx,desc],i)=>!key||key===k?norm(t+desc).includes(q)?[row(i+featureCards.length,t,'快捷定位',desc,k)]:[]:[]):[];
 $('#featureCount').textContent=`${list.length} / ${featureCards.length} 项功能${tips.length?' · '+tips.length+' 条快捷定位':''}　点击条目打开对应场景。`;
 $('#featureList').innerHTML=tips.join('')+list.join('')||'<p>没有找到匹配项，换个词试试。</p>';
 $('#featureList').scrollTop=0
}
function launch(key,index=0,special=null,feature=-1){
 if(!Object.hasOwn(rooms,key))return;
 clearTimeout(waitTimer);closeCoach();picker.hidden=true;modal.close();$('#smallMenu').hidden=true;
 screenRoom=key;chosenFeature=feature;guidePlan=rooms[key].steps;guideIndex=index;
 activeSetting=special||'service';
 if(special)guidePlan=[['settings','[data-tab="'+special+'"]','prefTab','打开'+runtimeNames[special],'点亮对应选项，试试更改配置。示例设置只对当前模拟桌面生效。']];
 if(key==='pdf'){usePaper(true);if(!special){pageNum=0;paraNo=0;paperShown.delete('0.0')}}
 if(key==='listen'){clip=lessons.findIndex(l=>l.id===deepLink.get('clip'));if(clip<0)clip=1;line=clamp(parseInt(deepLink.get('line'))||0,0,lessons[clip].lines.length-1);wordPos=unit(clip,line)[3];mode=1;cycle=false}
 if(key==='radio'){liveRecord=false;radioRunning=false;liveRows.clear();recordedClip=0}
 if(key==='crop'){recognized='';ownPicture=false;box=sampleBox();captureActive=false;askOnCapture=false}
 if(key==='web'){pref.web=true;pref.autotranslate=false;cardPinned=false}
 if(['listen','crop'].includes(key))pref.ball=true;
 if(key==='review'){quiz=null;modeName='gap'}
 if(key==='book'||key==='pdf'){sourceFilter='all';tagFilter='全部';bookFilter='';marks.clear();selectedId='';editing=false}
 if(key==='dict')queryText='I can can peaches.';
 if(key==='settings'&&index>0)activeSetting='service';
 placeDefault(mainWin);placeDefault(orb);appMax=false;
 guideOpen=true;$('#workArea').classList.add('guided');coach.hidden=false;
 history.replaceState(null,'',location.pathname+location.search+'#'+(key==='home'?'home':key));
 enterStep(true);
 if(feature>=0){
  const s=focusPlan(feature,guideStep());
  guidePlan=[s];guideIndex=0;
  prepFeature(feature);paintSteps()
 }
}
function enterStep(initial=false){
 const item=guideStep();
 if(!item)return finishGuide();
 const [key,sel]=item;
 movingStep=true;
 if(initial||route!==key||mainWin.hidden){
  if(key==='video'&&guideIndex===5&&!liveRows.size){liveRows=new Set([0,1]);liveRecord=true}
  if(key==='dict'&&screenRoom==='dict')queryText='I can can peaches.';
  if(key==='review')quiz=null;
  if(key==='radio'){liveRecord=true;startRadio(false)}
  else desktopOpen(key);
  if(key==='listen')jump(line,false,wordPos)
 }
 if(screenRoom==='pdf'&&key==='pdf'){
  if(guideIndex===1&&!paperShown.has(pageNum+'.0')){paperShown.add(pageNum+'.0');paraNo=0;renderTranslation()}
  if(guideIndex===2&&!activeTerm)paperPick(0,3)
 }
 if(screenRoom==='listen'){
  if(guideIndex>=2&&guideIndex<=4&&card.hidden)showCaptionCard();
  if(guideIndex===5&&cycle)cycle=false;
  if(guideIndex===5&&!card.hidden){if(innerWidth<=760)releaseCard();else card.style.maxHeight='65%'}
 }
 if(screenRoom==='web'){
  if(guideIndex===1)releaseCard();
  if(guideIndex===2&&!$(sel))actions.selectDemo();
  if(guideIndex>=3&&card.hidden)selectWord(0,1,true)
 }
 if(screenRoom==='crop'){
  if(guideIndex===1&&!captureActive)armCapture();
  if(initial&&guideIndex>1&&card.hidden){recognized=EXCERPT;renderOcr();openCropCard()}
 }
 if(screenRoom==='book'&&guideIndex===2&&!editing)actions.editEntry();
 if(screenRoom==='review'){
  if(guideIndex===1&&quiz.selected!=='choice')actions.mode({dataset:{mode:'choice'}});
  if(guideIndex>=3&&quiz.selected!=='dictate')actions.mode({dataset:{mode:'dictate'}})
 }
 movingStep=false;paintSteps()
}
function paintSteps(){
 if(!guideOpen)return;
 const room=rooms[screenRoom],s=guideStep();
 if(!s)return finishGuide();
 const f=chosenFeature>=0&&chosenFeature<featureCards.length?featureCards[chosenFeature]:null;
 coach.innerHTML=`<div class="coachTop"><b>${ico('spark',17)} 操作指引</b>${ib('quietCoach','close','关闭指引')}</div>
 <div class="mission"><small>${room.title}　·　${guideIndex+1} / ${guidePlan.length}</small>
 <div class="stepBars">${guidePlan.map((_,i)=>`<i class="${i<=guideIndex?'filled':''}"></i>`).join('')}</div>
 <h2>${esc(s[3])}</h2><p>${esc(s[4])}</p>
 ${f?`<div class="special"><b>${esc(f[0])}</b><p>${esc(f[2])}</p></div>`:''}
 <div class="row stepButtons"><button data-act="assist">演示这一步 ${ico('play',13)}</button><button data-act="skipStep">跳过 ${ico('arrow',14)}</button></div></div>
 <div class="checklist">${guidePlan.map((step,i)=>`<button data-act="stepPick" data-i="${i}" class="${i===guideIndex?'here':''}"><i>${i<guideIndex?'✓':i+1}</i>${esc(step[3])}</button>`).join('')}</div>
 <div class="otherRooms">${nlink('换个场景','launcher')+nlink('全部功能','catalog')}</div>`;
 revealTarget()
}
function targetControl(){
 const s=guideStep();if(!s)return;
 let el=$(s[1]);
 if(s[2]==='guess')el=$('.guessAnswers');
 if(s[2]==='dict-word')el=$$('.resultWords .token')[2]||el;
 if(chosenFeature===21)el=$('#openMyPdf');
 if(chosenFeature===47&&innerWidth<400)el=$('#quickForm');
 if(route==='listen'&&guideIndex===2)el=$$('#cardEn .token')[wordPos]||el;
 if(el&&!el.getClientRects().length)return;
 return el
}
function revealTarget(){
 clearTimeout(highlighter);
 let n=0;
 const wait=()=>{
  if(!guideOpen||!guideStep())return;
  const t=targetControl();n++;
  if(!t&&n<7){highlighter=setTimeout(wait,65);return}
  if(t&&t!==orb&&!t.classList.contains('sourceCanvas'))t.scrollIntoView({block:'nearest',inline:'nearest',behavior:'instant'});
  locateGuide();if(n<3)highlighter=setTimeout(wait,160)
 };
 requestAnimationFrame(wait)
}
function locateGuide(){
 const dot=$('#beacon'),el=guideOpen&&picker.hidden&&!modal.open&&targetControl();
 if(!el||mainWin.hidden){dot.hidden=true;return}
 const r=el.getBoundingClientRect(),m=monitor.getBoundingClientRect(),x=Math.max(r.left,m.left+4),y=Math.max(r.top,m.top+2);
 const w=Math.min(r.right,m.right-4)-x,h=Math.min(r.bottom,m.bottom-2)-y;
 if(w<3||h<3){dot.hidden=true;return}
 dot.hidden=false;Object.assign(dot.style,{left:x-4+'px',top:y-4+'px',width:w+8+'px',height:h+8+'px'});
}
function closeCoach(){
 guideOpen=false;coach.hidden=true;$('#beacon').hidden=true;$('#workArea').classList.remove('guided');clearTimeout(highlighter);clearTimeout(waitTimer);
 requestAnimationFrame(fitWindow)
}
function completed(event,el){
 if(!guideOpen||!guideStep()||event!==guideStep()[2]||movingStep)return;
 if(event==='prefTab'&&el&&!el.matches(guideStep()[1]))return;
 if(event==='mode'&&el&&!el.matches(guideStep()[1]))return;
 if(event==='keep'&&!hasItem(activeTerm||{}))return;
 if(event==='guess'&&el&&+el.dataset.i!==demoExamples[guess][3])return;
 if(event==='record'&&!liveRecord)return;
 const before=guideIndex,initialRoute=route;
 clearTimeout(waitTimer);
 const after=()=>{
  if(!guideOpen||before!==guideIndex||initialRoute!==route)return;
  guideIndex++;if(guideIndex>=guidePlan.length){finishGuide();return}
  if(modal.open){modal.addEventListener('close',()=>{if(guideOpen)enterStep()},{once:true});return}
  enterStep()
 };
 waitTimer=setTimeout(after,['record','startRadio','stopRadio','homeLookup','goSource'].includes(event)?0:reduced()?45:195)
}
function finishGuide(){
 guideIndex=guidePlan.length;$('#beacon').hidden=true;
 const k=listRooms[(listRooms.indexOf(screenRoom)+1)%listRooms.length];
 coach.innerHTML=`<div class="coachTop"><b>${ico('check',18)} 完成体验</b>${ib('quietCoach','close','关闭指引')}</div>
 <div class="mission endMission"><div class="winStar">${ico('star',33,true)}</div><h2>${rooms[screenRoom].title}</h2><p>继续在当前窗口操作，或换一个场景。已收藏的词会保留在模拟电脑中。</p>
 <button class="nextRoom" data-act="scene" data-key="${k}">接着试 · ${rooms[k].title} ${ico('arrow',16)}</button></div><div class="otherRooms">${nlink('全部场景','launcher')+nlink('自由操作','quietCoach')}</div>`
}
function assist(){
 const s=guideStep();if(!s)return;
 if(s[2]==='guess'){$$('.guessAnswers button')[demoExamples[guess][3]].click();return}
 if(s[2]==='recognized'){if(!$('#ocr').disabled)actions.ocr();else toast('图片还在打开，请稍后再试');return}
 if(s[2]==='keep'&&activeTerm&&hasItem(activeTerm)){completed('keep');return}
 const t=targetControl();if(!t){enterStep(true);return}
 if(chosenFeature>=0&&demoFeature(chosenFeature,t))return;
 t.scrollIntoView({block:'nearest'});if(s[2]==='answered'&&s[1]==='.optionGrid'){
  const k=$$('.optionGrid button').find(el=>el.textContent.includes(quiz.pool[quiz.pos]?.meaning));if(k)k.click()
 }else t.click()
}
function advanceGuide(signal){completed(signal)}
function endGuide(){closeCoach()}
Object.assign(actions,{
 launcher,catalog,restart:()=>launch(screenRoom||'home'),quietCoach:closeCoach,
 'leave-picker':()=>{picker.hidden=true;if(mainWin.hidden){screenRoom='home';desktopOpen('home')}locateGuide()},
 tryFeature:b=>{
  const i=+b.dataset.index;
  if(i>=featureCards.length){const [,k,n]=featureExtras[i-featureCards.length];launch(k,n);return}
  const {key,idx,tab}=findFeature(i);launch(key,idx,tab,i)
 },
 assist,skipStep:()=>{if(guideStep()){guideIndex++;enterStep()}},
 stepPick:b=>{if(chosenFeature>=0){actions.tryFeature({dataset:{index:chosenFeature}});return}guideIndex=+b.dataset.i;enterStep(true)},
 tour:()=>launch(screenRoom)
});
document.addEventListener('click',e=>{
 const b=e.target.closest('[data-act]');if(!b)return;
 const a=b.dataset.act;
 if(a===guideStep()?.[2])completed(a,b);
 if(!modal.open)requestAnimationFrame(locateGuide)
});
modal.addEventListener('close',()=>requestAnimationFrame(locateGuide));
monitor.addEventListener('scroll',locateGuide,true);
function onKey(e){
 if(modal.open)return;
 if(e.key==='Escape'){
  if(!picker.hidden){actions['leave-picker']();return}
  if(!$('#smallMenu').hidden){$('#smallMenu').hidden=true;return}
  if(!card.hidden){releaseCard();return}
  if(captureActive){captureActive=false;main.classList.remove('armed');return}
  if(guideOpen){closeCoach();return}launcher();return
 }
 if(!picker.hidden||e.isComposing)return;
 if((e.ctrlKey||e.metaKey)&&e.key.toLowerCase()==='k'){e.preventDefault();shortcutSearch();return}
 if(e.target.closest('input,textarea,select,[contenteditable]'))return;
 if(e.ctrlKey&&e.key.toLowerCase()==='z'&&lastGrade&&route==='review'){e.preventDefault();lastGrade();return}
 if(e.repeat)return;
 const pressed=[e.ctrlKey?'Ctrl':'',e.altKey?'Alt':'',e.shiftKey?'Shift':'',e.key.toUpperCase()].filter(Boolean).join(' + ');
 const k=keyRows.findIndex((r,i)=>(pref['shortcut'+i]||r[1])===pressed);
 if(k>=0){e.preventDefault();actions[['capture','orb','repeatLive','pasteDemo','silentOcr','mini','captureAsk'][k]]();return}
 if(route==='crop'&&captureActive&&e.key.toLowerCase()==='a'){armCapture(!askOnCapture);return}
 if(['listen','radio'].includes(route)&&!mainWin.hidden){
  const key=({' ':'play',ArrowLeft:'prev',ArrowRight:'next',l:'loop',r:'replay'})[e.key];
  if(key&&!(e.key===' '&&e.target.closest('button'))){e.preventDefault();actions[key]();completed(key)}
 }
 if(route==='review'&&/^[1-4]$/.test(e.key))$$('#question .answer')[+e.key-1]?.click()
}
addEventListener('keydown',onKey);
function enterLocation(){
 const hash=location.hash.slice(1);
 if(hash==='extension'||hash==='install'){screenRoom='home';desktopOpen('home');hash==='extension'?connectInfo():actions.install();return}
 if(hash==='index'||hash==='features'){catalog();return}
 if(hash==='guide'||hash==='preview'){launch('pdf');return}
 if(rooms[hash]){launch(hash);return}
 if(deepLink.has('clip')){launch('listen');return}
 launcher()
}
applySkin(pref.skin);
try{quickHistory=JSON.parse(readLocal('fw.sim.history')||'[]')}catch{}
taskShelf();usePaper();orb.style.opacity=(pref.orbAlpha||100)/100;
fetchLexicon();enterLocation();addEventListener('hashchange',enterLocation);
if('serviceWorker' in navigator&&/\/try\/(index\.html)?$/.test(location.pathname))navigator.serviceWorker.register('./try-offline.js',{scope:'./',updateViaCache:'none'}).catch(()=>{});
