# FloWord 自包含版 · Windows x64

1. 把 ZIP 完整解压到本机的可写文件夹。保留文件夹结构，不要单独移出 EXE。
2. 如果已有 FloWord 在托盘运行，先保存草稿、导出需要的字幕，再从托盘退出。
3. 双击 FlowWord.exe。到「设置 → 更新」查看自包含版标记和构建号。

自包含版和普通版共用本机桌面词本和设置。换版本时请解压到新目录，避免覆盖上一版。语音识别模型按需安装，使用联网翻译前需配置服务。

## 浏览器扩展

首次安装可在桌面引导中复制扩展目录，或在浏览器扩展管理页加载本包的 extension 文件夹。已经安装过解压版的用户请保留原加载路径，否则浏览器可能把它当成另一个扩展。

已连桌面版表示可以联动网页视频。词本分别保存。打开扩展「如何合并？」可导出 JSON，再到桌面「单词本 → 备份 → 导入备份」合并。

## 运行环境

需要 Windows 10 19041 或更高版本的 x64 系统。已包含 .NET、Windows App SDK、x64 VC++ 运行库和备用 WebView2。优先使用系统可更新的 WebView2，未安装时尝试本包的 WebView2Fixed。固定运行时随整包更新。

若 Windows 10 上无法初始化阅读器，请确认已解压到本地磁盘。部分文件夹的读取权限会影响固定运行时，可安装微软 Evergreen WebView2 后重新打开。

微软下载页 https://developer.microsoft.com/microsoft-edge/webview2/
固定版本的部署条件 https://learn.microsoft.com/microsoft-edge/webview2/concepts/distribution
