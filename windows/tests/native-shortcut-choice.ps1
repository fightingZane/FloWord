# 只在临时资料与模拟热键后端测试，绝不向前台应用发送按键或实际截屏。
param(
  [string]$Exe = '',
  [string]$Out = 'test-results/native/hotkey-choice'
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
[IO.File]::WriteAllText((Join-Path $Data 'settings.json'), '{"native.onboarded":true,"native.theme":"dark","desktopShortcuts":{"capture":"Control+Q","toggle-playback":"Control+F1","repeat-sentence":"Control+F2","translate-clipboard":"Control+R","silent-ocr":"Control+E"},"flowword.onlineTranslation.v1":false}', [Text.UTF8Encoding]::new($false))
$env:FLOWWORD_NATIVE_DATA = $Data
$env:FLOWWORD_NATIVE_TEST = '1'
$env:FLOWWORD_NATIVE_SYNTHETIC_INPUT = '1'
$env:FLOWWORD_NATIVE_NO_ACTIVATE = '1'
$env:FLOWWORD_NATIVE_TEST_SIGNAL = $SignalName

$env:FLOWWORD_NATIVE_TEST_HOTKEYS='isolated'
$checks = [Collections.Generic.List[object]]::new()
$V = [System.Windows.Automation.ValuePattern]::Pattern
function Read-Key($name='toggle-playback') { return (Find-UxElement $main ("快捷键 "+$name)).GetCurrentPattern($V).Current.Value }
function Open-Choice { Invoke-UxButton $main '自定义暂停 / 继续视频' }
function Set-Name($text) {
  $inputBox=Find-UxElement $main '自定义按键名称'
  $inputBox.GetCurrentPattern($V).SetValue($text)
  Start-Sleep -Milliseconds 140
}
function Request-Shortcut($text) {
  Open-Choice
  Set-Name $text
  Invoke-UxButton $main '应用快捷键'
}
function Read-Stored {
  return (Get-Content -LiteralPath (Join-Path $Data 'settings.json') -Raw -Encoding UTF8 |ConvertFrom-Json).desktopShortcuts
}
try {
  $p=Start-Process -FilePath $Exe -WindowStyle Hidden -PassThru
  $main=Get-UxWindow $p 'FloWord' 30
  Start-Sleep -Seconds 2
  [void](Invoke-UxCommand @{type='resize-main';width=1510;height=1125})
  Open-UxPage 'settings' 'hotkeys'
  $initial=Read-Key
  Add-UxCheck '保留已设的 Ctrl + F1' ($initial -eq 'Ctrl + F1') $initial
  Save-UxShot $main 'hotkey-list'
  Open-Choice
  Invoke-UxButton $main '选择 F1'
  Save-UxShot $main 'hotkey-pick'
  Invoke-UxButton $main '应用快捷键'
  $single=Read-Key
  Add-UxCheck '可以直接选用 F1 不强制添加修饰键' ($single -eq 'F1' -and (Read-Stored).'toggle-playback' -eq 'F1') $single
  Request-Shortcut 'Shift+F8'
  Add-UxCheck '可只使用 Shift 加功能键' ((Read-Key) -eq 'Shift + F8') (Read-Key)
  Request-Shortcut 'CTRL+F2'
  Add-UxCheck '与重听冲突时新旧两项均保持原值' ((Read-Key) -eq 'Shift + F8' -and (Read-Key 'repeat-sentence') -eq 'Ctrl + F2') (Read-Key)
  Request-Shortcut 'Q'
  [void](Find-UxElement $main '仍然使用')
  Save-UxShot $main 'hotkey-consent'
  Invoke-UxButton $main '取消'
  Add-UxCheck '取消单字母确认时原快捷键不变' ((Read-Key) -eq 'Shift + F8') (Read-Key)
  Request-Shortcut 'Q'
  Invoke-UxButton $main '仍然使用'
  Add-UxCheck '确认后允许单字母，保留框选原有的 Ctrl + Q' ((Read-Key) -eq 'Q' -and (Read-Key 'capture') -eq 'Ctrl + Q') (Read-Key)
  Open-Choice
  Invoke-UxButton $main '停用'
  Add-UxCheck '可单独停用任意一项' ((Read-Key) -eq '未设置' -and (Read-Stored).'toggle-playback' -ceq '') (Read-Key)
  Open-Choice
  Set-Name 'A+B'
  Add-UxCheck '拒绝两个主键，不静默取最后一个键' (!(Find-UxElement $main '应用快捷键').Current.IsEnabled) 'A+B'
  Set-Name 'Shift'
  Add-UxCheck '只有修饰键时不允许应用' (!(Find-UxElement $main '应用快捷键').Current.IsEnabled) 'Shift'
  Invoke-UxButton $main '恢复默认快捷键'
  Invoke-UxButton $main '应用快捷键'
  Add-UxCheck '单独恢复这一项的默认快捷键' ((Read-Key) -eq 'Ctrl + Alt + F8') (Read-Key)
  Request-Shortcut 'Alt + NumPad1'
  Add-UxCheck '保留小键盘和主键盘数字区别' ((Read-Key) -eq 'Alt + Num1') (Read-Key)
  Request-Shortcut 'F1'
  [void](Invoke-UxCommand @{type='quit'})
  if (!$p.WaitForExit(12000)) {throw '隔离实例没有正常退出'}
  $p=Start-Process -FilePath $Exe -WindowStyle Hidden -PassThru
  $main=Get-UxWindow $p 'FloWord' 30
  Start-Sleep -Seconds 2
  Open-UxPage 'settings' 'hotkeys'
  Add-UxCheck '重新打开仍选中 F1，其他快捷键未变' ((Read-Key) -eq 'F1' -and (Read-Key 'silent-ocr') -eq 'Ctrl + E') (Read-Key)
  Save-UxShot $main 'hotkey-final'
  # 旧快捷键被外部占用时，不能让回退键盖住另一项用户指定的按键。
  [void](Invoke-UxCommand @{type='quit'})
  if (!$p.WaitForExit(12000)){throw '模拟启动冲突前未能退出'}
  $env:FLOWWORD_NATIVE_TEST_BUSY_KEY='F1'
  $prefs=Get-Content (Join-Path $Data 'settings.json') -Raw -Encoding utf8 |ConvertFrom-Json
  $prefs.desktopShortcuts.capture='F1'
  $prefs.desktopShortcuts.'toggle-playback'='Control+Q'
  [IO.File]::WriteAllText((Join-Path $Data 'settings.json'), ($prefs |ConvertTo-Json -Depth 10),[Text.UTF8Encoding]::new($false))
  $p=Start-Process -FilePath $Exe -WindowStyle Hidden -PassThru
  $main=Get-UxWindow $p 'FloWord' 30
  Start-Sleep -Seconds 2
  Open-UxPage 'settings' 'hotkeys'
  Add-UxCheck '外部占用时不抢走另一动作的自选快捷键，也不覆盖磁盘' ((Read-Key 'capture') -eq '未设置' -and (Read-Key) -eq 'Ctrl + Q' -and (Read-Stored).capture -eq 'F1') (Read-Key)
  Request-Shortcut 'F7'
  Request-Shortcut 'F1'
  Add-UxCheck '外部冲突保留原来的有效绑定' ((Read-Key) -eq 'F7' -and (Read-Stored).'toggle-playback' -eq 'F7') (Read-Key)
  [void](Invoke-UxCommand @{type='quit'})
  if (!$p.WaitForExit(12000)){throw '模拟回退前未能退出'}
  $p=Start-Process -FilePath $Exe -WindowStyle Hidden -PassThru
  $main=Get-UxWindow $p 'FloWord' 30
  Start-Sleep -Seconds 2
  Open-UxPage 'settings' 'hotkeys'
  Add-UxCheck '临时回退时不偷偷修改用户原配置' ((Read-Key 'capture') -eq 'Ctrl + Q' -and (Read-Stored).capture -eq 'F1') (Read-Key 'capture')
  Invoke-UxButton $main '自定义框选屏幕翻译'
  Invoke-UxButton $main '恢复默认快捷键'
  Invoke-UxButton $main '应用快捷键'
  Add-UxCheck '显式恢复默认后正确持久化' ((Read-Stored).capture -eq 'Control+Q') (Read-Stored).capture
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
