# 在新建的独立配置目录检查原生学习引擎。只使用自动生成的数据，计时不包含 PowerShell 的命令轮询。
param(
  [string]$Exe = '',
  [string]$Out = 'test-results/native/library',
  [ValidateRange(120, 20000)][int]$Size = 5000,
  [ValidateRange(1, 100)][int]$Iterations = 5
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
function Invoke-Library($message) {
  $result=Invoke-UxCommand @{type='engine';measure=$true;message=$message} 100
  if (!$result.ok -or $null -eq $result.engineMs) { throw "学习引擎没有返回测量结果 $($message.type) $($result.error)" }
  return $result
}

$measurements=[Collections.Generic.List[object]]::new()
try {
  $main = Get-UxWindow $p 'FloWord' 30
  Start-Sleep -Seconds 2
  $empty=Invoke-Library @{type='FLOWWORD_BOOK_QUERY';query=@{limit=1}}
  if ($empty.total -ne 0 -or $p.HasExited -or $Data -ne $env:FLOWWORD_NATIVE_DATA -or $env:FLOWWORD_NATIVE_TEST -ne '1') {
    throw '词本非空或不是本次创建的测试实例，停止导入'
  }
  $languages=@('en','fr','de','es','ru','ja','ko')
  $baseTime=[int64]1760000000000
  for ($first=0; $first -lt $Size; $first+=500) {
    $entries=for ($i=$first; $i -lt [Math]::Min($Size,$first+500); $i++) {
      $name='library{0:D5}word' -f $i
      $language=$languages[$i % $languages.Count]
      $isExample=($i -eq 100)
      $entry=@{text=$name;language=$language;kind='word';translation="测试词义 $i";updatedAt=$baseTime+$i;createdAt=$baseTime+$i;tags=@('分组'+($i%15))}
      if ($isExample) {
        $entry.kind='sentence'; $entry.text='We can find library00000word in this sentence.'
        $entry.translation='在这句里可以找到第一个词。'; $entry.language='en'
      }
      $entry
    }
    $fixture=Invoke-Library @{type='FLOWWORD_BOOK_IMPORT';backup=@{version=1;entries=@($entries)}}
    if ($fixture.imported -ne @($entries).Count) { throw '合成词本导入不完整' }
  }
  $last='library{0:D5}word' -f ($Size-1)
  Write-Host "已导入 $Size 条合成七语词本，以下为原生引擎收发时间，单位毫秒"
  for ($i=0;$i -lt $Iterations;$i++) {
    $page=Invoke-Library @{type='FLOWWORD_BOOK_QUERY';query=@{sort='recent';limit=20}}
    $summary=Invoke-Library @{type='FLOWWORD_BOOK_SUMMARY'}
    $grouped=Invoke-Library @{type='FLOWWORD_BOOK_QUERY';query=@{groupByLanguage=$true;offset=20;limit=20}}
    $search=Invoke-Library @{type='FLOWWORD_BOOK_QUERY';query=@{search=$last;limit=20}}
    $due=Invoke-Library @{type='DESKTOP_REVIEW_CARDS'}
    $recent=Invoke-Library @{type='DESKTOP_REVIEW_CARDS';recent=$true}
    $exact=Invoke-Library @{type='DESKTOP_REVIEW_CARDS';practiceId='word:library00000word'}
    $row=[ordered]@{iteration=$i;size=$Size;page=$page.engineMs;summary=$summary.engineMs;grouped=$grouped.engineMs;search=$search.engineMs;due=$due.engineMs;recent=$recent.engineMs;single=$exact.engineMs}
    $measurements.Add($row)
    Write-Host ($row | ConvertTo-Json -Compress)
    $pageOk=$page.total -eq $Size -and $page.entries.Count -eq 20 -and $page.entries[0].text -ceq $last
    $pageOk=$pageOk -and $summary.total -eq $Size -and $summary.languages.Count -eq 7 -and $grouped.total -eq $Size
    $found=$search.total -eq 1 -and $search.entries[0].text -ceq $last
    $ordered=$due.cards.Count -eq 10 -and $due.cards[0].entry.text -eq 'library00000word' -and $recent.cards.Count -eq 10 -and $recent.cards[0].entry.text -ceq $last
    $context=$exact.cards.Count -eq 1 -and $exact.cards[0].examples.Count -eq 1 -and $exact.cards[0].examples[0].sentence -ceq 'We can find library00000word in this sentence.'
    Add-UxCheck "大词本第 $($i+1) 轮分页、搜索、到期顺序、自由练习及原句" ($pageOk -and $found -and $ordered -and $context) "$pageOk/$found/$ordered/$context"
  }
} finally {
  [IO.File]::WriteAllText((Join-Path $Out 'latency.json'), (ConvertTo-Json -InputObject $measurements.ToArray() -Depth 5), [Text.UTF8Encoding]::new($false))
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
