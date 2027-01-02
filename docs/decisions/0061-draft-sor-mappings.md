# ADR 0061 · Project mappings for the Draft priced BOQ

Accepted. ARTO stores reviewed drawing type keys and frozen specification source IDs in the project profile. Schema 13 uses the existing workbook upgrade backup. Earlier clients reject newer schemas to protect these choices.

Quantities come from the linked drawing estimates saved in the workbook. Mapping identity includes the input template and applicable component definition. Changes to count or geometry reuse the mapping. A changed definition or source unit needs review. Floor area rows share a floor-area mapping. Stair concrete, shuttering and reinforcement are three distinct types.

The priced BOQ groups measurements by frozen specification before applying the billing unit and rounding policy in ADR 0058. The page rebuilds this report from saved inputs when opened. A missing mapping blocks priced export.
