import { afterEach, beforeEach, expect, it, vi } from 'vitest';
import { IDBFactory, IDBKeyRange } from 'fake-indexeddb';
import { containingSentence, matchingParagraphs, wordAt } from '../desktop/renderer/pdf-study';
import { forgetPdf, identifyPdf, loadPdf, savePdfProgress } from '../desktop/renderer/pdf-memory';
import { validateProvider, DEFAULT_PROVIDER } from '../src/storage/provider';
import { scheduleReview } from '../src/core/review-schedule';

let db: typeof import('../src/storage/archive');
beforeEach(async()=>{
  vi.resetModules();
  vi.stubGlobal('indexedDB', new IDBFactory());
  vi.stubGlobal('IDBKeyRange', IDBKeyRange);
  db=await import('../src/storage/archive');
});
afterEach(()=>vi.unstubAllGlobals());

const save = (text:string) => db.saveCanonical({text,kind:'word',language:'en',translation:'例词',contexts:[]});

it('评分使用 FSRS，撤销恢复原始排期与当日计数且只能撤销一次',async()=>{
  const first=await save('light');
  const planned=scheduleReview(undefined,'good',Date.now());
  const record=await db.changeDesktopReview(first.id,'good',first.updatedAt);
  expect(record.review?.fsrs).toEqual(planned.fsrs);
  expect((await db.studyActivity()).days.at(-1)?.reviews).toBe(1);
  await db.undoDesktopReview(first.id,record.version);
  const restored=await db.entryById(first.id);
  expect(restored?.review).toEqual(first.review);
  expect(restored?.status).toEqual(first.status);
  expect((await db.studyActivity()).days.at(-1)).toMatchObject({reviews:0,saves:1});
  await expect(db.undoDesktopReview(first.id,record.version)).rejects.toThrow();
});

it('掌握撤销不产生评分，有新编辑时不会覆盖',async()=>{
  const a=await save('bank');
  const changed=await db.changeDesktopReview(a.id,'mastered',a.updatedAt);
  expect((await db.reviewDueCount()).count).toBe(0);
  const version=await db.undoDesktopReview(a.id,changed.version);
  expect((await db.reviewDueCount()).count).toBe(1);
  const next=await db.changeDesktopReview(a.id,'hard',version);
  await db.batchEntries([a.id],{tags:['后来改过']});
  await expect(db.undoDesktopReview(a.id,next.version)).rejects.toThrow();
  expect((await db.entryById(a.id))?.tags).toEqual(['后来改过']);
});

it('PDF 译文按内容和语言隔离，未选择记住或已经清除的文件不会被迟到的写入重建',async()=>{
  const id=await identifyPdf(new Uint8Array([1,2,3]).buffer);
  const other=await identifyPdf(new Uint8Array([1,2,4]).buffer);
  const file={id,page:7,source:'en',target:'zh-CN'};
  const row={id,direction:'en→zh-CN',block:'7-1',text:'示例'};
  await savePdfProgress(file,[row]);
  expect((await loadPdf(id)).file).toBeUndefined();
  await savePdfProgress(file,[row,{...row,direction:'en→fr',text:'exemple'}],true);
  await savePdfProgress({...file,id:other},[{...row,id:other}],true);
  await savePdfProgress({...file,page:12},[]);
  expect((await loadPdf(id)).file?.page).toBe(12);
  expect((await loadPdf(id)).answers).toHaveLength(2);
  await forgetPdf(id);
  await savePdfProgress(file,[row]);
  expect((await loadPdf(id)).answers).toHaveLength(0);
  expect((await loadPdf(other)).answers).toHaveLength(1);
  await forgetPdf();
  expect((await loadPdf(other)).file).toBeUndefined();
});

it('PDF 选词、原句定位与跨行搜索',()=>{
  expect(wordAt('This bag is light.',14)).toBe('light');
  expect(containingSentence('The sky is blue. This bag is light.', 'light')).toBe('This bag is light.');
  expect(matchingParagraphs([{text:'First\n page'}, {text:'second'}],'FIRST page')).toEqual([0]);
  expect(wordAt('L’été à Paris', 2)).toContain('été');
});

it('只给桌面配置开放固定的本机 Ollama 聊天地址，不接收密钥和其他路径',()=>{
  const config={...DEFAULT_PROVIDER,mode:'cloud' as const,protocol:'chat-completions' as const,model:'local',
    endpoint:'http://127.0.0.1:11434/v1/chat/completions',apiKey:'ollama'};
  expect(validateProvider(config,true).model).toBe('local');
  expect(()=>validateProvider(config)).toThrow();
  expect(()=>validateProvider({...config,endpoint:config.endpoint+'?q=1'},true)).toThrow();
  expect(()=>validateProvider({...config,apiKey:'placeholder'},true)).toThrow();
});

it('词本按筛选分页读取，跨过 100 条时保留顺序和唯一性',async()=>{
  for(let n=0;n<101;n++)await save('river'+n);
  await save('unrelated');
  const page=(offset:number)=> db.queryEntries({search:'river',limit:100,offset,sort:'alphabet'});
  const a=await page(0),b=await page(100);
  expect([a.total,a.entries.length,b.entries.length]).toEqual([101,100,1]);
  expect(new Set([...a.entries,...b.entries].map(item=>item.id)).size).toBe(101);
});
