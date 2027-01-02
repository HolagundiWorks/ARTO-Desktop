# ADR 0070: One workflow, one place for each page, one set of alerts

Status: accepted, January 2027. Owner: the project owner. Builds on [ADR 0067](0067-modes-and-nomenclature.md) and
[ADR 0068](0068-one-place-for-each-detail.md).

## Problem

The project dashboard listed the same pages twice, once as steps and once in cards of figures. The steps left out the
drawings, and nothing asked whether drawings had been issued for construction before bills were raised. Transmittals were
under Bills and the title block designer under File, apart from the drawings they serve. Company and project pages shared
names. Messages and states were coloured in some windows only, each in its own way.

## Decision

- `ProjectWorkflow` is the one list of steps, and the dashboard shows it once. Each step has a phase, which is the name of
  the menu that holds its page.
- The office's workflow gains two steps. **Drawings** is optional, as an estimate can be measured from drawings made
  elsewhere. **Drawings for construction** is done when a transmittal with that purpose has been sent. It becomes optional
  once a bill is final, as that work was built from drawings issued some other way. COBIT's workflow has neither: the
  builder receives drawings.
- **Quantities** holds all measuring, in QS and in the drawing. **Project → Drawings** holds the drawing files, versions,
  title block, drawing tree and transmittals.
- `Alert` in `Esti.Application` decides what is an error, a warning, a success or information. `AlertView` in
  `Esti.UI.Carbon` draws it, in ARTO, COBIT and ARTO Office. Each has an icon, and the fills are design tokens.

## Consequences

- No stored data changes. The steps are worked out from what is saved.
- A project that is already being billed is not held back by the new step.
- Two measuring windows remain. **Measure** works on the project's drawings, and **Drawing takeoff** on a DXF from
  elsewhere for one item of an estimate. They stand together at the top of Quantities.
