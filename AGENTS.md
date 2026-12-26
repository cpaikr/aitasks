# AGENTS.md

Read [README.md](README.md) for the purpose and [PLAN.md](PLAN.md) for current
decisions and the next action.

## Product rules

- Any application can be monitored. Keep application-specific code inside
  adapters. Core monitoring must work without one, and a failing adapter must
  not hide an application's basic figures.
- The window and the agent command must report the same data. The one exception
  is the list of applications the user has not chosen, which only the window shows.
- Show what cannot be measured as unknown. Do not estimate it.
- Do not add the ability to close processes without the owner's decision.

## Privacy

Session names, folder paths, workbook names and tab names can identify clients. Keep them
on the local machine and out of commits, test data, issues and requests to
outside services. Use invented names in tests. Never read the `.key` files in
`~/.claude/sessions`.

## Checks

Run `dotnet test` at the repository root on Windows with the .NET 10 SDK.
[CI](.github/workflows/ci.yml) restores dependencies first, then runs
`dotnet test aitasks.slnx --configuration Release --no-restore`. The tests
use local Windows processes, a local pipe and synthetic adapter data.
Keep live tray, Claude and Excel checks separate and report which you ran.

## Documentation

- `PLAN.md` holds decisions, open questions and the next action. Move an item
  from Proposed to Decided only when the owner confirms it.
- `docs/research.md` holds dated findings. State the platform each came from.
- Keep `README.md` limited to purpose, status and use.
