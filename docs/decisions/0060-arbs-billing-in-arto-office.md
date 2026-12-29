# ADR 0060: ArBS becomes ARTO Office's billing

Status: accepted, 2026-12-29.

## Context

The firm's architect's billing app, ArBS, was written separately: bills under each GST status, receipts, accounts,
GST and TDS, salaries and its own letters and appointments. It covers most of what ARTO Office's later phases
(books, staff, payroll) were to add.

## Decision

- ArBS 0.7.1 (commit 14a9254 of HolagundiWorks/ArBS) moves here: `src/Arto.Billing.Core`, `src/Arto.Billing` and
  `tests/Arto.Billing.Tests`. Later billing changes are made only here.
- Its screens stay as they are, in WPF. ARTO Office opens them in a window of their own; they are not rebuilt in
  WinUI. The code keeps its `ArBS` namespaces, so that it can still be compared with the original.
- The suite setup installs it in a `Billing` folder inside ARTO Office, so that the two runtimes do not mix.
- The books are the company's `Office\Billing` folder. One program holds them at a time, on this PC or another,
  because the file is rewritten whole.
- The list of companies and "Switch company" are gone: ARTO decides the company. New books take the company
  details from ARTO Office once.
- ArBS's password lock, backups, reminders and printed bills are unchanged.

## Consequences

- Office and billing each keep their own list of clients, letters and company details.
- Billing looks a little different from the rest of ARTO Office.
- Starting billing at Windows sign-in does not pass through ARTO Office's sign-in; its own password lock covers it.
