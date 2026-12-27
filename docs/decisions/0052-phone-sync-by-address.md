# ADR 0052: Sync with the contractor's phone by its address

Status: accepted, December 2026. Owner: the project owner. Replaces the connection of [ADR 0051](0051-contractor-phone-bills.md) for the phone apps made from COBIT. ADR 0045 still holds for ARTO on the phone.

## Problem

The phone app already serves a page to a PC's browser at an address and a six-digit code. Syncing with COBIT on the desktop used another way: company accounts, a server on the PC, an open firewall port and a sign-in on the phone. The owner asked for one way: the address used for the browser.

## Decision

COBIT on the desktop connects to the phone's address. The desktop asks and the phone answers.

- **File, Phone** takes the address and, the first time, the code. The person compares the certificate's fingerprint once. The phone then gives the desktop a random 256-bit key.
- At each later connection the phone proves the key for the certificate it is using. The desktop sends the key only after that. The phone's address and certificate can change without a new code.
- One sync has three requests. `begin` returns what is new on the phone. `take` gives the phone the desktop's projects, clients, agreements and answers, and returns the bills to send. `answer` gives the phone the state of those bills. A sync that breaks off can be repeated.
- Projects and clients go both ways. A project of the same name and client is the same project; otherwise a new one is made. The desktop decides the details of a shared project. For clients, only empty details are filled in.
- Something deleted on one side stays deleted there and is kept on the other.
- Agreements and bills follow ADR 0051. The contractor's own agreements now come to the phone by themselves.
- Estimates, rate lists, material lists and agreements made on the phone stay there.
- The desktop asks every 30 seconds whether the phone has something to send, and syncs then or every five minutes.

## Consequences

- The PC needs no open port, no firewall rule and no company accounts.
- The phone's page must be on. Automatic syncs do not keep it on after its two hours without use.
- A phone syncs with one company. Connecting it to another removes what the phone noted about the first, not its projects or bills.
- The sign-in on the phone and its stored password are removed.

## Verification

`PhoneLinkTests` covers the desktop's side. The roadmap's evidence table records the run of the desktop's code against the code of both phone apps.
