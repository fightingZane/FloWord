# 仅使用注入的 SRT / 转写文字和本机 HTTPS 夹具，没有音频或媒体访问。
function Check-CaptionStudy {
  $slot='caption-translation'
  $srt=@'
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

5
00:00:12,000 --> 00:00:15,000
The end.
'@
  Open-UxPage 'video'
  [void](Invoke-UxCommand @{type=$slot;action='timeline';srt=$srt;source='en';target='zh-CN'})
  $overlay=Get-UxWindow $p 'FloWord 实时翻译字幕' 5
  [void][UiShot]::Behind([IntPtr]$overlay.Current.NativeWindowHandle)
  [void](Invoke-UxCommand @{type=$slot;action='tick';position=0.5})
  $first=Wait-Reading $slot {param($s) $s.translation -eq '一句清楚的话。'}
  [void](Invoke-UxCommand @{type=$slot;action='tick';position=3.1})
  $second=Wait-Reading $slot {param($s) $s.translation -eq '下一行。'}
  [void](Invoke-UxCommand @{type=$slot;controls=$true})
  Invoke-UxButton $overlay '停留在这句'
  [void](Invoke-UxCommand @{type=$slot;action='tick';position=10.5})
  $empty=Invoke-UxCommand @{type='engine';message=@{type='FLOWWORD_BOOK_LIST'}}
  Add-UxCheck '仅浏览和回看不产生收藏' ($empty.ok -and $empty.entries.Count -eq 0) '0'
  Invoke-UxButton $overlay '收藏当前字幕'
  $entry=Get-UxEntry 'The next line.'
  $state=Invoke-UxCommand @{type=$slot}
  Add-UxCheck '收藏的是停留的句子和译文，不串到正在播放的句子' ($entry.kind -eq 'sentence' -and $entry.translation -eq '下一行。' -and $entry.language -eq 'en' -and !$entry.review -and !(Get-UxEntry 'The end.')) $entry.text
  Add-UxCheck '保留字幕时间、语言和来源，未保存文件路径' ($entry.contexts.Count -eq 1 -and $entry.contexts[0].time -eq 3 -and $entry.contexts[0].source.desktop.method -eq 'subtitle' -and $entry.tags -contains '实时字幕' -and !$entry.contexts[0].url) $entry.contexts[0].title
  Save-UxShot $overlay 'held-saved'
  Invoke-UxButton $overlay '练习收藏的字幕'
  [void](Find-UxElement $main '显示答案（空格）')
  Invoke-UxButton $main '显示答案（空格）'
  $labels=$main.FindAll($T::Descendants,[System.Windows.Automation.Condition]::TrueCondition) | ForEach-Object { $_.Current.Name }
  Add-UxCheck '第二次点击进入这句话的自由练习' ($labels -contains 'The next line.' -and $labels -contains '下一行。' -and ($labels -join ' ') -match '自由练习') 'The next line.'
  Save-UxShot $main 'caption-practice'
  Invoke-UxButton $main '完成练习'
  $one=Invoke-UxCommand @{type='engine';message=@{type='FLOWWORD_BOOK_LIST'}}
  Add-UxCheck '练习不重复收藏、不评分、不触发翻译' ($one.entries.Count -eq 1 -and !$one.entries[0].review -and $state.requests -eq (Invoke-UxCommand @{type=$slot}).requests) $one.entries.Count
  Invoke-UxButton $overlay '回到实时'
  $live=Wait-Reading $slot {param($s) !$s.held -and $s.original -eq 'The end.' -and $s.translation -eq '结束了。'}
  $again=Invoke-UxCommand @{type=$slot;action='tick';position=13.0;controls=$true}
  Add-UxCheck '连续同文新行仍更新当前字幕时间，不重复请求' ($again.seconds -eq 12 -and $again.requests -eq $live.requests) $again.seconds
  Invoke-UxButton $overlay '收藏当前字幕'
  Add-UxCheck '同文收藏使用当前行的实际时间' ((Get-UxEntry 'The end.').contexts[0].time -eq 12) '12 秒'
  $back=Invoke-UxCommand @{type=$slot;action='tick';position=3.2;controls=$true}
  Add-UxCheck '回放先前已翻译句子立即显示，无需重发' ($back.translation -eq '下一行。' -and $back.requests -eq $again.requests) "$($again.requests) → $($back.requests)"
  [void](Invoke-UxCommand @{type=$slot;action='stop'})
  [void](Invoke-UxCommand @{type=$slot;action='voice';source='zh-CN';target='en'})
  [void](Invoke-UxCommand @{type=$slot;action='line';text='你好。';controls=$true})
  $hello=Wait-Reading $slot {param($s) $s.translation -eq 'Hello'}
  Invoke-UxButton $overlay '收藏当前字幕'
  $english=Get-UxEntry 'Hello'
  Add-UxCheck '中译英用英文作练习正面，原中文作答案' ($english.language -eq 'en' -and $english.translation -eq '你好。' -and $english.contexts[0].source.desktop.method -eq 'live-captions') $english.translation
  [void](Invoke-UxCommand @{type=$slot;action='stop'})
  [void](Invoke-UxCommand @{type=$slot;action='voice';source='en';target='zh-CN'})
  [void](Invoke-UxCommand @{type=$slot;action='line';text='Waiting for an old translation.';controls=$true})
  Invoke-UxButton $overlay '收藏当前字幕'
  $quick=Get-UxEntry 'Waiting for an old translation.'
  Add-UxCheck '翻译中可先收原句，状态提示永远不写入释义' ($quick -and $quick.translation -in @('','过期译文。') -and !$quick.contexts[0].time) $quick.translation
  $arrived=Wait-Reading $slot {param($s) $s.translation -eq '过期译文。'}
  $end=(Get-Date).AddSeconds(3)
  do {
    $repaired=Get-UxEntry 'Waiting for an old translation.'
    if ($repaired.translation) { break }
    Start-Sleep -Milliseconds 80
  } while ((Get-Date) -lt $end)
  Add-UxCheck '译文稍后返回时自动补上空白释义，不追加模型请求' ($repaired.translation -eq '过期译文。' -and $repaired.contexts[0].translation -eq '过期译文。' -and $arrived.requests -eq 1) $repaired.translation
  # 重新播放同一句，用户抢先改写释义。版本冲突时必须保留手动修改。
  [void](Invoke-UxCommand @{type=$slot;action='stop'})
  $blank=Invoke-UxCommand @{type='engine';message=@{type='FLOWWORD_BOOK_DELETE';id=$repaired.id}}
  [void](Invoke-UxCommand @{type=$slot;action='voice';source='en';target='zh-CN'})
  [void](Invoke-UxCommand @{type=$slot;action='line';text='Waiting for an old translation.';controls=$true})
  Invoke-UxButton $overlay '收藏当前字幕'
  $edit=Get-UxEntry 'Waiting for an old translation.'
  $edit.translation='我手写的释义'
  $write=Invoke-UxCommand @{type='engine';message=@{type='FLOWWORD_BOOK_SAVE';entry=$edit;replaceId=$edit.id}}
  if (!$write.ok) {throw $write.error}
  [void](Wait-Reading $slot {param($s) $s.translation -eq '过期译文。'})
  Start-Sleep -Milliseconds 220
  $manual=Get-UxEntry 'Waiting for an old translation.'
  Add-UxCheck '较晚的译文不能覆盖用户新修改的词义' ($manual.translation -ceq '我手写的释义') $manual.translation
  $stopped=Invoke-UxCommand @{type=$slot;action='stop'}
  Add-UxCheck '关闭实时字幕清空回看和本轮收藏按钮状态' (!$stopped.savedLines -and !$stopped.studyCount -and !$stopped.active) '已停止'
}
