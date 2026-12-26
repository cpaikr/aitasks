# Research

Findings from 2026-12-22. The first process observations came from a Mac. The
[Windows check](#windows-check) followed on the same day and takes precedence
where they differ.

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

Tested on Windows only. See the [Windows check](#excel-on-windows).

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

## Windows check

One Windows 11 PC with 16 GB of RAM and 18 logical CPUs, under memory pressure
(about 1.3 GB free) while builds ran in some Claude sessions. All figures are
from a single 10-second sample.

### Collecting the figures

One `NtQuerySystemInformation` call returned private working set, committed
memory, CPU time, start time and parent for all 465 processes in about 64 ms,
without opening each process. A process ID with its start time identifies a
process reliably.

### Private working set hides paged-out memory

| `claude.exe`, 44 processes | Total |
|---|---|
| Private working set | 2,074 MB |
| Committed private memory | 6,176 MB |
| Full working set | 7,061 MB |

Private working set counts only what is in RAM now. When memory is short,
Windows compresses or pages out idle processes, so their figure falls although
they still hold the memory. Individual idle sessions showed 27 to 82 MB in RAM
against 204 to 253 MB committed. Committed memory also includes memory that was
reserved for use but never touched, so it is not a RAM figure.

### Claude on Windows

- The desktop app is a Store package. Sessions run a separate `claude.exe` from
  the user's roaming app data folder, as descendants of the app. Both paths
  contain a version number.
- All 14 session files matched a running process. `procStart` is a Windows file
  time in UTC and equalled the process start time exactly.
- Several sessions had a second `claude.exe` beneath them. Attribute it to the
  parent session.
- `status` was `idle` or `busy`. Idle sessions used at most 0.05% of total CPU
  themselves. One session marked idle used 0.16% including its helpers.
- Programs started by sessions matter: with compilers and shells included, the
  Claude tree rose from 44 to 117 processes and from 7% to 17% of total CPU.

### ChatGPT on Windows

ChatGPT is the Store package `OpenAI.Codex`, with `ChatGPT.exe` as its main
program. The app was not running, so its process layout and the shared `codex`
process are **not confirmed on Windows**. Two of its background programs, a
Chrome extension host and a sandbox service, were running without it.

### Excel on Windows

- Two instances created through automation each had their own `EXCEL.EXE`.
- Each open workbook had its own top-level `XLMAIN` window with the workbook name
  in the title. An instance also has other `XLMAIN` windows, titled only `Excel`
  or untitled, to ignore.
- An `EXCEL7` child does not mark a workbook, as first thought. Windows titled
  only `Excel` had one, and a hidden window with a workbook title did not. Only
  the title is used.
- Checked on 22 December 2026 with files opened by `excel.exe /x`: two workbooks
  in one instance and one in another were named correctly. While a file is still
  loading, its window is titled only `Excel`.
- Two instances already running had been started by automation hours earlier and
  had no visible window. One had a document title in a hidden window. Such
  instances use memory without appearing on the taskbar. Whether they are still
  needed cannot be told from the process.
- Protected View is untested, because it is turned off on this PC.

### Chrome and T3 Code on Windows, 23 December 2026

Chrome and T3 Code (Beta) each ran several processes under one executable
name. Their startup switches identified renderers, GPU and network processes.
Chrome also distinguished extension renderers. T3's packaged server and a
helper used the same script, with a bootstrap descriptor on the server.
The process that started the GPU and renderers was distinct from both.

Checked the role reader against running processes. These details can change
between versions. Unrecognized processes keep their executable and PID.
The reader caches only the role for a process ID and start time. Command
lines can contain private data and stay out of reports and logs.

### Chrome tab names

Windows, 24 and 26 December 2026, Chrome 159 with separate test profiles and
invented pages. The process list and command lines do not say which tab a process
holds. Two documented routes are closed: the
[processes API](https://developer.chrome.com/docs/extensions/reference/api/processes)
for extensions is limited to the Dev channel, and since Chrome 136 the
[remote debugging switches](https://developer.chrome.com/blog/remote-debugging-port)
do not work with the default profile.

Chrome's Task Manager (Shift+Esc) shows the task and process ID of every tab and
exposes its table to Windows UI Automation.

- All rows could be read, including those scrolled out of view, with the window
  open, covered or minimized. While minimized, the table is only in the
  unfiltered automation tree.
- Tasks that share a process follow the first, and only the first shows the ID.
- Task names start with a prefix in Chrome's language, such as "Tab: ". Incognito
  tasks have prefixes of their own, so they can be left out.
- A reading took 6 to 250 ms. Rows can change order meanwhile, so the reader
  checks the order again before it accepts them.

Not measured: whether reading this window makes Chrome itself use more memory.
English and Korean were tested. Other languages leave the tabs unnamed.

### Cost of the monitor

First working build, Release, same PC, about 240 processes in the login session:

| | Result |
|---|---|
| One sample of every process | about 9 ms of CPU |
| Closed, sampling every 15 seconds | 0.2% of one core over a minute, 43 MB committed |
| Shortly after opening, refreshing every 2 seconds | about 4% of one core, 55 MB committed |

Drawing in software instead of on the graphics card cut committed memory after
opening from 132 MB to 55 MB. The runs were short, so check for growth over days.

## xllock session check

Windows, 2026-12-23. An isolated build of xllock's Excel session code opened
an invented writable workbook in fresh desktop Excel. It loaded PERSONAL.xlsb
and wrote its snapshots to a test directory. The live aitasks collector fed
the tray row model and command JSON serializer. Both reported xllock edit
mode through starting, opened, displayed and closed. The window was hidden
until displayed and hidden again after closing the unchanged workbook.
Only the closed state included a tracking end time.

At close, xllock reported zero workbooks and no visible window. The probe
held its references for four seconds to sample that state. Excel exited on
its own within 20 seconds of the probe ending. This run did not reproduce
a persistent hidden process. It bypassed Explorer registration, the installed
tray and the command's named pipe.
