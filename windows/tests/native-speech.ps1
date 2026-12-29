# 由 native-popups.ps1 -LocalSpeech 调用。合成语音只输出到临时 WAV。
# 测试实例只接受这些输入，真实的 WASAPI 入口有额外测试开关保护。
function New-SpeechSample([string]$language, [string]$line, [int]$rate) {
  $voice = [System.Speech.Synthesis.SpeechSynthesizer]::new()
  try {
    $installed=$voice.GetInstalledVoices() | Where-Object { $_.Enabled -and $_.VoiceInfo.Culture.Name -like "$language-*" } | Select-Object -First 1
    if (!$installed) {throw "本机缺少 $language 测试语音"}
    $voice.SelectVoice($installed.VoiceInfo.Name)
    $format=[System.Speech.AudioFormat.SpeechAudioFormatInfo]::new($rate,[System.Speech.AudioFormat.AudioBitsPerSample]::Sixteen,[System.Speech.AudioFormat.AudioChannel]::Stereo)
    $voice.SetOutputToWaveFile((Join-Path $Data 'input.wav'),$format)
    $voice.Speak($line)
  } finally { $voice.Dispose() }
}

function Wait-Speech([scriptblock]$condition,[int]$seconds=14) {
  $limit=(Get-Date).AddSeconds($seconds)
  do {
    $state=Invoke-UxCommand @{type='caption-translation'}
    if (& $condition $state) { return $state }
    if ($state.speech.failure) {break}
  } while((Get-Date) -lt $limit)
  $state|ConvertTo-Json -Depth 6|Set-Content -LiteralPath "$Out/voice-timeout.json" -Encoding utf8
  throw "本地识别未达到预期。$($state.speech.failure)"
}

function Stop-SpeechSample {
  Invoke-UxButton $main '停止实时翻译'
  $end=Wait-Speech { param($s) !$s.active -and !$s.visible -and $s.speech.activeFixtures -eq 0 }
  Require (!$end.original -and !$end.translation) '停止后字幕未清空'
}

function Test-LocalSpeech {
  Add-Type -AssemblyName System.Speech
  $model=Join-Path $env:LOCALAPPDATA 'FlowWord\Models\ggml-base-q5_1.bin'
  Require (Test-Path -LiteralPath $model) '先安装本地多语言模型'
  Require ((Get-FileHash -LiteralPath $model).Hash -eq '422F1AE452ADE6F30A004D7E5C6A43195E4433BC370BF23FAC9CC591F01A8898') '本地模型校验失败'
  $models=Join-Path $Data 'Models'
  $testFile=Join-Path $models 'ggml-base-q5_1.bin'
  [void][IO.Directory]::CreateDirectory($models)
  Open-UxPage 'video'
  [void](Find-UxElement $main '安装语音模型')
  Add-UxCheck '缺少模型时提示安装，不会后台下载或打开设备' (!(Invoke-UxCommand @{type='caption-translation'}).active) '隔离目录'
  Save-UxShot $main 'missing'
  Copy-Item -LiteralPath $model -Destination $testFile
  [void](Invoke-UxCommand @{type='settings';patch=@{'native.captionDirection'=@{source='auto';target='zh-CN'}}})
  [void](Invoke-UxCommand @{type='theme';value='aurora'})
  Open-UxPage 'video'
  [void](Find-UxElement $main '开始实时翻译')
  Save-UxShot $main 'video-ready'

  $sample='The red fox is running across the green field.'
  New-SpeechSample 'en' $sample 48000
  Invoke-UxButton $main '开始实时翻译'
  $overlay=Get-UxWindow $p 'FloWord 实时翻译字幕' 5
  [void][UiShot]::Behind([IntPtr]$overlay.Current.NativeWindowHandle)
  $first=Wait-Speech {param($s) $s.speech.finals -and $s.translation -and $s.translation -notmatch '听写中|正在翻译'}
  $first|ConvertTo-Json -Depth 6|Set-Content -LiteralPath "$Out/automatic.json" -Encoding utf8
  Add-UxCheck '自动识别英语，48 kHz 立体声转单声道后整句相符' ($first.original -ieq $sample -and $first.speech.language -eq 'en' -and $first.speech.format -eq 'Float32') $first.original
  Add-UxCheck '播放未结束就出现中间字幕' ($first.speech.count -ge 2 -and $first.speech.firstMs -lt $first.speech.finalMs) "首条 $($first.speech.firstMs) ms"
  Add-UxCheck '真实本地识别的结果送往本机模拟翻译' ($first.translation -eq '红狐狸正跑过绿色的田野。') $first.translation
  Save-UxShot $overlay 'voice-compact'

  $changed=Invoke-UxCommand @{type='caption-translation';source='en';target='zh-CN';controls=$true}
  Add-UxCheck '换识别语言立即清除上一段' (!$changed.original -and $changed.speech.count -eq 0) 'auto → en'
  $fixed=Wait-Speech {param($s) $s.speech.finals -gt 0 -and $s.translation -eq '红狐狸正跑过绿色的田野。'}
  $fixed|ConvertTo-Json -Depth 6|Set-Content -LiteralPath "$Out/english.json" -Encoding utf8
  Add-UxCheck '手选英语识别成功，并在一个悬浮窗中刷新' ($fixed.original -ieq $sample -and $fixed.speech.activeFixtures -eq 1) "首条 $($fixed.speech.firstMs) ms，末次推理 $($fixed.speech.computeMs) ms"
  [void](Invoke-UxCommand @{type='caption-translation';controls=$true})
  Save-UxShot $overlay 'voice-controls'
  $windows=@($A::RootElement.FindAll($T::Children,$C::new($A::ProcessIdProperty,$p.Id))|Where-Object {$_.Current.Name -like '*实时*字幕*'})
  Add-UxCheck '只有一个 FloWord 实时字幕窗口' ($windows.Count -eq 1) $windows.Count
  [void](Invoke-UxCommand @{type='caption-translation';source='en';target='fr';opacity=75})
  $foreign=Wait-Speech { param($s) $s.translation -eq 'Bonjour' }
  Add-UxCheck '只修改译文语言不重启听写，并保留透明度功能' ($foreign.original -ieq $sample -and $foreign.speech.finalMs -eq $fixed.speech.finalMs -and $foreign.alpha -eq 191) 'en → fr'
  Stop-SpeechSample
  Add-UxCheck '停止后释放语音输入并关闭浮窗' $true '0 个输入'

  # 沿用合法 WAV 文件头，把音频负载替换为静音，禁止使用真实录音设备。
  $bytes=[IO.File]::ReadAllBytes((Join-Path $Data 'input.wav'))
  $at=12
  while($at+8 -lt $bytes.Length -and [Text.Encoding]::ASCII.GetString($bytes,$at,4) -ne 'data'){
    $n=[BitConverter]::ToInt32($bytes,$at+4)
    $at+=8+$n+($n%2)
  }
  Require ($at+8 -lt $bytes.Length) '未找到合成 WAV 语音数据'
  [Array]::Clear($bytes,$at+8,($bytes.Length-$at-8))
  [IO.File]::WriteAllBytes((Join-Path $Data 'input.wav'),$bytes)
  Invoke-UxButton $main '开始实时翻译'
  $silent=Wait-Speech {param($s) $s.speech.activeFixtures -eq 1}
  Start-Sleep -Milliseconds 2200
  $silent=Invoke-UxCommand @{type='caption-translation'}
  Add-UxCheck '静音不生成字幕、不请求翻译' ($silent.active -and !$silent.speech.count -and !$silent.requests -and !$silent.original) "$($silent.requests) 次"
  Stop-SpeechSample

  Invoke-UxButton $main '字幕纠错'
  $pattern=[System.Windows.Automation.ValuePattern]::Pattern
  (Find-UxElement $main '听写出来的词').GetCurrentPattern($pattern).SetValue('美丽')
  (Find-UxElement $main '正确写法').GetCurrentPattern($pattern).SetValue('秀丽')
  Invoke-UxButton $main '保存纠错'
  [void](Find-UxElement $main '移除纠错 美丽')
  Save-UxShot $main 'caption-terms'
  Invoke-UxButton $main '关闭字幕纠错'
  New-SpeechSample 'zh' '你好，欢迎来到美丽的中国。' 44100
  [void](Invoke-UxCommand @{type='settings';patch=@{'flowword.onlineTranslation.v1'=$false;'native.captionDirection'=@{source='zh-CN';target='en'}}})
  Start-Sleep -Milliseconds 200
  Invoke-UxButton $main '开始实时翻译'
  # 逗号处的自然停顿可让“你好”独立定稿。等待含末尾地名的行，避免把首段当成最后一段。
  $chinese=Wait-Speech {param($s) $s.speech.finals -gt 0 -and $s.original -match '中国'}
  $chinese|ConvertTo-Json -Depth 6|Set-Content -LiteralPath "$Out/chinese.json" -Encoding utf8
  Add-UxCheck '44.1 kHz 中文识别，联网关闭仍显示简体原文' ($chinese.original -match '你好|欢迎' -and $chinese.original -match '中国' -and !$chinese.requests -and $chinese.speech.format -eq 'PCM16') $chinese.original
  Add-UxCheck '本机语音输出按用户纠错词表替换，离线不发请求' ($chinese.original -match '秀丽' -and !$chinese.requests) $chinese.original
  Stop-SpeechSample
  Invoke-UxButton $main '字幕纠错'
  Invoke-UxButton $main '移除纠错 美丽'
  Add-UxCheck '移除纠错后列表及时更新' (!(Find-UxElement $main '移除纠错 美丽' 0)) '已移除'
  Invoke-UxButton $main '关闭字幕纠错'
  Invoke-UxButton $main '开始实时翻译'
  [void](Wait-Speech {param($s) $s.speech.activeFixtures -gt 0})
  Stop-SpeechSample
  Start-Sleep -Milliseconds 1200
  $done=Invoke-UxCommand @{type='caption-translation'}
  Add-UxCheck '快速重开后停止，旧回调不会重新显示窗口' (!$done.active -and !$done.visible -and !$done.original -and !$done.speech.activeFixtures) '无残留'
  # 改动的只是临时测试副本，正式模型从不写入。
  $testCopy=[IO.File]::OpenWrite($testFile)
  try { $testCopy.WriteByte(0) } finally { $testCopy.Dispose() }
  Invoke-UxButton $main '开始实时翻译'
  $bad=Wait-Speech {param($s) !$s.active -and $s.speech.failure}
  Add-UxCheck '同尺寸损坏模型会被拒绝，恢复安装入口' (!$bad.speech.model -and !$bad.speech.activeFixtures -and (Find-UxElement $main '安装语音模型' 3)) '校验失败'
}
