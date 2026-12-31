# FloWord

看视频、读网页时查词，把单词和原句一起收藏。复习时，用当时那句话回想词义。

**[下载 Windows 版](https://github.com/fightingZane/FloWord/releases/latest)** · [安装与构建](windows/README.md) · [操作手册](docs/FEATURES.md) · [反馈问题](https://github.com/fightingZane/FloWord/issues)

公开下载为 [Windows v0.11.0](https://github.com/fightingZane/FloWord/releases/tag/v0.11.0)。下方新版功能和[自包含包构建方式](windows/README.md#自包含包)对应当前源码。下载源码后，打开 [离线宣传页](website/index.html) 可体验五组交互示例。

## 先试一句

输入 `I can can peaches.`。第一个 **can** 是“能”，第二个是“把……装罐”。

在当前 Windows 源码版里，点原文中的词就能看释义。移开鼠标，释义自动收起。点星标可连同原句一起保存，之后做填空、选词义或听写。

<img src="website/assets/words.png" alt="字幕卡中点第二个 can，查看它在原句里的含义和作用。示例使用本地模拟回答。" width="360">

## 选择入口

| 想在哪里用 | 第一步 |
| --- | --- |
| Windows 电脑 | 完整解压 x64 安装包，运行 `FlowWord.exe`。点首页的「开始框选」或按 `Ctrl + K` 查词。 |
| Chrome 或 Edge | 在扩展管理页加载已解压的扩展，按网站授权。新版扩展的「已连桌面版」表示视频联动，词本独立保存。点「如何合并？」查看[迁移步骤](INSTALL.md)。 |
| 想先试一下 | 下载源码，解压后打开 [website/index.html](website/index.html)。示例可以离线点词、播放原句和练习填空。 |

## Windows 源码版

首页按网页字幕、电脑声音、PDF 和其他软件分入口。首次配置时点「选择翻译方式」，选用途、核对服务，再保存。

- **查词与翻译**　支持中外互译、离线查英文和从历史收藏。可在「设置 → 快捷键」绑定迷你查词窗。
- **[悬浮双语字幕](website/assets/live.png)**　[Whisper](windows/README.md) 在本机识别电脑声音，也可加载字幕文件。选播放设备，停留后点词查义、点星收藏。勾选记录后，停止字幕仍能导出双语 TXT 或 SRT。退出应用前请保存。
- **原句复习**　在句子中填空或听写，揭晓后点其他单词查义并带句收藏。评分前能看预计间隔，误评可撤销。
- **[PDF 对照阅读](website/assets/pdf.jpg)**　左边看原页，右边点段落翻译。点 Aa 调字号与行距，可记住进度或另存译文 PDF。
- **框选提问**　在 PDF 或任意程序里框住文字，松手后输入问题。划词后点「讲解」可直接发起首问。

体验以上功能和点词浮层，请[从源码构建](windows/README.md)。公开下载包的功能以 [Releases](https://github.com/fightingZane/FloWord/releases) 为准。

英语词典和截图识别在本机运行。开启联网翻译或 AI 解析后，相关文字会发给你选择的服务，可能产生费用。词本保存在本地，换设备前请导出 JSON 备份。

[开发文档](docs/README.md) · [更新记录](CHANGELOG.md) · [测试报告](TEST_REPORT.md) · [手机端进度](mobile/README.md)

项目采用 [MIT 许可](LICENSE)。[ECDICT 词典](vendor/ecdict/README.md)、Tesseract.js、PDF.js 和[页面字体](website/assets/OFL.txt)遵循各自的许可。
