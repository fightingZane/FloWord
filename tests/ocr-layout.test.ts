import { describe, expect, it } from 'vitest';
import {
  buildTranslationUnits,
  defaultCaptureDisplayMode,
  formatBilingualText,
  formatOcrBlocks,
  formatTranslationText,
  isCodeLine,
  layoutOcrLines,
  layoutOcrText,
} from '../src/core/ocr-layout';
import { splitSentences } from '../src/core/sentence';

describe('splitSentences', () => {
  it('避开缩写、文件名、版本号和提交号', () => {
    const text = 'Check e.g. Dr. Smith on MainWindow.cpp:588 and commands.json:38 in v0.10.2 (commit ecd57d2). Next, restart the worker! Did it work?';
    expect(splitSentences(text)).toEqual([
      'Check e.g. Dr. Smith on MainWindow.cpp:588 and commands.json:38 in v0.10.2 (commit ecd57d2).',
      'Next, restart the worker!',
      'Did it work?',
    ]);
  });
});

describe('ocr-layout', () => {
  it('整理被拆开的标点、软连字符和不可见排版符，同时保留段落与原文单位', () => {
    const input = 'This ﬁle is inter\u00ad\nnational , and it\u200bs name is NextTodo .\n\nPlease keep ( this ) visible !';
    const layout = layoutOcrText(input);
    expect(layout.text).toBe('This file is international, and its name is NextTodo.\n\nPlease keep (this) visible!');
    expect(layout.units.map(u => u.text)).toEqual(['This file is international, and its name is NextTodo.', 'Please keep (this) visible!']);
    expect(layout.blocks.map(b => b.text)).toEqual(layout.units.map(u => u.text));
    expect(layoutOcrText(layout.text).text).toBe(layout.text);
  });

  it('保留路径和代码内的分隔符、引号与连续空格', () => {
    const code = 'const id = "x  :  9";\n    return id;';
    const file = 'C:\\Users\\A  B\\NextTodo\\README.md';
    const uri = 'https://example.org/docs/a.b?v=2.1';
    const result = layoutOcrText([code, file, uri].join('\n'));
    expect(result.text).toBe([code, file, uri].join('\n'));
    expect(result.units.every(unit => !unit.translatable)).toBe(true);
    expect(layoutOcrText('NextTodo').text).toBe('NextTodo');
    expect(layoutOcrText('A project').text).toBe('A project');
    expect(layoutOcrText('const sum = 1;\n\treturn sum;').text).toBe('const sum = 1;\n\treturn sum;');
    expect(layoutOcrText('The ratio is 3.14 / 2.').text).toBe('The ratio is 3.14 / 2.');
  });

  it('等宽代码按字宽恢复四空格缩进，不由行高推算', () => {
    const result = layoutOcrLines([
      { text: 'const value = client.get(42);', left: 12, top: 4, width: 348, height: 18 },
      { text: 'return value + 1;', left: 60, top: 32, width: 204, height: 18 },
    ]);
    expect(result.text).toBe('const value = client.get(42);\n    return value + 1;');
  });

  it('合并中文与英文软折行，保留段落边界及缩写', () => {
    expect(layoutOcrText('识别文字\n时保留原文。\n\nCheck the UI\n, then retry.').text)
      .toBe('识别文字时保留原文。\n\nCheck the UI, then retry.');
    expect(layoutOcrText("We're testing v1.2.3 (API), e.g. web.dev.").text)
      .toBe("We're testing v1.2.3 (API), e.g. web.dev.");
  });

  it('保留聊天截图中的编号标题、圆点列表缩进、还原 + / « 误认符号并保留代码行', () => {
    const layout = layoutOcrLines([
      { text: '1. Fix first (P0)', left: 10, top: 10, width: 160, height: 22 },
      { text: '+ calstatus should not block shutdown when the worker', left: 32, top: 40, width: 380, height: 18 },
      { text: 'is already idle on exit.', left: 48, top: 62, width: 200, height: 18 },
      { text: 'MainWindow.cpp:588', left: 48, top: 88, width: 180, height: 18 },
      { text: '2. Stop commands can be blocked.', left: 10, top: 122, width: 280, height: 22 },
      { text: '«The firmware update waits for commands.json:38', left: 32, top: 152, width: 360, height: 18 },
      { text: 'before releasing the lock.', left: 48, top: 174, width: 210, height: 18 },
      { text: 'commands.json:38', left: 48, top: 200, width: 150, height: 18 },
    ]);

    expect(layout.blocks.map((b) => ({ kind: b.kind, marker: b.marker, level: b.level, translatable: b.translatable, text: b.text }))).toEqual([
      { kind: 'heading', marker: undefined, level: 0, translatable: true, text: '1. Fix first (P0)' },
      { kind: 'list', marker: '•', level: 1, translatable: true, text: 'calstatus should not block shutdown when the worker is already idle on exit.' },
      { kind: 'code', marker: undefined, level: 2, translatable: false, text: 'MainWindow.cpp:588' },
      { kind: 'heading', marker: undefined, level: 0, translatable: true, text: '2. Stop commands can be blocked.' },
      { kind: 'list', marker: '•', level: 1, translatable: true, text: 'The firmware update waits for commands.json:38 before releasing the lock.' },
      { kind: 'code', marker: undefined, level: 2, translatable: false, text: 'commands.json:38' },
    ]);
    expect(layout.text).not.toContain('+ ');
    expect(layout.text).not.toContain('«');
    expect(layout.text).toContain('1. Fix first (P0)\n  • calstatus should not block shutdown when the worker is already idle on exit.');
    expect(layout.text).toContain('MainWindow.cpp:588');
    expect(layout.text).toContain('commands.json:38');
    expect(layout.defaultMode).toBe('bilingual');
  });

  it('纯段落文章保持软换行合并，并按 2-3 句一组拆成翻译单位', () => {
    const layout = layoutOcrLines([
      { text: 'First sentence explains the setup clearly.', left: 10, top: 10, width: 380, height: 18 },
      { text: 'Second sentence adds important context.', left: 10, top: 32, width: 375, height: 18 },
      { text: 'Third sentence describes the trade-off.', left: 10, top: 54, width: 370, height: 18 },
      { text: 'Fourth sentence introduces the benchmark.', left: 10, top: 76, width: 385, height: 18 },
      { text: 'Fifth sentence summarizes the result.', left: 10, top: 98, width: 340, height: 18 },
    ]);
    expect(layout.blocks).toHaveLength(1);
    expect(layout.blocks[0]!.kind).toBe('paragraph');
    expect(layout.units).toHaveLength(2);
    expect(layout.units[0]!.text).toContain('First sentence');
    expect(layout.units[0]!.text).toContain('Third sentence');
    expect(layout.units[1]!.text).toContain('Fourth sentence');
    expect(layout.defaultMode).toBe('bilingual');
  });

  it('短句保持上下堆叠，单词短语保持查词模式', () => {
    const single = layoutOcrText('Engineers take it for granted that thermal design matters.');
    expect(single.units).toHaveLength(1);
    expect(single.defaultMode).toBe('stacked');

    const phrase = layoutOcrText('vapor chamber');
    expect(phrase.defaultMode).toBe('lookup');
    expect(defaultCaptureDisplayMode(phrase.blocks, phrase.units)).toBe('lookup');
  });

  it('支持复制原文、复制译文与复制对照，并保留代码行不翻译', () => {
    const layout = layoutOcrText('1. Overview\n  - First point.\n  build.ps1');
    const units = buildTranslationUnits(layout.blocks);
    const translations: Record<string, string> = {
      [units[0]!.id]: '1. 概览',
      [units[1]!.id]: '第一点。',
    };
    expect(formatOcrBlocks(layout.blocks)).toBe('1. Overview\n  • First point.\n  build.ps1');
    expect(formatTranslationText(units, translations)).toBe('1. 概览\n  • 第一点。\n  build.ps1');
    expect(formatBilingualText(units, translations)).toBe('1. Overview\n1. 概览\n\n  • First point.\n  第一点。\n\n  build.ps1');
    expect(isCodeLine('build.ps1')).toBe(true);
    expect(isCodeLine('Check MainWindow.cpp:588 before shipping.')).toBe(false);
  });
});
