# FloWord 文档

| 我想做什么 | 从这里开始 |
| --- | --- |
| 安装并查第一个词 | [Windows 版](../windows/README.md) · [浏览器扩展与翻译服务](../INSTALL.md) |
| 练听力、查词、收藏和复习 | [操作手册](FEATURES.md) · [功能清单](../FEATURE_LIST.md) |
| 查看本次修复 | [Windows 问题清单](REVIEW_2026-12-29.md) · [更新记录](../CHANGELOG.md) · [验证范围](../TEST_REPORT.md) |
| 了解手机端 | [平台进度与数据迁移](../mobile/README.md) |

## 参与开发

使用 Node.js 24，在仓库根目录运行 `npm ci`，再执行 `npm run verify:quick`。扩展构建结果在 `.output/chrome-mv3`。原生端另需 [.NET 10 和 Windows 构建环境](../windows/README.md)。

- [目录与命令](DEVELOPMENT.md) · [架构](ARCHITECTURE.md) · [界面设计](design/README.md)
- [技术决策](DECISIONS.md) · [专题方案](plans/) · [历史版本](changes/) · [开发日志](../DEVLOG.md)

宣传页在 [website/](../website/)。完整保留该目录，双击 `index.html` 即可离线预览。安装 Playwright Chromium 后用 `npm run test:website` 验证。
