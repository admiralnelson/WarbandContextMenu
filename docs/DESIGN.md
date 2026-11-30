# WarbandContextMenu design index

This file used to hold the full design. It is now split so each document has one job:

| Document | Contents |
|---|---|
| [`RESEARCH.md`](RESEARCH.md) | Decompiled-code research on context menus in text boxes and on the campaign map, with `file:line` citations, plus open questions marked **(unverified)**. |
| [`PLAN.md`](PLAN.md) | The design: goal, architecture, component map, decisions, config, gating matrix, test strategy, phases, risks. |
| [`WORKITEMS.md`](WORKITEMS.md) | The backlog: epics, item IDs, acceptance criteria, files, dependencies, risks. |
| [`TESTING.md`](TESTING.md) | The two test layers and how to run them. |

Status (2026-11-30): the scaffold is cloned and building (0 warnings), and the 12 offline tests pass. The **text-box
menu is implemented** (Cut / Copy / Paste / Select all / Clear) but not yet verified in game; the map menu is planned
in `WORKITEMS.md` (Epics B–C).
