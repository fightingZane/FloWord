export function wordAt(text:string, index:number) {
  if (index < 0 || index > text.length) return '';
  const segments = new Intl.Segmenter(undefined, {granularity:'word'}).segment(text);
  const current = segments.containing(index);
  if (current?.isWordLike) return current.segment;
  const before = segments.containing(index-1);
  return before?.isWordLike ? before.segment : '';
}

export function containingSentence(block:string, term:string) {
  const start = block.indexOf(term);
  if (start < 0) return term;
  for (const item of new Intl.Segmenter(undefined,{granularity:'sentence'}).segment(block)) {
    if (item.index <= start && item.index + item.segment.length >= start + term.length)
      return item.segment.trim().length <= 2000 ? item.segment.trim() : term;
  }
  return block.length <= 2000 ? block.trim() : term;
}

export function matchingParagraphs(blocks:{text:string}[], search:string) {
  const norm=(text:string)=>text.normalize('NFKC').replace(/\s+/gu,' ').toLocaleLowerCase().trim();
  const term=norm(search);
  return blocks.flatMap((block,index)=>term && norm(block.text).includes(term) ? [index] : []);
}
