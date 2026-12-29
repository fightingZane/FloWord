# 由 native-popups.ps1 在临时配置和本机 HTTPS 服务准备好后调用。不会操作系统听写或实际播放器。
function Wait-Reading($type,$test) {
  $limit=(Get-Date).AddSeconds(7)
  do {
    $state=Invoke-UxCommand @{type=$type}
    if (& $test $state) { return $state }
  } while ((Get-Date) -lt $limit)
  $state | ConvertTo-Json -Depth 7 | Set-Content -LiteralPath "$Out/timeout-$type.json" -Encoding utf8
  throw "等待 $type 超时"
}

function Check-Directions {
  Open-UxPage 'lookup' '你好'
  $first=Wait-Reading 'lookup-check' {param($s) $s.ok -and !$s.working}
  Save-UxShot $main 'hello'
  Add-UxCheck '你好自动译成主学语言，绕开英语查词' ($first.result -ceq 'Hello' -and $first.target -eq 'en' -and !(Find-UxElement $main '请输入英文单词或短语' 0)) "$($first.text) / $($first.result)"
  Invoke-UxButton $main '查词交换语言'
  $swap=Wait-Reading 'lookup-check' {param($s) $s.ok -and !$s.working -and $s.direction.source -eq 'en' -and $s.text -ceq 'Hello'}
  Add-UxCheck '交换输入、输出及语言' ($swap.text -ceq 'Hello' -and $swap.result -eq '你好' -and $swap.direction.source -eq 'en' -and $swap.direction.target -eq 'zh-CN') "$($swap.text) / $($swap.result)"
  foreach ($pair in @(@('fr','Bonjour'),@('de','Hallo'),@('ja','こんにちは'),@('ko','안녕하세요'),@('es','Hola'),@('ru','Привет'))) {
    [void](Invoke-UxCommand @{type='lookup-check';source='en';target=$pair[0]})
    $answer=Wait-Reading 'lookup-check' {param($s) !$s.working}
    Add-UxCheck "翻译至 $($pair[0]) 不改弹窗学习偏好" ($answer.result -ceq $pair[1] -and $answer.global.target -eq 'zh-CN' -and $answer.global.primary -eq 'en') $answer.result
  }
  Invoke-UxButton $main '查词历史'
  (Find-UxElement $main '搜索查词历史').GetCurrentPattern($V).SetValue('Bonjour')
  Start-Sleep -Milliseconds 230
  Add-UxCheck '查词历史可用译文筛选' ((Find-UxElement $main '历史查询 Hello' 0) -and !(Find-UxElement $main '历史查询 你好' 0)) 'Bonjour'
  (Find-UxElement $main '搜索查词历史').GetCurrentPattern($V).SetValue('法语')
  Start-Sleep -Milliseconds 220
  Add-UxCheck '历史支持按实际译向搜索' ((Find-UxElement $main '历史查询 Hello' 0) -and (Find-UxElement $main 'Bonjour' 0) -and !(Find-UxElement $main '历史查询 你好' 0)) '法语'
  Save-UxShot $main 'history'
  (Find-UxElement $main '搜索查词历史').GetCurrentPattern($V).SetValue('Bonjour')
  Start-Sleep -Milliseconds 220
  $toggle=[System.Windows.Automation.TogglePattern]::Pattern
  (Find-UxElement $main '退出后保留在本机').GetCurrentPattern($toggle).Toggle()
  Start-Sleep -Milliseconds 300
  $hist=(Get-Content -LiteralPath (Join-Path $Data 'settings.json') -Raw -Encoding utf8|ConvertFrom-Json).'native.lookupHistory'
  Add-UxCheck '主动选择保留后才将记录写入本机' ($hist.keep -and $hist.items.Count -eq $answer.count) "$($hist.items.Count) 条"
  (Find-UxElement $main '退出后保留在本机').GetCurrentPattern($toggle).Toggle()
  Start-Sleep -Milliseconds 300
  $hist=(Get-Content -LiteralPath (Join-Path $Data 'settings.json') -Raw -Encoding utf8|ConvertFrom-Json).'native.lookupHistory'
  Add-UxCheck '关闭保留会移除磁盘中的查词内容' (!$hist.keep -and $hist.items.Count -eq 0) '本次会话'
  Invoke-UxButton $main '删除查询 Hello'
  $after=Invoke-UxCommand @{type='lookup-check'}
  Add-UxCheck '单删只移除该译向，默认会话保存' ($after.count -eq $answer.count-1 -and !$after.saved -and !(Find-UxElement $main '历史查询 Hello' 0)) $after.count
  (Find-UxElement $main '搜索查词历史').GetCurrentPattern($V).SetValue('')
  Invoke-UxButton $main '清空历史'
  Invoke-UxButton $main '确认清空全部'
  Add-UxCheck '确认清空后不再显示历史条目' ((Invoke-UxCommand @{type='lookup-check'}).count -eq 0) '0'
  Invoke-UxButton $main '关闭查词历史'
  [void](Invoke-UxCommand @{type='lookup-check';source='zh-CN';target='zh-TW'})
  [void](Invoke-UxCommand @{type='settings';patch=@{'flowword.onlineTranslation.v1'=$false}})
  Open-UxPage 'lookup' '汉语学习'
  $local=Wait-Reading 'lookup-check' {param($s) !$s.working}
  Add-UxCheck '关闭联网时本机简转繁' ($local.result -eq '漢語學習') $local.result
  [void](Invoke-UxCommand @{type='lookup-check';source='zh-CN';target='en'})
  [void](Wait-Reading 'lookup-check' {param($s) !$s.working})
  Add-UxCheck '未开启联网时显示设置入口，保留原文' ((Find-UxElement $main '翻译设置' 2) -and (Invoke-UxCommand @{type='lookup-check'}).text -eq '汉语学习') '离线'
  Invoke-UxButton $main '上一条查询'
  $replay=Wait-Reading 'lookup-check' {param($s) !$s.working}
  Add-UxCheck '回看简繁翻译直接复用保存结果' ($replay.result -eq '漢語學習') $replay.result
  Open-UxPage 'lookup' '中文测试'
  [void](Invoke-UxCommand @{type='lookup-check';source='zh-TW';target='en'})
  foreach ($case in @(@('你好！','hello'),@('蘋果','apple'),@('工程师','engineer'),@('世界','world'),@('電腦','computer'))) {
    Open-UxPage 'lookup' $case[0]
    $word=Wait-Reading 'lookup-check' {param($s) !$s.working}
    Add-UxCheck "关闭联网可查 $($case[0])" ($word.result -eq $case[1] -and (Find-UxElement $main '复制译文' 0)) $word.result
  }
  Open-UxPage 'lookup' '翻译'
  $word=Wait-Reading 'lookup-check' {param($s) !$s.working}
  Save-UxShot $main 'offline-choices'
  $other=if($word.result -eq 'translate'){'translation'}else{'translate'}
  Invoke-UxButton $main "选择译法 $other"
  $choice=Wait-Reading 'lookup-check' {param($s) !$s.working}
  Add-UxCheck '一词多义可改选译法，历史不重复记' ($choice.result -eq $other -and $choice.count -eq $word.count) $choice.result
  Open-UxPage 'lookup' '请把这本书放在桌上。'
  $long=Wait-Reading 'lookup-check' {param($s) !$s.working}
  Add-UxCheck '不把句中局部命中当作整句译文' (!$long.result -and (Find-UxElement $main '翻译设置' 0)) $long.result
  [void](Invoke-UxCommand @{type='settings';patch=@{'flowword.onlineTranslation.v1'=$true}})
  Invoke-UxButton $main '上一条查询'
  $saved=Wait-Reading 'lookup-check' {param($s) !$s.working}
  Add-UxCheck '联网后回看仍是自己选的离线结果' ($saved.result -eq $other) $saved.result
  Invoke-UxButton $main '下一条查询'
  $empty=Wait-Reading 'lookup-check' {param($s) !$s.working}
  Add-UxCheck '历史缺少译文时不自动提交请求' (!$empty.result -and (Find-UxElement $main '重新查询' 0)) $empty.result
  (Find-UxElement $main '查词或翻译输入').GetCurrentPattern($V).SetValue('')
  [void](Invoke-UxCommand @{type='lookup-check';source='auto';target='auto'})
  Open-UxPage 'lookup' 'apple'
  Open-UxPage 'lookup' 'river'
  Invoke-UxButton $main '上一条查询'
  Add-UxCheck '回看单词只加载本机释义，AI 例句按需请求' ((Find-UxElement $main '加载双语例句' 1) -and (Invoke-UxCommand @{type='lookup-check'}).result -match '苹果') 'apple'
}
function Check-Bilingual {
  Open-UxPage 'video'
  [void](Find-UxElement $main '实时翻译来源')
  [void](Find-UxElement $main '视频字幕原文语言')
  Save-UxShot $main 'video'
  $slot='caption-translation'
  $state=Invoke-UxCommand @{type=$slot;action='voice'}
  $overlay=Get-UxWindow $p 'FloWord 实时翻译字幕' 5
  [void][UiShot]::Behind([IntPtr]$overlay.Current.NativeWindowHandle)
  Add-UxCheck '保留 Ctrl + K 快捷键并关闭根窗口自动提示' $state.tipHidden 'Hidden'
  $early=Invoke-UxCommand @{type=$slot;action='line';text='Already done. Waiting for an old translation.'}
  Add-UxCheck '先显示转写原文，慢请求不阻塞首行' ($early.original -eq 'Waiting for an old translation.' -and $early.translation -eq '正在翻译') "$([math]::Round($early.dispatchMs,2)) ms"
  $fresh=Invoke-UxCommand @{type=$slot;action='line';text='Keep this line.'}
  $fresh=Wait-Reading $slot {param($s) $s.translation -eq '保留这一句。'}
  Start-Sleep -Milliseconds 1250
  $late=Invoke-UxCommand @{type=$slot;action='line';text='Keep this line.'}
  Add-UxCheck '旧回答不覆盖新行，相同句子不重译' ($late.requests -eq 2 -and $late.cancelled -ge 1 -and $late.translation -eq '保留这一句。') "$($late.requests) 次"
  $compact=Invoke-UxCommand @{type=$slot;controls=$false}
  Save-UxShot $overlay 'voice-compact'
  $full=Invoke-UxCommand @{type=$slot;controls=$true}
  Add-UxCheck '收起工具栏减少占屏，重新展示保留当前句' (!$compact.controls -and $full.controls -and $full.height -gt $compact.height -and $full.translation -eq $late.translation) "$($full.height) → $($compact.height)"
  Save-UxShot $overlay 'voice'
  $after=Invoke-UxCommand @{type=$slot;opacity=65;step=-24;target='fr';source='en'}
  $fr=Wait-Reading $slot {param($s) $s.translation -eq 'Bonjour'}
  Add-UxCheck '浮窗位置可变、不透明度与独立译向实际生效' ($fr.x -eq $late.x-24 -and $fr.alpha -ge 164 -and $fr.alpha -le 167 -and $fr.direction.target -eq 'fr') "alpha=$($fr.alpha)"
  [void](Invoke-UxCommand @{type=$slot;opacity=95;target='zh-CN';source='en'})
  $track=@'
1
00:00:00,000 --> 00:00:03,000
One clear sentence.

2
00:00:03,000 --> 00:00:06,000
The next line.

3
00:00:06,000 --> 00:00:09,000
Almost done.

4
00:00:09,000 --> 00:00:12,000
The end.
'@
  [void](Invoke-UxCommand @{type=$slot;action='timeline';srt=$track})
  [void][UiShot]::Behind([IntPtr]$overlay.Current.NativeWindowHandle)
  [void](Invoke-UxCommand @{type=$slot;action='tick';position=1.0})
  $first=Wait-Reading $slot {param($s) $s.translation -eq '一句清楚的话。'}
  Start-Sleep -Milliseconds 400
  $second=Invoke-UxCommand @{type=$slot;action='tick';position=3.1}
  Add-UxCheck '时间轴仅预取后两句，进入下一句直接读取' ($first.requests -eq 3 -and $second.reused -eq 1 -and $second.translation -eq '下一行。' -and $second.requests -eq 4) "$([math]::Round($second.dispatchMs,2)) ms / 请求 $($first.requests)→$($second.requests)，复用 $($second.reused)"
  Save-UxShot $overlay 'timeline'
  [void](Invoke-UxCommand @{type=$slot;controls=$true})
  Invoke-UxButton $overlay '上一句字幕'
  $earlier=Invoke-UxCommand @{type=$slot}
  Add-UxCheck '上一句进入回看，并且可复制完整双语' ($earlier.held -and $earlier.original -eq 'One clear sentence.' -and $earlier.copyText -match '一句清楚的话。') $earlier.original
  Invoke-UxButton $overlay '下一句字幕'
  $held=Invoke-UxCommand @{type=$slot;action='tick';position=10.0}
  Add-UxCheck '回看中后台仍能跟上播放，屏幕保持原句' ($held.held -and $held.original -eq 'The next line.' -and $held.translation -eq '下一行。') $held.original
  Save-UxShot $overlay 'held'
  Invoke-UxButton $overlay '回到实时'
  $skip=Wait-Reading $slot {param($s) $s.translation -eq '结束了。'}
  Add-UxCheck '跳过一条后与当前时间同步' ($skip.original -ceq 'The end.') $skip.original
  [void](Invoke-UxCommand @{type=$slot;controls=$true})
  Invoke-UxButton $overlay '关闭实时字幕'
  $closed=Invoke-UxCommand @{type=$slot}
  Add-UxCheck '关闭时停止任务并清空字幕' (!$closed.visible -and !$closed.active -and !$closed.original -and !$closed.savedLines -and !$closed.copyText) '已停止'
}

function Check-Pdf {
  $slot='pdf-reader'
  function Invoke-PdfButton($label) {
    $result=Invoke-UxCommand @{type='pdf-reader';action="click-$label"}
    Require $result.ok "PDF 控件未找到 $label $($result.error)"
    Start-Sleep -Milliseconds 220
  }
  function Save-PdfShot($fileName) {
    $state=Invoke-UxCommand @{type='pdf-reader';action='shot'}
    Require $state.ok "不能保存阅读器画面 $fileName"
    Copy-Item -LiteralPath "$Data/reader.png" -Destination "$Out/$fileName-web.png"
    if ($fileName -eq 'pdf-page') { Copy-Item -LiteralPath "$Data/reader.jpg" -Destination "$Out/pdf-preview.jpg" }
    $state |ConvertTo-Json -Depth 5 | Set-Content -LiteralPath "$Out/$fileName.json" -Encoding utf8
    Save-UxShot $main $fileName
  }
  $file=Join-Path $Data 'fixture.pdf'
  python -X utf8 (Join-Path $PSScriptRoot 'reading-fixture.py') $file
  Require ($LASTEXITCODE -eq 0) '请安装 Python 和 reportlab 生成测试文件'
  $initial=(Get-FileHash -LiteralPath $file).Hash
  [void](Invoke-UxCommand @{type='theme';value='aurora'})
  Open-UxPage 'pdf'
  $empty=Wait-Reading $slot {param($s) $s.ok -and $s.accent -match '^#'}
  Save-PdfShot 'pdf-empty'
  Add-UxCheck 'PDF 空页面跟随极光主题' ($empty.dark -eq 'true' -and $empty.accent -ne '#82B5FF') $empty.accent
  [void](Invoke-UxCommand @{type=$slot;action='load'})
  $initialPage=Wait-Reading $slot {param($s) $s.ready -eq '1' -and $s.blocks -ge 4}
  Save-PdfShot 'pdf-open'
  Add-UxCheck '左侧绘制原版，右侧按段显示，打开时不发送翻译' ($initialPage.painted -and $initialPage.split -and $initialPage.done -eq 0 -and !$initialPage.overflow) "$($initialPage.blocks) 段"
  Invoke-PdfButton '第 3 段'
  $one=Wait-Reading $slot {param($s) $s.done -eq 1}
  Add-UxCheck '点击只翻译一个段落' ($one.content.Contains('一句清楚的话。') -and $one.content.Contains('The next line.')) "$($one.done) / $($one.blocks)"
  Invoke-PdfButton '翻译本页'
  $single=Wait-Reading $slot {param($s) $s.done -eq $s.blocks -and $s.status -match '完成'}
  Add-UxCheck '翻译本页时跳过已有译文' ($single.content.Contains('下一行。') -and $single.status -match '3 段') $single.status
  Save-PdfShot 'pdf-page'
  [void](Invoke-UxCommand @{type=$slot;action='target-fr'})
  $fresh=Wait-Reading $slot {param($s) $s.done -eq 0}
  [void](Invoke-UxCommand @{type=$slot;action='target-zh'})
  $kept=Wait-Reading $slot {param($s) $s.done -eq 4}
  Add-UxCheck '另选语种不串译文，切回恢复已完成段落' ($fresh.done -eq 0 -and $kept.status.Contains('恢复')) $kept.status
  Invoke-PdfButton '下一页'
  $next=Wait-Reading $slot {param($s) $s.ready -eq '2'}
  Add-UxCheck '翻页后右侧同步更新，无前页译文串入' ($next.done -eq 0 -and $next.content.Contains('Almost done.')) "第 $($next.page) 页"
  Invoke-PdfButton '全部翻译'
  $plan=Wait-Reading $slot {param($s) $s.confirm}
  Add-UxCheck '全文翻译先确认页数、字符数和跳过的扫描页' ($plan.confirm -match '3 页' -and $plan.confirm.Contains('字符') -and $plan.confirm -match '1 页没有') '本机统计'
  Save-PdfShot 'pdf-confirm'
  Invoke-PdfButton '取消'
  $cancel=Invoke-UxCommand @{type=$slot}
  Add-UxCheck '取消后未翻译下一页' (!$cancel.confirm -and $cancel.done -eq 0) "$($cancel.done)"
  Invoke-PdfButton '全部翻译'
  Invoke-PdfButton '开始全文翻译'
  $all=Wait-Reading $slot {param($s) $s.status -match '全文翻译完成'}
  Add-UxCheck '全文逐段翻译，保持阅读位置' ($all.ready -eq '2' -and $all.done -eq 4 -and $all.content.Contains('快结束了。')) $all.status
  [void](Invoke-UxCommand @{type='theme';value='mint'})
  $mint=Wait-Reading $slot {param($s) $s.dark -eq 'false'}
  Add-UxCheck '切换为薄荷主题后保留文档、页码与译文' ($mint.ready -eq '2' -and $mint.done -eq 4 -and $mint.accent -ne $empty.accent) $mint.accent
  Save-PdfShot 'pdf-mint'
  Invoke-PdfButton '下一页'
  $scan=Wait-Reading $slot {param($s) $s.page -eq '3' -and $s.content -match '可选文字'}
  Add-UxCheck '图片页可看原图，不编造译文' ($scan.painted -and !$scan.done) $scan.content
  Invoke-PdfButton '上一页'
  $protected=Join-Path $Data 'fixture-译文.pdf'
  Copy-Item -LiteralPath $file -Destination $protected
  Invoke-PdfButton '另存译文 PDF'
  $saved=Wait-Reading $slot {param($s) $s.status -match '已另存'}
  $newFile=Join-Path $Data 'fixture-译文 (1).pdf'
  $intact=($initial -eq (Get-FileHash -LiteralPath $file).Hash -and $initial -eq (Get-FileHash -LiteralPath $protected).Hash)
  Add-UxCheck '另存为真实 PDF，原文件和同名文件字节均未改变' ($intact -and (Test-Path -LiteralPath $newFile)) $saved.status
  Copy-Item -LiteralPath $newFile -Destination "$Out/translated.pdf"
  Copy-Item -LiteralPath $file -Destination "$Out/original.pdf"
}
