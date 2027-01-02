# ADR 0067: Estimation and Drafting modes, and standard names

Status: accepted, January 2027. Owner: the project owner.

The modes are named **QS** and **Draft** since [ADR 0069](0069-project-parameters.md), which also gives both one menu bar.

## Problem

With Draft and the launcher inside ARTO ([ADR 0065](0065-integrated-draft.md), [ADR 0066](0066-launcher-inside-arto.md)),
one window held two sets of controls with no clear order, and a person measuring could change the drawing by accident.
The two halves also used different words for the same thing, and some layer and schedule names were ARTO's own where a
standard name exists.

## Decision

**Order.** The bottom bar says where you are, at the same place in both modes: the mode, the company and the project.
The top of the window is left to the menus.

**Modes.** Both work on the one open drawing.

- **Estimation** has the project's pages. Its Measure page shows the drawing with Distance, Area, Count and Takeoff. The
  drawing engine itself refuses the rest (`Session.MeasureOnly`): commands, grips, scripts and the AI connection alike.
- **Drafting** has the whole window and everything that edits.
- Changing mode saves the drawing and does not interrupt an active edit.

**One pane.** The Estimation menus use the drawing's `AutoPane`: icons always shown, names over the page on demand.

**Names.** Words follow the Indian Standards and CPWD practice, and layers the AIA CAD Layer Guidelines pattern. The
[terminology](../terminology.md) lists them with their sources.

**Work already done is kept.**

- A drawing written by ARTO with the earlier layer names is converted as it opens, with its blocks, saved layer states and
  layer settings. A drawing from another program is never renamed; `LAYMAP` offers that.
- Codes of library symbols and command names are unchanged. Only the names shown have changed.
- Rates mapped to an item that said "shuttering" apply to the same item under "formwork".

## Consequences

- The separate ArtoDef-MCP program, ARTO Sheets and older copies of ARTO still write the earlier layer names. ARTO
  converts their drawings. They do not recognise the new names as built-in layers until they take this change.
- The COBIT pages that both apps share have the new names. COBIT has no modes, as it has no drawing workspace.
