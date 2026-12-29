import { expect, it } from 'vitest';
import { extractParagraphs, splitForTranslation } from '../desktop/renderer/pdf-paragraphs';
const run = (str:string,x:number,y:number,height=10,hasEOL=false) => ({ str, transform:[1,0,0,1,x,y],height,width:12,hasEOL });

it('英文软换行合成段落，标题与下一段各自保留文字层位置',()=>{
  const items=[run('Notes',24,300,18,true),run('',24,285,10,true),run('A short',24,270,10,true),run('para-',24,258,10,true),run('graph.',24,247,10,true),run('Next',24,219)];
  const blocks=extractParagraphs(items,320);
  expect(blocks.map(b=>b.text)).toEqual(['Notes','A short paragraph.','Next']);
  expect(blocks[1]!.spans).toEqual([2,3,4]);
});

it('连续汉字不加空格，原文件中的非文本图形没有伪造译文',()=>{
  expect(extractParagraphs([run('语',24,90),run('境',36,90)],100)[0]?.text).toBe('语境');
  expect(extractParagraphs([],100)).toEqual([]);
});
it('分割长段保留所有字符，分段长度可交给引擎',()=>{
  const long='例'.repeat(1599)+'🎧'+'词'.repeat(1730);
  const parts=splitForTranslation(long);
  expect(parts.join('')).toBe(long);
  expect(parts.every(s=>s.length<=1600&&!/[\ud800-\udbff]$/.test(s))).toBe(true);
});
