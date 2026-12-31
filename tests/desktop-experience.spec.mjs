import { test,expect } from 'playwright/test';
import { readFileSync } from 'node:fs';
import { fileURLToPath } from 'node:url';
const home=process.env.FLOWORD_DESKTOP_URL||new URL('../website/desktop.html',import.meta.url).href;
const run=(p,name)=>p.locator('[data-act="'+name+'"]:visible').first().click({timeout:3000})
const pick=(p,key)=>p.locator('#picker [data-key="'+key+'"]').click()
const report=async(p,info,label)=>{await p.waitForTimeout(430);await p.screenshot({path:info.outputPath(label+'.png')})}
const pageErrors=new WeakMap();
test.use({channel:'chrome',launchOptions:{args:['--mute-audio']},viewport:{width:1440,height:900}})
test.setTimeout(150000)
test.beforeEach(async({page})=>{
 const errors=[];pageErrors.set(page,errors);page.on('pageerror',e=>errors.push(e.message))
 await page.goto(home,{waitUntil:'domcontentloaded'})
 await expect(page.locator('.roomTile')).toHaveCount(9,{timeout:30000})
 await page.waitForFunction(()=>dictState==='ready',null,{timeout:35000})
})
test.afterEach(async({page})=>expect(pageErrors.get(page)).toEqual([]))
for(const key of ['pdf','listen','radio','crop','web','dict','book','review','settings','home']){
 test(key+' 场景从默认指引到完成',async({page:p},info)=>{
  await pick(p,key)
  await expect(p.locator('#coach')).toBeVisible()
  const steps=await p.locator('.checklist button').count()
  expect(steps).toBeGreaterThan(2)
  for(let n=0;n<steps;n++){
   const progress=p.locator('.mission small').first()
   await expect(progress).toContainText((n+1)+' / '+steps,{timeout:4500})
   await report(p,info,key+'-'+n)
   const before=await p.evaluate(()=>({route,step:guideIndex,control:guideStep()[1],visible:!!targetControl(),glow:!document.querySelector('#beacon').hidden}))
   expect(before.visible,JSON.stringify(before)).toBe(true)
   expect(before.glow,JSON.stringify(before)).toBe(true)
   await run(p,'assist')
   await p.waitForFunction(idx=>guideIndex!==idx||!guideOpen||modal.open, n,{timeout:key==='crop'?45000:4500})
   await p.waitForTimeout(360)
   if(await p.locator('dialog').isVisible()){
     await p.keyboard.press('Escape')
     await p.waitForTimeout(310)
   }
  }
  await expect(p.locator('.endMission')).toBeVisible({timeout:2500})
 })
}
test('窗口、收起、还原、侧栏和任务栏',async({page:p},info)=>{
 await pick(p,'home');await run(p,'quietCoach')
 await run(p,'maximize');await expect(p.locator('#window')).toHaveClass(/maximized/)
 await run(p,'maximize');await run(p,'minimize')
 await expect(p.locator('#window')).toBeHidden()
 await p.locator('#taskHome').click();await expect(p.locator('.homePage')).toBeVisible()
 const title=p.locator('#titlebar'),a=await title.boundingBox()
 await p.mouse.move(a.x+a.width*.22,a.y+12);await p.mouse.down();await p.mouse.move(a.x+a.width*.22+28,a.y+30,{steps:6});await p.mouse.up()
 expect((await title.boundingBox()).x).toBeGreaterThan(a.x+9)
 await p.locator('#nav [data-page="settings"]').click()
 await p.locator('[data-tab="look"]').click();await expect(p.locator('.colorPick')).toHaveCount(20)
 await p.locator('.colorPick').nth(11).click()
 await expect(p.locator('html')).toHaveAttribute('data-theme','light')
 await report(p,info,'light')
})
test('逐一遍历功能索引与场景入口',async({page:p},info)=>{
 await run(p,'catalog')
 await expect(p.locator('.featureItem')).toHaveCount(80)
 await p.locator('#featureFind').fill('字幕导出');await run(p,'tryFeature')
 await expect(p.locator('#recordOpt')).toBeVisible()
 await run(p,'catalog');await report(p,info,'catalog')
 const problems=await p.evaluate(async()=>{
  const bad=[]
  for(let i=0;i<featureCards.length;i++){
   catalog();const origin=document.querySelector('.featureItem[data-index="'+i+'"]')
   origin.click()
   await new Promise(ok=>requestAnimationFrame(()=>requestAnimationFrame(ok)))
   if(!guideOpen||!targetControl())bad.push([i,featureCards[i][0],route,guideStep()?.[1]])
  }
  return bad
 })
 expect(problems).toEqual([])
})
for(const width of [390,1024]){
 test('不同材料与窄屏窗口适配 '+width,async({page:p},info)=>{
  await p.setViewportSize({width,height:width===390?844:720});await report(p,info,'scenes')
  const overflow=[]
  for(const key of ['home','pdf','web','dict','book','review','listen','crop','radio','settings']){
   await pick(p,key);await report(p,info,key)
   const r=await p.evaluate(()=>{const a=document.querySelector('#main'),b=document.querySelector('#coach');return [a.scrollWidth-a.clientWidth,b.scrollWidth-b.clientWidth,document.documentElement.scrollWidth-innerWidth]})
   if(r.some(x=>x>2))overflow.push([key,...r])
   await run(p,'launcher')
  }
  expect(overflow).toEqual([])
 })
}
test('用真实控件完成论文点词收藏与跨窗口回跳',async({page:p},info)=>{
 await pick(p,'pdf')
 await p.locator('.para').first().click()
 await expect(p.locator('.para').first()).toContainText('语境')
 await expect(p.locator('.coachTop')).toBeVisible()
 await p.locator('.hit[aria-label=context]').first().click()
 await expect(p.locator('#definition .gloss')).toContainText('上下文')
 await p.locator('#keep').click()
 await expect(p.locator('#count')).toHaveText('1')
 await run(p,'launcher');await pick(p,'book')
 await expect(p.locator('.savedList')).toContainText('context')
 await run(p,'goSource')
 await expect(p.locator('#definition .gloss')).toContainText('上下文')
 await run(p,'paperAsk')
 await expect(p.locator('dialog')).toContainText('语境')
 await p.keyboard.press('Escape')
 await run(p,'launcher')
 await pick(p,'review');await expect(p.locator('#question')).toContainText('When we read')
 await p.locator('#answerInput').fill('context')
 await p.locator('#answerInput').press('Enter')
 await expect(p.locator('#question .feedback')).toContainText('答对')
 await report(p,info,'saved-context')
})
test('模拟网页和照片的真实指针操作',async({page:p},info)=>{
 await pick(p,'web')
 await p.locator('[data-word="seal"]').hover()
 await expect(p.locator('#floatCard')).toContainText('密封')
 await run(p,'dismiss')
 const box=await p.locator('#webArticle p').first().boundingBox()
 await p.mouse.move(box.x+1,box.y+box.height*.5)
 await p.mouse.down();await p.mouse.move(box.x+box.width*.6,box.y+box.height*.5,{steps:13});await p.mouse.up()
 await expect(p.locator('#smallMenu')).toBeVisible()
 await run(p,'translateSelection')
 await expect(p.locator('#floatCard')).toContainText('夏天')
 await run(p,'launcher');await pick(p,'crop')
 await p.locator('#orb').click()
 await expect(p.locator('#ocr')).toBeEnabled()
 const r=await p.locator('#photo').boundingBox()
 await p.mouse.move(r.x+.06*r.width,r.y+r.height*.65);await p.mouse.down()
 await p.mouse.move(r.x+r.width*.95,r.y+.81*r.height,{steps:15});await p.mouse.up()
 await expect(p.locator('#floatCard .resultWords')).toContainText('crystal clear',{timeout:45000})
 await expect(p.locator('#floatCard .resultWords')).not.toContainText('breeze')
 await run(p,'dismiss');await p.locator('#orb').click();await p.locator('#ocr').click()
 await expect(p.locator('#floatCard #keep')).toBeVisible({timeout:30000})
 await report(p,info,'photo-real')
})
test('真实视频控件、字幕卡取义和停止后导出',async({page:p})=>{
 await pick(p,'listen');await p.locator('#togglePlay').click()
 await expect.poll(()=>p.locator('#track').evaluate(a=>a.currentTime)).toBeGreaterThan(.2)
 await p.locator('#orb').click();await expect(p.locator('#track')).toHaveJSProperty('paused',true)
 await p.locator('#cardEn .token').nth(1).click()
 await expect(p.locator('#floatCard .gloss')).toContainText('能')
 await p.locator('#cardEn .token').nth(2).click()
 await expect(p.locator('#floatCard .gloss')).toContainText('装罐')
 await p.locator('#keep').click();await run(p,'launcher')
 await pick(p,'radio');await p.locator('#recordOpt').check();await run(p,'startRadio')
 await expect(p.locator('#liveBar')).toBeVisible()
 await run(p,'stopRadio');await run(p,'radioExport')
 const pending=p.waitForEvent('download');await run(p,'exportLive')
 const result=await pending;expect(readFileSync(await result.path(),'utf8')).toContain('crystal clear')
})
test('重开体验桌面，离线查词和不跨场景的引导',async({page:p,context})=>{
 test.skip(!home.startsWith('http'),'HTTPS 或 localhost 才能注册工作线程')
 await p.waitForFunction(()=>!!navigator.serviceWorker.controller,null,{timeout:60000})
 await context.setOffline(true);await p.reload({waitUntil:'domcontentloaded'})
 await pick(p,'dict');await p.locator('#homeInput').fill('resilient');await p.locator('#homeLookup').click()
 await expect(p.locator('.gloss')).toContainText(/弹|适应|恢|韧/)
 await run(p,'launcher');await pick(p,'pdf')
 await expect(p.locator('#coach .mission small')).toContainText('1 / 7')
 await run(p,'launcher');await pick(p,'listen')
 await expect(p.locator('#coach .mission small')).toContainText('1 / 6')
})

// Check rendered pixels, not just the button label or theme class.
async function checkPaper(page,info,where,night){
 const surface=page.locator('#paper')
 await expect(surface.locator('img,canvas')).toBeVisible()
 await surface.evaluate(async el=>{if(el.querySelector('img'))await el.querySelector('img').decode()})
 const shot=await surface.screenshot({animations:'disabled',path:info.outputPath(where+'.png')})
 const ratio=await page.evaluate(async data=>{
   const bmp=await createImageBitmap(await (await fetch('data:image/png;base64,'+data)).blob())
   const c=document.createElement('canvas');c.width=bmp.width;c.height=bmp.height
   const ctx=c.getContext('2d');ctx.drawImage(bmp,0,0);bmp.close()
   const pixels=ctx.getImageData(0,0,c.width,c.height).data
   let dark=0,light=0
   for(let k=0;k<pixels.length;k+=4){
    const v=(pixels[k]+pixels[k+1]+pixels[k+2])/3
    if(v<77)dark++
    if(v>168)light++
   }
   return {dark:dark*4/pixels.length,light:light*4/pixels.length}
 },shot.toString('base64'))
 expect(night?ratio.dark:ratio.light,where+' paper '+JSON.stringify(ratio)).toBeGreaterThan(.76)
 expect(night?ratio.light:ratio.dark,where+' text '+JSON.stringify(ratio)).toBeGreaterThan(.002)
}
test('PDF 夜读跨页、保留高亮和日读还原',async({page:p},info)=>{
 await pick(p,'pdf');await run(p,'quietCoach')
 await checkPaper(p,info,'sample-day',false)
 await run(p,'night')
 await checkPaper(p,info,'sample-night',true)
 await p.locator('.hit[aria-label=context]').first().click()
 await expect(p.locator('.hit.selected')).toHaveAttribute('aria-label','context')
 await expect(p.locator('.hit.selected')).toHaveCSS('mix-blend-mode','normal')
 await report(p,info,'in-context')
 await run(p,'paper-next');await checkPaper(p,info,'next-night',true)
 await run(p,'night');await checkPaper(p,info,'next-day',false)
})
test('自选 PDF 夜读同步调整画布，日读恢复白底',async({page:p},info)=>{
 test.skip(!home.startsWith('http'),'PDF.js relies on an HTTP module worker')
 await pick(p,'pdf');await run(p,'quietCoach')
 await p.locator('#myPdf').setInputFiles(fileURLToPath(new URL('../website/desktop/Recall.pdf',import.meta.url)))
 await expect(p.locator('#paper canvas')).toBeVisible({timeout:45000})
 await run(p,'night');await checkPaper(p,info,'import-night',true)
 await run(p,'night');await checkPaper(p,info,'import-day',false)
})
