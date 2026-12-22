# Product

<!-- impeccable:product-schema 1 -->

Product context for design work. [PLAN.md](PLAN.md) owns decisions and scope, and
wins where the two differ.

## Platform

web

<!-- The design tooling has no Windows desktop value. The product is a native
Windows app, not a web page; see Stack. -->

## Stack

C#/.NET with WPF: a tray app that opens a small panel. See the
[design](docs/design.md).

## Users

The owner, on one Windows PC, running many Claude sessions, ChatGPT and several
Excel instances in parallel. They open the panel when the computer feels slow.
AI agents are the second audience and read the same data through a command.

## Product Purpose

Show which sessions, workbooks and processes hold memory while unused, so the
user knows what to close themselves. Success is finding the right thing to close
without working through Task Manager.

## Positioning

User-selected applications, named Claude sessions and separate Excel instances
in one place, with how long each has gone unused.

## Operating Context

Opened from the tray during other work, often when RAM is short. One Claude
application can have more than 100 processes and a dozen sessions beneath it.

## Capabilities and Constraints

- Monitoring only. The panel offers no way to close anything.
- Two memory figures: "in RAM" and "committed".
- Programs started by an application are counted but shown separately.
- What cannot be measured is shown as unknown, never estimated.
- Unused does not mean safe to close, and the panel must not imply it does.
- The interface is available in English and Korean. It follows the Windows
  language, with a setting to change it.
- Session, folder and workbook names can identify clients. Mockups, tests and
  documents use invented names.

## Evidence on Hand

Real measurements from one PC are in
[docs/research.md](docs/research.md#windows-check). There are no brand assets.

## Product Principles

1. Lead with what is held but unused, not with what is merely large.
2. Name things the way the user knows them: session and workbook before process.
3. An honest unknown is better than a plausible number.
4. The monitor must itself stay light.
