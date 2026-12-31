"use strict";
const deepLink = new URLSearchParams(location.search);
let clip = Math.max(0,lessons.findIndex(l=>l.id===deepLink.get('clip'))),line=clamp(parseInt(deepLink.get('line'))||0,0,lessons[clip].lines.length-1),wordPos=unit(clip,line)[3],cycle=false,mode=0,speed=1,playingId='',replayLimit=null;
const currentLesson=()=>lessons[clip];
const rowAt=(lesson,t)=>Math.max(0,lesson.lines.findLastIndex(r=>r[0]<=t+.003));
const endAt=(l,n)=>l.lines[n+1]?.[0]||l.length;
const modes=['双语','英文','盲听'];
const miniArt=l=>`<img src="assets/${l.art}.webp" alt="">${l.id==='orchard'?'<img class="tinyTin" src="lab/tin.webp" alt="">':''}`;
function listenView(){
 const l=currentLesson();
 if(playingId!==l.id){
  track.src='lab/'+l.id+'.mp3';playingId=l.id;track.playbackRate=speed;track.currentTime=unit(clip,line)[0]
 }
 main.innerHTML=`<div class="listenGrid">
 <div class="stageWrap">
 <section class="player" id="player" aria-label="英语精听播放器">
  <div class="art" data-scene="${l.id}">${miniArt(l)}
   ${l.id==='orchard'?'<img class="fruit" src="lab/peach.webp" alt="">':''}
   <div class="shine">${Array.from({length:20},(_,i)=>`<i style="left:${6+(24.5*i%84)}%;top:${47+(7*i%21)}%;animation-delay:-${(i*.739).toFixed(2)}s"></i>`).join('')}</div>
  </div>
  <div class="playerTop"><button class="sceneBtn glass" data-act="choose-clip">${ico('wave',17)} ${l.name} ${ico('down',16)}</button>
   <div class="group"><button id="cc" class="glass" data-act="cc" title="切换字幕">${ico('captions',17)}${modes[mode]}</button>${ib('theatre','max','专注模式')}</div>
  </div>
  <div id="caption" aria-live="polite"></div>
  <div class="transport">
   <div id="timeline"><input id="seek" type="range" min="0" step=".01" aria-label="播放进度" max="${l.length}" value="0">${l.lines.slice(1).map(r=>`<i style="left:${100*r[0]/l.length}%"></i>`).join('')}</div>
   <div class="bars"><div class="group">
    <button id="togglePlay" class="roundPlay" data-act="play" aria-label="播放">${ico('play',19)}</button>
    ${ib('prev','prev','上一句')}${ib('next','next','下一句')}<span id="timer"></span></div>
    <div class="group"><button class="control" data-act="replay" title="重听本句 (R)">${ico('replay',17)}<span>重听</span></button>
    <button id="loop" data-act="loop" class="control" title="单句循环 (L)" aria-label="单句循环" aria-pressed="${cycle}">${ico('repeat',18)}<span>单句循环</span></button>
    <label class="rate"><span id="rateLabel">${speed}×</span><select id="rate" aria-label="播放速度">${[.5,.65,.8,1,1.25].map(v=>`<option value="${v}" ${v===speed?'selected':''}>${v}×</option>`).join('')}</select></label></div>
   </div>
  </div>
 </section>
 <div class="playHint">${ico('bulb',17)}<span>点字幕中的英文，查看本句释义。</span><button class="textBtn" data-act="tour">跟着试一次 ${ico('arrow',15)}</button></div>
 </div>
 <aside class="card definition" id="definition" aria-label="单词详情"></aside>
 <section class="card scriptList">
  <div class="panelTitle"><h2>${ico('list')} 逐句字幕 <small id="lineCount"></small></h2>
   <div class="group"><button class="subtle" data-act="scriptZh" id="zhSwitch">${mode===0?'隐藏译文':'显示译文'}</button><button class="subtle" data-act="export-sub">${ico('download',16)} 导出</button></div>
  </div>
  <div id="transcript"></div>
 </section>
 <aside class="card other"><div class="panelTitle"><h2>${ico('listen')} 换个片段</h2></div>
 ${lessons.map((it,i)=>i===clip?'':lessonButton(it,i)).join('')}
 <a class="shortcut" href="#dict" data-page="dict">${ico('dict',16)} 查自己的英文 <kbd>Ctrl K</kbd></a>
 </aside></div>`;
 $('#seek').oninput=e=>{track.currentTime=+e.target.value;setLine(rowAt(l,track.currentTime));progress()};
 $('#rate').onchange=e=>{speed=+e.target.value;track.playbackRate=speed;$('#rateLabel').textContent=speed+'×'};
 transcript();refreshCaption();progress();updateTransport();scenicPlayer.attach($('.art'),l.art)
}
function lessonButton(it,i){return `<button class="lessonCard" data-act="switch-clip" data-clip="${i}"><span class="smallArt">${miniArt(it)}</span><span><b>${it.name}</b><small>${it.lines.length} 句 · ${clock(Math.round(it.length))}</small></span>${ico('play',15)}</button>`}
function transcript(){
 $('#transcript').innerHTML=currentLesson().lines.map(([t,en,zh],i)=>`<div class="line ${i===line?'now':''}" data-n="${i}">
 <button class="stamp" data-act="jump" data-n="${i}" aria-label="从第 ${i+1} 句开始播放"><span>${clock(t)}</span>${ico('play',14)}</button>
 <div class="scriptText"><div lang="en">${tokenLine(en,'trans-word',line===i?wordPos:-1,'data-line="'+i+'"')}</div>${mode===0?`<p>${zh}</p>`:''}</div>
 ${ib('save-row','star','收藏本句重点词和原句',`data-line="${i}"`)}</div>`).join('');
 updateStars()
}
function updateStars(){
 if(route!=='listen')return;
 $$('.line [data-act="save-row"]').forEach((b,i)=>{
  const r=unit(clip,i),saved=hasItem(fromLesson(clip,i,i===line?wordPos:r[3]));
  b.classList.toggle('gold',saved);b.innerHTML=ico('star',18,saved);b.title=saved?'取消收藏':'收藏选中词和原句';b.setAttribute('aria-label',b.title+' · 第 '+(i+1)+' 句')
 })
}
function refreshCaption(user=false){
 const c=$('#caption'),r=unit(clip,line);
 $('#lineCount').textContent=String(line+1).padStart(2,'0')+' / '+String(currentLesson().lines.length).padStart(2,'0');
 c.innerHTML=mode===2?'<button class="glass" data-act="cc">点击揭晓字幕</button>':`<div class="captionWords" lang="en">${tokenLine(r[1],'caption-word',wordPos)}</div>${mode===0?`<p>${r[2]}</p>`:''}`;
 if(!user&&!reduced())c.animate([{opacity:.34,transform:'translateY(7px)'},{opacity:1,transform:'translateY(0)'}],{duration:230});
 $$('.line').forEach((el,i)=>{
  el.classList.toggle('now',i===line);
  el.querySelectorAll('.token').forEach((b,k)=>b.classList.toggle('on',i===line&&k===wordPos))
 });
 showTerm(fromLesson(clip,line,wordPos));
 updateStars()
}
function setLine(n,idx=unit(clip,n)[3],force=false){
 if(!force&&n===line)return;
 line=n;wordPos=idx;if(route==='listen')refreshCaption(force)
}
function progress(){
 if(route!=='listen'||!$('#seek'))return;
 const t=track.currentTime||0,l=currentLesson();
 $('#seek').value=t;$('#timeline').style.setProperty('--at',clamp(100*t/l.length,0,100)+'%');
 $('#timer').textContent=clock(t)+' / '+clock(Math.round(l.length))
}
function updateTransport(){
 if(route!=='listen'||!$('#togglePlay'))return;
 const playing=!track.paused;
 $('#player').classList.toggle('playing',playing);
 $('#togglePlay').innerHTML=ico(playing?'pause':'play',19);
 $('#togglePlay').setAttribute('aria-label',playing?'暂停':'播放');
}
let raf=0;
function tick(){
 if(route!=='listen'||track.paused)return;
 const l=currentLesson(),t=track.currentTime;
 if(cycle&&t>=endAt(l,line)-.024){track.currentTime=unit(clip,line)[0]}
 else if(!cycle)setLine(rowAt(l,t));
 progress();raf=requestAnimationFrame(tick)
}
function startAudio(){
 stopVoices();track.playbackRate=speed;track.play().catch(e=>{if(e.name!=='AbortError')toast('无法播放，请检查网络或重试')})
}
track.onplay=()=>{updateTransport();cancelAnimationFrame(raf);raf=requestAnimationFrame(tick)};
track.onpause=()=>{cancelAnimationFrame(raf);updateTransport();progress()};
track.onended=()=>{if(route==='listen'&&cycle)jump(line,true)};
track.onloadedmetadata=progress;
function jump(n,autoplay=false,pos=null){
 const l=currentLesson();n=(n+l.lines.length)%l.lines.length;
 if(!autoplay){track.pause();stopVoices()}
 track.currentTime=l.lines[n][0];setLine(n,pos??l.lines[n][3],true);progress();
 if(autoplay)startAudio()
}
function focusDefinition(){
 if(window.FloDesk)return window.FloDesk.focusTerm();
 if(innerWidth<=840&&walk<0&&!document.body.classList.contains('theatre')){
  const d=$('#definition');if(d&&d.getBoundingClientRect().top>innerHeight*.57)d.scrollIntoView({block:'center',behavior:reduced()?'instant':'smooth'})
 }
}
function pickFromClip(n,idx){
 stopVoices();track.pause();if(n!==line)track.currentTime=unit(clip,n)[0];
 setLine(n,idx,true);progress();traceSelection($('.captionWords .token.on'));
 if(document.body.classList.contains('theatre'))actions.theatre();
 advanceGuide('picked');focusDefinition()
}
function toggleTranslation(){mode=mode===0?1:0;refreshMode()}
function refreshMode(){
 $('#cc').innerHTML=ico('captions',17)+modes[mode];$('#zhSwitch').textContent=mode===0?'隐藏译文':'显示译文';
 transcript();refreshCaption(true)
}
function asSrt(t){return '00:'+clock(t)+','+String(Math.round((t-Math.floor(t))*1000)).padStart(3,'0')}
Object.assign(actions,{
 'choose-clip':()=>showDialog(`<h2>选择精听片段</h2><p>每段有原声、双语字幕和语境讲解。</p>${lessons.map(lessonButton).join('')}`),
 'switch-clip':b=>{modal.close();clip=+b.dataset.clip;line=0;wordPos=unit(clip,line)[3];mode=0;cycle=false;go('listen');jump(0,true)},
 play:()=>{if(!track.paused)track.pause();else if(track.ended)jump(0,true);else startAudio()},
 prev:()=>jump(line-1,true),next:()=>jump(line+1,true),replay:()=>jump(line,true,wordPos),
 jump:b=>jump(+b.dataset.n,true),
 'caption-word':b=>pickFromClip(line,+b.dataset.idx),
 'trans-word':b=>pickFromClip(+b.dataset.line,+b.dataset.idx),
 'save-row':b=>{const n=+b.dataset.line;pickFromClip(n,n===line?wordPos:unit(clip,n)[3]);saveTerm(activeTerm,b);updateStars()},
 cc:()=>{mode=(mode+1)%3;refreshMode()},scriptZh:toggleTranslation,
 loop:()=>{cycle=!cycle;$('#loop').setAttribute('aria-pressed',cycle);if(cycle){jump(line,true,wordPos);advanceGuide('loop')}toast(cycle?'正在循环第 '+(line+1)+' 句':'已关闭单句循环')},
 theatre:()=>{document.body.classList.toggle('theatre');if(document.body.classList.contains('theatre'))$('#togglePlay').focus({preventScroll:true})},
 'export-sub':()=>showDialog(`<h2>导出双语字幕</h2><p>${currentLesson().name} · ${currentLesson().lines.length} 句　英语 / 简体中文</p><div class="group"><button class="btn primary" data-act="save-sub" data-type="srt">SRT 字幕文件</button><button class="btn soft" data-act="save-sub" data-type="txt">TXT 文本</button></div>`),
 'save-sub':b=>{
  const l=currentLesson(),type=b.dataset.type;downloadText('FloWord-'+l.id+'.'+type,l.lines.map(([t,en,zh],i)=>(type==='srt'?(i+1)+'\n'+asSrt(t)+' --> '+asSrt(endAt(l,i))+'\n':'')+en+'\n'+zh).join('\n\n'));modal.close()
 }
});
views.listen=listenView;
