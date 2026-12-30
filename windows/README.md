# FloWord Windows 版

[下载 x64 版](https://github.com/fightingZane/FloWord/releases/latest) · [操作手册](../docs/FEATURES.md) · [问题清单](../docs/REVIEW_2026-12-29.md)

## 安装与使用

将 ZIP 完整解压到可写目录，运行 `FlowWord.exe`。需要 Windows 10 19041 或更新的 x64 系统。启动失败时，检查 [.NET 10 桌面运行时](https://dotnet.microsoft.com/download/dotnet/10.0)、[Windows App Runtime 1.8](https://learn.microsoft.com/zh-cn/windows/apps/windows-app-sdk/downloads-archive#windows-app-sdk-18) 和 [WebView2](https://developer.microsoft.com/microsoft-edge/webview2/)。

- **首页**　最近学习默认显示三条摘要，点「隐藏」可收起并记住选择。
- **单词本**　切换词条保留未保存的修改。退出前请保存。删除后可从顶部逐次撤销。
- **查词**　按 `Ctrl + K` 输入原文，或在首页框选屏幕。全局按键可在「设置 → 快捷键」修改。
- **互译**　简繁中文与英、法、德、西、俄、日、韩互译。点箭头交换方向。离线可用中文查英文。历史可搜原文、译文或语言，默认退出即清空。
- **实时字幕**　进入「视频字幕」，选择「电脑声音转文字」。左边选说话语言，右边选译文，点「开始实时翻译」。按住字幕拖动，移入可切换语言和不透明度。也可选「字幕文件」。用箭头回看最近 32 句。点星收藏屏幕上的那句，再点亮星练习。
- **PDF**　打开原文件后点段落、翻本页或确认全文翻译。选择「另存译文 PDF」并指定文件夹，输出按原页编号排列。无文字的扫描页需要先识别。
- **点词**　当前源码版支持逐词点击。鼠标停在单词或释义上时可朗读、收藏，移开两者后收起。按 `Esc` 也能收起。
- **复习**　在原句里填空、选义或听写，漏词可慢听附近片段。中途查词后，回首页点「继续复习」。未提交的答案仅保留到退出。自由练习可以只重练错题，不改复习计划。
- **备份**　默认数据目录为 `%LOCALAPPDATA%\FlowWord\App`。换机前导出 JSON，桌面版和扩展各自保存数据。

本机词典提供英语通用义。法、德、西、俄、日、韩等语言的翻译和 AI 解析需要配置相应服务。截图在本机识别，联网时会发送相关文字和必要语境。

## 本地语音识别

首次使用点「安装语音模型」，下载约 59.7 MB 的多语言 Whisper Base。需要支持 AVX2 的 x64 处理器。常听错的名字可在「视频字幕 → 字幕纠错」补充。已有模型可直接放在 `%LOCALAPPDATA%\FlowWord\Models\ggml-base-q5_1.bin`。程序会[校验文件](FlowWord/Core/SpeechModel.cs)。[模型来源](https://huggingface.co/ggerganov/whisper.cpp/blob/5359861c739e955e79d9a303bcbc70fb988958b1/ggml-base-q5_1.bin) · [组件许可](FlowWord/Assets/LocalSpeech-NOTICES.txt)

[WASAPI 回环](https://learn.microsoft.com/en-us/windows/win32/coreaudio/loopback-recording)读取默认播放设备的混音，可能包含其他程序的声音。音频只在内存中处理，不开麦克风。点「仅听写原文」可离线使用。开启实时翻译后，更新中的字幕文字也可能发给配置的服务并计费。点击关闭结束会话。后台听写另行选择，默认关闭。

## 从源码构建

准备 Node.js 24、.NET 10 SDK 和 Windows x64 构建环境。在仓库根目录运行以下命令。如果当前正在使用同一发布目录，先从托盘退出 FloWord。

```powershell
npm ci
npm run native:publish
.\windows\publish\FlowWord.exe
```

调试用 `npm run native:build`。正式发布前递增 [项目版本](FlowWord/FlowWord.csproj)，运行 `npm run native:release`，将 `release/native/` 中的 ZIP 和 `floword-update.json` 一起放入同一个 GitHub Release。

## 验证与源码

```powershell
npm run native:test:interactions  # 仅后台逻辑，不启动窗口
npm run verify:quick
$exe = (Resolve-Path '.\windows\publish\FlowWord.exe').Path
npm run native:test:word-context -- -Exe $exe
npm run native:test:translation -- -Exe $exe
npm run native:test:caption-study -- -Exe $exe
npm run native:test:study -- -Exe $exe
npm run native:test:audio
npm run native:test:speech -- -Exe $exe
npm run native:test:pdf -- -Exe $exe
```

点词测试使用固定字幕、隔离资料和本机 HTTPS 模拟回答。需要可用的桌面会话和 OpenSSL。语音专项使用已安装模型和本机中英文合成语音，测试实例禁用真实声音输入。PDF 专项另需 Python 和 ReportLab。更多专项见[测试脚本](tests/)与[测试报告](../TEST_REPORT.md)。

[WinUI 入口](FlowWord/App.xaml.cs) · [取词卡](FlowWord/UI/ResultCard.cs) · [点词浮层](FlowWord/UI/WordTip.cs) · [字幕](FlowWord/UI/SubtitleController.cs) · [复习](FlowWord/UI/Pages/ReviewPage.cs) · [后台学习引擎](../desktop/renderer/native-engine.ts)
