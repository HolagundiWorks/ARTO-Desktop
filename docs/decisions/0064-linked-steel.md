# 0064 · Live section and draft bill updates

Accepted for Draft and ARTO. Extends [0063](0063-project-steel.md).

Draft persists a member key, layer keys and grouped section placements in DXF. The optional final BBS1 field carries the member and layer keys. Existing rows without keys remain readable. The first transition uses a unique drawing, member and mark match. A fixed count remains fixed until positive spacing is entered. Spacing uses the ceiling of clear centre span divided by spacing plus one. Derived lengths use explicit geometry and adjustment inputs. These are quantity calculations and schematic previews. The designer supplies the actual reinforcement and connection requirements.

During project sync, update the drawing draft and qualifying steel bill rows in the same workbook transaction. Keep row identity and the agreed item. Increment the affected draft version. Preserve partial counts and flag mismatched or removed marks, conflicting manual dimensions, changed grades and diameters for review before certification. Final bills are excluded. No independent remeasurement of final work or procurement wastage enters a bill.

An active editor with unsaved changes defers sync. In the cutting plan retain prices, method, stock size and overrides for unchanged marks. Recalculate changed marks from Draft. New SOR keys still require review. The existing measurement notes carry link and diagram data without adding a workbook table.

Verification covers the Launcher 2BHK drawing, DXF round trip, placed BBS, saved draft amounts and final bill isolation. Engineering review of dimensions, bar placement, anchorage, bends, laps, zones and construction suitability stays with the project team.
