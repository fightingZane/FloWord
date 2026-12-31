"use strict";
let previewCalls=0;
const switcher=(key,caption)=>`<button class="switch" data-act="switchOpt" data-prop="${key}" role="switch" aria-label="${caption}" aria-checked="${!!pref[key]}"><i></i>${pref[key]?'开':'关'}</button>`;
const opt=(key,name,note)=>settingTile(name,note,switcher(key,name));
const languages=['英语','法语','德语','西班牙语','俄语','日语','韩语'];
const providers=['内置本机 AI','本机 Ollama','自定义云端 API','本机 Codex CLI','MyMemory'];
const keyRows=[['框选翻译','Ctrl + Q'],['暂停 / 继续','Ctrl + Alt + F8'],['重听本句','Ctrl + Alt + F7'],['翻译剪贴板','Ctrl + Alt + F10'],['静默识别','Ctrl + Alt + F11'],['迷你查词','未设置'],['框选提问','未设置']];
function choiceList(list,key){return `<select data-option="${key}" aria-label="${key}">${list.map(n=>`<option ${pref[key]===n?'selected':''}>${n}</option>`).join('')}</select>`}
function preferenceBody(tab){
 switch(tab){
  case 'service':return settingTile('翻译服务','模拟切换，不读取本机配置和密钥。',choiceList(providers,'provider'))+
    settingTile('试一条翻译','用预设例句查看所选服务的处理方式。',btn('测试连接','providerDemo','spark',true))+
    settingTile('请求统计','示例请求 '+previewCalls+' 次 · 真实模型请求 0 次',btn('查看统计','stats'))+
    settingTile('云端密钥保护','这里只展示配置流程，不接收任何密钥。','<kbd>不写入备份</kbd>')+
    '<div id="serviceResult" class="nativeBox">Windows 0.12.0 内置词典、英文 OCR、本机翻译、AI 讲解和听写模型。第一次使用不需要密钥。</div>';
  case 'language':return settingTile('学习语言','模拟切换语言。浏览器内实际识别英语。',choiceList(languages,'study'))+
    settingTile('中文偏好','选择译文显示语言。',choiceList(['简体中文','繁体中文'],'target'))+
    settingTile('互译示例','用“桃子”看不同语言的译向。',btn('试一试','switchLanguage','repeat'));
  case 'keys':return keyRows.map(([k,v],i)=>settingTile(k,'仅在体验页生效',btn(esc(pref['shortcut'+i]||v),'assignKey','',false,`data-i="${i}"`))).join('');
  case 'video':return opt('pre','播放时预译','桌面版可提前翻译邻句，实际请求取决于所选服务。')+
    opt('cache','译文缓存','重复查看时优先使用已有译文。体验使用预置译文。')+
    settingTile('悬浮字幕','电影字幕、不透明度与字号。',btn('字幕外观','radioStyle'))+
    settingTile('声音来源与本地模型','内置语音识别，点击开始后才接收播放声音。',btn('查看播客场景','radioRoom','wave'));
  case 'selection':return opt('hover','悬浮查词','在英文网页上短暂停留即可查义。')+opt('autotranslate','划词后自动翻译','对样例文章的选区直接打开结果卡。')+opt('position','保留卡片位置','记住手动拖动后的结果卡位置。')+settingTile('在网页上试试','使用 The Orchard 样例。',btn('浏览网页','toWeb'));
  case 'paste':return settingTile('翻译剪贴板','粘贴内容后在 FloWord 里查词。',btn('粘贴英文','pasteDemo'));
  case 'web':return opt('web','The Orchard · 允许在此网站使用','只对模拟网页生效。正式扩展可以逐站授权。')+settingTile('浏览器连接','桌面版和兼容扩展通过独立中转联动字幕。',btn('连接说明','connect'))+settingTile('学习浏览器','桌面版可粘贴网址，体验页只展示内置网页。',btn('打开','toWeb'));
  case 'ball':return opt('ball','显示悬浮球','右键打开常用菜单。')+opt('snap','松手吸边','把悬浮球拖到桌面任意位置。')+
    settingTile('悬浮球透明度','只改变本页的浮球。','<input aria-label="悬浮球透明度" type="range" id="orbOpacity" min="30" max="100" value="'+(pref.orbAlpha||100)+'">');
  case 'look':return `<p>选择配色后，首页卡片和窗口跟随改变。共 20 套渐变。</p>${readTheme()}
   <div class="row">${btn('浅色','lightApp','sun')+btn('深色','darkApp','moon')+btn('跟随系统','systemApp','settings')}<label class="wbtn">本地壁纸<input id="backgroundInput" class="sr" type="file" accept="image/png,image/webp,image/jpeg"></label>${btn('恢复壁纸','resetBackground')}</div>`;
  case 'data':return settingTile('体验词本','本浏览器 '+book.length+' 条个人收藏。网页备份与桌面版备份格式不同。',btn('导出备份','deskJSON','download'))+
   settingTile('导入体验备份','只合并本页面导出的 JSON，不覆盖同一条收藏。','<label class="wbtn">选择文件<input class="sr" id="importJSON" type="file" accept=".json"></label>')+
   settingTile('旧版数据迁移','演示桌面版本间的迁移流程，不接触真实资料。',btn('查看迁移','migration'))+
   opt('saveHistory','保留本次查词历史','开启后，在本浏览器保留最近八次查询。')+
   opt('notify','备份提醒 · 示例','桌面版可每 30 天提醒一次，或轮换保留五份。');
  case 'updates':return settingTile('Windows 完整版 0.12.0','模拟更新流程，不安装、不重启。',btn('检查更新','checkUpdate','review'))+opt('autoUpdate','自动更新 · 演示','此处不联系更新服务器。')+'<div id="checkResult" role="status" class="nativeBox">真实安装包和校验值请查看 <a href="https://github.com/fightingZane/FloWord/releases/latest" target="_blank" rel="noopener">GitHub Releases ↗</a></div>';
 }
}
function renderSettings(){
 main.innerHTML=`<div class="nativePage preferences">${nativeTitle('设置','<input id="prefSearch" placeholder="搜索设置" type="search">')}
 <div class="prefTabs">${Object.entries(runtimeNames).map(([k,t])=>`<button data-act="prefTab" data-tab="${k}" aria-pressed="${k===activeSetting}">${t}</button>`).join('')}</div>
 <h3>${runtimeNames[activeSetting]}</h3><div id="preferenceArea">${preferenceBody(activeSetting)}</div>
 <p class="fineprint">模拟电脑中的设置只作用于体验环境。不会改变实际系统、软件、账号或联网配置。</p></div>`;
 $('#prefSearch').oninput=e=>{
  const q=e.target.value.trim().toLowerCase();
  for(const b of $$('.prefTabs button'))b.hidden=!((b.textContent+preferenceBody(b.dataset.tab)).toLowerCase().includes(q));
 };
 $$('[data-option]').forEach(s=>s.onchange=()=>{pref[s.dataset.option]=s.value;savePrefs();if(s.dataset.option==='provider')actions.providerDemo()});
 if($('#orbOpacity'))$('#orbOpacity').oninput=e=>{pref.orbAlpha=e.target.value;orb.style.opacity=pref.orbAlpha/100;savePrefs()};
 if($('#backgroundInput'))$('#backgroundInput').onchange=e=>{const f=e.target.files[0];if(!f||!['image/png','image/jpeg','image/webp'].includes(f.type)||f.size>16000000)return toast('请选择 16 MB 以内的图片');if(userImage)URL.revokeObjectURL(userImage);userImage=URL.createObjectURL(f);$('.wall').src=userImage};
 if($('#importJSON'))$('#importJSON').onchange=importDesk
}
async function importDesk(e){
 const f=e.target.files[0];if(!f||f.size>5e6)return toast('文件过大或未选择');
 try{
  const data=JSON.parse((await f.text()).replace(/^\uFEFF/,''));
  if(data.format!=='FloWord-Web-1'||!Array.isArray(data.entries))throw Error();
  const imported=[];
  for(const raw of data.entries.slice(0,500)){
   if(!raw||typeof raw.word!=='string'||typeof raw.en!=='string'||typeof raw.meaning!=='string'||raw.en.length>1800||raw.word.length>150||raw.meaning.length>500)throw Error();
   const v=entry({word:raw.word,en:raw.en,zh:String(raw.zh||'').slice(0,900),pos:Number.isInteger(raw.pos)?raw.pos:0,kind:'dict',label:'网页备份'});
   if(book.some(b=>b.en===v.en&&v.pos===b.pos&&v.word===b.word)||imported.some(b=>b.id===v.id))continue;
   v.meaning=raw.meaning;imported.push({...v,created:Date.now(),level:0,wrong:0,due:0})
  }
  const add=imported.slice(0,Math.max(0,500-book.length));
  if(!add.length)return toast('没有需要合并的新词条，或词本已满');
  showDialog(`<h2>合并 ${add.length} 条收藏？</h2><p>只导入原句和释义，原有词条保持不变。</p>${btn('确认合并','confirmImport','check',true)}`);
  actions.confirmImport=()=>{book.push(...add);persist();modal.close();renderSettings();toast('合并完成');actions.confirmImport=null}
 }catch{toast('请选择本页导出的有效体验备份')}
}
views.settings=renderSettings;
views.help=()=>{main.innerHTML=`<div class="nativePage">${nativeTitle('使用帮助',btn('功能索引','catalog','list'))}
 <p>这是浏览器中的模拟桌面。音频和文献是教学样例，OCR、英语词典与复习在本机处理。系统服务与 AI 回答采用演示数据。</p>${Object.entries(rooms).map(([key,s])=>settingTile(s.title,s.tag,btn('进入场景','scene','arrow',false,'data-key="'+key+'"'))).join('')}
 <p><a href="lab/ecdict-license.txt">ECDICT</a>　<a href="lab/fsrs-license.txt">ts-fsrs</a>　<a href="https://github.com/fightingZane/FloWord">GitHub</a></p></div>`};
function toSetting(k){activeSetting=k;desktopOpen('settings')}
Object.assign(actions,{
 service:()=>toSetting('service'),videoPrefs:()=>toSetting('video'),selectPrefs:()=>toSetting('selection'),sitePrefs:()=>toSetting('web'),languages:()=>toSetting('language'),radioRoom:()=>launch('radio'),
 prefTab:b=>{activeSetting=b.dataset.tab;renderSettings()},
 switchOpt:b=>{const k=b.dataset.prop;pref[k]=!pref[k];savePrefs();orb.hidden=!pref.ball;
  if(k==='saveHistory'&&!pref.saveHistory)local('fw.sim.history','[]');renderSettings()},
 providerDemo:()=>{previewCalls++;$('#serviceResult').innerHTML=`<b>${esc(pref.provider)} · 连接流程示例</b><p>We set off at dawn.<br>我们在黎明时出发。</p><p>${pref.provider==='内置本机 AI'?'无需填写密钥。完整版在本机处理。':'正式版需要先配置服务。模拟桌面没有调用外部服务。'}</p>`},
 stats:()=>showDialog('<h2>请求统计</h2><p>本次体验内预览了 '+previewCalls+' 次翻译。实际模型请求为 0。正式版统计请求次数与耗时。</p>'),
 switchLanguage:()=>{const i=languages.indexOf(pref.study);desktopOpen('dict');$('#targetDemo').selectedIndex=i?i+1:0;demoPair(i?i+1:0)},
 assignKey:b=>{const i=+b.dataset.i;showDialog(`<h2>${keyRows[i][0]}</h2><p>选择此页面生效的按键，不会注册系统热键。</p><div class="row">${[keyRows[i][1],'Alt + 1','Alt + 2','Alt + 3','停用'].filter(Boolean).map(s=>btn(s,'chooseKey','',false,`data-value="${s}" data-i="${i}"`)).join('')}</div><p id="keyError"></p>`)},
 chooseKey:b=>{const i=+b.dataset.i,val=b.dataset.value;if(val!=='停用'&&keyRows.some((r,n)=>n!==i&&(pref['shortcut'+n]||r[1])===val)){$('#keyError').textContent='快捷键已占用，请选另一个。';return}
  pref['shortcut'+i]=val;if(!i)pref.shortcut=val;savePrefs();modal.close();renderSettings()},
 lightApp:()=>{applySkin(10);renderSettings()},darkApp:()=>{applySkin(0);renderSettings()},systemApp:()=>{applySkin(prefersNight.matches?0:10);renderSettings()},
 resetBackground:()=>{if(userImage)URL.revokeObjectURL(userImage);userImage=null;$('.wall').src='assets/hills.webp'},
 migration:()=>showDialog('<h2>迁移演示</h2><p>桌面版启动时检查旧版学习数据，可将词本、复习记录和设置带到新版本。切换版本前先另存自己的 JSON 备份。</p><p>此页面没有读取本机 FloWord 文件。</p>'),
 checkUpdate:()=>{const r=$('#checkResult');r.textContent='模拟检查中…';setTimeout(()=>{r.textContent='检查演示完成。安装前会核对文件并备份，失败时恢复。未修改设备。'},780)}
});
