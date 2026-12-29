# 共享窗口截图和 UI Automation 操作。调用脚本提供本次隔离实例的 Data 和 SignalName。
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes, System.Drawing
Add-Type @"
using System; using System.Runtime.InteropServices; using System.Drawing; using System.Drawing.Imaging;
public static class UiShot {
  [DllImport("user32.dll")] static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);
  [DllImport("user32.dll")] static extern bool PrintWindow(IntPtr h, IntPtr dc, uint flags);
  [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
  [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
  [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int mode);
  [DllImport("user32.dll")] public static extern uint GetDpiForWindow(IntPtr h);
  [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int height, uint flags);
  public static bool Behind(IntPtr h) { return SetWindowPos(h, new IntPtr(1), 0, 0, 0, 0, 0x0013); }
  [StructLayout(LayoutKind.Sequential)] public struct RECT { public int L, T, R, B; }
  public static void Aware() { SetThreadDpiAwarenessContext(new IntPtr(-4)); }
  public static string Save(IntPtr h, string path) {
    for (var attempt=0; attempt<4; attempt++) {
      if (IsIconic(h)) { ShowWindow(h,4); System.Threading.Thread.Sleep(350); }
      RECT r; if (!GetWindowRect(h, out r)) throw new InvalidOperationException("Window closed");
      int w = r.R - r.L, hh = r.B - r.T;
      if (w > 0 && hh > 0 && !IsIconic(h)) {
        using (var bmp = new Bitmap(w, hh, PixelFormat.Format32bppArgb)) {
          bool drawn;
          using (var g = Graphics.FromImage(bmp)) {
            var dc = g.GetHdc();
            try { drawn = PrintWindow(h, dc, 2); } finally { g.ReleaseHdc(dc); }
          }
          // 排除最小化标题条和纯色帧。浮动工具条本身允许比主窗口小得多。
          var colors = new System.Collections.Generic.HashSet<int>();
          for (int y=3; y<hh-3 && colors.Count<16; y+=3)
            for (int x=10; x<w-10 && colors.Count<16; x+=3) colors.Add(bmp.GetPixel(x,y).ToArgb());
          if (drawn && colors.Count>=8 && (w>260 || hh>50)) {
            bmp.Save(path, ImageFormat.Png);
            return w + "x" + hh;
          }
        }
      }
      System.Threading.Thread.Sleep(250);
    }
    throw new InvalidOperationException("Invalid window frame: " + path);
  }
}
"@ -ReferencedAssemblies System.Drawing
[UiShot]::Aware()

$A = [System.Windows.Automation.AutomationElement]; $C = [System.Windows.Automation.PropertyCondition]; $T = [System.Windows.Automation.TreeScope]
function Find-UxElement($root, $name, $timeout = 10) {
  $deadline = (Get-Date).AddSeconds($timeout)
  do {
    $e = $root.FindFirst($T::Descendants, (New-Object $C($A::NameProperty, $name)))
    if ($e) { return $e }
    if ($timeout -le 0) { return }
    Start-Sleep -Milliseconds 120
  } while ((Get-Date) -lt $deadline)
  throw "找不到界面元素：$name"
}
function Get-UxWindow($process, $title, $timeout = 20) {
  $deadline = (Get-Date).AddSeconds($timeout)
  while ((Get-Date) -lt $deadline) {
    $w = $A::RootElement.FindAll($T::Children, (New-Object $C($A::ProcessIdProperty, $process.Id))) | Where-Object { $_.Current.Name -eq $title } | Select-Object -First 1
    if ($w) { return $w }
    Start-Sleep -Milliseconds 150
  }
  throw "找不到窗口：$title"
}
function Invoke-UxCommand($command, $timeout = 30) {
  $result = Join-Path $Data 'test-result.json'; Remove-Item -LiteralPath $result -ErrorAction SilentlyContinue
  [IO.File]::WriteAllText((Join-Path $Data 'test-command.json'), ($command | ConvertTo-Json -Depth 8 -Compress), [Text.UTF8Encoding]::new($false))
  $signal = [Threading.EventWaitHandle]::OpenExisting($SignalName); try { [void]$signal.Set() } finally { $signal.Dispose() }
  $deadline = (Get-Date).AddSeconds($timeout)
  while (-not (Test-Path $result) -and (Get-Date) -lt $deadline) { Start-Sleep -Milliseconds 100 }
  if (-not (Test-Path $result)) { throw "测试命令超时：$($command.type)" }
  return Get-Content $result -Raw -Encoding UTF8 | ConvertFrom-Json
}


function Invoke-UxButton($root, $name) {
  $button = Find-UxElement $root $name 4
  try { $button.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke() }
  catch { throw "无法点击隔离窗口控件「$name」：$($_.Exception.Message)" }
  Start-Sleep -Milliseconds 350
}
function Save-UxShot($window, $file) {
  Start-Sleep -Milliseconds 200
  $size = [UiShot]::Save([IntPtr]$window.Current.NativeWindowHandle, (Join-Path $Out "$file.png"))
  if ($window.Current.Name -eq 'FloWord' -and ([int]($size.Split('x')[0]) -lt 450 -or [int]($size.Split('x')[1]) -lt 360)) { throw "主窗口截图尺寸异常 $size" }
}
function Get-UxEntry($text) {
  $response = Invoke-UxCommand @{type='engine';message=@{type='FLOWWORD_BOOK_LIST'}}
  if (!$response.ok) { throw $response.error }
  return $response.entries | Where-Object { $_.text -ceq $text } | Select-Object -First 1
}
function Add-UxCheck($name, $passed, $actual) {
  $checks.Add([ordered]@{name=$name; passed=[bool]$passed; actual=$actual})
  $label = if ($passed) { 'PASS' } else { 'FAIL' }
  Write-Host "$label $name ($actual)"
}
function Open-UxPage($page, $parameter = $null) {
  [void](Invoke-UxCommand @{type='open';page=$page;parameter=$parameter})
  Start-Sleep -Milliseconds 250
}
