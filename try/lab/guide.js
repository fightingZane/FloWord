"use strict";
// The coach observes the same controls as a normal visit. It never auto-saves a word or submits a score.
const steps=[
 ['listen','.captionWords .token[data-idx="2"]','picked','两个 can，点第二个','第一个 can 表示“能”。试试第二个，看看它在原句里的用法。'],
 ['listen','#keep','saved','带着原句一起存','看看刚才的词义变化。点击收藏，稍后就能用这句话复习。'],
 ['listen','#loop','loop','再听一次这个词','开启单句循环，听听两个 can 的轻重。右侧还能调慢语速。'],
 ['crop','#ocr','ocr','把图片里的字取出来','先用选好的范围，点“识别选区”。你也可以拖动重画，或换自己的英文图片。'],
 ['pdf','.para[data-p="2"]','translated','点读最后一段','左右对照着读。猜猜这句话里的八月为什么会回来？'],
 ['pdf','[data-act="explain-paper"]','explained','再看一句讲解','点亮讲解，看看字面翻译之外的意思。答案来自本页样刊。'],
 ['dict','[data-act="sample-query"]','looked','换一个词试试','点 light，或输入自己的英文查词。本机词典里有 57,806 条词和短语。'],
 ['book','#startStudy','studying','刚才的词，回来了','来源可以带你回到原句。现在试试按语境选词义。'],
 ['review','.optionGrid','answered','把意思放回句子里','看看高亮的词，选一个最合适的释义。你还可以切换成填空或原句听写。']
];
let walkDone=false,anchorFrame=0,oldTourSource=null;
function positionGuide(scroll=false){
 if(walk<0)return;
 const panel=$('#walk .coach'),target=$(steps[walk][1]),ring=$('#spot');if(!panel||!ring)return;
 const mobile=innerWidth<700,margin=mobile?12:18;
 const w=panel.offsetWidth,h=panel.offsetHeight;
 if(!target||walkDone){
  ring.hidden=true;panel.style.left=(innerWidth-w)/2+'px';
  panel.style.top=Math.max(margin,innerHeight-h-margin-6)+'px';return
 }
 if(scroll){
  const r=target.getBoundingClientRect();
  if(r.top<90||r.bottom>innerHeight-50||((r.top<h+margin+22&&r.bottom+h+margin+22>innerHeight)&&mobile)){
   const shift=r.top-(innerHeight-h-r.height)*.48;
   if(shift>0||scrollY>0)scrollBy({top:shift,behavior:'instant'})
  }
 }
 const b=target.getBoundingClientRect();
 ring.hidden=false;
 Object.assign(ring.style,{left:(b.left-6)+'px',top:(b.top-6)+'px',width:(b.width+12)+'px',height:(b.height+12)+'px'});
 const above=b.top>h+margin+26&&b.bottom+h+margin+25>innerHeight;
 let x=clamp(b.left+(b.width-w)/2,margin,innerWidth-w-margin);
 let y=above?b.top-h-21:b.bottom+21;
 if(walk===0){y=mobile?b.bottom+51:b.top-h-29}
 else if(!mobile&&b.right+w+50<innerWidth){x=b.right+24;y=b.top+(b.height-h)/2}
 else if(!mobile&&b.left>w+55){x=b.left-w-24;y=b.top+(b.height-h)/2}
 Object.assign(panel.style,{left:x+'px',top:clamp(y,margin,innerHeight-h-margin)+'px'})
}
function paintGuide(){
 const host=$('#walk');if(walk<0)return;
 const [key,selector,ev,title,detail]=steps[walk],finished=walkDone&&walk===steps.length-1;
 host.hidden=false;
 host.innerHTML=`<div id="spot" hidden></div><section class="coach" aria-label="体验导览" aria-live="polite">
 <div class="split"><span>${ico('spark',16)} 体验导览　${walk+1} / ${steps.length}</span>${ib('quit-tour','close','退出导览')}</div>
 <div class="guideBars">${steps.map((_,i)=>`<i class="${i<walk||walkDone&&i===walk?'filled':i===walk?'here':''}"></i>`).join('')}</div>
 <h3>${finished?'从查词到复习，走完了一轮':walkDone?['看清它在这里的意思','词和原句都保存好了','正在循环播放','点识别出的英文也能查词','读完译文再看讲解','原来是夏天的味道','自己的英文也能这样查','用刚才的收藏出题'][walk]:title}</h3>
 <p>${finished?'这份词本会留在本浏览器。你可以继续练习，或到桌面版里学习自己的视频。':walkDone?['再点其他词也可以随时切换。','词本里会保留原句和来源。','听好后再试试从图片里查词。','识别错了可以先校正文字。','双栏中的高亮对应同一段。','试试不联网也能用的词典。','点任意单词也能把它收藏。','这一题的答案取决于原文。'][walk]:detail}</p>
 <div class="guideBottom"><button data-act="quit-tour">退出</button><button class="guideNext" data-act="tour-next">${finished?'完成体验':walkDone?'下一步':'跳过这步'} ${ico('arrow',15)}</button></div>
 </section>`;
 positionGuide(true);cancelAnimationFrame(anchorFrame);
 let start=performance.now();
 function sync(now){if(walk<0)return;positionGuide();if(now-start<650)anchorFrame=requestAnimationFrame(sync)}
 anchorFrame=requestAnimationFrame(sync)
}
function showStep(index){
 if(index>=steps.length){endGuide();return}
 walk=index;walkDone=false;
 const key=steps[walk][0];
 if(index===0){clip=1;line=0;wordPos=1;mode=0;cycle=false;go('listen');jump(0,false,1)}
 if(index===1){if(clip!==1||line!==0||wordPos!==2)jump(0,false,2);if(hasItem(activeTerm))walkDone=true}
 if(index===2){cycle=false;$('#loop').setAttribute('aria-pressed','false')}
 if(index===3){
  oldTourSource={ownPicture,cropPicture,box,recognized,localPDF,pageNum,paraNo,queryText};
  ownPicture=false;cropPicture='';box=sampleBox();recognized='';cycle=false;go('crop')
 }
 if(index===4){localPDF=null;pageNum=1;paraNo=2;noteShown=false;paperShown.delete('1.2');go('pdf')}
 if(index===5){paraNo=2;noteShown=false;renderTranslation()}
 if(index===6){queryText='';go('dict')}
 if(index===7){bookTab='all';bookFilter='';go('book')}
 if(index===8){
  if(route!=='review'||!quiz||quiz.graded||quiz.selected!=='choice')beginStudy(book,'choice')
 }
 if(!routeLink(key))history.replaceState(null,'','#'+key);
 paintGuide()
}
function advanceGuide(signal){
 if(walk<0||walkDone||steps[walk][2]!==signal)return;
 if(signal==='picked'&&wordPos!==2)return;
 walkDone=true;
 if(['picked','translated','studying'].includes(signal)){showStep(walk+1);return}
 paintGuide()
}
function endGuide(){
 walk=-1;walkDone=false;cancelAnimationFrame(anchorFrame);$('#walk').hidden=true;$('#walk').innerHTML='';
 if(oldTourSource){
  const src=oldTourSource;oldTourSource=null;
  if(route!=='crop'&&!ownPicture){ownPicture=src.ownPicture;cropPicture=src.cropPicture;box=src.box;recognized=src.recognized}
  if(route!=='pdf'&&src.localPDF&&!localPDF){localPDF=src.localPDF;pageNum=src.pageNum;paraNo=src.paraNo}
  if(route!=='dict')queryText=src.queryText
 }
 history.replaceState(null,'','#'+route)
}
Object.assign(actions,{
 tour:()=>{if(walk>=0)endGuide();showStep(0)},
 'tour-next':()=>showStep(walk+1),'quit-tour':endGuide
});
addEventListener('resize',()=>positionGuide());
addEventListener('scroll',()=>positionGuide(),{passive:true});
addEventListener('keydown',e=>{
 if(modal.open||e.isComposing)return;
 if(e.key==='Escape'){
  if(walk>=0)endGuide();else document.body.classList.remove('theatre');return
 }
 if((e.ctrlKey||e.metaKey)&&e.key.toLowerCase()==='k'){e.preventDefault();if(walk>=0)endGuide();go('dict');$('#q').focus();return}
 if(e.target.closest('input,textarea,select,[contenteditable]'))return;
 if(route==='listen'&&!e.ctrlKey&&!e.metaKey){
  const k=({' ':'play',ArrowRight:'next',ArrowLeft:'prev',r:'replay',l:'loop'})[e.key];
  if(k&&!e.repeat&&!(e.key===' '&&e.target.closest('button,a'))){e.preventDefault();actions[k]()}
 }else if(route==='review'){
  if(e.ctrlKey&&e.key==='z'&&lastGrade){e.preventDefault();lastGrade();return}
  if(/^[1-4]$/.test(e.key))$$('#question .answer')[+e.key-1]?.click()
 }
});
function routeFromHash(){
 const key=location.hash.slice(1),target=Object.hasOwn(pages,key)?key:'listen';
 if(walk>=0){walk=-1;$('#walk').hidden=true}
 if(target!==route)go(target);
 if(key==='extension')connectInfo();
 if(key==='install')actions.install();
 if(key==='guide'||key==='preview'){if(route!=='listen')go('listen');actions.tour()}
}
addEventListener('hashchange',routeFromHash);
addEventListener('storage',e=>{if(e.key===storageKey){book=readBook();renderNav();if(route==='book')bookView();else if(activeTerm)showTerm(activeTerm,false);updateStars()}});
$$('[data-i]').forEach(el=>el.outerHTML=ico(el.dataset.i,17));
paintTheme();
route='listen';
if(Object.hasOwn(pages,location.hash.slice(1)))route=location.hash.slice(1);
renderNav();renderView();routeFromHash();fetchLexicon();
if ('serviceWorker' in navigator && /\/try\/(index\.html)?$/.test(location.pathname)) {
 navigator.serviceWorker.register('./try-offline.js',{scope:'./',updateViaCache:'none'}).catch(()=>{});
}
