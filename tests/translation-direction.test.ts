import { describe, expect, it, vi } from 'vitest';
import { LANGUAGES } from '../src/core/languages';
import { isLearningDirection, isTextLanguage, translationPrompt, validTargetText, type TextLanguage } from '../src/core/translation-direction';
import { parseCloudOutput, requestCloud } from '../src/services/cloud';
import { splitTranslation, translationText, validTranslationInput } from '../src/services/translation';
import { DEFAULT_PROVIDER } from '../src/storage/provider';

const labels: Record<TextLanguage, [string, string]> = {
  'zh-CN': ['Simplified Chinese','学习'], 'zh-TW': ['Traditional Chinese','學習'],
  en:['English','study'], fr:['French','apprendre'], de:['German','lernen'], es:['Spanish','aprender'],
  ru:['Russian','учиться'], ja:['Japanese','勉強する'], ko:['Korean','배우다'],
};
const codes:TextLanguage[] = ['zh-CN','zh-TW',...LANGUAGES.map(l=>l.code)];
const envelope = (translation: string) => ({choices:[{message:{content:JSON.stringify({translation})}}]});

describe('独立翻译方向', () => {
  for (const source of codes) for (const target of codes) if (source!==target) {
    it(source+' → '+target+' 的指令与输出结构', () => {
      const text = labels[target][1];
      expect(translationPrompt({source,target})).toContain('from '+labels[source][0]+' into '+labels[target][0]+'.');
      expect(parseCloudOutput(envelope(text),labels[source][1],'translate',source,target)).toEqual({translation:text});
      expect(validTargetText('<b>'+text+'</b>',target)).toBe(false);
      expect(validTargetText('2026',target)).toBe(false);
      expect(isLearningDirection({source,target})).toBe(!source.startsWith('zh') && target.startsWith('zh'));
    });
  }

  it('不把中文输入判成英文查词，不忽略输出语种',async()=>{
    const fetcher = vi.fn().mockResolvedValue({ok:true,json:async()=>envelope('Bonjour')});
    const data=await requestCloud({...DEFAULT_PROVIDER,mode:'cloud',model:'test',apiKey:'fixture-only'},'你好',[],'translate',fetcher,undefined,undefined,{source:'zh-CN',target:'fr'});
    expect(data.translation).toBe('Bonjour');
    const body=JSON.parse(fetcher.mock.calls[0]![1].body);
    expect(body.messages[0].content).toContain('Simplified Chinese into French');
    expect(JSON.parse(body.messages[1].content)).toEqual({current:'你好',nearby:[]});
    expect(()=>parseCloudOutput(envelope('Hello'),'你好','translate','zh-CN','ru')).toThrow();
    expect(()=>parseCloudOutput(envelope('Hello'),'hello','translate')).toThrow();
    expect(isTextLanguage('auto')).toBe(false);
    expect(isTextLanguage('__proto__')).toBe(false);
  });

  it('参考机译可分割无空格的中文且不拆开代理对',()=>{
    const input='你好𠀀'.repeat(75);
    const pieces = splitTranslation(input,'zh-CN');
    expect(pieces.length).toBeGreaterThan(1);
    expect(pieces.every(validTranslationInput)).toBe(true);
    expect(pieces.join('')).toBe(input);
    expect(translationText({responseStatus:200,responseData:{translatedText:'Hello'}},'你好','zh-CN','en')).toBe('Hello');
  });
});
