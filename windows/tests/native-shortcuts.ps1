# 只在本次隔离词本检查前后查询、筛选后练习、多选与免评分重试。无需鼠标、剪贴板或屏幕框选。
param(
  [string]$Exe = '',
  [string]$Out = 'test-results/native/shortcuts'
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
function Get-InputValue($name) {
  return (Find-UxElement $main $name 6).GetCurrentPattern($V).Current.Value
}
function Get-Labels {
  return $main.FindAll($T::Descendants,[System.Windows.Automation.Condition]::TrueCondition) | ForEach-Object { $_.Current.Name }
}
function Get-RowSelection($word) {
  $items=$main.FindAll($T::Descendants, (New-Object $C($A::NameProperty, $word)))
  $row=$items | Where-Object {$_.Current.ControlType.ProgrammaticName -eq 'ControlType.ListItem'} | Select-Object -First 1
  if (!$row) {throw "未找到词本行 $word"}
  return $row.GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern)
}
function Invoke-QueryMenuItem($name) {
  $stop=(Get-Date).AddSeconds(6)
  do {
    $hosts = $A::RootElement.FindAll($T::Children, (New-Object $C($A::ProcessIdProperty, $p.Id)))
    foreach($popup in $hosts) {
      try {
        $entry=Find-UxElement $popup $name 0
        if($entry) {
          $entry.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
          Start-Sleep -Milliseconds 400
          return
        }
      } catch [System.Windows.Automation.ElementNotAvailableException] { }
    }
    Start-Sleep -Milliseconds 100
  }while((Get-Date) -lt $stop)
  throw "查询菜单中没有 $name"
}
function Wait-ReviewReady {
  [void](Find-UxElement $main '显示答案（空格）' 8)
}
try {
  $main = Get-UxWindow $p 'FloWord' 30
  $scale = [UiShot]::GetDpiForWindow([IntPtr]$main.Current.NativeWindowHandle) / 96.0
  Start-Sleep -Seconds 2
  [void](Invoke-UxCommand @{type='resize-main';width=[int](950*$scale);height=[int](760*$scale)})
  Open-UxPage 'lookup' 'river'
  Open-UxPage 'lookup' 'book'
  Open-UxPage 'lookup' 'forest'
  Invoke-UxButton $main '上一条查询'
  $one=Get-InputValue '查词或翻译输入'
  Invoke-UxButton $main '上一条查询'
  $two=Get-InputValue '查词或翻译输入'
  Add-UxCheck '连续查词可以逐条返回，不会反复跳回同一个词' ($one -eq 'book' -and $two -eq 'river' -and !(Find-UxElement $main '上一条查询').Current.IsEnabled) "$one / $two"
  Invoke-UxButton $main '下一条查询'
  $forward=Get-InputValue '查词或翻译输入'
  Add-UxCheck '返回之后可以前进，历史浏览不打乱顺序' ($forward -eq 'book') $forward
  Save-UxShot $main 'lookup-back'
  (Find-UxElement $main '查词或翻译输入').GetCurrentPattern($V).SetValue('I want to keep this draft')
  Start-Sleep -Milliseconds 240
  Invoke-UxButton $main '上一条查询'
  $last=Get-InputValue '查词或翻译输入'
  Invoke-UxButton $main '下一条查询'
  $draft=Get-InputValue '查词或翻译输入'
  Add-UxCheck '回看上一条后可回到未提交的草稿' ($last -eq 'forest' -and $draft -ceq 'I want to keep this draft' -and !(Find-UxElement $main '下一条查询').Current.IsEnabled) $draft
  [void](Invoke-UxCommand @{type='resize-main';width=[int](560*$scale);height=[int](480*$scale)})
  Start-Sleep -Milliseconds 400
  $inside=@('上一条查询','下一条查询','本次查询','查询模式') | ForEach-Object {
    $rect=(Find-UxElement $main $_).Current.BoundingRectangle
    $rect.Width -gt 0 -and $main.Current.BoundingRectangle.Contains($rect)
  }
  Add-UxCheck '小窗口能完整显示查词历史和模式控件' ($inside -notcontains $false) '560 × 480'
  Save-UxShot $main 'lookup-small'
  Invoke-UxButton $main '本次查询'
  Invoke-QueryMenuItem '历史查询 river'
  $chosen=Get-InputValue '查词或翻译输入'
  Invoke-UxButton $main '本次查询'
  Invoke-QueryMenuItem '回到未提交的输入'
  $restored=Get-InputValue '查词或翻译输入'
  Add-UxCheck '从历史菜单打开旧查询也能直接回到未发的草稿' ($chosen -eq 'river' -and $restored -ceq $draft) "$chosen / $restored"
  [void](Invoke-UxCommand @{type='resize-main';width=[int](990*$scale);height=[int](790*$scale)})
  $items=@(
    @{word='river';zh='河流';line='The river flows through town.';tag='dayone'},
    @{word='book';zh='图书';line='The book is on the desk.';tag='daytwo'},
    @{word='forest';zh='森林';line='We walked into the forest.';tag='dayone'},
    @{word='bridge';zh='桥梁';line='The bridge is quite long.';tag='daytwo'}
  )
  $step=0
  foreach ($item in $items) {
    $step++
    $response=Invoke-UxCommand @{type='engine';message=@{type='FLOWWORD_BOOK_SAVE';entry=@{kind='word';text=$item.word;translation=$item.zh;language='en';tags=@($item.tag);contexts=@(@{sentence=$item.line;url='https://fixture.test/learn';time=$step;title='Reading lab'})}}}
    if (!$response.ok) {throw $response.error}
  }
  [void](Invoke-UxCommand @{type='engine';message=@{type='FLOWWORD_REVIEW_GRADE';id='word:river';grade='easy'}})
  [void](Invoke-UxCommand @{type='engine';message=@{type='FLOWWORD_BOOK_BATCH';ids=@('word:river');patch=@{status='mastered'}}})
  $entry=Get-UxEntry 'river'
  $before=$entry.review | ConvertTo-Json -Compress -Depth 7
  Open-UxPage 'wordbook'
  [void](Find-UxElement $main '练习本页')
  (Find-UxElement $main '搜索单词本').GetCurrentPattern($V).SetValue('dayone')
  Start-Sleep -Milliseconds 900
  $labels=Get-Labels
  Add-UxCheck '筛选后练习页只包含匹配结果' ($labels -contains 'river' -and $labels -contains 'forest' -and $labels -notcontains 'book') 'dayone'
  Save-UxShot $main 'filtered-book'
  Invoke-UxButton $main '练习本页'
  Wait-ReviewReady
  $labels=Get-Labels
  Add-UxCheck '包含已掌握词条也可以按筛选范围练习' (($labels -join ' ') -match '自由练习\s+1 / 2' -and $labels -contains $items[0].line) '1 / 2 river'
  Invoke-UxButton $main '显示答案（空格）'
  Invoke-UxButton $main '再试这条'
  Wait-ReviewReady
  $labels=Get-Labels
  Add-UxCheck '再试时留在原句并隐藏答案' ($labels -contains $items[0].line -and $labels -notcontains '河流' -and ($labels -join ' ') -match '自由练习\s+1 / 2') 'river'
  Invoke-UxButton $main '显示答案（空格）'
  Invoke-UxButton $main '下一条'
  $labels=Get-Labels
  Add-UxCheck '练习本页遵循当前排序，第二条准确' ($labels -contains $items[2].line -and ($labels -join ' ') -match '自由练习\s+2 / 2') 'forest'
  Open-UxPage 'wordbook'
  (Find-UxElement $main '搜索单词本').GetCurrentPattern($V).SetValue('')
  Start-Sleep -Milliseconds 800
  (Get-RowSelection 'book').Select()
  (Get-RowSelection 'river').AddToSelection()
  [void](Find-UxElement $main '练习所选' 5)
  $labels=Get-Labels
  Add-UxCheck '多选预览会列出两个目标原句，避免练错' ($labels -contains $items[0].line -and $labels -contains $items[1].line -and $labels -notcontains $items[2].line) 'river / book'
  Save-UxShot $main 'selected-book'
  Invoke-UxButton $main '练习所选'
  Wait-ReviewReady
  $labels=Get-Labels
  Add-UxCheck '多选后仅练选中的两项，按列表顺序开始' ($labels -contains $items[0].line -and ($labels -join ' ') -match '自由练习\s+1 / 2') 'river'
  (Find-UxElement $main '原句听写').GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern).Toggle()
  $normal=Find-UxElement $main '听原句'
  $slow=Find-UxElement $main '慢速重听'
  $hotkeys=@($normal.Current.AcceleratorKey,$slow.Current.AcceleratorKey)
  Add-UxCheck '听写界面标注普通与慢速重听快捷键' ($hotkeys[0] -match 'Ctrl.*R' -and $hotkeys[1] -match 'Ctrl.*Shift.*R') "$($hotkeys -join ' / ')"
  Save-UxShot $main 'dictation-shortcuts'
  (Find-UxElement $main '听写原句输入').GetCurrentPattern($V).SetValue('river')
  Invoke-UxButton $main '核对听写'
  Save-UxShot $main 'retry-now'
  Invoke-UxButton $main '再试这条'
  $retry=Get-InputValue '听写原句输入'
  Add-UxCheck '重做听写后，清空旧答案并保持听写模式' (!$retry -and (Get-Labels) -notcontains $items[0].line) '输入框为空'
  Invoke-UxButton $main '查看原句'
  Invoke-UxButton $main '下一条'
  Invoke-UxButton $main '查看原句'
  $labels=Get-Labels
  Add-UxCheck '忽略未选中的中间词条' ($labels -contains $items[1].line -and ($labels -join ' ') -match '自由练习\s+2 / 2') 'book'
  Invoke-UxButton $main '完成练习'
  $after=Get-UxEntry 'river'
  Add-UxCheck '练习完成保持掌握状态、评分、到期时间和原有数据' ($after.status -eq 'mastered' -and ($after.review|ConvertTo-Json -Compress -Depth 7) -ceq $before -and !(Get-UxEntry 'book').review) $after.status
  Open-UxPage 'settings' 'update'
  $build=Get-Labels | Where-Object { $_ -match 'FloWord 原生版.+构建 [a-f0-9]{8}' } | Select-Object -First 1
  Add-UxCheck '关于页展示本机构建标识，不依赖版本号变化' ($null -ne $build) $build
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
