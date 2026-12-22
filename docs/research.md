# Research

Findings from 2026-12-22. Process observations come from a Mac and **have not
been confirmed on Windows**.

## Existing tools

Based on each project's documentation, plus a partial reading of the Agentinel
and agtop source. None was installed or run.

| Tool | Useful here | Gap |
|---|---|---|
| [Agentinel](https://github.com/0x0funky/Agentinel) | Windows tray app, idle detection, JSON command, agent skill | No Excel or ChatGPT category; labels sessions by project folder; last updated June 2026 |
| [agtop](https://github.com/MBrassey/agtop) | CPU and RAM per agent, JSON output, custom matchers | Terminal only; built for coding agents |
| [abtop](https://github.com/graykode/abtop) | Native Windows support, JSON output | Focuses on tokens and context |
| [Aegis](https://github.com/antropos17/Aegis) | Windows desktop app with CPU and RAM charts | Beta; mainly a security monitor |

No tool reviewed combined user-selected applications, named Claude sessions and
separate Excel instances. That gap is the reason to build.

## Claude

- Claude Code writes `~/.claude/sessions/<pid>.json` for each running session.
  Useful fields: `pid`, `procStart`, `name`, `cwd`, `status`, `statusUpdatedAt`,
  `entrypoint`. Compare `procStart` with the process to detect a reused ID.
- The format is internal, so an adapter must tolerate missing or changed fields.
- The same folder holds `.key` files. Never read, log or copy them.
- `status` can say `idle` while the desktop app shows the session as working.

## ChatGPT

Codex sessions appeared to share one `codex` background process with a few
helpers. No reliable link between a chat and its RAM was found.

## Excel

Not yet tested. Separate instances should each have an `EXCEL.EXE` process,
while workbooks opened normally usually share one. Window titles or Excel's
automation interface may supply workbook names.

## Memory figures

Ten idle Claude sessions on the Mac, measured together:

| Method | Total |
|---|---|
| Resident memory, added up | about 1,270 MB |
| Footprint, which avoids most double counting | about 820 MB |

Adding up resident memory overstated usage by about half.

[Claude Code issue 91578](https://github.com/anthropics/claude-code/issues/91578)
shows the same effect on Windows. It reports idle sessions leaving helper
processes running, with 33 GB of resident memory on a 28 GB computer. A log line
from the same day puts the footprint at 5.4 GB against 31.6 GB resident. The
issue was closed for inactivity, so check whether the problem still occurs.
