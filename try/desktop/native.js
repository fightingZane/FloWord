"use strict";
let guess=0,sourceFilter='all',tagFilter='',marks=new Set(),exampleBook=[],selectedId='',editing=false,quizBefore=null,quickHistory=[],userTag='全部';
const demoExamples=[['I could not put the book down.','book',['预订','书','记录'],1,'book 在这里是 put 的宾语，是一本让人读得停不下来的书。'],['I carried a light pack.','light',['轻的','光线','点亮'],0,'light 修饰 pack，表示背包很轻。'],['The lake was crystal clear.','clear',['清除','清澈的','批准'],1,'clear 描写眼前的水，和 crystal 搭配。'],['Please book a room.','book',['书','账本','预订'],2,'please 后面的 book 是动词。'],['The bank was covered in reeds.','bank',['河岸','银行','存入'],0,'reeds 是芦苇，提示这里说的是河岸。'],['I left a note on the table.','left',['向左','留下','左边的'],1,'这里是 leave 的过去式。'],['They run a small cafe.','run',['跑步','流动','经营'],2,'run 和店铺搭配时常表示经营。'],['She gave a short talk.','talk',['演讲','传闻','协商'],0,'give a talk 表示发表演讲。'],['Please turn on the light.','light',['轻便的','灯','点火'],1,'turn on 表示打开，所以这里是灯。'],['I missed the last train.','missed',['想念','错过','未击中'],1,'miss the train 表示没赶上火车。']];
function sceneArt(){
 return `<svg class="postcard" viewBox="0 0 340 168" aria-hidden="true">
 <defs><linearGradient id="artSky" x2=".13" y2="1"><stop stop-color="var(--native-far)"/><stop offset=".75" stop-color="var(--native-accent)"/></linearGradient></defs>
 <path d="M0 0h340v168H0Z" fill="url(#artSky)"/><g fill="#fff2b6"><circle cx="112" cy="64" r="49" opacity=".13"/><circle cx="112" cy="64" r="39" opacity=".16"/><circle cx="112" cy="64" r="27"/></g>
 <path d="M0 95L55 59L85 82L119 95L160 68L188 87L229 57L275 85L312 62L340 70V112H0Z" fill="#468f91"/><path d="M0 66L51 82L101 103L161 92L187 96L227 81L249 89L296 65L340 52V114H0Z" fill="#256671"/><path d="M0 111H340V168H0Z" fill="#4ca29b"/>
 <g fill="#0d3949"><path d="M0 88L56 108L87 119L30 121L4 151L99 168H0ZM183 115L250 98L302 87L340 76V168H218L303 147L248 133L282 118Z"/>
 ${[[10,102,14],[28,108,10],[44,110,6],[233,106,6],[255,105,10],[270,99,7],[287,100,10],[309,101,16],[331,98,12]].map(([x,y,size])=>`<path d="M${x-size} ${y}h${size*2}l-${size} -${size*4}Z"/>`).join('')}</g>
 <path d="M96 116h34m-41 5h17m3 0h30m-61 6h36m5 1h18m-41 8h43m-56 9h15m4 0h27m-53 10h63" stroke="#fff2b6" stroke-width="2" opacity=".7"/>
 <path d="M135 106C210 84 144 55 157 81S211 68 226 49" fill="none" stroke="#fff" stroke-dasharray="3 4"/>
 <g class="plane"><path d="M203 36L275 17L232 44Z" fill="#fff"/><path d="M232 44L275 17L228 62Z" fill="#9ac9e3"/><path d="M238 46L275 17L251 61Z" fill="#fff"/><path d="M228 62L238 46L243 51Z" fill="#c9e6f8"/></g></svg>`
}
function nativeTitle(title,right=''){return `<div class="nativeTitle"><h1>${title}</h1><div class="row">${right}</div></div>`}
const settingTile=(title,note,control)=>`<div class="settingTile"><div><b>${title}</b><p>${note}</p></div>${control}</div>`;
function quickGuess(){
 const [en,w,opts]=demoExamples[guess];
 return `<div class="nativeBox challenge"><div class="split"><b>${ico('bulb',15)} 猜猜词义　<small>一词多用</small></b>${nlink('换一句','nextGuess')}</div><div class="guessSentence">${en.replace(w,'<u>'+w+'</u>')}${ib('sayGuess','sound','朗读例句')}</div>
 <div class="guessAnswers">${opts.map((s,i)=>btn(s,'guess','',false,`data-i="${i}"`)).join('')}</div><div id="resultGuess" class="fineprint">选一个意思，看看它在这句话里是否合适。</div></div>`
}
function homeView(){
 const hour=new Date().getHours(),count=book.filter(x=>!x.due||x.due<=Date.now()).length;
 const recent=readRecent();
 main.innerHTML=`<div class="nativePage homePage">
 ${nativeTitle(hour<6?'夜深了':hour<12?'早上好':hour<18?'下午好':'晚上好',btn('本机 AI · 演示','service','spark')+btn('换肤','switchTheme','pal'))}
 <div class="nativeBox heroBox"><div><div class="split"><h3>查词与翻译</h3><kbd>Ctrl + K</kbd></div>
 <form id="homeForm" class="row"><input id="homeInput" placeholder="输入单词、句子或粘贴网页链接" maxlength="1500" autocomplete="off" value="${screenRoom==='dict'?'I can can peaches.':''}"><button type="submit" class="wbtn accent" id="homeLookup">${ico('dict',16)} 查找</button></form>
 <div class="row toolsHome">${btn('开始框选','capture','crop')}<kbd>${esc(pref.shortcut)}</kbd>${btn('框选提问','captureAsk','spark')}${btn('翻译剪贴板','pasteDemo','copy')}${btn('更多','homeMore','dots')}</div></div>${sceneArt()}</div>
 <div class="homePaths">${[['web','网页与视频'],['radio','无字幕 / 播客'],['pdf','论文 / 手册'],['crop','其他软件']].map(([k,t])=>`<button class="homePath" data-act="scene" data-key="${k}">${ico(rooms[k].icon,16)} ${t}</button>`).join('')}</div>
 <div class="nativeBox today"><button class="goalRing" title="设置每日目标" data-act="dailyGoal">${count}</button><div class="grow"><b>今日复习</b><p>${count?'有 '+count+' 条收藏待复习':'今天已完成，可以随便练几句。'}　每日目标 ${pref.goal||10} 条</p></div>${btn(count?'开始复习':'自由练习','reviewDesk','play',true)}</div>
 ${quickGuess()}
 <div class="split recentTitle"><h3>最近学习</h3>${nlink('打开单词本','showBook')}</div>
 ${recent.length?recent.slice(0,3).map((v,i)=>`<button class="nativeBox recentRow" data-act="recent" data-i="${i}"><span>${esc(v.en)}</span><small>${esc(v.label)}　回到原文 ↗</small></button>`).join(''):
 `<div class="nativeBox split"><div><b>从一句英文开始</b><p>划词、框选或暂停视频后，可以在这里回到原文。</p></div>${nlink('1 分钟上手','launcher')}</div>`}
 </div>`;
 $('#homeForm').onsubmit=e=>{e.preventDefault();submitLookup($('#homeInput').value||'I can can peaches.');completed('homeLookup')}
}
function submitLookup(raw){
 const val=raw.trim();if(!val)return;
 if(/^(https?:\/\/|www\.)/i.test(val)){launch('web');toast('模拟浏览器已打开示例网页，不会访问粘贴的链接');return}
 queryText=val;quickHistory=[val,...quickHistory.filter(t=>t!==val)].slice(0,8);
 if(pref.saveHistory)local('fw.sim.history',JSON.stringify(quickHistory));
 if(route==='home'&&screenRoom==='dict')movingStep=true;
 desktopOpen('dict');movingStep=false
}
function nativeDictionary(){
 dictView();const title=main.querySelector('.headline');
 title.innerHTML=`<div><h1>查词与翻译</h1><p>查词使用本机词典。整句翻译与 AI 讲解用示例展示。</p></div>${btn('迷你查词','mini','dict')}`;
 const demo=`<div class="langBar"><select id="targetDemo" aria-label="翻译方向">${['英语 → 简体中文','简体中文 → 英语','法语 → 简体中文','日语 → 简体中文','德语 → 简体中文','西班牙语 → 简体中文','俄语 → 简体中文','韩语 → 简体中文'].map(s=>`<option>${s}</option>`).join('')}</select>${btn('交换语言','reverseLang','repeat')+btn('查词历史','historyMenu','review')}</div>`;
 title.insertAdjacentHTML('afterend',demo);
 $('#targetDemo').onchange=()=>demoPair($('#targetDemo').selectedIndex);
 $('#finder').onsubmit=e=>{e.preventDefault();const val=$('#q').value;if(val.trim())quickHistory=[val,...quickHistory.filter(t=>t!==val)].slice(0,8);searchDict(true)};
 if(!queryText){queryText='I can can peaches.';$('#q').value=queryText;searchDict(false)}
}
function demoPair(i){
 const phrases=[['peach','桃子'],['桃子','peach'],['pêche','桃子'],['桃','桃子'],['Pfirsich','桃子'],['melocotón','桃子'],['персик','桃子'],['복숭아','桃子']];
 const [a,b]=phrases[i];$('#q').value=queryText=a;
 if(!i){searchDict(true);return}
 $('#searchText').innerHTML=`<p class="nativeBox">示例译文　${esc(b)}</p>`;
 showTerm(entry({word:'peach',en:'peach',kind:'dict',label:'多语言示例',context:['桃子','名词',a+' → '+b,'桌面版可在中文和七门外语之间互译。这里展示预置内容。','/piːtʃ/']}))
}
const defaultsForPractice=()=>[fromLesson(1,0,2),fromLesson(1,0,1),fromLesson(0,0,4),fromLesson(2,2,3),fromLesson(2,3,2)];
function annotated(v){return v.tag||(v.origin==='clip'?'听力理解':'阅读理解')+(v.word.toLowerCase()==='can'?'、词义辨析':'')}
function bookPool(){
 if(!book.length&&!exampleBook.length)exampleBook=defaultsForPractice();
 return book.length?book:exampleBook
}
function visibleBook(){
 const q=norm(bookFilter);
 return bookPool().filter(v=>(sourceFilter==='all'||sourceFilter===v.kind)&&(tagFilter==='全部'||annotated(v)===tagFilter)&&norm(v.en+' '+v.word+' '+annotated(v)+' '+v.meaning).includes(q))
}
function renderDetail(){
 const rows=visibleBook();const v=rows.find(x=>x.id===selectedId)||rows[0];
 selectedId=v?.id||'';
 $('.savedList').innerHTML=rows.map((r,i)=>`<button data-act="selectEntry" data-id="${esc(r.id)}" aria-selected="${r.id===selectedId}"><span class="fakecheck ${marks.has(r.id)?'checked':''}" title="多选" data-toggle="mark">${marks.has(r.id)?'✓':''}</span><span><b>${esc(r.word)}</b><small>${esc(r.meaning)}</small></span><small>${r.learnState||dueName(r)}</small></button>`).join('')||'<p>没有符合条件的词条。</p>';
 const pane=$('.savedDetail');
 if(!v){pane.innerHTML='<p>换一个关键词试试。</p>';return}
 pane.innerHTML=`<div class="row"><h2>${esc(v.word)}</h2>${ib('playEntry','sound','朗读')}</div>
 <label>释义</label>${editing?`<textarea id="defEdit" maxlength="240" rows="2">${esc(v.meaning)}</textarea>`:`<p class="savedMeaning">${esc(v.meaning)}</p>`}
 <label>学习状态　·　推荐考点</label>
 ${editing?`<div class="row"><select id="learnState">${['新收藏','学习中','已掌握'].map(s=>`<option ${s===v.learnState?'selected':''}>${s}</option>`).join('')}</select><input id="tagEdit" aria-label="标签" maxlength="60" value="${esc(annotated(v))}"></div>`:`<div class="row"><small>${esc(v.learnState||'新收藏')}</small><span class="nativeTag">${esc(annotated(v))}</span></div>`}
 <div class="row entryActions">${editing?btn('保存修改','saveEntry','check',true)+btn('取消','cancelEdit'):btn('编辑','editEntry','edit')+btn('练这个词','singlePractice','review',true)+(book.length?btn('删除','deleteEntry','trash'):'')}</div>
 <label>来源语境</label><div class="nativeBox contextLine"><p lang="en">${marked(v.en,v.pos)}</p><small>${esc(v.zh)}</small><div class="split"><small>${esc(v.label)}</small>${nlink('回到原文','goSource')}</div></div>
 ${bookPool().filter(x=>x.word===v.word&&x.id!==v.id).slice(0,5).map(x=>`<button data-act="selectEntry" data-id="${esc(x.id)}" class="extraMeaning">同词其他语境　${esc(x.meaning)}</button>`).join('')}`;
 const n=$('#markedCount');if(n)n.textContent=marks.size?'已选 '+marks.size+' 条':'共 '+rows.length+' 条'
}
function nativeBook(){
 const available=bookPool();if(!available.some(v=>v.id===selectedId))editing=false;
 main.innerHTML=`<div class="nativePage">${nativeTitle('单词本',btn('导出到 Anki / CSV','exportDesk','download')+btn('开始复习','reviewDesk','play',true)+btn('备份','backup','dots'))}
 <div class="split bookNote"><span id="markedCount"></span>${!book.length?'<span>体验样例 · 编辑后才保存</span>':'<span>仅保存在此浏览器</span>'}</div>
 <div class="nativeFilters"><input id="wordFilter" type="search" value="${esc(bookFilter)}" placeholder="搜索词句、释义或标签"><select id="sourceFilter" aria-label="筛选来源">${Object.entries({all:'全部来源',listen:'视频字幕',pdf:'PDF',crop:'图片',web:'网页',dict:'查词'}).map(([k,t])=>`<option value="${k}" ${k===sourceFilter?'selected':''}>${t}</option>`).join('')}</select>
 <select id="tagFilter" aria-label="筛选标签">${['全部',...new Set(available.map(annotated))].map(t=>`<option value="${esc(t)}" ${t===tagFilter?'selected':''}>${t==='全部'?'全部标签':esc(t)}</option>`).join('')}</select>${btn('批量','batch','list')}</div>
 <div class="bookColumns"><div class="savedList"></div><div class="savedDetail"></div></div></div>`;
 $('#wordFilter').oninput=e=>{bookFilter=e.target.value;editing=false;renderDetail()};
 $('#sourceFilter').onchange=e=>{sourceFilter=e.target.value;editing=false;renderDetail()};
 $('#tagFilter').onchange=e=>{tagFilter=e.target.value;editing=false;renderDetail()};
 renderDetail()
}
const currentEntry=()=>bookPool().find(v=>v.id===selectedId);
function exportSelection(){
 const selection=marks.size?bookPool().filter(v=>marks.has(v.id)):visibleBook();
 return selection.filter(Boolean)
}
function exportDialog(){
 showDialog(`<h2>导出单词本</h2><p>${marks.size?'选中的':'当前筛选'} ${exportSelection().length} 条。CSV 可以在 Anki 中按列导入，体验版不会连接你的 Anki。</p><div class="row">${btn('导出 CSV','deskCSV','download',true)}${btn('体验备份 JSON','deskJSON','book')}</div>`)
}
function saveBackup(kind){
 const rows=route==='book'?exportSelection():book;
 const quote=s=>'"'+(/^[-=+@\t\r]/.test(s)?"'":'')+String(s||'').replace(/"/g,'""')+'"';
 if(kind==='csv')downloadText('FloWord-Anki.csv',rows.map(v=>[v.word,v.meaning,v.en,v.zh,v.label,annotated(v)].map(quote).join(',')).join('\r\n'),'text/csv');
 else downloadText('FloWord-Web.json',JSON.stringify({format:'FloWord-Web-1',entries:rows},null,2),'application/json');
 modal.close()
}
function runDeskReview(){
 const rows=route==='book'?exportSelection():book;
 const cards=rows.length?rows:defaultsForPractice();
 quiz={pool:cards.slice(0,10),sample:!book.length,free:!book.length,pos:0,hits:0,wrong:[],graded:false,reply:'',feedback:null,selected:'gap',random:Math.random()};lastGrade=null;
 desktopOpen('review')
}
function readTheme(){
 const sample=studioPalette.map((p,i)=>`<button class="colorPick" data-act="useTheme" data-i="${i}" aria-pressed="${pref.skin===i}"><i style="background:linear-gradient(125deg,${p[2]},${p[3]},${p[4]})"></i>${esc(p[1])}</button>`).join('');
 return `<div class="swatches">${sample}</div>`
}
Object.assign(views,{home:homeView,dict:nativeDictionary,book:nativeBook});
Object.assign(actions,{
 guess:b=>{const [,w,,right,hint]=demoExamples[guess];$('.challenge #resultGuess').textContent=(+b.dataset.i===right?'答对了。':'再想想。')+hint;b.classList.toggle('accent',+b.dataset.i===right)},
 nextGuess:()=>{guess=(guess+1)%demoExamples.length;$('.challenge').outerHTML=quickGuess()},
 sayGuess:()=>say(demoExamples[guess][0]),
 switchTheme:()=>showDialog('<h2>换肤</h2><p>十套深色，十套浅色。选择后立即应用。</p>'+readTheme()),
 useTheme:b=>{applySkin(+b.dataset.i);if(modal.open)modal.close();if(route==='settings')renderSettings();toast('已使用'+skins[pref.skin])},
 homeMore:b=>openMiniMenu(b,miniRow('视频字幕','toVideo','captions')+miniRow('打开 PDF','toPDF','pdf')+miniRow('学习浏览器','toWeb','globe')+miniRow('取词设置','toScreen','crop')),
 toVideo:()=>desktopOpen('video'),toPDF:()=>launch('pdf'),toWeb:()=>launch('web'),toScreen:()=>desktopOpen('screen'),
 recent:b=>jumpToSource(readRecent()[+b.dataset.i]),
 dailyGoal:()=>showDialog(`<h2>每日目标</h2><p>在模拟桌面里，想每天复习几条？</p><div class="row">${[5,10,20,30].map(n=>btn(n+' 条','goal','',pref.goal===n,'data-n="'+n+'"')).join('')}</div>`),
 goal:b=>{pref.goal=+b.dataset.n;savePrefs();modal.close();homeView()},
 reviewDesk:runDeskReview,
 reverseLang:()=>{const s=$('#targetDemo');s.selectedIndex=s.selectedIndex===0?1:0;demoPair(s.selectedIndex)},
 historyMenu:()=>showDialog(`<h2>查词历史</h2><p>仅显示在模拟桌面查过的内容。</p>${(quickHistory.length?quickHistory:['I can can peaches.','light']).map((q,i)=>`<button class="historyRow" data-act="historyPick" data-q="${esc(q)}">${esc(q)} ${ico('arrow',16)}</button>`).join('')}`),
 historyPick:b=>submitLookup(b.dataset.q),
 selectEntry:(b,e)=>{if(e?.target.closest('[data-toggle]')){marks.has(b.dataset.id)?marks.delete(b.dataset.id):marks.add(b.dataset.id);renderDetail();return}selectedId=b.dataset.id;editing=false;renderDetail();if(innerWidth<760)$('.savedDetail').scrollIntoView({block:'start'})},
 editEntry:()=>{editing=true;renderDetail();$('#defEdit')?.focus({preventScroll:true})},cancelEdit:()=>{editing=false;renderDetail()},
 saveEntry:()=>{const current=currentEntry();if(!current||!$('#defEdit').value.trim())return;
  const v={...current,meaning:$('#defEdit').value.trim(),learnState:$('#learnState').value,tag:$('#tagEdit').value.trim(),created:current.created||Date.now()};
  if(!hasItem(v))book.unshift(v);else book[book.findIndex(t=>t.id===v.id)]=v;
  tagFilter='全部';editing=false;quiz=null;persist();nativeBook();toast('保存成功')},
 deleteEntry:()=>{const v=currentEntry();if(!v)return;book=book.filter(x=>x.id!==v.id);marks.delete(v.id);quiz=null;persist();nativeBook();toast('词条已移除',()=>{book.unshift(v);persist();if(route==='book')nativeBook()})},
 playEntry:()=>{const v=currentEntry();say(v.word,'en-US',captureVoice(v))},
 goSource:()=>jumpToSource(currentEntry()),singlePractice:()=>beginStudy([currentEntry()],'gap'),
 batch:b=>openMiniMenu(b,miniRow('全选当前列表','checkAll','check')+miniRow('取消选择','uncheck','close')+miniRow('导出所选','exportDesk','download')),
 checkAll:()=>{marks=new Set(visibleBook().map(x=>x.id));renderDetail()},uncheck:()=>{marks.clear();renderDetail()},
 exportDesk:exportDialog,deskCSV:()=>saveBackup('csv'),deskJSON:()=>saveBackup('json'),
 backup:b=>openMiniMenu(b,miniRow('导出体验备份','deskJSON','download')+miniRow('导入体验备份','showImport','upload')),
 showImport:()=>{activeSetting='data';desktopOpen('settings')}
});
