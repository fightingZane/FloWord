import { cropQuizSentence, occurrenceRange, quizRange, type QuizContext, type ReviewQuiz } from '../../src/core/review-quiz';
import type { WordbookEntry } from '../../src/core/types';

type Target = Pick<WordbookEntry, 'kind' | 'text' | 'language' | 'lemma'>;
type Span = { start: number; end: number };

function match(text: string, target: Target) {
  return quizRange(text, target.text, target.language)
    ?? (target.lemma && target.lemma !== target.text ? quizRange(text, target.lemma, target.language) : null);
}

// 保留原句中实际出现的词形。仅有词条本身、无关子串或缺少目标词的文本不能用作填空题。
export function exampleFor(target: Target, raw: string, wordStart?: number) {
  if (target.kind === 'sentence' || !target.text || !raw || raw.length > 2000) return;
  const first = occurrenceRange(raw, target.text, target.language, wordStart)
    ?? (target.lemma ? occurrenceRange(raw, target.lemma, target.language, wordStart) : null);
  if (!first) return;
  const { sentence, range } = cropQuizSentence(raw, first);
  if (!range) return;
  // quizRange 优先完全匹配。在命中点两边继续找，避免漏掉位于原形前面的复数或过去式。
  const ranges: Span[] = [];
  const pending: Span[] = [{ start: 0, end: sentence.length }];
  while (pending.length) {
    const segment = pending.pop()!;
    const hit = match(sentence.slice(segment.start, segment.end), target);
    if (!hit || hit.end <= hit.start) continue;
    const start = segment.start + hit.start;
    const end = segment.start + hit.end;
    ranges.push({ start, end });
    if (end < segment.end) pending.push({ start: end, end: segment.end });
    if (start > segment.start) pending.push({ start: segment.start, end: start });
  }
  let cursor = 0;
  let masked = '';
  const answers = new Set<string>();
  for (const { start, end } of ranges.sort((a, b) => a.start - b.start)) {
    masked += sentence.slice(cursor, start) + '____';
    answers.add(sentence.slice(start, end));
    cursor = end;
  }
  masked += sentence.slice(cursor);
  if (!ranges.length || !/[\p{L}\p{N}]/u.test(masked)) return;
  return { sentence, ranges: wordStart === undefined ? ranges : [range], masked, answer: sentence.slice(range.start, range.end), answers: [...answers], originalRange: first };
}

export interface StudyExample extends NonNullable<ReturnType<typeof exampleFor>> {
  id?: string;
  occurrenceId?: string;
  title: string;
  meaning: string;
  translation: string;
}

// 按本次题目的来源轮转。真出处优先，没有合适来源时才用本机收藏的同语种整句。
export function studyExamples(target: Target, contexts: QuizContext[], selectedId?: string, sentences: WordbookEntry[] = []): StudyExample[] {
  if (target.kind === 'sentence') return [];
  const selected = selectedId ? contexts.findIndex(item => item.id === selectedId) : -1;
  const rows = selected > 0 ? [...contexts.slice(selected), ...contexts.slice(0, selected)] : contexts;
  const examples: StudyExample[] = [];
  const seen = new Set<string>();
  function append(row: QuizContext, linked: boolean) {
    const key = JSON.stringify([row.capture.sentence.trim().replace(/\s+/g, ' ').toLowerCase(), row.capture.wordStart]);
    if (seen.has(key)) return;
    seen.add(key);
    const detail = exampleFor(target, row.capture.sentence, row.capture.wordStart);
    if (!detail) return;
    const capture = row.capture;
    examples.push({
      ...detail, id: row.id, occurrenceId: linked ? row.id : undefined, title: capture.title || capture.source?.desktop?.process || '收藏原句',
      meaning: row.translation?.trim() ?? '', translation: capture.translation?.trim() ?? '',
    });
  }
  for (const row of rows) {
    append(row, true);
    if (examples.length === 8) break;
  }
  if (examples.length) return examples;
  for (const entry of sentences) {
    if (entry.kind !== 'sentence' || (entry.language || 'en') !== (target.language || 'en')) continue;
    append({ id: entry.id, capture: { sentence: entry.text, title: '单词本中的整句', translation: entry.translation } }, false);
    if (examples.length === 8) break;
  }
  return examples;
}

// 自动匹配的整句只提供语境。没有本句释义就不出释义题，填空选项必须与句中词形一致。
export function sentenceQuiz(quiz: ReviewQuiz | undefined, example?: StudyExample): ReviewQuiz | undefined {
  if (!quiz || !example) return quiz?.type === 'cloze' ? undefined : quiz;
  if (!example.occurrenceId || quiz.contextId !== example.occurrenceId) return;
  if (quiz.type === 'meaning') return example.meaning ? quiz : undefined;
  if (quiz.type !== 'cloze' || quiz.correctIndex === null) return;
  const key = (value: string) => value.normalize('NFKC').trim().toLowerCase().replace(/\s+/g, ' ');
  if (new Set(example.answers.map(key)).size !== 1) return;
  const options = quiz.options.map((value, i) => i === quiz.correctIndex ? example.answer : value);
  if (new Set(options.map(key)).size !== options.length) return;
  return { ...quiz, options, answer: example.answer };
}

// 空词本只在用户选择自由练习后展示示例。没有存储写入，也没有伪造的浏览记录。
export function starterCards() {
  const samples = [
    ['bank', '河岸', 'We sat on the river bank and watched the boats.', '我们坐在河岸上看船。', '银行', '窗台', '路口'],
    ['pick up', '顺路取回', 'Could you pick up my parcel on your way home?', '你回家时能顺路帮我取个包裹吗？', '推迟', '归还', '写下'],
    ['resilient', '有韧性的', 'Our team stayed resilient after the setback.', '遭遇挫折后，我们的团队依然坚韧。', '谨慎的', '好奇的', '安静的'],
  ] as const;
  return samples.map(([text, meaning, sentence, translation, ...others], i) => {
    const id = 'sample-' + i;
    const entry = { id, text, kind: text.includes(' ') ? 'phrase' as const : 'word' as const, language: 'en' as const, translation: meaning };
    const example = studyExamples(entry, [{ id, translation: meaning, capture: { sentence, translation, title: 'FloWord 示例' } }])[0]!;
    const options: string[] = [...others];
    const correctIndex = [1, 3, 0][i]!;
    options.splice(correctIndex, 0, meaning);
    const quiz = { type: 'meaning', answer: meaning, correctIndex, options, contextId: id };
    return { entry, contexts: [], examples: [{ ...example, occurrenceId: undefined }], quiz, demo: true };
  });
}
