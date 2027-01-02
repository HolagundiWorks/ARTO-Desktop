# 0065 · One ARTO project window for drafting and estimating

Accepted by the project owner through the request to combine ARTO and Draft. Supersedes the separate Draft launch in ADR 0056.

Launcher opens a workbook in the ARTO WinUI process. The project window creates one Draft workspace on first use and keeps it alive across switches. A separate executable would duplicate the window lifecycle and allow a second project choice. Sheets, Model and Office remain companions. The WPF entry point stays unchanged.

The integrated sources come from ARTO-Draft at 06cdb03. The editor now uses the ARTO window, resources and close guard. Only DXF drawing input is available. The local MCP bridge uses Esti.WinUI.exe --mcp. The licensed symbols retain their [attribution](../draft/ATTRIBUTION.md). Existing workbook, drawing, backup, sync and bar formats stay in place.

Draft writes the current drawing on return to estimating and publishes through the existing project database. Pricing still requires frozen specifications. Verify Launcher open, Draft, Ctrl+S, return to estimating, BOQ review and reopening in a single ARTO process. Keep the original project and source DXF when upgrading.
