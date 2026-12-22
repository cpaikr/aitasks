# aitasks

A Windows monitor for the RAM and CPU used by the applications you choose. You
view it in a window, and AI agents read the same data through a command.

**Status:** planning. There is no code yet.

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
- [docs/research.md](docs/research.md): existing tools and what we measured
- [AGENTS.md](AGENTS.md): rules for people and agents changing this repository

## License

Elastic License 2.0. See [LICENSE.md](LICENSE.md).
