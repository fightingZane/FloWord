import { test,expect } from 'playwright/test';
import { resolve, extname } from 'node:path';
import { readFile } from 'node:fs/promises';
import { build } from 'esbuild';

// 不启动 WinUI，不读任何用户文档或音频作为样本。所有请求由测试上下文直接返回。
test.use({ headless:true,offline:true,viewport:{width:1260,height:852},serviceWorkers:'block' });
const bundle=resolve(process.env.FLOWORD_PDF_DIST||'desktop/dist');
const out=process.env.FLOWORD_PDF_EVIDENCE;
const demo=process.env.FLOWORD_PDF_BEFORE==='1';

function documentBytes(){
  const lines=[
    ['Hardware reference',28,650,18],['Processor features',28,598,13],
    ['\x95 Low-power operation \x96 Sleep, Stop and Standby modes',28,569],
    ['\x96 Backup supply for clock and backup',41,554],
    ['registers with 4 KB of additional memory',58,541],
    ['\x95 12-bit A/D converters with configurable sample rates',28,509],
    ['\x95 Two 12-bit D/A converters',28,482],
    ['\x95 DMA: 16 streams with FIFO and burst support',28,455],
    ['\x95 Up to 17 timers with four capture channels per timer',28,428],
    ['\x95 Debug mode \x96 Serial wire debug and JTAG',28,401],
    ['interfaces \x96 Embedded Trace',58,388],
    ['\x95 Communication: USB, Ethernet and serial interfaces',28,361],
    ['Operating conditions',28,315,13],
    ['Supply voltage and ambient temperature depend on the selected package.',28,289]
  ];
  const content=lines.map(([label,x,y,size=10])=>'BT /F1 '+size+' Tf '+x+' '+y+' Td ('+label+') Tj ET').join('\n');
  const objects=['<< /Type /Catalog /Pages 2 0 R >>','<< /Type /Pages /Kids [3 0 R] /Count 1 >>',
    '<< /Type /Page /Parent 2 0 R /MediaBox [0 0 460 690] /Resources << /Font << /F1 4 0 R >> >> /Contents 5 0 R >>',
    '<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >>',
    '<< /Length '+content.length+' >>\nstream\n'+content+'\nendstream'];
  let data='%PDF-1.4\n', table='xref\n0 6\n0000000000 65535 f \n';
  objects.forEach((o,i)=>{table+=String(data.length).padStart(10,'0')+' 00000 n \n';data+=(i+1)+' 0 obj\n'+o+'\nendobj\n';});
  return Buffer.from(data+table+'trailer\n<< /Size 6 /Root 1 0 R >>\nstartxref\n'+data.length+'\n%%EOF','latin1');
}

test('技术手册分段、翻译和提问入口，宽屏与窄屏不溢出',async({page})=>{
  const errors=[];
  page.on('pageerror',error=>errors.push(error.message));
  if(!demo){
    const [module] = (await build({entryPoints:['desktop/renderer/pdf-region.ts'],bundle:true,write:false,format:'iife',globalName:'regionHelper'})).outputFiles;
    await page.addInitScript({content:module.text+"\nglobalThis.regionHelper=regionHelper;"});
  }
  await page.route('**/*',async route=>{
    const {pathname,origin}=new URL(route.request().url());
    if(origin!=='https://reader.test'||!/^\/(?:index\.html|assets\/[\w.-]+)$/.test(pathname))return route.abort();
    const type={'.js':'text/javascript','.mjs':'text/javascript','.html':'text/html','.css':'text/css'}[extname(pathname)];
    await route.fulfill({contentType:type,body:await readFile(resolve(bundle,pathname.slice(1)))});
  });
  await page.addInitScript(()=>{
    window.calls=[];
    window.flowwordDesktop={
      subscribe:()=>()=>{},
      invoke:async(method,args)=>{
        if(method==='pdf:theme')return {dark:true,accent:'#86e3c4',base:'#182132',top:'#16483b',far:'#242959',low:'#193e3b',edge:'#333045',target:'zh-CN'};
        if(method==='storage:get')return {};
        if(method==='pdf:translate'){
          window.calls.push([method,args.text]);
          return {translation:args.text.includes('Debug')?'调试模式 – 串行线调试与 JTAG 接口 – 嵌入式跟踪':
            args.text.includes('DMA')?'通用 DMA：16 个数据流，支持 FIFO 与突发传输。':'支持最多 17 个定时器，每个定时器配备四路输入捕获通道。'};
        }
        if(method==='pdf:ask'){window.calls.push([method,args.text]);return {opened:true};}
        return {};
      }
    };
  });
  await page.goto('https://reader.test/index.html?mode=pdf&native=1');
  await page.locator('.np-upload input').setInputFiles({name:'reference.pdf',mimeType:'application/pdf',buffer:documentBytes()});
  await expect(page.locator('.np-paper')).toHaveAttribute('data-rendered','1');
  const rows=page.locator('.np-result .np-paragraph');
  const activate=locator=>locator.evaluate(el=>el.click());
  for(const term of ['DMA:', 'Up to 17', 'Debug mode']){
    await activate(rows.filter({hasText:term}).first());
    await expect(page.locator('.np-paragraph[aria-busy=true]')).toHaveCount(0);
  }
  await expect(page.locator('.np-paragraph[data-ready=true]')).toHaveCount(3);
  if(out)await page.locator('.np-comparison').screenshot({path:resolve(out,demo?'before.png':'after.png')});
  if(!demo){
    const calls=await page.evaluate(()=>window.calls);
    expect(calls.at(-1)[1]).toContain('JTAG interfaces');
    expect(await page.locator('.np-result').innerText()).not.toContain('点击翻译');
    // 直接核对渲染层字形与实际裁取区域。全程无系统鼠标或键盘事件。
    const selected = await page.evaluate(()=>{
      const sheet=document.querySelector('.np-paper');
      const spans=[...sheet.querySelectorAll('.textLayer [data-block]')];
      const segment=spans.find(span=>span.textContent.includes('DMA:'));
      const text=segment.firstChild, offset=text.textContent.indexOf('DMA:');
      const range=document.createRange();range.setStart(text,offset);range.setEnd(text,offset+3);
      const a=range.getBoundingClientRect(), b=sheet.getBoundingClientRect();
      const selection=window.regionHelper.selectedRegion(sheet,{x:a.left-b.left,y:a.top-b.top,width:a.width,height:a.height});
      const scan=window.regionHelper.selectedRegion(sheet,{x:1,y:1,width:26,height:24});
      return {selection,localCrop:!!scan.image&&!scan.text};
    });
    expect(selected).toEqual({selection:{text:'DMA'},localCrop:true});
    await expect(page.locator('.np-subline').first()).toBeVisible();
    await activate(page.locator('.np-entry').filter({hasText:'调试模式'}).locator('.np-ask-line'));
    expect((await page.evaluate(()=>window.calls)).at(-1)).toEqual(['pdf:ask',calls[2][1]]);
    await activate(page.getByRole('button',{name:'阅读排版'}));
    if(out)await page.locator('.np-reading').screenshot({path:resolve(out,'typeset.png')});
    await activate(page.getByRole('button',{name:'增大译文字号'}));
    await activate(page.getByRole('button',{name:'紧凑'}));
    await activate(page.getByLabel('译文下方保留原文'));
    await expect(page.locator('.np-echo')).toHaveCount(3);
    expect(await page.locator('.np-prose').evaluate(el=>getComputedStyle(el).fontSize)).toBe('17px');
    await activate(page.getByRole('button',{name:'阅读排版'}));
    await activate(page.getByRole('button',{name:'✦ 框选提问'}));
    await expect(page.locator('.np-paper')).toHaveAttribute('data-drawing','true');
    await expect(page.locator('button.np-ask[aria-pressed=true]')).toHaveCSS('background-color','rgb(134, 227, 196)');
    if(out)await page.screenshot({path:resolve(out,'question-mode.png')});
    await activate(page.getByRole('button',{name:'✦ 取消框选'}));
    await page.setViewportSize({width:812,height:720});
    await page.evaluate(()=>document.fonts.ready);
    expect(await page.locator('.np-result').evaluate(el=>el.scrollWidth-el.clientWidth)).toBeLessThanOrEqual(1);
    expect((await page.evaluate(()=>window.calls)).length).toBe(4);
    if(out)await page.locator('.np-reading').screenshot({path:resolve(out,'narrow.png')});
  }
  expect(errors).toEqual([]);
});
