# ADR 0058: Amounts from the shown quantity

Status: accepted

## Context

Estimates showed quantities to two decimals but multiplied the unrounded quantity by the rate. 12.54 m² at 1,400 was charged as 17,562.58, which a reader cannot reproduce.

## Decision

The billing quantity is rounded before it is multiplied by the rate: two decimals, three for tonnes, a half away from zero. Estimates, tenders, tender comparisons and RA bills share the rule in `MoneyRounding`. Measured values and unit conversions keep full precision until then, and material requirements are not rounded.

## Consequences

- Draft estimates and RA bills still open are priced by this rule the next time they are calculated, so amounts can move by small sums.
- Approved estimate revisions store their priced lines and do not change. A tender comparison made again from an older revision uses the new rule.
