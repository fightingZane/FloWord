"use strict";
let queryText='',quiz=null,modeName='gap',lastGrade=null;
const modesStudy={gap:'句中填空',choice:'语境选择',dictate:'原句听写'};
const cleanAnswer=s=>norm(s).replace(/[^a-z0-9' ]/g,' ').replace(/\s+/g,' ').trim();
function excerpt(s,index){
 const words=[...s.matchAll(/[A-Za-z]+(?:['’-][A-Za-z]+)*/g)],at=words[index];
 if(!at)return {text:s,pos:index};
 let a=index,b=index;
 while(a>0&&a>index-22&&!/[.!?。！？\n]/.test(s.slice(words[a-1].index,words[a].index)))a--;
 while(b<words.length-1&&b<index+22&&!/[.!?。！？\n]/.test(s.slice(words[b].index,words[b+1].index)))b++;
 const end=words[b].index+words[b][0].length;
 return {text:s.slice(words[a].index,end)+(/^[.!?]/.exec(s.slice(end))?.[0]||''),pos:index-a}
}
function dictView(){
 main.innerHTML=groupTitle('离线查词','输入单词或词组，也可以粘贴英文段落，再点其中一个词。',`<span class="online">${ico('shield',17)}<span id="lexState">${dictState==='ready'?'57,806 条 · 已载入本机':'正在加载本机词典…'}</span></span>`)+
 `<div class="duo"><section class="card lookupPanel">
 <div class="panelTitle"><h2>${ico('dict')} 查一查</h2><button class="subtle" data-act="clear-query">清空</button></div>
 <form id="finder"><textarea id="q" maxlength="1500" aria-label="英文单词或句子" placeholder="例如 light，或 I carried a light pack.">${esc(queryText)}</textarea>
 <div class="split"><span class="muted">Enter 查询 · Shift + Enter 换行</span><button type="submit" id="find" class="btn primary">${ico('dict',16)} 查词</button></div></form>
 <div id="searchText"></div>
 <div class="quickWords"><span>试试这些</span>${['light','journey','crystal clear','I can can peaches.'].map(w=>`<button class="chip" data-act="sample-query">${w}</button>`).join('')}</div>
 <div id="fromBook"></div></section>
 <aside class="card definition" id="definition">${sourceBlank('从一个词开始','词典加载后可断网查询。自己的英文只在这个页面处理。','dict')}</aside></div>`;
 $('#q').oninput=e=>queryText=e.target.value;
 $('#q').onkeydown=e=>{if(e.key==='Enter'&&!e.shiftKey&&!e.isComposing){e.preventDefault();searchDict(true)}};
 $('#finder').onsubmit=e=>{e.preventDefault();searchDict(true)};
 if(queryText)searchDict(false)
}
function searchDict(user,idx=null){
 const q=$('#q');if(!q)return;
 queryText=q.value;const input=queryText.trim(),words=terms(input);
 if(!words.length){
  activeTerm=null;$('#searchText').innerHTML='';$('#fromBook').innerHTML='';
  $('#definition').innerHTML=sourceBlank('请输入英文','试试输入一个单词，或者粘贴英文句子。','dict');q.focus();return
 }
 const direct=idx===null&&(words.length===1||!!lookup(input)||norm(input)==='crystal clear');
 const at=idx??(norm(input)==='i can can peaches.'?2:0);
 const word=direct?input.replace(/^[^a-z]+|[^a-z]+$/ig,''):words[at];
 const {text:en,pos}=direct?{text:word,pos:0}:excerpt(input,at);
 const v=entry({word,en,pos,kind:'dict',label:'离线查词'});
 for(let c=0;c<lessons.length;c++){
  const j=lessons[c].lines.findIndex(r=>cleanAnswer(r[1])===cleanAnswer(en));
  if(!direct&&j>=0){const sample=fromLesson(c,j,pos);Object.assign(v,{context:sample.context,meaning:sample.meaning,clip:c,line:j,origin:'clip',zh:sample.zh});break}
 }
 if(direct&&norm(word)==='crystal clear'){v.context=['清澈见底的；清楚明白的','词组','crystal clear','可以说湖水清澈，也可以说某件事非常明确。','/ˌkrɪstəl ˈklɪr/'];v.meaning=v.context[0]}
 $('#searchText').innerHTML=direct?'':`<p class="resultWords" lang="en">${tokenLine(input,'dict-word',at)}</p>`;
 const matches=book.filter(b=>terms(b.en).map(norm).includes(norm(word))).slice(0,6);
 $('#fromBook').innerHTML=matches.length?`<div class="panelTitle"><h2>在你的词本里</h2></div>${matches.map(b=>`<button class="quote" data-act="source" data-id="${esc(b.id)}">${marked(b.en,b.pos)} ${ico('arrow',16)}</button>`).join('')}`:'';
 showTerm(v);
 if(user){if(v.meaning)advanceGuide('looked');focusDefinition()}
}
function dueName(b){
 if(!b.level)return '未复习';if(!b.due||b.due<=Date.now())return '待复习';
 const h=(b.due-Date.now())/3600000;return h<1?'稍后复习':Math.ceil(h/24)+' 天后'
}
function filteredBook(){
 return book.filter(b=>(bookTab==='all'||bookTab===b.kind||bookTab==='due'&&(!b.due||b.due<=Date.now()))&&norm(b.word+' '+b.en+' '+b.meaning+' '+b.label).includes(norm(bookFilter)))
}
function bookView(){
 const numDue=book.filter(b=>!b.due||b.due<=Date.now()).length;
 main.innerHTML=groupTitle('单词本',book.length?'共 '+book.length+' 条收藏 · '+numDue+' 条待复习。点击来源，回到遇见它的那句话。':'收藏的词会带上原句、词义和来源，保存在本浏览器。',
 `<div class="group"><button class="btn soft" data-act="export-book" ${book.length?'':'disabled'}>${ico('download',17)} 导出</button>
 <button class="btn primary" id="startStudy" data-act="start-study">${ico('review',17)} ${book.length?'开始复习':'体验复习'}</button></div>`)+
 `<section class="card bookPanel">
 <div class="bookFilter"><div class="tabs">${Object.entries({all:'全部',due:'待复习',listen:'精听',crop:'框选',pdf:'PDF',dict:'查词'}).map(([k,s])=>`<button data-act="book-filter" data-tab="${k}" aria-pressed="${bookTab===k}">${s}</button>`).join('')}</div>
 <label class="inputLine">${ico('dict',17)}<input type="search" autocomplete="off" id="bookQuery" placeholder="搜索单词、释义或原句" value="${esc(bookFilter)}"></label></div>
 <div id="items"></div></section>`;
 $('#bookQuery').oninput=e=>{bookFilter=e.target.value;bookItems()};bookItems()
}
function bookItems(){
 const items=filteredBook();
 $('#items').innerHTML=items.length?items.map(b=>`<article class="wordRow"><div class="short">
 <div class="inline"><b lang="en">${esc(b.word)}</b>${ib('read-word','sound','朗读 '+esc(b.word),`data-id="${esc(b.id)}"`)}</div><div>${esc(b.meaning)}</div></div>
 <div class="wideQuote"><div lang="en">${marked(b.en,b.pos)}</div><button data-act="source" class="origin" data-id="${esc(b.id)}">${ico(pages[b.kind]?b.kind:'book',15)} ${esc(b.label)} ${ico('arrow',15)}</button></div>
 <div class="rowActions"><small>${dueName(b)}</small>${ib('study-one','review','单独练习',`data-id="${esc(b.id)}"`)}${ib('remove','trash','从词本移除',`data-id="${esc(b.id)}"`)}</div></article>`).join(''):
 sourceBlank(book.length?'没有符合条件的词':'还没有收藏','可以到字幕、PDF 或离线词典点一个词，收藏后回到这里。','book')+'<button class="btn soft emptyBtn" data-page="listen">去精听一段</button>';
}
const itemFor=btn=>book.find(b=>b.id===btn.dataset.id);
function jumpToSource(b){
 if(!b)return;
 if(window.FloDesk?.source(b))return;
 if(walk>=0)endGuide();
 if(b.origin==='clip'&&b.kind==='listen'){
  clip=b.clip;line=b.line;wordPos=b.pos;mode=0;go('listen');jump(line,true,wordPos)
 }else if(b.kind==='pdf'&&b.origin==='sample'){
  localPDF?.destroy();localPDF=null;pageNum=b.page;paraNo=b.para;paperShown.add(pageNum+'.'+paraNo);go('pdf');paperPick(b.para,b.pos)
 }else if(b.kind==='crop'&&b.origin==='postcard'){
  ownPicture=false;recognized=b.en;box=sampleBox();go('crop');pickOcr(b.pos)
 }else if(b.kind==='dict'){
  queryText=b.en;go('dict');searchDict(false,b.word===b.en?null:b.pos)
 }else showDialog(`<p class="muted">${esc(b.label)} · 已保存的原句</p><h2>${esc(b.word)}</h2><p class="original">${marked(b.en,b.pos)}</p><p>${esc(b.meaning)}</p><p>本页只保存原句，不保存你打开的文件。</p><button class="btn primary" data-act="study-one" data-id="${esc(b.id)}">练这个词</button>`)
}
function listExport(type){
 const rows=filteredBook();if(!rows.length)return toast('当前没有可导出的词条');
 const safe=s=>'"'+(/^[-=+@\t\r]/.test(String(s))?"'":'')+String(s??'').replace(/"/g,'""')+'"';
 const json=type==='json';
 const body=json?JSON.stringify({format:'FloWord-Web-1',entries:rows},null,2):'单词,释义,原句,译文,来源\r\n'+rows.map(b=>[b.word,b.meaning,b.en,b.zh,b.label].map(safe).join(',')).join('\r\n');
 downloadText('FloWord-Web.'+type,body,json?'application/json':'text/csv');modal.close()
}
function beginStudy(cards,selected=modeName){
 let pool=cards.filter(Boolean).slice(0,10);
 const sample=!pool.length;
 if(sample)pool=[fromLesson(1,0,2),fromLesson(2,2,3),fromLesson(0,0,4)];
 quiz={pool,pos:0,hits:0,wrong:[],graded:false,reply:'',feedback:null,sample,selected,free:cards.length===1&&selected==='gap',random:Math.random()};lastGrade=null;
 go('review')
}
function audioRange(v){
 const l=lessons[v.clip];
 return [l,l.lines[v.line][0],endAt(l,v.line)]
}
function playSource(c,n,slow=false){
 const [l,a,b]=audioRange({clip:c,line:n});track.pause();stopVoices();
 const url='lab/'+l.id+'.mp3';if(spoken.getAttribute('src')!==url)spoken.src=url;
 const seq=speechSeq;spoken.currentTime=a;spoken.playbackRate=slow?.72:1;
 spoken.play().then(()=>{
  const monitor=()=>{if(seq!==speechSeq||spoken.paused)return;if(spoken.currentTime>=b-.035)spoken.pause();else requestAnimationFrame(monitor)};
  monitor()
 }).catch(e=>{if(e.name!=='AbortError')toast('请再点一次重听')})
}
function playQuiz(slow=false){
 const item=quiz.pool[quiz.pos];if(!item)return;
 if(item.origin==='clip')playSource(item.clip,item.line,slow);
 else say(item.en,'en-US')
}
function choicesFor(v){
 const list=[...new Set([v.meaning,v.word.toLowerCase()==='can'?(v.pos===1?'把水果装罐保存':'能，会'):'',...book.map(b=>b.meaning),'清澈的，透明的','出发，动身','山顶','缓慢地','旋转一下','记录声音','在……下方'].filter(Boolean))];
 const options=list.slice(1,4);options.splice((Math.floor(quiz.random*4)+quiz.pos*3)%4,0,v.meaning);return options
}
function estimate(item){
 const now=Date.now();
 return ['again','hard','good','easy'].map(grade=>{
  const next=FloReview.scheduleReview(item.schedule,grade,now);
  const mins=Math.max(1,Math.round((next.dueAt-now)/60000));
  const label=mins<60?mins+' 分钟':mins<1440?Math.round(mins/60)+' 小时':Math.round(mins/1440)+' 天';
  return {next,label}
 })
}
function reviewView(){
 if(!quiz){
  const due=book.filter(x=>!x.due||x.due<=Date.now());
  const pool=(due.length?due:book).slice(0,10);
  quiz={pool:pool.length?pool:[fromLesson(1,0,2),fromLesson(2,2,3),fromLesson(0,0,4)],sample:!pool.length,free:!due.length,pos:0,hits:0,wrong:[],graded:false,reply:'',feedback:null,selected:modeName,random:Math.random()};lastGrade=null
 }
 const q=quiz,v=q.pool[q.pos],done=!v,mode=q.selected;
 const info=q.sample?'正在体验内置例句，作答不会写进词本。':q.free?'自由练习，不改变词本的复习时间。':'根据记忆程度选择下次复习时间。每轮最多 10 题。';
 main.innerHTML=groupTitle('原句复习',info,`<button class="btn subtle" data-act="new-study">重新组题 ${ico('replay',16)}</button>`)+`<section class="card quiz">
 <div class="quizHead"><div class="tabs">${Object.entries(modesStudy).map(([k,name])=>`<button data-act="mode" data-mode="${k}" aria-pressed="${mode===k}">${name}</button>`).join('')}</div><span>${Math.min(q.pos+1,q.pool.length)} / ${q.pool.length}</span></div>
 <div class="progress"><i style="width:${(q.pos+Number(q.graded))/q.pool.length*100}%"></i></div>
 <div id="question"></div></section>`;
 const area=$('#question');
 if(done){
  area.innerHTML=`<div class="finish">${glyph('check')}<h2>这一轮完成了</h2><p>答对 ${q.hits} / ${q.pool.length}　·　再练 ${q.wrong.length} 条</p><div class="group">${q.wrong.length?'<button class="btn primary" data-act="retry-wrong">只练错题</button>':''}<button class="btn soft" data-page="book">回到单词本</button><button class="btn subtle" data-act="new-study">再来一轮</button></div></div>`;
  return
 }
 const gap=v.word===v.en?'':tokenize(v.en,(w,i)=>i===v.pos?'<span class="blankWord">　　　　</span>':esc(w));
 const prompt=mode==='choice'?'高亮的词在这里是什么意思？':mode==='dictate'?'听原声，写下整句话。':gap?'填回原句中缺少的词。':'根据释义拼出这个词。';
 const options=choicesFor(v);
 if(q.graded&&!q.free&&!q.sample)q.intervals=estimate(v);
 area.innerHTML=`<div class="quizBody">
 <div class="origin">${ico(v.kind,16)} ${esc(v.label)}</div>
 <p>${prompt}</p>
 ${mode==='dictate'?'':`<div lang="en" class="quizLine">${mode==='choice'?marked(v.en,v.pos):q.graded?marked(v.en,v.pos):gap||esc(v.meaning)}</div>`}
 ${mode==='gap'&&gap&&!q.graded?`<small>提示 · ${esc(v.meaning)}</small>`:''}
 ${mode==='dictate'?`<div class="group hear"><button class="btn soft" data-act="hear">${ico('sound')} 重听</button>${v.origin==='clip'?'<button data-act="slow" class="btn subtle">0.72× 慢听</button>':'<small>使用本机英语语音</small>'}</div>`:''}
 ${mode==='choice'?`<div class="optionGrid">${options.map((val,i)=>`<button class="answer ${q.graded?(val===v.meaning?'yes':q.reply===val?'no':''):''}" data-act="choice" data-i="${i}" ${q.graded?'disabled':''}><kbd>${i+1}</kbd> ${esc(val)}</button>`).join('')}</div>`:
 `<form id="answerForm"><input id="answerInput" aria-label="填写答案" autocomplete="off" autocapitalize="none" spellcheck="false" placeholder="${mode==='gap'?'输入英文单词':'输入你听到的句子'}" value="${esc(q.reply)}" ${q.graded?'disabled':''}>${!q.graded?'<button class="btn primary">检查答案</button>':''}</form>`}
 ${q.graded?`<div class="feedback ${q.feedback?'ok':'oops'}" role="status">
 <strong>${q.feedback?'答对了！':q.reply?'再看一遍这句话':'参考答案'}</strong>
 <div lang="en">${mode==='dictate'?dictation(v.en,q.reply):marked(v.en,v.pos)}</div>
 <p>${esc(v.word)} · ${esc(v.meaning)}　${esc(v.zh)}</p>
 </div>${q.free||q.sample?'<button class="btn primary" data-act="grade" data-g="2">下一步 →</button>':
 `<p class="muted">这次记得怎么样？选择下次复习的时间</p><div class="ratings">${['重来','困难','良好','简单'].map((r,i)=>`<button class="answer" data-act="grade" data-g="${i}">${r}<small>${q.intervals[i].label}</small></button>`).join('')}</div>`}`:
 `<button class="textBtn" data-act="reveal">想不起来，查看答案</button>`}
 </div>`;
 if($('#answerForm')){
  $('#answerInput').oninput=e=>q.reply=e.target.value;
  $('#answerForm').onsubmit=e=>{e.preventDefault();if(!q.reply.trim())return toast('请先填入答案');answer(q.reply)}
 }
}
function dictation(en,reply){
 const said=terms(reply).map(norm),actual=terms(en).map(norm);let k=0;
 return tokenize(en,(w,j)=>{if(actual[j]===said[k]){k++;return esc(w)}if(said[k+1]===actual[j]){k+=2;return esc(w)}if(actual[j+1]!==said[k])k++;return '<mark>'+esc(w)+'</mark>'})
}
function answer(reply){
 const q=quiz;if(q.graded)return;
 const v=q.pool[q.pos];
 q.reply=reply;q.feedback=q.selected==='choice'?reply===v.meaning:cleanAnswer(reply)===cleanAnswer(q.selected==='dictate'?v.en:v.word);
 q.graded=true;reviewView();gradeSpark();advanceGuide('answered')
}
function grade(i){
 const q=quiz,v=q?.pool[q.pos];if(!v||!q.graded)return;
 const saved=book.find(b=>b.id===v.id);
 const old=saved?{...saved}:null;
 if(!q.free&&saved&&!q.sample){
  saved.level=i+1;saved.schedule=q.intervals[i].next;saved.due=saved.schedule.dueAt;
  if(!q.feedback)saved.wrong++;persist()
 }
 const undoQuiz={...q,wrong:[...q.wrong]};
 if(q.feedback)q.hits++;else q.wrong.push(v);
 q.pos++;q.reply='';q.feedback=null;q.graded=false;stopVoices();reviewView();
 if(!q.free&&!q.sample){
  lastGrade=()=>{if(old&&saved)Object.assign(saved,old,{schedule:old.schedule});persist();quiz=undoQuiz;lastGrade=null;go('review')};
  toast('已安排下次复习',()=>lastGrade?.())
 }
}
Object.assign(actions,{
 'dict-word':b=>searchDict(true,+b.dataset.idx),
 'sample-query':b=>{$('#q').value=b.textContent;searchDict(true)},
 'clear-query':()=>{queryText='';renderView();$('#q').focus()},
 'book-filter':b=>{bookTab=b.dataset.tab;bookView()},
 'read-word':b=>{const v=itemFor(b);if(v)say(v.word,'en-US',captureVoice(v))},
 source:b=>jumpToSource(itemFor(b)),
 remove:b=>{
  const v=itemFor(b);if(!v)return;book=book.filter(x=>x.id!==v.id);quiz=null;persist();bookView();
  toast('已移除 '+v.word,()=>{if(!hasItem(v))book.unshift(v);persist();if(route==='book')bookView()})
 },
 'export-book':()=>showDialog(`<h2>导出 ${filteredBook().length} 条收藏</h2><p>导出当前筛选中的词义和原句。网页 JSON 用于保留体验数据，与桌面备份格式不同。CSV 可在 Anki 中按列导入。</p><div class="group"><button class="btn primary" data-act="csv">下载 CSV</button><button class="btn soft" data-act="json">下载 JSON</button></div>`),
 csv:()=>{listExport('csv');modal.close()},json:()=>{listExport('json');modal.close()},
 'start-study':()=>{const a=filteredBook();if(book.length&&!a.length)return toast('请先调整筛选条件');beginStudy(a,walk>=0?'choice':'gap');if(book.length){quiz.free=false;reviewView()}advanceGuide('studying')},
 'study-one':b=>{const v=itemFor(b);if(v)beginStudy([v],'gap')},
 'new-study':()=>{quiz=null;go('review')},
 'retry-wrong':()=>{beginStudy(quiz.wrong,quiz.selected);quiz.free=true;reviewView()},
 mode:b=>{if(!quiz.pool[quiz.pos])return;stopVoices();modeName=b.dataset.mode;Object.assign(quiz,{selected:modeName,reply:'',graded:false,feedback:null});reviewView();if(modeName==='dictate')playQuiz()},
 hear:()=>playQuiz(),slow:()=>playQuiz(true),
 choice:b=>answer(choicesFor(quiz.pool[quiz.pos])[+b.dataset.i]),
 reveal:()=>answer(''),grade:b=>grade(+b.dataset.g)
});
views.book=bookView;views.review=reviewView;views.dict=dictView;
