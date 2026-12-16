# 输入和交付格式

每个群一个稳定代号。sources.json 中 platform 为 wechat 或 qq，group 逐字匹配。files 接收文件，window 观察已经打开的独立窗口，both 合并两种材料。pair 默认 false，确认同群的两种窗口并存时可设为 true。更换群时使用新代号。新建清单后重跑 init 创建收件目录。

```json
{"sources":[{"id":"wx01","platform":"wechat","group":"技术讨论样例","mode":"both"},{"id":"qq01","platform":"qq","group":"面试样例","mode":"files"}]}
```

## 文件

每个群使用 inbox 下独立目录。使用 UTF-8 JSON 或 TXT。JSON 的 group 必填，建议写 platform，跨平台重名群必须写 platform。每条有 date、time、text。同一文件内 id 唯一，reply_to 引用同文件中的 id，向前核对最多八层。支持 BBuf 风格的 rows 以及可选的 capture.rowsDigest。缺失日期、时间或正文的条目计入缺口。日期均按北京时间。不直接读取加密备份和聊天客户端目录。

```json
{"platform":"qq","group":"面试样例","rows":[{"id":"a","date":"2026-12-15","time":"21:01","sender":"甲","text":"如何验证时延差异？"},{"id":"b","reply_to":"a","date":"2026-12-16","time":"08:01","sender":"乙","text":"要分开记录编译和稳态耗时。"}]}
```

TXT 首行是平台和完整群名，后续一行一条。多行代码请用 JSON 保留换行。用户直接提供文字或截图时，先按实际可确认的日期、时间与发言顺序整理到 JSON，无法确认的片段单列说明。

```text
qq|面试样例
2026-12-16 08:01 乙：测量时需要预热。
```

同一批次内重复消息保留次数。重导入靠群、分钟、发言者、文本和同分钟重复序号匹配。窗口滚动依靠上一批末尾的多条连续消息对齐。不同渠道、昵称变化、区间截断可能造成重复，成稿按讨论内容合并。同一份报告多次生成使用不同运行目录。工作区的 inbox、study.sqlite 和 runs 均可能含个人信息，不对外分享。保存的资料不会自动清空。

## 成稿

```json
{"cards":[{"kind":"term","level":"群内提问","title":"微基准测试为什么要预热？","finding":"讨论涉及首次执行与稳态执行的区别。","explain":"首次执行可能含编译时间。","exercise":"分别记录第一次与后续迭代。","refs":["从本次 rows 复制 id"],"links":[]}]}
```

kind 选 technology、term、interview、job 或 reading。level 为依据性质，job 另填 deadline。链接形如 `{"origin":"external","title":"公开资料标题","url":"https://example.org/docs"}`，origin 为 group 时原地址必须逐字出现在引用消息中。链接先人工核实公开性。脚本核验来源与字段，正文正确性由写作者检查。
