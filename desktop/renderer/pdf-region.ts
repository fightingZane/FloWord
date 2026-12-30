// 坐标始终相对于当前原页。直接从 PDF 文字层取框内字符，扫描页才裁取画布。
export type Point = {x:number; y:number};
export type Region = Point & {width:number;height:number};
export type Question = { text:string; image?:string; explain?:boolean };
export function rectangle(a:Point,b:Point):Region {
  return {x:Math.min(a.x,b.x),y:Math.min(a.y,b.y),width:Math.abs(a.x-b.x),height:Math.abs(a.y-b.y)};
}
export function relative(element:HTMLElement,x:number,y:number):Point {
  const box=element.getBoundingClientRect();
  return {x:Math.max(0,Math.min(box.width,x-box.left)),y:Math.max(0,Math.min(box.height,y-box.top))};
}

export function selectedRegion(paper:HTMLElement,region:Region):Question {
  if(region.width<5||region.height<5)throw new Error('选区太小，请重新框选');
  const box=paper.getBoundingClientRect(), left=box.left+region.x,top=box.top+region.y;
  const right=left+region.width, bottom=top+region.height;
  const range=document.createRange();
  const lines:string[]=[];
  let lastY=-1,lastRight=-1;
  for(const span of paper.querySelectorAll<HTMLElement>('.textLayer span[data-block]')){
    const r=span.getBoundingClientRect(), y=r.top+r.height/2;
    if(y<top||y>bottom||r.right<left||r.left>right)continue;
    let text=span.textContent??'';
    if(r.left<left||r.right>right){
      const node=span.firstChild;
      if(!node || node.nodeType!==Node.TEXT_NODE)continue;
      let start=0,clipped='';
      for(const ch of text){
        range.setStart(node,start);start+=ch.length;range.setEnd(node,start);
        const rect=range.getBoundingClientRect();
        const x=rect.left+rect.width/2;
        if(x>=left && x<=right)clipped+=ch;
      }
      text=clipped;
    }
    if(!text.trim())continue;
    if(!lines.length||Math.abs(y-lastY)>Math.max(3,r.height*.55)||r.left<lastRight-r.height)
      lines.push(text);
    else lines[lines.length-1]+=(r.left-lastRight>r.height*.15?' ':'')+text;
    lastY=y;lastRight=r.right;
  }
  const text=lines.map(s=>s.trim()).join('\n').trim();
  if(text) return {text};
  const canvas=paper.querySelector('canvas');
  if(!canvas || !box.width || !box.height)throw new Error('原页正在绘制，请稍后重试');
  const sx=canvas.width/box.width,sy=canvas.height/box.height;
  const scale=Math.min(sx,sy,2048/Math.max(region.width,region.height));
  const crop=document.createElement('canvas');
  crop.width=Math.max(1,Math.round(region.width*scale));
  crop.height=Math.max(1,Math.round(region.height*scale));
  const ctx=crop.getContext('2d');
  if(!ctx)throw new Error('无法读取选区');
  ctx.drawImage(canvas,region.x*sx,region.y*sy,region.width*sx,region.height*sy,0,0,crop.width,crop.height);
  return {text:'',image:crop.toDataURL('image/png').split(',')[1]};
}
