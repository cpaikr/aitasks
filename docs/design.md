# Panel design

How the aitasks panel looks and behaves. [PLAN.md](../PLAN.md) owns scope and
decisions. Names and figures in the picture are invented.

![On opening, with one session selected, and in Korean](panel.png)

## Purpose

The computer feels slow. The user clicks the tray icon, sees what holds memory
while unused, decides what to close, and closes it in its own application.

## Structure

One narrow panel, about 316 px wide, above the taskbar beside the tray icon.
Detail appears in place when asked for. There are no tabs or extra windows.

Every figure on the right is committed memory, so rows can be compared at a
glance. Other figures wait until a row is selected or pointed at.

1. **Headline:** memory held by items unused for over an hour. Pointing at it
   shows how many items that is.
2. **One row per running application:** its unused memory, largest first. Bars
   compare applications with each other: the longest is the one with the most.
   With nothing unused, the name is grey and has no bar. Pointing at a row shows
   the application's total.
3. **Open application:** unused items, largest first, then one line for
   everything else. That line opens to list items used in the last hour, with
   started programs as a group of their own. With nothing unused, it is already
   open. Grey bars behind amounts show each item's or group's share of the
   application's total committed memory. Groups include their nested items.
4. **Selected item:** how long it has gone unused, with its project folder or
   process ID, and a reminder to check for running or unsaved work. Pointing at
   an item shows its full name, RAM, CPU and full folder path.
5. **Footer:** the percentage and bar show how much of the computer's RAM is
   in use. The button opens the application and language picker. In the picker,
   the largest running application by committed memory sets the full bar width,
   even when a search hides it.

An item is a Claude session, an Excel instance or, without an adapter, a process.
An Excel instance is named after its workbook. With several, a count such as "+2"
follows the first name, and pointing at the row lists them all, because they
share memory and closing the instance closes every one.
What is left of Claude outside its sessions is one item, "Claude app".

A session's unused time starts when Claude reports it idle. CPU use seen since
then, by the session or anything it started, restarts the count. A busy session
is in use.

## Behaviour

- Hovering over the tray icon for 150 ms previews the panel without taking
  keyboard focus. The preview hides after 300 ms outside both the icon and panel.
- Clicking the icon or the preview activates the panel. Clicking outside or
  pressing Escape then closes it. Collection continues.
- One application and one item are open at a time.
- The panel grows with its content up to the available screen height, then the
  list scrolls while the headline and footer stay in place.
- Figures update in place. Rows do not change order while the panel is open.
- Every row can be reached and opened by keyboard, with a visible focus outline.
- Long names are cut with an ellipsis and shown in full in a tooltip. Row
  tooltips are also given to screen readers.

## States

| State | What appears |
|---|---|
| No applications chosen | The application picker, opened directly |
| Just started | Current figures. Unused time counts only from when collection began |
| Nothing unused | "Nothing unused" as the headline. In the first hour, also when counting began |
| Application not running | Left out until it runs. The picker still lists it |
| No chosen application running | "None of your applications are running" |
| Value cannot be measured | "Unknown", never an estimate |
| Adapter fails | Basic figures stay, with "Some names are unavailable" |
| Session without a name | "Unnamed session" |
| ChatGPT opened | Its total, with "Per-chat figures unavailable" |
| Excel instance without a window | "No visible window" when selected |
| Excel instance without a workbook name | "Workbook name unknown" |

## Appearance

- Pretendard for English and Korean, regular and semibold, bundled with the app
  together with its Open Font License. Body 14 px, supporting text 13 px,
  headline 16 px semibold. Figures are right-aligned with ordinary digits:
  Pretendard's equal-width digits made each refresh about three times as costly.
- White panel, near-black text and grey supporting text. One accent, burnt
  orange `#C75B12`, marks unused memory and nothing else.
- Text uses WPF's ideal letter spacing with ClearType. Snapping letters to whole
  pixels looked rough, and without the ClearType hint this window falls back to
  grey smoothing. Checked at 100% scaling only.
- Compact spacing: item rows are 24 px and application rows about 38 px,
  or 29 px without a bar.
- No decorative motion. Opening a row may take up to 150 ms and is instant when
  Windows animations are off.
- Support Windows high-contrast colours and display scaling.

## Assumptions to check in use

- One hour is the threshold for "unused".
- Less than 0.6 seconds of CPU time in a minute does not count as use. That is
  about 1% of one core.
- A dark version is not designed.
