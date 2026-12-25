using SpearCAD.Core.Document;
using SpearCAD.Core.Entities;
using SpearCAD.Core.Geometry;
using SpearCAD.Core.Layers;

namespace SpearCAD.Core.Samples;

/// <summary>
/// Generates starter architectural plans for students and civil engineering teachers.
/// </summary>
public static class SamplePlanGenerator
{
    /// <summary>
    /// Creates an architecturally accurate 6.00 m × 8.00 m 2-room (F2) apartment plan
    /// across the Walls, Doors_Windows, Dimensions, and Text layers.
    /// </summary>
    public static CadDocument CreateSmallApartmentF2()
    {
        CadDocument doc = CadDocument.CreateDefault();

        AddExteriorWalls(doc);
        AddInteriorPartitions(doc);
        AddDoorsAndWindows(doc);
        AddDimensions(doc);
        AddRoomLabels(doc);

        doc.ActiveLayerName = "Walls";
        return doc;
    }

    private static void AddExteriorWalls(CadDocument doc)
    {
        // South exterior wall (y = 0.00..0.20) with Bathroom window [0.90, 1.70] and Living window [3.35, 4.95]
        AddWallLine(doc, 0.00, 0.00, 0.90, 0.00);
        AddWallLine(doc, 1.70, 0.00, 3.35, 0.00);
        AddWallLine(doc, 4.95, 0.00, 6.00, 0.00);
        AddWallLine(doc, 0.20, 0.20, 0.90, 0.20);
        AddWallLine(doc, 1.70, 0.20, 3.35, 0.20);
        AddWallLine(doc, 4.95, 0.20, 5.80, 0.20);
        AddWallLine(doc, 0.90, 0.00, 0.90, 0.20);
        AddWallLine(doc, 1.70, 0.00, 1.70, 0.20);
        AddWallLine(doc, 3.35, 0.00, 3.35, 0.20);
        AddWallLine(doc, 4.95, 0.00, 4.95, 0.20);

        // North exterior wall (y = 7.80..8.00) with Kitchen window [0.70, 1.90] and Bedroom window [3.45, 4.85]
        AddWallLine(doc, 0.00, 8.00, 0.70, 8.00);
        AddWallLine(doc, 1.90, 8.00, 3.45, 8.00);
        AddWallLine(doc, 4.85, 8.00, 6.00, 8.00);
        AddWallLine(doc, 0.20, 7.80, 0.70, 7.80);
        AddWallLine(doc, 1.90, 7.80, 3.45, 7.80);
        AddWallLine(doc, 4.85, 7.80, 5.80, 7.80);
        AddWallLine(doc, 0.70, 7.80, 0.70, 8.00);
        AddWallLine(doc, 1.90, 7.80, 1.90, 8.00);
        AddWallLine(doc, 3.45, 7.80, 3.45, 8.00);
        AddWallLine(doc, 4.85, 7.80, 4.85, 8.00);

        // West exterior wall (x = 0.00..0.20) with Main Entrance door [3.65, 4.55]
        AddWallLine(doc, 0.00, 0.00, 0.00, 3.65);
        AddWallLine(doc, 0.00, 4.55, 0.00, 8.00);
        AddWallLine(doc, 0.20, 0.20, 0.20, 3.65);
        AddWallLine(doc, 0.20, 4.55, 0.20, 7.80);
        AddWallLine(doc, 0.00, 3.65, 0.20, 3.65);
        AddWallLine(doc, 0.00, 4.55, 0.20, 4.55);

        // East exterior wall (x = 5.80..6.00)
        AddWallLine(doc, 6.00, 0.00, 6.00, 8.00);
        AddWallLine(doc, 5.80, 0.20, 5.80, 7.80);
    }

    private static void AddInteriorPartitions(CadDocument doc)
    {
        // Central vertical spine (x = 2.40..2.50, 0.10 m partition) with Living [3.05, 3.95] and Bedroom [4.25, 5.15] doors
        AddWallLine(doc, 2.40, 0.20, 2.40, 3.05);
        AddWallLine(doc, 2.40, 3.95, 2.40, 4.25);
        AddWallLine(doc, 2.40, 5.15, 2.40, 7.80);
        AddWallLine(doc, 2.50, 0.20, 2.50, 3.05);
        AddWallLine(doc, 2.50, 3.95, 2.50, 4.25);
        AddWallLine(doc, 2.50, 5.15, 2.50, 7.80);
        AddWallLine(doc, 2.40, 3.05, 2.50, 3.05);
        AddWallLine(doc, 2.40, 3.95, 2.50, 3.95);
        AddWallLine(doc, 2.40, 4.25, 2.50, 4.25);
        AddWallLine(doc, 2.40, 5.15, 2.50, 5.15);

        // East cross partition separating Living Room and Bedroom (y = 4.05..4.15)
        AddWallLine(doc, 2.50, 4.05, 5.80, 4.05);
        AddWallLine(doc, 2.50, 4.15, 5.80, 4.15);

        // West-South partition separating Bathroom and Hall (y = 2.90..3.00) with door [1.30, 2.20]
        AddWallLine(doc, 0.20, 2.90, 1.30, 2.90);
        AddWallLine(doc, 2.20, 2.90, 2.40, 2.90);
        AddWallLine(doc, 0.20, 3.00, 1.30, 3.00);
        AddWallLine(doc, 2.20, 3.00, 2.40, 3.00);
        AddWallLine(doc, 1.30, 2.90, 1.30, 3.00);
        AddWallLine(doc, 2.20, 2.90, 2.20, 3.00);

        // West-North partition separating Hall and Kitchen (y = 5.20..5.30) with door [1.30, 2.20]
        AddWallLine(doc, 0.20, 5.20, 1.30, 5.20);
        AddWallLine(doc, 2.20, 5.20, 2.40, 5.20);
        AddWallLine(doc, 0.20, 5.30, 1.30, 5.30);
        AddWallLine(doc, 2.20, 5.30, 2.40, 5.30);
        AddWallLine(doc, 1.30, 5.20, 1.30, 5.30);
        AddWallLine(doc, 2.20, 5.20, 2.20, 5.30);
    }

    private static void AddDoorsAndWindows(CadDocument doc)
    {
        const double doorWidth = 0.90;
        const double quarterTurn = Math.PI * 0.5;

        // 5 architectural 0.90 m doors (leaf + 90° swing arc)
        AddDoor(doc, new Point2D(0.20, 3.65), new Point2D(0.20 + doorWidth, 3.65), doorWidth, 0.0, quarterTurn);
        AddDoor(doc, new Point2D(2.50, 3.05), new Point2D(2.50 + doorWidth, 3.05), doorWidth, 0.0, quarterTurn);
        AddDoor(doc, new Point2D(2.50, 5.15), new Point2D(2.50 + doorWidth, 5.15), doorWidth, Math.PI * 1.5, quarterTurn);
        AddDoor(doc, new Point2D(1.30, 5.30), new Point2D(1.30, 5.30 + doorWidth), doorWidth, 0.0, quarterTurn);
        AddDoor(doc, new Point2D(1.30, 2.90), new Point2D(1.30, 2.90 - doorWidth), doorWidth, Math.PI * 1.5, quarterTurn);

        // 4 double-glazed windows on South and North exterior walls
        AddHorizontalWindow(doc, 0.90, 1.70, 0.00, 0.20);
        AddHorizontalWindow(doc, 3.35, 4.95, 0.00, 0.20);
        AddHorizontalWindow(doc, 0.70, 1.90, 7.80, 8.00);
        AddHorizontalWindow(doc, 3.45, 4.85, 7.80, 8.00);
    }

    private static void AddDimensions(CadDocument doc)
    {
        // Overall exterior dimensions
        AddDimension(doc, new Point2D(0.00, 0.00), new Point2D(6.00, 0.00), new Point2D(3.00, -0.75), DimensionMode.Horizontal);
        AddDimension(doc, new Point2D(6.00, 0.00), new Point2D(6.00, 8.00), new Point2D(6.75, 4.00), DimensionMode.Vertical);

        // Clear interior room widths along North
        AddDimension(doc, new Point2D(0.20, 7.80), new Point2D(2.40, 7.80), new Point2D(1.30, 8.65), DimensionMode.Horizontal);
        AddDimension(doc, new Point2D(2.50, 7.80), new Point2D(5.80, 7.80), new Point2D(4.15, 8.65), DimensionMode.Horizontal);

        // Clear interior room depths along West
        AddDimension(doc, new Point2D(0.20, 0.20), new Point2D(0.20, 2.90), new Point2D(-0.65, 1.55), DimensionMode.Vertical);
        AddDimension(doc, new Point2D(0.20, 3.00), new Point2D(0.20, 5.20), new Point2D(-0.65, 4.10), DimensionMode.Vertical);
        AddDimension(doc, new Point2D(0.20, 5.30), new Point2D(0.20, 7.80), new Point2D(-0.65, 6.55), DimensionMode.Vertical);
    }

    private static void AddRoomLabels(CadDocument doc)
    {
        // Living Room (Salon)
        AddLabel(doc, new Point2D(3.45, 2.15), "قاعة الاستقبال", 0.26);
        AddLabel(doc, new Point2D(3.35, 1.75), "Salon · Living", 0.18);

        // Bedroom (Chambre)
        AddLabel(doc, new Point2D(3.55, 6.10), "غرفة النوم", 0.26);
        AddLabel(doc, new Point2D(3.20, 5.70), "Chambre · Bedroom", 0.18);

        // Kitchen (Cuisine)
        AddLabel(doc, new Point2D(0.90, 6.75), "المطبخ", 0.24);
        AddLabel(doc, new Point2D(0.50, 6.38), "Cuisine · Kitchen", 0.16);

        // Entrance Hall (Hall)
        AddLabel(doc, new Point2D(0.95, 4.25), "البهو", 0.24);
        AddLabel(doc, new Point2D(0.70, 3.90), "Hall · Entrée", 0.16);

        // Bathroom (SDB)
        AddLabel(doc, new Point2D(0.90, 1.55), "الحمام", 0.24);
        AddLabel(doc, new Point2D(0.65, 1.20), "SDB · Bath", 0.16);

        // Plan Header
        AddLabel(doc, new Point2D(0.20, 9.25), "شقة F2 — Appartement F2 — Small Apartment (6.00 × 8.00 m)", 0.22);
    }

    /// <summary>
    /// Creates the exact 8.10 × 8.60 m (axis-to-axis) / 8.40 × 8.90 m (exterior) Algerian 1AS
    /// Civil Engineering practical exercise ("Logement") with AXES, Poteaux (grouped solid hatches),
    /// Murs (0.30 m double exterior walls + 0.15/0.10 m partitions), Menuiserie (grouped doors + windows),
    /// and clean chained Cotation dimensions.
    /// </summary>
    public static CadDocument Create1ASLogementPlan()
    {
        var doc = new CadDocument
        {
            FormatVersion = 1,
            Units = "m",
            ActiveLayerName = "Murs",
            Layers =
            [
                new CadLayer(CadLayer.DefaultLayerName, CadColor.White, 0.25, LineType.Continuous, isAdaptiveColor: true),
                new CadLayer("AXES", CadColor.FromRgb(239, 68, 68), 0.15, LineType.Center),
                new CadLayer("Poteaux", CadColor.White, 0.35, LineType.Continuous, isAdaptiveColor: true),
                new CadLayer("Murs", CadColor.CyanBlue, 0.35, LineType.Continuous),
                new CadLayer("Menuiserie", CadColor.Amber, 0.20, LineType.Continuous),
                new CadLayer("Cotation", CadColor.Green, 0.15, LineType.Continuous),
                new CadLayer("Texte", CadColor.Magenta, 0.18, LineType.Continuous)
            ]
        };

        double[] vAxes = [0.00, 3.90, 8.10];
        double[] hAxes = [0.00, 4.00, 8.60];
        string[] vLabels = ["1", "2", "3"];
        string[] hLabels = ["A", "B", "C"];

        // Layer AXES: Center lines + centered axis bubbles
        for (int i = 0; i < vAxes.Length; i++)
        {
            double x = vAxes[i];
            doc.AddEntity(new LineEntity(new Point2D(x, -1.10), new Point2D(x, 9.70)) { LayerName = "AXES" });
            doc.AddEntity(new CircleEntity(new Point2D(x, 10.00), 0.30) { LayerName = "AXES" });
            doc.AddEntity(new TextEntity(new Point2D(x, 10.00), vLabels[i], 0.28, 0.0, TextAlignment.Center) { LayerName = "AXES" });
        }

        for (int j = 0; j < hAxes.Length; j++)
        {
            double y = hAxes[j];
            doc.AddEntity(new LineEntity(new Point2D(-1.10, y), new Point2D(9.20, y)) { LayerName = "AXES" });
            doc.AddEntity(new CircleEntity(new Point2D(-1.40, y), 0.30) { LayerName = "AXES" });
            doc.AddEntity(new TextEntity(new Point2D(-1.40, y), hLabels[j], 0.28, 0.0, TextAlignment.Center) { LayerName = "AXES" });
        }

        // Layer Poteaux: 9 grouped 0.30 × 0.30 m columns with solid adaptive hatches
        foreach (double x in vAxes)
        {
            foreach (double y in hAxes)
            {
                Guid colGroup = Guid.NewGuid();
                var colRect = new RectangleEntity(new Point2D(x - 0.15, y - 0.15), 0.30, 0.30)
                {
                    LayerName = "Poteaux",
                    GroupId = colGroup
                };
                HatchEntity colHatch = HatchEntity.FromRectangle(colRect, HatchPattern.Solid);
                colHatch.LayerName = "Poteaux";
                colHatch.GroupId = colGroup;

                doc.AddEntity(colRect);
                doc.AddEntity(colHatch);
            }
        }

        // Layer Murs: 0.30 m double exterior walls (0.15 m outer leaf + 0.05 m cavity + 0.10 m inner leaf)
        // South exterior facade (y = -0.15..+0.15): Salon 2.20 m [0.85, 3.05], Chambre 1 1.40 m [5.30, 6.70]
        AddHorizontalDoubleWall(doc, 0.15, 0.85, -0.15, 0.15, capStart: false, capEnd: true);
        AddHorizontalDoubleWall(doc, 3.05, 3.75, -0.15, 0.15, capStart: true, capEnd: false);
        AddHorizontalDoubleWall(doc, 4.05, 5.30, -0.15, 0.15, capStart: false, capEnd: true);
        AddHorizontalDoubleWall(doc, 6.70, 7.95, -0.15, 0.15, capStart: true, capEnd: false);

        // North exterior facade (y = 8.45..8.75): Cuisine 1.20 m [1.35, 2.55], Chambre 2 1.40 m [5.30, 6.70]
        AddHorizontalDoubleWall(doc, 0.15, 1.35, 8.75, 8.45, capStart: false, capEnd: true);
        AddHorizontalDoubleWall(doc, 2.55, 3.75, 8.75, 8.45, capStart: true, capEnd: false);
        AddHorizontalDoubleWall(doc, 4.05, 5.30, 8.75, 8.45, capStart: false, capEnd: true);
        AddHorizontalDoubleWall(doc, 6.70, 7.95, 8.75, 8.45, capStart: true, capEnd: false);

        // West exterior facade (x = -0.15..+0.15): Main Entrance 0.90 m door [4.35, 5.25]
        AddVerticalDoubleWall(doc, 0.15, 3.85, -0.15, 0.15, capStart: false, capEnd: false);
        AddVerticalDoubleWall(doc, 4.15, 4.35, -0.15, 0.15, capStart: false, capEnd: true);
        AddVerticalDoubleWall(doc, 5.25, 8.45, -0.15, 0.15, capStart: true, capEnd: false);

        // East exterior facade (x = 7.95..8.25): Hall/Service 1.20 m window [4.80, 6.00]
        AddVerticalDoubleWall(doc, 0.15, 3.85, 8.25, 7.95, capStart: false, capEnd: false);
        AddVerticalDoubleWall(doc, 4.15, 4.80, 8.25, 7.95, capStart: false, capEnd: true);
        AddVerticalDoubleWall(doc, 6.00, 8.45, 8.25, 7.95, capStart: true, capEnd: false);

        // Interior 0.15 m vertical spine along axis 2 (x = 3.825..3.975) with two 0.80 m door openings
        AddPartitionVertical(doc, 3.825, 3.975, 0.15, 2.80, capStart: false, capEnd: true);
        AddPartitionVertical(doc, 3.825, 3.975, 3.60, 3.85, capStart: true, capEnd: false);
        AddPartitionVertical(doc, 3.825, 3.975, 4.15, 4.40, capStart: false, capEnd: true);
        AddPartitionVertical(doc, 3.825, 3.975, 5.20, 8.45, capStart: true, capEnd: false);

        // Interior 0.10 m horizontal partition along axis B (y = 3.95..4.05) with Salon 0.90 m door [2.65, 3.55]
        AddPartitionHorizontal(doc, 3.95, 4.05, 0.15, 2.65, capStart: false, capEnd: true);
        AddPartitionHorizontal(doc, 3.95, 4.05, 3.55, 3.75, capStart: true, capEnd: false);
        AddPartitionHorizontal(doc, 3.95, 4.05, 4.05, 7.95, capStart: false, capEnd: false);

        // Interior 0.10 m kitchen/hall partition (y = 5.95..6.05) with Kitchen 0.80 m door [1.55, 2.35]
        AddPartitionHorizontal(doc, 5.95, 6.05, 0.15, 1.55, capStart: false, capEnd: true);
        AddPartitionHorizontal(doc, 5.95, 6.05, 2.35, 3.825, capStart: true, capEnd: false);

        // Layer Menuiserie: Grouped doors (leaf + 90° swing arc)
        const double q = Math.PI * 0.5;
        AddGroupedDoor(doc, new Point2D(0.15, 4.35), new Point2D(1.05, 4.35), 0.90, 0.0, q, "Menuiserie");        // Main entrance
        AddGroupedDoor(doc, new Point2D(2.65, 3.95), new Point2D(2.65, 3.05), 0.90, Math.PI * 1.5, q, "Menuiserie"); // Salon
        AddGroupedDoor(doc, new Point2D(3.975, 2.80), new Point2D(4.775, 2.80), 0.80, 0.0, q, "Menuiserie");      // Chambre 1
        AddGroupedDoor(doc, new Point2D(3.975, 5.20), new Point2D(4.775, 5.20), 0.80, 0.0, -q, "Menuiserie");     // Chambre 2
        AddGroupedDoor(doc, new Point2D(1.55, 6.05), new Point2D(1.55, 6.85), 0.80, q, -q, "Menuiserie");         // Cuisine

        // Layer Menuiserie: Double-glazed windows (2.20 m, 1.40 m, 1.20 m)
        AddMenuiserieHorizontalWindow(doc, 0.85, 3.05, -0.15, 0.15); // Salon 2.20 m
        AddMenuiserieHorizontalWindow(doc, 5.30, 6.70, -0.15, 0.15); // Chambre 1 1.40 m
        AddMenuiserieHorizontalWindow(doc, 1.35, 2.55, 8.45, 8.75);  // Cuisine 1.20 m
        AddMenuiserieHorizontalWindow(doc, 5.30, 6.70, 8.45, 8.75);  // Chambre 2 1.40 m
        AddMenuiserieVerticalWindow(doc, 4.80, 6.00, 7.95, 8.25);    // East 1.20 m

        // Layer Cotation: Clean architectural chained dimensions (ShowUnitSuffix = false)
        AddCleanDim(doc, new Point2D(0.00, -0.15), new Point2D(3.90, -0.15), new Point2D(1.95, -1.55), DimensionMode.Horizontal, "Cotation");
        AddCleanDim(doc, new Point2D(3.90, -0.15), new Point2D(8.10, -0.15), new Point2D(6.00, -1.55), DimensionMode.Horizontal, "Cotation");
        AddCleanDim(doc, new Point2D(-0.15, -0.15), new Point2D(8.25, -0.15), new Point2D(4.05, -2.25), DimensionMode.Horizontal, "Cotation");

        AddCleanDim(doc, new Point2D(8.25, 0.00), new Point2D(8.25, 4.00), new Point2D(9.55, 2.00), DimensionMode.Vertical, "Cotation");
        AddCleanDim(doc, new Point2D(8.25, 4.00), new Point2D(8.25, 8.60), new Point2D(9.55, 6.30), DimensionMode.Vertical, "Cotation");
        AddCleanDim(doc, new Point2D(8.25, -0.15), new Point2D(8.25, 8.75), new Point2D(10.25, 4.30), DimensionMode.Vertical, "Cotation");

        // Layer Texte: Centered room labels
        doc.AddEntity(new TextEntity(new Point2D(1.95, 2.05), "قاعة الاستقبال", 0.28, 0.0, TextAlignment.Center) { LayerName = "Texte" });
        doc.AddEntity(new TextEntity(new Point2D(1.95, 1.65), "Salon", 0.20, 0.0, TextAlignment.Center) { LayerName = "Texte" });

        doc.AddEntity(new TextEntity(new Point2D(6.05, 2.05), "غرفة 1", 0.28, 0.0, TextAlignment.Center) { LayerName = "Texte" });
        doc.AddEntity(new TextEntity(new Point2D(6.05, 1.65), "Chambre 1", 0.20, 0.0, TextAlignment.Center) { LayerName = "Texte" });

        doc.AddEntity(new TextEntity(new Point2D(6.05, 6.50), "غرفة 2", 0.28, 0.0, TextAlignment.Center) { LayerName = "Texte" });
        doc.AddEntity(new TextEntity(new Point2D(6.05, 6.10), "Chambre 2", 0.20, 0.0, TextAlignment.Center) { LayerName = "Texte" });

        doc.AddEntity(new TextEntity(new Point2D(1.95, 7.45), "المطبخ", 0.26, 0.0, TextAlignment.Center) { LayerName = "Texte" });
        doc.AddEntity(new TextEntity(new Point2D(1.95, 7.05), "Cuisine", 0.18, 0.0, TextAlignment.Center) { LayerName = "Texte" });

        doc.AddEntity(new TextEntity(new Point2D(2.05, 5.15), "البهو", 0.26, 0.0, TextAlignment.Center) { LayerName = "Texte" });
        doc.AddEntity(new TextEntity(new Point2D(2.05, 4.78), "Hall", 0.18, 0.0, TextAlignment.Center) { LayerName = "Texte" });

        return doc;
    }

    private static void AddHorizontalDoubleWall(
        CadDocument doc,
        double x1,
        double x2,
        double yOuter,
        double yInner,
        bool capStart,
        bool capEnd)
    {
        double dir = yInner >= yOuter ? 1.0 : -1.0;
        double yCavityOuter = yOuter + dir * 0.15;
        double yCavityInner = yOuter + dir * 0.20;

        doc.AddEntity(new LineEntity(new Point2D(x1, yOuter), new Point2D(x2, yOuter)) { LayerName = "Murs" });
        doc.AddEntity(new LineEntity(new Point2D(x1, yCavityOuter), new Point2D(x2, yCavityOuter)) { LayerName = "Murs" });
        doc.AddEntity(new LineEntity(new Point2D(x1, yCavityInner), new Point2D(x2, yCavityInner)) { LayerName = "Murs" });
        doc.AddEntity(new LineEntity(new Point2D(x1, yInner), new Point2D(x2, yInner)) { LayerName = "Murs" });

        if (capStart)
        {
            doc.AddEntity(new LineEntity(new Point2D(x1, yOuter), new Point2D(x1, yInner)) { LayerName = "Murs" });
        }

        if (capEnd)
        {
            doc.AddEntity(new LineEntity(new Point2D(x2, yOuter), new Point2D(x2, yInner)) { LayerName = "Murs" });
        }
    }

    private static void AddVerticalDoubleWall(
        CadDocument doc,
        double y1,
        double y2,
        double xOuter,
        double xInner,
        bool capStart,
        bool capEnd)
    {
        double dir = xInner >= xOuter ? 1.0 : -1.0;
        double xCavityOuter = xOuter + dir * 0.15;
        double xCavityInner = xOuter + dir * 0.20;

        doc.AddEntity(new LineEntity(new Point2D(xOuter, y1), new Point2D(xOuter, y2)) { LayerName = "Murs" });
        doc.AddEntity(new LineEntity(new Point2D(xCavityOuter, y1), new Point2D(xCavityOuter, y2)) { LayerName = "Murs" });
        doc.AddEntity(new LineEntity(new Point2D(xCavityInner, y1), new Point2D(xCavityInner, y2)) { LayerName = "Murs" });
        doc.AddEntity(new LineEntity(new Point2D(xInner, y1), new Point2D(xInner, y2)) { LayerName = "Murs" });

        if (capStart)
        {
            doc.AddEntity(new LineEntity(new Point2D(xOuter, y1), new Point2D(xInner, y1)) { LayerName = "Murs" });
        }

        if (capEnd)
        {
            doc.AddEntity(new LineEntity(new Point2D(xOuter, y2), new Point2D(xInner, y2)) { LayerName = "Murs" });
        }
    }

    private static void AddPartitionVertical(
        CadDocument doc,
        double x1,
        double x2,
        double y1,
        double y2,
        bool capStart,
        bool capEnd)
    {
        doc.AddEntity(new LineEntity(new Point2D(x1, y1), new Point2D(x1, y2)) { LayerName = "Murs" });
        doc.AddEntity(new LineEntity(new Point2D(x2, y1), new Point2D(x2, y2)) { LayerName = "Murs" });
        if (capStart)
        {
            doc.AddEntity(new LineEntity(new Point2D(x1, y1), new Point2D(x2, y1)) { LayerName = "Murs" });
        }

        if (capEnd)
        {
            doc.AddEntity(new LineEntity(new Point2D(x1, y2), new Point2D(x2, y2)) { LayerName = "Murs" });
        }
    }

    private static void AddPartitionHorizontal(
        CadDocument doc,
        double y1,
        double y2,
        double x1,
        double x2,
        bool capStart,
        bool capEnd)
    {
        doc.AddEntity(new LineEntity(new Point2D(x1, y1), new Point2D(x2, y1)) { LayerName = "Murs" });
        doc.AddEntity(new LineEntity(new Point2D(x1, y2), new Point2D(x2, y2)) { LayerName = "Murs" });
        if (capStart)
        {
            doc.AddEntity(new LineEntity(new Point2D(x1, y1), new Point2D(x1, y2)) { LayerName = "Murs" });
        }

        if (capEnd)
        {
            doc.AddEntity(new LineEntity(new Point2D(x2, y1), new Point2D(x2, y2)) { LayerName = "Murs" });
        }
    }

    private static void AddGroupedDoor(
        CadDocument doc,
        Point2D hinge,
        Point2D leafTip,
        double radius,
        double startAngle,
        double sweepAngle,
        string layerName)
    {
        Guid doorGroup = Guid.NewGuid();
        doc.AddEntity(new LineEntity(hinge, leafTip) { LayerName = layerName, GroupId = doorGroup });
        doc.AddEntity(new ArcEntity(hinge, radius, startAngle, sweepAngle) { LayerName = layerName, GroupId = doorGroup });
    }

    private static void AddMenuiserieHorizontalWindow(CadDocument doc, double x1, double x2, double yMin, double yMax)
    {
        double mid1 = yMin + (yMax - yMin) * 0.35;
        double mid2 = yMin + (yMax - yMin) * 0.65;
        doc.AddEntity(new LineEntity(new Point2D(x1, yMin), new Point2D(x2, yMin)) { LayerName = "Menuiserie" });
        doc.AddEntity(new LineEntity(new Point2D(x1, yMax), new Point2D(x2, yMax)) { LayerName = "Menuiserie" });
        doc.AddEntity(new LineEntity(new Point2D(x1, mid1), new Point2D(x2, mid1)) { LayerName = "Menuiserie" });
        doc.AddEntity(new LineEntity(new Point2D(x1, mid2), new Point2D(x2, mid2)) { LayerName = "Menuiserie" });
    }

    private static void AddMenuiserieVerticalWindow(CadDocument doc, double y1, double y2, double xMin, double xMax)
    {
        double mid1 = xMin + (xMax - xMin) * 0.35;
        double mid2 = xMin + (xMax - xMin) * 0.65;
        doc.AddEntity(new LineEntity(new Point2D(xMin, y1), new Point2D(xMin, y2)) { LayerName = "Menuiserie" });
        doc.AddEntity(new LineEntity(new Point2D(xMax, y1), new Point2D(xMax, y2)) { LayerName = "Menuiserie" });
        doc.AddEntity(new LineEntity(new Point2D(mid1, y1), new Point2D(mid1, y2)) { LayerName = "Menuiserie" });
        doc.AddEntity(new LineEntity(new Point2D(mid2, y1), new Point2D(mid2, y2)) { LayerName = "Menuiserie" });
    }

    private static void AddCleanDim(
        CadDocument doc,
        Point2D p1,
        Point2D p2,
        Point2D dimLinePoint,
        DimensionMode mode,
        string layerName)
    {
        doc.AddEntity(new DimensionEntity(p1, p2, dimLinePoint, mode)
        {
            LayerName = layerName,
            ShowUnitSuffix = false
        });
    }

    private static void AddWallLine(CadDocument doc, double x1, double y1, double x2, double y2)
    {
        doc.AddEntity(new LineEntity(new Point2D(x1, y1), new Point2D(x2, y2))
        {
            LayerName = "Walls"
        });
    }

    private static void AddDoor(
        CadDocument doc,
        Point2D hinge,
        Point2D leafTip,
        double radius,
        double startAngle,
        double sweepAngle)
    {
        doc.AddEntity(new LineEntity(hinge, leafTip) { LayerName = "Doors_Windows" });
        doc.AddEntity(new ArcEntity(hinge, radius, startAngle, sweepAngle) { LayerName = "Doors_Windows" });
    }

    private static void AddHorizontalWindow(CadDocument doc, double x1, double x2, double yOuter, double yInner)
    {
        doc.AddEntity(new LineEntity(new Point2D(x1, yOuter), new Point2D(x2, yOuter)) { LayerName = "Doors_Windows" });
        doc.AddEntity(new LineEntity(new Point2D(x1, yInner), new Point2D(x2, yInner)) { LayerName = "Doors_Windows" });
        doc.AddEntity(new LineEntity(new Point2D(x1, yOuter + 0.07), new Point2D(x2, yOuter + 0.07)) { LayerName = "Doors_Windows" });
        doc.AddEntity(new LineEntity(new Point2D(x1, yOuter + 0.13), new Point2D(x2, yOuter + 0.13)) { LayerName = "Doors_Windows" });
    }

    private static void AddDimension(
        CadDocument doc,
        Point2D p1,
        Point2D p2,
        Point2D dimLinePoint,
        DimensionMode mode)
    {
        doc.AddEntity(new DimensionEntity(p1, p2, dimLinePoint, mode)
        {
            LayerName = "Dimensions"
        });
    }

    private static void AddLabel(CadDocument doc, Point2D position, string content, double height)
    {
        doc.AddEntity(new TextEntity(position, content, height)
        {
            LayerName = "Text"
        });
    }
}
