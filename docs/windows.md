# Windows 一次性试读

**目标**是在需要日报时集中取一次材料。聊天客户端可能只向辅助功能提供当前加载的若干条消息。读到一屏不代表已收齐一天。

## 使用前

- 要求 64 位 Windows，带 .NET Framework 4.x 编译器和系统 WinRT 元数据。使用 OCR 需要本机中文识别语言包。
- 在仓库根目录运行 `npm run init`。配置本地 `work/group-study/sources.json` 后再运行一次。微信来源请使用 `"platform":"wechat","mode":"both"`。用聊天对象的独立普通窗口，保持未最小化、滚动到最新消息，切回无关应用。同名窗口有歧义时先关掉重复窗口。确定普通窗口和历史窗口属于同一群时可设置 `"pair":true`。
- 同一时间运行一个批次。让目标聊天窗口保持空闲。测试与真实采集都会尝试移动目标聊天列表，程序不使用全局键鼠输入、剪贴板、客户端密钥或私有消息库。目标应用在前台、窗口标题改变、桌面不可用或发现停止标记时会停止。恢复滚动位置为尽力操作，客户端可能刷新消息或改变已读状态。

## 编译及本地测试

```powershell
.\native\build.ps1
$test = Start-Process -FilePath .\bin\QuietProbe.exe -ArgumentList '--self-test' -WindowStyle Hidden -Wait -PassThru
$test.ExitCode
```

自检使用合成消息，退出码 0 表示通过。另有 `--ocr-self-test`，在内存中绘制中文样例，不访问窗口。编译产物放在 bin/，不纳入版本控制。

翻页优先尝试列表的滚动模式，也会尝试向目标窗口发送定向滚动请求和将列表首项滚入视野。页面持续不更新时会尝试调用消息列表中名为“查看更多消息”的按钮。客户端本身可能响应操作并改变焦点。检测到目标窗口置前就停止，不强行恢复。

## 手动启动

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
| unchanged、time_limit、step_limit | 没有观察到更早材料，或在资源上限内没有到达目标 |
| gap、diverged、ambiguous_overlap | 衔接无法确认，需用授权文件补全 |
| restore | 是否尝试回到原位置。reversed_steps 表示执行了反向步数，无法据此证明位置精确相同 |
| written | 本次是否写入含正文的 JSON，查看报告时以实际落盘为准 |

实现参考 Microsoft 的 [UI Automation 虚拟列表](https://learn.microsoft.com/en-us/windows/win32/winauto/uiauto-workingwithvirtualizeditems)、[ScrollPattern](https://learn.microsoft.com/en-us/dotnet/api/system.windows.automation.scrollpattern.scroll) 和 [PrintWindow](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-printwindow) 接口。
