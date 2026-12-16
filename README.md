# Group Study Digest · 群聊学习日报

把技术讨论整理成一份带来源、可复习的中文笔记。跨群合并同一问题的追问、反例和更正，保留偶然出现的术语、项目链接、真实面经和有时效的求职信息。

**适合每天集中整理一次。** 文件导入、去重、引用检查和 Markdown 导出都可本地运行。Codex Skill 负责理解和写作。原始材料保留在本地工作目录，交给模型的内容会由所使用的模型服务处理。

| 入口 | 支持情况 |
| --- | --- |
| 指定群的 JSON / TXT | 可重复导入，跨天回溯回复，标记未解析条目 |
| Windows 微信独立聊天窗 | 可通过 Codex Computer Use 读取当前已加载的文字，不主动输入或切换焦点 |
| Windows 一次性历史回读 | 实验功能。验证每段重叠，不能确认时标记缺口。依赖客户端版本，不能保证整日覆盖 |
| Windows QQ | 优先用文件。独立窗口 OCR 为可选实验，默认关闭 |

## 从文件开始

使用 Node.js 24，无需安装 npm 依赖。以下均在仓库根目录运行。

```sh
npm run init
```

在本地 `work/group-study/sources.json` 填写授权的群。每群用一个唯一代号，示例名称为虚构内容。

```json
{"sources":[{"id":"demo","platform":"qq","group":"示例研讨群","mode":"files"}]}
```

再运行一次 `npm run init`，创建 `work/group-study/inbox/demo/`。在其中保存 UTF-8 的 `example.txt`。

```text
qq|示例研讨群
2026-04-08 09:10 甲：如何检查一个算子的跑分是否包含编译？
2026-04-08 09:15 乙：把首次执行和预热后的数据分开记录。
```

```sh
npm run digest:prepare -- 2026-04-08
```

不传日期时选取最近 24 小时，按北京时间计算。命令在 `work/group-study/runs/<run>/input.json` 生成私有材料。查看 [输入与草稿约定](skills/group-study-digest/references/input.md) 了解多行 JSON、回复链、证据引用和链接校验。

## 用 Codex 整理

把 [技能目录](skills/group-study-digest) 复制到个人 Codex 技能目录，或直接让 Codex 读取其中的 SKILL.md。在仓库根目录开始对话。

> 用 $group-study-digest 从已导入的 2026-04-08 材料生成学习日报。说明测试口径，补一个验证思路，分别列出讨论中已证实的事实和仍待确认的假设。

也可手工编辑本次运行目录的 `draft.json`，执行 `npm run publish:notes -- <run>`。报告写到 `outputs/`。CLI 不会自行请求网络或向群聊发布。每条主题必须引用当批材料；引用检查不替代人工核实。

## Windows 窗口和验证

参见 [后台试读说明](docs/windows.md)。编译后，`npm run daily:wechat` 将配置为 both 的微信来源回读一次，打印本批覆盖情况，再运行本地材料整理。它不会启动 QQ 截图或自动发送给模型。导入与学习日报可独立于 Windows 工具使用。项目不注册计划任务，不安装常驻监听。

```sh
npm test
```

测试使用合成数据，覆盖窗口匹配、断档、重复、群名冲突、跨天引用、隐私字段和报告导出。

## 数据边界

- 在你有权处理的群与设备上使用。采集前先确认群名、时间范围及分享权限。
- 归档、草稿和输出为本地明文。不要将工作目录、图片、真实群名、群内原句或诊断文件发到公开仓库或 issue。联系方式遮盖属于基础检查，分享前需复核。
- 身份校验基于窗口标题、应用及可用的界面结构。两个群重名时应分开处理。
- 设计参考了 [BBuf 的技术读本和日报思路](https://github.com/BBuf/AI-Infra-Auto-Driven-SKILLS)。本项目独立实现了 Windows 试读与导入、验证流程。

[MIT License](LICENSE)
