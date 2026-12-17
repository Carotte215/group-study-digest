# Pause and resume regression tests

[简体中文](README.md) · **English**

From the repository root on Windows, run `python tests/resume/run.py` with Python 3.9 or later and the .NET Framework compiler used by the [Windows build](../../docs/windows.en.md). The harness creates a temporary directory and removes it on exit. It uses synthetic messages and never opens WeChat, QQ or your local group configuration.

The harness compiles the current Program, Resume, Pages, Increment and Selection sources along with the native self-tests. It isolates the process lock and substitutes a test clock and desktop adapter. This makes it possible to cross midnight, simulate foreground activity and terminate a child process at a known point. The tests exercise real process restarts, checkpoint files, message validation and exports.

| Scenario | What the test verifies |
| --- | --- |
| Foreground activity, rapid switching and a second pause | Switching back within three seconds restarts the wait. The reader selects the window again and verifies the messages before continuing. |
| New Year rollover and a pause longer than six minutes | The original cutoff stays fixed. Messages before the start and new arrivals during the pause stay out of the export. |
| Process exit during collection | A separate process resumes from the saved checkpoint. The test checks every output row in order and verifies that success clears the checkpoint. |
| Missing checkpoint, exit before the first read, changed text, duplicate matches or changed time | On uncertainty the reader stops, preserves valid checkpoints and avoids publishing incorrect records. |
| Minimized or replaced window, `STOP` and check mode | An interrupted run creates no new archive. A `check` writes neither message text nor checkpoints. |
| Continuous progress and slow history loading | The reader joins 855 batches, accepts older messages within the same minute, handles history arriving after more than 21 steps and continues if final verification uncovers older messages. |
| Inactivity timer | New arrivals at the end do not extend the timer. After 120 seconds without progress, collection saves resumable progress. A pause freezes the elapsed time. |
| Independent group timers | One group can time out while the other two reach the requested start. |

Look for `PASS 23 integration scenarios` after the single-group tests.

The parallel tests synchronize three native threads on simulated windows. They check overlapping reads, new arrivals, transient connection failures, messages swapped between groups, repeated sequences, conflicting or missing windows and offsets after restoring the scroll position. One worker stays blocked during a foreground pause and must still respect the three-second wait when it returns.

The restart tests inspect three separate checkpoints, substitute a checkpoint from the wrong group and check each group's output after recovery. Look for `PASS parallel trials, pause and recovery` at the end.

Live client reordering, blocked system calls and the exact timing of user interaction require separate checks on a real desktop.
