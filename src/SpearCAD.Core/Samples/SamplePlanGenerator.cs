using SpearCAD.Core.Document;
using SpearCAD.Core.Entities;
using SpearCAD.Core.Geometry;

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
