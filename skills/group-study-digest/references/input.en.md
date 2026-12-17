# Sources, message files and drafts

[简体中文](https://github.com/Carotte215/group-study-digest/blob/main/skills/group-study-digest/references/input.md) · **English**

## Register a source

Run `init` from the workspace root. Give every authorized group a stable ID in `work/group-study/sources.json`. Run `init` again to create the inbox directories. All examples below are fictional.

```json
{
  "sources": [
    {"id":"wx01","platform":"wechat","group":"Example Compiler Group","mode":"both"},
    {"id":"qq01","platform":"qq","group":"Example Interview Group","mode":"files"}
  ]
}
```

- `id` starts with a lowercase letter. Use 2 to 26 lowercase letters, digits, underscores or hyphens. Assign a new ID if the group changes.
- `platform` is `wechat` or `qq`. Match the full `group` name exactly.
- `files` accepts imports, `window` observes an open chat window and `both` enables both routes. Leave `pair` false unless the user confirms a WeChat chat window and a history window for the same group.

## Import files

Save UTF-8 JSON or TXT in `work/group-study/inbox/ID/`. Dates and times use Beijing time (UTC+8). Do not read encrypted backups or client data directories directly.

JSON requires `group` and an array of `rows`. Include `platform`, especially when a group name exists on both platforms, where it is required. Each row needs `date`, `time` and `text`. Missing or invalid rows count as gaps. IDs must be unique within the file. A `reply_to` points to another ID in the same file. The importer follows up to eight reply levels and supports BBuf's `rows` format with the optional `capture.rowsDigest` checksum.

```json
{
  "platform": "qq",
  "group": "Example Interview Group",
  "rows": [
    {"id":"a","date":"2026-12-15","time":"21:01","sender":"A","text":"How should we compare latency?"},
    {"id":"b","reply_to":"a","date":"2026-12-16","time":"08:01","sender":"B","text":"Measure compilation separately from steady-state execution."}
  ]
}
```

A TXT file starts with `platform|full group name`. Put one message on each following line. Use JSON for multiline code.

```text
qq|Example Interview Group
2026-12-16 08:02 Pat: Warm up before measuring steady-state latency.
```

For text or screenshots supplied by the user, preserve the dates, times and sequence you can establish. Mention uncertain fragments separately.

Repeated messages within a batch retain their multiplicity. Reimports match on source, minute, sender, text and occurrence number within the minute. Window reads match a sequence from the previous batch. Nickname changes, truncated ranges and multiple input routes can produce duplicate accounts of a discussion. Merge those accounts when writing.

Each prepare creates a separate run directory. The inbox, `study.sqlite` and `runs/` can contain personal information. Keep them private. Saved material persists until you remove it.

## Draft an English PDF

Write `brief.json` beside this run's `input.json`. The installed English Skill defaults to English. Set `"language":"en"` explicitly when drafting so the repository CLI also renders in English. Use `"zh"` for Chinese. The selected language controls the template and accepted labels. Write or translate the prose before rendering.

Replace **all** sample text and reference IDs with evidence from the selected run. Use the generated IDs in `input.json` under `rows`. IDs from the imported file and `context` do not qualify.

```json
{
  "language": "en",
  "title": "Systems Discussion Digest",
  "intro": "Two benchmark results looked inconsistent until the group compared their timing boundaries.",
  "topics": [{
    "title": "Should a kernel benchmark include compilation?",
    "summary": "One test started with the first request. The other started after warm-up.",
    "refs": ["question-id", "benchmark-id", "deployment-id", "reply-id"],
    "views": [
      {"text":"The benchmark author wanted the cost per call once the kernel was ready.", "refs":["benchmark-id"]},
      {"text":"The deployment team included compilation because the first user has to wait for it.", "refs":["deployment-id"]}
    ],
    "takeaway": "They agreed to report the first call and the steady-state mean separately."
  }],
  "careers": [{
    "title": "How did the interviewer probe the reported speedup?",
    "source": "Firsthand interview",
    "summary": "In a second-round internship interview, a candidate had to explain the warm-up count and why the gain shrank for longer inputs.",
    "refs": ["interview-id"]
  }],
  "resources": [{
    "title": "Kernel benchmark log",
    "summary": "A shared table lists the input shapes and timing boundaries for both runs.",
    "refs": ["resource-id"]
  }]
}
```

Include at least one item across `topics`, `careers` and `resources`. Each item needs a title, a summary and a nonempty `refs` array. Use searchable names or project numbers for resources. Omit links from the PDF. The optional introduction must be supported by the cited items.

Topics and career entries can include up to four views, each with its own `text` and `refs`. Include the evidence for an optional `takeaway` in the parent item's `refs`. Omit conclusions the group did not reach.

| English `source` for a career entry | When to use it |
| --- | --- |
| `Firsthand interview` | A candidate describes their own interview. |
| `Firsthand job search` | An applicant describes their own application or offer process. |
| `Secondhand account` | Someone retells another person's experience. |
| `Job posting` | A hiring announcement or vacancy. |
| `Recruiter Q&A` | The hiring side answers a question. |

Keep each field on one line. English limits are 52 characters for the document title, 280 for the introduction, 96 per item title, 520 per summary, 280 per view and 260 per takeaway. Use a concise paraphrase. Avoid full group names, personal identifiers, links and private paths.

Run `node "SKILL/scripts/daily.mjs" publish-pdf RUN_ID`. PDF export requires Python 3 and ReportLab. English uses the Vera fonts shipped with ReportLab. Chinese defaults to Microsoft YaHei on Windows. Override the interpreter with `GROUP_STUDY_PYTHON` or the TrueType fonts with `GROUP_STUDY_FONT_REGULAR` and `GROUP_STUDY_FONT_BOLD`. The renderer leaves member identities, evidence IDs and internal paths out of the template.

## Optional Markdown

Write `draft.json` in the same run directory and use `node "SKILL/scripts/daily.mjs" publish RUN_ID`. Replace the ID placeholder with an actual ID from the current run.

```json
{
  "language": "en",
  "cards": [{
    "kind": "term",
    "level": "Group question",
    "title": "Why warm up a microbenchmark?",
    "finding": "The discussion distinguished the first call from steady-state execution.",
    "explain": "The first call can include compilation.",
    "exercise": "Measure the first iteration and later iterations separately.",
    "refs": ["current-row-id"],
    "links": []
  }]
}
```

Choose `technology`, `term`, `interview`, `job` or `reading` for `kind`. Use `level` to describe the evidence. Include `deadline` for job cards. A link looks like `{"origin":"external","title":"Public documentation","url":"https://example.org/docs"}`. For `"origin":"group"` the exact URL must occur in a cited message. Verify public accessibility yourself. The CLI checks the fields and cited IDs. The writer checks the claims.
