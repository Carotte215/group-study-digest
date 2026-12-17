# Reading chat history on Windows

[简体中文](windows.md) · **English** · [Project guide](../README.en.md)

Use this workflow to gather material once when you need a digest. A chat client may expose just the messages it has already loaded. A readable screen tells you little about how much of the day you can recover.

## Before you start

- Use 64-bit Windows with the .NET Framework 4.x compiler and Windows Runtime metadata. OCR also needs the Chinese recognition language pack. The reader recognizes Chinese client labels and time markers. Switching the Skill to English does not change which client layouts it recognizes.
- Run `npm run init` from the repository root. Edit `work/group-study/sources.json` and run the command again. For WeChat history collection, use `"platform":"wechat"` and `"mode":"both"`. See the [source examples](../skills/group-study-digest/references/input.en.md).
- Open a separate chat window for the group, leave it unminimized at the latest message and switch to another app. Close duplicate windows with the same title. Set `"pair":true` only after confirming that the ordinary chat and history windows belong to the same group.
- Run one batch at a time. Leave its windows idle. Both tests and collection can move the message list. The program avoids global keyboard and mouse input, the clipboard, client keys and private message databases. The client may refresh the list or mark messages as read. The reader attempts to restore the original position.

## Build and test locally

```powershell
.\native\build.ps1
$test = Start-Process -FilePath .\bin\QuietProbe.exe -ArgumentList '--self-test' -WindowStyle Hidden -Wait -PassThru
$test.ExitCode
```

Exit code 0 means the synthetic tests passed. The separate `--ocr-self-test` draws a Chinese example in memory without opening any windows. Build artifacts stay in the ignored `bin/` directory. See also the [pause and resume tests](../tests/resume/README.en.md).

The reader first tries the list's scroll pattern. It can also send a scroll request to the target window or bring the first list item into view. If the list stops updating, it may invoke the `查看更多消息` (“View more messages”) button. If that brings the window to the foreground, the reader stops and leaves the window alone.

## One WeChat group

The repository scripts use the repository root by default. For a separately installed Skill, put a private `local.json` beside the installed `SKILL.md`. Set `root` to the absolute path of the project where you built the executable and configured the sources. For example, you could give a configured group a shorter name.

```json
{
  "root": "D:/Projects/group-study-digest",
  "aliases": { "compilers": "Example Compiler Group" }
}
```

In a chat with local command access, ask “Check the last 24 hours in the WeChat group compilers without saving message text.” For Dot, connect this computer in your Dot profile in the ChatGPT desktop app and leave the app open. Connect only computers you trust. See the [Dot guide](https://help.openai.com/en/articles/20001530-getting-started-with-your-dot).

Use the following commands from the repository root. These examples use `wx01`, a source ID in the project's configuration. An alias in an installed copy's `local.json` applies to that copy's `batch.mjs`.

| Command | Effect |
| --- | --- |
| `npm run wechat -- plan wx01` | Check the source binding and whether the executable exists, without accessing a window. |
| `npm run wechat -- check wx01` | Read back up to 24 hours and print progress and final statistics without saving message text. |
| `npm run wechat -- collect wx01` | With permission to store messages, write text to this group's inbox and prepare one run using the original cutoff. |
| `npm run wechat -- resume wx01` | After the collection process exits, resume the original time range from this group's latest valid checkpoint. |

You can supply a full group name, an alias defined for the script being used or a source ID. The command rejects missing or ambiguous targets, file-only sources and bindings that change before launch. It never picks the first group to fill in a missing name.

## Two or three WeChat groups in parallel

One batch holds the process lock and runs one thread per group. Give two or three distinct, enabled WeChat sources. The reader rejects duplicate targets, QQ groups and changed bindings. Replace the sample IDs with your own.

| Command | Effect |
| --- | --- |
| `npm run wechat -- parallel trial room1 room2 room3` | Bind each window in turn. Once all are ready, take three steps toward older messages in each, compare samples in memory and attempt to restore each position. No message text is saved. |
| `npm run wechat -- parallel check room1 room2 room3` | Check 24 hours against a shared cutoff and report coverage separately without saving message text. |
| `npm run wechat -- parallel collect room1 room2 room3` | Save separate checkpoints and inbox files. If any target already has a checkpoint, the command stops before overwriting it. |
| `npm run wechat -- parallel resume room1 room2` | Verify each checkpoint and keep its original cutoff. You can also resume one group with the single-group command. |

### Did the short trial move the right windows?

Each window must have a different handle. The reader takes an ordered sample of up to 12 items from the end of each list. It looks for exactly one occurrence in the original window and none in any other window. Many new messages, repeated sequences or client reordering can make the result inconclusive.

- `overlapMs` measures how long all workers were in the three-step phase together. `shiftPx` measures how far the same message moved within its list. Without evidence of displacement, a trial cannot confirm scrolling.
- `returnPx` measures the remaining offset after the attempt to return. The reader reports `position_verified` for an absolute offset of at most two pixels.
- `movedCheck` and `returnCheck` record the checks after scrolling and after returning. The initial check looks at the last 16 items. If the original sequence is missing and no other group's sequence matches, the reader rechecks up to 48 items at the same position. `newerRows` measures the sequence's offset in the sample.
- `foreign_anchor` indicates a match to another group's sequence. `duplicate_anchor` indicates multiple matches. `missing_anchor` means the original sequence was absent. On a mismatch the reader stops interacting with that window. The trial report excludes chat content.

### How to interpret a 24-hour check

After sampling the windows one by one, `parallel check` starts all readers together. Each group's `audit` records full-list matches, initial and final checks, the first mismatch and an end-of-run sample.

In a full list, `newerRows` counts items after the original sequence. Five arrivals can push part of a 12-item sequence outside a 16-item sample. If `inside16` is false and the full list matches, the smaller sample missed the sequence. When an exact match fails, `textOnlyMatches` counts matches after removing time separators. A missed match in one group alone does not establish that groups were mixed up.

The top-level `crossCheck` compares sequences of eight consecutive text messages across the merged lists. It skips time markers and media placeholders and requires three distinct texts per sequence. A `shared` value of `null` means too little data. A positive count flags shared sequences, including possible forwards. Zero means no such sequences matched in the observed material. Assess time coverage, group identity and scroll position separately.

Each worker owns its controls and messages. If WeChat comes to the foreground or the desktop locks, all workers pause at their next guard check. Outstanding system calls can take time to return. Workers recheck their windows before resuming. Progress files use the request ID and source ID. The final report follows the group order in the command. Collection prepares the groups in sequence to avoid concurrent SQLite writes.

## Pauses, time limits and checkpoints

When WeChat comes to the foreground or the desktop locks, `check`, `collect` and `resume` pause automatically. After three uninterrupted seconds in the background, the reader checks the configuration, process, window and message order again. Watch for `paused`, `checking` and `resumed`. While paused, it leaves WeChat alone and discards the old scroll count. Closing or minimizing the window, conflicting matches, failed alignment or a `STOP` file ends the run.

The 24-hour range is fixed at startup in Beijing time (UTC+8). Each read converts relative dates to calendar dates. If a read spans midnight, the reader takes a fresh full list. Verification keeps later arrivals outside the original cutoff. Time precision depends on WeChat's separators.

Each group keeps its own timer. The reader continues as long as it can join older messages, even within the same minute. There is no fixed total duration or page limit for 24-hour WeChat reads. After 120 seconds of active paging without progress, that group returns `idle_timeout`. Other groups can continue.

- Repeated pages, extra time markers, scrolling alone and new arrivals at the bottom leave the timer running.
- A pause freezes the timer. It continues from the same elapsed time after verification. The initial read, checkpoint writes, final verification and position restoration fall outside the 120 seconds.
- The reader checks time between reads. A pending system call can finish later. If that call or final verification yields older messages that align, the reader continues.

Collection keeps one **plaintext** checkpoint per group under `work/group-study/checkpoints/`. It contains verified in-range text and media placeholders. A completed write clears it. A new single-group `collect` can replace a prior checkpoint after its first batch. Use `resume` after the process exits to keep the old range. The original messages still need to align. A `check` saves no message text.

Each request writes `work/group-study/progress-<request>.jsonl`, or `progress-<request>-<id>.jsonl` for parallel workers. Look for `probe-<request>.json` in the same directory for the final result. Progress alone cannot establish success. Keep diagnostics and aliases private.

To join incremental reads, the reader looks for a unique ordered match to the first eight known items, with at least two distinct text messages. If uncertain, it compares the full batch. After incremental reads, it verifies the merged sequence against a fresh list before export. A failed verification blocks that export.

## Running the native executable directly

Double-click `bin/QuietProbe.exe` or run the first command below. With no arguments, the executable tests the first window-enabled WeChat source for an overlapping earlier batch and writes diagnostics to `work/group-study/probe-*.json` without saving text. Choose one command at a time and wait for it to finish.

```powershell
Start-Process -FilePath .\bin\QuietProbe.exe -WindowStyle Hidden -Wait
Start-Process -FilePath .\bin\QuietProbe.exe -ArgumentList '--probe','--all' -WindowStyle Hidden -Wait
Start-Process -FilePath .\bin\QuietProbe.exe -ArgumentList '--collect' -WindowStyle Hidden -Wait
```

The last command saves eligible text from the past 24 hours to local group inboxes. Missing timestamps count toward `undated` and media placeholders toward `media`. Review diagnostics for midnight changes, reversed timestamps and missing overlap. After `npm run digest:prepare`, describe the actual coverage in the digest. A gap can hide a discussion.

**To stop a batch**, create a file named `STOP` in `work/group-study/`. It blocks subsequent runs until removed. A client that stops responding can delay the return of a pending system call.

## Experimental QQ support

Use `--qq-ocr` only with explicit permission to capture the configured QQ windows for this run. It selects QQ sources in `"mode":"both"`. By default it tests the first one. Add `--all` to test all eligible QQ sources or `--collect` to collect from all of them.

Each target needs a unique matching window. The client must render into `PrintWindow` and the reader must recognize the correct title in the image. There is no desktop screenshot fallback. Images stay briefly in process memory. OCR can misread names, times and text. Test with an authorized group before relying on it. OCR alone cannot establish coverage.

## Reading diagnostics

| Field or status | Meaning |
| --- | --- |
| `first`, `pages`, `older`, `overlap` | Initial items, batches joined, older items found and length of the last valid overlap. |
| `older_confirmed` | The reader found earlier messages that align. |
| `crossed_start` | A time marker predates the requested start. Some message types can still be inaccessible. |
| `idle_timeout` | No older messages joined during 120 seconds of active paging. The start remains unconfirmed. Collection may have a resumable checkpoint. |
| `scanMs`, `idleMs`, `idleLimitMs` | Active paging time, active time since progress and the inactivity limit, in milliseconds. |
| `unchanged`, `step_limit` | A short probe or QQ experiment found no earlier material or reached its step limit. |
| `gap`, `diverged`, `ambiguous_overlap` | The reader could not verify continuity. Use authorized files to fill the gap. |
| `restore` | Whether the reader attempted to return. `reversed_steps` records a reversal attempt without proving the exact position. |
| `written` | Whether this run wrote a JSON file with message text. Check that the file exists. |
| `consistency` | `verified` means a full comparison validated incremental reads. `full` means the reader used complete pages. `mismatch` means verification failed. |
| `scanStatus`, `comparison`, `difference` | Original stop reason, verification result, list lengths and matching prefix and suffix counts. Existing text and media must keep their order. Added time markers must agree with known minutes. Missing rows, changed text or time conflicts block export. |
| `reads` | `full` and `incremental` count reads. `rows` includes rereads and verification. |
| `time_limit` | A short probe or QQ experiment reached its own time limit. |

Microsoft references cover [virtualized UI Automation lists](https://learn.microsoft.com/en-us/windows/win32/winauto/uiauto-workingwithvirtualizeditems), [ScrollPattern](https://learn.microsoft.com/en-us/dotnet/api/system.windows.automation.scrollpattern.scroll) and [PrintWindow](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-printwindow).
