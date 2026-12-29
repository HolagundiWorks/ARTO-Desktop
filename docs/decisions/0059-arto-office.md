# ADR 0059: ARTO Office runs the firm

Status: accepted, December 2026. Owner: the project owner.

## Problem

The firm needs one place for its staff, its letters and emails, its accounts, its company details and its contracts with
third parties. The other apps work on projects.

## Decision

A separate app, ARTO Office (`src/Arto.Office`), built in phases:

1. Company details, third parties, contracts and the register of what was received and sent. **Built.**
2. Books: double entry ledgers, vouchers, GST and TDS, trial balance, profit and loss and balance sheet.
3. Staff records, leave and attendance.
4. Payroll: salary structures, pay slips and statutory deductions.

- Records are in `Office` inside the company folder, in their own database. That folder is not the projects folder, which
  is what is shared with client PCs, so phase 1 is used on the office PC.
- When the company has users, only a manager or an administrator opens ARTO Office.
- Register and contract numbers run by year (`IN-2027-0001`, `OUT-`, `CT-`) and are never reused. Letters and contracts
  are not deleted; they are closed or cancelled.
- Attached files are copied into the Office folder.
- Statutory rates are settings the firm's accountant confirms. None is written into the program.

Full books reverse, for this app only, the earlier rule that ARTO tracks no taxes or payments. ARTO's running bills and
COBIT stay as they were.

## Limits

The database is not encrypted: anyone who can open the company folder can read it. Keep that folder off the network share.
