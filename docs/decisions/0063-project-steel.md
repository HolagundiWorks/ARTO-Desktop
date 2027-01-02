# 0063 · Project steel cutting and section snapshots

Accepted for ARTO and Draft. Extends [0062](0062-steel-cuts.md) for project orders. The single-mark calculator keeps its existing rules.

Use scheduled lengths and entered joint data. Remove included overlap once, apply each method's allowance and round equal cuts upward to whole mm. The project planner sorts longest first and uses the smallest suitable remainder, opening new stock only when necessary. Keep grades and diameters separate and reject conflicting kg/m. Any unused length at the end is waste. No kerf, scrap credit, inventory carryover or separate lap labour. Costs use purchased kg and installed joint rates. This heuristic makes no guarantee of a global minimum. The planner limits orders to 250,000 cuts per scenario.

Draft stores optional member reinforcement as chunked BBS1 JSON in DXF extended data. The drawing exchange uses BBS1 fields in takeoff inputs for member, mark, grade, diameter, kg/m, count, run, joints, included overlap, lap, signed adjustment, description and optional diagram. Dimensions are mm. Diagram primitives use section-local polygon vertices and circle centres and radii. Legacy mass-only rows still price normally. The planner counts exclusions and requires a grade for every scheduled mark.

Estimate section previews use synced geometry. The steel rate key uses grade and diameter. A bill row captures the mark, description, scheduled count, length, kg/m or mass, and diagram in its existing measurements and notes. Executed quantities require review. Procurement waste never increases a bill automatically. Final bills use their own snapshots. The existing workbook schema is unchanged.

Verification covers mixed marks, grade and diameter boundaries, incompatible inputs, scheduled quantities, two bill templates, DXF round trips, a saved section and a reopened draft bill. The 2BHK scenario is synthetic and cannot authorize fabrication.
