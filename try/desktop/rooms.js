"use strict";
// [window, target control, action name, short instruction, what happens in the desktop app]
const rooms={
 pdf:{title:'查看英语文献',app:'FloWord · PDF 阅读',tag:'双栏对照 · 选词讲解',icon:'pdf',steps:[
  ['pdf','[data-act="translate"][data-p="0"]','translate','对照第一段','论文已在 FloWord 打开。点右侧第一段看中文，左侧原页会同步定位。'],
  ['pdf','[data-act="paper-term"][data-p="0"][data-idx="3"]','paper-term','点原页里的 context','单词所在的位置会保留。点左侧高亮的 context，看看它在文献中指什么。'],
  ['pdf','#keep','keep','收藏术语和原句','把 context 和文献页码一起存下来。这个词会出现在本次体验的单词本里。'],
  ['pdf','[data-act="paperAsk"]','paperAsk','追问这一段','点「段落提问」看术语讲解，也可以换一个问题。这里使用预置回答。'],
  ['pdf','[data-act="night"]','night','切换夜读','晚上读论文可以换成深色。还可以调字号、搜索原文、翻页或另存双语样刊。'],
  ['pdf','[data-act="remember"]','remember','记住这份文献','记住当前页与已展开的译文。之后从桌面的 PDF 图标回来，接着读。'],
  ['book','[data-act="goSource"]','goSource','从词本回到原页','看一眼收藏时的上下文，再点「回到原文」。试用词本与电脑上的数据分开。']
 ]},
 listen:{title:'看英文视频',app:'媒体播放器',tag:'悬浮球 · 暂停精听',icon:'play',steps:[
  ['listen','#togglePlay','play','播放这段英文','播放器里准备了带英文字幕的片段。点播放，听听开头的两个 can。'],
  ['listen','#orb','orb','点悬浮球暂停','蓝色 FloWord 悬浮球在其他窗口上方。点一下暂停并提取当前字幕。'],
  ['listen','#floatCard [data-act="card-word"]','card-word','点词看本句义','字幕卡可以逐词查看语境。两个 can 分别表示“能”和“装罐”，点它们比较一下。'],
  ['listen','#keep','keep','连同时间点一起收藏','下次从单词本点来源可以直接回到这一句。这里还可以标记认识程度。'],
  ['listen','[data-act="grammar"]','grammar','拆开这句话','展开句子结构，对照主语、动作、修饰语和固定搭配。'],
  ['listen','[data-act="loop"]','loop','循环慢听','点单句循环。可在右下角切到 0.8 倍，也能重听本句或切换下一句。']
 ]},
 radio:{title:'听无字幕播客',app:'播客播放器',tag:'电脑声音 · 悬浮双语字幕',icon:'wave',steps:[
  ['video','#recordOpt','record','先保留本次字幕','在「视频字幕」勾选本次保留字幕。这里只播放预置音频，不会接收你电脑的声音。'],
  ['video','[data-act="startRadio"]','startRadio','开始实时翻译','点击后返回播客窗口。桌面版接收播放设备的声音，本页按原声时间模拟转写与翻译。'],
  ['radio','[data-act="cinema"]','cinema','换成电影字幕','切换样式，拖动字幕栏到合适的位置。还可以调整字号或只看英文。'],
  ['radio','[data-act="radio-star"]','radio-star','存下听到的句子','点星标，把这一句和重点词存入词本。左右箭头可回看相邻句。'],
  ['radio','[data-act="stopRadio"]','stopRadio','结束这一场','停止字幕后回到 FloWord。勾选过记录的场次仍然可以导出。'],
  ['video','[data-act="radioExport"]','radioExport','保存双语字幕','选择 TXT 或 SRT。桌面版退出前记得另存需要的字幕。']
 ]},
 web:{title:'浏览英文网页',app:'FloWord · 学习浏览器',tag:'鼠标悬停 · 划词翻译',icon:'globe',steps:[
  ['web','.articleWord[data-word="seal"]','webWord','遇到不认识的词','鼠标停在 seal 上，或者点一下。离线词典先给出常见义和发音。'],
  ['web','[data-act="selectDemo"]','selectDemo','选中一整句','试着拖选文章中的英文，或点高亮按钮选中示例句，松手处会出现工具条。'],
  ['web','[data-act="translateSelection"]','translateSelection','在原处看翻译','点翻译，原文与释义会在独立的 FloWord 卡片中出现。样例句使用预置译文。'],
  ['web','[data-act="pinCard"]','pinCard','钉住结果卡','点击图钉后，拖动标题栏移动结果卡，可以继续阅读其他段落。'],
  ['web','[data-act="ask"]','ask','继续问这个表达','为什么能把夏天封进罐子？试试问 AI。网页提供示例问答，正式版可以输入自己的问题。']
 ]},
 crop:{title:'翻译图片里的字',app:'照片',tag:'拖框识别 · 框选提问',icon:'crop',steps:[
  ['crop','#orb','orb','打开框选','图片已经在照片窗口中。点右侧的悬浮球，或在页面内按 Ctrl + Q，进入框选模式。'],
  ['crop','.sourceCanvas','recognized','拖出一行英文','从左上向右下框住一行，松开后在浏览器里识别。也可点「识别选区」处理预选范围。'],
  ['crop','[data-act="edit-ocr"]','edit-ocr','检查识别结果','有错字可以改。点完成后试试逐词查看释义。自己的图片也可以在本地识别。'],
  ['crop','#keep','keep','保存原句和词义','选择一个识别出的词，再点星标收藏。只保存文字，不保存原图。'],
  ['crop','[data-act="ask"]','ask','框选内容也能提问','桌面版框选时按 A 可以直接提问。这里用明信片原文体验问答。']
 ]},
 dict:{title:'查词与翻译',app:'FloWord · 查词与翻译',tag:'离线词典 · 本机 AI',icon:'dict',steps:[
  ['home','#homeLookup','homeLookup','从桌面首页开始','查词框已填好示例。点击查找，也可输入自己的英文，或用 Ctrl + K 快速查词。'],
  ['dict','[data-act="dict-word"]','dict-word','同一句里的两个 can','点第一个 can，再点第二个。同一个词在句子里的位置不同，用法也不同。'],
  ['dict','#keep','keep','把这一层意思存下来','点收藏保留这个位置和当时的原句。查词时还能找回以前的例句。'],
  ['dict','[data-act="mini"]','mini','试试迷你查词','随时从悬浮球菜单唤起迷你查词，不离开当前窗口。输入英文后点查找。']
 ]},
 book:{title:'整理我的单词本',app:'FloWord · 单词本',tag:'来源回跳 · 批量导出',icon:'book',steps:[
  ['book','.savedList button','selectEntry','打开一条收藏','如果词本为空，会显示可操作的示例词条。左边选词，右边看原句、释义和来源。'],
  ['book','[data-act="editEntry"]','editEntry','补充自己的理解','点编辑，改释义、标签和学习状态。先看自动推荐的分类，再按自己的方式整理。'],
  ['book','[data-act="saveEntry"]','saveEntry','保存词条','确认后会写入浏览器的体验词本。可用搜索和标签筛选找回它。'],
  ['book','[data-act="exportDesk"]','exportDesk','按筛选结果导出','可下载 CSV 或体验备份。导入 Anki 可用 CSV。桌面版还支持直接发送到 Anki。'],
  ['book','[data-act="goSource"]','goSource','回到当时的语境','点来源打开对应窗口。视频会跳到那一秒，文献会回到那一页。']
 ]},
 review:{title:'考前复习',app:'FloWord · 复习',tag:'原句听写 · 错题重练',icon:'review',steps:[
  ['review','[data-mode="choice"]','mode','切换成语境选择','复习题使用这台模拟电脑的词本。没有收藏时，先用随附的例句试一轮。'],
  ['review','.optionGrid','answered','按原句选词义','看看高亮部分，选出这里的意思。答错会显示答案，可以在本轮结束后重做。'],
  ['review','[data-mode="dictate"]','mode','换成原句听写','听一遍原声，在下方输入句子。可以试着少写一个词。'],
  ['review','[data-act="slow"]','slow','慢放原声','听不清就点慢听。检查答案后，漏写的词会在原句中高亮。'],
  ['review','[data-act="reveal"]','answered','揭晓并安排下次复习','点查看答案或提交作答。评分前能看到每一档对应的时间，评错也能撤销。']
 ]},
 settings:{title:'设置和数据管理',app:'FloWord · 设置',tag:'模型 · 快捷键 · 备份',icon:'gear',steps:[
  ['settings','[data-act="providerDemo"]','providerDemo','先看翻译方式','桌面完整版带有本机 AI。这里可以体验选择服务和预览请求，不填写密钥，不发起模型请求。'],
  ['settings','[data-tab="keys"]','prefTab','按自己的习惯设置','选「快捷键」，可切换模拟窗口中的按键。只对本页有效。'],
  ['settings','[data-tab="look"]','prefTab','给窗口换肤','打开外观，试试 20 套内置渐变或本地图片，所有页面会跟随变化。'],
  ['settings','[data-tab="data"]','prefTab','备份与迁移','体验词本可导入导出，桌面和浏览器词本分别保存。不会读取你的真实软件配置。'],
  ['settings','[data-tab="updates"]','prefTab','检查更新','了解自包含版和普通版的更新过程。这一步只在模拟桌面中进行。']
 ]},
 home:{title:'打开 FloWord',app:'FloWord · 首页',tag:'快速查词 · 猜词义 · 最近学习',icon:'home',steps:[
  ['home','[data-act="guess"]','guess','猜猜词义','刚打开 FloWord，先在首页选一个答案。点击换一句可以继续练。'],
  ['home','[data-act="switchTheme"]','switchTheme','试试新配色','点右上角换肤，再选一套主题。'],
  ['home','[data-act="homeMore"]','homeMore','选择学习入口','点更多，也可以直接点网页与视频、播客、文献或其他软件。']
 ]}
};
const featureTargets=[
 'listen:1 listen:2 listen:2 listen:1 listen:5 listen:4 prefs:video prefs:video home:0 prefs:web',
 'web:2 web:3 prefs:selection web:0 prefs:paste web:0 dict:1 prefs:web',
 'crop:0 crop:1 crop:2 pdf:0 dict:0 dict:1 dict:0 web:4',
 'book:0 book:0 book:0 book:1 book:1 review:0 home:0 prefs:data',
 'prefs:service prefs:service prefs:service prefs:service prefs:service prefs:look prefs:look prefs:look prefs:ball prefs:keys',
 'home:0 radio:0 home:0 dict:0 crop:0 home:0 dict:3 dict:0 home:0 radio:0 crop:4 pdf:0 dict:1 home:0 prefs:look prefs:language',
 'prefs:ball listen:1 web:4 web:1 web:0 prefs:keys book:0 review:0 web:0 settings:0 prefs:updates prefs:data prefs:web prefs:data prefs:service prefs:data prefs:updates prefs:service home:0 radio:1'
].join(' ').split(' ');
const runtimeNames={service:'翻译服务',language:'学习语言',keys:'快捷键',video:'功能选项',selection:'屏幕取词',paste:'剪贴板',web:'网页授权',ball:'悬浮球',look:'外观',data:'数据',updates:'更新'};
const defaults={skin:0,ball:true,hover:true,autotranslate:false,cache:true,pre:false,delay:0,record:false,cinema:true,size:24,opacity:87,provider:'内置本机 AI',study:'英语',target:'简体中文',web:true,autoUpdate:true,notify:true,position:true,snap:true,shortcut:'Ctrl + Q',saveHistory:false};
const pref=Object.assign({},defaults,JSON.parse(readLocal('fw.sim.prefs')||'{}'));
function savePrefs(){local('fw.sim.prefs',JSON.stringify(pref))}
