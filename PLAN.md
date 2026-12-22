# Plan

## Decided

- Windows is the primary platform.
- The user selects which applications to monitor. The code must not restrict
  monitoring to a fixed list.
- There are two ways in: a visual interface for the user and an interface for
  AI agents.

## Proposed

These are recommendations awaiting the owner's confirmation.

- **Stack:** a C#/.NET tray app, for direct access to Windows process, window
  and Excel information.
- **Agent interface:** a command, `aitasks --json`, with a short skill that
  explains it. Add an MCP server only if the command proves insufficient.
- **Shared data:** the window and the command use the same collector, so they
  report the same figures.
- **Monitoring only at first:** the first version cannot close anything.
- **Memory figure:** private working set, which leaves out shared memory. Adding
  up full working sets counts shared memory repeatedly. See the
  [measurement](docs/research.md#memory-figures).

## First version

1. **Choose applications.** List running applications with a checkbox and a
   search field. Remember the selection by application identity rather than
   process ID or full path, because both change after a restart or update.
2. **Show usage.** For each selected application, show total RAM and CPU, with
   its processes underneath, sortable by either figure.
3. **Show activity.** Show how long each process has gone without meaningful
   CPU use, and a short history of RAM and CPU.
4. **Add detail where available.** Start with two adapters:
   - Claude: session name, project folder and reported status.
   - Excel: open workbooks for each separate instance.
5. **Serve agents.** Return the selection and the same figures as JSON.

The monitor must itself stay light. Set a RAM and CPU budget once the first
working build can be measured.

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

## Open questions

- Should agents see every running application, or only the selected ones?
- Should the figures be collected continuously in the tray, or only while the
  window is open? History and unused time need continuous collection.

## Next action

On the Windows machine, record how Claude, ChatGPT and separate Excel instances
appear as processes, and confirm that the Claude session files exist there.
Update [docs/research.md](docs/research.md), then build steps 1 and 2.
