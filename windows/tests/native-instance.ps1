# 单实例锁残留名称、真实占用及释放后的重新启动，全部使用新建的临时资料
param([string]$Exe = 'windows/publish/FlowWord.exe')
$ErrorActionPreference = 'Stop'
$Exe = (Resolve-Path -LiteralPath $Exe).Path
$instance = [Guid]::NewGuid().ToString('N')
$Data = [IO.Path]::GetFullPath((Join-Path ([IO.Path]::GetTempPath()) "flowword-instance-$instance"))
$SignalName = "FlowWord.Native.Instance.$instance"
. (Join-Path $PSScriptRoot 'native-ui-helpers.ps1')
[void][IO.Directory]::CreateDirectory($Data)
[IO.File]::WriteAllText((Join-Path $Data 'settings.json'), '{"native.onboarded":true}', [Text.UTF8Encoding]::new($false))
$env:FLOWWORD_NATIVE_DATA = $Data
$env:FLOWWORD_NATIVE_TEST = '1'
$env:FLOWWORD_NATIVE_SYNTHETIC_INPUT = '1'
$env:FLOWWORD_NATIVE_NO_ACTIVATE = '1'
$env:FLOWWORD_NATIVE_TEST_SIGNAL = $SignalName
$hash = [Security.Cryptography.SHA256]::Create()
try { $scope = [BitConverter]::ToString($hash.ComputeHash([Text.Encoding]::UTF8.GetBytes($Data.ToLowerInvariant()))).Replace('-','').Substring(0,12) }
finally { $hash.Dispose() }
# 仅保留一个没有所有者的句柄，模拟退出后系统短暂保留名称的状态
$remaining = [Threading.Mutex]::new($false, "FloWord.Native.Single.$scope")
$launched = [Collections.Generic.List[object]]::new()
function Start-UxInstance {
  $child = Start-Process -FilePath $Exe -WindowStyle Hidden -PassThru
  $launched.Add($child)
  return $child
}
function Test-RunningInstance($owner) {
  Start-Sleep -Milliseconds 900
  if ($owner.HasExited) { throw "单实例名称仍在但没有其他持有者，启动进程提前退出。退出码 $($owner.ExitCode)" }
  [void](Get-UxWindow $owner 'FloWord' 20)
  $deadline = (Get-Date).AddSeconds(20)
  while ((Get-Date) -lt $deadline) {
    try { $ready = [Threading.EventWaitHandle]::OpenExisting($SignalName); $ready.Dispose(); break }
    catch { Start-Sleep -Milliseconds 150 }
  }
  if (!(Invoke-UxCommand @{type='state'}).ok) { throw '新实例没有正常启动' }
}
try {
  $first = Start-UxInstance
  Test-RunningInstance $first
  'PASS 名称存在且锁空闲时正常打开'
  $second = Start-UxInstance
  if (!$second.WaitForExit(6500) -or $second.ExitCode -ne 0 -or $first.HasExited) { throw '已有实例时没有正常唤醒原窗口' }
  if (!(Invoke-UxCommand @{type='state'}).ok) { throw '重复启动后原窗口不可用' }
  'PASS 同一资料只保留一个实例'
  Stop-Process -Id $first.Id -Force
  if (!$first.WaitForExit(5000)) { throw '测试实例未结束' }
  $third = Start-UxInstance
  Test-RunningInstance $third
  'PASS 持有者意外退出后可重新启动'
} finally {
  foreach ($child in $launched) {
    if (!$child.HasExited) { Stop-Process -Id $child.Id -Force; [void]$child.WaitForExit(5000) }
  }
  $remaining.Dispose()
  if ([IO.Path]::GetDirectoryName($Data) -eq [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\') -and [IO.Path]::GetFileName($Data) -eq "flowword-instance-$instance") {
    Remove-Item -LiteralPath $Data -Recurse -Force -ErrorAction SilentlyContinue
  }
}
