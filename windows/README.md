# FloWord Windows 版

[下载 Windows x64 自包含版](https://github.com/fightingZane/FloWord/releases/download/v0.11.0-standalone.20261231/FloWord-0441aa42-win-x64-standalone.zip) · [安装步骤](STANDALONE.md) · [操作手册](../docs/FEATURES.md) · [问题清单](../docs/REVIEW_2026-12-29.md)

## 安装与使用

需要 Windows 10 19041 或更新的 x64 系统。将 ZIP 完整解压到新的可写目录，运行 `FlowWord.exe`。自包含版随包提供运行库。使用旧普通版时，需另外安装 [.NET 10 桌面运行时](https://dotnet.microsoft.com/download/dotnet/10.0)、[Windows App Runtime 1.8](https://learn.microsoft.com/zh-cn/windows/apps/windows-app-sdk/downloads-archive#windows-app-sdk-18) 和 [WebView2](https://developer.microsoft.com/microsoft-edge/webview2/)。

- **首页**　按使用场景进入字幕、PDF 或屏幕取词。要配置翻译，点「选择翻译方式」。点进度环设置每日目标。「最近学习」和「猜猜词义」均可隐藏。
- **单词本**　原句优先高亮收藏时选中的词。点「编辑」或双击释义后可直接输入。切换词条保留草稿，退出前请保存。Ctrl + F 搜索，Ctrl + A 全选本页，Delete 删除后可撤销。支持按所选、筛选或全部导出。
- **查词**　按 `Ctrl + K` 输入原文。点历史里的星收藏。迷你查词从悬浮球右键的「打开页面」进入，或在「设置 → 快捷键」自行绑定。迷你窗收藏要求原文和译文各不超过 2000 字。
- **互译**　简繁中文与英、法、德、西、俄、日、韩互译。点箭头交换方向。离线可用中文查英文。历史可搜原文、译文或语言，默认退出即清空。
- **实时字幕**　进入「视频字幕」，选择「电脑声音转文字」。左边选说话语言，右边选译文，点「开始实时翻译」。按住字幕拖动，移入可切换语言和不透明度。也可选「字幕文件」。停留后点词查义，点星收藏，再点亮星练习。在「字幕外观」切换电影字幕或调整字号。回看保留 32 句。
- **导出字幕**　勾选「本次保留字幕供导出」后开始记录定稿。可从悬浮条直接导出，或停止后在「视频字幕 → 可导出的字幕」另存 TXT / SRT。未导出的内容只留在内存，退出应用会清空。
- **框选提问**　首页、屏幕取词和悬浮球右键菜单均有入口。普通框选中按 A 切换。支持单独绑定快捷键。松手后输入问题或直接回车讲解，图片留在本机。
- **一键讲解**　划选文字后点「讲解」默认会直接发送选中文字、可用原句和首个常用问题。按住 Shift 点击可自行提问。在「设置 → 功能选项 → AI 讲解」可关闭直达。
- **PDF**　右栏 Aa 调整字号、间距和原文对照。点「框选提问」后在左侧画框，或点右栏段落的星芒按钮。点段落翻译，Alt + 点击查词。选文后可收藏。Ctrl + F 搜原文，方向键翻页，Ctrl 加减号缩放。勾选「记住本文件」才跨次保留页码和译文，可清除。
- **点词**　当前源码版支持逐词点击。鼠标停在单词或释义上时可朗读、收藏，移开两者后收起。按 `Esc` 也能收起。
- **复习**　空格揭晓，1–4 评分，M 标记掌握，Ctrl + Z 撤销上条。输入框保留文字撤销。重听键以界面提示为准。自由练习不改计划。
- **备份**　默认数据目录为 `%LOCALAPPDATA%\FlowWord\App`。换机前导出 JSON，桌面版和扩展各自保存数据。设置里的「数据」可选择 30 天提醒或指定本地目录轮换保存 5 份。

本机词典提供英语通用义。法、德、西、俄、日、韩等语言的翻译和 AI 解析需要配置相应服务。截图在本机识别，联网时会发送相关文字和必要语境。

## 本地语音识别

首次使用点「安装语音模型」，下载约 59.7 MB 的多语言 Whisper Base。需要支持 AVX2 的 x64 处理器。「视频字幕 → 声音来源与本地模型」可以选择播放设备、查看电平、导入本地模型，或手选 [HF-Mirror](https://hf-mirror.com/) 下载。已有模型可直接放在 `%LOCALAPPDATA%\FlowWord\Models\ggml-base-q5_1.bin`。程序会[校验文件](FlowWord/Core/SpeechModel.cs)。[模型来源](https://huggingface.co/ggerganov/whisper.cpp/blob/5359861c739e955e79d9a303bcbc70fb988958b1/ggml-base-q5_1.bin) · [组件许可](FlowWord/Assets/LocalSpeech-NOTICES.txt)

[WASAPI 回环](https://learn.microsoft.com/en-us/windows/win32/coreaudio/loopback-recording)读取所选播放设备的混音，可能包含其他程序的声音。音频只在内存中处理，不开麦克风。点「仅听写原文」可离线使用。开启实时翻译后，更新中的字幕文字也可能发给配置的服务并计费。点击关闭结束会话。后台听写另行选择，默认关闭。

## 模型与统计

在「设置 → 翻译服务」里查看实际请求统计或选择预设。除 DeepSeek 和 OpenAI 外，还可填入 [Gemini](https://ai.google.dev/gemini-api/docs/openai)、[通义千问](https://help.aliyun.com/zh/model-studio/compatibility-of-openai-with-dashscope)、[智谱 GLM](https://docs.bigmodel.cn/cn/api/introduction)、[Kimi](https://platform.moonshot.cn/docs/intro) 或 [本地 Ollama](https://docs.ollama.com/api/openai-compatibility)。模型名为可编辑示例，请核对账户可用模型。Ollama 填本机已安装的模型名，固定使用 127.0.0.1 的 11434 端口，无需云端密钥。

## 自包含包

普通版与自包含版使用相同的本机学习数据。自包含版另带 .NET、Windows App SDK、VC++ 和备用 WebView2。新版自包含构建为 `0441aa42`，版本号仍为 0.11.0。切换前先备份词本，退出托盘中的旧版，再按[使用说明](STANDALONE.md)解压启动。

构建需要 Windows x64、PowerShell 7.2+、Node.js 24、.NET 10 SDK 和 Visual Studio 的 x64 VC++ 可再发行库。从[微软 WebView2 下载页](https://developer.microsoft.com/microsoft-edge/webview2/)下载 x64 Fixed Version CAB，保留原文件名。按[微软部署文档](https://learn.microsoft.com/microsoft-edge/webview2/concepts/distribution)核对 Windows 10 上的读取权限。

```powershell
npm ci
$cab = Get-ChildItem -LiteralPath "$HOME\Downloads" -Filter "Microsoft.WebView2.FixedVersionRuntime.*.x64.cab" | Sort-Object LastWriteTime -Descending | Select-Object -First 1
npm run native:standalone -- -WebView2Cab $cab.FullName
```

脚本验证微软签名，在独立目录生成浏览器扩展、学习引擎和桌面文件。ZIP 输出到 `release/`，同名文件存在时可用 `-OutputDir` 另选目录。未能自动定位 VC++ 时，用 `-VcRedist` 指定 VS 的 `VC/Redist/MSVC/<版本>/x64/Microsoft.VC*.CRT` 实际文件夹。普通版继续使用下方构建流程。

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
npm run native:test:desktop-study  # 10 个无界面学习场景
npm run native:test:pdf-layout  # 用已构建的桌面网页与合成样页做无窗口排版检查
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
