# 实际操作 WinUI 控件，并从独立学习引擎读回词条。全程不模拟键鼠，不接触用户资料。
param(
  [string]$Exe = '',
  [string]$Out = 'test-results/native/sentences',
  [switch]$SkipCapture,
  [switch]$ReferenceOnly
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
[IO.File]::WriteAllText((Join-Path $Data 'settings.json'), '{"native.onboarded":true,"native.theme":"light","flowword.onlineTranslation.v1":false}', [Text.UTF8Encoding]::new($false))
$env:FLOWWORD_NATIVE_DATA = $Data
$env:FLOWWORD_NATIVE_TEST = '1'
$env:FLOWWORD_NATIVE_SYNTHETIC_INPUT = '1'
$env:FLOWWORD_NATIVE_NO_ACTIVATE = '1'
$env:FLOWWORD_NATIVE_TEST_SIGNAL = $SignalName

$p = Start-Process -FilePath $Exe -WindowStyle Hidden -PassThru
$checks = [Collections.Generic.List[object]]::new()
$V = [System.Windows.Automation.ValuePattern]::Pattern

function New-TestEntry($value) {
  $result = Invoke-UxCommand @{type='engine';message=@{type='FLOWWORD_BOOK_SAVE';entry=$value}}
  if (!$result.ok) { throw $result.error }
  return $result.entry
}
function Get-UxNames {
  return $main.FindAll($T::Descendants, [System.Windows.Automation.Condition]::TrueCondition) | ForEach-Object { $_.Current.Name }
}
function Switch-UxMode($name) {
  $toggle = Find-UxElement $main $name 4
  $toggle.GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern).Toggle()
  Start-Sleep -Milliseconds 300
}
function Set-UxText($name, $value) {
  $edit = Find-UxElement $main $name 5
  $edit.GetCurrentPattern($V).SetValue($value)
  Start-Sleep -Milliseconds 100
}
try {
  $main = Get-UxWindow $p 'FloWord' 30
  $scale = [UiShot]::GetDpiForWindow([IntPtr]$main.Current.NativeWindowHandle) / 96.0
  Start-Sleep -Seconds 2
  [void](Invoke-UxCommand @{type='resize-main';width=[int](880*$scale);height=[int](760*$scale)})
  $bank = New-TestEntry @{kind='word';language='en';text='bank';translation='银行';contexts=@(@{url='https://fixture.test/lesson';title='Listening practice';sentence='The bank closes at five.';translation='银行五点关门。';time=1})}
  $bank = New-TestEntry @{kind='word';language='en';text='bank';translation='河岸';contexts=@(@{url='https://fixture.test/lesson';title='An afternoon by the river';sentence='We sat on the river bank.';translation='我们坐在河岸上。';time=6})}
  $word = New-TestEntry @{kind='word';language='en';text='resilient';translation='有韧性的'}
  $third = New-TestEntry @{kind='word';language='en';text='plan';translation='计划'}
  $other = New-TestEntry @{kind='sentence';language='en';text='We need a realistic plan.';translation='我们需要一个切实可行的计划。'}
  Open-UxPage 'review'
  Save-UxShot $main 'context-front'
  if ($ReferenceOnly) {
    Invoke-UxButton $main '显示答案（空格）'
    Save-UxShot $main 'context-answer'
    Write-Host '已采集同一轮词条的原生界面，仅作视觉对比。'
    return
  }
  $names = Get-UxNames
  Add-UxCheck '先显示收藏原句且不泄露释义' (($names -contains 'The bank closes at five.') -and ($names -notcontains '银行') -and ($names -notcontains '银行五点关门。')) 'bank'
  Invoke-UxButton $main '换一句  1 / 2'
  $names = Get-UxNames
  Add-UxCheck '换一句不评分' (($names -contains 'We sat on the river bank.') -and !(Get-UxEntry 'bank').review) 'bank'
  Switch-UxMode '句中填空'
  $names = Get-UxNames
  Add-UxCheck '填空遮住原词，保留原句' (($names -contains 'We sat on the river ____.') -and !($names -contains 'bank')) 'We sat on the river ____.'
  Save-UxShot $main 'context-cloze'
  Set-UxText '句中填空答案' 'Bank'
  Invoke-UxButton $main '核对答案'
  Save-UxShot $main 'context-answer'
  $names = Get-UxNames
  Add-UxCheck '按当前句的意思和整句译文核对' (($names -contains '填对了') -and ($names -contains '河岸') -and ($names -contains '我们坐在河岸上。') -and ($names -notcontains '银行五点关门。')) '河岸'
  Add-UxCheck '核对答案尚未评分' (!(Get-UxEntry 'bank').review) 'bank'
  Invoke-UxButton $main '改本句词义'
  Set-UxText '本句词义' '岸边'
  Invoke-UxButton $main '保存词义'
  $stored = Invoke-UxCommand @{type='engine';message=@{type='FLOWWORD_BOOK_OCCURRENCES';id=$bank.id}}
  $first = $stored.occurrences | Where-Object { $_.capture.time -eq 1 }
  $second = $stored.occurrences | Where-Object { $_.capture.time -eq 6 }
  Add-UxCheck '只改当前例句词义，另一处及通用义不变' ($first.translation -eq '银行' -and $second.translation -eq '岸边' -and (Get-UxEntry 'bank').translation -eq '河岸' -and (Get-UxNames) -contains '岸边') '银行 / 岸边 / 河岸'
  Invoke-UxButton $main '良好（3）'
  Add-UxCheck '手动评分写入一个复习记录' ((Get-UxEntry 'bank').review.repetitions -eq 1) 'bank'
  Save-UxShot $main 'context-missing'
  Invoke-UxButton $main '补充例句'
  Set-UxText '例句原文' 'We come back stronger.'
  Invoke-UxButton $main '保存例句'
  $names = Get-UxNames
  Add-UxCheck '拒绝没有目标词的例句并保留输入' (($names -contains '请填写包含目标词的完整例句。') -and !(Get-UxEntry 'resilient').contexts.Count) '无目标词'
  Set-UxText '例句原文' 'Our team stayed resilient after the setback.'
  Set-UxText '例句词义' '坚韧的'
  Set-UxText '例句译文' '遭遇挫折后，我们的团队依然坚韧。'
  Save-UxShot $main 'context-editor'
  Invoke-UxButton $main '保存例句'
  $saved = Get-UxEntry 'resilient'
  Add-UxCheck '手动补例句保留词义且不改变进度' ($saved.contexts.Count -eq 1 -and !$saved.review -and $saved.translation -eq '有韧性的' -and $saved.contexts[0].translation -eq '遭遇挫折后，我们的团队依然坚韧。') "$($saved.contexts.Count) 句"
  $names = Get-UxNames
  Add-UxCheck '补句后立刻能在本轮填空' ($names -contains 'Our team stayed ____ after the setback.') 'resilient'
  Set-UxText '句中填空答案' 'resilience'
  Invoke-UxButton $main '核对答案'
  $names = Get-UxNames
  Add-UxCheck '补例句时可单独指定本句词义' (($names -contains '坚韧的') -and ((Get-UxEntry 'resilient').translation -eq '有韧性的')) '坚韧的 / 有韧性的'
  Add-UxCheck '填错后显示原句词形与译文' ((($names -join ' ') -match '原句用词\s+resilient') -and $names -contains '遭遇挫折后，我们的团队依然坚韧。') 'resilience'
  [void](Invoke-UxCommand @{type='review-key';key='Enter'})
  $saved = Get-UxEntry 'resilient'
  Add-UxCheck '填错后确认记为重来' ($saved.review.lastGrade -eq 'forgot') "$($saved.review.lastGrade)"
  $names = Get-UxNames
  Add-UxCheck '无直接出处时使用同语言整句收藏' (($names -contains 'We need a realistic ____.') -and ($names -contains '单词本中的整句')) 'plan'
  $due = Invoke-UxCommand @{type='engine';message=@{type='DESKTOP_REVIEW_CARDS'}}
  $auto = $due.cards | Where-Object {$_.entry.id -eq 'word:plan'} | Select-Object -First 1
  Add-UxCheck '自动找到的例句不拿通用释义作标准答案' ($auto.examples.Count -eq 1 -and !$auto.quiz -and !$auto.examples[0].meaning) 'plan'
  Set-UxText '句中填空答案' 'plan'
  Invoke-UxButton $main '核对答案'
  $names = Get-UxNames
  Add-UxCheck '自动配句区分词本参考义与本句译文' (($names -contains '词本参考义，尚未设置本句词义') -and ($names -contains '我们需要一个切实可行的计划。')) 'plan'
  Invoke-UxButton $main '关联这句并补词义'
  $suggested = Find-UxElement $main '例句原文' 3
  Add-UxCheck '关联例句无需重输原句' ($suggested.GetCurrentPattern($V).Current.Value -eq 'We need a realistic plan.') 'plan'
  Set-UxText '例句词义' '方案'
  Invoke-UxButton $main '保存例句'
  $attached = Invoke-UxCommand @{type='engine';message=@{type='FLOWWORD_BOOK_OCCURRENCES';id='word:plan'}}
  Add-UxCheck '关联后的本句义与通用词义独立保存' ($attached.occurrences[0].translation -eq '方案' -and (Get-UxEntry 'plan').translation -eq '计划') '方案 / 计划'
  $backup = Invoke-UxCommand @{type='engine';message=@{type='FLOWWORD_BOOK_EXPORT'}}
  Add-UxCheck '备份包含补充的真实例句及其译文' ($backup.ok -and ($backup.backup.archive.captures.sentence -contains 'Our team stayed resilient after the setback.') -and ($backup.backup.archive.captures.translation -contains '遭遇挫折后，我们的团队依然坚韧。')) "v$($backup.backup.version)"
  $again = Invoke-UxCommand @{type='engine';message=@{type='FLOWWORD_REVIEW_DUE';query=@{quiz=$true;retry=@{entryId='word:resilient'}}}}
  Add-UxCheck '重新取题能读回例句' ($again.cards[0].quiz.sentence -eq 'Our team stayed resilient after the setback.') "$($again.cards[0].quiz.sentence)"
  if (!$SkipCapture) {
    $image = Join-Path $Data 'one-word.png'
    $bitmap = [Drawing.Bitmap]::new(380,100)
    $drawing = [Drawing.Graphics]::FromImage($bitmap)
    $font = [Drawing.Font]::new('Arial',41,[Drawing.FontStyle]::Regular,[Drawing.GraphicsUnit]::Pixel)
    try {
      $drawing.Clear([Drawing.Color]::White)
      $drawing.TextRenderingHint = [Drawing.Text.TextRenderingHint]::AntiAliasGridFit
      $drawing.DrawString('resilient',$font,[Drawing.Brushes]::Black,28,19)
      $bitmap.Save($image,[Drawing.Imaging.ImageFormat]::Png)
    } finally { $font.Dispose(); $drawing.Dispose(); $bitmap.Dispose() }
    $capture = Invoke-UxCommand @{type='capture-fixture';image=$image} 60
    $card = Get-UxWindow $p 'FloWord 框选翻译' 8
    Start-Sleep -Milliseconds 620
    Save-UxShot $card 'capture-word'
    $visible = $card.FindAll($T::Descendants,[System.Windows.Automation.Condition]::TrueCondition) | ForEach-Object {$_.Current.Name}
    Add-UxCheck '固定图片 OCR 命中单词后直接显示离线释义' ($capture.text -eq 'resilient' -and ($visible -join ' ') -match '弹回|有弹力|有韧性') "$($capture.text)"
    [void](Invoke-UxCommand @{type='result-pin-close'})
  }
  # 下限附近的窗口需能访问所有主要操作，保存证据以便核对换行、命中区域与主题
  [void](Invoke-UxCommand @{type='resize-main';width=[int](560*$scale);height=[int](480*$scale)})
  [void](Invoke-UxCommand @{type='resize-main';width=[int](560*$scale);height=[int](480*$scale)})
  foreach ($page in @('home','lookup','wordbook','review')) {
    if ($page -eq 'lookup') { Open-UxPage $page 'resilient' } else { Open-UxPage $page }
    Save-UxShot $main "compact-$page"
    if ($page -eq 'wordbook') {
      Open-UxPage 'lookup' 'resilient'
      Invoke-UxButton $main '查看已收藏词条'
      Save-UxShot $main 'compact-detail'
      Add-UxCheck '最小宽度查词直达详情' ((Get-UxNames) -contains '返回单词本') '560 x 480'
      Invoke-UxButton $main '返回单词本'
      Add-UxCheck '小窗从详情返回列表' ((Get-UxNames) -contains '搜索单词本') '560 x 480'
    }
  }
  [void](Invoke-UxCommand @{type='theme';value='dark'})
  [void](Invoke-UxCommand @{type='resize-main';width=[int](790*$scale);height=[int](710*$scale)})
  Open-UxPage 'review'
  Save-UxShot $main 'dark-context'
  Open-UxPage 'lookup' 'resilient'
  Invoke-UxButton $main '查看已收藏词条'
  Save-UxShot $main 'dark-context-book'
} finally {
  [IO.File]::WriteAllText((Join-Path $Out 'checks.json'), (ConvertTo-Json -InputObject $checks.ToArray() -Depth 6), [Text.UTF8Encoding]::new($false))
  if ($p -and !$p.HasExited) { Stop-Process -Id $p.Id -Force; [void]$p.WaitForExit(5000) }
  $tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath())
  if ([IO.Path]::GetDirectoryName($Data) -eq $tempRoot.TrimEnd('\') -and [IO.Path]::GetFileName($Data) -match '^flowword-ux-[0-9a-f]{8}$') {
    Remove-Item -LiteralPath $Data -Recurse -Force -ErrorAction SilentlyContinue
  }
}
$errors = @($checks | Where-Object { !$_.passed })
if ($errors.Count -gt 0) { throw "$($errors.Count) / $($checks.Count) 个体验检查失败" }
Write-Host "PASS $($checks.Count) 个体验检查"
