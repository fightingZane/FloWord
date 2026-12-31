"use strict";
// Images and documents stay in this tab. Only a saved sentence enters the local wordbook.
let ocrWorker,ocrTask=0,cropPicture='',box=[.086,.487,.92,.823],recognized='',ownPicture=false;
const EXCERPT='A light breeze stirred the surface.\nThe lake was crystal clear.';
const DEMO=['A light breeze stirred the surface.','The lake was crystal clear.'];
const sampleBox=()=>[.065,.475,.953,.832];
const sourceBlank=(title,line,icon='book')=>`<div class="empty"><div class="emptyIcon">${ico(icon,36)}</div><h3>${esc(title)}</h3><p>${esc(line)}</p></div>`;
function cropView(){
 const sample=!ownPicture;
 main.innerHTML=groupTitle('框选取词','在图片上拖出一个框，识别后点英文查词。也可以换成自己的图片。',
  `<div class="group"><button class="btn subtle" data-act="crop-reset">恢复样张</button><label class="btn soft">${ico('upload')}打开图片<input class="sr" id="pickImage" type="file" accept="image/png,image/jpeg,image/webp"></label></div>`)+
 `<div class="duo">
 <div><section class="card cropCard">
   <div class="panelTitle"><h2>${ico('crop')} ${sample?'湖畔明信片':'本机图片'}</h2><button class="subtle" data-act="select-all">选择整张</button></div>
   <div class="canvasArea"><div class="sourceCanvas"><canvas id="photo" width="1320" height="920" aria-label="框选区域，可拖动重画"></canvas><div class="box" id="box"><b></b><b></b><b></b><b></b><div class="scan"></div></div></div></div>
   <div class="cropButtons"><span id="cropStatus" role="status">拖动重画，点击右侧按钮识别</span><button class="btn primary" data-act="ocr" id="ocr">${ico('crop')}识别选区</button></div>
   <small class="muted">英文 OCR 在浏览器内运行。首次识别需加载约 7 MB 引擎与字库，图片不会上传。</small>
 </section></div>
 <div class="pile"><section class="card ocrResult"><div class="panelTitle"><h2>识别结果</h2></div><div id="ocrText"></div></section><aside class="card definition" id="definition" hidden></aside></div></div>`;
 const rev=viewSerial,photo=$('#photo'),ctx=photo.getContext('2d'),pic=new Image();
 const btn=$('#ocr');btn.disabled=true;
 pic.onload=()=>{
  if(rev!==viewSerial)return;
  if(sample){
   ctx.fillStyle='#fff8e9';ctx.fillRect(0,0,1320,920);
   const h=pic.naturalHeight*.55;ctx.drawImage(pic,0,pic.naturalHeight*.25,pic.naturalWidth,h,0,0,1320,398);
   ctx.fillStyle='#1c4e63';ctx.font='700 49px Georgia';ctx.fillText('Field Notes',84,128);
   ctx.fillStyle='#0b2241';ctx.font='58px Georgia';DEMO.forEach((t,j)=>ctx.fillText(t,130,565+j*115));
   ctx.strokeStyle='#af9f82';ctx.lineWidth=2;ctx.beginPath();ctx.moveTo(94,790);ctx.lineTo(1220,790);ctx.stroke();
   ctx.font='bold 23px Segoe UI';ctx.fillStyle='#87592d';ctx.fillText('POSTCARD   /   01',97,853);ctx.fillText('FLOWORD',1093,853)
  }else{
   const scale=Math.min(1,2400/Math.max(pic.naturalWidth,pic.naturalHeight));photo.width=Math.max(1,Math.round(pic.naturalWidth*scale));photo.height=Math.max(1,Math.round(pic.naturalHeight*scale));ctx.fillStyle='white';ctx.fillRect(0,0,photo.width,photo.height);ctx.drawImage(pic,0,0,photo.width,photo.height)
  }
  btn.disabled=false;paintBox()
 };
 pic.onerror=()=>{if(rev===viewSerial){toast('图片无法读取，请换一张 PNG 或 JPG');$('#cropStatus').textContent='图片读取失败'}};
 pic.src=ownPicture?cropPicture:'assets/lake.webp';
 let anchor=null;
 const coords=e=>{const b=photo.getBoundingClientRect();return [clamp((e.clientX-b.left)/b.width,0,1),clamp((e.clientY-b.top)/b.height,0,1)]};
 photo.onpointerdown=e=>{if(btn.disabled||e.button!==0)return;e.preventDefault();anchor=coords(e);photo.setPointerCapture(e.pointerId)};
 photo.onpointermove=e=>{if(!anchor)return;const [x,y]=coords(e);box=[Math.min(anchor[0],x),Math.min(anchor[1],y),Math.max(anchor[0],x),Math.max(anchor[1],y)];paintBox()};
 photo.onpointerup=photo.onpointercancel=e=>{if(!anchor)return;anchor=null;if(box[2]-box[0]<.035||box[3]-box[1]<.032){box=sample?sampleBox():[0,0,1,1];toast('框太小了，请拖选一行英文')}paintBox()};
 $('#pickImage').onchange=e=>{const f=e.target.files[0];if(!f)return;if(!/^image\/(png|jpeg|webp)$/i.test(f.type)||f.size>18*1024*1024)return toast('请选择 18 MB 内的 PNG、JPG 或 WebP');if(cropPicture)URL.revokeObjectURL(cropPicture);cropPicture=URL.createObjectURL(f);ownPicture=true;box=[0,0,1,1];recognized='';renderView()};
 renderOcr()
}
function paintBox(){
 const p=$('#photo');if(!p)return;
 const [x,y,r,b]=box;Object.assign($('#box').style,{left:x*100+'%',top:y*100+'%',width:(r-x)*100+'%',height:(b-y)*100+'%'});
 $('#cropStatus').textContent=Math.round((r-x)*p.width)+' × '+Math.round((b-y)*p.height)+' px　·　拖动重选'
}
function renderOcr(){
 const parent=$('#ocrText');
 if(!recognized){parent.innerHTML=sourceBlank('等待识别','从明信片上的两行英文开始试试。','crop');return}
 parent.innerHTML=`<div class="resultWords" lang="en">${tokenLine(recognized,'ocr-word')}</div><div class="group"><button class="subtle" data-act="edit-ocr">${ico('edit',15)}校正文字</button><button class="subtle" data-act="copy-ocr">复制</button></div>`;
 $('#definition').hidden=false;
 const words=terms(recognized),idx=words.findIndex(x=>norm(x)==='clear');
 if(words.length)pickOcr(idx>=0?idx:0,false);else $('#definition').hidden=true
}
function pickOcr(idx,user=true){
 const word=terms(recognized)[idx],match=norm(recognized).includes('crystal clear');
 $$('.resultWords .token').forEach((b,k)=>b.classList.toggle('on',k===idx));
 showTerm(entry({word,en:recognized,pos:idx,kind:'crop',origin:ownPicture?'image':'postcard',label:ownPicture?'本机图片':'湖畔明信片',context:match&&norm(word)==='clear'?positionMeanings['lake.0.4']:null}));
 if(user)focusDefinition()
}
async function getReader(){
 if(!window.Tesseract)await new Promise((ok,bad)=>{const sc=document.createElement('script');sc.src='lab/runtime/tesseract.min.js';sc.onload=ok;sc.onerror=bad;document.head.append(sc)});
 const dir=new URL('lab/runtime/',location.href).href;
 return window.Tesseract.createWorker('eng',1,{workerPath:dir+'worker.min.js',corePath:dir+'tesseract-core-lstm.wasm.js',langPath:dir.slice(0,-1),workerBlobURL:true,
  logger:progress=>{if(route==='crop'&&$('#ocr')?.disabled)$('#cropStatus').textContent=progress.status==='recognizing text'?'正在识别 '+Math.floor(progress.progress*100)+'%':'正在准备本机识别…'},
  errorHandler:()=>{} })
}
async function recognize(){
 const btn=$('#ocr'),rev=viewSerial,id=++ocrTask,p=$('#photo');if(!p||btn.disabled)return;
 const [x,y,r,b]=box;const w=Math.round(p.width*(r-x)),h=Math.round(p.height*(b-y));
 if(w<18||h<18)return toast('请选中完整的英文行');
 btn.disabled=true;$('#box').classList.add('scanning');$('#cropStatus').textContent='正在准备本机识别…';
 const small=document.createElement('canvas'),scale=clamp(1250/w,1,2);small.width=Math.round(w*scale)+32;small.height=Math.round(h*scale)+32;
 const ctx=small.getContext('2d');ctx.fillStyle='white';ctx.fillRect(0,0,small.width,small.height);ctx.drawImage(p,p.width*x,p.height*y,w,h,16,16,w*scale,h*scale);
 let timer;
 try{
  if(location.protocol==='file:')throw Error('server required');
  const actual=async()=>{const engine=await(ocrWorker??=getReader());const result=await engine.recognize(small);return result.data.text.trim().replace(/\s*\n\s*/g,' ').slice(0,1200)};
  const value=await Promise.race([actual(),new Promise((_,fail)=>{timer=setTimeout(()=>fail(Error('timeout')),42000)})]);
  if(id!==ocrTask||rev!==viewSerial)return;
  if(!terms(value).length)throw Error('empty');
  recognized=value;$('#cropStatus').textContent='识别完成 · 点单词查看释义'
 }catch(e){
  if(rev!==viewSerial||id!==ocrTask)return;
  if(e.message!=='empty')ocrWorker=null;
  const hit=!ownPicture&&box[0]<.14&&box[2]>.78&&DEMO.filter((_,j)=>(565+j*115)/920>box[1]&&(565+j*115)/920<box[3]);
  recognized=hit?.length?hit.join(' '):'';
  $('#cropStatus').textContent=recognized?'识别暂不可用，已切换至样张原文':'未识别到英文，请重框或检查资源加载';
  if(!recognized)$('#definition').hidden=true
 }finally{
  clearTimeout(timer);
  if(id===ocrTask&&rev===viewSerial){btn.disabled=false;$('#box').classList.remove('scanning');renderOcr();if(recognized){advanceGuide('ocr');if(innerWidth<841&&walk<0)$('#ocrText').scrollIntoView({block:'center'})}}
 }
}
Object.assign(actions,{
 'crop-reset':()=>{if(cropPicture)URL.revokeObjectURL(cropPicture);ownPicture=false;cropPicture='';recognized='';box=sampleBox();renderView()},
 'select-all':()=>{box=[0,0,1,1];paintBox()},ocr:recognize,'ocr-word':b=>pickOcr(+b.dataset.idx),
 'edit-ocr':()=>showDialog(`<h2>校正识别结果</h2><textarea id="fixOcr" rows="5" maxlength="1200">${esc(recognized)}</textarea><button class="btn primary" data-act="apply-ocr">完成</button>`),
 'apply-ocr':()=>{if(!terms($('#fixOcr').value).length)return toast('请保留英文单词');recognized=$('#fixOcr').value.trim();modal.close();renderOcr()},
 'copy-ocr':async()=>{try{await navigator.clipboard.writeText(recognized);toast('已复制英文')}catch{toast('请通过校正文字手动复制')}}
});
views.crop=cropView;

let pageNum=0,paraNo=0,readingNight=false,zoom=1,paperShown=new Set(),noteShown=false,localPDF=null,localTitle='',localPageData=null;
function pdfActions(){
 const count=localPDF?.numPages||FloPaper.length;
 return `<div class="group tools">${ib('paper-prev','back','上一页',pageNum===0?'disabled':'')}<span>${pageNum+1} / ${count}</span>${ib('paper-next','arrow','下一页',pageNum>=count-1?'disabled':'')}
 <button class="subtle" data-act="read-size">Aa　${Math.round(zoom*100)}%</button>
 <button class="subtle" data-act="night">${ico(readingNight?'sun':'moon',16)}${readingNight?'日读':'夜读'}</button></div>`
}
function readView(){
 const p=FloPaper[pageNum],rev=viewSerial;
 main.innerHTML=groupTitle('PDF 对照阅读',localPDF?'自选文件在本机提取英文，点词查字典。全文翻译请用桌面版。':'点左边原文里的词查义，点右边段落看译文和讲解。译文为样刊预置。',
 `<div class="group">${localPDF?'<button class="btn soft" data-act="sample-pdf">返回样刊</button>':'<a href="lab/Field-Notes.pdf" download class="btn subtle">下载样刊</a>'}
 <label class="btn soft">${ico('upload',17)}打开 PDF<input class="sr" id="myPdf" type="file" accept=".pdf,application/pdf"></label></div>`)+
 `<section class="card paperDesk ${readingNight?'readingNight':''}" style="--zoom:${zoom}">
  <div class="paperToolbar"><b>${ico('pdf')}${esc(localPDF?localTitle:'Field Notes.pdf')}</b>${pdfActions()}</div>
  <div class="readerColumns">
   <div class="paperView"><div id="paper" class="paper">${localPDF?'':paperImage(p)}</div></div>
   <div class="readerRight"><div id="translation"></div><aside id="definition" class="card definition" hidden></aside></div>
  </div></section>`;
 $('#myPdf').onchange=async e=>{
  const f=e.target.files[0];if(!f)return;
  if(f.size>20*1024*1024)return toast('请选 20 MB 内的 PDF');
  if(location.protocol==='file:')return toast('请从在线体验页读取本地文件');
  try{
   toast('正在本机打开 PDF…');
   const lib=await import('./runtime/pdf.min.mjs');lib.GlobalWorkerOptions.workerSrc=new URL('lab/runtime/pdf.worker.min.mjs',location.href).href;
   const file=await lib.getDocument({data:new Uint8Array(await f.arrayBuffer()),isEvalSupported:false}).promise;
   if(rev!==viewSerial){file.loadingTask.destroy();return}
   if(file.numPages>1000){file.loadingTask.destroy();throw Error('too large')}
   localPDF?.loadingTask.destroy();localPDF=file;localTitle=f.name;pageNum=0;paraNo=0;localPageData=null;renderView()
  }catch{toast('请换一个未加密、少于 1,000 页的 PDF')}
 };
 if(localPDF)loadLocalPage(rev);
 else{
  renderTranslation();$$('.hit').forEach(b=>{b.onpointerenter=()=>highlight(+b.dataset.p);b.onpointerleave=()=>highlight(paraNo)})
 }
}
function paperImage(p){
 return `<img class="paperImg" src="${p.art||'lab/paper-'+pageNum+'.webp'}" alt="${esc(p.title)}  第 ${pageNum+1} 页">`+p.paras.map((par,j)=>
 `<div class="zone" data-zone="${j}" style="top:${par.top/6.57}%;${par.height?'height:'+par.height/6.57+'%':''}"></div>`+
 par.words.map(([txt,x,y,w],i)=>`<button class="hit" data-p="${j}" data-idx="${i}" data-act="paper-term" aria-label="${esc(txt)}" style="left:${x/5.52}%;top:${y/6.57}%;width:${w/5.52}%;height:4.3%"></button>`).join('')).join('')
}
function highlight(j){
 $$('.zone').forEach((b,k)=>b.classList.toggle('active',j===k));
 $$('.para').forEach((b,k)=>b.classList.toggle('active',j===k))
}
function renderTranslation(){
 const p=FloPaper[pageNum];
 $('#translation').innerHTML=`<div class="panelTitle"><h2>${p.title}</h2><button class="textBtn" data-act="show-all">${p.paras.every((_,i)=>paperShown.has(pageNum+'.'+i))?'隐藏译文':'显示整页译文'}</button></div>
 ${p.paras.map((par,i)=>{
 const seen=paperShown.has(pageNum+'.'+i);
 return `<button class="para" data-p="${i}" data-act="translate" aria-expanded="${seen}"><small>0${i+1}</small><span><span class="origLine" lang="en">${par.en}</span>${seen?`<strong>${par.zh}</strong>`:'<em>点击看译文</em>'}</span></button>`
 }).join('')}
 <div class="explain"><button class="textBtn" data-act="explain-paper">${ico('spark',16)} ${noteShown?'收起讲解':'讲解'} · ${p.paras[paraNo].phrase} ${ico('down',15)}</button>
 ${noteShown?`<p>${p.paras[paraNo].note}</p>`:''}</div>`;
 $$('.para').forEach(b=>{b.onpointerenter=()=>highlight(+b.dataset.p);b.onpointerleave=()=>highlight(paraNo)});
 highlight(paraNo)
}
function paperEntry(n,j,i){
 if(window.FloDesk&&FloPaper[n].art)return window.FloDesk.articleEntry(n,j,i);
 const p=FloPaper[n].paras[j],w=terms(p.en)[i];
 const ctx=(n===1&&j===0&&w==='can')?positionMeanings['orchard.0.2']:n===2&&j===1&&w==='light'?positionMeanings[i===3?'ridge.2.3':'ridge.3.2']:n===0&&j===0&&w==='clear'?positionMeanings['lake.0.4']:undefined;
 return entry({kind:'pdf',origin:'sample',word:w,en:p.en,zh:p.zh,pos:i,page:n,para:j,label:'Field Notes · 第 '+(n+1)+' 页',context:ctx})
}
function paperPick(j,i){
 paraNo=j;highlight(j);$$('.hit').forEach(b=>b.classList.toggle('selected',+b.dataset.p===j&&+b.dataset.idx===i));
 $('#definition').hidden=false;showTerm(paperEntry(pageNum,j,i));noteShown=false;renderTranslation();
 $('#translation').classList.add('condensed');
 if(innerWidth<841&&!window.FloDesk)$('#definition').scrollIntoView({block:'center'})
}
async function loadLocalPage(rev){
 $('#translation').innerHTML='<p>正在提取文字…</p>';
 try{
  const page=await localPDF.getPage(pageNum+1);
  const vp=page.getViewport({scale:1}),viewport=page.getViewport({scale:Math.min(1580/vp.width,2050/vp.height)}),can=document.createElement('canvas');
  can.width=viewport.width;can.height=viewport.height;
  await page.render({canvasContext:can.getContext('2d'),viewport}).promise;
  const items=(await page.getTextContent()).items;
  if(rev!==viewSerial)return;
  $('#paper').replaceChildren(can);
  localPageData=items.map(t=>t.str||'').join(' ').replace(/\s+/g,' ').slice(0,6000);
  $('#translation').innerHTML=`<div class="panelTitle"><h2>原页文字</h2></div><div class="localWords">${terms(localPageData).length?tokenLine(localPageData,'file-word'):'本页没有可点读的英文文字。扫描页可用截图配合「框选取词」。'}</div>`
 }catch{if(rev===viewSerial)$('#translation').textContent='读取失败，请尝试其他页面。'}
}
function turnPage(d){
 const n=clamp(pageNum+d,0,(localPDF?.numPages||3)-1);
 if(n===pageNum)return;
 pageNum=n;paraNo=0;noteShown=false;renderView();if(innerWidth<841)main.scrollIntoView({block:'start'})
}
Object.assign(actions,{
 'paper-next':()=>turnPage(1),'paper-prev':()=>turnPage(-1),
 'sample-pdf':()=>{localPDF?.loadingTask.destroy();localPDF=null;pageNum=0;paraNo=0;renderView()},
 'paper-term':b=>paperPick(+b.dataset.p,+b.dataset.idx),
 'file-word':b=>{
  const {text,pos}=excerpt(localPageData,+b.dataset.idx);$('#definition').hidden=false;
  showTerm(entry({kind:'pdf',origin:'local',word:b.textContent,en:text,pos,label:'本机 PDF · 第 '+(pageNum+1)+' 页',page:pageNum}));
  $$('.localWords .token.on').forEach(el=>el.classList.remove('on'));b.classList.add('on');focusDefinition()
 },
 translate:b=>{
  paraNo=+b.dataset.p;const k=pageNum+'.'+paraNo;
  if(paperShown.has(k))paperShown.delete(k);else paperShown.add(k);
  noteShown=false;$('#definition').hidden=true;activeTerm=null;$('#translation').classList.remove('condensed');renderTranslation();
  if(paperShown.has(k))advanceGuide('translated')
 },
 'show-all':()=>{
  const ks=[0,1,2].map(i=>pageNum+'.'+i),hide=ks.every(k=>paperShown.has(k));ks.forEach(k=>hide?paperShown.delete(k):paperShown.add(k));
  renderTranslation();if(!hide)advanceGuide('translated')
 },
 'explain-paper':()=>{noteShown=!noteShown;renderTranslation();if(noteShown)advanceGuide('explained')},
 'read-size':b=>{zoom=zoom===1?1.2:zoom===1.2?1.45:1;$('.paperDesk').style.setProperty('--zoom',zoom);b.textContent='Aa　'+Math.round(zoom*100)+'%'},
 night:()=>{readingNight=!readingNight;$('.paperDesk').classList.toggle('readingNight',readingNight);$('.tools').outerHTML=pdfActions()}
});
views.pdf=readView;
