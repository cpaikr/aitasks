# Plan

## Decided

- Windows is the primary platform.
- The user selects which applications to monitor. The code must not restrict
  monitoring to a fixed list.
- There are two ways in: a visual interface for the user and an interface for
  AI agents.
- **Stack:** a C#/.NET tray app, for direct access to Windows process, window
  and Excel information.
- **Agent interface:** a command, `aitasks --json`, with a short skill that
  explains it. The command asks the running tray app over a named pipe that only
  the same Windows user can open. Add an MCP server only if the command proves
  insufficient.
- **Shared data:** the window and the command use the same collector, so they
  report the same figures.
- **Monitoring only at first:** the first version cannot close anything.
- **Memory figures:** show private working set as "in RAM" and committed private
  memory as "committed". Private working set leaves out
  [shared memory](docs/research.md#memory-figures) but makes idle processes look
  small [when RAM is short](docs/research.md#private-working-set-hides-paged-out-memory).
- **Started programs:** count programs an application starts, such as compilers
  run by a Claude session, but show them separately from its own processes.
- **Collection:** collect continuously in the tray, because unused time
  needs it.
- **Agent visibility:** agents see only the selected applications. The panel can
  also list the others when the user clicks the RAM figure, and says nothing about
  them to agents.
- **Identical processes:** processes that nothing tells apart share one line, named
  for what they do. Chrome tabs are named only from Chrome's own Task Manager,
  while the user has it open.
- **UI framework:** WPF.
- **Window:** a small, compact panel that opens from the tray icon and closes when
  the user clicks away. It leads with what holds memory while unused. See the
  [design](docs/design.md).
- **Language:** English and Korean, following the Windows language, with a
  setting to change it.

## First version

All five steps are built, except the short history in step 3. Neither the panel nor
agents use it, so it was removed.

1. **Choose applications.** List running applications with a checkbox and a
   search field. Remember the selection by application identity rather than
   process ID or full path, because both change after a restart or update.
2. **Show usage.** For each selected application, show unused memory, with
   its items underneath, largest first. The total, RAM and CPU appear on pointing
   at a row.
3. **Show activity.** Show how long each process has gone without meaningful
   CPU use, and a short history of RAM and CPU.
4. **Add detail where available.** The adapters currently cover:
   - Chrome and T3 Code: process roles where recognizable. Chrome tabs and
     extensions have names once its [Task Manager](docs/research.md#chrome-tab-names)
     has been open. T3 Code's own windows and pages remain unnamed.
   - Claude: session name, project folder and reported status, also for sessions
     another application started. Those include everything the session runs.
   - Excel: open workbooks for each separate instance, window visibility and
     [xllock Explorer session details](skills/aitasks/SKILL.md) when available.
5. **Serve agents.** Return the selection and the same figures as JSON.

The monitor must itself stay light. The first build uses
[about 45 to 55 MB](docs/research.md#cost-of-the-monitor) and almost no CPU while
the panel is closed. Proposed budget: 75 MB committed, and 0.5% of one core while
closed.

### Limits to show honestly

- ChatGPT's Codex sessions appear to share one process, so report the
  application total and do not estimate RAM per chat.
- Workbooks open in the same Excel instance share its usage and cannot be split.
- Idle does not mean safe to close. A Claude session can report itself idle
  while background work is still running.

## Future direction

In rough order, each depending on what daily use shows:

1. **Leftover processes:** flag helpers whose parent application or session has
   ended.
2. **Alerts:** notify when an application passes a RAM limit or a session has
   been unused for a set time.
3. **Closing things:** close a selected session or process after confirmation.
   Excel needs particular care because unsaved work can be lost. Decide
   separately whether agents may ever do this.
4. **More adapters:** browsers, editors or other applications that are used
   often enough to justify it.
5. **Longer history:** trends over days, to find slow memory growth.
6. **macOS:** only if monitoring the Mac becomes a real need.

## Excel launch diagnostics

The Excel adapter reads the matching schema 1 snapshot under
`%LOCALAPPDATA%\xllock\excel-sessions\<excelPid>-<excelStartFileTime>.json`.
It checks the PID and exact Windows creation FILETIME in the file against
the sampled process. A nonterminal step also needs a matching live launcher
PID and creation time. Without it, the outcome stays unknown. An instance
without a matching snapshot has unknown origin. Neither visibility nor
CPU activity establishes who started Excel or whether it can be closed.

Offline tests and a [live Windows check](docs/research.md#xllock-session-check)
covered the reader, tray row and JSON. After rollout, check the installed
Explorer, tray and command together if a hidden process persists. Older
launches cannot be attributed retroactively.

## Next action

The [Windows check](docs/research.md#windows-check) is done for Claude and Excel.
The panel follows the [design](docs/design.md). Use the panel and the command
daily, and choose the next step from what that shows. Record ChatGPT's processes
the next time it is running.
