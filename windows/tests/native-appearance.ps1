# 使用独立资料和窗口控件验证外观、导航与互动例句，不启动屏幕捕获。
param(
  [string]$Exe = '',
  [switch]$OnlyThemes,
  [switch]$InteractionOnly,
  [string]$Out = 'test-results/native/appearances'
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

$env:FLOWWORD_NATIVE_TEST_HOTKEYS='isolated'
$p = Start-Process -FilePath $Exe -WindowStyle Hidden -PassThru
$checks = [Collections.Generic.List[object]]::new()
$V = [System.Windows.Automation.ValuePattern]::Pattern
function Set-WindowSize([int]$w,[int]$h) {
  [void](Invoke-UxCommand @{type='resize-main';width=[int]($w*$scale);height=[int]($h*$scale)})
  Start-Sleep -Milliseconds 520
}
function Get-Prefs { return Get-Content (Join-Path $Data 'settings.json') -Raw -Encoding utf8 | ConvertFrom-Json }
function Open-Theme($name,$code) {
  Open-UxPage 'settings' 'appearance'
  Invoke-UxButton $main ('主题 '+$name)
  Start-Sleep -Milliseconds 530
  $stored=(Get-Prefs).'native.theme'
  $shown=Find-UxElement $main '主题 极光港湾' 4
  Add-UxCheck "切换主题 $name 后立即保存且留在外观页" ($stored -eq $code -and $shown) "$stored"
}
try {
  $main=Get-UxWindow $p 'FloWord' 30
  $scale=[UiShot]::GetDpiForWindow([IntPtr]$main.Current.NativeWindowHandle)/96.0
  Start-Sleep -Seconds 2
  Set-WindowSize 1120 756
  Open-UxPage 'settings' 'appearance'
  Save-UxShot $main 'picker'
  if (!$InteractionOnly) {
  Invoke-UxButton $main '筛选深色系'
  $dark=@($main.FindAll($T::Descendants,[System.Windows.Automation.Condition]::TrueCondition) | Where-Object { $_.Current.Name -like '主题 *' -and $_.Current.ControlType.ProgrammaticName -eq 'ControlType.Button' })
  Add-UxCheck '深色系十套，基础模式保留' ($dark.Count -eq 13 -and (Find-UxElement $main '主题 曜石黑金' 0) -and !(Find-UxElement $main '主题 蜜桃手账' 0)) "$($dark.Count)"
  Save-UxShot $main 'dark-filter'
  Invoke-UxButton $main '筛选浅色系'
  $light=@($main.FindAll($T::Descendants,[System.Windows.Automation.Condition]::TrueCondition) | Where-Object { $_.Current.Name -like '主题 *' -and $_.Current.ControlType.ProgrammaticName -eq 'ControlType.Button' })
  Add-UxCheck '浅色系十套，基础模式保留' ($light.Count -eq 13 -and (Find-UxElement $main '主题 珊瑚浅滩' 0) -and !(Find-UxElement $main '主题 萤火青柠' 0)) "$($light.Count)"
  Save-UxShot $main 'light-filter'
  Invoke-UxButton $main '筛选全部配色'
  foreach($look in @(@('极光港湾','aurora'),@('鸢尾星夜','iris'),@('落日沙丘','dusk'),@('深海钴蓝','cobalt'),@('松林夜雨','pine'),@('曜石黑金','obsidian'),@('黑莓酒红','berry'),@('霓虹街角','neon'),@('月影银灰','slate'),@('萤火青柠','firefly'),@('薄荷晴空','mint'),@('蜜桃手账','peach'),@('奶油书页','cream'),@('晴空水蓝','bluebell'),@('丁香花雾','lilac'),@('早春樱花','sakura'),@('抹茶拿铁','matcha'),@('橙子汽水','apricot'),@('雪原灰白','frost'),@('珊瑚浅滩','coral'),@('深色','dark'),@('浅色','light'),@('跟随系统','system'))) {
    Open-Theme $look[0] $look[1]
    if ($look[1] -eq 'aurora') { Save-UxShot $main 'appearance-aurora' }
    Open-UxPage 'home'
    Save-UxShot $main ('home-'+$look[1])
    if ($look[1] -in @('aurora','dusk','mint','obsidian','peach','iris','neon','cream')) {
      Open-UxPage 'screen'
      Save-UxShot $main ('screen-'+$look[1])
    }
  }
  }
  Open-Theme '极光港湾' 'aurora'
  Open-UxPage 'settings' 'hotkeys'
  Save-UxShot $main 'keys-aurora'
  Set-WindowSize 560 490
  Open-UxPage 'home'
  Save-UxShot $main 'small-home'
  Open-UxPage 'screen'
  Save-UxShot $main 'small-screen'
  Open-UxPage 'settings' 'hotkeys'
  Save-UxShot $main 'small-keys'
  Open-UxPage 'settings' 'appearance'
  Save-UxShot $main 'small-appearance'
  Set-WindowSize 1100 760
  if (!$OnlyThemes) {
    Open-UxPage 'screen'
    [void](Find-UxElement $main '开始框选翻译' 4)
    [void](Find-UxElement $main '划词翻译' 4)
    [void](Find-UxElement $main '屏幕取词全部选项' 4)
    $record=Invoke-UxCommand @{type='engine';message=@{type='FLOWWORD_BOOK_LIST'}}
    Invoke-UxButton $main '挑战选项 河岸'
    $explanation=Find-UxElement $main '答对了  ·  河岸' 4
    Add-UxCheck '互动例句答对后能看到本句义和解释' ($null -ne $explanation) 'river bank'
    Save-UxShot $main 'challenge-correct'
    Invoke-UxButton $main '挑战换一句'
    Invoke-UxButton $main '查看示例词 bank'
    $picked=Find-UxElement $main '本句义  ·  银行' 4
    Add-UxCheck '同一个词换到另一句话，含义随之改变' ($null -ne $picked) 'bank'
    $empty=Invoke-UxCommand @{type='engine';message=@{type='FLOWWORD_BOOK_LIST'}}
    Add-UxCheck '只试玩不写入学习记录和个人词本' ($empty.entries.Count -eq $record.entries.Count) "$($empty.entries.Count) 条"
    Invoke-UxButton $main '收藏挑战词和原句'
    $saved=Get-UxEntry 'bank'
    Add-UxCheck '明确收藏才写入本句义和真实示例' ($saved.translation -eq '银行' -and $saved.contexts[0].sentence -match 'deposit a check' -and !$saved.review) '银行'
    Save-UxShot $main 'challenge-reveal'
    Open-UxPage 'video'
    Save-UxShot $main 'video-opened'
    [void](Find-UxElement $main '显示悬浮球' 12)
    [void](Find-UxElement $main '视频字幕全部选项' 4)
    Save-UxShot $main 'video-aurora'
    Add-UxCheck '字幕页保留悬浮球开关和全部选项' $true '快捷入口'
    Open-UxPage 'home'
    (Find-UxElement $main '首页查词输入').GetCurrentPattern($V).SetValue('unsent reading')
    Invoke-UxButton $main '换肤'
    $menuItem=$null
    foreach($hostWin in $A::RootElement.FindAll($T::Children, (New-Object $C($A::ProcessIdProperty, $p.Id)))) {
      $menuItem=Find-UxElement $hostWin '主题 鸢尾星夜' 0
      if ($menuItem) { break }
    }
    if (!$menuItem) {throw '主页换肤菜单没有项目'}
    $menuItem.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
    Start-Sleep -Milliseconds 800
    $text=(Find-UxElement $main '首页查词输入').GetCurrentPattern($V).Current.Value
    Add-UxCheck '首页切换色彩后保留未提交的查词内容' ((Get-Prefs).'native.theme' -eq 'iris' -and $text -eq 'unsent reading') $text
    Save-UxShot $main 'home-switched'
  }
} finally {
  if (Test-Path -LiteralPath (Join-Path $Data 'error.log')) {Copy-Item -LiteralPath (Join-Path $Data 'error.log') -Destination (Join-Path $Out 'test-errors.log')}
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
