# 英语离线词典

FloWord 使用 [ECDICT 的固定版本](https://github.com/skywind3000/ECDICT/tree/bc015ed2e24a7abef49fc6dbbb7fe32c1dadaf8b)，沿用上游 [MIT 许可](LICENSE)。词典提供通用义和音标，具体词义需结合原句判断。

[entries.json.gz](entries.json.gz) 收录 57,806 个词和短语。入选条目须有中文释义，同时满足词频条件（BNC 或当代词频前 100,000）或带有考试标签。版本及校验值见 [source.json](source.json)。

## 构建与更新

正常构建会自动生成本地词典分片，无需联网下载词库。若需重新导入，将上述固定版本的 `ecdict.csv` 放在本目录，核对源文件校验值，再从仓库根目录运行以下命令。

```sh
node scripts/import-ecdict.mjs
node scripts/prepare-dictionary.mjs
```

查词时按前两个字母读取分片，最多缓存六片。离线查询不会上传查词文本。
