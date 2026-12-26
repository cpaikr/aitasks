---
name: aitasks
description: Read which of the user's chosen Windows applications, Claude sessions and Excel workbooks hold memory, use CPU, or have gone unused. Use when the computer is slow or short of memory, or the user asks what they could close.
---

# aitasks

Run `aitasks --json`. It prints the same figures as the user's aitasks tray panel.
It only reads: it cannot close anything.

If it fails, it prints the reason and exits with code 1. When the tray app is not
running, ask the user to start it. Figures start from that moment.

## Reading the figures

- **`applications`**: only those the user chose in the panel. Others are left out,
  so do not present the list as everything on the computer. An empty list means
  nothing has been chosen.
- **`committedBytes`**: memory held, in RAM or paged out. Use this to compare
  items. `inRamBytes` is the part in RAM now, and looks small for idle items when
  memory is short.
- **`unusedMinutes`**: time without meaningful CPU use, or a Claude session's own
  idle time. For anything but Claude sessions it cannot reach back before
  `countingSince`, so soon after that time a low figure says little.
- **`unused`**: true from `unusedAfterMinutes` on. `unusedBytes` adds up the
  committed memory of these items.
- **`cpuPercent`**: share of the whole computer. `null` means not known yet.
- **`items`**: a `session`, a `workbook`, a plain `process`, or `rest`, which is
  what remains of the application. Workbooks open in the same Excel
  share one item, and its memory cannot be split between them.
- **`role`**: optional process role for Chrome and T3 Code, such as `renderer`
  (web pages), `window` (T3 Code's own window or a page in it), `extension`, `gpu`
  or `server`. Use `processId` to distinguish processes with the same role.
- **`namesReadAt`**: present when `names` holds Chrome tab or extension names. They
  were correct at that time, and a tab may have moved to another page since.
  Without it, a `renderer` is some web page: do not guess which. The user can
  press Shift+Esc in Chrome to make the names available. Incognito tabs never
  have names.
- **`startedPrograms`**: programs the application started, such as compilers.
  They count towards `committedBytes` but never as unused. A Claude `session`
  here includes the memory of everything it runs.
- **`noVisibleWindow`**: Excel is running without a window the user can see.
- **`excelSession`**: optional details about the launch of this Excel instance.
  If absent, its origin is unknown. A match has `origin` set to `xllock` and
  `mode` set to `edit` or `readOnly`. This describes the original session, even
  if the instance now contains different workbooks.
  - `state` of `starting`, `opened` or `displayed` gives the last step reported
    by a launcher still running at sample time. Check `noVisibleWindow` for
    current visibility and `unusedMinutes` for CPU activity.
  - `closed` means xllock confirmed the tracked workbook closed. `openFailed`
    means the open failed. `unconfirmed` means tracking ended without confirming
    closure. Only these three states include `endedAtUtc`, when tracking ended.
    None proves the workbook was published or that Excel is safe to close.
  - `unknown` means the launcher disappeared without a final record. The
    origin and mode are known, but the outcome and end time are unknown.
- **`someNamesUnavailable`**: some names could not be read. The figures are
  still complete.

## Rules

- Unused does not mean safe to close. A session can be idle while its background
  work runs, and a workbook can have unsaved changes. Suggest, and let the user
  close things. Do not end processes yourself.
- Names and folders can identify the user's clients. Keep them out of commits,
  issues, web searches and other outside services.
