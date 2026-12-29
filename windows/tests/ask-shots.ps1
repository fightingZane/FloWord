# AI 讲解卡截图与状态核对（隔离实例、只认测试钩子的合成输入，不受真实鼠标影响）
# -Mode fake：用本机模拟后端走一遍划词工具条 → 讲解卡 → 逐字生成 → 表格 → 追问 → 停止 → 悬停查词（含词典未收录）→ 深色 → 设置页 / 查词页 / 屏幕取词页
# -Mode real：使用本机 HTTPS 夹具验证真实引擎、流式、取消、缓存、朗读语言解析与多语言 AI 讲解，不调用付费模型
# -Mode motion：在回答生成期间连拍 40 帧（深浅色 × 新开/复用卡），统计底部露底帧数、窗口变高次数与原句行可见性
# -Mode card：只看划词卡（回归）。各步状态写在输出目录的 states.txt
param(
  [string]$Exe = '',
  [string]$Out = 'test-results/native/ask',
  [ValidateSet('fake', 'real', 'card', 'motion')][string]$Mode = 'fake'
)
$ErrorActionPreference = 'Stop'
if (-not $Exe) {
  $debugExe = Join-Path $PSScriptRoot '..\FlowWord\bin\x64\Debug\net10.0-windows10.0.19041.0\win-x64\FlowWord.exe'
  $pubExe = Join-Path $PSScriptRoot '..\publish\FlowWord.exe'
  $Exe = if (Test-Path $debugExe) { (Resolve-Path $debugExe).Path } else { (Resolve-Path $pubExe).Path }
}
$Out = [IO.Path]::GetFullPath($Out)
$Data = Join-Path ([IO.Path]::GetTempPath()) ("flowword-ask-shots-" + [Guid]::NewGuid().ToString('N').Substring(0, 8))
$SignalName = "FlowWord.Native.AskShots." + [Guid]::NewGuid().ToString('N')

Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes, System.Drawing
Add-Type @"
using System; using System.Collections.Generic; using System.Runtime.InteropServices; using System.Drawing; using System.Drawing.Imaging;
public static class UiShot {
  [DllImport("user32.dll")] static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);
  [DllImport("user32.dll")] static extern bool PrintWindow(IntPtr h, IntPtr dc, uint flags);
  [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
  [DllImport("user32.dll")] static extern bool GetClientRect(IntPtr h, out RECT r);
  [DllImport("user32.dll")] static extern bool ClientToScreen(IntPtr h, ref POINT p);
  [DllImport("user32.dll")] public static extern uint GetDpiForWindow(IntPtr h);
  [StructLayout(LayoutKind.Sequential)] public struct RECT { public int L, T, R, B; }
  [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }
  public static void Aware() { SetThreadDpiAwarenessContext(new IntPtr(-4)); }
  public static Bitmap Grab(IntPtr h) {
    RECT r; GetWindowRect(h, out r); int w = r.R - r.L, hh = r.B - r.T; if (w <= 0 || hh <= 0) return null;
    var bmp = new Bitmap(w, hh, PixelFormat.Format32bppArgb);
    using (var g = Graphics.FromImage(bmp)) { var dc = g.GetHdc(); PrintWindow(h, dc, 2); g.ReleaseHdc(dc); }
    return bmp;
  }
  public static string Save(IntPtr h, string path) {
    using (var bmp = Grab(h)) { if (bmp == null) return "empty"; bmp.Save(path, ImageFormat.Png); return bmp.Width + "x" + bmp.Height; }
  }
  public static string SaveClient(IntPtr h, string path) {
    RECT wr, cr; if (!GetWindowRect(h, out wr) || !GetClientRect(h, out cr)) return "empty";
    var pt = new POINT { X = 0, Y = 0 }; ClientToScreen(h, ref pt);
    int cx = Math.Max(0, pt.X - wr.L), cy = Math.Max(0, pt.Y - wr.T), cw = cr.R, ch = cr.B;
    if (cw <= 0 || ch <= 0) return "empty";
    using (var full = Grab(h)) {
      if (full == null) return "empty";
      cw = Math.Min(cw, full.Width - cx); ch = Math.Min(ch, full.Height - cy);
      if (cw <= 0 || ch <= 0) return "empty";
      using (var crop = full.Clone(new Rectangle(cx, cy, cw, ch), PixelFormat.Format32bppArgb)) crop.Save(path, ImageFormat.Png);
      return cw + "x" + ch;
    }
  }
  public static int HeightOf(IntPtr h) { RECT r; return GetWindowRect(h, out r) ? r.B - r.T : 0; }
  public static int[] SampleBg(string pngPath) {
    using (var bmp = new Bitmap(pngPath)) {
      int bot = bmp.Height - 1;
      int x0 = bmp.Width * 30 / 100, x1 = bmp.Width * 70 / 100;
      var rs = new List<int>(); var gs = new List<int>(); var bs = new List<int>();
      for (int y = Math.Max(0, bot - 5); y <= Math.Max(0, bot - 2); y++)
        for (int x = x0; x < x1; x += 3) { var c = bmp.GetPixel(x, y); if (c.A > 200) { rs.Add(c.R); gs.Add(c.G); bs.Add(c.B); } }
      if (rs.Count == 0) return new[] { -1, -1, -1, bot };
      rs.Sort(); gs.Sort(); bs.Sort();
      int m = rs.Count / 2;
      return new[] { rs[m], gs[m], bs[m], bot };
    }
  }
  public static int[] MeasureExposed(string pngPath, int bgR, int bgG, int bgB) {
    using (var bmp = new Bitmap(pngPath)) {
      int bot = bmp.Height - 1;
      int x0 = bmp.Width * 25 / 100, x1 = bmp.Width * 75 / 100;
      int exposed = 0, sampleR = bgR, sampleG = bgG, sampleB = bgB, sampleA = 255;
      for (int y = bot - 1; y >= Math.Max(0, bot - 140); y--) {
        int bad = 0, total = 0;
        for (int x = x0; x < x1; x += 3) {
          var c = bmp.GetPixel(x, y); total++;
          int diff = Math.Max(Math.Abs(c.R - bgR), Math.Max(Math.Abs(c.G - bgG), Math.Abs(c.B - bgB)));
          if (c.A < 200 || diff > 14) { bad++; if (exposed == 0) { sampleR = c.R; sampleG = c.G; sampleB = c.B; sampleA = c.A; } }
        }
        if (total > 0 && bad * 10 >= total * 7) exposed++;
        else break;
      }
      return new[] { exposed, bmp.Height, bot, sampleR, sampleG, sampleB, sampleA };
    }
  }
}
"@ -ReferencedAssemblies System.Drawing
[UiShot]::Aware()

$A = [System.Windows.Automation.AutomationElement]; $C = [System.Windows.Automation.PropertyCondition]; $T = [System.Windows.Automation.TreeScope]
function Find($root, $name, $timeout = 10) {
  $deadline = (Get-Date).AddSeconds($timeout)
  while ((Get-Date) -lt $deadline) {
    $e = $root.FindFirst($T::Descendants, (New-Object $C($A::NameProperty, $name)))
    if ($e) { return $e }
    Start-Sleep -Milliseconds 150
  }
  throw "找不到界面元素：$name"
}
function Window($process, $title, $timeout = 20) {
  $deadline = (Get-Date).AddSeconds($timeout)
  while ((Get-Date) -lt $deadline) {
    $w = $A::RootElement.FindAll($T::Children, (New-Object $C($A::ProcessIdProperty, $process.Id))) | Where-Object { $_.Current.Name -eq $title } | Select-Object -First 1
    if ($w) { return $w }
    Start-Sleep -Milliseconds 150
  }
  throw "找不到窗口：$title"
}
function Hook($command, $timeout = 30) {
  $result = Join-Path $Data 'test-result.json'; Remove-Item $result -ErrorAction SilentlyContinue
  [IO.File]::WriteAllText((Join-Path $Data 'test-command.json'), ($command | ConvertTo-Json -Depth 8 -Compress), [Text.UTF8Encoding]::new($false))
  $signal = [Threading.EventWaitHandle]::OpenExisting($SignalName); [void]$signal.Set()
  $deadline = (Get-Date).AddSeconds($timeout)
  while (-not (Test-Path $result) -and (Get-Date) -lt $deadline) { Start-Sleep -Milliseconds 100 }
  if (-not (Test-Path $result)) { throw "测试命令超时：$($command.type)" }
  return Get-Content $result -Raw -Encoding UTF8 | ConvertFrom-Json
}
New-Item -ItemType Directory -Force $Out, $Data | Out-Null
[IO.File]::WriteAllText((Join-Path $Data 'settings.json'), '{"native.onboarded":true,"native.theme":"light"}', [Text.UTF8Encoding]::new($false))
$env:FLOWWORD_NATIVE_DATA = $Data
$env:FLOWWORD_NATIVE_TEST = '1'
$env:FLOWWORD_NATIVE_NO_ACTIVATE = '1'
$env:FLOWWORD_NATIVE_TEST_SIGNAL = $SignalName
$env:FLOWWORD_EXPLAIN_FAKE = if ($Mode -eq 'real') { '' } else { '1' }
$env:FLOWWORD_NATIVE_SYNTHETIC_INPUT = '1'
$log = Join-Path $Out 'states.txt'
Set-Content $log '' -Encoding UTF8
function Shot($title, $name) { $w = Window $p $title 10; [void][UiShot]::Save([IntPtr]$w.Current.NativeWindowHandle, (Join-Path $Out $name)) }
function Log($label, $value) { ("== $label`n" + ($value | ConvertTo-Json -Depth 8)) | Add-Content $log -Encoding UTF8 }
function Require($condition, $message) { if (-not $condition) { throw $message } }

$fixture = $null
$p = $null
try {
  if ($Mode -eq 'real') {
    $openssl = (Get-Command openssl.exe -ErrorAction SilentlyContinue).Source
    if (-not $openssl) {
      $git = (Get-Command git.exe).Source
      $openssl = Join-Path (Split-Path -Parent (Split-Path -Parent $git)) 'usr\bin\openssl.exe'
    }
    Require (Test-Path -LiteralPath $openssl) '找不到 OpenSSL，无法创建本机测试证书'
    $cert = Join-Path $Data 'fixture.pem'
    $key = Join-Path $Data 'fixture.key'
    $ready = Join-Path $Data 'fixture-port'
    $certArgs = @('req', '-x509', '-newkey', 'rsa:2048', '-nodes', '-days', '1', '-subj', '/CN=127.0.0.1', '-addext', 'subjectAltName=IP:127.0.0.1', '-keyout', ('"' + $key + '"'), '-out', ('"' + $cert + '"'))
    $generated = Start-Process -FilePath $openssl -ArgumentList $certArgs -RedirectStandardError (Join-Path $Data 'openssl.log') -WindowStyle Hidden -Wait -PassThru
    Require ($generated.ExitCode -eq 0) '无法生成临时 HTTPS 测试证书'
    $env:FLOWWORD_NATIVE_TEST_CERT_SHA256 = ((& $openssl x509 -in $cert -noout -fingerprint -sha256) -split '=')[1].Replace(':', '')
    $node = (Get-Command node.exe).Source
    $server = Join-Path $PSScriptRoot 'fixture-server.mjs'
    $fixtureArgs = @($server, '--explain-tls', $cert, $key, $ready) | ForEach-Object { '"' + $_ + '"' }
    $fixture = Start-Process -FilePath $node -ArgumentList $fixtureArgs -WindowStyle Hidden -PassThru
    $deadline = (Get-Date).AddSeconds(10)
    while (-not (Test-Path -LiteralPath $ready) -and -not $fixture.HasExited -and (Get-Date) -lt $deadline) { Start-Sleep -Milliseconds 100 }
    Require (Test-Path -LiteralPath $ready) '本机 HTTPS 夹具未启动'
    $endpoint = "https://127.0.0.1:$(Get-Content -LiteralPath $ready)/chat"
  }

  $p = Start-Process -FilePath $Exe -PassThru
  $main = Window $p 'FloWord' 30
  $h = [IntPtr]$main.Current.NativeWindowHandle
  Start-Sleep -Seconds 3
  $ctx = 'Unlike recurrent networks, the Transformer architecture relies entirely on self-attention to model the whole sentence at once.'
  if ($Mode -eq 'card') {
    [void](Hook @{ type = 'select'; text = 'It is the details that matter.'; x = 360; y = 360 })
    [void](Hook @{ type = 'bar-translate' })
    Shot 'FloWord 卡片' 'selection-card.png'
    "PASS card"; return
  }
  if ($Mode -eq 'motion') {
    $motionDir = Join-Path $Out 'motion'
    New-Item -ItemType Directory -Force $motionDir | Out-Null
    function RunMotion([string]$label, [string]$theme, [bool]$reuse) {
      [void](Hook @{ type = 'explain-close' })
      [void](Hook @{ type = 'theme'; value = $theme })
      if ($reuse) {
        [void](Hook @{ type = 'explain-open'; term = 'Attention'; context = $ctx; x = 420; y = 260 })
        [void](Hook @{ type = 'explain-ask'; preset = 'what'; delay = 200 })
        [void](Hook @{ type = 'explain-close' })
      }
      [void](Hook @{ type = 'explain-open'; term = 'Transformer'; context = $ctx; x = 420; y = 260 })
      $askHandle = [IntPtr](Window $p 'FloWord 讲解' 10).Current.NativeWindowHandle
      $initialHeight = [UiShot]::HeightOf($askHandle)
      [void](Hook @{ type = 'explain-ask'; preset = 'usage'; wait = $false; delay = 450 })
      $frames = New-Object System.Collections.Generic.List[string]
      $heights = New-Object System.Collections.Generic.List[int]
      $heights.Add($initialHeight)
      $contextHiddenBeforeMax = $false
      for ($i = 0; $i -lt 40; $i++) {
        $file = Join-Path $motionDir ("{0}-{1:D2}.png" -f $label, $i)
        [void][UiShot]::SaveClient($askHandle, $file)
        $frames.Add($file)
        $heights.Add([UiShot]::HeightOf($askHandle))
        if ($i % 5 -eq 0) {
          $st = Hook @{ type = 'explain-state' }
          if (-not $st.atMaxHeight -and -not $st.contextVisible) { $contextHiddenBeforeMax = $true }
        }
        Start-Sleep -Milliseconds 35
      }
      # 等回答彻底结束，拍一张定格帧测卡片真实底色
      $deadline = (Get-Date).AddSeconds(6)
      do {
        Start-Sleep -Milliseconds 150
        $endState = Hook @{ type = 'explain-state' }
      } while ($endState.turns[-1].status -in @('waiting', 'streaming') -and (Get-Date) -lt $deadline)
      Start-Sleep -Milliseconds 250
      $settled = Join-Path $motionDir "$label-settled.png"
      [void][UiShot]::SaveClient($askHandle, $settled)
      $bg = [UiShot]::SampleBg($settled)
      if ($theme -eq 'light') { Require ($bg[0] -ge 220 -and $bg[1] -ge 220 -and $bg[2] -ge 220) "motion $label 浅色底色采样异常：$($bg -join ',')" }
      else { Require ($bg[0] -ge 15 -and $bg[0] -le 60 -and $bg[1] -le 60 -and $bg[2] -le 60) "motion $label 深色底色采样异常：$($bg -join ',')" }
      $exposedFrames = 0; $maxExposed = 0; $exposedList = @()
      for ($i = 0; $i -lt $frames.Count; $i++) {
        $m = [UiShot]::MeasureExposed($frames[$i], $bg[0], $bg[1], $bg[2])
        if ($m[0] -gt 2) {
          $exposedFrames++
          if ($m[0] -gt $maxExposed) { $maxExposed = $m[0] }
          $exposedList += @{ frame = $i; exposedPx = $m[0]; height = $m[1]; sampleRgba = @($m[3], $m[4], $m[5], $m[6]) }
        }
      }
      $grows = 0; $distinctHeights = @($heights[0])
      for ($i = 1; $i -lt $heights.Count; $i++) {
        if ($heights[$i] -gt $heights[$i - 1] + 2) { $grows++ }
        if ($heights[$i] -ne $distinctHeights[-1]) { $distinctHeights += $heights[$i] }
      }
      $summary = @{
        label = $label; theme = $theme; reuse = $reuse; frames = $frames.Count
        bgRgb = @($bg[0], $bg[1], $bg[2]); exposedFrames = $exposedFrames; maxExposedPx = $maxExposed; exposed = $exposedList
        growCount = $grows; heights = $distinctHeights; contextHiddenBeforeMax = $contextHiddenBeforeMax
        finalStatus = $endState.turns[-1].status; finalHeight = $endState.height; atMaxHeight = $endState.atMaxHeight; contextVisible = $endState.contextVisible
      }
      Log "motion-$label" $summary
      return $summary
    }
    $runs = @(
      (RunMotion 'light-new' 'light' $false),
      (RunMotion 'light-reused' 'light' $true),
      (RunMotion 'dark-new' 'dark' $false),
      (RunMotion 'dark-reused' 'dark' $true)
    )
    [void](Hook @{ type = 'explain-close' })
    [void](Hook @{ type = 'theme'; value = 'light' })
    foreach ($r in $runs) {
      Require ($r.finalStatus -eq 'done') "motion $($r.label) 未正常完成：$($r.finalStatus)"
      Require ($r.exposedFrames -eq 0) "motion $($r.label) 仍有 $($r.exposedFrames) 帧底部露底（最大 $($r.maxExposedPx)px）：$($r.exposed | ConvertTo-Json -Compress)"
      Require ($r.growCount -le 3) "motion $($r.label) 窗口变高次数过多：$($r.growCount)（高度序列：$($r.heights -join '->')）"
      Require (-not $r.contextHiddenBeforeMax) "motion $($r.label) 在长到最高前把原句行滚出了视野"
    }
    "PASS motion ($($runs.Count) runs, 0 exposed frames)"
    return
  }
  if ($Mode -eq 'real') {
    [void](Hook @{ type = 'explain-open'; term = 'Transformer'; context = $ctx; x = 420; y = 300 })
    $s = Hook @{ type = 'explain-ask'; preset = 'what'; delay = 500 }; Log 'offline' $s
    Require ($s.turns[-1].code -eq 'offline') '联网关闭未提示 offline'
    Shot 'FloWord 讲解' 'real-1-offline.png'
    [void](Hook @{ type = 'settings'; patch = @{ 'flowword.onlineTranslation.v1' = $true } })
    [void](Hook @{ type = 'explain-open'; term = 'Transformer'; context = $ctx; x = 420; y = 300 })
    $s = Hook @{ type = 'explain-ask'; preset = 'what'; delay = 500 }; Log 'unconfigured' $s
    Require ($s.turns[-1].code -eq 'unconfigured') '未配置模型未提示 unconfigured'
    Shot 'FloWord 讲解' 'real-2-unconfigured.png'
    $provider = Hook @{ type = 'engine'; message = @{ type = 'DESKTOP_PROVIDER_SAVE'; config = @{ mode = 'cloud'; protocol = 'chat-completions'; endpoint = $endpoint; model = 'fixture'; apiKey = 'fixture-only' } } }
    Require $provider.ok "测试服务配置失败：$($provider.error)"
    [void](Hook @{ type = 'explain-open'; term = 'Interrupted'; context = $ctx; x = 420; y = 300 })
    $s = Hook @{ type = 'explain-ask'; preset = 'what'; delay = 0 }; Log 'network interruption' $s
    Require ($s.turns[-1].code -eq 'failed') '中断流没有返回失败'
    Shot 'FloWord 讲解' 'real-3-error.png'
    [void](Hook @{ type = 'explain-open'; term = 'Transformer'; context = $ctx; x = 420; y = 300 })
    $s = Hook @{ type = 'explain-ask'; preset = 'what'; wait = $false; delay = 260 }; Log 'stream in progress' $s
    Require ($s.turns[-1].status -eq 'streaming') '未获得中间流式状态'
    Shot 'FloWord 讲解' 'real-4-streaming.png'
    Start-Sleep -Milliseconds 700
    $s = Hook @{ type = 'explain-state' }; Log 'stream completed' $s
    $turn = $s.turns[-1]
    Require ($turn.status -eq 'done' -and $turn.updates -ge 3 -and $turn.text.StartsWith('一句话：注意力模型。') -and $turn.text.EndsWith('讲解结束。')) '流式完成、增量计数或 UTF-8 解码错误'
    [void](Hook @{ type = 'explain-open'; term = 'Transformer'; context = $ctx; x = 420; y = 300 })
    $s = Hook @{ type = 'explain-ask'; preset = 'what'; delay = 0 }; Log 'cache hit' $s
    Require ($s.turns[-1].cached -and $s.turns[-1].updates -eq 0 -and $s.turns[-1].text -eq $turn.text) '缓存命中未返回完整回答'
    [void](Hook @{ type = 'explain-open'; term = 'Cancellation'; context = $ctx; x = 420; y = 300 })
    [void](Hook @{ type = 'explain-ask'; preset = 'what'; wait = $false; delay = 120 })
    [void](Hook @{ type = 'explain-close' })
    $stats = Hook @{ type = 'engine'; message = @{ type = 'FLOWWORD_METRICS_READ' } }; Log 'explain metrics' $stats
    $metrics = @($stats.rows | Where-Object { $_.task -eq 'explain' })
    Require ($metrics.Count -eq 1 -and $metrics[0].success -eq 1 -and $metrics[0].failed -eq 1 -and $metrics[0].cancelled -eq 1) '请求统计未分别记录成功、失败、取消'
    $denied = Hook @{ type = 'explain-content-denied' }
    Require (-not $denied.ok -and $denied.error -eq '此网页操作未授权') '网页讲解请求没有被阻止'
    [void](Hook @{ type = 'settings'; patch = @{ 'flowword.language.v1' = @{ enabled = @('en', 'fr', 'ja'); primary = 'ja'; detect = 'auto'; target = 'zh-TW' } } })
    $fr = Hook @{ type = 'selection-language'; text = 'Le café est très près.' }
    $ja = Hook @{ type = 'selection-language'; text = '図書館へ行きます。' }
    $ru = Hook @{ type = 'selection-language'; text = 'Это русское предложение.' }
    $zh = Hook @{ type = 'selection-language'; text = '这是一段中文。' }
    Require ($fr.language -eq 'fr' -and $ja.language -eq 'ja' -and -not $ru.language -and -not $zh.language) '原生划词语言范围不匹配'
    $translation = Hook @{ type = 'engine'; message = @{ type = 'FLOWWORD_TRANSLATE'; sentence = $fr.text } }
    Require ($translation.ok -and $translation.language -eq 'fr' -and $translation.translation -eq '這是一句測試譯文') "法语繁体翻译失败：$($translation.error)"
    $entry = Hook @{ type = 'engine'; message = @{ type = 'FLOWWORD_BOOK_SAVE'; entry = @{ kind = 'word'; text = 'café'; translation = '咖啡'; contexts = @(@{ sentence = $fr.text }) } } }
    Require ($entry.ok -and $entry.entry.id -eq 'word:fr:café' -and $entry.entry.language -eq 'fr') '原生收藏没有根据原句识别语言'
    $summary = Hook @{ type = 'engine'; message = @{ type = 'FLOWWORD_BOOK_SUMMARY' } }
    $page = Hook @{ type = 'engine'; message = @{ type = 'FLOWWORD_BOOK_QUERY'; query = @{ language = 'fr'; groupByLanguage = $true } } }
    Require ($summary.languages[0].code -eq 'fr' -and $summary.languages[0].count -eq 1 -and $page.entries[0].id -eq $entry.entry.id) '语言汇总与筛选不一致'
    Log 'native languages' @{ selection = $fr; translation = $translation; languages = $summary.languages; id = $entry.entry.id }

    # 修复三：多语言 AI 讲解（法语短语 + 日语汉字词）与悬浮误报抑制
    $selFr = Hook @{ type = 'select'; text = 'café au lait'; context = "Un café au lait, s'il vous plaît."; x = 420; y = 300 }
    Require ($selFr.bar.barAsk -and $selFr.bar.barLanguage -eq 'fr') "法语短语未显示讲解或语言不对：$($selFr | ConvertTo-Json -Compress)"
    $openFr = Hook @{ type = 'bar-ask' }
    Require ($openFr.language -eq 'fr') "法语讲解卡语言不对：$($openFr.language)"
    $askFr = Hook @{ type = 'explain-ask'; preset = 'what'; delay = 0 }; Log 'explain-fr' $askFr
    Require ($askFr.turns[-1].status -eq 'done' -and $askFr.turns[-1].text.StartsWith('一句话：法语术语说明。')) "法语讲解未按法语提示词回答：$($askFr.turns[-1] | ConvertTo-Json -Compress)"

    $selJa = Hook @{ type = 'select'; text = '勉強'; context = '毎日日本語を勉強します。'; x = 420; y = 300 }
    Require ($selJa.bar.barAsk -and $selJa.bar.barLanguage -eq 'ja') "日语词「勉強」未显示讲解或语言不对：$($selJa | ConvertTo-Json -Compress)"
    $openJa = Hook @{ type = 'bar-ask' }
    Require ($openJa.language -eq 'ja') "日语讲解卡语言不对：$($openJa.language)"
    $askJa = Hook @{ type = 'explain-ask'; preset = 'what'; delay = 0 }; Log 'explain-ja' $askJa
    Require ($askJa.turns[-1].status -eq 'done' -and $askJa.turns[-1].text.StartsWith('一句话：日语术语说明。')) "日语讲解未按日语提示词回答：$($askJa.turns[-1] | ConvertTo-Json -Compress)"

    # 修复一：speak-resolve 覆盖单词本、复习、SentenceView、查词页、讲解卡 5 个入口
    $spWordbookJa = Hook @{ type = 'speak-resolve'; source = 'wordbook'; entry = @{ text = '勉強'; language = 'ja' } }
    $spWordbookEn = Hook @{ type = 'speak-resolve'; source = 'wordbook'; entry = @{ text = 'Transformer'; language = 'en' } }
    $spReviewFr = Hook @{ type = 'speak-resolve'; source = 'review'; entry = @{ text = 'café'; language = 'fr' } }
    $spSentenceFr = Hook @{ type = 'speak-resolve'; source = 'sentence'; text = 'Bonjour tout le monde.'; replyLanguage = 'fr' }
    $spLookupJa = Hook @{ type = 'speak-resolve'; source = 'lookup'; text = '勉強'; replyLanguage = 'ja' }
    $spAskJa = Hook @{ type = 'speak-resolve'; source = 'ask' }
    Log 'speak-resolve' @{ wordbookJa = $spWordbookJa; wordbookEn = $spWordbookEn; reviewFr = $spReviewFr; sentenceFr = $spSentenceFr; lookupJa = $spLookupJa; askJa = $spAskJa }
    Require ($spWordbookJa.language -eq 'ja' -and $spWordbookJa.tooltip -eq '朗读（日语）') '单词本日语词朗读语言不对'
    Require ($spWordbookEn.language -eq 'en' -and $spWordbookEn.tooltip.Contains('左键美音，右键英音')) '单词本英语词朗读提示不对'
    Require ($spReviewFr.language -eq 'fr' -and $spReviewFr.tooltip -eq '朗读（法语）') '复习法语词朗读语言不对'
    Require ($spSentenceFr.language -eq 'fr' -and $spSentenceFr.tooltip -eq '朗读（法语）') 'SentenceView 法语句子朗读语言不对'
    Require ($spLookupJa.language -eq 'ja' -and $spLookupJa.tooltip -eq '朗读（日语）') '查词页日语词朗读语言不对'
    Require ($spAskJa.language -eq 'ja' -and $spAskJa.tooltip -eq '朗读（日语）') '讲解卡日语词朗读语言不对'
    [void](Hook @{ type = 'explain-close' })

    # 修复三：开启法语后，句首大写的法语词（词典未收录）不弹「可能是专有名词」；英文强特征缩写仍正常弹
    $hoverFrCtx = Hook @{ type = 'hover-show'; word = 'Pourquoi'; context = 'Pourquoi le café est prêt ?'; x = 320; y = 320 }
    $hoverFrBare = Hook @{ type = 'hover-show'; word = 'Pourquoi'; context = ''; x = 320; y = 320 }
    $hoverEnStrong = Hook @{ type = 'hover-show'; word = 'RLHF'; context = 'RLHF aligns language models.'; x = 320; y = 320 }
    Log 'hover-multilang' @{ frCtx = $hoverFrCtx; frBare = $hoverFrBare; enStrong = $hoverEnStrong }
    Require (-not $hoverFrCtx.popup) "法语句首大写词（带语境）误弹悬浮查词：$($hoverFrCtx | ConvertTo-Json -Compress)"
    Require (-not $hoverFrBare.popup) "法语句首大写词（无语境）误弹悬浮查词：$($hoverFrBare | ConvertTo-Json -Compress)"
    Require ($hoverEnStrong.popup -eq 'RLHF') "英语强特征词 RLHF 悬浮未弹出：$($hoverEnStrong | ConvertTo-Json -Compress)"

    # 切回仅英语，确保原有行为不变
    [void](Hook @{ type = 'settings'; patch = @{ 'flowword.language.v1' = @{ enabled = @('en'); primary = 'en'; detect = 'auto'; target = 'zh-CN' } } })
    $provider = Hook @{ type = 'engine'; message = @{ type = 'DESKTOP_PROVIDER_SAVE'; config = @{ mode = 'mymemory' } } }
    Require $provider.ok "测试机译配置失败：$($provider.error)"
    [void](Hook @{ type = 'explain-open'; term = 'Transformer'; x = 420; y = 300 })
    $s = Hook @{ type = 'explain-ask'; preset = 'what'; delay = 0 }; Log 'unsupported provider' $s
    Require ($s.turns[-1].code -eq 'unsupported') '机译服务未提示 unsupported'
    "PASS real"
    return
  }
  [void](Hook @{ type = 'select'; text = 'Transformer'; context = $ctx; x = 420; y = 300 })
  Shot 'FloWord 划词' 'light-1-bar.png'
  $s = Hook @{ type = 'bar-ask' }; Log 'bar-ask' $s
  Start-Sleep -Milliseconds 500
  Shot 'FloWord 讲解' 'light-2-card-open.png'
  $askWin = [IntPtr](Window $p "FloWord 讲解" 10).Current.NativeWindowHandle
  $s = Hook @{ type = 'explain-ask'; preset = 'what'; wait = $false; delay = 1100 }
  [void][UiShot]::Save($askWin, (Join-Path $Out 'light-3-streaming.png')); Log 'streaming' $s
  Start-Sleep -Seconds 4
  $s = Hook @{ type = 'explain-state' }; Log 'what-done' $s
  Shot 'FloWord 讲解' 'light-4-what-done.png'
  $s = Hook @{ type = 'explain-ask'; preset = 'diff'; delay = 500 }; Log 'diff' $s
  Shot 'FloWord 讲解' 'light-5-diff.png'
  $s = Hook @{ type = 'explain-ask'; question = '和 RNN 比呢？'; delay = 500 }; Log 'custom' $s
  Shot 'FloWord 讲解' 'light-6-custom.png'
  [void](Hook @{ type = 'explain-ask'; preset = 'usage'; wait = $false; delay = 1300 })
  $s = Hook @{ type = 'explain-stop' }; Log 'stopped' $s
  Shot 'FloWord 讲解' 'light-7-stopped.png'
  $s = Hook @{ type = 'explain-close' }; Log 'closed' $s
  $s = Hook @{ type = 'hover-show'; word = 'resilient'; x = 320; y = 320 }; Log 'hover' $s; Log 'state' (Hook @{ type = 'state' })
  Shot 'FloWord 查词' 'light-8-hover.png'
  [void](Hook @{ type = 'hover-show'; word = 'RLHF'; x = 320; y = 320 }); Start-Sleep -Milliseconds 500
  Shot 'FloWord 查词' 'light-9-hover-unknown.png'
  [void](Hook @{ type = 'theme'; value = 'dark' })
  [void](Hook @{ type = 'explain-open'; term = 'Transformer'; context = $ctx; x = 420; y = 300 })
  $s = Hook @{ type = 'explain-ask'; preset = 'diff'; delay = 500 }; Log 'dark-diff' $s
  Shot 'FloWord 讲解' 'dark-1-diff.png'
  [void](Hook @{ type = 'explain-close' })
  [void](Hook @{ type = 'theme'; value = 'light' })
  Add-Type 'using System;using System.Runtime.InteropServices;public static class WinShow{[DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h,int c);}'
  [void][WinShow]::ShowWindow($h, 4); Start-Sleep -Milliseconds 600
  [void](Hook @{ type = 'resize-main'; width = 1300; height = 1000 })
  [void](Hook @{ type = 'open'; page = 'settings'; parameter = 'explain' }); Start-Sleep -Milliseconds 1200
  [void][UiShot]::Save($h, (Join-Path $Out 'light-10-settings.png'))
  [void](Hook @{ type = 'open'; page = 'lookup'; parameter = 'Transformer' }); Start-Sleep -Milliseconds 1500
  [void][UiShot]::Save($h, (Join-Path $Out 'light-11-lookup.png'))
  [void](Hook @{ type = 'open'; page = 'screen' }); Start-Sleep -Milliseconds 800
  [void][UiShot]::Save($h, (Join-Path $Out 'light-12-screen.png'))
  "PASS fake"
} finally {
  if ($p -and -not $p.HasExited) { Stop-Process -Id $p.Id -Force }
  if ($fixture -and -not $fixture.HasExited) { Stop-Process -Id $fixture.Id -Force }
  $resolved = Resolve-Path -LiteralPath $Data -ErrorAction SilentlyContinue
  $tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\') + '\'
  if ($resolved -and $resolved.Path.StartsWith($tempRoot + 'flowword-ask-shots-', [StringComparison]::OrdinalIgnoreCase)) {
    Remove-Item -LiteralPath $resolved.Path -Recurse -Force -ErrorAction SilentlyContinue
  }
}
