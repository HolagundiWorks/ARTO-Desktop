# Drafting in ARTO

Draft is the mode of ARTO that draws and edits. QS shows the same drawing with its measuring tools only.

## Reinforcement sections

On a rectangular beam, column or footing outline, or a slab, set **Section mark**, cover and **Bar layers** in Properties. Complete each layer with a unique mark, grade, face, diameter, count and approved cut length in mm. Enter shape, spacing and joint allowances as applicable. Entering **Count** selects a fixed count. A positive **Spacing** calculates count from clear span, diameter and cover, rounded up to intervals plus one. **Scheduled** displays the computed count, cut and mass. **Cut basis** uses the approved length by default. Width, depth and run deduct cover at both ends. A defined zone supplies its own run length. Link uses the rectangular centreline perimeter. Enter the signed cut adjustment for the approved hooks, bends and allowances when using a derived basis.

For beams assign top hangers, main bottom steel, extra top or bottom bars and stirrups to separate layers. Zone start and length locate each set along the run. Set a column run for longitudinal ties and select Perimeter for an even distribution around four sides. Use separate storey members for changes between floors. Slabs support main, distribution, support and extra bars. Top Y and Bottom Y show the transverse layer. Footings support parallel-to-L and parallel-to-B bars, starters and R/F A through D. For stairs select the grade in the stair properties.

Choose the footing family. Enter base thickness and upper width for a raised profile. Sloped uses tapering sides and Stepped uses the step count. Upper offset shifts the head and support array. Enter support count, width, height and centres for single or repeated supports. Pile cap places them below the section. PCC thickness and projection add a bedding outline. Rectangular families share these controls. An explicit custom outline overrides the generated boundary. A custom section outline accepts ordered x,y pairs in millimetres separated by spaces, relative to the lower left. For a 1600 by 450 section a stepped outline could read `0,0 1600,0 1600,250 1100,250 1100,450 500,450 500,250 0,250`. Family names label the detail. Supply the actual outline and approved bar data.

Run **Structure → Reinforcement section** (`BARSECTION` or `BSEC`), pick the member and place the schematic. Edit the source member or select its linked section in Properties. All linked placements, the Bars schedule and its placed tables refresh. The same edits are available in scripts, for example `BARSET #133 L1_Count 10` with the local object number. Use `SCHEDULE Bars Place` to place the current BBS. Unmodified older sections can be recognized by their original geometry and unique member label. Replace modified or ambiguous legacy sketches explicitly. The sketch uses the section envelope and schematic layers. It does not verify bar clearance, anchorage, joint suitability or fit inside a custom outline. Save and sync to review the same diagram in ARTO. Keep section marks unique within a level for stable references.

## Start

Open the project in ARTO, then choose **Draft** at the bottom left. **QS** goes back to the project's pages, and **Quantities → Priced bill of quantities** opens the quantity review.

QS accepts only the commands that read or measure the drawing: zoom, level and view settings, `DIST`, `AREA` and `TAKEOFF`. Anything else says to switch to Draft.

## Command line

- Space or Enter runs a command and accepts a value. Enter on an empty line repeats the last command. Esc cancels.
- Points are `x,y`, `@dx,dy` or `@length<angle`. You can also point with the mouse and type a distance.
- F8 turns ortho on and off. F3 turns object snap on and off. The wheel zooms and the middle button pans.
- **View → Zoom All**, `Z A` or `ZA` fits the visible drawing and any trace on the current floor and discipline. `Z E` fits the drawing alone. The bottom status bar shows the zoom percentage. A fitted view is 100%. Panning keeps the same percentage.
- `OSNAP` (or **Snap settings…** by the Snap button) opens the object snap window. `-OSNAP` types the modes instead:
  END, MID, CEN, QUA, INT, INS, PER (perpendicular) and NEA (nearest), such as
  `-OSNAP end,mid,per`. The choice is kept for next time.
- `HELP` lists every command.

| Work | Commands and short forms |
| --- | --- |
| Building | TAB, RUN, FINDWALLS `FW`, WALLWAND `WW`, DOOR `DR`, WINDOW `WIN`, GRID `GR`, COLUMN `COL`, BEAM `BM`, LINTEL `LT`, TRACE, LEVEL `LVL`, LEVELMARK `LM`, STAIR `ST`, LIFT `LF`, ESCALATOR `ESC`, BALUSTRADE `BAL`, STAIREDIT `SE`, LINEWALLS `LW`, OPENINGEDIT `OE`, LIBRARY `LIB` |
| Number and wire | AUTONUMBER `NUM`, NUMBERCOPY, ELECTRICAL `ELEC`, AREATABLE `AT` |
| Draw | LINE `L`, PLINE `PL`, RECTANG `REC`, CIRCLE `C`, ARC `A`, ELLIPSE `EL`, TEXT `T`, MTEXT `MT`, HATCH `H` |
| Change | ERASE `E`, MOVE `M`, COPY `CO`, ROTATE `RO`, SCALE `SC`, MIRROR `MI`, OFFSET `O`, TRIM `TR`, EXTEND `EX`, FILLET `F`, CHAMFER `CHA`, STRETCH `S`, ARRAY `AR`, JOIN `J`, EXPLODE `X`, MATCHPROP `MA` |
| Blocks | BLOCK `B`, INSERT `I` |
| Notes | LEADER `LE`, TEXTALIGN `TA`, TEXTSPREAD `TS`, TEXTFIT `TF` |
| Measure | DIMLINEAR `DLI`, DIMALIGNED `DAL`, DIMRADIUS `DRA`, DIMDIAMETER `DDI`, DIMANGULAR `DAN`, ROOM `RM`, FINISH `FIN`, DIST `DI`, AREA `AA`, ROOMTAG `RT`, ROOMDIM `RDIM`, TAKEOFF `TO` |
| Layers | LAYER `LA`, LAYERSET, LAYERSTATE `LAS`, LAYMAP, FINDWALLS `FW`, -LAYER, LTSCALE, LWDISPLAY `LWT`, LAYISO, LAYUNISO, LAYOFF, LAYON, CHLAYER |
| Other | UNITS `UN`, TEXTSIZE, U, REDO, ZOOM `Z`, PLOT, TITLEBLOCK `TB`, DRAWING `DRG`, SHEETS, SAVE, IMPORT, CALIBRATE `CAL`, RECOVER, AGENT `AI`, ATTACH, DETACH |

## Importing a plan and finding its walls

1. IMPORT accepts DXF drawings. Check the drawing units and overall dimensions.
2. If the file has layers, each is listed with a standard layer beside it, chosen by its name where that is plain. Change
   any that are wrong, or leave them as sketch. What is matched goes to its layer and is taken for what the layer says.
3. `CALIBRATE` (`CAL`) starts by itself: pick the two ends of a length you know and type its real length. Enter keeps the
   size. Do this before anything else, since walls are told by their thickness.
4. `FINDWALLS` (`FW`) looks for walls, then doors, then windows. It lights up each kind and asks before changing it: walls
   become walls or only go to A-WALL, and doors and windows become components or only go to A-DOOR and A-GLAZ.
5. `WALLWAND` (`WW`) is for a few walls: pick one face line, and the walls of that thickness joined to it are taken.

### Magic Wand

Choose **Edit → Magic Wand**, or type `MW` or `WAND`. The dropdown at the top of the drawing starts on **Wall**. Choose a type and click an item to select it. Click it again to remove it from the selection. Switch types to pick walls, columns and other items together. **Select all** adds the chosen type on visible, unlocked layers in the current view. **Done** or Enter keeps the selection for the next command. Esc cancels.

For a wall drawn as two face lines, pick one face to select the connected run. For columns, use the column layers or choose **Rectangle** for an unclassified outline. **Object** lets you pick any visible, unlocked object. The wand selects existing geometry without changing the drawing.

**What is a wall.** Two parallel lines as far apart as a wall is thick. The main wall is 230 mm in a metric drawing and 9"
in an imperial one; each is used as it is, never converted from the other. **Thickness** changes it. Thinner and thicker
sizes count only where they join a main wall. Evenly repeated lines, such as treads and hatching, are left out. A window is
lines inside a gap or band of wall, and a door an arc hinged on a wall with its leaf.

**What is missed.** Sliding doors and plain gaps without an arc, unless their layer or block name says what they are;
curved walls; and a plan that is all inside one block, until it is exploded. Look at what is lit up before you accept it.

IMPORT can also bring a file in as one block. What is not matched to a layer comes in on the Concept tab, each object
remembering the layer it was on. `TOLEVEL` (`PLACE`) then
moves a chosen part onto a floor: pick the objects and a base point that is the same on every floor, name the level,
and give where the base point goes (0,0 by default). Layers go to the standard set; it asks about names it cannot place.

## Side panes and bottom bar

- The left **Building** and **Structure** icons follow the menus. Find Staircase under Building > Circulation, Footing under Structure > Foundations, and Column, Beam, Lintel and Slab under Structure > Framing. Furniture and Vehicles have separate right pane icons.
- The left pane shows the **properties** of what is selected, alongside the project tree and drawing tools. A column or other
  rectangle has its sides and angle, a beam its length and width, a wall its length and thickness, and a block its width,
  depth and angle. Type a value and press Enter. A wall's length can change only when one end is free; where both meet
  other walls, use STRETCH. A door or window keeps its width, which is cut into the wall.
- `BEAM` draws a beam in plan, as a rectangle of its width between two points, on S-BEAM.
- **Doors** and **Windows** in the left pane are building components, not blocks: press a kind, then a width, and pick the
  wall. The width becomes a type of the project. **Project types** lists the project's types, with the usual column, beam and
  slab sizes. Sizes are shown in the project's units.
- The right pane has **Layers**, with eye and padlock toggles; the current layer is in bold blue. Then the blocks in a
  section for each trade. Vehicles are with the furniture, and door and window elevations with the elevation blocks.
- Blocks are shown as previews; press one to place it. Landscape holds trees, conifers and palms, shrubs and hedges, and
  groundcover.
- The bottom bar has **Run**, Ortho, Snap and its points, line weights and the drawing units.
- Each pane has a strip with its sections' icons stacked on it. The sections work as tabs, one open at a time. The pane
  opens over the drawing while the pointer is on it, or from an icon at that section, and collapses by itself. `LAYER`
  opens the layers. Selecting an object opens its properties, which stay until the selection is cleared.

## Discipline tabs and level tabs

- The tabs beside the menu show one discipline: All layers, Working drawing, Electrical, Plumbing, Structural or Site plan. A tab hides
  the other layers from view and from plots; the drawing keeps them. It also picks the layer to draw on. `TAB` does the same
  from the command line.
- The **Structural** tab shows walls, columns, beams, lintels and the grid. `BEAM` draws beams; `LINTEL` puts a lintel over
  each door and window picked (or `ALL`), as thick as the wall and bearing 150 mm on each side, on layer S-LNTL.
- **Trace**, in the bottom bar, turns on and off showing another floor, another discipline, or both, faded under what you are drawing. Choose
  which with a right-click on the drawing; the first time, the button takes the floor below. It can be snapped to but not
  changed. `LEVEL Trace` and `TRACE` do the same. While a command runs, a right-click is Enter.
- Under a discipline tab the right pane offers only that discipline's blocks and layers: Working drawing has
  furniture, interior, sanitary, people and elevation blocks; Electrical has electrical and air conditioning;
  Plumbing has plumbing; Site plan has landscape and vehicles; Structural has none, since the frame is drawn.
- The Layers tab of the right pane sets the current layer and each layer's visibility and lock. **Edit layers…** opens all
  their properties: name, colour, line type and weight, and adds or deletes layers.
- The command bar and its history float, half clear, over the foot of the drawing. `F2` opens more history.
- `XLINE` (`XL`) draws construction lines through a point, horizontal, vertical or at an angle. They can be snapped to
  and offset, and do not count towards the drawing's extents.
- **Size text** (`SIZING`, `SZ`) asks for the two ends of the drawing and Compact, Cozy or Regular, and resizes all
  text, dimensions and symbols to read at 1.8, 2.5 or 3.5 mm when that area is printed on A3.
- **Annotation** (left pane, or `ANNOTATE`, `AN`) places view and elevation marks, section callouts and section lines,
  level and spot marks, north points, room tags, drawing titles, slope, step and fall arrows, break lines, door and
  window tags, detail and enlargement marks, notes, access arrows and roof slopes. Each is one block, sized from the
  text height. A click places a symbol with its usual text; select it and change the text in Properties.
  In a script, give each text in quotes: `ANNOTATE Room 5000,2000 "Kitchen" "12 m²"`.
- The bottom tabs include **Centre lines**, the floors, and the sections and elevations. Each has its own drawing space.
- **Edit levels** lists floors only. Choose **Elevation** or **Floor-to-floor height** to select the editable column. The other column updates as you type. The lowest floor sets the datum. Height entry uses the rise from the floor below, in the current drafting unit.
- Create section and elevation tabs using `SECTION` and `ELEVATION` on the plan. The line of each floor carries its signed elevation, and the space between consecutive levels shows the floor-to-floor height. Centre lines have their own tab.
- Each section and elevation shows the floor lines, names and signed elevations in metres on A-ANNO-LEVL. Changing the levels updates the marks and regenerates views made from a view line.
- **Centre lines** or `LEVEL Centre` opens the foundation plan. Use `LINE` on S-GRID-CNTR for axes. Use `FOOTING` (`FTG`) to enter the width along X and length along Y, then pick one or more centres. Enter finishes the command. Footing outlines are on S-FNDN. The plan is separate from the floor schedule and building model.

## Project details and title plate

- File, Project details, or `PROJECT`, opens a window with the project, client and site, the
  drawing's title, number, revision, stage and signatures, and your firm's name, address, contacts and registration, with
  Previous and Next between the project, the drawing and the firm. Details already entered open read only; Edit changes them.
- The project, client and company details and the logo come from ARTO and are read only here. **Change project details…** goes to them; the company and its logo are in **ARTO Office → Company**.
- The drawing's own details are saved in the drawing.
- Without a designed title block, a drawing that has any of them plots with a frame and a title plate down the right. Otherwise it has one title
  line at the foot.
- In a script or from an agent, `PROJECT client.name Asha Rao` sets one field and `PROJECT ?` lists them.

## Dynamic blocks

Use BSTATE to switch existing saved states. DXF imports preserve ordinary geometry.


## Walls, doors and windows

- There is no tool that draws walls. Draw the two faces with `LINE`, `RECTANG` or `OFFSET`, and doors and windows as lines
  if you like, then press **Run** in the bottom bar (`RUN`). It lights up the walls, then the doors, then the windows it
  found, and its answers are buttons in the same place. With objects selected, it takes only those. Draw on and run again:
  new walls join the ones already made, which are left alone. It asks for a thickness only when it finds no 230 mm or 9"
  wall. `WALLWAND` makes walls of single lines, `FINDWALLS` of imports.
- Quantities follow at once: the wall area by type less its doors and windows, and the number of each door and window.
  Where the wall was drawn with a gap for a door or window, the made wall runs through it, so the wall over the door is
  counted and only the opening is taken off.
  `RUN` writes them in the command history and `TAKEOFF List` shows them again. A drawing in sync with ARTO sends them there.
  Walls that were only put on a layer are lines, and are not counted. `WALL` stays for scripts and the AI agent only.
- `DOOR` and `WINDOW` need two parallel lines on one layer, 50 to 600 mm apart, however they were drawn. Pick the middle of
  the opening. A door also asks for the side it opens to; it hinges on the jamb nearer that pick.
- Erasing a door or window closes a made wall again. In a wall that is still lines it does not: use `U`, or draw the faces.
- `GRID` takes bay widths as `3000,4500` or `3x4000`, along X and then Y. `COLUMN Grid` puts a column at every crossing of
  the lines on the grid layer; the usual size is 230 x 450 mm.
- `GRID Columns` draws the grid through the columns you select. Columns a little out of line share a grid line. Numbers run
  along X and letters along Y. A new grid replaces the old one. `GRID Add` and `GRID Remove` change one line, and the
  marks run on in order.
- `COLUMN Round` draws a round column.
- `LINEWALLS` makes a wall along each line selected, the line being the middle of the wall.
- `OPENINGEDIT` gives several doors and windows one type, height or sill, or slides them along their walls.
- `Size` in `DOOR` and `WINDOW` asks for a kind and a width, and makes the project type if there is none.
- A wall that ends on another wall, or crosses it, opens the faces where they meet.

## Stairs

`STAIR` opens a form with a picture of the staircase: straight, dog-leg, L-shaped or U-shaped, with a landing or winders,
and the sizes, handrail and bars. The height is the one to **the next level**, or 3000 mm in a drawing without levels. The
greatest riser is 175 mm and the tread 250 mm until you change them. Then pick the corner of the first step and the way it
climbs. Draft draws the plan and opens a section tab such as `ST1-Section` alongside the floor tabs. The plan stays active.
In a split drawing set, the stair detail stays with its plan on a separate tab. Scripts can still give a third point to place the section manually.
`-STAIR` takes the options at the command bar.

- **Fit to area** takes two opposite corners of a clear rectangular space. Choose **Outline** to pick an existing closed
  rectangle, including a rotated one. Pick near the starting corner. Draft tries the two directions and keeps the selected
  flight width, tread depth, maximum riser and minimum landing depth. With Straight selected, it tries a dog-leg and then
  an L-shaped stair if a straight flight is too long. A selected turning layout keeps its type and turn direction.
- Leave **Risers in the first flight** at zero to let Draft split the flights. For winders, zero per quarter turn lets
  Fit choose up to three so the going at the middle of the flight is at least the requested tread. An undersized area
  leaves the plan untouched. Use `-STAIR Fit 0,0 3250,2000` or `-STAIR Dogleg WInders Yes Fit Outline` and pick the rectangle.
- **Riser numbering** controls the plan and section labels. **Plan break mark** shows the cut across the first flight. The stair section shows the landing elevation against the building datum.
- Choose **Waist slab** or **Folded**, set the flight slab thickness and check the landing and floor slab thickness from Standards.
  The folded slab follows each tread and riser. Its thickness must be less than both the riser and the going.
- Choose **Balusters**, **Glass**, **Horizontal**, **Solid** or **None**. Set the height and choose left, right or both sides
  looking uphill. Select the stair in the plan or section to change these settings in Properties.
- `-STAIR Dogleg WInders Yes Construction Folded WAist 120 RType Glass RAiling 1000 RAilSides Left 0,0 1,0`
  draws a folded dog-leg with winders and a left-hand glass railing. A building section through the stair projects the treads
  at their floor elevations. The separate stair detail opens out the turns on winding and L-shaped stairs.

- `STAIREDIT` changes the sizes later. The plan and the section are drawn again where they stand.
- The waist is measured square to the slope, from the inner corners of the steps. The CAD Kit's section measured it from the
  nosings, so its slab came out thinner than its quantities said.
- `SCHEDULE Stairs` gives the concrete, formwork and finish, and `SCHEDULE Bars` the main and distribution bars. The bars
  are a first count, with 40 diameters of anchorage; the structural engineer decides them.
- `LIFT`, `ESCALATOR` and `BALUSTRADE` work the same way: a form, a place, and `STAIREDIT` for changes.

Riser, tread and flight length outside the usual limits for homes are pointed out and never refused. Check the result
against the building rules that apply.

## Numbering

`AUTONUMBER` (`NUM`) numbers what you select, in rows from the top left, in columns, or in the order picked. Set what goes
before and after the number, the first number, the step and the digits: `C-01`, `C-02`. Writing is renumbered in place, doors
and windows get their own numbers, and anything else gets a mark, which numbering it again replaces. With nothing selected,
each click places the next number. `NUMBERCOPY` makes copies whose numbers go up.

## Electrical points

1. Place symbols from the library and join them with lines or polylines on `E-LITE` or `E-POWR`. A wire is joined to what it
   touches, within 100 mm. A symbol from another drawing is told apart by its name; `ELECTRICAL Kind` says what it is.
2. `ELECTRICAL` numbers them: `LP-01`, `FP-01`, `SB-01`. Those with a number keep it. `ELECTRICAL All` starts again.
3. `ELECTRICAL Check` lists and selects what no wire joins to a switchboard.
4. `SCHEDULE` has Boards, Points, Load, Circuits, Cables and Switches. `ELECTRICAL Set` changes the watts of a kind, the most on
   a circuit, volts, phases, diversity, breaker margin and cable allowance.

Breakers and cable sizes are a first estimate. They leave out voltage drop, grouping and heat, so an electrical engineer
must check them.

## Symbol library

Symbols of one kind make one dynamic block: chairs, sofas, beds, tables, doors, windows, WCs, basins and so on. In the side
pane such a kind is one picture with its count; press it to pick the one to place. The placed block can be changed to
another of its kind with Visibility in Properties, or `BSTATE`. People and elevation blocks, for sections and elevations,
have sections of their own.

`LIBRARY` places the furniture, plumbing, electrical, air conditioning and interior symbols that come with ARTO Draft, by
name (`LIBRARY FURN-DoubleBed`) or from the Library menu. The point is the middle of the symbol; **Rotate** turns it.
`LIBRARY ?` lists them. See [ATTRIBUTION.md](ATTRIBUTION.md).

## Levels

Levels are the floors of one drawing, sharing its layers and origin. Only the current level is shown and edited.

- `LEVEL New Ground 0` makes the first level and puts what is drawn so far on it; the column grid stays on every level.
- `LEVEL Set`, `LEVEL Copy` (the current level's objects to another), `LEVEL Trace` (another level faded underneath, to snap
  to), `LEVEL ?`. A level with objects on it is not deleted.
- A project declares its levels in **Building and levels**, in QS. In its drawings `LEVEL New`, `Height`, `Elevation` and
  `Delete` of a floor are refused with that page's name; `FLOORS` opens it. Sections and elevations follow its heights.
- `LEVELMARK` writes a level in metres at a point.
- `LEVEL Height First 3300` sets the height from the floor below First in millimetre drawings. Higher floors move by the same change.
- The takeoff counts all levels. A plot shows the current level.
- The levels are kept in the DXF, but other CAD programs show all floors on top of each other.

## Hatch

Type `HATCH`, choose a pattern and spacing, then pick a point inside a region. Lines that only meet or cross are enough to
make a region. Shapes standing inside it stay empty, so a pick between the two faces of a wall hatches the wall. Choose
**Select** to hatch closed objects instead.

Cut walls are hatched by their wall type's material and columns as concrete, at real sizes (brick and concrete 75 mm,
block 100 mm, stone 150 mm apart), and follow the walls as they change. `MATHATCH Off` turns this off; a hatch drawn by
hand over a wall or column takes its place. SECTION hatches walls by material, and floors, roof, columns and beams as
concrete.

`TRACEWALLS` (`TW`) makes walls of picked face lines: two parallel lines 60 to 450 mm apart become one wall, pieces run
on across junctions, and door and window gaps stay. TOLEVEL does this for the wall lines it places.

## Notes and legends

`NOTES`, or the Notes tab, opens the drawing's notes: a title and text each. A row beginning `[BLOCK]` shows that symbol
before its words. `LEGEND` makes a legend of the electrical, plumbing or air conditioning symbols placed, `NOTE` writes
one from the command line, and `TONOTE` moves writing and symbols drawn beside a plan into a note. Notes are kept with the
drawing and are not plotted.

## Takeoff

Type `TAKEOFF`, choose Length, Area or Count, name the item and select the objects. `SYNC` shares them with ARTO,
which keeps them in an estimate.

## Files and plotting

- While a drawing has unsaved changes, a copy is kept every 30 seconds. After a crash, `RECOVER` opens it.
- Each save keeps the earlier version in a `<name>.backups` folder beside the drawing: the newest five, none older than 90
  days except the newest. Use **Version history** to inspect a saved version.
- Open the project in **ARTO**. **Import** brings a DXF into the current drawing. **Save** writes the project's DXF. Duplicate the project from **Company → Projects**.
- `LAYMAP` puts the layers of a drawing from elsewhere onto ARTO Draft's standard set. It lists its suggestions and moves
  nothing until you answer Yes; `LAYMAP Map` moves one layer by hand. The name an object came from is kept in the DXF.
  `LAYMAP ?` lists the standard layers.
- A new drawing has the standard layers of every discipline, and `PURGE` leaves them. `LAYERSET` adds those a drawing lacks and
  puts their colour, line type and weight back, for all or one discipline.
- `LAYERSTATE` saves which layers are shown and locked and how they look, under a name, and brings that back.
- `PERMIT` saves a copy of the drawing on building permit (`BP-`) layers for scrutiny programs. The drawing itself is not
  changed. The names are the CAD Kit's; check them against what the authority asks for.
- Layers can be CONTINUOUS, DASHED, HIDDEN, CENTER, PHANTOM or DOT: `-LAYER Ltype name type`. `LTSCALE` makes the dashes
  longer or shorter.
- Give a layer a line weight with `-LAYER LWeight name 0.5`; without one, walls and columns plot heavy and the rest thin.
  `LWDISPLAY` shows weights on screen. The colour button in the layer panel also sets line type and weight.
- The canvas is white. Every colour number is shown, and plotted in colour, in a shade with at least 4.5:1 contrast against
  white (WCAG 2 AA), so yellow looks dark gold and colour 7 is black. The DXF keeps the number, so another program shows
  its own shade. A locked layer is dimmed to no less than 3:1, and a traced level is deliberately faint.
- **Plot** (`PLOT`, Ctrl+P) makes a PDF. Pick two corners round what is to be plotted, or press Enter for the whole
  drawing; only the picked area prints. The paper turns upright or lies on its long side, whichever draws the area larger
  beside the title block. `Paper`, `Block`, `Scale` and `Colour` set the rest and are remembered with the drawing. The
  usual scale is `Auto`, the largest standard scale that fits; `Fit` fills the sheet. Print the PDF to get paper.
- `TITLEBLOCK` (Project > Drawings > Title block designer) designs the block: a strip at the right or along the foot, or free boxes,
  holding the firm's logo and details, the project and drawing particulars, a north point and your own words and shapes.
  A block is saved to your library and, for a saved drawing, to `titleblocks.json` in its folder. **Use for plots** makes
  it the drawing's block.

## AI

Start a line with `/` to give it to the AI. A sentence that does not begin with a command goes to it too, as does
anything typed after Tab on an empty line. Undo with `U`.

`AGENT` (View > AI agent) turns it on and chooses the AI: Claude, Codex (ChatGPT) or Gemini. The one you choose must be
installed and signed in; the window says whether it was found. Its online service receives your request, what you attach
and what it reads from your drawing.

Give the AI a brief, a room list, a sketch or a photo to work from:

- Press the paperclip beside the command line, or type `ATTACH`, and pick the files.
- Paste files or a copied picture with Ctrl+V, or drop files on the drawing.

Text (`txt`, `md`, `csv`, `tsv`, `json`, `xml`, `log`) and images (`png`, `jpg`, `webp`, `bmp`, `gif`) can be attached, 10 at most, each
up to 25 MB. Images are made smaller for the AI. The names stay above the command line for your next requests until you press one to
remove it, or type `DETACH` to remove all. Attachments are not saved with the drawing.

Other AI apps can draw too: see [Drawing with an AI](mcp.md).
The first ARTO window with Draft open is the one it works on.

## Door and window codes

Each door and window is given a code and a number when it is placed. The code (`D1`, `W1`) is shared by all of one
size and design. The number (`GF-D03`) is its own, counted by floor. Both are under **Properties** and are kept in the
DXF. Changing the code there changes it for all of that design. `RENUMBER` (`RN`) closes gaps.

## North

The arrow at the top right of the drawing shows north. Drag it to turn it, or press it to type the angle or pick two
points; `NORTH` does the same from the command bar. The angle is in degrees clockwise from the top of the sheet. Once
set, the title plate shows the same arrow, and North symbols point that way unless you pick another direction.

## Picking, selecting and rectangles

The pointer is a crosshair with a pick box, the box alone while a command asks for objects, and the crosshair alone
while it asks for a point. To select by a box, drag, or click two corners on empty space. Left to right takes what is
inside; right to left (dashed) also takes what it crosses.

At RECTANG's second corner, `3000,2000` is a length and width from the first corner and `#3000,2000` a place on the
drawing. `D` asks for the length and width, `A` for the area and one side, then a click picks the side it goes to. `R`
turns the rectangle. Scripts give places, as before.

## Cut, copy and paste

**Edit** has Cut (`Ctrl+X`), Copy (`Ctrl+C`), Paste (`Ctrl+V`), Paste to original coordinates, Erase and Select all
(`Ctrl+A`). The commands are `CUTCLIP`, `COPYCLIP`, `PASTECLIP` and `PASTEORIG`. Paste puts the lower left corner of
what was copied at the point picked, and works between ARTO windows.

## Direct editing and aids

- The object under the pointer is highlighted. Selected objects have blue grips: drag one, or click it and click its new
  place. Snaps and typed coordinates work.
- Polar tracking (`F10`) holds the pointer to 45 degree steps. Object snap tracking (`F11`) lines it up with the last
  two snap points passed over.
- While a point is asked for, its length and angle are shown at the pointer. Type a length, press `Tab`, type the angle.
- Double-click text, a leader, a dimension or an annotation symbol to change its words, or use `TEXTEDIT` (`ED`). In a
  dimension, `<>` stands for the measured size.

## More drafting commands

`POLYGON`, `SPLINE` (a smooth curve kept as a fine polyline), `DONUT`, `REVCLOUD`, `BREAK`, `LENGTHEN`, `ALIGN`,
`PEDIT`, `DIVIDE` (marks across the object), `GROUP` and `UNGROUP`, `QSELECT`, `FIND` (and replace), `PURGE`, `VERSION` `VER` (version history), `OVERKILL` `OV`, `WIPEOUT` `WO`,
`DIMCONTINUE`, `DIMBASELINE`, `DIMSTYLE` (tick, arrow or dot ends and text height, for all dimensions), and `BEDIT`
with `BCLOSE` to change a block's own objects.

## Walls and rooms

- A wall is one object with a type. Its walling and thickness are changed in Properties, and `WALLTYPE` changes or adds
  types of your own and updates the walls that use them.

  | Material (code) | Millimetres | Inches |
  | --- | --- | --- |
  | Brick (BR) | 115, 230, 345 | 4½, 9, 13½ |
  | Clay brick (CB) | 90, 190 | 3½, 7½ |
  | Stone (ST) | 230, 300, 380, 450 | 9, 12, 15, 18 |
  | AAC block (AA) | 75, 100, 150, 200, 230 | 3, 4, 6, 8, 9 |
  | Clay block (CL) | 100, 150, 200 | 4, 6, 8 |
  | Cement block (CM) | 100, 150, 200 | 4, 6, 8 |
  | RCC (RC) | 100, 125, 150, 200, 230 | 4, 5, 6, 8, 9 |

  A wall is drawn at its material's thickness, without plaster. In imperial projects a wall type's own sizes are rounded
  to the quarter inch.
- Plaster is a treatment on the faces: `PLASTER` on walls, or the wall's properties. None, Single (12 mm, ½"), Double (20 mm, ¾") or Mixed (double one face, single the other). It is not
  drawn; the takeoff counts its area face by face.
- Where walls meet, of the same or different thickness, they are merged: faces and hatches run into one another and a
  corner between two separate walls is filled. The thicker wall runs through and the thinner is measured to its face.
  `WALLJOIN Off` draws and counts each wall by itself.
- A column is kept whole where it stands in a wall: the wall's faces, hatch and quantity stop at it. In sections a beam
  stops at a column, and a wall and slab are trimmed to the beams and columns through them. The wall quantity also leaves
  out the depth of a beam that covers the wall's whole width from above.
- Wall joins and door and window gaps are worked out from the walls and openings, so moving a door closes the old gap
  and opens a new one. Moving, copying or erasing a wall takes its doors and windows with it. Drag its grips to reshape it.
- Walls of two face lines, as imported plans have them, still work, and a wall drawn against them is drawn the same way.
- `ROOM` (`RM`): pick inside walls, or draw it: `Rectangle` and two corners, `Polyline` and each corner (Enter closes it), or
  `Object` and a closed polyline that is already drawn. It shows the name, number (GF-R01), length × breadth and area, and
  keeps the name, size and outline as one object, in the file too. `Rectangle` and `Polyline` also draw the outline.
  - Picked inside made walls, a room is bounded by walls and columns, so furniture in it does not reduce its area. To divide
    an open space, put the dividing line on `A-WALL`, or draw each room with `Polyline`.
  - The area is always that of the outline itself. Curves of a picked polyline are taken as short straight pieces.
  - A room that is not a rectangle shows averages, marked `Avg`. With four sides it is the average of each opposite pair.
    With any other shape it is the area divided by the greatest breadth, and by the greatest length, measured along the
    longest side. Average length × average breadth is therefore not the area of such a room.
  - Finishes, ceiling height, and whether the size and outline show are in Properties. Rooms from before this keep their look.
- `FINISH` (`FIN`): point at a surface, choose its finish from the list (or type your own), then the surface, then where the
  text goes. The leader shows the finish and its quantity, and both follow the drawing.
  - In a room: `Floor` and `Ceiling` give the area, `Wall` the perimeter × ceiling height less the doors and windows in it,
    `Skirting` the perimeter less the doors. Floor, wall and ceiling finishes are the room's own, as in its Properties.
  - On a wall: one face, less its openings, or its `Length`. On a closed shape: `Area`, `Length` around it, or `Wall`.
    On a line (choose `Object` to pick it): `Length`, or `Wall`. The wall height is in the leader's Properties.
  - The list has the project's specifications, what the drawing already uses, then the usual finishes.
  - A surface has one finish of each kind: giving another replaces it. Openings are only taken off where the walls are wall
    objects, not loose lines.
  - `SCHEDULE FinishQuantities` lists every surface with totals, and `TAKEOFF List` and the sync with ARTO have the totals.


## Column, beam and slab sizes

| | Metric (mm) | Imperial |
| --- | --- | --- |
| Columns | 230×230, 230×300, 230×450, 300×300, 300×450, 300×600, 450×450, 450×600, 600×600 | 9"×9", 9"×12", 9"×18", 12"×12", 12"×18", 12"×24", 18"×18", 18"×24", 24"×24" |
| Beams | 230×300, 230×380, 230×450, 230×600, 300×450, 300×600, 300×750 | 9"×12", 9"×15", 9"×18", 9"×24", 12"×18", 12"×24", 12"×30" |
| Slabs | 100, 125, 150, 175, 200 | 4", 5", 6", 7", 8" |

An inch size is the trade size beside the metric one, 12" for 300 mm, and not a conversion of it. Blocks follow the same
rule: one drawn to 12" is placed at 300 mm in a metric project, and the other way round.

The sizes are common practice in India; no code lists them. The codes give limits, shown when the pointer is on a size:

- IS 13920:2016, 7.1.1: a column in a frame that resists earthquakes is at least 300 mm on its shorter side. The 230 mm
  columns are under it.
- IS 13920:2016, 6.1: a beam is at least 200 mm wide, and its width at least 0.3 of its depth.
- IS 456:2000, figure 1: a slab of 95, 110, 125, 150 or 170 mm gives 1, 1.5, 2, 3 or 4 hours of fire resistance.

These limits were taken from published summaries and not from the codes themselves. The structural engineer decides the
sizes.

## Slabs, roofs, kitchens and site

`SLAB` (`Thickness` changes how thick it is), `FLOOROPENING`, `SHAFT`, `DUCT`, `ROOF` (with slope and drain arrow), `PARAPET`, `RAMP` (length from rise and
slope), `RAILING`, `COUNTER`, `CABINET` (a run of base, wall or tall units by width), `PARKING` (numbered bays),
`COMPOUNDWALL`, `GATE`, `PLOTLINE` and `BUILTUP` (outlines for the area statement; `BUILTUP Exempt` outlines what is left out of
the FSI). `AREATABLE` numbers closed shapes and lists their areas. `LINEGRID` draws a plain grid of lines.

## Tags, specifications and schedules

- `TAG`: pick a component, then where the text goes. The words come from the component (number, code, size,
  specification, or a room's finishes) and follow it; `?` means it has been erased.
- `SPEC` sets one code's description; `SPECLIST` and `STANDARDS` open the project's **Standard sizes and types** page. The list travels in the project file.
- `SCHEDULE` (Quantities menu): openings, finishes, furniture and fixtures, kitchen units, walls, specifications and
  the area statement, columns, a structure summary, stairs, bars, levels, layers and the electrical ones, listed or placed on
  the drawing. A placed table does not change by itself: `SCHEDULE Update` counts them all again. **Export** saves one as an
  Excel or CSV file, and `SCHEDULE Export` puts all of them in one Excel workbook. The area statement gives carpet and plinth area
  areas, coverage, FSI and setbacks from the `BUILTUP` and `PLOTLINE` outlines.

## A project as separate drawings

A project opened from its folder for the first time is kept as separate files, named from the project:

| File | Holds |
| --- | --- |
| `Name-Architecture-Ground.dxf` | One floor's walls, openings, rooms, columns, furniture and notes. |
| `Name-Electrical-Ground.dxf` (and Plumbing, Structural, Concept) | That discipline's work on the floor, over the floor's architecture plan. |
| `Name-Site.dxf` | The site plan. |
| `Name-Section-1.dxf`, `Name-Elevation-1.dxf` | One section or elevation. |

- A discipline tab, a floor tab or `LEVEL Set` opens that file; it is made when first asked for. The file being left
  is saved. `DRAWING` opens one by discipline and floor, and `DRAWING List` shows them all.
- `LEVEL New` makes the floor's file, and `LEVEL Copy` copies this floor's objects into another floor's file.
- The architecture plan lies underneath the other disciplines as a reference, and is read again when their file opens.
- `SECTION` and `ELEVATION` use the two ends of the line to make a file. It is drawn again when an architecture or
  structural plan is saved: what is on A-SECT, A-ELEV and A-ANNO-LEVL is replaced, and what you added on other layers stays.
- `DRAWING Split` (File menu) turns a single drawing into these files and moves it into `Before split`. In ARTO the
  single drawing's quantities are emptied and each file sends its own, so rates entered against the old items do not
  carry over. Sections and elevations drawn before the split are not redrawn.
- Legends, and dimensions or notes on the `A-ANNO` layers, go to the architecture file.
- An agent cannot move between the files; open the one it is to work on.

## Sections, elevations and references

- `SECTION` and `ELEVATION` generate the view after the second point. Draw a section line across the plan, looking to the left of the line as drawn. Draw an elevation line outside the building, parallel to the face. Draft looks towards the nearest facing wall. The result opens in a section or elevation tab, or its own file in a drawing set.
- The view uses the floor elevations, wall and opening sizes, slab thickness and the depths of beams cut by the section. For single drawings, use the command again after plan geometry changes. Scripts can also supply a direction and placement point for a view on the plan.
- `XREF` (File > Attach drawing underneath) lays another DXF under this one, grey and locked, at its own coordinates.
  `XREF Reload` reads it again and `XREF Detach` removes it.

## Live sync with ARTO

Draft takes the open project's drawing folder. It opens the architectural plan or creates the first
plan from the project's shared floors. The project's single `.artodb` database is authoritative even if a copied DXF carries
an old link. `SHEETS` opens the project in ARTO Sheets.

Walls, doors, windows, fixtures and room floor areas reach ARTO without being marked. Each wall type gives one line, the
area of one face less its openings, using the type's height, or lintel plus beam for a wall with no type. These are face
areas in one estimate across all floors; volumes are not worked out. For a running length, such as a damp proof course,
mark the walls with `TAKEOFF Length`.

`SYNC` refreshes the active project's link. Project details, levels, heights, wall and component types and specifications
go both ways. The drawing's `TAKEOFF` items go into an estimate in ARTO.

## Metric and imperial

Choose once in Project details (or `PROJECT project.system imperial`); it is fixed after that, and once anything is
drawn. Imperial projects use true inch sizes (a 9" wall, a 3'x7' door) and write sizes in feet and inches. The unit
selector at the bottom (or `UNITS`) sets what a typed number means: with `ft` chosen, `2` is two feet. It never changes
what is already drawn.

`AUTODIM` (`ADIM`) adds dimension chains outside the walls of the current floor: openings, walls, then overall.
`AUTODIM Rooms`, `Walls`, `Grid` and `Columns` dimension those instead, and `AUTODIM Clear` takes its dimensions out. Run again,
it draws its own afresh.

## Project navigation and quantities

Building → Circulation → Staircase opens the stair designer. Views → Project tree (`PROJECTTREE`) groups floors, sections, elevations, stair details, foundations and schedules. Filter by branch or drawing name and press Enter on a view to open it. Project → Floor levels (`FLOORS`) edits floor heights.

Quantities → List takeoff reads the measurements from the active drawing. Bill of quantities (`SCHEDULE BOQ`) includes measured items, frame concrete and formwork, and preliminary stair reinforcement. The bill can be placed or exported like other schedules. For a linked project, Draft also sends net slab concrete, slab soffit area and reinforcement mass by stair mark to the drawing takeoff in ARTO. Slab openings and shafts are deducted on the slab’s level. Reinforcement is summed before rounding. Use the Bars schedule for individual bar lengths and counts. Pricing is handled in ARTO. For split projects, each bill covers the currently open drawing.


## Extract tagged slab bays and bars

Open Draft and choose **Quantities → Extract slab bays and bars** or enter **PANELTAKEOFF**. Choose the beam face layer. Supply millimetres even for inch drawings. For example, Fe500/20,P1/150/10/150/200 gives grade and cover, then tag, thickness, diameter and X and Y pitches. Append comma-separated tag groups as needed.

Draft infers rectangular bays from horizontal and vertical LINE faces around TEXT or MTEXT tags. Review each area before accepting. Interrupted lines, offsets, skew bays and unmarked openings can invalidate the inferred rectangle. Review native slab properties and TAKEOFF List. Only straight bottom mats are inferred. Enter approved extra bars, anchorage, bends and opening deductions separately.

Save offers a separate copy under Draft working when unsupported DXF objects are skipped. ARTO reopens it under the same drawing identity. Keep the original intact. Reopen after concurrent changes. ARTO shows pending quantities under Priced bill of quantities. Freeze specifications and review SOR rates there before pricing.
