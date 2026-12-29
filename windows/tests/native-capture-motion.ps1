# 反复把合成图片送入原生框选流程，记录交接耗时、原文和关窗后的资源。全程不模拟键鼠。
param(
  [string]$Exe = '',
  [string]$Out = 'test-results/native/capture-motion',
  [ValidateRange(1, 1000)][int]$Samples = 6,
  [switch]$Lifecycle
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
  Start-Sleep -Seconds 2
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
  $metrics = @()
  $readings = @()
  if ($Lifecycle) {
    $readings += Invoke-UxCommand @{type='window-stats';collect=$true}
  }
  for ($i=0;$i -lt $Samples;$i++) {
    $capture = Invoke-UxCommand @{type='capture-fixture';image=$image;measureMotion=$true} 50
    if (!$capture.ok -or !$capture.motion) { throw '未能记录框选交接耗时' }
    $m=$capture.motion
    $measure=[ordered]@{sample=$i; handoff=$m.handoffMs; overlayMs=$capture.overlayMs; ocrMs=$capture.ocrMs; frames=$m.frames; phases=$m.phases; animations=$m.animations; bounds=$capture.cardBounds; text=$capture.text}
    $metrics += $measure
    $expected = 'Join us for Rubber Duck Thursdays! A lighthearted and informal stream where we work on some projects and do some live coding.'
    Add-UxCheck "框选 $i 交接完成且原文完整" (!$capture.overlayOpen -and $capture.text -ceq $expected) "$($m.handoffMs) ms"
    if ($i -eq 0 -or $i -eq $Samples-1) { Save-UxShot (Get-UxWindow $p 'FloWord 框选翻译' 6) "motion-$i" }
    $close=Invoke-UxCommand @{type='result-pin-close'}
    if (!$close.ok) { throw '框选结果卡未正常关闭' }
    Start-Sleep -Milliseconds 150
    if ($Lifecycle -and (($i+1) % 4 -eq 0 -or $i+1 -eq $Samples)) {
      $reading=Invoke-UxCommand @{type='window-stats';collect=$true}
      for ($retry=0; $retry -lt 2 -and ($reading.retained -or $reading.images -or $reading.views); $retry++) {
        $reading=Invoke-UxCommand @{type='window-stats';collect=$true}
      }
      $readings += $reading
      Write-Host "释放后窗口 $($reading.open)，卡片 $($reading.retained)，内容 $($reading.views)，图片 $($reading.images)，句柄 $($reading.handles)，USER $($reading.user)，GDI $($reading.gdi)"
      [IO.File]::WriteAllText((Join-Path $Out 'lifecycle.json'), (ConvertTo-Json -InputObject $readings -Depth 6), [Text.UTF8Encoding]::new($false))
    }
  }
  if ($Lifecycle) {
    $closed = @($readings | Select-Object -Skip 1)
    $invalid = @($closed | Where-Object { !$_.ok -or $_.open -ne 0 -or $_.retained -ne 0 -or $_.images -ne 0 -or $_.views -ne 0 })
    Add-UxCheck '关窗后结果卡、原文视图和截图像素均可回收' ($invalid.Count -eq 0) "$($invalid.Count) / $($closed.Count) 组残留"
    if ($Samples -ge 12) {
      # 从首组热身后计算，允许系统主题、字体及窗口装饰的少量变化。
      $gdiDelta = $closed[-1].gdi - $closed[0].gdi
      $handleDelta = $closed[-1].handles - $closed[0].handles
      Add-UxCheck '连续框选后系统句柄数量稳定' ($closed[0].gdi -gt 0 -and $gdiDelta -le 32 -and $handleDelta -le 110) "GDI $gdiDelta，句柄 $handleDelta"
    }
  }
  # 两侧窄残笔会被识别成引号、斜杠或额外字母。用合成输入走实际框选和结果卡。
  $edgeImage = Join-Path $Data 'clipped-neighbours.png'
  $bitmap = [Drawing.Bitmap]::new(120,42)
  $drawing = [Drawing.Graphics]::FromImage($bitmap)
  $font = [Drawing.Font]::new('Segoe UI',22,[Drawing.FontStyle]::Regular,[Drawing.GraphicsUnit]::Pixel)
  try {
    $drawing.Clear([Drawing.Color]::FromArgb(28,26,30))
    $drawing.TextRenderingHint = [Drawing.Text.TextRenderingHint]::AntiAliasGridFit
    $drawing.DrawString('notebook',$font,[Drawing.Brushes]::White,9,5)
    foreach ($row in 10,17,24) {
      $drawing.FillRectangle([Drawing.Brushes]::White,0,$row,6,3)
      $drawing.FillRectangle([Drawing.Brushes]::White,114,$row,6,3)
    }
    $bitmap.Save($edgeImage,[Drawing.Imaging.ImageFormat]::Png)
  } finally { $font.Dispose(); $drawing.Dispose(); $bitmap.Dispose() }
  $edge = Invoke-UxCommand @{type='capture-fixture';image=$edgeImage} 30
  Add-UxCheck '框选忽略边缘残笔，保留中间原文' ($edge.ok -and $edge.text -ceq 'notebook') $edge.text
  [IO.File]::WriteAllText((Join-Path $Out 'motion.json'), (ConvertTo-Json -InputObject $metrics -Depth 7), [Text.UTF8Encoding]::new($false))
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
