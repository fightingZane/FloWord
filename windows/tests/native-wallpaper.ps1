# 通过外观页选择合成 PNG，验证本地加载、亮度、出错、重开与恢复。隔离实例不触发系统文件对话框。
param(
  [string]$Exe = '',
  [string]$Out = 'test-results/native/wallpaper'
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
$env:FLOWWORD_NATIVE_TEST_WALLPAPER='1'
$p = Start-Process -FilePath $Exe -WindowStyle Hidden -PassThru
$checks = [Collections.Generic.List[object]]::new()
$V = [System.Windows.Automation.ValuePattern]::Pattern
function Get-StrengthControl {
  [void](Find-UxElement $main '背景可见度' 10)
  return $main.FindAll($T::Descendants, (New-Object $C($A::NameProperty, '背景可见度'))) |
    Where-Object { $_.Current.ControlType.ProgrammaticName -eq 'ControlType.Slider' } | Select-Object -First 1
}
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
  Open-Theme '极光港湾' 'aurora'
  Save-UxShot $main 'before-import'
  $file=Join-Path $Data 'test-background.png'
  $image=[Drawing.Bitmap]::new(3000,1800)
  $g=[Drawing.Graphics]::FromImage($image)
  $paint=New-Object System.Drawing.Drawing2D.LinearGradientBrush([Drawing.Point]::new(0,0),[Drawing.Point]::new(2300,1800),[Drawing.Color]::FromArgb(255,21,104,112),[Drawing.Color]::FromArgb(255,124,53,161))
  try {
    $g.SmoothingMode=[Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.FillRectangle($paint,0,0,3000,1800)
    $g.FillEllipse([Drawing.Brushes]::Moccasin,2170,123,543,543)
    $g.FillEllipse([Drawing.Brushes]::MediumSlateBlue,1270,1075,2900,1600)
    $g.FillEllipse([Drawing.Brushes]::DarkSlateGray,-2200,1000,5250,3200)
    $image.Save($file,[Drawing.Imaging.ImageFormat]::Png)
  } finally { $paint.Dispose();$g.Dispose();$image.Dispose() }
  $hash=(Get-FileHash -LiteralPath $file).Hash
  Invoke-UxButton $main '导入背景'
  $slider=Get-StrengthControl
  $pref=Get-Prefs
  $wall=$pref.'native.wallpaper'
  $path=Join-Path (Join-Path $Data 'Wallpapers') $wall
  Add-UxCheck '本地保存独立副本，设置中不存原路径' ($wall -match '^[a-f0-9]{32}\.png$' -and (Test-Path -LiteralPath $path) -and (Get-FileHash -LiteralPath $file).Hash -eq $hash) '原文件哈希相同'
  $pic=[Drawing.Image]::FromFile($path)
  try { Add-UxCheck '大图保持比例并限制解码后长边' ($pic.Width -eq 2560 -and $pic.Height -eq 1536) "$($pic.Width) × $($pic.Height)" } finally { $pic.Dispose() }
  $range=$slider.GetCurrentPattern([System.Windows.Automation.RangeValuePattern]::Pattern)
  $range.SetValue(39);$range.SetValue(59);$range.SetValue(82)
  Start-Sleep -Milliseconds 800
  $strength=(Get-Prefs).'native.wallpaperStrength'
  Add-UxCheck '连续调整背景可见度只保留最后一次' ($strength -eq 82) $strength
  Save-UxShot $main 'imported'
  Open-UxPage 'home'
  Save-UxShot $main 'home-custom'
  Open-UxPage 'settings' 'appearance'
  [IO.File]::WriteAllText($file,'invalid fixture')
  Invoke-UxButton $main '导入背景'
  Start-Sleep -Milliseconds 400
  Add-UxCheck '损坏图片不会覆盖已选壁纸' ((Get-Prefs).'native.wallpaper' -eq $wall -and (Test-Path -LiteralPath $path)) '保留'
  [void](Invoke-UxCommand @{type='quit'})
  if(!$p.WaitForExit(12000)){throw '测试实例未退出'}
  $p=Start-Process -FilePath $Exe -WindowStyle Hidden -PassThru
  $main=Get-UxWindow $p 'FloWord' 30
  Start-Sleep -Seconds 2
  Open-UxPage 'settings' 'appearance'
  $slider=Get-StrengthControl
  $strength=$slider.GetCurrentPattern([System.Windows.Automation.RangeValuePattern]::Pattern).Current.Value
  Add-UxCheck '原文件不可用时重开仍能显示副本，保留主题和可见度' ($strength -eq 82 -and (Get-Prefs).'native.theme' -eq 'aurora' -and (Get-Prefs).'native.wallpaper' -eq $wall) "$strength"
  Save-UxShot $main 'reopened'
  Invoke-UxButton $main '恢复主题背景'
  Start-Sleep -Milliseconds 450
  Add-UxCheck '一键恢复原有主题，源文件不被删除' (!(Get-Prefs).'native.wallpaper' -and (Get-Prefs).'native.theme' -eq 'aurora' -and (Test-Path -LiteralPath $file) -and !(Find-UxElement $main '背景可见度' 0)) '恢复极光港湾'
  Save-UxShot $main 'restored'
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
