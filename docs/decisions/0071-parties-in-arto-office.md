# ADR 0071: The company and its parties are kept in ARTO Office

Status: accepted, January 2027. Owner: the project owner. Changes [ADR 0068](0068-one-place-for-each-detail.md), which let
both programs edit the same records.

## Decision

- **ARTO Office** adds and changes the company, its logo and engineers, and its clients, contractors and other third
  parties. **ARTO** keeps the project's details and chooses from those lists. It has no form for a party.
- All third parties are in the company directory (`office.json`), each with its type. ARTO Office moves the consultants,
  vendors and others that it kept in `office.db` when it opens. Bank and TAN stay in `office.db`.
- A project names its client, its contractor and any number of `ThirdParties`, with a copy of each for its reports.
  `OfficeDirectory.WithParties` makes the copies when a project is made, saved or opened for editing. A client takes its
  new name. A contractor keeps the name its agreements and bills are under, with new details.
- A party of an older project that is not listed stays on the project as it was typed.
- What a contractor charges is a rate: **Reference → Contractor rates** in ARTO.
- **COBIT** has no ARTO Office beside it and keeps its own company profile and clients.

## Consequences

- Only a manager or administrator can add a party where sign-in is used, as ARTO Office asks for one.
- On a client PC the lists come from the server, and are changed on the server PC.
- An earlier ARTO that saves the company directory or a project would drop the other third parties. The suite setup
  updates both programs together.
