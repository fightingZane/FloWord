# 实际操作 WinUI 控件，并从独立学习引擎读回词条。全程不模拟键鼠，不接触用户资料。
param(
  [string]$Exe = '',
  [string]$Out = 'test-results/native/ux',
  [switch]$CoreOnly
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
try {
  $main = Get-UxWindow $p 'FloWord' 30
  $scale = [UiShot]::GetDpiForWindow([IntPtr]$main.Current.NativeWindowHandle) / 96.0
  Start-Sleep -Seconds 2
  [void](Invoke-UxCommand @{type='resize-main';width=[int](950*$scale);height=[int](760*$scale)})
  if (!$CoreOnly) {
    $homeInput = Find-UxElement $main '首页查词输入'
    $homeInput.GetCurrentPattern($V).SetValue('resilient')
    Start-Sleep -Milliseconds 350
    $labels = $main.FindAll($T::Descendants, [System.Windows.Automation.Condition]::TrueCondition) | ForEach-Object { $_.Current.Name }
    Add-UxCheck '首页输入即在本机预览释义' (($labels -join ' ') -match '弹回|有弹力|有韧性') 'resilient'
    Save-UxShot $main 'preview-home'
    Invoke-UxButton $main '查找'
    Add-UxCheck '首页提交直达查词且没有自动收藏' ((Find-UxElement $main '加入单词本' 0) -and !(Get-UxEntry 'resilient')) 'resilient'
  }
  $sample = 'I like sunny days.'
  Open-UxPage 'lookup' $sample
  Save-UxShot $main 'lookup-offline'
  Invoke-UxButton $main '收藏整句'
  $entry = Get-UxEntry $sample
  Add-UxCheck '离线收藏整句不把提示当译文' ($entry -and $entry.translation -ceq '') "$($entry.translation)"
  [void](Invoke-UxCommand @{type='select';text='resilient';context='We are resilient.';fixtureSource=$true;x=450;y=450;language='en'})
  $bar = Get-UxWindow $p 'FloWord 划词'
  Save-UxShot $bar 'word-bar'
  [void](Invoke-UxCommand @{type='bar-translate'})
  $card = Get-UxWindow $p 'FloWord 卡片'
  Save-UxShot $card 'word-card'
  $visible = $card.FindAll($T::Descendants, [System.Windows.Automation.Condition]::TrueCondition) | ForEach-Object { $_.Current.Name }
  Add-UxCheck '划词卡直接可见离线释义' (($visible -join ' ') -match '弹回|有弹力|有韧性') 'resilient'
  Invoke-UxButton $card '收藏'
  $entry = Get-UxEntry 'resilient'
  Add-UxCheck '划词卡收藏保存本地释义' ($entry.translation -match '弹回|有弹力|有韧性') "$($entry.translation)"
  Add-UxCheck '划词确实写入词本' ($null -ne $entry) "$($entry.id)"
  if (!$CoreOnly) { Add-UxCheck '划词保留原句' ($entry -and $entry.contexts.Count -gt 0 -and $entry.contexts[0].sentence -eq 'We are resilient.') "$($entry.contexts.sentence)" }
  [void](Invoke-UxCommand @{type='selection-close'})
  Open-UxPage 'lookup' 'resilient'
  Save-UxShot $main 'lookup-saved'
  Add-UxCheck '重新查询已有词可直接查看收藏' ($null -ne (Find-UxElement $main '查看已收藏词条' 0)) 'resilient'
  [void](Invoke-UxCommand @{type='select';text='apple';context='I ate an apple.';x=450;y=450;language='en'})
  $bar = Get-UxWindow $p 'FloWord 划词'
  Invoke-UxButton $bar '把选中的英文加入单词本'
  $entry = Get-UxEntry 'apple'
  Add-UxCheck '工具条确实写入词本' ($null -ne $entry) "$($entry.id)"
  Add-UxCheck '工具条一键收藏包含词典释义' ($entry.translation -match '苹果') "$($entry.translation)"
  [void](Invoke-UxCommand @{type='selection-close'})
  $word = Invoke-UxCommand @{type='engine';message=@{type='FLOWWORD_BOOK_SAVE';entry=@{kind='word';text='rookie';translation='原来的释义';contexts=@(@{sentence='The rookies went home.';url='https://fixture.test/';time=1})}}}
  Open-UxPage 'wordbook'
  $edits = $main.FindAll($T::Descendants, $C::new($A::IsValuePatternAvailableProperty, $true))
  $meaning = $edits | Where-Object { $_.GetCurrentPattern($V).Current.Value -eq '原来的释义' } | Select-Object -First 1
  if (!$meaning) { Save-UxShot $main 'edit-missing'; throw '没有选中最新词条的释义编辑框' }
  $meaning.GetCurrentPattern($V).SetValue('新手')
  Invoke-UxButton $main '保存修改'
  $entry = Get-UxEntry 'rookie'
  Add-UxCheck '单词本修改释义后重新读取仍正确' ($entry.translation -ceq '新手') "$($entry.translation)"
  Save-UxShot $main 'book-edit'
  if (!$CoreOnly) {
    [void](Invoke-UxCommand @{type='resize-main';width=[int](741*$scale);height=[int](760*$scale)})
    Open-UxPage 'lookup' 'rookie'
    Invoke-UxButton $main '查看已收藏词条'
    Invoke-UxButton $main '编辑词条'
    $edits = $main.FindAll($T::Descendants, $C::new($A::IsValuePatternAvailableProperty, $true))
    Add-UxCheck '直达收藏选中正确词条' (@($edits | Where-Object { $_.GetCurrentPattern($V).Current.Value -eq '新手' }).Count -eq 1) 'rookie'
    Open-UxPage 'review'
    Save-UxShot $main 'review-front'
    $answer = Find-UxElement $main '显示答案（空格）' 0
    if ($answer) {
      Invoke-UxButton $main '显示答案（空格）'
      Save-UxShot $main 'review-back'
      $visible = $main.FindAll($T::Descendants, [System.Windows.Automation.Condition]::TrueCondition) | ForEach-Object { $_.Current.Name }
      Add-UxCheck '没有译文时显示补充释义入口' (($visible -join ' ') -match '补充释义') '离线整句'
      Invoke-UxButton $main '良好（3）'
      $entry = Get-UxEntry $sample
      Add-UxCheck '评分只提交一次' ($entry.review.repetitions -eq 1) "$($entry.review.repetitions)"
      $choice = Find-UxElement $main '语境选择' 0
      Add-UxCheck '复习可以切换语境选择' ($null -ne $choice) '可切回翻卡'
      if ($choice) {
        $choice.GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern).Toggle()
        Start-Sleep -Milliseconds 350
        Save-UxShot $main 'review-choice'
        $before = Get-UxEntry 'resilient'
        $key = Invoke-UxCommand @{type='review-key';key='Number1'}
        Add-UxCheck '数字键选答案不会直接提交评分' ($key.ok -and $key.revealed -and $key.index -eq 1 -and !(Get-UxEntry 'resilient').review) '1'
        Save-UxShot $main 'review-choice-answer'
        $held = Invoke-UxCommand @{type='review-key';key='Number1';repeat=$true}
        Add-UxCheck '长按数字键只触发一次' ($held.ok -and $held.index -eq 1 -and !(Get-UxEntry 'resilient').review) '按住 1'
        $next = Invoke-UxCommand @{type='review-key';key='Number3'}
        Add-UxCheck '数字键评分后进入下一词' ($next.ok -and $next.index -eq 2 -and !$next.revealed -and (Get-UxEntry 'resilient').review.repetitions -eq 1) '3'
        $choice = Find-UxElement $main '语境选择'
        $choice.GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern).Toggle()
        Start-Sleep -Milliseconds 250
        $flipped = Invoke-UxCommand @{type='review-key';key='Space'}
        Add-UxCheck '翻卡空格显示释义' ($flipped.ok -and $flipped.revealed -and $flipped.index -eq 2) 'apple'
        $next = Invoke-UxCommand @{type='review-key';key='Enter'}
        Add-UxCheck '翻卡回车按良好进入下一条' ($next.ok -and $next.index -eq 3 -and (Get-UxEntry 'apple').review.lastGrade -eq 'remember') 'Enter'
        [void](Invoke-UxCommand @{type='review-key';key='Space'})
        $end = Invoke-UxCommand @{type='review-key';key='Number2'}
        Save-UxShot $main 'review-done'
        Add-UxCheck '完成小结与真实评分一致' ($end.index -eq 4 -and (Get-UxEntry 'rookie').review.lastGrade -eq 'uncertain') '4 条'
      }
    } else { Add-UxCheck '翻卡保留显示答案入口' $false '找不到翻卡按钮' }
    # 先改释义，再通过新语境收藏。词典兜底只能补缺，不能覆盖编辑。
    [void](Invoke-UxCommand @{type='select';text='rookie';context='Another rookie joined the team.';fixtureSource=$true;x=450;y=450;language='en'})
    $bar = Get-UxWindow $p 'FloWord 划词'
    Invoke-UxButton $bar '把选中的英文加入单词本'
    [void](Invoke-UxCommand @{type='selection-close'})
    $entry = Get-UxEntry 'rookie'
    Add-UxCheck '重复收藏保留手改释义' ($entry.translation -ceq '新手') "$($entry.translation)"
    Add-UxCheck '重复收藏仍追加新语境' ($entry.contexts.Count -eq 2) "$($entry.contexts.Count)"
    $old = Invoke-UxCommand @{type='engine';message=@{type='FLOWWORD_BOOK_SAVE';entry=@{kind='word';text='art';translation='艺术';language='en'}}}
    for ($i=1;$i -le 42;$i++) {
      $response = Invoke-UxCommand @{type='engine';message=@{type='FLOWWORD_BOOK_SAVE';entry=@{kind='phrase';text="art sample $i";translation='测试短语';language='en'}}}
      if (!$response.ok) { throw $response.error }
    }
    Open-UxPage 'lookup' 'art'
    Invoke-UxButton $main '查看已收藏词条'
    Invoke-UxButton $main '编辑词条'
    $edits = $main.FindAll($T::Descendants, $C::new($A::IsValuePatternAvailableProperty, $true))
    Add-UxCheck '短词在第 2 页也能精确直达' (@($edits | Where-Object { $_.GetCurrentPattern($V).Current.Value -eq '艺术' }).Count -eq 1) '42 条相似短语 + art'
    Save-UxShot $main 'book-exact'
    [void](Invoke-UxCommand @{type='select';text='bibliothèque';language='fr';context='Une bibliothèque ouverte.';fixtureSource=$true;x=450;y=450})
    $bar = Get-UxWindow $p 'FloWord 划词'
    Invoke-UxButton $bar '把选中的文字加入单词本'
    [void](Invoke-UxCommand @{type='selection-close'})
    $entry = Get-UxEntry 'bibliothèque'
    Add-UxCheck '法语直接收藏保留重音与语种' ($entry.id -ceq 'word:fr:bibliothèque') "$($entry.id)"
    Open-UxPage 'review'
    $choice = Find-UxElement $main '语境选择'
    if ($choice.GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern).Current.ToggleState -eq 'Off') {
      $choice.GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern).Toggle()
      Start-Sleep -Milliseconds 300
    }
    $skip = Invoke-UxCommand @{type='review-key';key='Space'}
    $skipped = Invoke-UxCommand @{type='review-key';key='Space'}
    $afterSkip = Get-UxEntry 'art'
    Add-UxCheck '选择题想不起来默认重来' ($skipped.index -eq 1 -and $afterSkip.review.lastGrade -eq 'forgot') "$($afterSkip.review.lastGrade)"
    Open-UxPage 'lookup' 'rookie'
    Invoke-UxButton $main '查看已收藏词条'
    Invoke-UxButton $main '编辑词条'
    $edit = $main.FindAll($T::Descendants, $C::new($A::IsValuePatternAvailableProperty, $true)) | Where-Object { $_.GetCurrentPattern($V).Current.Value -eq '新手' } | Select-Object -First 1
    if (!$edit) { throw '缺少释义框，无法核验冲突保护' }
    $edit.GetCurrentPattern($V).SetValue('尚未提交的输入')
    Start-Sleep -Milliseconds 180
    [void](Invoke-UxCommand @{type='engine';message=@{type='FLOWWORD_BOOK_BATCH';ids=@('word:rookie');patch=@{tags=@('另一处刚改过')}}})
    Start-Sleep -Milliseconds 350
    Invoke-UxButton $main '保存修改'
    $entry = Get-UxEntry 'rookie'
    Add-UxCheck '并发编辑保留对方修改且不丢本地输入' ($entry.translation -ceq '新手' -and $entry.tags -contains '另一处刚改过' -and $edit.GetCurrentPattern($V).Current.Value -ceq '尚未提交的输入') '冲突未覆盖'
    Save-UxShot $main 'edit-conflict'
    Invoke-UxButton $main '放弃修改并刷新'
    Invoke-UxButton $main '删除'
    Start-Sleep -Milliseconds 600
    Add-UxCheck '测试词条删除后刷新仍有撤销入口' (!(Get-UxEntry 'rookie') -and (Find-UxElement $main '撤销' 0)) '临时词本'
    Invoke-UxButton $main '撤销'
    $restored = Get-UxEntry 'rookie'
    Add-UxCheck '撤销恢复释义、语境和复习进度' ($restored.translation -eq '新手' -and $restored.contexts.Count -eq 2 -and $restored.review.lastGrade -eq 'uncertain') 'rookie'
    $stored = Invoke-UxCommand @{type='engine';message=@{type='FLOWWORD_BOOK_SAVE';entry=@{text=$sample;kind='sentence';translation='我喜欢晴天。'}}}
    Open-UxPage 'lookup' $sample
    Invoke-UxButton $main '收藏整句'
    Add-UxCheck '离线重复收藏不覆盖原有整句译文' ((Get-UxEntry $sample).translation -ceq '我喜欢晴天。') '原译文保留'
    $clear = Invoke-UxCommand @{type='engine';message=@{type='DESKTOP_PROVIDER_CLEAR'}}
    $off = Invoke-UxCommand @{type='engine';message=@{type='FLOWWORD_PROVIDER_PUBLIC'}}
    if (!$clear.ok -or $off.mode -ne 'off') { throw '未确认隔离实例模型已关闭，停止失败路径检查' }
    [void](Invoke-UxCommand @{type='settings';patch=@{'flowword.onlineTranslation.v1'=$true}})
    $bad = 'This request has no configured provider.'
    Open-UxPage 'lookup' $bad
    Save-UxShot $main 'no-provider'
    Add-UxCheck '无翻译服务时保留原句和恢复操作' (($null -ne (Find-UxElement $main '重试' 0)) -and ($null -ne (Find-UxElement $main '翻译设置' 0))) '未配置服务'
    Invoke-UxButton $main '收藏整句'
    $failed = Get-UxEntry $bad
    Add-UxCheck '翻译失败不把报错存入词本' ($failed -and !$failed.translation) "$($failed.translation)"
  }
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
