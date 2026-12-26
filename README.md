# aitasks

A Windows monitor for the RAM and CPU used by the applications you choose. You
view it in a small tray panel, and AI agents read the same data through a command.

**Status:** early. The tray panel and the command for agents work: choose
applications and see their live memory, CPU and unused time. Claude sessions and
Excel workbooks appear by name, including Claude sessions that T3 Code started.
Chrome and T3 Code processes show what they do, such as web page, extension or
server, and processes that look the same share one line.

The figure beside each application counts only memory unused for at least an
hour. Expand the app to see unused items first, then recent items and programs
the app started. Each list opens largest first and stays in place until you
reopen the panel.

## Run

Needs Windows 11 and the .NET 10 SDK.

```powershell
dotnet run --project src/Aitasks.Panel -c Release
```

Hover over the tray icon to preview the panel without changing focus. Move
away to hide it, or click the icon or panel to keep it open until you click
elsewhere or press Escape. Right-click the icon to exit. Unused time
counts from when aitasks starts, so most applications show nothing unused in the
first hour. Claude sessions report their own idle time, which is used at once.
Choices are saved in `%LOCALAPPDATA%\aitasks\settings.json`, and errors in
`errors.log` beside it.

Click **RAM** at the bottom to list the running applications you have not chosen,
with all the memory each one holds. They do not count towards the unused total.

To see which Chrome tab each web page process holds, press Shift+Esc in Chrome.
aitasks reads the names from Chrome's Task Manager while it is open, even
minimized, and keeps them until the process ends. A tab may have moved to another
page since, so each name shows when it was read. This works with Chrome in English
or Korean. Incognito tabs are never named.

**Hidden** beside an Excel workbook means the instance has no visible window.
Open the row or point at it to see any matching xllock Explorer session, its
mode and the last known step. A closed workbook can leave Excel running with
other workbooks. Check for unsaved work before closing anything.

Run the tests with `dotnet test`.

## Use from an AI agent

`aitasks --json` prints what the panel shows, for the applications chosen there.
The tray app must be running, because it collects the figures. Build the command
into a folder of your choice and add that folder to `PATH`:

```powershell
dotnet publish src/Aitasks.Command -c Release -o "$HOME\Tools\aitasks"
```

Then copy [skills/aitasks](skills/aitasks/SKILL.md), which explains the figures,
into your agent's skills folder, such as `~/.claude/skills`. The output contains
session names, folders, workbook names and any Chrome tab names, and the agent sends what it reads to
its AI provider.

## Why

Desktop apps such as ChatGPT and Claude keep background sessions running after
you stop using them, and parallel work often means several Excel instances at
once. Together they slow the computer down. Task Manager lists the processes but
does not say which session or workbook each one belongs to, or how long it has
sat unused.

aitasks should answer three questions:

1. Which of my applications are using RAM and CPU right now?
2. Which session, workbook or process inside each application is responsible?
3. Which of them have I stopped using?

## Any application

You decide what is monitored. The app lists what is running, and you tick the
applications you want to follow. Your selection is saved.

ChatGPT, Claude and Excel are the first use cases, not a limit. Every selected
application gets RAM, CPU, process and activity figures. Some can also have an
adapter that adds detail, such as Claude session names or Excel workbook names.
An application without an adapter is still fully monitored.

## Documents

- [PLAN.md](PLAN.md): decisions, first version, future direction, next action
- [docs/design.md](docs/design.md): how the panel looks and behaves
- [skills/aitasks/SKILL.md](skills/aitasks/SKILL.md): what the command's figures mean
- [docs/research.md](docs/research.md): existing tools and what we measured
- [AGENTS.md](AGENTS.md): rules for people and agents changing this repository

## License

Elastic License 2.0. See [LICENSE.md](LICENSE.md).
