namespace Arto.Cad;

internal sealed record ElementTool(string Icon, string Title, string Command, string Keys = "");
internal sealed record ElementGroup(string Title, ElementTool[] Tools)
{
    public static readonly ElementGroup[] Building =
    [
        new("Walls",
        [
            new("wall", "Walls from joined wall lines", "WALLWAND"),
            new("wall", "Find walls in the drawing", "FINDWALLS"),
            new("wall", "Walls from centre lines", "LINEWALLS"),
        ]),
        new("Doors and windows",
        [
            new("door", "Door", "DOOR"),
            new("window", "Window", "WINDOW"),
            new("edit", "Edit doors and windows", "OPENINGEDIT"),
        ]),
        new("Rooms and finishes",
        [
            new("floorplan", "Room", "ROOM"),
            new("tiles", "Floor, wall or ceiling finish", "FINISH"),
            new("interior", "Kitchen counter", "COUNTER"),
            new("furniture", "Cabinet", "CABINET"),
        ]),
        new("Stairs, lifts and ramps",
        [
            new("stair", "Staircase…", "STAIR", "ST"),
            new("stair", "Lift…", "LIFT"),
            new("stair", "Escalator…", "ESCALATOR"),
            new("stair", "Balustrade…", "BALUSTRADE"),
            new("stair", "Ramp", "RAMP"),
            new("levels", "Railing", "RAILING"),
            new("edit", "Edit stair, lift or ramp", "STAIREDIT"),
        ]),
        new("Roof and parapet",
        [
            new("building", "Roof", "ROOF"),
            new("building", "Parapet", "PARAPET"),
        ]),
        new("Site",
        [
            new("map", "Plot boundary", "PLOTLINE"),
            new("map", "Plinth area outline", "BUILTUP"),
            new("map", "Parking bay", "PARKING"),
            new("map", "Compound wall", "COMPOUNDWALL"),
            new("map", "Gate", "GATE"),
        ]),
    ];

    public static readonly ElementGroup[] Structure =
    [
        new("Grid lines",
        [
            new("grid", "Grid from columns", "GRID Columns"),
            new("grid", "Add grid line", "GRID Add"),
            new("grid", "Remove grid line", "GRID Remove"),
            new("grid", "Reference grid", "LINEGRID"),
        ]),
        new("Foundations",
        [
            new("grid", "Centre-line plan", "LEVEL Centre"),
            new("concrete", "Footing", "FOOTING"),
        ]),
        new("Columns, beams and slabs",
        [
            new("column", "Column", "COLUMN"),
            new("beam", "Beam", "BEAM"),
            new("lintel", "Lintel", "LINTEL"),
            new("layers", "Slab", "SLAB"),
        ]),
        new("Openings in slabs",
        [
            new("floorplan", "Floor opening", "FLOOROPENING"),
            new("floorplan", "Service shaft", "SHAFT"),
        ]),
        new("Reinforcement",
        [
            new("tools", "Reinforcement detail", "BARSECTION"),
        ]),
    ];
}
