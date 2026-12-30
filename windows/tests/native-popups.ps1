# 实际操作 WinUI 控件，并从独立学习引擎读回词条。全程不模拟键鼠，不接触用户资料。
param(
  [string]$Exe = '',
  [string]$Out = 'test-results/native/popups',
  [switch]$WordContext,
  [switch]$LocalSpeech,
  [switch]$Translation,
  [switch]$CaptionStudy,
  [switch]$PdfOnly,
  [switch]$Fast,
  [switch]$Reading,
  [switch]$Switching,
  [switch]$Recovery,
  [switch]$ExcerptSafety,
  [int]$Cycles = 1
)
$ErrorActionPreference = 'Stop'
if (-not $Exe) {
  $debugExe = Join-Path $PSScriptRoot '..\FlowWord\bin\x64\Debug\net10.0-windows10.0.19041.0\win-x64\FlowWord.exe'
  $pubExe = Join-Path $PSScriptRoot '..\publish\FlowWord.exe'
  $Exe = if (Test-Path $debugExe) { (Resolve-Path $debugExe).Path } else { (Resolve-Path $pubExe).Path }
}
$Out = [IO.Path]::GetFullPath($Out)
$Data = Join-Path ([IO.Path]::GetTempPath()) ("flowword-ux-" + [Guid]::NewGuid().ToString('N').Substring(0, 8))
$SignalName = "FlowWord.Native.Ux." + [Guid]::NewGuid().ToString('N')

. (Join-Path $PSScriptRoot 'native-ui-helpers.ps1')

New-Item -ItemType Directory -Force $Out, $Data | Out-Null
[IO.File]::WriteAllText((Join-Path $Data 'settings.json'), '{"native.onboarded":true,"native.theme":"dark","flowword.onlineTranslation.v1":false}', [Text.UTF8Encoding]::new($false))
$env:FLOWWORD_NATIVE_DATA = $Data
$env:FLOWWORD_NATIVE_TEST = '1'
$env:FLOWWORD_NATIVE_SYNTHETIC_INPUT = '1'
$env:FLOWWORD_NATIVE_NO_ACTIVATE = '1'
$env:FLOWWORD_NATIVE_TEST_SIGNAL = $SignalName
if ($LocalSpeech -or $WordContext -or $Translation -or $CaptionStudy -or $PdfOnly) { $env:FLOWWORD_NATIVE_TEST_HOTKEYS='isolated' }


function Require($condition, $message) { if (!$condition) {throw $message} }
function Get-PopupState([string]$window='capture') {
  $result = Invoke-UxCommand @{type='popup-check';window=$window}
  if (!$result.ok) { throw "$window $($result.error) ($((Get-PSCallStack | Select-Object -First 4 -ExpandProperty ScriptLineNumber) -join '/'))" }
  return $result
}
function Wait-Popup([string]$window, [scriptblock]$test, [int]$seconds=18) {
  $limit = (Get-Date).AddSeconds($seconds)
  do {
    $result = Get-PopupState $window
    if (& $test $result) { return $result }
    Start-Sleep -Milliseconds 100
  } while ((Get-Date) -lt $limit)
  $result | ConvertTo-Json -Depth 12 | Set-Content -LiteralPath (Join-Path $Out "timeout-$window.json") -Encoding utf8
  throw "等待 $window 失败，请查看隔离测试状态"
}
function Set-PopupChoice([string]$window,[string]$field,[string]$code) {
  $original=Get-PopupState $window
  if ($original.$field -eq $code) {return $original}
  $root=if ($window -eq 'video') {$video} else {$card}
  if ($field -eq 'source') {
    $langs=@{auto='自动识别';en='英语';fr='法语';de='德语';es='西班牙语';ru='俄语';ja='日语';ko='韩语'}
    Invoke-UxButton $root '原文语言'
    if($code -eq 'fr' -and $window -eq 'capture') {Save-UxShot $root 'capture-language-picker'}
    Invoke-UxButton $root ("原文选择 "+$langs[$code])
  } else {
    Invoke-UxButton $root '译文语言'
  }
  $state = Wait-Popup $window {param($s) !$s.changing -and $s.$field -eq $code}
  return $state
}
function New-TextImage($file, $text, $fontName = 'Segoe UI', $dark = $false) {
  $bmp = [Drawing.Bitmap]::new(940,114)
  $drawing = [Drawing.Graphics]::FromImage($bmp)
  $font = [Drawing.Font]::new($fontName,36,[Drawing.FontStyle]::Regular,[Drawing.GraphicsUnit]::Pixel)
  try {
    $drawing.Clear($(if($dark){[Drawing.Color]::Black}else{[Drawing.Color]::White}))
    $drawing.TextRenderingHint = [Drawing.Text.TextRenderingHint]::AntiAliasGridFit
    $drawing.DrawString($text,$font,$(if($dark){[Drawing.Brushes]::White}else{[Drawing.Brushes]::Black}),14,24)
    $bmp.Save($file,[Drawing.Imaging.ImageFormat]::Png)
  } finally { $font.Dispose();$drawing.Dispose();$bmp.Dispose() }
}
function Open-SubtitleSample($line) {
  $source = Join-Path $Data '每日听力.srt'
  [IO.File]::WriteAllLines($source,@('1','00:00:01,000 --> 00:00:05,600',$line,''),[Text.UTF8Encoding]::new($true))
  $movie = Invoke-UxCommand @{type='subtitle-action';action='load-file';path=$source;position=2.0}
  if (!$movie.ok) { throw "无法打开测试字幕 $line" }
  $card=Get-UxWindow $p 'FloWord 卡片' 5
  if ($LocalSpeech -or $WordContext -or $Translation -or $CaptionStudy -or $PdfOnly) { [void][UiShot]::Behind([IntPtr]$card.Current.NativeWindowHandle) }
  return $card
}
function Set-ReadingText($window, $value) {
  Invoke-UxButton $window '修改文字'
  $box=Find-UxElement $window '识别文字' 4
  $box.GetCurrentPattern($V).SetValue($value)
  Invoke-UxButton $window '更新并翻译'
  return Wait-Popup 'capture' {param($s) $s.ready -and !$s.translating -and ($s.translation -or $s.error)}
}
function Check-Reading($window) {
  # 单条项目符号也走结构化排版。大号主译文和段内译文只显示一个。
  $line='- Careful reading helps us remember.'
  $single=Set-ReadingText $window $line
  $textBlocks=$window.FindAll($T::Descendants, (New-Object $C($A::NameProperty, $single.translation)))
  Add-UxCheck '单条列表项的译文只显示一遍' ($single.text.Contains('Careful reading') -and $single.translation -and $textBlocks.Count -eq 1) "译文控件 $($textBlocks.Count) 个"
  Save-UxShot $window 'one-list-item'
  $changed=Set-PopupChoice 'capture' 'source' 'en'
  $changed=Wait-Popup 'capture' {param($s) $s.ready -and !$s.translating}
  Add-UxCheck '切换源语言后保留手动校正的原文' ($changed.text -ceq $single.text -and $changed.source -eq 'en') $changed.text
  $longLine='The first part begins here. '+('reading in context ' * 334)+'The last part ends here.'
  $long=Set-ReadingText $window $longLine
  Add-UxCheck '长文修改保留末尾内容' ($long.text.EndsWith('The last part ends here.') -and $long.text.Length -gt 6000) "$($long.text.Length) 字符"
  if ($long.text.Length -le 6000) {return}
  Invoke-UxButton $window '问 AI'
  $front=Get-PopupState 'capture'
  (Find-UxElement $window '向 AI 提问').GetCurrentPattern($V).SetValue('第一段的问题')
  Invoke-UxButton $window '下一段'
  $back=Get-PopupState 'capture'
  $fresh=(Find-UxElement $window '向 AI 提问').GetCurrentPattern($V).Current.Value
  Add-UxCheck '长文问答分段完整，未选中的段落不会混入本段' (($front.question.term+$back.question.term) -ceq $long.text -and !$fresh -and !$back.question.turns.Count) "$($front.question.term.Length) + $($back.question.term.Length)"
  Invoke-UxButton $window '问 AI：拆解语法'
  $done=Wait-Popup 'capture' {param($s) $s.question.turns.Count -gt 0 -and $s.question.turns[-1].status -in @('done','error')}
  Invoke-UxButton $window '上一段'
  $draft=(Find-UxElement $window '向 AI 提问').GetCurrentPattern($V).Current.Value
  Add-UxCheck '切回第一段仍能继续编辑草稿' ($draft -ceq '第一段的问题') "草稿长度 $($draft.Length)"
  Invoke-UxButton $window '下一段'
  $reviewed=Get-PopupState 'capture'
  Add-UxCheck '再次查看第二段保留本段已收到的回答' ($done.question.turns[-1].status -eq 'done' -and $reviewed.question.turns.Count -eq 1 -and $reviewed.question.turns[-1].text -ceq $done.question.turns[-1].text) "$($reviewed.question.turns.Count) 轮"
  Save-UxShot $window 'second-passage'
  Invoke-UxButton $window '返回译文'
  Invoke-UxButton $window '修改文字'
  Invoke-UxButton $window '取消'
  Invoke-UxButton $window '问 AI'
  $afterCancel=Get-PopupState 'capture'
  Add-UxCheck '取消修改原文后保留原句问答和原来所在的段落' ($afterCancel.question.term -ceq $back.question.term -and $afterCancel.question.turns.Count -eq 1) "$($afterCancel.question.turns.Count) 轮"
  Invoke-UxButton $window '返回译文'
  Invoke-UxButton $window '选段收藏'
  Invoke-UxButton $window '下一段'
  Save-UxShot $window 'save-excerpt'
  Invoke-UxButton $window '取消'
  $beforeSave=Invoke-UxCommand @{type='engine';message=@{type='FLOWWORD_BOOK_LIST'}}
  Add-UxCheck '取消选段不会擅自写入词本' ($beforeSave.entries.Count -eq 0) "$($beforeSave.entries.Count) 条"
  Invoke-UxButton $window '选段收藏'
  $firstExcerpt=(Find-UxElement $window '要收藏的原文').GetCurrentPattern($V).Current.Value
  Invoke-UxButton $window '收藏这段'
  $afterSave=Invoke-UxCommand @{type='engine';message=@{type='FLOWWORD_BOOK_LIST'}}
  $saved=$afterSave.entries[0]
  Add-UxCheck '明确选择后只收藏预览的原文段，不误存整篇译文' ($afterSave.entries.Count -eq 1 -and $saved.kind -eq 'sentence' -and $saved.text.Length -le 2000 -and $saved.text -ceq $firstExcerpt -and $saved.text.StartsWith('The first part begins here.') -and !$saved.translation) "$($saved.text.Length) 字符"
  Invoke-UxButton $window '选段收藏'
  $excerpt=Find-UxElement $window '要收藏的原文'
  $text=$excerpt.GetCurrentPattern([System.Windows.Automation.TextPattern]::Pattern)
  $selection=$text.DocumentRange.Clone()
  $start=[System.Windows.Automation.Text.TextPatternRangeEndpoint]::Start
  $end=[System.Windows.Automation.Text.TextPatternRangeEndpoint]::End
  $wanted='The first part begins here.'
  $selection.MoveEndpointByRange($end,$selection,$start)
  [void]$selection.MoveEndpointByUnit($end,[System.Windows.Automation.Text.TextUnit]::Character,$wanted.Length)
  $selection.Select()
  Start-Sleep -Milliseconds 250
  Save-UxShot $window 'save-selection'
  Invoke-UxButton $window '收藏选中内容'
  $one=Get-UxEntry $wanted
  Add-UxCheck '选中一条句子时只保存选区和对应的译文' ($one.text -ceq $wanted -and $one.kind -eq 'sentence' -and $one.translation -eq '这是一句测试译文') "$($one.text) / $($one.translation)"
}
function New-BurnedFrame($name, $line) {
  $path=Join-Path $Data $name
  $bmp=[Drawing.Bitmap]::new(1200,600)
  $g=[Drawing.Graphics]::FromImage($bmp)
  $font=[Drawing.Font]::new('Segoe UI',42,[Drawing.FontStyle]::Bold,[Drawing.GraphicsUnit]::Pixel)
  try {
    $g.Clear([Drawing.Color]::FromArgb(26,38,51))
    $g.TextRenderingHint=[Drawing.Text.TextRenderingHint]::AntiAliasGridFit
    if ($line) { $g.DrawString($line,$font,[Drawing.Brushes]::White,250,458) }
    $bmp.Save($path,[Drawing.Imaging.ImageFormat]::Png)
  } finally { $font.Dispose(); $g.Dispose(); $bmp.Dispose() }
  return $path
}
function Check-Switching($window) {
  [void](Invoke-UxCommand @{type='settings';patch=@{'flowword.language.v1'=@{enabled=@('en','ja');primary='en';detect='auto';target='zh-CN'}}})
  $mixed='The book '+('rain '*1197)+'falls. 毎日日本語を勉強します。'
  $long=Set-ReadingText $window $mixed
  Require ($long.text.Length -gt 6000) '没有得到跨语言长文'
  Invoke-UxButton $window '问 AI'
  $front=Get-PopupState 'capture'
  Invoke-UxButton $window '下一段'
  $back=Get-PopupState 'capture'
  Add-UxCheck '自动识别按当前段落选择问答语言' ($front.question.language -eq 'en' -and $back.question.language -eq 'ja' -and $back.question.term.Contains('日本語')) "$($front.question.language)/$($back.question.language)"
  [void](Invoke-UxCommand @{type='result-pin-close'})
  [void](Invoke-UxCommand @{type='settings';patch=@{'flowword.language.v1'=@{enabled=@('en');primary='en';detect='auto';target='zh-CN'}}})
  $frameOne=New-BurnedFrame 'first.png' 'The weather is nice today.'
  $frameTwo=New-BurnedFrame 'second.png' 'We are learning together.'
  $frameBlank=New-BurnedFrame 'blank.png' ''
  $first=Invoke-UxCommand @{type='subtitle-action';action='capture-frame';image=$frameOne;left=0;top=0;right=1200;bottom=600;process='first'} 45
  Require $first.ok '未得到第一句合成字幕'
  $state=Invoke-UxCommand @{type='state'}
  [IO.File]::WriteAllText((Join-Path $Out 'ocr-debug.txt'), $state.subtitle.debug, [Text.UTF8Encoding]::new($false))
  $video=Get-UxWindow $p 'FloWord 卡片' 7
  $previous=Wait-Popup 'video' {param($s) $s.ready -and !$s.translating}
  Add-UxCheck '英文画面字幕完整保留大小写和标点' ($previous.text -ceq 'The weather is nice today.') $previous.text
  $case=Invoke-UxCommand @{type='ocr-quality';bad='Use FloWord on an iPhone tOday with AI.';good='use floword on an iphone today with ai.'}
  Add-UxCheck '复核纠正普通词，不改专名和缩写' ($case.reviewedCase -ceq 'Use FloWord on an iPhone today with AI.') $case.reviewedCase
  [void](Invoke-UxCommand @{type='subtitle-action';action='append-frame';image=$frameTwo;left=0;top=0;right=1200;bottom=600} 45)
  $new=Wait-Popup 'video' {param($s) $s.ready -and !$s.translating}
  Require ($new.text -ne $previous.text -and $new.hasPicture -and $new.hasSource) '无法建立两句带原图、来源的字幕'
  Invoke-UxButton $video '问 AI'
  (Find-UxElement $video '向 AI 提问').GetCurrentPattern($V).SetValue('这是第二句的草稿')
  [void](Invoke-UxCommand @{type='subtitle-action';action='hold-reinterpretation'})
  try {
    Invoke-UxButton $video '原文语言'
    Invoke-UxButton $video '原文选择 英语'
    $working=Wait-Popup 'video' {param($s) $s.changing -and !$s.ready}
    [void](Invoke-UxCommand @{type='subtitle-action';action='previous'})
  } finally { [void](Invoke-UxCommand @{type='subtitle-action';action='release-reinterpretation'}) }
  $after=Wait-Popup 'video' {param($s) !$s.changing -and $s.ready -and !$s.translating}
  Add-UxCheck '重识别期间切回上一句，旧问题不会在新字幕自动打开' ($after.text -ceq $previous.text -and !$after.ask -and !$after.question) "$($after.text) / $($after.ask)"
  Save-UxShot $video 'previous-while-busy'
  [void](Invoke-UxCommand @{type='subtitle-action';action='capture-frame';image=$frameBlank;left=0;top=0;right=1200;bottom=600;process=''} 45)
  $blank=Get-PopupState 'video'
  Add-UxCheck '下一帧为空时不复用上一帧图片、原文或来源' (!$blank.ready -and !$blank.text -and !$blank.hasPicture -and !$blank.hasSource) "旧图 $($blank.hasPicture)，旧来源 $($blank.hasSource)"
  Invoke-UxButton $video '手动输入'
  $draft=(Find-UxElement $video '识别文字').GetCurrentPattern($V).Current.Value
  Add-UxCheck '画面没认出内容时可从空白开始输入' (!$draft) "$($draft.Length) 字符"
}
function Check-ExcerptSafety($window) {
  # 仅在本次合成资料目录收集图片，绝不启用 Anki 自动同步。
  [void](Invoke-UxCommand @{type='settings';patch=@{'native.anki'=@{enabled=$true;auto=$false}}})
  $wanted='A bank is nearby.'
  $line="- $wanted`r`n- $wanted`r`n- "+('Additional context remains private. '*60)
  $result=Set-ReadingText $window $line
  Require ($result.translation.Contains('附近有银行。') -and $result.translation.Contains('附近有河岸。')) '未能建立两处同文异译的样例'
  Invoke-UxButton $window '选段收藏'
  $box=Find-UxElement $window '要收藏的原文'
  $provider=$box.GetCurrentPattern([System.Windows.Automation.TextPattern]::Pattern)
  $document=$provider.DocumentRange
  $first=$document.FindText($wanted,$false,$false)
  $last=$document.FindText($wanted,$true,$false)
  Require ($first -and $last -and !$first.Compare($last)) '测试原文没有两处独立的相同句子'
  $last.Select()
  Start-Sleep -Milliseconds 300
  Invoke-UxButton $window '收藏选中内容'
  $one=Get-UxEntry $wanted
  Add-UxCheck '相同句子出现两次，选第二处时按所在段配译文' ($one.translation -ceq '附近有河岸。') $one.translation
  Start-Sleep -Milliseconds 800
  $files=@(Get-ChildItem -LiteralPath (Join-Path $Data 'media') -File -Filter '*.jpg' -ErrorAction SilentlyContinue)
  Add-UxCheck '选段收藏不把整张图存进 Anki 媒体目录' ($files.Count -eq 0) "$($files.Count) 张"
  [void](Invoke-UxCommand @{type='settings';patch=@{'native.anki'=@{enabled=$false;auto=$false}}})
}
function Check-Recovery($window) {
  $both=Set-ReadingText $window ("- Read a second example."+ [Environment]::NewLine +"- Take another short break.")
  Save-UxShot $window 'batch-error'
  Add-UxCheck '两段翻译均中断时保留可阅读原文和重试入口' ($both.error -and !$both.translation -and $both.text.Contains('second example') -and $both.text.Contains('short break')) $both.error
  if (!$both.error) { return }
  for ($i=1;$i -le 2;$i++) {
    $name="重试第 $i 段"
    if (!(Find-UxElement $window $name 0)) {$name='重试'}
    Invoke-UxButton $window $name
    $ready=Wait-Popup 'capture' {param($s) ([regex]::Matches([string]$s.translation,'这是一句测试译文')).Count -ge $i}
    $copies=([regex]::Matches($ready.translation,'这是一句测试译文')).Count
    Add-UxCheck "第 $i 段恢复后只补缺失译文并去掉整篇报错" (!$ready.error -and $copies -eq $i) "$copies 段，$($ready.error)"
    Save-UxShot $window "retry-$i"
    if ($i -eq 1) {
      $partial=Find-UxElement $window '收藏' 0
      if ($partial -and $partial.Current.IsEnabled) { Invoke-UxButton $window '收藏' }
      $early=Invoke-UxCommand @{type='engine';message=@{type='FLOWWORD_BOOK_LIST'}}
      Add-UxCheck '缺译时不把半份译文写成整篇答案' ($early.entries.Count -eq 0) "$($early.entries.Count) 条"
    }
  }
  if (Find-UxElement $window '收藏' 0) {Invoke-UxButton $window '收藏'}
  $complete=Invoke-UxCommand @{type='engine';message=@{type='FLOWWORD_BOOK_LIST'}}
  $count=([regex]::Matches([string]$complete.entries[0].translation,'这是一句测试译文')).Count
  Add-UxCheck '完成补译后收藏得到完整两段答案' ($complete.entries.Count -eq 1 -and $count -eq 2) "$count 段"
}
function Move-WordPointer([double]$x,[double]$y) {
  # 只给隔离实例注入窗口内的逻辑坐标，走正式命中判断和离开计时器。
  $result=Invoke-UxCommand @{type='word-pointer';window='video';x=$x;y=$y}
  Require $result.ok '词义浮层指针未接收'
}
function Check-WordContext {
  $video=Open-SubtitleSample 'deepseek harness'
  $state=Wait-Popup 'video' {param($s) $s.ready -and !$s.translating -and $s.expressions -eq 1}
  Add-UxCheck '固定字幕形成高亮词组，打开时不自动分析单词' (!$state.word -and $state.text -ceq 'deepseek harness') $state.text
  Save-UxShot $video 'word-base'
  ($video.FindAll($T::Descendants,[System.Windows.Automation.Condition]::TrueCondition)|ForEach-Object {$_.Current.Name+' '+$_.Current.ControlType.ProgrammaticName})|Set-Content -Encoding utf8 "$Out\words-ui.txt"
  $beforeWord=(Find-UxElement $video '查词 harness').Current.BoundingRectangle
  $beforeWindow=$video.Current.BoundingRectangle
  Invoke-UxButton $video '查词 harness'
  $state=Wait-Popup 'video' {param($s) $s.word.text -ceq 'harness' -and !$s.word.busy}
  $state |ConvertTo-Json -Depth 7 |Set-Content -LiteralPath "$Out\harness.json" -Encoding utf8
  Add-UxCheck '词组中可单独点后一个词，看到词典释义、本句义和语法作用' ($state.word.model -and $state.word.dictionary.Contains('马具') -and $state.word.meaning -eq '测试框架' -and $state.word.role.Contains('中心词') -and $state.word.sentence -ceq 'deepseek harness') "$($state.word.meaning) / $($state.word.role)"
  Save-UxShot $video 'harness'
  $afterWord=(Find-UxElement $video '查词 harness').Current.BoundingRectangle
  $tipBounds=$state.word.bounds; $anchor=$state.word.anchor
  Add-UxCheck '点词浮层可见，原文和卡片大小保持不动' ($tipBounds.width -gt 200 -and $tipBounds.height -gt 60 -and $anchor.width -gt 15 -and $anchor.height -gt 5 -and $beforeWord.Equals($afterWord) -and $beforeWindow.Equals($video.Current.BoundingRectangle)) "$($anchor.width) × $($anchor.height) → $($tipBounds.width) × $($tipBounds.height)"
  Move-WordPointer ($anchor.x+$anchor.width/2) ($anchor.y+$anchor.height/2)
  Start-Sleep -Milliseconds 235
  Add-UxCheck '停在所点单词仍可读释义' ((Get-PopupState 'video').word.text -eq 'harness') '单词'
  Move-WordPointer ($tipBounds.x+10) ($tipBounds.y+10)
  Start-Sleep -Milliseconds 235
  Add-UxCheck '移进释义区后仍可朗读或收藏' ((Get-PopupState 'video').word.text -eq 'harness' -and (Find-UxElement $video '收藏单词 harness' 1)) '释义区'
  Invoke-UxButton $video '展开释义'
  Add-UxCheck '可在浮层内展开词典的其他义项' ((Find-UxElement $video '收起详细释义' 2) -and (Get-PopupState 'video').word.text -eq 'harness') '展开'
  Invoke-UxButton $video '查词 deepseek'
  $state=Wait-Popup 'video' {param($s) $s.word.text -ceq 'deepseek' -and !$s.word.busy}
  Add-UxCheck '切换词组内另一个词时解释跟着变' ($state.word.role.Contains('前置修饰语') -and $state.word.offset -eq 0) "$($state.word.meaning) / $($state.word.role)"
  Invoke-UxButton $video '看整组表达'
  $expanded=Get-PopupState 'video'
  Add-UxCheck '原有整组表达展开入口保留' (!$expanded.word -and $expanded.expanded -eq 'deepseek harness') $expanded.expanded
  Invoke-UxButton $video '显示旁注'
  Invoke-UxButton $video '查词 harness'
  $again=Wait-Popup 'video' {param($s) $s.word.text -eq 'harness' -and !$s.word.busy}
  Add-UxCheck '打开旁注后也可点到组内单词，再次点击命中缓存' ($again.word.cached -and $again.word.meaning -eq '测试框架') $again.word.cached
  Invoke-UxButton $video '收藏单词 harness'
  $saved=Get-UxEntry 'harness'
  Add-UxCheck '收藏保留本句义、原句和整句译文' ($saved.translation -eq '测试框架' -and $saved.contexts[0].sentence -ceq 'deepseek harness' -and $saved.contexts[0].translation -eq 'DeepSeek 测试框架') "$($saved.translation)"
  Invoke-UxButton $video '收起单词释义'
  Add-UxCheck '关闭释义不关闭原文卡' (!(Get-PopupState 'video').word) '保留原文'
  function Press-Word($owner,$term,$n=0) {
    $links=$owner.FindAll($T::Descendants,($C::new($A::NameProperty, ("查词 "+$term))))
    if ($links.Count -le $n) {throw "没有第 $($n+1) 个词 $term。实际链接数 $($links.Count)"}
    $links[$n].GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
  }
  $video=Open-SubtitleSample 'Join us for Rubber Duck Thursdays! A lighthearted and informal stream where we work on some projects and do some live coding.'
  [void](Wait-Popup 'video' {param($s) $s.ready -and !$s.translating -and !$s.word})
  if (Find-UxElement $video '关闭旁注' 0) {Invoke-UxButton $video '关闭旁注'}
  Press-Word $video 'lighthearted'
  $single=Wait-Popup 'video' {param($s) $s.word.text -eq 'lighthearted' -and !$s.word.busy}
  Save-UxShot $video 'lighthearted'
  Add-UxCheck '原句中的单个词展示词义与修饰对象' ($single.word.meaning -eq '轻松愉快的' -and $single.word.role.Contains('stream') -and !$single.word.sentence.Contains('Thursdays')) $single.word.role
  Move-WordPointer 1 1
  [void](Wait-Popup 'video' {param($s) !$s.word} 2)
  Save-UxShot $video 'word-away'
  Add-UxCheck '指针移到空白时释义收起，原句保留' (!(Find-UxElement $video '收藏单词 lighthearted' 0) -and (Find-UxElement $video '查词 lighthearted' 1)) '无需再点'
  Press-Word $video 'lighthearted'
  [void](Wait-Popup 'video' {param($s) $s.word.text -eq 'lighthearted'})
  Press-Word $video 'lighthearted'
  Add-UxCheck '再点同一个词可手动收起' (!(Wait-Popup 'video' {param($s) !$s.word} 2).word) '触控与键盘'
  $video=Open-SubtitleSample 'I can can peaches.'
  [void](Wait-Popup 'video' {param($s) $s.ready -and !$s.translating -and !$s.word})
  Press-Word $video 'can'
  $aux=Wait-Popup 'video' {param($s) $s.word.text -eq 'can' -and !$s.word.busy}
  Invoke-UxButton $video '收藏单词 can'
  Press-Word $video 'can' 1
  $verb=Wait-Popup 'video' {param($s) $s.word.offset -eq 6 -and !$s.word.busy}
  Add-UxCheck '重复词按所点位置解释，前一个为情态动词、后一个为动词' ($aux.word.offset -eq 2 -and $aux.word.role.Contains('情态动词') -and $verb.word.meaning -eq '把水果装罐') "$($aux.word.meaning) / $($verb.word.meaning)"
  Save-UxShot $video 'two-can'
  Invoke-UxButton $video '收藏单词 can'
  $term=Get-UxEntry 'can'
  $result=Invoke-UxCommand @{type='engine';message=@{type='DESKTOP_REVIEW_CARDS';practiceId=$term.id}}
  $examples=$result.cards[0].examples
  $auxExamples=@($examples|Where-Object {$_.ranges[0].start -eq 2 -and $_.meaning -eq '能、可以'})
  $verbExamples=@($examples|Where-Object {$_.ranges[0].start -eq 6 -and $_.meaning -eq '把水果装罐'})
  Add-UxCheck '两处同形词单独收藏后复习能准确高亮并读回词义' ($auxExamples.Count -eq 1 -and $verbExamples.Count -eq 1 -and !$term.review) "$($examples.Count) 处"
  $video=Open-SubtitleSample 'A delayed answer by the river bank.'
  [void](Wait-Popup 'video' {param($s) $s.ready -and !$s.translating -and !$s.word})
  Press-Word $video 'delayed'
  [void](Wait-Popup 'video' {param($s) $s.word.busy})
  Press-Word $video 'bank'
  $picked=Wait-Popup 'video' {param($s) $s.word.text -eq 'bank' -and !$s.word.busy}
  Start-Sleep -Milliseconds 1900
  $late=Get-PopupState 'video'
  Add-UxCheck '快速切词后迟到的解释不会盖住新词' ($late.word.text -eq 'bank' -and $late.word.meaning -eq '河岸') $late.word.meaning
  Press-Word $video 'delayed'
  [void](Wait-Popup 'video' {param($s) $s.word.busy})
  Move-WordPointer -1 -1
  [void](Wait-Popup 'video' {param($s) !$s.word} 2)
  Start-Sleep -Milliseconds 1900
  Add-UxCheck '加载中移出窗口，迟到的答案不会重开浮层' (!(Get-PopupState 'video').word) '保持收起'
  [void](Invoke-UxCommand @{type='settings';patch=@{'native.explain'=@{autoWordContext=$false}}})
  $video=Open-SubtitleSample 'The weather looks good.'
  [void](Wait-Popup 'video' {param($s) $s.ready -and !$s.translating -and !$s.word})
  Invoke-UxButton $video '查词 weather'
  $manual=Get-PopupState 'video'
  Add-UxCheck '关闭点词自动解析时只显示本机内容' ($manual.word.dictionary.Contains('天气') -and !$manual.word.model -and !$manual.word.busy) $manual.word.text
  Invoke-UxButton $video '解析本句'
  $parsed=Wait-Popup 'video' {param($s) $s.word.model -and !$s.word.busy}
  Add-UxCheck '可以对当前词单独请求解析' ($parsed.word.role.Contains('English')) $parsed.word.role
  [void](Invoke-UxCommand @{type='settings';patch=@{'flowword.onlineTranslation.v1'=$false;'native.explain'=@{autoWordContext=$true}}})
  $video=Open-SubtitleSample 'The test harness lets us harness energy.'
  [void](Wait-Popup 'video' {param($s) $s.ready -and !$s.word})
  Press-Word $video 'harness'
  $noun=Wait-Popup 'video' {param($s) $s.word.text -eq 'harness'}
  Press-Word $video 'harness' 1
  $action=Wait-Popup 'video' {param($s) $s.word.offset -gt 20}
  Add-UxCheck '离线按相邻词识别 test harness 与 harness energy' ($noun.word.meaning -match '框架' -and $action.word.meaning -match '利用' -and !$action.word.model) "$($noun.word.meaning) / $($action.word.meaning)"
  [void](Invoke-UxCommand @{type='settings';patch=@{'flowword.language.v1'=@{enabled=@('en','ja');primary='en';detect='auto';target='zh-CN'}}})
  Open-UxPage 'lookup' 'deepseek harness'
  Invoke-UxButton $main '查词 harness'
  Add-UxCheck '查词页的短语标题也能拆词，原有整组收藏入口保留' ((Find-UxElement $main '收藏单词 harness' 3) -and (Find-UxElement $main '带例句收藏' 3)) '短语与单词'
  Save-UxShot $main 'lookup-phrase'
  Open-UxPage 'lookup' 'The weather is nice. 毎日日本語を勉強します。'
  Invoke-UxButton $main '查词 weather'
  [void](Find-UxElement $main '词典释义')
  Invoke-UxButton $main '收藏单词 weather'
  $mixed=Get-UxEntry 'weather'
  $unknown=Invoke-UxCommand @{type='engine';message=@{type='FLOWWORD_BOOK_OCCURRENCES';id=$mixed.id}}
  Add-UxCheck '离线词典首义不会被假定为确定的本句义' ($mixed.translation -match '天气' -and $unknown.occurrences.Count -eq 1 -and !$unknown.occurrences[0].translation) '通用释义有值，语境义待确认'
  Add-UxCheck '英日混排按所点词所在句选语言，收藏时不夹带另一句' ($mixed.language -eq 'en' -and $mixed.contexts[0].sentence -ceq 'The weather is nice.') "$($mixed.language) / $($mixed.contexts[0].sentence)"
}
function Check-Question($card, $slot, $original, $locale, $answerLanguage) {
  Invoke-UxButton $card '问 AI'
  $opened=Get-PopupState $slot
  Add-UxCheck "$slot 问答打开时只带入原文而不自动发送" ($opened.ask -and $opened.question.term -ceq $original -and !$opened.question.turns.Count -and $opened.question.passage) "$($original.Length) 字符"
  Save-UxShot $card "$slot-ai"
  Invoke-UxButton $card '问 AI：讲懂这句'
  $done=Wait-Popup $slot {param($s) $s.question.turns.Count -gt 0 -and $s.question.turns[-1].status -in @('done','error')}
  $first=$done.question.turns[-1]
  Add-UxCheck "$slot 本地流式回答保留完整原文和语言" ($first.status -eq 'done' -and $first.text.Contains($locale) -and $first.text.Contains($answerLanguage) -and $first.text.Contains("$($original.Length)") -and $first.updates -gt 0) "$($first.status) / $($first.updates) 次增量"
  Save-UxShot $card "$slot-ai-answer"
  $edit=Find-UxElement $card '向 AI 提问' 6
  $edit.GetCurrentPattern($V).SetValue('可以换个说法吗？')
  Invoke-UxButton $card '发送问题'
  $again=Wait-Popup $slot {param($s) $s.question.turns.Count -gt 1 -and $s.question.turns[-1].status -in @('done','error')}
  Add-UxCheck "$slot 可追问并携带上一轮" ($again.question.turns[-1].text -match '历史 1 轮') '本机 HTTPS'
  Invoke-UxButton $card '返回译文'
}
$env:FLOWWORD_EXPLAIN_FAKE=''
$checks = [Collections.Generic.List[object]]::new()
$V = [System.Windows.Automation.ValuePattern]::Pattern
$p=$null; $fixture=$null
try {
    $openssl = (Get-Command openssl.exe -ErrorAction SilentlyContinue).Source
    if (-not $openssl) {
      $git = (Get-Command git.exe).Source
      $openssl = Join-Path (Split-Path -Parent (Split-Path -Parent $git)) 'usr\bin\openssl.exe'
    }
    Require (Test-Path -LiteralPath $openssl) '找不到 OpenSSL，无法创建本机测试证书'
    $cert = Join-Path $Data 'fixture.pem'
    $key = Join-Path $Data 'fixture.key'
    $ready = Join-Path $Data 'fixture-port'
    $certArgs = @('req', '-x509', '-newkey', 'rsa:2048', '-nodes', '-days', '1', '-subj', '/CN=127.0.0.1', '-addext', 'subjectAltName=IP:127.0.0.1', '-keyout', ('"' + $key + '"'), '-out', ('"' + $cert + '"'))
    $generated = Start-Process -FilePath $openssl -ArgumentList $certArgs -RedirectStandardError (Join-Path $Data 'openssl.log') -WindowStyle Hidden -Wait -PassThru
    Require ($generated.ExitCode -eq 0) '无法生成临时 HTTPS 测试证书'
    $env:FLOWWORD_NATIVE_TEST_CERT_SHA256 = ((& $openssl x509 -in $cert -noout -fingerprint -sha256) -split '=')[1].Replace(':', '')
    $node = (Get-Command node.exe).Source
    $server = Join-Path $PSScriptRoot 'fixture-server.mjs'
    $fixtureArgs = @($server, '--explain-tls', $cert, $key, $ready) | ForEach-Object { '"' + $_ + '"' }
    $fixture = Start-Process -FilePath $node -ArgumentList $fixtureArgs -WindowStyle Hidden -PassThru
    $deadline = (Get-Date).AddSeconds(10)
    while (-not (Test-Path -LiteralPath $ready) -and -not $fixture.HasExited -and (Get-Date) -lt $deadline) { Start-Sleep -Milliseconds 100 }
    Require (Test-Path -LiteralPath $ready) '本机 HTTPS 夹具未启动'
    $endpoint = "https://127.0.0.1:$(Get-Content -LiteralPath $ready)/chat"

  $p = Start-Process -FilePath $Exe -WindowStyle Hidden -PassThru
  $main=Get-UxWindow $p 'FloWord' 30
  if ($LocalSpeech -or $WordContext -or $Translation -or $CaptionStudy -or $PdfOnly) { [void][UiShot]::Behind([IntPtr]$main.Current.NativeWindowHandle) }
  Start-Sleep -Seconds 2
  [void](Invoke-UxCommand @{type='resize-main';width=1780;height=1410})
  Open-UxPage 'settings' 'language'
  $names=@('英语','法语','德语','西班牙语','俄语','日语','韩语')
  foreach($name in $names) {[void](Find-UxElement $main "语言范围 $name" 5)}
  [void](Find-UxElement $main '主学语言'); [void](Find-UxElement $main '译文语言')
  Add-UxCheck '设置页可选择全部七门语言与主学、译文偏好' $true '七门语言'
  Save-UxShot $main 'language-settings'
  [void](Invoke-UxCommand @{type='settings';patch=@{'flowword.onlineTranslation.v1'=$true;'native.explain'=@{direct=$true}}})
  $provider = Invoke-UxCommand @{type='engine';message=@{type='DESKTOP_PROVIDER_SAVE';config=@{mode='cloud';protocol='chat-completions';endpoint=$endpoint;model='fixture';apiKey='fixture-only'}}}
  Require $provider.ok "本机模拟翻译服务配置失败 $($provider.error)"
  if ($LocalSpeech) {
    . (Join-Path $PSScriptRoot 'native-speech.ps1')
    Test-LocalSpeech
  } elseif ($Translation -or $CaptionStudy -or $PdfOnly) {
    . (Join-Path $PSScriptRoot 'native-reading.ps1')
    if ($Translation) { Check-Directions; Check-Bilingual }
    if ($CaptionStudy) {
      . (Join-Path $PSScriptRoot 'native-caption-study.ps1')
      Check-CaptionStudy
    }
    if ($PdfOnly) { Check-Pdf }
  } elseif ($WordContext) {
    Check-WordContext
  } else {
  $image = Join-Path $Data 'one-selection.png'
  $bitmap = [Drawing.Bitmap]::new(816,94)
  $drawing = [Drawing.Graphics]::FromImage($bitmap)
  $font = [Drawing.Font]::new('Segoe UI',20,[Drawing.FontStyle]::Regular,[Drawing.GraphicsUnit]::Pixel)
  try {
    $drawing.Clear([Drawing.Color]::FromArgb(13,18,22))
    $drawing.TextRenderingHint = [Drawing.Text.TextRenderingHint]::AntiAliasGridFit
    $drawing.DrawString('Join us for Rubber Duck Thursdays! A lighthearted and informal stream',$font,[Drawing.Brushes]::White,13,13)
    $drawing.DrawString('where we work on some projects and do some live coding.',$font,[Drawing.Brushes]::White,13,49)
    $bitmap.Save($image,[Drawing.Imaging.ImageFormat]::Png)
  } finally { $font.Dispose(); $drawing.Dispose(); $bitmap.Dispose() }

  $expected = 'Join us for Rubber Duck Thursdays! A lighthearted and informal stream where we work on some projects and do some live coding.'
  $capture=Invoke-UxCommand @{type='capture-fixture';image=$image;pin=$true} 30
  Add-UxCheck '获取原文即启动翻译，不再等待下一段动画' ($null -ne $capture.requestStartedMs -and $capture.requestStartedMs -ge $capture.textReadyMs -and $capture.requestStartedMs - $capture.textReadyMs -lt 180) "$([math]::Round($capture.requestStartedMs-$capture.textReadyMs,1)) ms"
  $card=Get-UxWindow $p 'FloWord 框选翻译' 8
  # 固定测试卡，避免用户正常切换程序导致未固定窗口按设计收起。
  [void](Find-UxElement $card '取消钉住结果卡' 4)
  $state=Wait-Popup 'capture' {param($s) !$s.translating -and ($s.translation -or $s.error)}
  Start-Sleep -Milliseconds 600
  $state=Get-PopupState 'capture'
  Save-UxShot $card 'capture-main'
  $state | ConvertTo-Json -Depth 7 | Set-Content -LiteralPath "$Out\capture-sample.json" -Encoding utf8
  Add-UxCheck '原文逐字一致且本地模拟服务给出译文' ($state.text -ceq $expected -and $state.translation -match '橡皮鸭星期四') "$($state.text.Length) 字符"
  Add-UxCheck '默认只展开三条表达摘要' ($state.expressions -eq 5 -and !$state.all -and !$state.expanded) "$($state.expressions) 个候选"
  if ($ExcerptSafety) {
    Check-ExcerptSafety $card
    [void](Invoke-UxCommand @{type='result-pin-close'})
  } elseif ($Recovery) {
    Check-Recovery $card
    [void](Invoke-UxCommand @{type='result-pin-close'})
  } elseif ($Switching) {
    Check-Switching $card
  } elseif ($Reading) {
    Check-Reading $card
    [void](Invoke-UxCommand @{type='result-pin-close'})
  } else {
  if ($state.expressions -eq 5) {
    Invoke-UxButton $card '查看全部 5 个'
    Invoke-UxButton $card '展开表达 lighthearted'
    $detail=Get-PopupState 'capture'
    Add-UxCheck '可展开全部表达且只展开选中项的详情' ($detail.all -and $detail.expanded -eq 'lighthearted') 'lighthearted'
    Save-UxShot $card 'capture-detail'
    Invoke-UxButton $card '收起'
  }
  $snapshot=Find-UxElement $card '查看原图'
  $snapshot.GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern).Toggle()
  Save-UxShot $card 'capture-picture'
  $snapshot=Find-UxElement $card '收起原图'
  $snapshot.GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern).Toggle()
  Check-Question $card 'capture' $expected 'English' '简体中文'
  $pending = '我还没发出去的问题'
  Invoke-UxButton $card '问 AI'
  (Find-UxElement $card '向 AI 提问').GetCurrentPattern($V).SetValue($pending)
  Invoke-UxButton $card '返回译文'
  Invoke-UxButton $card '问 AI'
  $typed=(Find-UxElement $card '向 AI 提问').GetCurrentPattern($V).Current.Value
  $again=Get-PopupState 'capture'
  Add-UxCheck '临时看译文后可回到同一句问答，保留追问草稿' ($typed -ceq $pending -and $again.question.turns.Count -eq 2) "$($again.question.turns.Count) 轮"
  $alternate=Join-Path $Data 'another-selection.png'
  New-TextImage $alternate 'The weather is nice today.'
  for ($pass=1; $pass -le 2; $pass++) {
    $second=Invoke-UxCommand @{type='capture-fixture';image=$alternate;pin=$true} 40
    $both=Invoke-UxCommand @{type='state'}
    $current=Wait-Popup 'capture' {param($s) $s.ready -and !$s.translating}
    Add-UxCheck "第 $pass 次连开两张卡不带入前一张的图片文字或问答" ($second.ok -and $second.text -ceq 'The weather is nice today.' -and $both.cards.Count -eq 2 -and $both.cards[0] -ceq $expected -and $current.text -ceq $second.text -and !$current.question -and !$current.ask) "$($both.cards.Count) 张"
    $closed=Invoke-UxCommand @{type='result-pin-close'}
    $original=Get-PopupState 'capture'
    $typed=(Find-UxElement $card '向 AI 提问').GetCurrentPattern($V).Current.Value
    Add-UxCheck "第 $pass 次关掉第二张卡不影响已钉住的原文和问题" ($closed.ok -and $typed -ceq $pending -and $original.text -ceq $expected -and $original.question.turns.Count -eq 2) "$($original.question.turns.Count) 轮"
  }
  Invoke-UxButton $card '返回译文'
  Invoke-UxButton $card '显示旁注'
  $hasNotes=Find-UxElement $card '关闭旁注' 3
  Add-UxCheck '旁注按需显示并可以切回紧凑阅读' ($null -ne $hasNotes) '关闭旁注'
  Save-UxShot $card 'capture-notes'
  Invoke-UxButton $card '关闭旁注'
  $changed=Set-PopupChoice 'capture' 'target' 'zh-TW'
  $changed=Wait-Popup 'capture' {param($s) !$s.translating -and $s.translation}
  Add-UxCheck '框选切为繁体后当前译文刷新' ($changed.translation -match '歡迎' -and $changed.settings.target -eq 'zh-TW') "$($changed.target)"
  $changed=Set-PopupChoice 'capture' 'source' 'fr'
  Add-UxCheck '框选弹窗可选 7 门语言并同步全局主学语言' ($changed.sources -eq 8 -and $changed.settings.primary -eq 'fr' -and $changed.settings.enabled -contains 'fr' -and $changed.settings.enabled -contains 'en') "$($changed.settings.enabled)"
  [void](Invoke-UxCommand @{type='result-pin-close'})
  $french = 'La bibliothèque est ouverte le samedi.'
  $video=Open-SubtitleSample $french
  $vs=Wait-Popup 'video' {param($s) $s.ready -and !$s.translating}
  Add-UxCheck '字幕弹窗读取框选设定的语言及繁体偏好' ($vs.source -eq 'fr' -and $vs.language -eq 'fr' -and $vs.target -eq 'zh-TW' -and $vs.sources -eq 8) "$($vs.source) / $($vs.target)"
  Save-UxShot $video 'video-main'
  Check-Question $video 'video' $vs.text 'French' '繁體中文'
  $new=Set-PopupChoice 'video' 'target' 'zh-CN'
  $new=Set-PopupChoice 'video' 'source' 'ja'
  Add-UxCheck '视频弹窗修改全局主学语言及译文偏好' ($new.settings.primary -eq 'ja' -and $new.settings.target -eq 'zh-CN') "$($new.source) / $($new.target)"
  $rows=@(
    @{code='ja'; text='毎日日本語を勉強します。';needle='日本語';font='Yu Gothic'; title='日语'},
    @{code='ko'; text='오늘은 날씨가 정말 좋습니다.';needle='날씨';font='Malgun Gothic'; title='韩语'},
    @{code='ru'; text='Сегодня хорошая погода.';needle='погода';font='Segoe UI'; title='俄语'},
    @{code='fr'; text='La bibliothèque est ouverte.';needle='biblioth';font='Segoe UI'; title='法语'},
    @{code='de'; text='Das Wetter ist heute schön.';needle='Wetter';font='Segoe UI'; title='德语'},
    @{code='es'; text='Buenos días, mucho gusto.';needle='Buenos';font='Segoe UI'; title='西班牙语'},
    @{code='en'; text='The weather is nice today.';needle='weather';font='Segoe UI'; title='英语'}
  )
  if (!$Fast) {
    for ($pass=1;$pass -le $Cycles;$pass++) {
    foreach ($r in $rows) {
      $v=Set-PopupChoice 'video' 'source' $r.code
      $video=Open-SubtitleSample $r.text
      $v=Wait-Popup 'video' {param($s) $s.ready -and !$s.translating}
      Add-UxCheck "$($r.title) 字幕与语言一致" ($v.text -ceq $r.text -and $v.source -eq $r.code -and $v.translation -and !$v.error) "$($v.text) / $($v.error)"
      $png=Join-Path $Data ("test-"+$r.code+'.png')
      New-TextImage $png $r.text $r.font
      $cap=Invoke-UxCommand @{type='capture-fixture';image=$png;pin=$true} 60
      $dataState=Get-PopupState 'capture'
      $ocrOutput=$cap.text.Trim()
      Add-UxCheck "$($r.title) 图片识别" ($ocrOutput -ceq $r.text -and $dataState.source -eq $r.code -and $dataState.target -eq 'zh-CN') "$($cap.text) / $($dataState.error)"
      if ($r.code -in @('ja','ru','ko')) {Save-UxShot (Get-UxWindow $p 'FloWord 框选翻译' 7) ("capture-"+$r.code)}
      [void](Invoke-UxCommand @{type='result-pin-close'})
    }
    }
    # 以冻结帧识别模拟烧录字幕，随后不再取屏，只切换语言、重读保留画面。
    $frame=Join-Path $Data 'japanese-frame.png'
    $bmp=[Drawing.Bitmap]::new(1200,600)
    $g=[Drawing.Graphics]::FromImage($bmp)
    $font=[Drawing.Font]::new('Yu Gothic',44,[Drawing.FontStyle]::Bold,[Drawing.GraphicsUnit]::Pixel)
    try {
      $g.Clear([Drawing.Color]::FromArgb(26,38,51))
      $g.TextRenderingHint=[Drawing.Text.TextRenderingHint]::AntiAliasGridFit
      $g.DrawString('毎日日本語を勉強します。',$font,[Drawing.Brushes]::White,323,458)
      $bmp.Save($frame,[Drawing.Imaging.ImageFormat]::Png)
    } finally { $font.Dispose(); $g.Dispose(); $bmp.Dispose() }
    [void](Invoke-UxCommand @{type='subtitle-action';action='capture-frame';image=$frame;left=0;top=0;right=1200;bottom=600;process='fixture'} 45)
    $burned=Set-PopupChoice 'video' 'source' 'ja'
    $burned=Wait-Popup 'video' {param($s) !$s.changing -and !$s.translating}
    Add-UxCheck '换语言在原视频帧重识别日语字幕' ($burned.ready -and $burned.text -match '日本語' -and $burned.language -eq 'ja') "$($burned.text) / $($burned.error)"
    Save-UxShot $video 'video-burned'
    $imageToggle=Find-UxElement $video '查看字幕原图' 4
    $imageToggle.GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern).Toggle()
    Start-Sleep -Milliseconds 250
    Add-UxCheck '视频里的字幕原图默认收起且可重新打开' ($null -ne (Find-UxElement $video '收起字幕原图' 2)) '原图可展开'
  }
  $v=Set-PopupChoice 'video' 'source' 'auto'
  Add-UxCheck '可切回自动识别并保留原语言范围' ($v.settings.detect -eq 'auto' -and $v.settings.enabled.Count -ge 3) "$($v.settings.enabled.Count) 门"
  Open-UxPage 'settings' 'language'
  Save-UxShot $main 'language-after'
  [void](Invoke-UxCommand @{type='engine';message=@{type='FLOWWORD_BOOK_SAVE';entry=@{kind='word';text='jour';language='fr';translation='日子'}}})
  [void](Invoke-UxCommand @{type='engine';message=@{type='FLOWWORD_BOOK_SAVE';entry=@{kind='word';text='table';language='en';translation='桌子'}}})
  Open-UxPage 'wordbook'
  $frenchOnly=Find-UxElement $main '只看法语'
  $frenchOnly.GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern).Toggle()
  Start-Sleep -Milliseconds 500
  Add-UxCheck '词本切到法语后只显示法语词条' ((Find-UxElement $main 'jour' 0) -and !(Find-UxElement $main 'table' 0)) '法语'
  Save-UxShot $main 'wordbook-fr'
  }
  }
} finally {
  if (Test-Path -LiteralPath (Join-Path $Data 'error.log')) {Copy-Item -LiteralPath (Join-Path $Data 'error.log') -Destination (Join-Path $Out 'test-errors.log')}
  [IO.File]::WriteAllText((Join-Path $Out 'checks.json'), (ConvertTo-Json -InputObject $checks.ToArray() -Depth 6), [Text.UTF8Encoding]::new($false))
  if ($p -and !$p.HasExited) { Stop-Process -Id $p.Id -Force; [void]$p.WaitForExit(5000) }
  if ($fixture -and !$fixture.HasExited) { Stop-Process -Id $fixture.Id -Force }
  $tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath())
  if ([IO.Path]::GetDirectoryName($Data) -eq $tempRoot.TrimEnd('\') -and [IO.Path]::GetFileName($Data) -match '^flowword-ux-[0-9a-f]{8}$') {
    Remove-Item -LiteralPath $Data -Recurse -Force -ErrorAction SilentlyContinue
  }
}
$errors = @($checks | Where-Object { !$_.passed })
if ($errors.Count -gt 0) { throw "$($errors.Count) / $($checks.Count) 个体验检查失败" }
Write-Host "PASS $($checks.Count) 个体验检查"
