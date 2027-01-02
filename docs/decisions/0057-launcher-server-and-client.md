# ADR 0057: ARTO Launcher has a server and a client

Status: accepted, December 2026; the separate program was replaced by [ADR 0066](0066-launcher-inside-arto.md). Owner: the project owner.

## Problem

With the launcher of ADR 0056, several PCs shared a company by all opening one company folder. Every PC then needed full access to the accounts and company records, and two PCs could write the project list at once.

## Decision

One PC in the office, on the local network, is the server. It holds the company (records, accounts, project list, numbering) and manages it. The other PCs are clients. Nothing leaves the office.

- One program, two modes. The suite setup marks a client with `client.mode` beside the launcher (`/CLIENT` for a silent install). Without the mark the launcher holds a company on its own PC, and may serve it.
- The server is the office server ARTO already has (`OfficeServer`): TLS, a fingerprint each PC confirms once, sign-in with company accounts, and an activity log. The launcher adds requests to list, create and edit projects, to get a drawing folder and to manage users. Roles are checked on the server.
- Project files and drawings are not copied. Clients open them through a Windows share of the projects folder, which the administrator makes. The launcher checks that the path leads to that folder, and sends only places relative to it, never where the company is kept. The company folder is not shared.
- A client takes the server's company records into the company ARTO uses on that PC, the same way ARTO's office server connection does, after asking if that PC has records of its own.
- Projects a client creates go in the server's projects folder. A project listed from elsewhere is shown to clients but cannot be opened by them.
- The server can back up the company records and project files (`CompanyBackup`). Drawings are not in that backup.

## Limits

- The server serves only while the launcher is open on it and someone has signed in after it was started. Starting it with Windows is not set up.
- Roles limit what the launcher does. Who can read or change a file on the share is decided by the Windows share's permissions, and ARTO, ARTO Draft and ARTO Sheets on a client do not ask for a role.
- ARTO writes a project over the share directly. The launcher warns when a project is already open in the same app; it does not lock it. ADR 0056's note on changing one drawing from two PCs still holds.
- The same server still answers ARTO's take out and send back. Do not mix that with editing through the share on one project: a file sent back replaces what was saved in between (the server keeps the earlier one in `server-backups`).
- ARTO's own Network sharing and the launcher's server use the same port, so only one of them runs.

ADR 0036 proposed a separate server program and was replaced because two programs were hard to set up. This keeps one program and one setup.
