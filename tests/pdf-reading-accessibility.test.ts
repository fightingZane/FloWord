import { createElement } from 'react';
import { renderToStaticMarkup } from 'react-dom/server';
import { expect, it } from 'vitest';
import { ReadingRows } from '../desktop/renderer/PdfReading';

const original = 'A small portable radio.';
const translated = '一台便携式小收音机。';
function render(ready: boolean) {
  return renderToStaticMarkup(createElement(ReadingRows, {
    blocks: [{ id:'p', text:original, kind:'text', spans:[0], top:0 }],
    answers: ready ? new Map([['p',{text:translated}]]) : new Map(),
    focus:0, active:'', busy:false, same:false, onPick:()=>{}, onAsk:()=>{}, onHover:()=>{},
    appearance:{size:16,compact:false,parallel:true},
  }));
}

it('待译段保留正文作为按钮名称，说明只读段号与操作', () => {
  const html = render(false);
  expect(html).toContain('aria-description="第 1 段 · 点击翻译这段"');
  expect(html).not.toMatch(/class="np-paragraph"[^>]*aria-label=/);
  expect(html.split(original)).toHaveLength(2);
});

it('对照模式下原文与译文各出现一次，保留定位提示', () => {
  const html = render(true);
  expect(html).toContain('aria-description="第 1 段 · 定位原文"');
  expect(html.split(original)).toHaveLength(2);
  expect(html.split(translated)).toHaveLength(2);
});
