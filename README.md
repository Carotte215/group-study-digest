# Group Study Digest · 群聊学习日报

**简体中文** · [English](README.en.md)

把群聊整理成一份简洁的中文 PDF 日报。围绕具体问题，串起不同观点、理由、追问与更正。有价值的实习、面经和校招信息单独列出，区分当事人经历、群内转述和招聘消息。

**适合每天集中整理一次。** 文件导入、去重、引用检查和 PDF、Markdown 导出都可本地运行。Codex Skill 负责理解和写作。原始材料保留在本地工作目录，交给模型的内容会由所使用的模型服务处理。

| 入口 | 支持情况 |
| --- | --- |
| 指定群的 JSON / TXT | 可重复导入，跨天回溯回复，标记未解析条目 |
| Windows 微信独立聊天窗 | 可通过 Codex Computer Use 读取当前已加载的文字，不主动输入或切换焦点 |
| Windows 一次性历史回读 | 实验功能。验证每段重叠，不能确认时标记缺口。依赖客户端版本，不能保证整日覆盖 |
| Windows QQ | 优先用文件。独立窗口 OCR 为可选实验，默认关闭 |

## 项目目录

日常在聊天中说出群名和时间范围即可。所有微信群共用 `bin/QuietProbe.exe`，由 Skill 按需调用，无需逐群下载、编译或双击程序。

| 目录 | 用途 |
| --- | --- |
| `outputs/` | 已生成的日报，旧版本可放进子目录 |
| `work/group-study/` | 本机私有配置、诊断和索引。原始批次在 `inbox/`，每次的材料与草稿在 `runs/` |
| `work/archive/` | 可选的本机历史备份，不参与采集或日报生成 |
| `bin/` | 本机生成的 Windows 采集程序 |
| `skills/group-study-digest/` | 对话入口、整理规则和 PDF 导出 |
| `native/`、`tests/`、`docs/` | Windows 采集源码、离线测试和说明 |

前三个数据目录及编译产物均由 Git 忽略。离线测试使用系统临时目录，结束后自行清理。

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

需要英文日报时，运行 `npm run skill:en`，将生成的 `dist/group-study-digest-en/` 复制到个人 Codex 技能目录。用 `$group-study-digest-en` 调用，默认生成英文 PDF。两种语言的 Skill 可以同时安装，中文版仍默认生成中文日报。详见[英文版使用说明](README.en.md)。

把 [技能目录](skills/group-study-digest) 复制到个人 Codex 技能目录，或直接让 Codex 读取其中的 SKILL.md。在仓库根目录开始对话。

> 用 $group-study-digest 整理已导入的 2026-04-08 材料，生成 PDF 日报。把大家的问题和不同观点讲清楚，有具体面经就一起整理。

也可按[草稿约定](skills/group-study-digest/references/input.md)手工写入本次运行目录的 `brief.json`，执行 `npm run publish:pdf -- <run>`。PDF 需要 Python 3、ReportLab 和中文字体。按需导出 Markdown 时使用 `draft.json` 和 `npm run publish:notes -- <run>`。报告写到 `outputs/`。CLI 不会自行请求网络或向群聊发布。每个话题和观点必须引用当批材料，内容由写作者核实。

## Windows 窗口和验证

安装好 [群聊学习日报 Skill](skills/group-study-digest) 并绑定本机项目后，在能运行本地命令的聊天中说“用群聊学习日报测一下示例研讨群过去 24 小时，不保存正文”。也可以用有本机访问权限的 Dot 发起同一任务。程序按指定群运行一次，退出后不驻留。先让微信独立聊天窗停在最新消息，放在后台，保持未最小化。

在项目根目录也可以运行单群命令。下例使用配置为 `wechat` 和 `both` 的示例来源 `demo_wx`。前两条不保存消息正文，最后一条写入本地明文并为该群准备日报材料。

```sh
npm run wechat -- plan demo_wx
npm run wechat -- check demo_wx
npm run wechat -- collect demo_wx
```

参见 [本机绑定和后台试读说明](docs/windows.md)。需要全部来源时，`npm run daily:wechat` 将配置为 both 的微信来源回读一次，打印本批覆盖情况，再运行全清单材料整理。它不会启动 QQ 截图或自动发送给模型。导入与学习日报可独立于 Windows 工具使用。项目不注册计划任务，不安装常驻监听。

```sh
npm test
```

测试使用合成数据，覆盖窗口匹配、断档、重复、群名冲突、跨天引用、隐私字段和报告导出。

## 数据边界

- 在你有权处理的群与设备上使用。采集前先确认群名、时间范围及分享权限。
- 归档、草稿和输出为本地明文。不要将工作目录、图片、真实群名、群内原句或诊断文件发到公开仓库或 issue。联系方式遮盖属于基础检查，分享前需复核。
- 身份校验基于窗口标题、应用及可用的界面结构。两个群重名时应分开处理。

## 致谢 / Acknowledgements

感谢 BBuf 开源 [wechat-scroll-ocr](https://github.com/BBuf/AI-Infra-Auto-Driven-SKILLS/tree/9857e6f41ef4639412454c628ed22e5964970ad8/skills/wechat-scroll-ocr)。本项目借鉴了按问题梳理技术群聊、呈现不同观点及其适用条件的思路，也支持其归档格式中的 `rows` 和可选的 `capture.rowsDigest` 字段。

## 许可证

[MIT License](LICENSE)
