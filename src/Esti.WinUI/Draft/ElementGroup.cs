namespace Arto.Cad;

internal sealed record ElementTool(string Icon, string Title, string Command, string Keys = "");
internal sealed record ElementGroup(string Title, ElementTool[] Tools)
{
    public static readonly ElementGroup[] Building =
    [
        new("Walls",
        [
            new("wall", "Convert wall faces", "WALLWAND"),
            new("wall", "Find walls", "FINDWALLS"),
            new("wall", "Walls from centre lines", "LINEWALLS"),
        ]),
        new("Doors and windows",
        [
            new("door", "Door", "DOOR"),
            new("window", "Window", "WINDOW"),
            new("edit", "Edit openings", "OPENINGEDIT"),
        ]),
        new("Rooms and finishes",
        [
            new("floorplan", "Room", "ROOM"),
            new("tiles", "Finish", "FINISH"),
            new("interior", "Counter", "COUNTER"),
            new("furniture", "Cabinet", "CABINET"),
        ]),
        new("Circulation",
        [
            new("stair", "Staircase…", "STAIR", "ST"),
            new("stair", "Lift…", "LIFT"),
            new("stair", "Escalator…", "ESCALATOR"),
            new("stair", "Balustrade…", "BALUSTRADE"),
            new("stair", "Ramp", "RAMP"),
            new("levels", "Railing", "RAILING"),
            new("edit", "Edit circulation component", "STAIREDIT"),
        ]),
        new("Roof and parapet",
        [
            new("building", "Roof", "ROOF"),
            new("building", "Parapet", "PARAPET"),
        ]),
        new("Site",
        [
            new("map", "Plot line", "PLOTLINE"),
            new("map", "Built-up outline", "BUILTUP"),
            new("map", "Parking", "PARKING"),
            new("map", "Compound wall", "COMPOUNDWALL"),
            new("map", "Gate", "GATE"),
        ]),
    ];

    public static readonly ElementGroup[] Structure =
    [
        new("Grid and axes",
        [
            new("grid", "Grid from columns", "GRID Columns"),
            new("grid", "Add grid line", "GRID Add"),
            new("grid", "Remove grid line", "GRID Remove"),
            new("grid", "Plain grid", "LINEGRID"),
        ]),
        new("Foundations",
        [
            new("grid", "Centre-line plan", "LEVEL Centre"),
            new("concrete", "Footing", "FOOTING"),
        ]),
        new("Framing",
        [
            new("column", "Column", "COLUMN"),
            new("beam", "Beam", "BEAM"),
            new("lintel", "Lintel", "LINTEL"),
            new("layers", "Slab", "SLAB"),
        ]),
        new("Openings",
        [
            new("floorplan", "Floor opening", "FLOOROPENING"),
            new("floorplan", "Shaft", "SHAFT"),
        ]),
        new("Reinforcement",
        [
            new("tools", "Reinforcement section", "BARSECTION"),
        ]),
    ];
}
