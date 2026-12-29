export interface PdfRun {
  str: string;
  transform: number[];
  height: number;
  width: number;
  hasEOL: boolean;
}
export interface Paragraph { text: string; spans: number[]; top: number }

// 保留 PDF.js 的阅读顺序与文字层索引。行距、缩进或明显字号变化断段；不把一行内相邻的字形切成词。
export function extractParagraphs(items: PdfRun[], pageHeight: number): Paragraph[] {
  const output: Paragraph[] = [];
  let text = '', spans: number[] = [], top = 0;
  let previous: { x: number; y: number; right: number; size: number; eol: boolean } | undefined;
  let left = 0;
  function flush() {
    if (text.trim()) output.push({ text: text.trim(), spans, top });
    text = ''; spans = [];
  }
  for (const [index, item] of items.entries()) {
    const raw = item.str.replace(/\s+/g, ' ');
    if (!raw.trim()) {
      if (text && raw) text += ' ';
      if (item.hasEOL && previous) previous.eol = true;
      continue;
    }
    const x = item.transform[4] ?? 0, y = item.transform[5] ?? 0;
    const size = Math.max(1, Math.abs(item.height || item.transform[3] || 10));
    let separator = '';
    if (previous) {
      const gap = previous.y - y;
      const newline = previous.eol || Math.abs(gap) > .55 * Math.max(size, previous.size);
      const paragraph = newline && (gap > 1.56 * Math.max(size,previous.size) || gap < -size
        || Math.abs(left - x) > size * 2.2 || Math.abs(size - previous.size) > .25 * size
        || /^[•▪◆]|^\d+[.)、]\s/.test(raw) || /[.!?。！？][”’"']?$/.test(text.trimEnd()));
      if (paragraph || text.length + raw.length > 1600) flush();
      else if (newline && /[a-z]-$/i.test(text) && /^[a-z]/.test(raw)) text = text.slice(0,-1);
      else if ((newline || x - previous.right > .18 * size) && !/\s$/.test(text) && !/^\s/.test(raw)
        && !(/[\p{Script=Han}\p{Script=Hiragana}\p{Script=Katakana}]$/u.test(text) && /^[^\x00-\x7f]/.test(raw))) separator = ' ';
    }
    if (!text) { top = Math.max(0, Math.min(1,1 - (y + size) / Math.max(1,pageHeight))); left = x; }
    text += separator + raw;
    spans.push(index);
    previous = {x,y,right:x+item.width, size, eol:item.hasEOL};
  }
  flush();
  return output;
}

// 异常长的单个文本对象也按代码点切分，避免切坏代理对。
export function splitForTranslation(text: string): string[] {
  if (text.length <= 1600) return [text];
  const chunks: string[] = [];
  let part = '';
  for (const letter of text) {
    if (part.length + letter.length > 1600) { chunks.push(part); part = ''; }
    part += letter;
  }
  if (part) chunks.push(part);
  return chunks;
}
