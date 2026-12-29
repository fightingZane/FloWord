# 界面截图核对脚本（隔离实例、不抢键盘焦点）：覆盖深浅两套主题 × 宽/窄两种窗口宽度 × 全部主页面 + 设置搜索 + 深色浮动窗口
param(
  [string]$Exe = '',
  [string]$Out = 'test-results/native/ui'
)
$ErrorActionPreference = 'Stop'
if (-not $Exe) {
  $debugExe = Join-Path $PSScriptRoot '..\FlowWord\bin\x64\Debug\net10.0-windows10.0.19041.0\win-x64\FlowWord.exe'
  $pubExe = Join-Path $PSScriptRoot '..\publish\FlowWord.exe'
  $Exe = if (Test-Path $debugExe) { (Resolve-Path $debugExe).Path } else { (Resolve-Path $pubExe).Path }
}
$Out = [IO.Path]::GetFullPath($Out)
$Data = Join-Path ([IO.Path]::GetTempPath()) ("flowword-ui-shots-" + [Guid]::NewGuid().ToString('N').Substring(0, 8))
$SignalName = "FlowWord.Native.UiShots." + [Guid]::NewGuid().ToString('N')

. (Join-Path $PSScriptRoot 'native-ui-helpers.ps1')

New-Item -ItemType Directory -Force $Out, $Data | Out-Null
[IO.File]::WriteAllText((Join-Path $Data 'settings.json'), '{"native.onboarded":true,"native.theme":"light"}', [Text.UTF8Encoding]::new($false))
$env:FLOWWORD_NATIVE_DATA = $Data
$env:FLOWWORD_NATIVE_TEST = '1'
$env:FLOWWORD_NATIVE_SYNTHETIC_INPUT = '1'
$env:FLOWWORD_NATIVE_NO_ACTIVATE = '1'
$env:FLOWWORD_NATIVE_TEST_SIGNAL = $SignalName

$p = Start-Process -FilePath $Exe -WindowStyle Hidden -PassThru
$count = 0
try {
  $main = Get-UxWindow $p 'FloWord' 30
  $h = [IntPtr]$main.Current.NativeWindowHandle
  Start-Sleep -Seconds 2
  $dpi = [UiShot]::GetDpiForWindow($h); $scale = if ($dpi -gt 0) { $dpi / 96.0 } else { 1.0 }

  # 写入几条样例词句，确保单词本与复习页内容完整
  $now = [DateTimeOffset]::UtcNow.ToUnixTimeMilliseconds()
  foreach ($sample in @(
    @{ kind = 'word'; text = 'resilient'; lemma = 'resilient'; translation = '有韧性的；能迅速恢复的'; partOfSpeech = '形容词'; examTags = @('六级'); tags = @('样例'); createdAt = $now; updatedAt = $now; contexts = @() },
    @{ kind = 'phrase'; text = 'carry out'; lemma = 'carry out'; translation = '执行；实施'; partOfSpeech = '短语'; examTags = @('短语动词'); tags = @('样例'); createdAt = $now; updatedAt = $now; contexts = @() },
    @{ kind = 'sentence'; text = 'It is the details that matter.'; lemma = 'It is the details that matter.'; translation = '真正重要的是细节。'; partOfSpeech = '句子'; examTags = @('语法结构'); tags = @('样例'); createdAt = $now; updatedAt = $now; contexts = @() }
  )) {
    [void](Invoke-UxCommand @{ type = 'engine'; message = @{ type = 'FLOWWORD_BOOK_SAVE'; entry = $sample } })
  }

  $pages = @('home', 'lookup', 'wordbook', 'review', 'video', 'screen', 'settings', 'help')
  $widths = @(
    @{ tag = 'wide'; w = [int][Math]::Round(1112 * $scale); h = [int][Math]::Round(791 * $scale) },
    @{ tag = 'narrow'; w = [int][Math]::Round(741 * $scale); h = [int][Math]::Round(760 * $scale) }
  )

  foreach ($theme in @('light', 'dark')) {
    [void](Invoke-UxCommand @{ type = 'theme'; value = $theme })
    foreach ($sz in $widths) {
      # 连续设两次窗口尺寸，避免跨 DPI 时系统二次缩放
      [void](Invoke-UxCommand @{ type = 'resize-main'; width = $sz.w; height = $sz.h })
      [void](Invoke-UxCommand @{ type = 'resize-main'; width = $sz.w; height = $sz.h })
      foreach ($pg in $pages) {
        $paramValue = if ($pg -eq 'lookup') { 'resilient' } else { $null }
        [void](Invoke-UxCommand @{ type = 'open'; page = $pg; parameter = $paramValue }); Start-Sleep -Milliseconds 350
        $file = Join-Path $Out "$theme-$($sz.tag)-$pg.png"
        [void][UiShot]::Save($h, $file)
        $count++
      }
    }
  }

  # 深色宽屏下验证设置页跨分类搜索（用 UIA ValuePattern 直接填值，不模拟键盘）
  [void](Invoke-UxCommand @{ type = 'resize-main'; width = [int][Math]::Round(1112 * $scale); height = [int][Math]::Round(791 * $scale) })
  [void](Invoke-UxCommand @{ type = 'open'; page = 'settings' }); Start-Sleep -Milliseconds 350
  $searchBox = Find-UxElement $main '搜索设置' 10
  $edit = $searchBox.FindFirst($T::Descendants, (New-Object $C($A::IsValuePatternAvailableProperty, $true)))
  if (-not $edit) { $edit = $searchBox }
  $vp = $edit.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern)
  foreach ($pair in @(
    @{ q = '快捷'; name = 'dark-search-hotkey.png' },
    @{ q = '字幕'; name = 'dark-search-subtitle.png' },
    @{ q = '更新'; name = 'dark-search-update.png' },
    @{ q = '不存在的词xyz'; name = 'dark-search-empty.png' }
  )) {
    $vp.SetValue($pair.q); Start-Sleep -Milliseconds 300
    [void][UiShot]::Save($h, (Join-Path $Out $pair.name))
    $count++
  }
  $vp.SetValue('')

  # 深色主题浮动窗口核对（悬停查词卡 + 划词工具条 + 划词卡）
  [void](Invoke-UxCommand @{ type = 'hover-show'; word = 'resilient'; x = 320; y = 320 })
  $hoverWin = Get-UxWindow $p 'FloWord 查词' 10
  [void][UiShot]::Save([IntPtr]$hoverWin.Current.NativeWindowHandle, (Join-Path $Out 'dark-float-hover.png')); $count++

  [void](Invoke-UxCommand @{ type = 'select'; text = 'It is the details that matter.'; x = 360; y = 360 })
  $barWin = Get-UxWindow $p 'FloWord 划词' 10
  [void][UiShot]::Save([IntPtr]$barWin.Current.NativeWindowHandle, (Join-Path $Out 'dark-float-bar.png')); $count++

  [void](Invoke-UxCommand @{ type = 'bar-translate' })
  $cardWin = Get-UxWindow $p 'FloWord 卡片' 10
  [void][UiShot]::Save([IntPtr]$cardWin.Current.NativeWindowHandle, (Join-Path $Out 'dark-float-card.png')); $count++
  [void](Invoke-UxCommand @{ type = 'selection-close' })

  "PASS ui-shots: 已产出 $count 张截图到 $Out"
} finally {
  if ($p -and -not $p.HasExited) { Stop-Process -Id $p.Id -Force }
  Remove-Item -Recurse -Force $Data -ErrorAction SilentlyContinue
}
