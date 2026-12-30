# 实际操作 WinUI 控件，并从独立学习引擎读回词条。全程不模拟键鼠，不接触用户资料。
param(
  [string]$Exe = '',
  [string]$Out = 'test-results/native/study'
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
  [void][UiShot]::Behind([IntPtr]$main.Current.NativeWindowHandle)
  $scale = [UiShot]::GetDpiForWindow([IntPtr]$main.Current.NativeWindowHandle) / 96.0
  Start-Sleep -Seconds 2
  [void](Invoke-UxCommand @{type='resize-main';width=[int](900*$scale);height=[int](760*$scale)})
  # 切出页面前后都读实际控件和引擎，确保只保留会话，不产生多余评分。
  $rows=@(
    @{text='river';line='The river flows through town.';meaning='河流'}
    @{text='bridge';line='We crossed the bridge at sunset.';meaning='桥梁'}
    @{text='forest';line='A path leads into the forest.';meaning='森林'}
  )
  foreach($row in $rows) {
    $r=Invoke-UxCommand @{type='engine';message=@{type='FLOWWORD_BOOK_SAVE';entry=@{
      text=$row.text;kind='word';translation=$row.meaning;language='en';contexts=@(@{sentence=$row.line;url='https://fixture.test/study';title='Reading lab';time=3})
    }}}
    if(!$r.ok){ throw $r.error }
  }
  Open-UxPage 'review'
  Invoke-UxButton $main '显示答案（空格）'
  [void](Invoke-UxCommand @{type='review-key';key='Number2'})
  Save-UxShot $main 'entry-two'
  $rated=Get-UxEntry 'river'
  $before=Get-ReviewSnapshot $rated.review
  Add-UxCheck '第一次评分后换到第二条' ($rated.review -and (Get-StudyNames) -contains $rows[1].line) 'bridge'
  $toggle=[System.Windows.Automation.TogglePattern]::Pattern
  (Find-UxElement $main '句中填空').GetCurrentPattern($toggle).Toggle()
  Set-StudyText '句中填空答案' 'brid'
  Save-UxShot $main 'before-switch'
  Open-UxPage 'lookup' 'sunset'
  Open-UxPage 'home'
  $homeLabels=Get-StudyNames
  Add-UxCheck '首页显示本轮继续复习入口' ($homeLabels -contains '继续复习') '2 / 3'
  Save-UxShot $main 'resume-home'
  if($homeLabels -contains '继续复习'){ Invoke-UxButton $main '继续复习' }else{Open-UxPage 'review'}
  $field=Find-UxElement $main '句中填空答案' 5
  $draft=$field.GetCurrentPattern($V).Current.Value
  $state=Invoke-UxCommand @{type='review-key';key='Space';repeat=$true}
  Add-UxCheck '查词后保留填空、当前位置及前一条错题' ($draft -ceq 'brid' -and $state.index -eq 1 -and $state.missed -eq 1 -and !$state.revealed) "length=$($draft.Length) index=$($state.index) missed=$($state.missed)"
  Save-UxShot $main 'resume-fill'
  # 从词本临时练某个词，应能回原来的到期计划；换肤不应丢失输入。
  Open-UxPage 'lookup' 'river'
  Invoke-UxButton $main '练习这个词'
  $practice=Invoke-UxCommand @{type='review-key';key='Space';repeat=$true}
  Add-UxCheck '临时练习有独立队列' ($practice.practice -and (Get-StudyNames) -contains $rows[0].line) 'river'
  Invoke-UxButton $main '显示答案（空格）'
  Invoke-UxButton $main '完成练习'
  [void](Invoke-UxCommand @{type='theme';value='aurora'})
  Invoke-UxButton $main '今日复习'
  $return=Find-UxElement $main '句中填空答案' 5
  $restored=$return.GetCurrentPattern($V).Current.Value
  $active=Invoke-UxCommand @{type='review-key';key='Space';repeat=$true}
  Add-UxCheck '临时练习和换肤后回原来的填空，排期与错题不丢失' ($restored -ceq 'brid' -and $active.missed -eq 1 -and !$active.practice -and (Get-ReviewSnapshot (Get-UxEntry 'river').review) -ceq $before) 'bridge'
  Save-UxShot $main 'resume-from-practice'
  Set-StudyText '句中填空答案' 'bridge'
  Invoke-UxButton $main '核对答案'
  Open-UxPage 'lookup' 'bridge'
  Open-UxPage 'review'
  $labels=Get-StudyNames
  Add-UxCheck '已揭晓时切出去再返回，保留答案且不会偷偷评分' ($labels -contains '填对了' -and $labels -contains '良好（3）' -and !(Get-UxEntry 'bridge').review) 'bridge'
  if($labels -notcontains '填对了'){
    Set-StudyText '句中填空答案' 'bridge'
    Invoke-UxButton $main '核对答案'
  }
  Invoke-UxButton $main '良好（3）'
  Switch-Listening
  Invoke-UxButton $main '首字母提示'
  Set-StudyText '听写原句输入' 'A path leads '
  Open-UxPage 'wordbook'
  Open-UxPage 'review'
  $inputBox=Find-UxElement $main '听写原句输入' 5
  $value=$inputBox.GetCurrentPattern($V).Current.Value
  $labels=Get-StudyNames
  Add-UxCheck '听写草稿保留末尾空格、提示和遮挡状态' ($value -ceq 'A path leads ' -and ($labels -join ' ') -match 'p___ l____' -and $labels -notcontains $rows[2].line) "length=$($value.Length)"
  Save-UxShot $main 'resume-dictation'
  Set-StudyText '听写原句输入' $rows[2].line
  Invoke-UxButton $main '核对听写'
  Invoke-UxButton $main '良好（3）'
  $labels=Get-StudyNames
  Add-UxCheck '三次评分完成后能回练第一条，切页没有重复评分' ($labels -contains '再练错题' -and $labels -contains '本轮完成 3 条' -and (Get-ReviewSnapshot (Get-UxEntry 'river').review) -ceq $before) 'river'
  Save-UxShot $main 'study-round'
  # 复习中途改词本，保留同一句的草稿，发生换题时不复用上一题的草稿。
  Open-UxPage 'home'
  foreach($word in @('violet','amber','sky','ocean')) {
    $r=Invoke-UxCommand @{type='engine';message=@{type='FLOWWORD_BOOK_SAVE';entry=@{
      text=$word;kind='word';translation='示例';language='en';contexts=@(@{sentence="The color of the $word is beautiful.";url='https://fixture.test/story';time=1;title='More reading'})
    }}}
    if(!$r.ok){throw $r.error}
  }
  Open-UxPage 'review'
  if((Get-StudyNames) -notcontains '听写原句输入'){Switch-Listening}
  Set-StudyText '听写原句输入' 'The color of'
  Open-UxPage 'lookup' 'violet'
  $violet=Get-UxEntry 'violet'
  $violet.translation='紫罗兰'
  $update=Invoke-UxCommand @{type='engine';message=@{type='FLOWWORD_BOOK_SAVE';entry=$violet;replaceId=$violet.id}}
  if(!$update.ok){throw $update.error}
  Open-UxPage 'review'
  $draft=(Find-UxElement $main '听写原句输入').GetCurrentPattern($V).Current.Value
  Invoke-UxButton $main '查看原句'
  $labels=Get-StudyNames
  Add-UxCheck '词本改过释义后恢复同一句草稿并刷新答案' ($draft -ceq 'The color of' -and ($labels -join ' ') -match '紫罗兰' -and !(Get-UxEntry 'violet').review) "length=$($draft.Length)"
  Open-UxPage 'wordbook'
  $delete=Invoke-UxCommand @{type='engine';message=@{type='FLOWWORD_BOOK_DELETE';id='word:violet'}}
  $mark=Invoke-UxCommand @{type='engine';message=@{type='FLOWWORD_BOOK_BATCH';ids=@('word:amber');patch=@{status='mastered'}}}
  if(!$delete.ok -or !$mark.ok){throw '临时词本修改失败'}
  Open-UxPage 'review'
  $draft=(Find-UxElement $main '听写原句输入').GetCurrentPattern($V).Current.Value
  $labels=Get-StudyNames
  Add-UxCheck '已删除和已掌握的词不再出题，下一题不带入旧答案' (!$draft -and ($labels -join ' ') -match '第 1 / 2 条' -and $labels -notcontains '紫罗兰') '剩两题'
  Invoke-UxButton $main '查看原句'
  Add-UxCheck '其他词保持原顺序，跳过的词没有评分' ((Get-StudyNames) -contains 'The color of the sky is beautiful.' -and !(Get-UxEntry 'amber').review) 'sky'
  Save-UxShot $main 'revalidated'
  # 只练错的原句，重做正确以后不再重复记错，不修改定期复习分数。
  Open-UxPage 'lookup' 'river'
  Invoke-UxButton $main '练习这个词'
  if((Get-StudyNames) -notcontains '听写原句输入'){Switch-Listening}
  Set-StudyText '听写原句输入' 'The river through town'
  Invoke-UxButton $main '核对听写'
  $labels=Get-StudyNames
  Add-UxCheck '听写能慢速重听遗漏部分，显示漏词并且不自动朗读' ($labels -contains '慢听漏词附近' -and $labels -contains '对照原句再听    flows') 'flows'
  Save-UxShot $main 'focus-listen'
  Invoke-UxButton $main '完成练习'
  $labels=Get-StudyNames
  Add-UxCheck '自由练习有独立错题队列' ($labels -contains '再练错题' -and $labels -contains '值得再练的 1 条') '1'
  Save-UxShot $main 'practice-results'
  Invoke-UxButton $main '再练错题'
  $inputBox=Find-UxElement $main '听写原句输入' 4
  Add-UxCheck '重练错题清空上一轮作答并保持听写模式' ($inputBox.GetCurrentPattern($V).Current.Value.Length -eq 0 -and (Get-StudyNames) -notcontains $rows[0].line) 'river'
  Set-StudyText '听写原句输入' $rows[0].line
  Invoke-UxButton $main '核对听写'
  Invoke-UxButton $main '完成练习'
  $labels=Get-StudyNames
  Add-UxCheck '改对后清空错题，不改原来的排期' ($labels -notcontains '再练错题' -and (Get-ReviewSnapshot (Get-UxEntry 'river').review) -ceq $before) '无新增评分'
  Invoke-UxButton $main '今日复习'
  $status=Invoke-UxCommand @{type='review-key';key='Space';repeat=$true}
  Add-UxCheck '错题重练结束后可回到未评分的当天复习' ($status.revealed -and !$status.practice -and (Get-StudyNames) -contains 'The color of the sky is beautiful.' -and !(Get-UxEntry 'sky').review) 'sky'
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
