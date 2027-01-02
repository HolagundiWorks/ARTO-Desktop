# ADR 0066: ARTO Launcher is part of ARTO

Status: accepted, January 2027. Owner: the project owner.

## Problem

ARTO Launcher ([ADR 0056](0056-arto-launcher.md), [ADR 0057](0057-launcher-server-and-client.md)) was a second program to
install, start and keep running, with its own project list, sign-in and users beside ARTO's. With Draft inside ARTO
([ADR 0065](0065-integrated-draft.md)) most work never leaves one window.

## Decision

The launcher is removed (`src/Arto.Launcher`). ARTO opens by itself and does what the launcher did.

- **Projects** are made, listed, opened, duplicated and added on ARTO's own pages. A new project is the same folder as
  before, with its drawing database. **Company → Projects** opens a chosen project in ARTO Sheets or ARTO Model.
- ARTO holds the in-use marker for the project it has open and releases it on closing or changing projects. Changing
  projects closes the Draft workspace, its timers and the AI connection, and the next one starts fresh.
- **Server.** ARTO's Network sharing serves the company, now with the shared projects folder that client PCs need. It
  reads the settings the launcher wrote (`launcher-server.json`), so a server stays set up.
- **Client.** The suite setup puts `client.mode` beside ARTO. Such a copy starts at the connection page, keeps the same
  record of the server as the launcher did, and creates and opens the server's projects.
- **ARTO Office** is started from the Company menu, and the dashboard says when filings are due.
- **COBIT** is unchanged.

The suite setup installs ARTO, ARTO Sheets and ARTO Office, and removes an earlier ARTO Launcher and ARTO Draft with
their own uninstallers, which leave company and project data. It asks for a running launcher to be quit first.

## Given up

- The panel by the clock and its daily notification. A server serves only while ARTO is open on it.
- The launcher's `Save` of project details for a project nobody has open, on the server PC: open the project and edit its
  details instead. Client PCs still edit details from the server's list.

## Replaces

The launcher in ADR 0056 and ADR 0057. Their project folder, users, shared drive warning, server protocol and client
rules still apply, with ARTO in the launcher's place.
