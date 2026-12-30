import { expect, it } from 'vitest';
import { readingBlocks, structure } from '../desktop/renderer/pdf-reading';
import { rectangle } from '../desktop/renderer/pdf-region';

const line=(str:string,x:number,y:number,height=10)=>({str,transform:[height,0,0,height,x,y],height,width:110,hasEOL:true});
const source=[
  line('Features',20,260,16),
  line('• Low-power operation – Sleep and Stop – VBAT supply for backup',20,230),
  line('registers + optional 4 KB RAM',49,218),
  line('• Debug mode – Serial wire debug and JTAG',20,197),
  line('interfaces – Embedded Trace',49,185),
  line('• DMA: 16 streams',20,164)
];

it('双栏规格的悬挂缩进归回列表项，合并后仍能命中原页所有文字层',()=>{
  const blocks=readingBlocks(source,300,1,new Set());
  expect(blocks.map(b=>b.kind)).toEqual(['heading','item','item','item']);
  expect(blocks[1]?.text).toContain('backup registers');
  expect(blocks[2]?.text).toContain('JTAG interfaces');
  expect(blocks[2]?.spans).toEqual([3,4]);
  expect(blocks[3]?.id).toBe('1-5');
  expect(structure(blocks[2]!.text,'item')).toEqual({lead:'Debug mode',sub:['Serial wire debug and JTAG interfaces','Embedded Trace']});
});
it('翻译过的旧段落保持边界，其他翻译段和新缓存不串行',()=>{
  const old=readingBlocks(source,300,3,new Set(['3-1','3-2','3-5']));
  expect(old.map(b=>b.id)).toEqual(['3-0','3-1','3-2','3-3~4','3-5']);
  const again=readingBlocks(source,300,3,new Set(old.map(b=>b.id)));
  expect(again).toEqual(old);
  expect(readingBlocks(source,300,4,new Set(['3-1'])).map(b=>b.id)).toEqual(['4-0','4-1~2','4-3~4','4-5']);
});
it('保留换栏、独立条目、技术连字符和数值范围',()=>{
  const rows=readingBlocks([line('• Timers',20,100),line('other column',230,88),line('• ADC 12-',20,80),
    line('bit',46,68),line('• Supply: 3 – 5 V',20,50),line('other section',46,18)],120,1,new Set());
  expect(rows.map(row=>row.text)).toEqual(['• Timers','other column','• ADC 12-bit','• Supply: 3 – 5 V','other section']);
  expect(structure('• Supply: 3 – 5 V','item').sub).toEqual([]);
});
it('向四个方向框选使用相同的原页坐标',()=>{
  for(const x of [4,40]) for(const y of [8,30])
    expect(rectangle({x,y},{x:44-x,y:38-y})).toEqual({x:4,y:8,width:36,height:22});
});
