import { extractParagraphs, type Paragraph, type PdfRun } from './pdf-paragraphs';

export interface ReadingBlock extends Paragraph {
  id: string;
  kind: 'text' | 'heading' | 'item' | 'subitem' | 'continuation';
}

const mainMark = /^[•●▪◆◦‣·](?:\s*)/u;
const subMark = /^[–—−-]\s+/u;
const numbered = /^(?:\d{1,3}[.)、]|\([a-z\d]+\))\s+/iu;
const sizeOf = (run: PdfRun) => Math.max(1, Math.abs(run.height || run.transform[3] || 10));
const xOf = (run: PdfRun) => run.transform[4] ?? 0;
const yOf = (run: PdfRun) => run.transform[5] ?? 0;

// 沿用旧分段作为不可变的页内坐标。只有同栏、相邻、相同字号的列表续行可以合并。
// 老缓存使用“页-原段号”，合并段用“页-起段~尾段”，后面段落不会因合并而错位。
export function readingBlocks(items: PdfRun[], height: number, page: number, saved: ReadonlySet<string>): ReadingBlock[] {
  const blocks=extractParagraphs(items,height);
  const sizes=items.filter(run=>run.str.trim()).map(sizeOf).sort((a,b)=>a-b);
  const normal=sizes[Math.floor(sizes.length/2)] ?? 10;
  const output:ReadingBlock[]=[];
  let start=0,locked=false;
  for (const [i,block] of blocks.entries()) {
    const first=items[block.spans[0]!]!;
    const id=page+'-'+i;
    const bullet=mainMark.test(block.text) || numbered.test(block.text);
    const kind=bullet ? 'item' : subMark.test(block.text) ? 'subitem' :
      sizeOf(first)>normal*1.15 && block.text.length<115 ? 'heading' : 'text';
    const previous=output.at(-1);
    let continued=false;
    if (previous && kind==='text' && ['item','subitem','continuation'].includes(previous.kind)) {
      const last=items[previous.spans.at(-1)!]!, head=items[previous.spans[0]!]!;
      const em=Math.max(sizeOf(first),sizeOf(last));
      const gap=(yOf(last)-yOf(first))/em;
      const indent=(xOf(first)-xOf(head))/em;
      // 悬挂缩进常为 2~4 个字宽。换栏、表格单元格、独立项目和句尾不拼接。
      const sameLine=Math.abs(gap)<.4 && Math.abs(xOf(first)-xOf(last)-last.width)<em*1.6;
      const loneMarker=/^[•▪◆●◦‣·–—-]$/u.test(previous.text);
      continued=(sameLine || (gap>=.4 && gap<=1.75 && indent>=-.45 && indent<=4.6)) &&
        Math.abs(sizeOf(first)-sizeOf(last))<em*.26 &&
        !/[.!?。！？:：;；]$/u.test(previous.text) && !/^[•▪◆●◦‣–—]/u.test(block.text) &&
        (loneMarker || /^[\p{Ll}(\[]/u.test(block.text) || /[-/（(,，]$/u.test(previous.text) ||
          (indent>0.55 && previous.text.length>=20 && /[\p{L}]/u.test(block.text)));
      if (continued && !locked && !saved.has(id) && previous.text.length+1+block.text.length<=1600) {
        const separator=/[-/（(]$/.test(previous.text) || /[\p{Script=Han}\p{Script=Katakana}\p{Script=Hiragana}]$/u.test(previous.text) ? '' : ' ';
        previous.text+=separator+block.text;
        previous.spans.push(...block.spans);
        previous.id=page+'-'+start+'~'+i;
        continue;
      }
    }
    start=i; locked=saved.has(id);
    output.push({...block,id,kind:continued?'continuation':kind});
  }
  return output;
}

// 只处理显示副本。数字范围、型号连字符和负数不应成为新的列表项。
export function structure(text:string,kind:ReadingBlock['kind']){
  const value=(kind==='item' ? text.replace(mainMark,'') : kind==='subitem' ? text.replace(subMark,'') : text).trim();
  const parts=kind==='item' ? value.split(/(?:(?<!\d)\s+[–—]\s+|\n\s*[-•▪]\s+)/u) : [value];
  const list=parts.length>1 && parts[0]!.length<=72 && !/\d$/.test(parts[0]!.trimEnd());
  return {lead:list?parts[0]!:value,sub:list?parts.slice(1):[]};
}
