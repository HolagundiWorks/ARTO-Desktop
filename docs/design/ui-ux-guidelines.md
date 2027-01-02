# UI and UX guidelines

These rules cover every app: ARTO, COBIT, BYLO Calc and the ARTO CAD Kit on Windows, ARTO and COBIT on the phone, and the PC pages the phone serves over the office network. The names are those of the [rebrand](../terminology.md). Rules that only concern the Windows apps are in [Desktop UX](../desktop-ux.md). The decision behind them is [ADR 0047](../decisions/0047-one-light-carbon-design.md).

## The rules in short

1. **Light only.** Every app uses Carbon's White theme. There is no dark theme and no theme setting. Windows contrast themes and the browser's forced colours still win.
2. **One UX.** The same task has the same steps, order, names, icons and results in every app. Only the controls differ.
3. **Native controls.** Windows uses WinUI 3 with Fluent 2 behaviour. The phone keeps its current UI, Material 3. The PC page is plain HTML and CSS.
4. **Carbon colours only.** Every colour is a role from the shared tokens. No Fluent, Material or Windows accent colour shows.
5. **Noto Sans** is the only typeface, in the apps and in the PDFs they write.
6. **Ultra compact.** On Windows buttons, inputs and rows are 24 high and text is 12. On the phone and the PC page buttons are 28 and text is 13. Icons are 16. More work fits on a screen, and dense tables come before cards.
7. **Fast.** Use the platform's own controls. No web views, custom-drawn controls, blurs or shadows on Windows.

## Design tokens

[tokens.json](../../assets/design-tokens/tokens.json) is the one place a colour, size, space or font is decided. Each platform has its copy:

| Platform | File | Kept in step by |
| --- | --- | --- |
| Windows, WinUI 3 | [Carbon.WinUI.xaml](../../src/Esti.UI.Carbon/Carbon.WinUI.xaml), [WorkspaceSpacing.cs](../../src/Esti.UI.Carbon/WorkspaceSpacing.cs), `CarbonDesktop`, both `App.xaml` files | `scripts/Test-DesignTokens.ps1`, in CI |
| PC page | [tokens.css](../../assets/design-tokens/tokens.css), generated | `scripts/Export-DesignTokens.ps1` |
| Phone | [colors.xml](../../assets/design-tokens/android/colors.xml), generated, and `Tokens.java`, `Type.java` and `Md.java` in each app | `tests/DesignTest.java` in each app. Copy the generated file by hand. |

To change a value: edit `tokens.json`, run `scripts/Export-DesignTokens.ps1`, update the Windows files that `scripts/Test-DesignTokens.ps1` names, and tell the phone apps. Never change a platform copy alone.

### Colour

| Role | Value | Use it for |
| --- | --- | --- |
| background | White `#FFFFFF` | The page on the phone and PC page. Tiles and forms on Windows. |
| layer | Gray 10 `#F4F4F4` | What is set apart from the background: a phone panel, the Windows page behind the tiles |
| field | Gray 20 `#E0E0E0` | Phone inputs, table headers, status bands |
| raised | `#D1D1D1` | A pressed or secondary phone control |
| text, text-secondary | Gray 100 `#161616`, Gray 70 `#525252` | Content; labels, hints and captions |
| border, border-strong | Gray 30 `#C6C6C6`, Gray 50 `#8D8D8D` | Dividers and table rules; the edge of an input |
| action, hover, pressed | Blue 60 `#0F62FE`, `#0050E6`, Blue 80 `#002D9C` | The one main action of a page or form |
| link, focus | Blue 60 | Links, section headings on the phone, what is chosen, the focus ring |
| highlight | Blue 20 `#D0E2FF` | Behind a selected item |
| error, error-fill | Red 60 `#DA1E28`, Red 10 `#FFF1F1` | Errors, and commands that delete; the band behind them |
| success, success-text, success-fill | Green 50 `#24A148`, Green 60 `#198038`, Green 10 `#DEFBE6` | Icons; words; the band behind them. Windows uses Green 60 for both. |
| warning, warning-text, warning-fill | Yellow 30 `#F1C21B`, Yellow 60 `#8E6A00`, Yellow 10 `#FCF4D6` | Icons; words; the band behind a notice |
| caution-text | Orange 60 `#BA4E00` | Between a warning and an error, in words |
| info, info-fill | Blue 70 `#0043CE`, Blue 10 `#EDF5FF` | Information icons and words; the band behind them |
| accent, accent-fill | Teal 60 `#007D79`, Teal 20 `#9EF0F0` | The accent of the logo. Never a button. |

- Use a role, never a palette name or a hex value, in app code.
- Colour never carries a meaning alone. Put a word, icon or figure with it.

**Alerts.** What needs attention has one colour and one icon in every window. `Alert` decides which, and `AlertView` draws it as a line of words, a tag in a table or a notice across the page.

| Alert | Use it for | Words | Fill |
| --- | --- | --- | --- |
| Error | Something asked for that was not done, or a date that is today or past | `error` | `error-fill` |
| Warning | It goes ahead but needs a look, or is due within a week | `warning-text` | `warning-fill` |
| Success | Done, saved or approved | `success-text` | `success-fill` |
| Information | Under way, next, or nothing to do | `info` | `info-fill` |

A state that is none of these, such as Draft or To do, has no colour. The contrast of each pair is checked by `Test-DesignTokens.ps1`.
- A page has at most one filled blue button.
- Text needs a contrast of 4.5:1 and icons, input edges and focus rings 3:1. Yellow 30 fails on white, so it is only an icon beside words.
- Charts start with Blue 60, then Teal 60, Orange 60 and Gray 60, and label the values.

### Type

Noto Sans in one scale. The unit is DIP on Windows, sp on the phone and px on the PC page.

| Step | Size | Use |
| --- | --- | --- |
| caption | 11 | Field labels on the phone, hints, units, status text |
| body | 13 | Everything else: inputs, buttons, tables, menus, lists |
| title | 14 | Section titles, and text meant for reading at length |
| headline | 18 | The page title, or the one standout figure of a section |
| display | 24 | A large reading on the phone, such as a result |

- **Windows** is one step smaller: caption 11, body 12, title 13, headline 16.
- **Weight.** Windows and the PC page use Regular for text and SemiBold for titles, table totals and the current item. The phone keeps its light look: 300 for text, 400 for labels and titles, 200 at 24.
- **Figures** are Noto Sans too, right-aligned, with two decimals for quantities, rates and amounts. No monospaced face.
- **Condensed** is only for the BYLO rule tables.
- **Other scripts.** Kannada and Hindi text falls back to Noto Sans Kannada and Noto Sans Devanagari where installed, otherwise to the system's font.
- Sentence case everywhere. No capitals for emphasis, no italics in the interface.

### Space

| Token | Size | Use |
| --- | --- | --- |
| micro | 4 | Icon to its text, rows of a dense list |
| related | 8 | Between buttons, between a label and its input, cell padding left and right |
| group | 12 | Grid gutter, tile padding, the edge of a phone screen |
| section | 16 | Between sections |
| major | 24 | Around the parts of a wide page |

On Windows group is 8, section 12 and major 16.

Use 1 for rules and 2 for the fine padding inside controls. Prefer a divider to a wider gap, and a gap to a box.

### Hierarchy on Windows

- Tabs, heading line and command box keep one place and height on every page; a page never adds a heading of its own. Page actions go in the heading line, form actions above the command box.
- One row of tabs. Put a second set of sections side by side instead.
- One page title (16 SemiBold), then section titles (13 SemiBold), then text (12). Nothing else on a page is bold except a table's heading and totals, and the current item.
- Labels are the secondary text colour, over a field or beside a value. The value is the primary one.
- 8 between parts that belong together and inside a box, 12 between sections. A scrolling list keeps 12 at its right for the scroll bar.
- An icon is 16 in a 24 button, also in the side strips, menus and tables.
- Native styles that fix their own height, such as the check box, are set in `App.xaml`. The workspace smoke test measures a button, a field and a check box.

### Size

| Part | Windows | Phone | PC page |
| --- | --- | --- | --- |
| Icon | 16 | 16 | 16 |
| Button | 24 | 28 | 28 |
| Button inside a table row | 24 | in a 36 row | 28 |
| Input, combo box | 24 | 32 | 28 |
| Table or list row | 24 | 36 | 28 |
| Touch target | not touch-first, 24 at least | 36 | 24 at least |
| Top bar | the native title bar | 40 | 40 |
| Corner | Fluent: 4 for controls, 8 for dialogs. Tables and tiles are square. | 8 | square |

The Windows apps keep the **Command density** setting. Compact (24) is the standard and the default. 24 is the smallest target WCAG 2.2 AA allows, so nothing goes below it. Standard (32) and Comfortable (40) stay for people who need larger targets.

## One UX in every app

### Structure

Company, then project, then the work in it. An app opens on what needs attention, not on a menu. The main places keep this order and these names wherever an app has them: Home or Dashboard, Projects, then the work itself (tasks, schedule, estimates, bills), then tools and reference, then Settings.

| Part | Windows | Phone | PC page |
| --- | --- | --- | --- |
| Main places | Top tabs, with the tab's pages in the side panel | Side panel in ARTO, bottom bar in COBIT | Header tabs |
| App shell | Menu across the top; side panes that float over the workspace and open under the pointer; rounded workspace frame; command box below it in ARTO, including its Draft workspace (Ctrl+K). No buttons that fold the panes | — | — |
| Where am I | Breadcrumb over the page title | Way back and title in the top bar | Breadcrumb |
| Page actions | Top right, main action last, at most three, then More actions | Top bar icons, then More | Beside the title |
| Finish a form | Bottom right: Cancel, then Save | The same order at the foot | The same order at the foot |
| Record actions | In the row or the record's card | In the row's menu | In the row |

### Order of steps

- **Find, open, change, save.** A list leads to a record. Saved details, such as those of the company, a client, a project, a bill or a contract, open read-only in every app, on the phone and on the pages the phone serves to the PC. Edit unlocks them. On Windows it is the first command, and Cancel and Save close the form. On the phone and its PC pages Save or Done locks them again, and so does leaving the page. A new record opens ready to fill in. Measurements, bill items and other entries in a record are work, not details, and stay open until it is finalised.
- **Measuring** is always: item, then specification, then description, Nos, length, breadth, height, deduction, quantity. The columns and keys follow that order in every app.
- **A menu** lists what changes the document first, then what is made from it, such as a PDF, and Delete last.
- **Settings** go: company or contractor, how the app looks and works, backup, use on PC, About last.
- **Deleting** asks once, names the thing and what is lost with it, and puts the safe answer first in focus.

### States

Every page that shows data handles each of these:

| State | What it shows |
| --- | --- |
| Empty | One line on what belongs here and the button that adds it |
| Loading | Nothing for 300 ms, then progress. The rest of the app stays usable where it can. |
| Error | What went wrong, what to do, next to the field or place it concerns. Typed data stays. |
| Read-only | The values as text, and why they can't be changed |
| Not in sync | The time of the last sync, and what waits to be sent |
| Saved | A short status message, never a dialog |

### Words

Use the names in [Terminology](../terminology.md) in all apps. A button starts with a verb and says what happens: "Add bill", not "OK". End it with "…" if it first asks for something. An error says what to do next. Leave out words a control already shows: no "Off" beside a switch.

### Icons

Carbon icons at 16, one meaning each in every app: plus adds, pencil edits, bin deletes, two sheets copy, arrow left goes back. A button with a known icon shows the icon alone, with its name as tooltip and for the screen reader. Keep the words when no icon says it clearly.

## Controls

| Need | Windows (WinUI 3) | Phone (Material 3) | PC page |
| --- | --- | --- | --- |
| Main action | `Button`, accent style | Filled button | `button` in the action colour |
| Other action | Default or outlined `Button` | Text button without a box | Outlined |
| Action in a row | Ghost `Button` | Icon | Ghost |
| Delete | Red text, confirmed | Red text, confirmed | Red text, confirmed |
| Pick one of 2 to 5 | `RadioButtons` | Switch between views | Switch |
| Pick one of many | `ComboBox`, `AutoSuggestBox` when long | List popup | `select` |
| On or off | `ToggleSwitch` for a setting, `CheckBox` in a form | Switch, 32 × 18 | Checkbox |
| Records | `ListView` with `AsTable` | Rows with rules, `Table.java` | `table` |
| Question | `ContentDialog` | Popup | `dialog` |
| Message on the page | `InfoBar` | Notice band | Notice |
| Date | `CalendarDatePicker` | `DateTimePopup` | The browser's date field |

Restyle through colour, size and font resources. Do not replace a native control's template: that is what keeps it fast, accessible and current with Windows. Every control has rest, hover (not on the phone), pressed, focused, disabled and error states.

## Speed

- A tap or click shows a result within 100 ms. Work that takes longer runs off the UI thread and can be cancelled.
- Long lists are virtualised, or paged at 25 rows on Windows.
- Motion is one short fade of 110 ms, and none when the system asks for less motion.
- One theme and three font files load at start. Do not add resource dictionaries, fonts or image backgrounds for decoration.

## Accessibility

- WCAG 2.2 AA is the bar on every platform.
- Everything works by keyboard on Windows and the PC page, in reading order, with a visible focus ring.
- Each control has a name for the screen reader, and messages are announced.
- Windows contrast themes replace the palette through the `HighContrast` dictionary. The PC page answers to `forced-colors` and `prefers-reduced-motion`.
- Layouts hold at 200% display scale and at the largest system text size without cutting words.
- 36 dp touch targets and 11 sp text are smaller than Material advises. That is the cost of the ultra compact layout. Never go below them.

## Exceptions

| Where | What differs | Why |
| --- | --- | --- |
| Drawing takeoff area | Dark model space | CAD layer colours such as yellow and cyan can't be read on white. The rest of the app is light. |
| ARTO CAD Kit | The CAD program's own font | The kit runs inside AutoCAD, BricsCAD or ZWCAD. Its windows are light. |
| Phone keyboard and calculator keys | Taller than 28 | They are typed on. |
| COBIT phone menu | Frosted glass on Android 12 and later | It is part of the current phone UI, which stays. |
| WPF app `Esti.Desktop` | Noto Sans, but its earlier Gray 10 colours, dark header and sizes | It is the parity baseline that WinUI replaces ([ADR 0009](../decisions/0009-winui-desktop.md)). |

Add an exception here before you build it.

## Check before you merge

1. `scripts/Test-DesignTokens.ps1` passes, or `DesignTest` on the phone.
2. The page was opened in the running app, at a narrow and a wide window, with Windows in dark mode (it stays light) and in a contrast theme.
3. The task was done by keyboard alone.
4. Empty, error and read-only states were seen.
5. The names, order and icons match the same task in the other apps.
