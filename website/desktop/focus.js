"use strict";
// A feature can open a particular control inside a scene instead of restarting its general tour.
// [control, action to observe, instruction]. The original manual description remains in the index.
const featureFocus={
 0:['#orb','orb','点蓝色悬浮球，暂停提取当前字幕。'],
 1:['#cardEn .token.on','card-word','点亮的词是当前重点。下方词卡会显示搭配和语法作用。'],
 2:['[data-act="familiar"]','familiar','在字幕卡底部选「认识」或「不认识」。标记仅保存在模拟桌面。'],
 3:['.neighbors summary','neighbors','展开上下句。点相邻的英文，回听附近的内容。'],
 4:['#loop','loop','开启循环，再用旁边的速度菜单切到 0.8 倍。'],
 5:['[data-act="grammar"]','grammar','在视频字幕卡下方点「句子结构」。'],
 6:['#offset','offset','拖动滑块微调捕获时刻，观察偏移秒数。'],
 7:['[data-prop="pre"]','switchOpt','切换预译和缓存选项。此处模拟设置，浏览器不会发送翻译请求。'],
 8:['[data-act="recent"]','recent','选择最近读过的句子。第一次进入时提供一条演示记录。'],
 9:['[data-prop="web"]','switchOpt','切换示例站点权限，体验按网站管理。'],
 10:['[data-act="translateSelection"]','translateSelection','点选区旁的翻译按钮。要换内容，可以重新拖选。'],
 11:['[data-act="pinCard"]','pinCard','点图钉后拖标题栏，或拖右下角改变浮窗大小。'],
 12:['[data-prop="autotranslate"]','switchOpt','为示例网页开启自动翻译。接着点“阅读网页”试一试。'],
 13:['#floatCard .token[data-idx="1"]','web-card-word','点原句里的 seal，切换到它的本句义。'],
 14:['[data-act="pasteDemo"]','pasteDemo','打开粘贴框，输入自己的英文后开始查询。'],
 15:['[data-word="seal"]','webWord','鼠标在 seal 上停留，触屏请点一下。'],
 16:['#definition [data-act="speak"]','speak','点小喇叭朗读。按住 Shift 点击时尝试本机英音。'],
 17:['[data-prop="web"]','switchOpt','体验只对当前示例网站生效的开关。'],
 18:['#orb','orb','模拟应用中用球启动框选。浏览器扩展内对应网页框选功能。'],
 19:['#orb','orb','点击悬浮球后，在样张上用鼠标框选任意一行。'],
 20:['.sourceCanvas','recognized','框住两行英文，松开后查看合并的文字。'],
 21:['#myPdf','file','打开自己的 PDF 可在本机提取文字，或继续使用示例论文。'],
 22:['#homeLookup','homeLookup','从主页输入框查找单词，也能输入整句。'],
 23:['#q','looked','输入以前收藏过的词，按回车查看本机词本里的原句。'],
 24:['#q','looked','试着输入 resilient 并按回车。词典下载完成后，断网也能查询。'],
 25:['[data-act="ask"]','ask','在划词结果卡里点“问这个词”，体验示例讲解。'],
 26:['[data-act="editEntry"]','editEntry','这里保存了原句和当时的意思。点编辑可把释义改成自己的话。'],
 27:['#wordFilter','filter','在词本里搜一个词。扩展另提供快捷浮层，网页体验借用桌面词本演示。'],
 28:['.savedList button','selectEntry','选择左边的词条，查看来源和当时的语境。'],
 29:['[data-act="editEntry"]','editEntry','点编辑修改标签、状态和释义，也能在列表中批量选择。'],
 30:['[data-act="editEntry"]','editEntry','查看推荐标签，再按自己的学习目标调整。这里用示例分类演示。'],
 31:['[data-mode="choice"]','mode','体验复习题。桌面版按四档熟悉度安排下次复习。'],
 32:['.goalRing','dailyGoal','查看待复习数并调整每日目标。'],
 33:['[data-act="deskJSON"]','deskJSON','导出网页 JSON。此备份只用于模拟器，不能覆盖桌面词本。'],
 34:['[data-option="provider"]','providerDemo','选择自定义云端 API，查看模拟连接说明，无需填密钥。'],
 35:['[data-option="provider"]','providerDemo','选择本机 Codex CLI。此处只演示，不连接真实命令行。'],
 36:['[data-option="provider"]','providerDemo','切换到 MyMemory，查看参考译文示例。'],
 37:['[data-option="provider"]','providerDemo','切换本机和云端服务，了解文字的处理位置。'],
 38:['[data-act="stats"]','stats','查看模拟翻译次数与真实请求数。'],
 39:['.colorPick','useTheme','切换窗口配色，观察导航、按钮和卡片的同步变化。'],
 40:['.colorPick','useTheme','直接选择一套喜欢的配色。'],
 41:['[data-act="radioStyle"]','radioStyle','调整字号和透明度，预览悬浮字幕。'],
 42:['[data-prop="ball"]','switchOpt','显示或隐藏悬浮球。拖动它可以吸附到两侧。'],
 43:['[data-act="assignKey"]','assignKey','选择一个组合键，设置仅在当前模拟桌面生效。'],
 44:['[data-act="collapse"]','collapse','切换左侧导航。窗口可以拖动、最大化、最小化或从任务栏恢复。'],
 45:['[data-page="screen"]','screen','点屏幕取词打开桌面端功能页，旁边是视频字幕。'],
 46:['[data-page="help"]','help','帮助里可以从任意学习材料开始。'],
 47:['#quick','quick','点击标题栏输入框查词，或按 Ctrl + K。'],
 48:['#orb','orb','点悬浮球，框住英文，等待本机识别结果。'],
 49:['[data-act="recent"]','recent','点击最近学习记录，返回源窗口。'],
 50:['[data-act="mini"]','mini','打开小窗口查询英文，随时切回主窗口。'],
 51:['[data-act="reverseLang"]','reverseLang','点交换语言，或从语言菜单选择互译示例。'],
 52:['[data-key="pdf"].homePath','scene','点击论文入口，打开带有原文和译文的阅读器。'],
 53:['[data-act="startRadio"]','startRadio','开始后，在播客窗口内查看悬浮字幕。'],
 54:['[data-act="ask"]','ask','根据刚刚提取的文字打开问答窗口。'],
 55:['.para[data-p="0"]','translate','点击右栏第一段，左侧同步高亮。'],
 56:['#cardEn .token.on','card-word','点击字幕中的单词，查看它在原句中的作用。'],
 57:['.guessAnswers','guess','在三个选项中选一个意思。点换一句继续。'],
 58:['.colorPick','useTheme','先选主题，也可以使用电脑里的图片作桌面壁纸。'],
 59:['[data-option="study"]','language','选择识别和学习语言。网页端 OCR 实际支持英语。'],
 60:['#orb','orb','拖动悬浮球或点右键打开菜单。左键按当前场景取词。'],
 61:['#orb','orb','在正在播放的片段上点球暂停，查看整句。'],
 62:['[data-act="ask"]','ask','对当前文字选择一个示例问题。'],
 63:['[data-act="selectDemo"]','selectDemo','在页面拖选一行，也可以点选中第一句。'],
 64:['[data-word="seal"]','webWord','悬停或点一下，在原文上查词。'],
 65:['[data-act="assignKey"]','assignKey','查看七项全局快捷键，点击一项模拟更改。'],
 66:['[data-act="exportDesk"]','exportDesk','选择词条或筛选后导出 CSV。网页不连接真实的 Anki。'],
 67:['[data-mode="dictate"]','mode','点听写并试着漏掉一个词，提交后看标记。'],
 68:['[data-word="seal"]','webWord','在内置浏览器打开文章，停留在 seal 上。'],
 69:['#prefSearch','findPref','输入主题或快捷键，筛选设置分类。'],
 70:['[data-act="checkUpdate"]','checkUpdate','点击检查更新查看模拟流程。不会安装或重启。'],
 71:['[data-act="migration"]','migration','查看模拟迁移步骤，不读取真实的旧版数据。'],
 72:['[data-act="connect"]','connect','了解浏览器和桌面连接。此处仅展示联动说明，不注册中转程序。'],
 73:['[data-act="deskJSON"]','deskJSON','将本机体验词本导出为 JSON。'],
 74:['[data-act="providerDemo"]','providerDemo','流程使用示例数据，不需要也不接受真实密钥。'],
 75:['[data-act="deskJSON"]','deskJSON','导出备份时可以检查保存的内容，不包含屏幕图片或整份 PDF。'],
 76:['[data-prop="autoUpdate"]','switchOpt','切换自动更新偏好，不连接系统更新服务。'],
 77:['[data-act="providerDemo"]','providerDemo','预览内置本机 AI 的处理方式。真正的模型随 Windows 版提供。'],
 78:['#homeInput','homeLookup','桌面版可直接粘贴网址。试用时只打开本机示例文章。'],
 79:['[data-act="startRadio"]','startRadio','在虚拟桌面上打开已配置的语音识别场景。']
};
function focusPlan(i,base){
 const [selector,ev,body]=featureFocus[i];
 return [base[0],selector,ev,featureCards[i][0],body]
}
function prepFeature(i){
 if(i===8||i===49){if(!$('[data-act="recent"]')){familiar(fromLesson(1,0,2));homeView()}}
 if(i===6){const n=$('#floatCard .neighbors');if(n)n.open=true}
 if(i===13)selectWord(0,1,true);
 if(i===16||i===23||i===24){if($('#q')){$('#q').value='light';searchDict(false)}}
 if(i===21){const label=$('#myPdf').parentElement;label.id='openMyPdf'}
 if(i===78)$('#homeInput').value='https://example.org/field-notes'
}
function demoFeature(i,t){
 if([34,35,36,37,59].includes(i)){t.selectedIndex=({34:2,35:3,36:4,37:0,59:1})[i];t.dispatchEvent(new Event('change'));completed(i===59?'language':'providerDemo');return true}
 if(i===6){t.value='0.2';t.dispatchEvent(new Event('input'));completed('offset');return true}
 if(i===21){actions.changePaper();completed('file');return true}
 if(i===23||i===24){t.value=i===23?(book[0]?.word||'light'):'resilient';searchDict(true);completed('looked');return true}
 if(i===27){t.value=bookPool()[0].word;t.dispatchEvent(new Event('input'));completed('filter');return true}
 if(i===47){submitLookup('journey');return true}
 if(i===69){t.value='快捷键';t.dispatchEvent(new Event('input'));completed('findPref');return true}
 if(i===78){submitLookup(t.value);return true}
 return false
}
document.addEventListener('input',e=>{
 if(chosenFeature<0)return;
 if(e.target.id==='offset')completed('offset');
 if(e.target.id==='wordFilter')completed('filter');
 if(e.target.id==='prefSearch')completed('findPref')
});
document.addEventListener('change',e=>{
 if(e.target.id==='myPdf')completed('file');
 if(e.target.dataset.option==='study')completed('language');
 if(e.target.dataset.option==='provider')completed('providerDemo')
});
