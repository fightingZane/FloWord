import { expect, it } from 'vitest';
import { exampleFor, studyExamples, sentenceQuiz, starterCards } from '../desktop/renderer/native-sentences';
import type { QuizContext, ReviewQuiz } from '../src/core/review-quiz';
import type { WordbookEntry } from '../src/core/types';

const word: WordbookEntry = {
  id: 'word:bank', language: 'en', kind: 'word', text: 'bank', translation: '银行；河岸',
  partOfSpeech: '名词', examTags: [], tags: [], createdAt: 1, updatedAt: 1, contexts: [],
};

const contexts: QuizContext[] = [
  { id: 'a', capture: { sentence: 'The bank closes at five.', translation: '银行五点关门。' }, translation: '银行' },
  { id: 'b', capture: { sentence: 'The pilot began to bank.' }, translation: '倾斜' },
  { id: 'c', capture: { sentence: 'They sat on the river bank.', translation: '他们坐在河岸上。' }, translation: '河岸' },
];

it('优先显示本次出题的真实原句和这一次的词义，不串用其他出处', () => {
  const examples = studyExamples(word, contexts, 'c');
  expect(examples[0]).toMatchObject({ id: 'c', sentence: 'They sat on the river bank.', meaning: '河岸', translation: '他们坐在河岸上。' });
  expect(examples.map(example => example.id)).toEqual(['c', 'a', 'b']);
  expect(contexts[0]!.id).toBe('a');
});

it('保留原句词形，填空把同词重复出现的位置一起遮住', () => {
  const example = exampleFor({ ...word, text: 'rookie' }, 'The rookies helped other rookies.');
  expect(example?.answer).toBe('rookies');
  expect(example?.masked).toBe('The ____ helped other ____.');
  expect(example?.ranges.map(range => example.sentence.slice(range.start, range.end))).toEqual(['rookies', 'rookies']);
});

it('只有单词、无关子串、空句子和整句卡均不冒充目标词语境', () => {
  for (const input of [' bank! ', 'bank', '', 'He filed for bankruptcy.'])
    expect(exampleFor(word, input)).toBeUndefined();
  expect(exampleFor({ ...word, text: 'art' }, 'We started early.')).toBeUndefined();
  expect(exampleFor({ ...word, kind: 'sentence' }, 'They sat on the bank.')).toBeUndefined();
});

it('无直接出处时只补同语言的整句收藏，去重且不把整句译文当作词义', () => {
  const sentence = { ...word, id: 'sentence:1', kind: 'sentence' as const, text: 'The bank closes at five.', translation: '银行五点关门。' };
  const examples = studyExamples(word, [], undefined, [sentence, sentence, { ...sentence, language: 'fr', text: 'My bank opens late.' }, word]);
  expect(examples).toHaveLength(1);
  expect(examples[0]).toMatchObject({ title: '单词本中的整句', translation: '银行五点关门。', meaning: '' });
  expect(studyExamples(word, contexts, 'b', [sentence])).toHaveLength(3);
});

it('同句混合单复数时不漏掉先出现的复数，不把原词放在提示里', () => {
  const example = exampleFor({ ...word, text: 'rookie' }, 'Two rookies helped a rookie today.');
  expect(example?.masked).toBe('Two ____ helped a ____ today.');
  expect(example?.answers).toEqual(['rookies', 'rookie']);
});
it('空词本的示例可回想、听写和选择，示例不能被当成真实出处', () => {
  const rows = starterCards();
  expect(rows).toHaveLength(3);
  for (const row of rows) {
    expect(row.demo).toBe(true);
    expect(row.contexts).toEqual([]);
    expect(row.examples[0]?.occurrenceId).toBeUndefined();
    expect(row.quiz.options[row.quiz.correctIndex]).toEqual(row.quiz.answer);
    expect(row.examples[0]?.masked).toContain('____');
    expect(row.examples[0]?.masked).not.toContain(row.entry.text);
  }
});

it('选择题不能用通用释义给自动找到的整句判分', () => {
  const generic: ReviewQuiz = { type: 'meaning', sentence: '', options: ['银行', '机场', '港口', '车站'], correctIndex: 0, range: null, hint: '', answer: '银行' };
  const example = studyExamples(word, [], undefined, [{ ...word, kind: 'sentence', text: 'We sat on the river bank.', translation: '我们坐在河岸上。' }]);
  expect(sentenceQuiz(generic, example[0])).toBeUndefined();
  expect(sentenceQuiz(generic, undefined)).toBe(generic);
  expect(sentenceQuiz({ ...generic, contextId: 'a' }, studyExamples(word, contexts, 'a')[0])?.answer).toBe('银行');
  expect(sentenceQuiz({ ...generic, contextId: 'b' }, studyExamples(word, contexts, 'a')[0])).toBeUndefined();
});

it('原句四选一保留真实屈折词形，多种词形或选项冲突时只供手填', () => {
  const quiz: ReviewQuiz = { type: 'cloze', contextId: 'a', options: ['rookie', 'rock', 'bank', 'cook'], correctIndex: 0, sentence: '', range: null, hint: '', answer: 'rookie' };
  const card = (sentence: string) => studyExamples({ ...word, text: 'rookie' }, [{ ...contexts[0]!, capture: { sentence } }], 'a')[0];
  const example = card('The rookies went home.');
  expect(sentenceQuiz(quiz, example)).toMatchObject({ answer: 'rookies', options: ['rookies', 'rock', 'bank', 'cook'] });
  expect(quiz.options[0]).toBe('rookie');
  expect(sentenceQuiz(quiz, card('The rookies helped a rookie.'))).toBeUndefined();
  expect(sentenceQuiz({ ...quiz, options: ['rookie', 'Rookies', 'bank', 'cook'] }, example)).toBeUndefined();
});

it('短语可跨空格匹配，非英文不截断，长句截取仍在正确位置遮词', () => {
  expect(exampleFor({ ...word, text: 'carry out' }, 'We carry   out the plan.')?.masked).toBe('We ____ the plan.');
  expect(exampleFor({ ...word, language: 'fr', text: 'bibliothèque' }, 'À la bibliothèque ce soir.')?.masked).toBe('À la ____ ce soir.');
  expect(exampleFor({ ...word, language: 'ja', text: '勉強' }, '毎日勉強します。')?.masked).toBe('毎日____します。');
  const long = exampleFor(word, 'word '.repeat(50) + 'bank today.');
  expect(long?.masked).toContain('____ today.');
  expect(long?.sentence.startsWith('…')).toBe(true);
});
