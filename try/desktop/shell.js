"use strict";
Object.assign(svgPaths,{
 home:'M3 11l9-8 9 8v10h-6v-7H9v7H3z',
 menu:'M3 6h18M3 12h18M3 18h18',
 gear:'M4 7l3-3 3 1 2-3 3 1 1 3 4 1 1 4-2 2 1 4-4 3-3-1-2 3-4-1-1-3-3-1-1-4 3-2zM15 12a3 3 0 1 1-6 0 3 3 0 0 1 6 0',
 globe:'M22 12a10 10 0 1 1-20 0 10 10 0 1 1 20 0M2 12h20M12 2q-9 10 0 20 9-10 0-20',
 help:'M8 8a4 4 0 1 1 6 3.5Q12 13 12 16M12 20h.1',
 shrink:'M4 12h16',square:'M4 4h16v16H4z',restore:'M9 7V3h12v12h-4M3 7h14v14H3z',
 cardpin:'M11 3l10 10-4 1-4 6-9-9 6-4zM8 16l-5 5',
 copy:'M9 9h11v12H9zM5 16H3V3h12v2',
 pal:'M12 2a10 10 0 1 0 0 20q3 0 2-3-2-5 4-5 4 0 4-3A10 10 0 0 0 12 2ZM7 10h.2M11 7h.3m4.5 1h.2',
 grid:'M3 3h7v7H3zM14 3h7v7h-7zM3 14h7v7H3zM14 14h7v7h-7z',
 photo:'M3 4h18v16H3zM3 15l6-5 9 10M13 14l3-3 5 4',
 link:'M9 14l6-6M8 8l3-3a5 5 0 0 1 7 7l-2 2m0 1-3 3a5 5 0 0 1-7-7l2-2',
 dots:'M5 12h.1M12 12h.1M19 12h.1'
});
Object.assign(pages,{home:'首页',dict:'查词与翻译',video:'视频字幕',screen:'屏幕取词',web:'学习浏览器',settings:'设置',help:'使用帮助',radio:'电脑声音',crop:'照片',listen:'媒体播放器'});
const mainWin=$('#window'),monitor=$('#monitor'),card=$('#floatCard'),orb=$('#orb'),picker=$('#picker'),coach=$('#coach');
const logomark='<img class="fwIcon" src="assets/floword.svg" width="22" height="22" alt="">';
const menuItems=[['home','首页','home'],['','积累'],['dict','查词与翻译','dict'],['book','单词本','book'],['review','复习','review'],['','取词'],['video','视频字幕','captions'],['screen','屏幕取词','crop'],['web','学习浏览器','globe'],['pdf','PDF 阅读','pdf']];
const externalApps=['listen','crop','radio'];
const skins=studioPalette.map(p=>p[1]);
const getRoom=key=>rooms[key]?key:({video:'radio',screen:'crop',help:'home'}[key]||'home');
let appPage='home',appMax=false,appCollapsed=false,fitSerial=0,screenRoom='home',cardPinned=false,highlighter=0,lastFocused='',resumeInfo=null,guideOpen=false;
let activeSetting='service',deskReady=false,userImage=null,sceneLoop=0,mediaCard='',paperKind='research';
let savedEntry=null,ballManuallyMoved=false;
const icons={listen:'play',crop:'photo',radio:'wave',dict:'dict',web:'globe',settings:'gear',home:'home',book:'book',pdf:'pdf',review:'review'};
const deskTitles={listen:'湖畔清晨.mp4',crop:'湖畔明信片.png',radio:'英语播客',web:'英文网页',pdf:'Recall.pdf',home:'FloWord',book:'单词本',review:'复习'};
function appIcon(key,size=22){
 if(key==='home')return logomark;
 return `<i class="appGlyph gi-${key}">${ico(icons[key]||'home',size)}</i>`
}
function btn(title,act,ic='',main=false,attrs=''){return `<button class="wbtn ${main?'accent':''}" data-act="${act}" ${attrs}>${ic?ico(ic,16):''}${title}</button>`}
function nlink(text,act,attrs=''){return `<button class="nlink" data-act="${act}" ${attrs}>${text}</button>`}
function applySkin(n){
 pref.skin=clamp(n,0,19);const [,name,t,r,b,l,a,bg]=studioPalette[pref.skin];
 document.documentElement.dataset.theme=n<10?'dark':'light';
 for(const [v,x] of Object.entries({top:t,far:r,low:b,edge:l,accent:a,base:bg}))document.documentElement.style.setProperty('--native-'+v,x);
 savePrefs()
}
function nativeNav(){
 const navRow=([id,name,icon])=>id?`<a href="#${id}" data-page="${id}" class="nativeNav" title="${name}" ${route===id?'aria-current="page"':''}>${ico(icon,17)}<span>${name}</span>${id==='book'?`<small id="count" ${book.length?'':'hidden'}>${book.length}</small>`:''}</a>`:`<b class="sectionName">${name}</b>`;
 $('#nav').innerHTML=`<button class="nativeNav collapse" data-act="collapse" aria-label="收起或展开导航">${ico('menu',18)}</button>${menuItems.map(navRow).join('')}<div class="grow"></div>${navRow(['help','使用帮助','help'])}${navRow(['settings','设置','gear'])}`;
 $('#nav').classList.toggle('slim',appCollapsed);
 const b=$('#orb span');b.textContent=book.filter(x=>!x.due||x.due<=Date.now()).length||'';
 $('#taskHome')?.classList.toggle('running',!mainWin.hidden&&!externalApps.includes(route));
}
function titlebar(){
 const ext=externalApps.includes(route);
 $('#titlebar').innerHTML=`<div class="programName">${ext?appIcon(route,14):logomark}<span>${ext?pages[route]+'　·　'+(route==='listen'?currentLesson().name:deskTitles[route]):'FloWord'}</span></div>
 ${ext?'':`<form id="quickForm"><input id="quick" placeholder="查词或翻译　 Ctrl + K" aria-label="快速查词或翻译" maxlength="1500" autocomplete="off"><button title="查找">${ico('dict',14)}</button></form>`}
 <div class="winButtons">${ib('minimize','shrink','最小化')}${ib('maximize',appMax?'restore':'square',appMax?'还原':'最大化')}${ib('closeWindow','close','关闭窗口')}</div>`;
 if($('#quickForm'))$('#quickForm').onsubmit=e=>{e.preventDefault();submitLookup($('#quick').value)};
 $('#titlebar').ondblclick=e=>{if(!e.target.closest('button,form'))actions.maximize()}
}
function taskShelf(){
 $('#shortcuts').innerHTML=['home','pdf','listen','web','radio','crop'].map(k=>`<button class="shortcutApp" data-act="scene" data-key="${k}">${appIcon(k)}<span>${deskTitles[k]}</span></button>`).join('');
 $('#taskbar').innerHTML=`<button class="leftShelf" data-act="launcher" title="选择场景">${ico('grid',18)}<span>选择场景</span></button>
 <div class="pinned">
 <button data-act="launcher" title="开始" aria-label="开始"><i class="windowsMark"></i></button>
 ${['home','web','listen','radio','pdf','crop'].map(k=>`<button data-act="task" data-key="${k}" ${k==='home'?'id="taskHome"':''} title="${deskTitles[k]}" aria-label="切换到${deskTitles[k]}">${appIcon(k,17)}</button>`).join('')}
 </div>
 <div class="tray"><button data-act="tray" title="FloWord 托盘菜单">${logomark}</button><span>中</span><span>${ico('sound',16)}</span><time id="dateClock"></time><button class="showDesktop" title="显示桌面" data-act="minimize"></button></div>`;
 updateClock()
}
function updateClock(){const d=new Date();$('#dateClock').innerHTML=d.toLocaleTimeString('zh-CN',{hour:'2-digit',minute:'2-digit',hour12:false})+'<br>'+d.getFullYear()+'/'+(d.getMonth()+1)+'/'+d.getDate()}
function drag(el,handle,after){
 let info=null;
 handle.addEventListener('pointerdown',e=>{
  if(e.button!==0||e.target.closest('input,button,a,select,textarea')&&e.target!==el||el===mainWin&&appMax||innerWidth<=740&&el!==orb)return;
  const rect=el.getBoundingClientRect();info={a:e.clientX,b:e.clientY,x:rect.left,y:rect.top,changed:false};handle.setPointerCapture(e.pointerId)
 });
 handle.addEventListener('pointermove',e=>{
  if(!info)return;
  const dx=e.clientX-info.a,dy=e.clientY-info.b;
  if(!info.changed&&Math.hypot(dx,dy)<5)return;
  info.changed=true;const box=monitor.getBoundingClientRect();
  el.style.left=clamp(info.x+dx-box.x,0,Math.max(box.width-el.offsetWidth,0))+'px';
  el.style.top=clamp(info.y+dy-box.y,0,Math.max(box.height-Math.min(el.offsetHeight,155),0))+'px';
  el.style.right='auto';el.style.bottom='auto';el.dataset.moved='true';
  locateGuide()
 });
 handle.addEventListener('lostpointercapture',()=>{if(info?.changed&&after)after();info=null})
}
function fitWindow(){
 for(const el of [mainWin,card,orb]){
  if(!el.dataset.moved||el.hidden)continue;
  el.style.left=clamp(el.offsetLeft,0,Math.max(monitor.clientWidth-el.offsetWidth,0))+'px';
  el.style.top=clamp(el.offsetTop,0,Math.max(monitor.clientHeight-el.offsetHeight,0))+'px'
 }
 locateGuide()
}
function placeDefault(el){for(const n of ['left','top','right','bottom','width','height'])el.style[n]='';delete el.dataset.moved}
function nativeDraw(){
 scenicPlayer.detach();viewSerial++;activeTerm=null;main.replaceChildren();main.dataset.view=route;main.scrollTop=0;
 mainWin.dataset.program=route;mainWin.classList.toggle('external',externalApps.includes(route));
 mainWin.classList.toggle('maximized',appMax);
 mainWin.hidden=false;orb.hidden=!pref.ball;$('#smallMenu').hidden=true;
 nativeNav();titlebar();views[route]();
 if(!reduced())main.animate([{opacity:.37,transform:'translateY(9px)'},{opacity:1,transform:'none'}],{duration:240,easing:'ease-out'});
 $$('#taskbar [data-key]').forEach(b=>b.classList.toggle('running',(externalApps.includes(route)?route:'home')===b.dataset.key));
 const n=++fitSerial;requestAnimationFrame(()=>{if(n===fitSerial)fitWindow()})
}
function desktopOpen(key){
 if(!Object.hasOwn(views,key))key='home';
 if(modal.open)modal.close();
 if(!picker.hidden)picker.hidden=true;
 const prior=route;stopVoices();track.pause();releaseCard();route=key;
 if(!externalApps.includes(key))appPage=key;
 if(externalApps.includes(prior)!==externalApps.includes(key)){placeDefault(mainWin);appMax=false}
 if(key!=='listen')cycle=false;
 if(chosenFeature>=0&&guideOpen&&key!==prior&&!movingStep){guideIndex=guidePlan.length;finishGuide()}else if(guideOpen&&!movingStep&&key!==prior&&guideStep()?.[0]!==key&&guideStep()?.[2]!=='goSource')closeCoach();
 nativeDraw()
}
function disableDesk(){
 track.pause();stopVoices();releaseCard();scenicPlayer.detach();mainWin.hidden=true;orb.hidden=!pref.ball;closeCoach();
 $$('#taskbar .running').forEach(b=>b.classList.remove('running'));
 if(!reduced())$('#taskHome').animate([{transform:'translateY(-7px)'},{transform:'none'}],300)
}
function focusCurrent(){
 if(activeTerm&&route==='pdf')$('#definition')?.scrollIntoView({block:'nearest'});
 if(activeTerm&&innerWidth<760&&['dict','web'].includes(route))$('#definition')?.scrollIntoView({block:'nearest'})
}
function familiar(v){if(!v)return;const recent=readRecent();if(!v.meaning)return;
 const h=[v,...recent.filter(w=>w.id!==v.id)].slice(0,12);local('fw.sim.recent',JSON.stringify(h))
}
function readRecent(){try{return JSON.parse(readLocal('fw.sim.recent')||'[]').filter(v=>v&&v.word&&v.en)}catch{return []}}
function sourceEntry(b){
 if(!b)return false;
 if(guideStep()?.[2]!=='goSource')closeCoach();
 if(b.kind==='pdf'&&['research','sample'].includes(b.origin)){
  usePaper(b.origin==='research');pageNum=b.page||0;paraNo=b.para||0;noteShown=false;paperShown.add(pageNum+'.'+paraNo);desktopOpen('pdf');paperPick(paraNo,b.pos);return true
 }
 if(b.kind==='web'){desktopOpen('web');selectWord(b.line,b.pos);return true}
 if(b.kind==='listen'&&b.origin==='clip'){clip=b.clip;line=b.line;wordPos=b.pos;mode=0;desktopOpen('listen');jump(line,true,wordPos);return true}
 if(b.kind==='crop'&&b.origin==='postcard'){ownPicture=false;recognized=b.en;box=sampleBox();desktopOpen('crop');openCropCard();pickOcr(b.pos);return true}
 return false
}
function currentRouteTitle(){return rooms[screenRoom]?.title||'FloWord'}
function openMiniMenu(button,items){
 const el=$('#smallMenu');el.innerHTML=items;el.hidden=false;
 const b=button.getBoundingClientRect(),r=monitor.getBoundingClientRect();
 Object.assign(el.style,{left:clamp(b.left-r.left,8,Math.max(8,r.width-el.offsetWidth-9))+'px',
  top:clamp(b.bottom-r.top+6,6,Math.max(6,r.height-el.offsetHeight-8))+'px'});
}
function miniRow(text,act,icon,attrs=''){return `<button data-act="${act}" ${attrs}>${ico(icon,16)}${text}</button>`}
function floatMenu(b){
 openMiniMenu(b,miniRow('打开 FloWord','showApp','home')+miniRow('迷你查词','mini','dict')+miniRow('框选翻译','capture','crop')+
 miniRow('查看单词本','showBook','book')+miniRow('重听这一句','repeatLive','replay')+miniRow('悬浮球设置','ballPrefs','settings')+miniRow('切换场景','launcher','grid'))
}
function launchWith(key){if(!rooms[key])return;launch(key)}
function shortcutSearch(){
 if(mainWin.hidden||externalApps.includes(route))desktopOpen('home');
 $('#quick')?.focus()
}
Object.assign(actions,{
 scene:b=>launchWith(b.dataset.key),
 task:b=>{const k=b.dataset.key;if(k==='home'){
  if(!mainWin.hidden&&!externalApps.includes(route))disableDesk();
  else desktopOpen(appPage)
 }else if(route===k&&!mainWin.hidden)disableDesk();else launchWith(k)},
 showApp:()=>desktopOpen('home'),showBook:()=>desktopOpen('book'),tray:floatMenu,
 minimize:disableDesk,closeWindow:disableDesk,
 maximize:()=>{appMax=!appMax;mainWin.classList.toggle('maximized',appMax);titlebar();requestAnimationFrame(fitWindow)},
 collapse:()=>{if(innerWidth<=940)mainWin.classList.toggle('navOpen');else appCollapsed=!appCollapsed;nativeNav();requestAnimationFrame(locateGuide)},
 ballPrefs:()=>{activeSetting='ball';desktopOpen('settings')},
 mini:()=>{showDialog(`<h2>迷你查词</h2><form id="miniForm" class="row"><input aria-label="迷你查词" maxlength="120" value="light"><button class="wbtn accent">查找</button></form><div id="miniResult"></div>`);
  $('#miniForm').onsubmit=e=>{e.preventDefault();const w=$('#miniForm input').value.trim(),d=lookup(w);$('#miniResult').innerHTML=`<h3>${esc(w)}</h3><p>${esc(d?.translation||'没有查到这个词，请换一种拼写。')}</p>${d?btn('在主窗口查看','openMiniWord','arrow'):''}`};
 },openMiniWord:()=>submitLookup($('#miniForm input').value)
});
document.addEventListener('pointerdown',e=>{
 if(!e.target.closest('#smallMenu,#coach'))$('#smallMenu').hidden=true;
 if(!e.target.closest('#nav'))mainWin.classList.remove('navOpen')
});
$('#smallMenu').addEventListener('click',()=>{$('#smallMenu').hidden=true});
drag(mainWin,$('#titlebar'));
drag(orb,orb,()=>{ballManuallyMoved=true;if(pref.snap)orb.style.left=(orb.offsetLeft>monitor.clientWidth*.5?monitor.clientWidth-orb.offsetWidth-6:6)+'px';setTimeout(()=>ballManuallyMoved=false,280)});
orb.oncontextmenu=e=>{e.preventDefault();floatMenu(orb)};
$('#grip').onpointerdown=e=>{
 if(appMax)return;
 const x=e.clientX,y=e.clientY,w=mainWin.offsetWidth,h=mainWin.offsetHeight;const handle=e.target;handle.setPointerCapture(e.pointerId);
 handle.onpointermove=move=>{mainWin.style.width=clamp(w+move.clientX-x,Math.min(660,monitor.clientWidth),monitor.clientWidth-mainWin.offsetLeft)+'px';mainWin.style.height=clamp(h+move.clientY-y,Math.min(425,monitor.clientHeight),monitor.clientHeight-mainWin.offsetTop)+'px';locateGuide()};
 handle.onlostpointercapture=()=>{handle.onpointermove=null}
};
addEventListener('resize',fitWindow);setInterval(updateClock,30000);
window.FloDesk={nav:nativeNav,open:desktopOpen,draw:nativeDraw,term:v=>termChanged(v),articleEntry:(...a)=>researchTerm(...a),focusTerm:focusCurrent,source:sourceEntry,
 destination:()=>{const t=$('#nav [data-page="book"]');return t?.getBoundingClientRect().width?t:$('#taskHome')}};
