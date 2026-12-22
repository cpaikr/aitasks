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
- **`startedPrograms`**: programs the application started, such as compilers.
  They count towards `committedBytes` but never as unused.
- **`noVisibleWindow`**: Excel is running without a window the user can see.
- **`someNamesUnavailable`**: some names could not be read. The figures are
  still complete.

## Rules

- Unused does not mean safe to close. A session can be idle while its background
  work runs, and a workbook can have unsaved changes. Suggest, and let the user
  close things. Do not end processes yourself.
- Names and folders can identify the user's clients. Keep them out of commits,
  issues, web searches and other outside services.
