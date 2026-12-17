# Windows 一次性试读

**简体中文** · [English](windows.en.md)

**目标**是在需要日报时集中取一次材料。聊天客户端可能只向辅助功能提供当前加载的若干条消息。读到一屏不代表已收齐一天。

## 使用前

- 要求 64 位 Windows，带 .NET Framework 4.x 编译器和系统 WinRT 元数据。使用 OCR 需要本机中文识别语言包。
- 在仓库根目录运行 `npm run init`。配置本地 `work/group-study/sources.json` 后再运行一次。微信来源请使用 `"platform":"wechat","mode":"both"`。用聊天对象的独立普通窗口，保持未最小化、滚动到最新消息，切回无关应用。同名窗口有歧义时先关掉重复窗口。确定普通窗口和历史窗口属于同一群时可设置 `"pair":true`。
- 同一时间运行一个批次。让目标聊天窗口保持空闲。测试与真实采集都会尝试移动目标聊天列表，程序不使用全局键鼠输入、剪贴板、客户端密钥或私有消息库。通过单群命令采集时，微信进入前台或桌面锁定会暂停。目标窗口身份改变或发现停止标记时会停止。恢复滚动位置为尽力操作，客户端可能刷新消息或改变已读状态。

## 编译及本地测试

```powershell
.\native\build.ps1
$test = Start-Process -FilePath .\bin\QuietProbe.exe -ArgumentList '--self-test' -WindowStyle Hidden -Wait -PassThru
$test.ExitCode
```

自检使用合成消息，退出码 0 表示通过。另有 `--ocr-self-test`，在内存中绘制中文样例，不访问窗口。编译产物放在 bin/，不纳入版本控制。

翻页优先尝试列表的滚动模式，也会尝试向目标窗口发送定向滚动请求和将列表首项滚入视野。页面持续不更新时会尝试调用消息列表中名为“查看更多消息”的按钮。客户端本身可能响应操作并改变焦点。“查看更多消息”按钮触发窗口置前时停止，不强行恢复。

## 手动启动

### 聊天和单群命令

将仓库中的 `skills/group-study-digest` 复制到本机的技能目录。复制安装时，在安装副本的 `SKILL.md` 旁创建私有 `local.json`，指向编译好程序并配置好来源的项目。下面的示例给一个微信群配置了别名。仓库内置脚本默认使用当前仓库。

```json
{
  "root": "D:/Projects/group-study-digest",
  "aliases": { "编译群": "示例编译研讨群" }
}
```

在支持本地命令的会话中说“用群聊学习日报测一下编译群过去 24 小时”。通过 Dot 发起时，需要在本机 ChatGPT 桌面应用的 Dot 个人资料中连接这台电脑，保持应用打开，详见 [Dot 官方指南](https://help.openai.com/en/articles/20001530-getting-started-with-your-dot)。只授权你信任的电脑。运行中微信保持在后台。无需每个群各自编译。

| 命令 | 行为 |
|---|---|
| `npm run wechat -- plan 编译群` | 校验绑定、群代号和程序是否存在，不接触窗口 |
| `npm run wechat -- check 编译群` | 单群 24 小时回读，输出进度和最终统计，不保存正文 |
| `npm run wechat -- collect 编译群` | 明确授权正式采集时使用。将文字写入本群 inbox，按本次开始时间准备单群材料 |
| `npm run wechat -- resume 编译群` | 采集进程已退出时，从该群最近一次有效断点恢复原时间范围 |

### 两到三个微信群并行

使用同一个程序和批次锁，每群由一个独立线程处理。只接受明确列出的两个或三个微信来源，重复目标、QQ、未启用的群和绑定变化都会被拦截。以下群代号是示例。

| 命令 | 行为 |
|---|---|
| `npm run wechat -- parallel trial room1 room2 room3` | 短测。逐窗绑定，在内存中核对消息片段。所有目标就绪后各向前翻三步，交叉比对，尝试回位。不写正文 |
| `npm run wechat -- parallel check room1 room2 room3` | 从共同截止时刻回读 24 小时并分别报告覆盖情况，不写正文 |
| `npm run wechat -- parallel collect room1 room2 room3` | 正式采集，分群写入本地断点和 inbox。检测到已有断点会拒绝启动，避免覆盖 |
| `npm run wechat -- parallel resume room1 room2` | 分别核验断点并保持各自的原截止时刻。也可以用单群 resume 恢复指定群 |

短测中，窗口必须具有不同的句柄。按原有消息顺序比对末尾最多 12 项，要求本群片段在本窗出现一次且其他群片段不出现。新消息过多、重复片段和列表重排会造成无法确认。overlapMs 表示三步翻页阶段的共同时间，shiftPx 是同一条消息在列表内的位移。returnPx 记录尝试回位后的偏移，绝对值不超过 2 像素才标记 position_verified。没有位移证据时不能确认列表实际移动。短测不推断全天覆盖情况。

短测的 movedCheck 和 returnCheck 分别记录翻页后、回位后的核对结果。最初查看末尾 16 项，缺少本群片段且无其他群命中时，在原位置再核对最多 48 项。newerRows 表示原片段前新增的列表项数。foreign_anchor 表示检测到另一群的片段，duplicate_anchor 表示相同片段重复，missing_anchor 表示找不到原片段。遇到错配时不继续操纵该窗口，报告不包含聊天内容。

并行 24 小时检查（parallel check）会先逐窗取样，再同时开始回读。每群的 audit 记录完整列表匹配次数、首末核验、首个失配和结束时的窗口末尾抽样。核对完整列表时，newerRows 给出原片段之后的新增项数。原片段为 12 项时，新增 5 项就会使它超出 16 项的短样本。若 inside16 为 false 且完整列表匹配，说明短样本不足。缺少精确匹配时，textOnlyMatches 记录忽略时间分隔符后匹配到的次数。没有命中他群片段时，不根据一次本群失配推断发生串群。

检查报告顶层的 crossCheck 会比较各群合并列表里连续 8 条文字的序列。过滤时间和媒体占位，每个序列至少包含 3 条不同文字。shared 为 null 时样本不足，正数表示共有片段，需考虑跨群转发等情况。零表示在已读样本中没有命中这类重复序列。时间覆盖、消息归属和窗口位置分别判定。所有诊断只保留计数、状态和群代号。

线程独立持有窗口控件和消息。检查到微信前台或锁屏会通知所有线程，各自在下一次保护检查暂停，已经发出的系统读取可能仍需返回。恢复前重新核对窗口。进度按请求编号和群代号分文件，完成报告按命令中的顺序逐群列出。正式采集的材料按群依次准备，避免同时写入 SQLite。

### 自动暂停与断点

单群 check、collect 和 resume 在微信进入前台或锁屏时等待。微信连续退到后台 3 秒后，程序重新检查群配置、进程、窗口和消息顺序。等待不占翻页时间。期间不操作微信，不沿用用户接管前的滚动步数。手动关闭或最小化目标窗口、匹配冲突、原记录无法对齐时停止。进度中的 paused、checking、resumed 分别代表等待、重新核对和继续。STOP 在等待期间也生效。

任务按开始时刻固定北京时间 24 小时范围。每次读取时把相对日期转成绝对日期，读取本身跨日则重新取一份完整列表。复核不会把暂停后新到的消息接到原来的末尾。时间精度仍取决于微信分隔符。

微信 24 小时回读按群独立计时。只要还能接上更早的消息，就继续翻到目标起点，不设累计翻页时长或轮数上限。连续 120 秒有效翻页时间没有取得更早的消息时，结束该群的翻页并报告 `idle_timeout`，其余群继续。窗口身份变化、消息衔接异常和 STOP 等保护条件仍会中止操作。

同一分钟的更早消息也算进展。重复页面、单独补上时间标记、列表滚动和末尾新增消息都不重置计时。暂停时冻结计时，重核原片段后接着计时。首次读取、断点写入、最终复核和回位不计入这 120 秒。程序在读取轮次之间检查时限，不强行中断进行中的系统调用。如果系统返回的页面或最终复核找到了可衔接的更早消息，仍会继续。

正式采集将已核验且位于时间范围内的文字与媒体占位保存在本机 work/group-study/checkpoints/ 下，每群一份明文断点。完整写入后清除该断点。新 collect 取得首批记录后会替换该群旧断点。只有进程已退出才需要 resume，要求原消息仍可对齐。check 不写正文。原生无参数试读和多群批处理保持原行为。

入口接受完整群名、本机别名或精确 ID。拼写不匹配、同名歧义、文件模式、配置在启动前发生变化时停止。没有群名的请求不会默认取第一个群。每次启动都会创建请求编号，进度写入 `work/group-study/progress-<编号>.jsonl`，完成报告为 `probe-<编号>.json`。缺少完成报告时不能据进度判定成功。不要将这些文件或别名推送到公开仓库。

时间标记来自客户端分隔符。程序按序寻找已有记录开头的 8 项，要求至少两条不同的文字并检查匹配是否唯一。无法确认时回到整批比对。采用增量衔接后，结束前重新读取顶层标签，验证合并序列。复核失败时不导出该批正文。新消息可能在回读期间出现，按批次开始时刻划定窗口。

### 原生入口

双击 `bin/QuietProbe.exe` 或运行下方第一条命令。无参数时只试读第一个启用窗口的微信来源。试读会检查早一批记录是否与当前内容重叠，结果在 `work/group-study/probe-*.json`，不保存正文。以下命令按需单独运行，等前一次结束再继续。

```powershell
Start-Process -FilePath .\bin\QuietProbe.exe -WindowStyle Hidden -Wait
Start-Process -FilePath .\bin\QuietProbe.exe -ArgumentList '--probe','--all' -WindowStyle Hidden -Wait
Start-Process -FilePath .\bin\QuietProbe.exe -ArgumentList '--collect' -WindowStyle Hidden -Wait
```

只有 `--collect` 保存本次能归入最近 24 小时的文字片段到各群本地 inbox。分隔符时间是近似值；缺少时间的条目计入 undated，媒体占位计入 media。跨午夜、时间倒序或缺少衔接时应检查诊断。运行 `npm run digest:prepare` 后结合本次诊断编写日报。不要把局部覆盖写成没有讨论。

**中止**时在 `work/group-study` 新建名为 `STOP` 的文件。后续运行也会暂停，移开后恢复。目标客户端无响应时，正在进行的系统接口调用可能需要等待。

## QQ 实验入口

明确允许本次对已配置 QQ 独立窗口取图时才使用 `--qq-ocr`。此参数只选择配置了 `"mode":"both"` 的 QQ 群。默认选择第一项，附加 `--all` 试读全部，附加 `--collect` 采集全部。必须保留唯一同名的目标窗口。此实验要求客户端能向 PrintWindow 绘图，并且窗口内可识别正确标题。没有桌面截图回退。图像只在进程内短暂使用。OCR 片段可能误识别昵称、时间和正文，不用于证明完整性。建议在授权的测试群中验证后再决定是否使用。

## 读懂诊断

| 字段或状态 | 如何使用 |
|---|---|
| first、pages、older、overlap | 首批条目、能衔接的批次、向前取得的条目和上一次有效重叠长度 |
| older_confirmed | 已找到更早且能衔接的片段 |
| crossed_start | 读到早于时间边界的标签；不保证所有消息类型都可读取 |
| idle_timeout | 本群连续 120 秒有效翻页时间未接上更早消息，未确认覆盖目标起点。正式采集可从有效断点恢复 |
| scanMs、idleMs、idleLimitMs | 累计有效翻页时间、距上一次进展的有效翻页时间、连续无进展时限，单位均为毫秒 |
| unchanged、step_limit | 短探测或 QQ 实验没有观察到更早材料，或在步数上限内没有到达目标 |
| gap、diverged、ambiguous_overlap | 衔接无法确认，需用授权文件补全 |
| restore | 是否尝试回到原位置。reversed_steps 表示执行了反向步数，无法据此证明位置精确相同 |
| written | 本次是否写入含正文的 JSON，查看报告时以实际落盘为准 |
| consistency | verified 代表增量结果已通过整段复核，full 代表使用完整页面，mismatch 表示复核不一致 |
| scanStatus、comparison、difference | 原始停止原因、复核结论和两份列表的长度及首尾匹配项数。既有文字及媒体顺序必须相同，补时间标记时还须核对原先已知的分钟。丢行、正文变化或时间冲突不导出 |
| reads | full 和 incremental 分别统计完整和增量读取次数，rows 包含重复读取和复核开销 |
| time_limit | 短探测或 QQ 实验触发原有时间限制 |

实现参考 Microsoft 的 [UI Automation 虚拟列表](https://learn.microsoft.com/en-us/windows/win32/winauto/uiauto-workingwithvirtualizeditems)、[ScrollPattern](https://learn.microsoft.com/en-us/dotnet/api/system.windows.automation.scrollpattern.scroll) 和 [PrintWindow](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-printwindow) 接口。
