# ADR 0056: Projects are made and opened in ARTO Launcher

Status: accepted, December 2026; the separate program was replaced by [ADR 0066](0066-launcher-inside-arto.md). Owner: the project owner.

## Problem

ARTO keeps a project as one `.esti` workbook. ARTO Draft and ARTO Sheets work on a folder of drawings with a `.artodb` database. Each app chose its own project, and the two sides talked only after someone linked them by hand, so in practice they often did not.

## Decision

A separate small app, ARTO Launcher (`src/Arto.Launcher`), creates and manages the company's projects and opens them in the other apps.

- A new project is a folder holding the workbook and fixed subfolders, with its drawing database in `Drawings`, already linked (ADR 0053 and 0054 schemas are unchanged).
- The launcher passes each app its project on the command line: the `.esti` file to ARTO, the folder to ARTO Draft and ARTO Sheets.
- It reads and writes the company where ARTO keeps it, with the same list, numbering and sign-in. A viewer cannot create or edit.
- A project made earlier gets a drawing folder the first time a drawing app opens it. A workbook that already has a database keeps it. A folder of drawings with a database and no workbook can be taken in, which makes the workbook beside it.
- When the launcher is installed, ARTO and ARTO Sheets opened by themselves start the launcher instead, and their project lists and new-project commands are replaced by it.
- ARTO Draft still opens by itself, because it also opens loose drawings and serves the MCP bridge. A drawing beside a database joins it without the `SYNC` command.
- COBIT, and ARTO without the launcher, are unchanged.

## Shared drives

- A company folder on a shared drive is how several PCs work on the same projects. This changes the earlier rule that a company folder is for one PC at a time.
- Drawing databases use SQLite's rollback journal, because write-ahead logging does not work across PCs. Existing ones are converted when next opened through the launcher.
- A linked database that is not at its stored path is looked for in the project's own folder, since each PC may reach the share by a different path.
- The launcher holds a marker file while an app it started has a project open, and warns the next person. It is a warning, not a lock on the files.
- Changes to the company's project list are made one PC at a time.

## Users

The launcher manages the company's accounts, the same ones ARTO's Administration uses, stored only in the company folder. ARTO Model and visualisation are kept apart from the launcher, as work of a separate department.

## Not covered

A PC that works only on projects served by another PC in the office has none of its own to list in the launcher, and ARTO no longer offers its project pages once the launcher is installed. 

## ARTO Model (2026-12-29)

The owner's decision: the project is the same in all three apps. The launcher now opens ARTO Model too, passing the
drawing folder after `--`. ARTO Model builds the model from the building file ARTO Draft writes there and keeps it in the
project's `Visualisation` folder. This replaces the sentences above that keep ARTO Model apart from the launcher.

## A panel by the taskbar (2026-12-29)

The owner's decision: the launcher is a mini app, not a full window. It sits as an icon by the clock and opens a small
panel over the taskbar with the project search, the list and one button for each app. It goes away when something else
is chosen, after it opens an app, or with Escape, and keeps running until Quit is chosen. Users, the server and
connecting to a server still take a full window. Starting it again shows the one already running.

## Later

[ADR 0065](0065-integrated-draft.md) (2027-01-02) put Draft inside ARTO's project window. Draft no longer has its own program, launcher button or installer; what follows about it is history.

The owner now requires project selection and duplication in Launcher. Launcher passes `--project` and the workbook to
ARTO or the drawing folder to Draft and Sheets. Model retains its `--` folder argument. Starting the desktop project apps
without this handoff redirects to Launcher. Draft imports external drawings into the selected project and saves its DXF.
Duplicate creates an independent workbook, project number, drawing database and copies of the DXF files. Local and office
server projects use the same duplication path. These rules supersede the earlier standalone project selection exceptions.

ARTO Sheets was taken out of the suite on 2026-12-28 and put back on 2026-12-29: besides sheets of drawings, it now places
the pictures ARTO Model writes of the model ([user manual](../user/manual.md)). The setup and the launcher carry it.
