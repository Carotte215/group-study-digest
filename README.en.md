# Group Study Digest

[简体中文](README.md) · **English**

Turn a day of WeChat and QQ discussions into a short PDF. The digest follows each question through the answers, disagreements and corrections. A separate section covers useful interview questions, internships and hiring updates, with firsthand experiences distinguished from secondhand accounts.

**The English Skill writes in English even when the chat is in Chinese.** The [Chinese Skill](skills/group-study-digest/SKILL.md) keeps its Chinese defaults. Both use the same importer, evidence checks and export tools.

| Source | What you can do |
| --- | --- |
| JSON or TXT files from designated groups | Import repeatedly, follow replies across days and flag entries the importer could not parse. |
| Open WeChat windows on Windows | Read already loaded text through a compatible Computer Use observer without typing or switching focus. |
| WeChat history on Windows | Run an experimental one-time read. Each new page must overlap the previous one. The reader reports gaps when it cannot verify continuity. |
| QQ on Windows | Start with files. Experimental window OCR is off by default and requires separate permission. |

The CLI imports, deduplicates, checks references and exports files locally. Codex reads the selected material and writes the digest. The model service you use processes content you give it. Review the [privacy notes](#privacy) before working with real messages.

## Try a file import

Use Node.js 24. There are no npm packages to install. Run the examples from the repository root in a fresh workspace. The sample group and messages are fictional.

1. Run `npm run init`. Add the following source to `work/group-study/sources.json`.

   ```json
   {"sources":[{"id":"demo","platform":"qq","group":"Example Systems Group","mode":"files"}]}
   ```

2. Run `npm run init` again. Save this UTF-8 text as `work/group-study/inbox/demo/example.txt`.

   ```text
   qq|Example Systems Group
   2026-04-08 09:10 Alex: Does the kernel timing include compilation?
   2026-04-08 09:15 Sam: We record the first call separately from the runs after warm-up.
   ```

3. Prepare that calendar day.

   ```sh
   npm run digest:prepare -- 2026-04-08
   ```

The command prints a run ID and writes private source material to `work/group-study/runs/RUN_ID/input.json`. Omit the date for a rolling 24-hour window. Times use Beijing time (UTC+8). The [input and draft reference](skills/group-study-digest/references/input.en.md) covers JSON, reply chains, reference IDs and link checks.

## Install the English Skill

Build a self-contained Skill directory from the shared scripts and [English instructions](skills/group-study-digest/SKILL.en.md).

```sh
npm run skill:en
```

Copy the resulting `dist/group-study-digest-en/` folder into your personal Codex skills directory, for example `~/.codex/skills/`. Its name is `$group-study-digest-en`, so you can keep the Chinese Skill installed too. The build includes the license and public files only. A rebuild stops if it finds unexpected files. Keep private `local.json` bindings in the installed copy.

Start a conversation in the repository root and try the prepared example.

> Use $group-study-digest-en to summarize the imported discussion for April 8, 2026. Explain what each person meant by kernel timing. Deliver an English PDF.

You can also ask Codex to follow [SKILL.en.md](skills/group-study-digest/SKILL.en.md) directly in this checkout. To install the Chinese edition, copy [the original Skill folder](skills/group-study-digest) instead.

## Export a digest

PDF export needs Python 3 and [ReportLab](https://pypi.org/project/reportlab/). Install it with `python -m pip install reportlab` if needed. English uses ReportLab's bundled Vera fonts. The Chinese template uses Microsoft YaHei by default. See the [font settings and draft examples](skills/group-study-digest/references/input.en.md).

For a manual export, put `brief.json` beside the run's `input.json`. Write the prose in English and include `"language":"en"`. Use actual `rows` IDs for every topic, viewpoint, career item and resource. Then run `npm run publish:pdf -- RUN_ID` with the ID from the prepare step. For optional Markdown, use `draft.json` and `npm run publish:notes -- RUN_ID`.

The repository CLI defaults to Chinese when the language is omitted. The standalone English package defaults to English. The writer translates the material and verifies each claim. The CLI validates references and formats the draft without contacting a model or sending messages to groups. Find exports in `outputs/`.

## Check a WeChat group on Windows

Follow the [Windows setup and diagnostics guide](docs/windows.en.md) to build the shared `bin/QuietProbe.exe`, configure sources and bind an installed Skill. Open the group's separate chat window, scroll to the latest messages, leave it unminimized and switch to another app. Client versions and UI language affect what the reader can access.

From a chat with local command access, or from Dot connected to that computer, try this request.

> Use $group-study-digest-en to check the last 24 hours in the WeChat group Example Compiler Group without saving message text.

For the example source `wx01` configured as `wechat` with `mode` set to `both`, choose one command at a time.

| Command | Scope |
| --- | --- |
| `npm run wechat -- plan wx01` | Check configuration without opening a window. |
| `npm run wechat -- check wx01` | Test coverage without saving message text. |
| `npm run wechat -- collect wx01` | Save plaintext locally and prepare material for this group. |
| `npm run wechat -- resume wx01` | Continue an interrupted collection from a verified checkpoint. |

The [Windows guide](docs/windows.en.md) also explains parallel batches for two or three WeChat groups. While you use WeChat, the reader pauses. It rechecks the windows after three seconds in the background. Reading continues as long as older messages keep arriving. An active group times out after 120 seconds without progress.

Use `npm run daily:wechat` only when every configured source is in scope. It collects enabled WeChat groups in `both` mode and then prepares the full source list, including existing imports. It does not start QQ OCR or send data to a model. There is no scheduled task or resident listener.

## Project layout

| Path | Purpose |
| --- | --- |
| `outputs/` | Generated digests |
| `work/group-study/` | Private configuration, diagnostics, SQLite index, inboxes and per-run drafts |
| `work/archive/` | Optional private backups outside the collection workflow |
| `bin/`, `dist/` | Generated Windows executable and packaged English Skill |
| `skills/group-study-digest/` | Both language editions, schemas and shared scripts |
| `native/`, `tests/`, `docs/` | Windows sources, offline tests and guides |

Git ignores the data, output and build directories. Run `npm test` for synthetic tests of window matching, gaps, repeated messages, group isolation, cross-day replies, privacy checks and publishing. See the [Windows integration test guide](tests/resume/README.en.md) for pause and recovery scenarios.

## Privacy

- Use only groups and devices you are authorized to process. Confirm the groups, time range and sharing permissions.
- Local archives, checkpoints, drafts and exports are plaintext. Keep working directories, images, real group names, raw messages and diagnostics out of public repositories and issues. Review redactions before sharing.
- Window matching uses the app, the title and available UI structure. Handle groups with identical names separately. A partial read can miss messages even if the reader reaches the requested time boundary.

## Acknowledgements

Thanks to BBuf for sharing [wechat-scroll-ocr](https://github.com/BBuf/AI-Infra-Auto-Driven-SKILLS/tree/9857e6f41ef4639412454c628ed22e5964970ad8/skills/wechat-scroll-ocr). It inspired the way this project organizes technical discussions around questions and preserves different views and their assumptions. The importer also supports its `rows` and optional `capture.rowsDigest` fields.

## License

[MIT License](LICENSE)
