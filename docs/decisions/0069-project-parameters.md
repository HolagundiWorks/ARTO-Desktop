# ADR 0069: Project parameters declared in QS

Status: accepted, January 2027. Owner: the project owner. Builds on [ADR 0068](0068-one-place-for-each-detail.md).

## Problem

Floor levels could be edited on the project's page and in the drawing. Once the project had levels its own won, so a level
changed in a drawing was accepted and then undone at the next sync. Sections were drawn again only when a plan was saved,
so they kept the old heights. Standard sizes, types and specifications could be edited only in the drawing, although the
estimate depends on them.

## Decision

| Parameter | Declared on, in QS |
| --- | --- |
| Floor levels, lintel height, slab thickness | Building and levels |
| Sill height, beam depth, component types, specification codes | Standard sizes and types |
| Project, client, site, units | Project details |

- **Draft leads there.** Its windows and commands for these open the page, after saving the drawing.
- **Levels have one writer.** `SharedSync(file, projectLevels: true)` takes the project's levels whole and publishes none
  once the project has any. A project with no levels still takes those of an existing drawing. `LEVEL` commands that
  change a floor are refused in a project's drawing. Drawings outside a project, and ArtoDef, keep them.
- **Nothing drawn is lost.** A level removed in the project stays in a drawing that has objects on it, in that drawing
  only. The page refuses to rename or remove a floor that has files, and refuses levels a drawing could not take.
- **Names** are written in drawings as one word of up to 24 characters (`BuildingLevel.DrawingName`).
- **Sections and elevations** are drawn again when levels arrive, including the one that is open.
- **Sizes, types and specifications** still merge both ways, so that `STANDARDS`, `SPEC` and the AI agent keep working.
- **The modes are named QS and Draft**, and share one menu bar, bottom bar and set of tabs.

## Consequences

- To add a floor while drawing, one goes to QS and back. The drawing is saved on the way.
- A section file that is not open is rewritten when the levels change. A file that is locked or damaged is left alone and named.
