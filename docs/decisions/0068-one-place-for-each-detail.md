# ADR 0068: One place for each shared detail

Status: accepted, January 2027; changed by [ADR 0071](0071-parties-in-arto-office.md), which makes ARTO Office the only
editor of the company and its parties. Owner: the project owner.

## Problem

The company's details were typed in four places: ARTO's Company profile, ARTO Office, Drafting's firm step (kept per PC,
so another company's drawing could take the wrong firm) and billing. Clients were in three, and the project and client
again in the drawing. Each copy could differ, and a name typed in a drawing flowed back over the project's.

## Decision

| Detail | Kept in |
| --- | --- |
| Company, clients, contractors | the company directory, `office.json` |
| Other third parties; bank and TAN | ARTO Office's database |
| Project, client on it, site | the project file |
| Drawing title, number, revision, signatures | the drawing |
| Bills and the details they were raised with | the billing books |

- **ARTO Office** reads and writes the directory. On a client PC those records are the server's, so it refuses changes.
- **Projects** carry a copy of the company for their reports. `OfficeDirectory.WithCompany` is the only code that makes it,
  when a project is made, saved or opened for editing. Frozen estimate revisions and issued bills are not touched.
- **Drawings** show the project, client and company read only, with the logo from the project. In the shared database
  ARTO's `project/` rows win; a drawing's values are taken only when nothing was shared before.
- **Billing** keeps its own practice and clients, because bills already raised depend on them. Opening it fills empty
  fields and adds missing clients, matched by name. It is skipped while the books are locked or open elsewhere.

## Moving earlier entries

ARTO Office moves its company, clients and contractors into the directory when it opens. The directory's values win and
gaps are filled. The earlier rows stay in `office.db` under another kind, so nothing typed is lost. A row the directory
would refuse, such as one with an invalid GSTIN, stays listed until it is corrected.

Drafting no longer reads the firm details kept on each PC. An earlier logo there is used until the company has one.

## Consequences

- A client added in ARTO Office now reaches client PCs and phones, as ARTO's clients do. Bank and TAN do not.
- Renaming a client in ARTO does not rename them in billing or in contracts already entered.
- ARTO Sheets reads the same `project/` rows and needs no change.
