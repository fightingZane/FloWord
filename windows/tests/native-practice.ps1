# 实际操作 WinUI 控件，并从独立学习引擎读回词条。全程不模拟键鼠，不接触用户资料。
param(
  [string]$Exe = '',
  [string]$Out = 'test-results/native/practice'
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

# 比较所有评分及 FSRS 字段。保存时校验器会调整属性顺序，顺序不影响同一个计划的含义。
function Get-ReviewSnapshot($plan) {
  if ($null -eq $plan) { return '' }
  $fields=[ordered]@{}
  foreach ($key in ($plan.PSObject.Properties.Name | Sort-Object)) {
    if ($key -eq 'fsrs') { $fields[$key] = Get-ReviewSnapshot $plan.$key }
    else { $fields[$key] = $plan.$key }
  }
  return ($fields | ConvertTo-Json -Compress -Depth 8)
}
function Set-StudyText($name, $value) {
  $inputElement = Find-UxElement $main $name 5
  $inputElement.GetCurrentPattern($V).SetValue($value)
  Start-Sleep -Milliseconds 120
}
function Get-StudyNames {
  return $main.FindAll($T::Descendants,[System.Windows.Automation.Condition]::TrueCondition) | ForEach-Object { $_.Current.Name }
}
function Switch-Listening {
  $toggle = Find-UxElement $main '原句听写' 4
  $toggle.GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern).Toggle()
  Start-Sleep -Milliseconds 350
}

try {
  $main = Get-UxWindow $p 'FloWord' 30
  $scale = [UiShot]::GetDpiForWindow([IntPtr]$main.Current.NativeWindowHandle) / 96.0
  Start-Sleep -Seconds 2
  [void](Invoke-UxCommand @{type='resize-main';width=[int](900*$scale);height=[int](760*$scale)})
  Invoke-UxButton $main '自由练习'
  $labels = Get-StudyNames
  Add-UxCheck '空词本可直接试用三句示例' (($labels -join ' ') -match '示例练习\s+1 / 3' -and $labels -contains 'We sat on the river bank and watched the boats.') '空词本'
  Save-UxShot $main 'try-sentences'
  Invoke-UxButton $main '显示答案（空格）'
  Invoke-UxButton $main '下一条'
  $initial = Invoke-UxCommand @{type='engine';message=@{type='FLOWWORD_BOOK_LIST'}}
  Add-UxCheck '示例练习不写入词本' ($initial.ok -and !$initial.entries.Count) '0 条'
  Open-UxPage 'lookup' 'resilient'
  Invoke-UxButton $main '带例句收藏'
  Set-StudyText '例句原文' 'She stayed resilient after the storm.'
  Invoke-UxButton $main '取消'
  Add-UxCheck '取消带例句收藏不创建词条' (!(Get-UxEntry 'resilient')) '临时词本'
  Invoke-UxButton $main '带例句收藏'
  Set-StudyText '例句原文' 'She stayed resilient after the storm.'
  Set-StudyText '例句词义' '坚韧的'
  Set-StudyText '例句译文' '风暴过后，她依然坚韧。'
  Invoke-UxButton $main '收藏词和例句'
  $word = Get-UxEntry 'resilient'
  Add-UxCheck '查词页一次保存原词与例句' ($word.contexts.Count -eq 1 -and $word.contexts[0].translation -eq '风暴过后，她依然坚韧。') 'resilient'
  Save-UxShot $main 'lookup-example'
  Invoke-UxButton $main '练习这个词'
  $labels = Get-StudyNames
  Add-UxCheck '查词后原句直接用于自由练习' (($labels -contains 'She stayed resilient after the storm.') -and ($labels -join ' ') -match '自由练习') '自由练习'
  Switch-Listening
  $labels = Get-StudyNames
  Add-UxCheck '听写开始前隐藏原句、目标词和译文' (!($labels -join ' ' -match 'resilient|风暴过后|坚韧的') -and $labels -contains '听原句' -and $labels -contains '慢速重听') '无答案'
  Save-UxShot $main 'listen'
  Invoke-UxButton $main '首字母提示'
  $labels = Get-StudyNames
  Add-UxCheck '听写提示只显示各词首字母' (($labels -join ' ') -match 'S__ s_____ r________' -and !(($labels -join ' ') -match 'resilient')) 'S__ s_____ r________'
  Save-UxShot $main 'listen-hint'
  Set-StudyText '听写原句输入' 'she stayed, RESILIENT after the storm!'
  Invoke-UxButton $main '核对听写'
  $labels = Get-StudyNames
  Add-UxCheck '听写忽略大小写、分隔标点与多余空格' ($labels -contains '借助提示写对了') '首字母提示'
  Invoke-UxButton $main '完成练习'
  Add-UxCheck '自由练习不生成首次评分' (!(Get-UxEntry 'resilient').review) '未评分'
  Invoke-UxButton $main '今日复习'
  if (!(Get-StudyNames).Contains('听写原句输入')) { Switch-Listening }
  Set-StudyText '听写原句输入' 'She stayed after the storm.'
  Invoke-UxButton $main '核对听写'
  $labels = Get-StudyNames
  Add-UxCheck '听写只标出漏词，不误判后续单词' (($labels -contains '对照原句再听    resilient') -and !(($labels -join ' ') -match '多写或写错')) '漏写 resilient'
  Save-UxShot $main 'listen-miss'
  $graded = Invoke-UxCommand @{type='review-key';key='Space'}
  $after = Get-UxEntry 'resilient'
  Add-UxCheck '听写错误建议重来并纳入回看' ($graded.missed -eq 1 -and $after.review.lastGrade -eq 'forgot') '重来'
  Save-UxShot $main 'review-retry'
  Invoke-UxButton $main '再练错题'
  $labels = Get-StudyNames
  Add-UxCheck '错题可立即再练且明确说明不改计划' (($labels -join ' ') -match '不改变复习计划') '同一轮'
  Set-StudyText '听写原句输入' 'She stayed resilient after the storm.'
  Invoke-UxButton $main '核对听写'
  $labels = Get-StudyNames
  Add-UxCheck '独立听写正确时明确反馈' ($labels -contains '听写正确') '正确'
  Invoke-UxButton $main '补充例句'
  Set-StudyText '例句原文' 'The team stayed resilient.'
  Set-StudyText '例句词义' '坚韧的'
  Invoke-UxButton $main '保存例句'
  $inRetry=Get-UxEntry 'resilient'
  [IO.File]::WriteAllText((Join-Path $Out 'schedule.json'), (@{before=$after.review;after=$inRetry.review} | ConvertTo-Json -Depth 8), [Text.UTF8Encoding]::new($false))
  $added=@($inRetry.contexts | Where-Object {$_.sentence -ceq 'The team stayed resilient.'}).Count -eq 1
  Add-UxCheck '刚评分后在错题练习补例句，版本与排期正确' ($added -and (Get-ReviewSnapshot $inRetry.review) -ceq (Get-ReviewSnapshot $after.review)) "例句 $($inRetry.contexts.Count) 条"
  Save-UxShot $main 'retry-example'
  if ($added) {
    Set-StudyText '听写原句输入' 'The team stayed resilient.'
    Invoke-UxButton $main '核对听写'
  } else { Invoke-UxButton $main '取消' }
  Invoke-UxButton $main '完成练习'
  $replayed = Get-UxEntry 'resilient'
  Add-UxCheck '错题回看不改变下次复习时间、次数和评分' ((Get-ReviewSnapshot $replayed.review) -ceq (Get-ReviewSnapshot $after.review)) '排期不变'

  # 准备三个同语种干扰项，仍保持没有待复习的状态。最后修改 resilient，让该词排在最近收藏第一条。
  foreach ($pair in @(@('charge','充电'), @('walk','行走'), @('read','阅读'))) {
    $saved=Invoke-UxCommand @{type='engine';message=@{type='FLOWWORD_BOOK_SAVE';entry=@{kind='word';language='en';text=$pair[0];translation=$pair[1]}}}
    if (!$saved.ok) { throw $saved.error }
    [void](Invoke-UxCommand @{type='engine';message=@{type='FLOWWORD_BOOK_BATCH';ids=@($saved.entry.id);patch=@{status='mastered'}}})
  }
  [void](Invoke-UxCommand @{type='engine';message=@{type='FLOWWORD_BOOK_BATCH';ids=@('word:resilient');patch=@{status='mastered'}}})
  Open-UxPage 'home'
  Invoke-UxButton $main '自由练习'
  $labels = Get-StudyNames
  Add-UxCheck '没有到期项时练最近收藏而非示例' (($labels -join ' ') -match '自由练习' -and !(($labels -join ' ') -match '示例练习')) '有词本'
  Add-UxCheck '自由练习不撤销已掌握状态' ((Get-UxEntry 'resilient').status -eq 'mastered') '状态不变'
  $choice=Find-UxElement $main '语境选择' 4
  $choice.GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern).Toggle()
  Start-Sleep -Milliseconds 450
  $labels=Get-StudyNames
  $options=@($labels | Where-Object { $_ -match '^选项 [1-4] ' })
  $correct=$options | Where-Object { $_.EndsWith(' 坚韧的') } | Select-Object -First 1
  Add-UxCheck '最近收藏也能从原句词义出四选一' ($options.Count -eq 4 -and $correct -and ($labels -contains 'She stayed resilient after the storm.' -or $labels -contains 'The team stayed resilient.')) "$($options.Count) 个选项"
  Save-UxShot $main 'practice-choice'
  if ($correct) {
    Invoke-UxButton $main $correct
    $labels=Get-StudyNames
    Add-UxCheck '自由练习判断正确并直接提供下一条' ($labels -contains '答对了' -and $labels -contains '下一条') '答对了'
    Invoke-UxButton $main '下一条'
    $again=Get-UxEntry 'resilient'
    Add-UxCheck '自由练习答题后掌握状态、复习次数和时间都不变' ($again.status -eq 'mastered' -and (Get-ReviewSnapshot $again.review) -ceq (Get-ReviewSnapshot $after.review)) $again.status
  }
  $voiceInfo = Invoke-UxCommand @{type='speak-resolve';source='direct';text='She stayed resilient after the storm.';language='en'}
  $sapi = New-Object -ComObject SAPI.SpVoice
  $voices = $sapi.GetVoices('Language=409')
  if ($voices.Count -gt 0) {
    $sapi.Voice = $voices.Item(0)
    $sizes = foreach ($rate in @(-1,-4)) {
      $destination = New-Object -ComObject SAPI.SpMemoryStream
      $sapi.AudioOutputStream = $destination
      $sapi.Rate = $rate
      [void]$sapi.Speak('She stayed resilient after the storm.',0)
      $destination.GetData().Length
    }
    Add-UxCheck '本机美音能生成语音，慢速样本更长' ($sizes[0] -gt 2000 -and $sizes[1] -gt $sizes[0]) "$($sizes[0]) / $($sizes[1]) bytes"
  } else { Write-Host 'SKIP 未装 SAPI 美音，需用系统语音手动听测' }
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
