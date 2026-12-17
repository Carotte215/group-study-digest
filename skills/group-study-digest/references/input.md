# 输入和交付格式

**简体中文** · [English](input.en.md)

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

## 默认 PDF 简报

中文版默认使用中文。若通过仓库命令导出英文版，在草稿顶层填写 `"language":"en"`，使用英文正文和[英文求职来源标签](input.en.md)。语言选项控制模板与字段校验，正文由写作者翻译。

在本次运行目录写入 `brief.json`。下面是虚构的格式示例，实际使用时将内容和 ID 一并换成本批材料。所有 `refs` 都取自当批 `rows`，不引用 `context`。标题用主题或项目简称，正文用自然的转述。

```json
{
  "title": "技术讨论日报",
  "intro": "两个人测同一段代码，一个关心第一次调用，另一个关心连续运行。",
  "topics": [{
    "title": "测算子速度，要把首次编译算进去吗？",
    "summary": "两组耗时差距很大，追问后发现双方选的计时起点不同。",
    "refs": ["问题ID", "追问ID", "回复ID", "后续ID"],
    "views": [
      {"text": "做离线跑分的人先预热，想知道连续运行时每次调用要花多久。", "refs": ["追问ID"]},
      {"text": "部署同学把编译算进来，因为新实例上的第一个请求也得等它完成。", "refs": ["回复ID"]}
    ],
    "takeaway": "两人最后同意把首轮耗时和预热后的均值分两列记录。"
  }],
  "careers": [{
    "title": "推理实习二面问了哪些性能问题？",
    "source": "面试亲历",
    "summary": "一名候选人说，面试官从项目加速比追问到计时范围和预热次数。难点是解释为什么换了输入长度后收益会变小。",
    "refs": ["面经ID"]
  }],
  "resources": [{"title": "算子测试记录", "summary": "群里分享了包含输入形状和计时区间的对照表。", "refs": ["资料ID"]}]
}
```

- `topics`、`careers`、`resources` 至少一类有内容。每条都需要 `title`、`summary` 和 `refs`。顶层导语 `intro` 可省略，只概括有证据的内容。资料用可搜索的标题或项目编号，正文不放链接。
- 话题和求职条目的 `views`、`takeaway` 均可省略。最多四个分点，各自引用对应的消息。小结的证据放入条目 `refs`。求职条目必填 `source`，选用面试亲历、求职亲历、群内转述、招聘信息或招聘方答疑。只有明确的当事人自述才能标为亲历。
- 执行 `node "SKILL/scripts/daily.mjs" publish-pdf RUN_ID`。需要 Python 3 和 ReportLab。Windows 默认使用微软雅黑，也可通过 GROUP_STUDY_PYTHON、GROUP_STUDY_FONT_REGULAR、GROUP_STUDY_FONT_BOLD 指定解释器和中文 TrueType 字体路径。PDF 不展示成员、消息 ID 或内部路径。

## 按需导出 Markdown

```json
{"cards":[{"kind":"term","level":"群内提问","title":"微基准测试为什么要预热？","finding":"讨论涉及首次执行与稳态执行的区别。","explain":"首次执行可能含编译时间。","exercise":"分别记录第一次与后续迭代。","refs":["从本次 rows 复制 id"],"links":[]}]}
```

kind 选 technology、term、interview、job 或 reading。level 为依据性质，job 另填 deadline。链接形如 `{"origin":"external","title":"公开资料标题","url":"https://example.org/docs"}`，origin 为 group 时原地址必须逐字出现在引用消息中。链接先人工核实公开性。脚本核验来源与字段，正文正确性由写作者检查。
