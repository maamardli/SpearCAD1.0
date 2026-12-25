# SpearCAD (رُمح) — Project Context & AI Session Handoff

> **For any new Antigravity / Gemini conversation:** Read this file together with `.gemini/GEMINI.md` before planning or editing code. It captures the project vision, current architecture, completed phases, key design invariants, and exact build/test commands.

---

## 1. Project Vision & Primary Benchmark

- **Name:** **SpearCAD** (Arabic: **رُمح — الرسم المدعم بالحاسوب**)
- **Purpose:** Open-source, educational 2D CAD desktop application built for **Algerian high school students and civil engineering teachers**.
- **Primary Student Benchmark:** Every feature must cleanly support drafting a 2D architectural floor plan of a small apartment/flat (exterior/interior walls, door swings, windows, room labels, and linear dimensions in **meters**).
- **Pedagogical Code Style:** Keep classes focused, clean, and well-commented so students and teachers can read and learn from the codebase. Avoid unnecessary enterprise abstractions.
- **Trilingual & RTL Architecture from Day 1:** Default startup language is English (`en`), with instant runtime switching to French (`fr`) and Arabic (`ar`). When Arabic is active, `MainWindow.FlowDirection` mirrors to `RightToLeft`, while `SpearCanvasControl` and numeric coordinate/dimension readouts stay locked to `LeftToRight`.

---

## 2. Tech Stack & Solution Architecture

- **SDK / Runtime:** `.NET 10` / C# 14 (`Directory.Build.props`: `LangVersion=14`, `Nullable=enable`, `ImplicitUsings=enable`, `TreatWarningsAsErrors=true`, `Deterministic=true`)
- **Central Package Management (`Directory.Packages.props`):**
  - `CommunityToolkit.Mvvm` `8.4.2`
  - `SkiaSharp` `3.119.0`
  - `SkiaSharp.HarfBuzz` `3.119.0`
  - `SkiaSharp.Views.WPF` `3.119.0`
  - `Microsoft.NET.Test.Sdk` `17.14.1`
  - `xunit` `2.9.3`
  - `xunit.runner.visualstudio` `3.1.5`
  - `coverlet.collector` `6.0.4`

```mermaid
flowchart TB
    subgraph App["SpearCAD.App (WPF · net10.0-windows)"]
        UI["MainWindow & SpearTheme<br/>(EN / FR / AR + RTL Mirroring)"]
        VM["MainViewModel & LayerItemViewModel<br/>(CommunityToolkit.Mvvm)"]
        Tools["IDrawingTool State Machine<br/>(Select, Line, Rectangle, Polyline, Circle, Arc)"]
        Canvas["SpearCanvasControl (LTR Locked)<br/>SKElement · ViewportCamera · CadCanvasRenderer · Dynamic Input"]
        Loc["LocalizationService<br/>(en.json / fr.json / ar.json)"]
    end

    subgraph Core["SpearCAD.Core (Pure UI-Free Library · net10.0)"]
        Math["Geometry: Point2D · Vector2D · BoundingBox2D · Matrix2D · GeometryMath"]
        Layers["Layers: CadLayer · CadColor · LineType"]
        Entities["Entities: CadEntity → Line · Rectangle · Polyline · Circle · Arc"]
        Engines["Engines: SelectionEngine · SnapEngine"]
        Doc["Document & JSON: CadDocument · SpearCadSerializer (.spearcad)"]
    end

    subgraph Tests["SpearCAD.Tests (xUnit · net10.0-windows)"]
        Unit["62 Automated Tests (Core Geometry, Engines, App ViewModel, BiDi & Localization)"]
    end

    UI --> VM
    UI --> Canvas
    UI --> Loc
    VM --> Doc
    Tools --> Doc
    Tools --> Engines
    Canvas --> Tools
    Canvas --> Engines
    Canvas --> Doc
    Doc --> Entities
    Doc --> Layers
    Entities --> Math
    Engines --> Entities
    Engines --> Math
    Unit --> Core
```

---

## 3. Completed Phases & File Map

### Phase 1 — Core Foundation, Canvas & Minimalist UI ✅
- **Solution & Root Config:** `SpearCAD.sln`, `Directory.Build.props`, `Directory.Packages.props`, `.gitignore`.
- **Pure Geometry & Document (`src/SpearCAD.Core/`):**
  - `Geometry/`: `Point2D.cs`, `Vector2D.cs`, `BoundingBox2D.cs`, `Matrix2D.cs` (Cartesian Y-up `CreateWorldToScreen` / `CreateScreenToWorld`), `GeometryMath.cs`.
  - `Layers/`: `CadColor.cs` (with `CadColorJsonConverter` `#AARRGGBB`), `LineType.cs` (`Continuous`, `Dashed`, `Center`), `CadLayer.cs` (pre-populated default architectural layers: `0` adaptive, `Walls` 0.35 mm, `Doors_Windows` 0.20 mm, `Dimensions` 0.15 mm, `Text` 0.18 mm).
  - `Entities/`: `CadEntity.cs` (`[JsonPolymorphic(TypeDiscriminatorPropertyName = "$type")]`), `LineEntity.cs`, `RectangleEntity.cs`, `PolylineEntity.cs`, `CircleEntity.cs`, `ArcEntity.cs`.
  - `Document/` & `Serialization/`: `CadDocument.cs`, `SpearCadSerializer.cs` (`.spearcad` human-readable camelCase JSON).
- **WPF & SkiaSharp App (`src/SpearCAD.App/`):**
  - `Rendering/`: `ViewportCamera.cs` (cursor-centered zoom, middle-drag & `Space+Left-drag` pan, `ZoomExtents`), `CadCanvasRenderer.cs` (dark slate canvas, adaptive `1.0 m` / `0.10 m` grid, Red X / Green Y axes, `SKFont` + `SKShaper` HarfBuzz text shaping).
  - `Controls/`: `SpearCanvasControl.xaml`, `SpearCanvasControl.xaml.cs` (explicitly locked `FlowDirection="LeftToRight"`).
  - `Tools/`: `IDrawingTool.cs`, `ToolContext.cs`, `SelectTool.cs`, `LineTool.cs`, `RectangleTool.cs`, `PolylineTool.cs`, `CircleTool.cs`, `ArcTool.cs`.
  - `Localization/` & `Resources/Localization/`: `LocalizationService.cs`, `en.json`, `fr.json`, `ar.json`.
  - `ViewModels/`, `Themes/`, & Root Views: `LayerItemViewModel.cs`, `MainViewModel.cs`, `Themes/SpearTheme.xaml`, `App.xaml(.cs)`, `MainWindow.xaml(.cs)`.

### Phase 2 — Selection Modes, Direct Grip Editing, OSNAP, Ortho & Dynamic Input ✅
- **Core Selection & Snapping (`src/SpearCAD.Core/`):**
  - `Geometry/GeometryMath.cs`: Added `TryIntersectSegments`, `SegmentIntersectsBox`, `IntersectSegmentWithCircle`, `IntersectSegmentWithArc`, `TryGetPerpendicularFootOnSegment`, `GetPerpendicularPointsOnCircle`, and `ApplyOrthoConstraint`.
  - `Selection/`: `SelectionMode.cs`, `SelectionEngine.cs` — exact geometric **Window** (enclosed) and **Crossing** (intersected or enclosed) box selection across all 5 entity types.
  - `Snapping/`: `SnapType.cs`, `SnapResult.cs`, `SnapOptions.cs`, `SnapEngine.cs` — supports `Endpoint`, `Midpoint`, `Center`, `Quadrant`, `Intersection` (line–line, line–circle, line–arc), and `Perpendicular` plus Ortho & Grid Snap.
  - Aligned grip points: `RectangleEntity` (4 corners) and `ArcEntity` (3 grips: `StartPoint`, `MidPoint`, `EndPoint`).
- **Interactive Drafting Upgrades (`src/SpearCAD.App/`):**
  - `Tools/`: Added `DynamicInputInfo.cs`, `SelectionMarquee.cs`, `ActiveGripDrag.cs`. Upgraded `SelectTool` (6px single pick, `Shift+Click` toggle, L→R blue Window / R→L green Crossing marquee, non-destructive red-grip drag preview committed on release) and `LineTool`/`PolylineTool`/`RectangleTool` (`BasePoint` + numeric `TryCommitNumericInput`).
  - `Rendering/CadCanvasRenderer.cs`: Renders multi-selection glow, blue square grips (only when `SelectTool` is active), red active grip, Window/Crossing marquee rectangles, and all 6 OSNAP markers (`Endpoint` square, `Midpoint` triangle, `Center` circle, `Quadrant` diamond, `Intersection` X, `Perpendicular` right-angle).
  - `Controls/SpearCanvasControl`: Added floating **Dynamic Dimension Input** pill (`4.20` + `Enter` for Line/Polyline; `4.20, 3.50` or `4.20x3.50` + `Enter` for Rectangle), 6px pick tolerance, and 12px snap aperture.
  - `MainWindow` & `MainViewModel`: Added status-bar toggles + hotkeys for **Grid Snap (`F7`)**, **Ortho (`F8`)**, and **OSNAP (`F3`)**, `Escape` clear/cancel, bulk `Delete`, and bulk layer reassignment.
### Phase 3 — Undo/Redo History, Modify Tools, Linear Dimensions & HarfBuzz Text ✅
- **Undo/Redo Command Stack (`src/SpearCAD.Core/Commands/`):**
  - `ICommandAction`, `CommandHistoryManager` (`Ctrl+Z` Undo / `Ctrl+Y` or `Ctrl+Shift+Z` Redo).
  - Reversible actions: `AddEntitiesCommand`, `RemoveEntitiesCommand` (z-order preserving), `ReplaceEntitiesCommand`, `UpdateEntitiesCommand` (in-place `CopyStateFrom`), `AddLayerCommand`, `ChangeEntityLayerCommand`, `ToggleLayerFlagCommand`, `CompositeCommandAction`.
- **Core Modify Engines (`src/SpearCAD.Core/Modify/`):**
  - `GeometryTransformEngine`: `Translate`, `Rotate` (preserves `RectangleEntity` on 90° multiples, promotes off-axis to closed `PolylineEntity`), `Mirror` (reflects `ArcEntity` sweep, preserves legible `TextEntity`).
  - `OffsetEngine`: `Line`, `Rectangle` (inward/outward + collapse guard), and `Polyline` miter-join offsets (default `0.20 m` exterior / `0.10 m` interior).
  - `TrimEngine`: splits `LineEntity` or `RectangleEntity` (auto-converting a trimmed `RectangleEntity` into 4/5 `LineEntity` segments) between intersecting geometry across visible layers.
- **Architectural Annotations (`src/SpearCAD.Core/Entities/` & `src/SpearCAD.App/Rendering/`):**
  - `DimensionEntity` (`Aligned`, `Horizontal`, `Vertical`) with extension lines, 45° architectural ticks, upright parallel metric labels (`3.50 m`), and 3 dynamic grips.
  - `TextEntity` shaped and measured via `TextShapingService` (`SkiaSharp.HarfBuzz` `SKShaper` + Arabic-capable typeface fallback) for connected Arabic room labels (`غرفة النوم`, `المطبخ`), French, and English labels.
- **Interactive Tools, Dialogs & UI (`src/SpearCAD.App/`):**
  - `OffsetTool`, `MoveTool`, `CopyTool`, `RotateTool`, `MirrorTool`, `TrimTool`, `DimensionTool`, `TextTool`, plus `TextInputDialog` & `MirrorConfirmDialog` (EN/FR/AR + RTL) and contextual tool options bar.
- **Automated Tests (`tests/SpearCAD.Tests/`):**
  - Phase 1–2 tests (`GeometryPrimitivesTests`, `Matrix2DTests`, `EntityGeometryTests`, `DocumentAndSerializationTests`, `SelectionEngineTests`, `SnapEngineTests`) + Phase 3 tests (`CommandHistoryTests`, `OffsetEngineTests`, `TrimEngineTests`, `TransformAndAnnotationTests`) + Phase 4 tests (`SamplePlanGeneratorTests`, `LocalizationTests`).

### Phase 4 — Full Trilingual Support (EN/AR RTL/FR), Sample F2 Plan & PNG/SVG Export ✅
- **Trilingual UI, RTL Mirroring & Student Tooltips (`src/SpearCAD.App/`):**
  - Complete `en.json`, `ar.json` (Modern Standard Arabic + Algerian civil-engineering CAD terminology), and `fr.json` (French technical drawing terms) with verified 100% key parity.
  - Prominent **`EN | العربية | FR`** selector in the top header bar and dark-slate WPF `<Menu>` (`File`, `Edit`, `View`); `ar` dynamically flips `MainWindow.FlowDirection` to `RightToLeft` while locking `SpearCanvasControl` to `LeftToRight`.
  - Localized student tooltips (Tool Name + Shortcut + 1-sentence tip) on every toolbar button, layer toggle, and drafting aid, plus keyboard shortcuts (`Ctrl+N/O/S/Shift+S`, `F2`, and single-key drawing/modify shortcuts).
- **Sample Apartment Plan (`src/SpearCAD.Core/Samples/SamplePlanGenerator.cs`):**
  - **File → Open Sample: Small Apartment Plan (`F2`)** generates a `6.00 m × 8.00 m` 2-room flat (`Walls` `0.20 m` exterior / `0.10 m` partitions, `Doors_Windows` with five `0.90 m` door arcs and 4 double-glazed windows, `Dimensions`, and stacked Arabic/French/English room labels).
- **PNG & SVG Export (`src/SpearCAD.App/Export/` & `Dialogs/ExportOptionsDialog.xaml`):**
  - `CadExportService.ExportToPng` (high-resolution raster) and `CadExportService.ExportToSvg` (`SKSvgCanvas.Create` vector backend) with white-background print contrast adjustment and optional metric grid.

### v1.0.1 — Stabilization, BiDi & Workflow Polish Pass ✅
- **Critical Fixes:**
  - Fixed `MainViewModel.ExportPng` / `ExportSvg` so cancelling `ExportOptionsDialog` aborts export cleanly, and wrapped file Open, Save, SaveAs, ExportPng, and ExportSvg in `try/catch` with localized error surfacing (loading before clearing undo history on Open).
  - Updated `SpearCanvasControl.HandleViewportKeyDown` to prioritize `_isTypingDimension` before `Key.Space` and `Key.Delete`, allowing space-separated `W H` rectangle input and blocking accidental entity deletion while typing; moved renderer disposal from `OnUnloaded` to `MainWindow.Closed` with lazy re-creation.
  - Updated `GeometryTransformEngine.Rotate` on `DimensionEntity` to swap `Horizontal` ↔ `Vertical` on odd 90° multiples and switch to `Aligned` on non-orthogonal angles.
  - Updated `CadCanvasRenderer.DrawSnapMarker` to measure snap label widths via HarfBuzz `SKShaper` instead of unshaped `SKFont.MeasureText`.
- **Apartment Workflow & Localization:**
  - Extended `TrimEngine` to trim open and closed `PolylineEntity` segments (converting to `LineEntity` segments for reversible door/window cuts), as well as `CircleEntity` and `ArcEntity` (converting trimmed circles into `ArcEntity` segments with curved red hover previews and Circle–Circle / Circle–Arc / Arc–Arc `SnapEngine` intersection support).
  - Added UAX #9-aligned BiDi directional run segmentation in `TextShapingService` so mixed Arabic RTL + digits/Latin LTR labels render accurately on the viewport and in PNG/SVG export.
  - Localized all Properties inspector labels (`Prop_Corner`, `Prop_Vertices`, `Prop_Closed`, `Prop_Open`, `Prop_TotalLength`, `Prop_Center`, `Prop_Sweep`, `Prop_ArcLength`, and `DimensionMode`) across `en.json`, `fr.json`, and `ar.json` with live refresh on `SetLanguage`.
- **Rendering Performance & Tests:**
  - Cached all `SKPathEffect` dash instances in `CadCanvasRenderer` (disposed in `Dispose()`), cleared `_strokePaint.PathEffect = null` immediately after each dashed draw, and cached/froze `LayerItemViewModel.SwatchBrush`.
  - Retargeted `SpearCAD.Tests` to `net10.0-windows` (referencing `SpearCAD.App`) and added `AppViewModelAndRenderingTests.cs` alongside `DimensionEntity` rotation and `PolylineEntity` trim regression tests.

### Phase 6 (v1.1a) — Layer Manager, Classroom Light Canvas, Offset Presets & 1AS Terminology ✅
- **Full Layer Manager & Commands (`src/SpearCAD.Core/Commands/` & `src/SpearCAD.App/Dialogs/`):**
  - Added reversible `UpdateLayerCommand` (renames propagate to entities & `ActiveLayerName`; guards Layer `"0"` and duplicates) and `RemoveLayerCommand` (protects Layer `"0"`, supports confirmed reassignment of entities to `"0"`, and restores original index on Undo).
  - Built localized `LayerPropertiesDialog` (name validation, 12-swatch color grid + adaptive toggle, `Continuous`/`Dashed`/`Center` visual line-type previews, and `0.15–0.50 mm` line weights).
  - Wired `+ Layer`, row Edit (`✎`) / Delete (`×`) buttons, and a top-toolbar Active Layer dropdown in `MainWindow`.
- **Classroom Light / Dark Canvas (`MainViewModel`, `SpearCanvasControl`, `CadCanvasRenderer`):**
  - Added `IsLightCanvas` toggle (`View` menu + top bar button) reusing `AdjustColorForBackground` and print-grid contrast with projector-safe axes, guides, snap markers, and crosshair colors.
- **Offset Presets & Algerian 1AS Terminology:**
  - Added `0.30 m` (Double Wall) and `0.15 m` (Interior Wall) presets alongside `0.20 m` and `0.10 m`.
  - Refined `ar.json` and `fr.json` labels/tooltips with Algerian 1AS Civil Engineering terms (`منسوخ (طبقة)`, `الإرساء (ACCROBJ)`, `الاستقامة (ORTHO)`, `تقليص (Ajuster)`, `تحريك (Déplacer)`, `مسح (Effacer)`).

### Phase 7 (v1.1b) — Hatching, Lightweight Grouping & Area/Centroid Inspector ✅
- **Core Geometry, Hatch Entity & Group Command (`src/SpearCAD.Core/`):**
  - Added `NormalizeDegrees`, `ComputePolygonSignedArea`, `ComputePolygonArea`, `ComputePolygonCentroid`, and `IsPointInPolygon` in `GeometryMath.cs`.
  - Added `HatchPattern` (`Solid`, `Diagonal45`, `CrossGrid`) and `HatchEntity : CadEntity` (`[JsonDerivedType(typeof(HatchEntity), "hatch")]`) supporting closed polygon and circular boundaries, `Area`, `Centroid`, `HitTest`, grips, `Clone`, and `CopyStateFrom`.
  - Added nullable `Guid? GroupId` to `CadEntity` (persisted in `.spearcad` JSON and copied in `CopyMetadataTo`/`CopyMetadataFrom`) plus reversible `SetEntityGroupCommand`.
  - Added `Area` and `Centroid` properties to `RectangleEntity`, `CircleEntity`, and `PolylineEntity` (`null` centroid / `0` area when open).
  - Updated `SelectionEngine` (`HatchEntity` box intersection + `ExpandGroup` / `ExpandGroups`), `SnapEngine` (`HatchEntity` center/endpoint/quadrant snaps), `GeometryTransformEngine` (`HatchEntity` `Translate`/`Rotate`/`Mirror` with `PatternAngleDegrees` updates, `GroupId` preservation on `RectangleEntity` rotation/mirror, and fresh `GroupId` remapping on `keepOriginals: true`), and `TrimEngine` (`GroupId` preservation on sub-segments/arcs).
- **Renderer, Tools, UI & Localization (`src/SpearCAD.App/`):**
  - Added clipped `SKPath` rendering for `HatchEntity` (`Solid`, `Diagonal45`, `CrossGrid`) in `CadCanvasRenderer` with a 400-line safety cap, selection glow, translucent hover previews, and dark/light/white-export print contrast.
  - Added `HatchTool` (`H`, `DynamicInputMode.HatchSpacing`, smallest-area nested boundary picking) and contextual options bar (`Solid` | `45°` | `Grid` + spacing input).
  - Wired group-aware selection/toggling in `SelectTool` and `ModifyToolHelper`, plus `Edit → Group (Ctrl+G)` / `Ungroup (Ctrl+Shift+G)` in `MainViewModel` and `MainWindow`.
  - Added localized `Area` (`m²`), `Centroid`, and `Pattern` readouts in the Properties inspector (wrapped in a `ScrollViewer`) with 100% key parity across `en.json`, `fr.json`, and `ar.json`.
  - Added `tests/SpearCAD.Tests/HatchAndGroupingTests.cs` (8 new tests covering JSON round-trip, concave/circle hit-test, Area/Centroid, transforms, group Undo/Redo & copy remapping, nested boundary pick, localization, and PNG/SVG export).

### Phase 8 (v1.1c) — Extend Tool, Bidirectional/3-Point Arc, Chained Dimensions & Centered Axis Text ✅
- **Extend Engine & Tool (`src/SpearCAD.Core/Modify/ExtendEngine.cs` & `src/SpearCAD.App/Tools/ExtendTool.cs`):**
  - Added ray intersection helpers (`TryIntersectRayWithSegment`, `IntersectRayWithCircle`, `IntersectRayWithArc`) and 3-point circumcircle solver (`TryComputeArcFromThreePoints`) in `GeometryMath.cs`.
  - Built `ExtendEngine` casting from the closer endpoint of an unlocked visible `LineEntity` to the nearest visible boundary (`Line`, `Rectangle`, `Polyline`, `Circle`, `Arc`), skipping already-touching hits.
  - Built `ExtendTool` (`X` shortcut) with a green dashed hover preview (`IDrawingTool.HighlightedExtendSegment`) and reversible `UpdateEntitiesCommand` commits.
- **Bidirectional & 3-Point `ArcTool` (`src/SpearCAD.App/Tools/ArcTool.cs`):**
  - Added `ArcCreationMode` (`CenterStartEnd`, `ThreePoint`) and `IsClockwise` toggle (`Tab` key flips CCW ↔ CW live without moving WPF focus) in the contextual options strip.
- **Chained Dimensions & Centered Axis Text (`DimensionEntity`, `DimensionTool`, `TextEntity`, `TextInputDialog`, `TextShapingService`):**
  - Added `DimensionEntity.ShowUnitSuffix` (default `false` for clean numbers like `3.90`, opt-in `"m"` checkbox) and `DimensionTool.IsChainMode` (`C` key / toggle) to chain facade dimensions seamlessly along the same alignment line.
  - Added `TextAlignment` (`Left`, `Center`) to `TextEntity`, `TextInputDialog`, and `CadCanvasRenderer`/`TextShapingService` (horizontal + vertical cap-height centering for axis bubbles `1`, `2`, `A`, `B`).
- **Automated Tests & Localization:**
  - Added 16 new keys with 100% parity across `en.json`, `fr.json`, and `ar.json`.
  - Updated `TransformAndAnnotationTests.cs` & `SamplePlanGeneratorTests.cs` for `ShowUnitSuffix = false`, and added `tests/SpearCAD.Tests/Phase8Tests.cs` (6 new tests).

### Phase 9 (v1.2a) — Vector Toolbar Icons, Pan/Zoom Buttons & Trilingual Command Line ✅
- **Vector Icons & School-Lab Navigation (`src/SpearCAD.App/Resources/Icons.xaml`, `SpearTheme.xaml`, `PanTool.cs`):**
  - Added 27 crisp 16×16 stroke-based WPF `Geometry` icons merged via `App.xaml` and rendered automatically via `Tag` bindings in `ToolbarButtonStyle` / `ToolToggleButtonStyle` (clean RTL mirroring in Arabic).
  - Added `PanTool` (`P`, left-drag panning) and explicit **Pan**, **Zoom +**, and **Zoom -** toolbar buttons (`View` menu entries included) for lab PCs without working scroll wheels.
- **Trilingual Command Line (`src/SpearCAD.App/Commands/CommandParser.cs`, `MainWindow.xaml`, `MainViewModel.cs`):**
  - Added a collapsible single-line Command Bar (`سطر الأوامر`) docked directly above the bottom status bar with an expandable 2-line rolling history readout (`▲/▼`), `Up`-arrow recall, and automatic focus return to `SpearCanvasControl` on `Enter`/`Escape`.
  - Built `CommandParser` supporting English, French (accented & unaccented), and Arabic (including multi-word `خط متعدد` and Alef variants) aliases across Draw, Modify, View, History, and Grouping commands.
  - Added 14 new trilingual keys with 100% parity across `en.json`, `fr.json`, and `ar.json`, plus `tests/SpearCAD.Tests/Phase9Tests.cs` (80 test cases).

### Phase 10 (v1.2b) — Scaled Architectural PDF Export (`Cartouche`) & 1AS `Logement` Sample ✅
- **Scaled Architectural PDF Export (`src/SpearCAD.App/Export/` & `Dialogs/PdfExportDialog.xaml`):**
  - Added `PdfPaperSize` (`A4`, `A3`), `PdfOrientation` (`Landscape`, `Portrait`), `PdfScaleMode` (`FitToPage`, `1:50`, `1:100`, `1:200`), `PdfTitleBlockLabels`, and `PdfExportOptions`.
  - Added `CadExportService.ComputePdfLayout` and `ExportToPdf` using native `SKDocument.CreatePdf(...)` (zero extra dependencies) with exact metric-to-PDF-point conversion (`1 mm = 72 / 25.4 pt`), crisp clipped drawing bounds, architectural outer frame, and a 3-row Algerian `Cartouche` (Title, Lycée, Class, Student, Scale, Date) shaped with `TextShapingService` for Arabic/French/English.
  - Added `ViewportCamera.SetView`, optional `strokeScale`/`clearBackground` on `CadCanvasRenderer.RenderForExport`, and lowered PDF dimension font clamp to `6f`.
  - Added localized `PdfExportDialog` and `File → Export to PDF (Scaled Sheet)...`.
- **Built-In 1AS Practical Course Sample (`SamplePlanGenerator.Create1ASLogementPlan()`):**
  - Models the `8.10 × 8.60 m` (axis-to-axis) / `8.40 × 8.90 m` (exterior) Algerian 1AS Civil Engineering practical exercise across `AXES` (`Center` dash-dot + centered bubbles `1, 2, 3, A, B, C`), `Poteaux` (9 grouped `0.30 × 0.30 m` adaptive solid-hatched columns), `Murs` (`0.30 m` double exterior walls with cavity lines + `0.15`/`0.10 m` interior partitions with openings), `Menuiserie` (5 grouped `0.80`/`0.90 m` doors + 5 windows), `Cotation` (clean chained `3.90`, `4.20`, `8.40` and `4.00`, `4.60`, `8.90`), and `Texte` (centered room labels).
  - Exposed both samples under `File → Open Sample`.
- **Automated Tests & Localization:**
  - Added 25 new trilingual keys with 100% parity across `en.json`, `fr.json`, and `ar.json`, plus `tests/SpearCAD.Tests/Phase10Tests.cs` (4 new tests).

### Phase 11 (Bundle 1 — Stability, Data Safety, Input/Shortcuts & Layer Guards) ✅
- **Core Dirty Tracking, Atomic Save & Defensive Loading (`src/SpearCAD.Core/`):**
  - Added `IsDirty` / `MarkClean()` tracking to `CommandHistoryManager` (returns clean when undoing back to the saved action; invalidates marker when branching from an undone state).
  - Upgraded `SpearCadSerializer.SaveToFile` / `SaveToFileAsync` to atomic temp-file writes (`File.Move(..., overwrite: true)`) with cleanup on error.
  - Hardened `CadDocument.EnsureDefaultLayerConsistency()` against null lists/items, whitespace/duplicate layer names, and empty/duplicate entity `Guid` IDs; trimmed layer names in `AddLayer`.
  - Converted `FormatException` in `CadColorJsonConverter.Read` into standard `JsonException`.
- **Staged Escape, Shortcut Alignment, Mouse Capture & Dynamic Input (`src/SpearCAD.App/`):**
  - Added `HasActiveOperation` and `NeedsMouseCapture` to `IDrawingTool`, enabling 4-stage `Escape` cancellation (clear typed buffer → cancel active tool stroke → exit tool to `Select` → clear selection).
  - Extracted `Controls/DynamicInputParser.cs` (fixing `"4,3"` → `4 × 3` in `WidthAndHeight` mode, `"4.20, 3.50"`, and mode-specific separator filtering).
  - Fixed `SpearCanvasControl` mouse capture (captured only after `OnMouseDown` when `NeedsMouseCapture` is true, and released before modal dialogs), applied typed `Offset`/`Hatch` values on click, added `ModifierKeys` guards, enabled `+`/`-` zoom hotkeys, removed duplicate bubbling keyboard handlers, added `ReleaseHeldSpace()` on window deactivation, and froze static overlay brushes.
  - Removed the unsafe global `F2` sample-load shortcut, added `Shift+P` for `Pan`, allowed `Ctrl+N/O/S/Shift+S` inside `CommandLineBox`, skipped `Space` hijacking on `ButtonBase`, wired `Closing` unsaved-changes confirmation, and added RTL `MessageBoxOptions` for Arabic dialogs.
- **ViewModel, Layer Guards & Caret-Safe Numeric Options:**
  - Added `UnsavedChangesChoice`, `IsDirty` `*` indicator in `WindowTitle`, and `ConfirmDiscardUnsavedChanges()` across `NewDocument`, `OpenDocument`, `OpenSampleApartment`, `OpenSample1ASLogement`, and window close.
  - Pruned hidden-layer entities from `SelectedEntities` in `SyncAfterHistoryChange()`, blocked hidden-layer grip dragging/modifying/deleting/grouping, prevented lock bypasses in `SelectedEntityLayerName`, `PolylineTool.FinishPolyline`, `OffsetTool`, and `DeleteLayer`, and cancelled active tools on layer flag/delete/delete-selected changes.
  - Fixed caret-fighting reformatting in `OffsetDistanceText` / `HatchSpacingText` (raw text preserved while typing; formatted on `LostFocus`/`Enter`) and negative modulo in `AddLayer` when `Layers.Count == 0`.
  - Wrapped `LocalizationService.LoadLanguage` in `try/catch` with safe fallback; added `Dialog_Unsaved_Title`, `Dialog_Unsaved_Message`, and `Error_CannotDeleteLockedLayer`, and aligned `Tip_Pan` (`Shift+P / Space`) and `Tip_Polyline` (`P · Cmd: PL`) across `en.json`, `fr.json`, and `ar.json`.
- **Automated Tests:** Added `tests/SpearCAD.Tests/Bundle1StabilityTests.cs` (19 new tests; **179 / 179** passing).

### Phase 12 (Bundle 2 — UI/UX Overhaul, Full Dark Theme, RTL Polish & PDF Export Upgrade) ✅
- **Compact Engineering Layout (`src/SpearCAD.App/MainWindow.xaml` & `.cs`):**
  - Resized default window to `1220×700` (`MinWidth="920" MinHeight="580"`) to fit `1366×768` and `1280×720` classroom screens without clipping the command/status bars.
  - Replaced the wrapping multi-row top toolbar with a compact **2-column vertical drafting tool rail** (`Select`/`Pan`, `Draw`, `Modify`, `Annotation`), a clean single-row action bar, quick classroom header buttons (`1AS Plan`, `PDF`, Sun/Moon light canvas toggle), a wrappable contextual options bar (`WrapPanel`), and a **resizable & collapsible Layers/Properties inspector** (`GridSplitter` + `ToggleInspector`).
  - Added status-bar alert highlighting (`IsStatusAlert`) and full `ToolTip` on `ActiveToolPrompt`; replaced `V`/`L`/`✎`/`×` glyphs in layer rows with crisp vector icons (Eye/EyeOff, Lock/Unlock, Edit, separated Delete with danger hover).
- **Complete Dark Theme, Vector Icons & Window Chrome (`Themes/SpearTheme.xaml`, `Themes/WindowChromeHelper.cs`, `Resources/Icons.xaml`):**
  - Added global dark `ComboBox`/`ComboBoxItem` and slim `ScrollBar` styles; fixed `DarkMenuItemStyle` with checkmarks for checkable items, submenu chevrons, `Placement="Right"` for nested submenus, and LTR `InputGestureText`; added `CompactRailToolStyle`, `LayerDangerActionButtonStyle`, keyboard focus outlines, and higher contrast.
  - Replaced `Icon_Pan` with an open-hand glyph distinct from `Icon_Move`, added `Icon_SpearLogo`, `Icon_Eye`/`EyeOff`, `Icon_Lock`/`Unlock`, `Icon_Edit`, `Icon_SidebarToggle`, `Icon_Sun`/`Moon`, `Icon_Pdf`, `Icon_Sample`, `Icon_Group`/`Ungroup`, and `Icon_ChevronUp`/`Down`.
  - Added `WindowChromeHelper` applying a cached geometric SpearCAD window icon and Windows 10/11 immersive dark title bar across `MainWindow` and all 5 dialogs.
- **Light Canvas Cohesion, `TextAlignment.Right`, Arabic Command Normalization & Dialog Polish:**
  - Updated `SpearCanvasControl` and `CadCanvasRenderer` with high-contrast Light Canvas overlay/glow/snap pill styling and viewport-clamped snap tooltips.
  - Added `TextAlignment.Right` across `TextEntity`, `TextShapingService`, `CadCanvasRenderer`, and `TextInputDialog` (with 3 styled toggle pills + inline empty-text validation).
  - Upgraded `CommandParser.Normalize` to normalize Arabic Alef variants, Ta Marbuta (`ة→ه`), Alef Maksura (`ى→ي`), harakat, and tatweel, and added `"تناظر"` and `"ترقيم"` aliases.
  - Upgraded `LayerPropertiesDialog` color swatches to keyboard-focusable `Button`s with tooltips, localized default layer prefix, added Layer `"0"` protection tooltip, and added `Key.O` support to `MirrorConfirmDialog`.
  - Fixed French/English PDF defaults (`Pdf_DefaultClass`, `Pdf_DefaultDrawingTitle`, `Pdf_Label_*`), unified `Tip_Offset` across all 3 languages, added 15 new trilingual keys with 100% parity, and cleared stale banners on `SetLanguage`.
- **User Preferences & PDF Live Preview / RTL Cartouche (`Services/AppSettingsService.cs`, `Export/CadExportService.cs`, `Dialogs/PdfExportDialog.xaml`):**
  - Added `AppSettingsService` storing language, light canvas toggle, and PDF Cartouche fields atomically in `%LocalAppData%\SpearCAD\settings.json`.
  - Added `PdfExportOptions.IsRtl`, `CadExportService.EvaluatePdfFit`, auto-shrinking Cartouche text, RTL cell alignment, and Row 1 clipping.
  - Upgraded `PdfExportDialog` with a **live miniature sheet layout preview** and color-coded fit/overflow/Cartouche-overlap warning banner.
- **Automated Tests:** Added `tests/SpearCAD.Tests/Bundle2UiAndExportTests.cs` (12 new tests; **191 / 191** passing).

### Phase 13 (Bundle 3 — Core Math/Modify Fixes, Command Reliability, BiDi, Export Scaling & Performance) ✅
- **Geometry Precision & Entity Guards (`src/SpearCAD.Core/Geometry/`, `Entities/`):**
  - Translated `GeometryMath.TryComputeArcFromThreePoints` relative to `start` with scale-aware collinearity checks (eliminates catastrophic cancellation at UTM coordinates); normalized ray direction and rejected zero-length rays in `IntersectRayWithCircle`.
  - Hardened `BoundingBox2D.IsEmpty`, `FromPoint`, `FromPoints`, and `Union` against `NaN`/`Infinity`.
  - Guarded entity setters against `NaN`/`Infinity` (`Rectangle`, `Circle`, `Arc`, `Dimension`, `Text`, `Hatch`); auto-invalidated `TextEntity.MeasuredWidthWorld` on `Content`/`TextHeight` changes; prevented `ArcEntity` grip collapse from exploding to `360°` and clamped `ArcLength`; expanded `DimensionEntity` bounding box and `HitTest` to cover the rotated label text width.
- **Modify, Selection & Snap Engine Fixes (`Modify/`, `Selection/`, `Snapping/`, `ArcTool.cs`):**
  - Updated `GeometryTransformEngine.Mirror` to swap `DimensionEntity` `Horizontal ↔ Vertical` on 45°/135° axes (`Aligned` on oblique axes), preserve `RectangleEntity` on 45°/135° mirror axes, and deduplicate `originals` on in-place transforms.
  - Preserved `GroupId` and rejected center clicks in `TrimEngine.TryTrimCircle`; added sector-based trimming for full-`360°` `ArcEntity` and skipped zero-length edges in `TryExtractClickedRectangleEdge`.
  - Upgraded `OffsetEngine.TryOffsetPolyline` for closed polygons using `IsPointInPolygon` + signed area orientation, plus flipped-edge-direction and self-intersection collapse detection.
  - Hardened `ArcTool` against center/collinear clicks in Center-Start-End mode and preserved points 1–2 on collinear 3-point clicks.
  - Updated `SelectionEngine.TextIntersectsBox` to detect Crossing boxes strictly inside text bounds and prevented `ExpandGroup` from returning locked/hidden fallback entities.
  - Fixed adjacent `PolylineEntity` skip and exact-`basePoint` Ortho+Grid snap in `SnapEngine`; added **aperture-box spatial pre-filtering** and cached circle/arc bounding boxes before pairwise intersection checks.
- **Undo/Redo Reliability & Bounded History (`src/SpearCAD.Core/Commands/`):**
  - Fixed `UpdateLayerCommand.Undo` to only restore `ActiveLayerName` on actual renames and deferred snapshot capture to `Execute()`.
  - Deferred live index/entity snapshots to `Execute()` in `RemoveEntitiesCommand`, `ReplaceEntitiesCommand`, and `RemoveLayerCommand`; tracked actually-added items in `AddEntitiesCommand` / `AddLayerCommand`.
  - Added reverse rollback on exception in `CompositeCommandAction.Execute()`.
  - Upgraded `CommandHistoryManager` to peek-before-pop semantics with `MaxHistoryDepth = 250` (`LinkedList` eviction).
- **BiDi Shaping, Export Scaling & Runtime Performance (`src/SpearCAD.App/`):**
  - Fixed `TextShapingService` Arabic punctuation/decimal classification (`٫`, `٬`, `٪`, `،`, `؛`, `؟`), reversed/mirrored pure-neutral odd-level slices (e.g., `"غرفة (12)"` → `(12) غرفة`), expanded bracket resolution to `{}`/`<>`, protected `SKTypeface.Default` from disposal (`_ownsTypeface`), and added `SKFont`/`SKPaint` caching.
  - Lowered `ViewportCamera.MinExportZoom` to `0.05` for large site PDFs.
  - Updated `CadCanvasRenderer` with reusable scratch collections, O(L) per-frame layer dictionary, viewport bounding-box culling, and export-aware stroke/dimension-font scaling; added `null` checks, pre-export text width measurement, and resolution-proportional `strokeScale` in `CadExportService`.
  - Implemented `IDisposable` and eliminated redundant move redraws in `SpearCanvasControl`; switched `MainViewModel.SyncAfterHistoryChange` to in-place `SyncFromModel()` layer updates and converted PNG/SVG/PDF exports to non-blocking `async` commands over detached document snapshots.
- **Automated Tests:** Added `tests/SpearCAD.Tests/Bundle3CoreAndPerfTests.cs` (6 multi-assertion regression suites; **197 / 197** passing).

### Phase 14A (Bundle 4 — Wave 4A: Engineering Modify Tools, NF P 02-001 Hatching & Auto-Boundary) ✅
- **Pure Core Modify Engines (`src/SpearCAD.Core/Modify/`):**
  - `FilletChamferEngine`: `TryFillet` (supports `R = 0` sharp corner cleanup + positive radius tangent `ArcEntity`) and `TryChamfer` (symmetric/asymmetric `D1`/`D2` bevel `LineEntity`) with atomic Undo/Redo commands and locked/hidden layer guards.
  - `GeometryTransformEngine.Scale`: uniform scaling around a base point across all 8 entity types (`PatternSpacing`/`TextHeight` scaled with safe floors); updated `Mirror` hatch angle reflection for new NF P 02-001 patterns.
  - `StretchEngine`: crossing-window vertex-level stretch (preserving axis-aligned `RectangleEntity` on single-edge orthogonal stretch, promoting diagonal/corner stretches to closed `PolylineEntity`).
  - `ArrayEngine`: Rectangular (`rows × columns`, max 500 items) and Polar (`360°`/partial angle, optional `rotateItems`) with per-instance `GroupId` remapping and shared preview builders.
  - `ExplodeJoinEngine`: `TryExplode` (`Rectangle`/`Polyline`/`Hatch` → `Line`/`Circle`) and `TryJoin` (contiguous `Line`/open `Polyline` chaining with automatic loop closing and collinear simplification).
  - `HatchBoundaryFinder`: planar face extraction (`BHATCH`-style) splitting intersecting segments, pruning degree-1 spurs, casting `+X` ray with jitter fallback, and walking the minimal CCW interior face enclosing the clicked seed point.
- **NF P 02-001 Civil Engineering Hatching (`HatchEntity` + `CadCanvasRenderer` + `HatchTool`):**
  - Extended `HatchPattern` with `ReinforcedConcrete`, `PlainConcrete`, `Brick`, `Earth`, and `Insulation` (preserving existing enum names for `.spearcad` compatibility).
  - Implemented deterministic world-space vector rendering in `CadCanvasRenderer` (with export scaling and iteration caps) and auto-boundary detection + `AngleDegrees` support in `HatchTool`.
- **Interactive Tools, UI, Shortcuts & Trilingual Localization (`src/SpearCAD.App/`):**
  - Added `FilletTool`, `ChamferTool`, `ScaleTool`, `StretchTool`, and `ArrayTool`; generalized `IDrawingTool.ActiveMarquee` so `StretchTool` renders the green Crossing marquee; extended `DynamicInputMode` & `DynamicInputParser` (`FilletRadius`, `ChamferDistance`, `ScaleFactor`).
  - Added 7 vector icons (`Icons.xaml`), Modify tool-rail entries, `Edit` menu & toolbar buttons (`Explode`/`Join`), contextual option panels (`Fillet`, `Chamfer`, `Array`, upgraded NF P 02-001 `Hatch` ComboBox + spacing + angle), canvas shortcuts (`F`, `Shift+F`, `S`, `Shift+S`, `Shift+A`, `Shift+X`, `J`), `CommandParser` EN/FR/AR aliases, and 100% key parity across `en.json`/`fr.json`/`ar.json`.
- **Automated Tests:** Added `tests/SpearCAD.Tests/Bundle4AModifyAndHatchTests.cs` (**234 / 234** total passing, `0 Warning(s), 0 Error(s)`).

### Phase 14B (Bundle 4 — Wave 4B: DXF R12/R2000, Métré Summary & Trilingual Help) ✅
- **Pure Core DXF Serializer (`src/SpearCAD.Core/Serialization/DxfSerializer.cs`):**
  - Zero-dependency ASCII DXF R2000 (`AC1015`, `$INSUNITS=6` meters, UTF-8 no BOM) exporter with atomic temp-file save and flexible R12/R2000+ importer returning `DxfImportResult(Document, ImportedEntityCount, SkippedEntityCount)`.
  - Round-trips `LTYPE`, `LAYER` (ACI + TrueColor `420`, visibility sign, lock flag, line weight), `LINE`, `LWPOLYLINE` (including `Rectangle`), R12 `POLYLINE+VERTEX+SEQEND`, `CIRCLE`, `ARC` (automatic CW→CCW angle normalization), `TEXT`/`MTEXT`, `DIMENSION`, and `HATCH` (polygon & circular loops + NF P 02-001 pattern mapping), skipping unsupported entities safely.
- **Quantity Takeoff Engine (`src/SpearCAD.Core/Analysis/QuantityTakeoffEngine.cs`):**
  - Per-layer aggregation of entity counts, linear lengths (`m`), closed-shape areas (`m²`), and hatched areas (`m²`) kept strictly separate to prevent double-counting.
  - RFC-4180 CSV exporter saving with UTF-8 BOM for clean Arabic/French Excel display.
- **Pedagogical Dialogs, Menus, Icons, Shortcuts & Localization (`src/SpearCAD.App/`):**
  - `Dialogs/MetreSummaryDialog.xaml(.cs)`: dark-themed KPI cards, RTL-safe per-layer table, Copy Summary to clipboard, and localized CSV export.
  - `Dialogs/HelpDialog.xaml(.cs)`: 3-tab dark-themed reference (`Keyboard Shortcuts`, `Trilingual Command Line EN/FR/AR`, `Quick Guide 1AS`).
  - Added `Tools` & `Help` menus, `File → Import/Export DXF...`, quick `Métré` & Help buttons, `F1` shortcut, `Icon_Dxf`/`Icon_Metre`/`Icon_Help`, `CommandParser` aliases (`METRE`/`متري`, `HELP`/`مساعدة`), `MainViewModel` async `ExportDxfCommand` + unsaved-changes-guarded `ImportDxfCommand`, and 100% key parity across `en.json`/`fr.json`/`ar.json`.
- **Automated Tests:** Added `tests/SpearCAD.Tests/Bundle4BDxfAndPedagogyTests.cs` (**251 / 251** total passing, `0 Warning(s), 0 Error(s)`).

### Phase 15 — Drafting UX Fixes (Circle R/Ø Input, Polyline Start-Snap & Auto-Close, Arc Numeric Input & Arabic-Indic Digits) ✅
- **SnapEngine Active Draft Support (`src/SpearCAD.Core/Snapping/SnapEngine.cs`):** Added optional `extraSnapPoints` parameter to `ResolvePoint` and `FindBestObjectSnap` so in-progress draft vertices (like `PolylineTool`'s start vertex) participate in `Endpoint` OSNAP with the green square marker.
- **Dynamic Input & Arabic-Indic Digits (`DynamicInputInfo`, `DynamicInputParser`, `SpearCanvasControl`):**
  - Added `CircleRadius` (`R`) and `CircleDiameter` (`Ø`) dynamic input modes, initialized `_cursorScreen` on `OnCanvasMouseDown`, and added `FilletRadius`/`ChamferDistance` pre-click auto-commit.
  - Normalized Arabic-Indic digits (`٠..٩`, `۰..۹`) and Arabic decimal separator (`٫`) across all numeric input modes.
- **Tool Upgrades (`CircleTool`, `PolylineTool`, `ArcTool`):**
  - `CircleTool`: defaults to `Radius (R)` with live numeric input (`Enter`) and AutoCAD-style `D`/`R` key toggle (plus contextual bar radio buttons) to switch between Radius and Diameter (`Ø`).
  - `PolylineTool`: exposes prior vertices via `DraftSnapPoints`, auto-closes without duplicate vertex on clicking or numerically closing onto the start vertex, adds `Backspace` last-vertex undo, and adds live contextual `Close (C)` / `Finish (Enter)` / `Undo Point` buttons.
  - `ArcTool`: supports numeric radius entry (Stage 1) and numeric sweep angle in degrees (Stage 2) in `CenterStartEnd` mode.
- **Automated Tests:** Added `tests/SpearCAD.Tests/Bundle5DraftingUxFixesTests.cs` (**263 / 263** total passing, `0 Warning(s), 0 Error(s)`).

---

## 4. Key Engineering Decisions & Invariants (How We Did It)

1. **Pure `SpearCAD.Core` Boundary:** `SpearCAD.Core` must never reference WPF, WinForms, or SkiaSharp. All math, hit-testing, selection boxes, snapping, layers, entities, and JSON serialization live in `SpearCAD.Core`.
2. **Coordinate System & Angle Sign Flip:**
   - World space is **Cartesian Y-up in meters**. Screen space is **Y-down in WPF DIPs**.
   - `SpearCanvasControl.OnPaintSurface` scales `SKCanvas` by `(e.Info.Width / ActualWidth, e.Info.Height / ActualHeight)` so all rendering and mouse hit-testing share exact DIPs while keeping HiDPI crispness (`IgnorePixelScaling="False"`).
   - Because Y is inverted on screen, `CadCanvasRenderer` negates `ArcEntity` angles when calling SkiaSharp: `startDeg = -RadiansToDegrees(arc.StartAngle)` and `sweepDeg = -RadiansToDegrees(arc.SweepAngle)`.
3. **SkiaSharp 3.x API Rule:** `SkiaSharp 3.119.0` marks `SKPaint.TextSize`, `SKPaint.Typeface`, and `SKCanvas.DrawText(string, float, float, SKPaint)` obsolete. Always use `SKFont` + `SKPaint` + `SKShaper` (`canvas.DrawShapedText(_shaper, ...)`), which also shapes Arabic ligatures properly and passes `TreatWarningsAsErrors=true`.
4. **`SpearCAD.App` TFM & Offline Package Note:**
   - `SkiaSharp.Views.WPF 3.119.0` ships modern assets targeting `net8.0-windows10.0.19041` (which needs `OpenTK 4.3.0`) and falls back to `net462` (`OpenTK 3.3.1`, cached locally) on unversioned `net10.0-windows`.
   - `SpearCAD.App.csproj` intentionally targets `net10.0-windows` with `<NoWarn>$(NoWarn);NU1701</NoWarn>` so the solution restores cleanly offline and builds with zero warnings.
5. **Snap Precedence & Layer Rules:**
   - `SnapEngine.ResolvePoint` precedence: **OSNAP (`F3`) > Ortho (`F8`) > Grid Snap (`F7`)**.
   - Locked layers cannot be selected, grip-edited, or deleted, **but remain snappable** (standard CAD drafting behavior). Invisible layers are neither selectable nor snappable.
6. **Grip Contracts:**
   - `LineEntity`: `[Start, End, Midpoint]` (3)
   - `RectangleEntity`: `[BottomLeft, BottomRight, TopRight, TopLeft]` (4 corners, normalized on opposite-corner flip)
   - `CircleEntity`: `[Center, East, North, West, South]` (5)
   - `ArcEntity`: `[StartPoint, MidPoint, EndPoint]` (3)
   - `PolylineEntity`: one grip per vertex (`N`)

---

## 5. Build, Test & Environment Notes

### Verified Baseline
- **Build:** `0 Warning(s), 0 Error(s)`
- **Tests:** **263 / 263 Passed** (`SpearCAD.Tests`)

### Commands (Windows PowerShell)
When running inside the Antigravity sandbox on this machine, set the `DOTNET_CLI_*` variables and `--disable-build-servers -p:UseSharedCompilation=false -m:1` to avoid registry telemetry / sentinel / named-pipe build-server issues:

```powershell
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:DOTNET_SKIP_FIRST_TIME_EXPERIENCE = '1'
$env:DOTNET_NOLOGO = '1'
$env:DOTNET_CLI_HOME = "$env:TEMP\dotnet-cli"

dotnet build SpearCAD.sln --no-restore --configuration Debug --disable-build-servers -p:UseSharedCompilation=false -m:1
dotnet test SpearCAD.sln --no-build --disable-build-servers -m:1 --verbosity normal
```

To launch the desktop app directly:
```powershell
dotnet run --project src/SpearCAD.App
```

*(If a future phase adds a new NuGet package while `api.nuget.org` is unreachable due to SSL interception/offline mode, check `%USERPROFILE%\.nuget\packages` first and restore offline using `--source "$env:USERPROFILE\.nuget\packages" -p:NuGetAudit=false`.)*

---

## 6. Roadmap — What We Want to Do Next

- [x] **Phase 1:** Solution structure, core math/layers/entities, `.spearcad` JSON, SkiaSharp 60fps viewport, basic drawing tools, Day-1 EN/FR/AR + RTL.
- [x] **Phase 2:** Selection modes (Single 6px, `Shift+Click`, Window/Crossing), direct Blue/Red grip editing, `SnapEngine` (6 OSNAP modes + `F3`/`F7`/`F8`), and Floating Dynamic Dimension Input.
- [x] **Phase 3:** Undo/Redo Command History (`ICommandAction` / `CommandHistoryManager`), Core Modify Tools (`Move`, `Copy`, `Rotate`, `Mirror`, `Offset`, `Trim`), Architectural Annotations (`DimensionEntity` with 45° ticks & `TextEntity` with `SkiaSharp.HarfBuzz` Arabic shaping).
- [x] **Phase 4:** Full Trilingual Support (`EN | العربية | FR` with live RTL mirroring & student tooltips), Small Apartment Sample (`F2`), and PNG/SVG Export with white-background print mode.
- [x] **v1.0.1 Stabilization Pass:** Critical export/input/lifecycle/dimension/snap fixes, `PolylineEntity` & `CircleEntity`/`ArcEntity` trimming, BiDi mixed-text shaping, localized Properties inspector, cached `SKPathEffect` & frozen `SwatchBrush`.
- [x] **Phase 6 (v1.1a):** Full Layer Manager Dialog (`UpdateLayerCommand` / `RemoveLayerCommand` / `LayerPropertiesDialog` + Active Layer dropdown), Classroom Light/Dark Canvas toggle, `0.30 m`/`0.15 m` wall offset presets, and Algerian 1AS terminology alignment (62 passing tests).
- [x] **Phase 7 (v1.1b):** Hatching (`HatchEntity` + `HatchTool` + clipped SkiaSharp viewport/PNG/SVG rendering), Lightweight Entity Grouping (`Guid? GroupId`, `SetEntityGroupCommand`, `Ctrl+G`/`Ctrl+Shift+G`, group-aware selection & copy remapping), and Area/Centroid Inspector readouts (70 passing tests).
- [x] **Phase 8 (v1.1c):** Extend tool (`Prolonger`, `X`), Bidirectional (`Tab`) & 3-Point `ArcTool`, Chained Dimensions (`C`) with clean unit-less architectural formatting (`ShowUnitSuffix = false`), and Centered Axis Text (`TextAlignment.Center`) (76 passing tests).
- [x] **Phase 9 (v1.2a):** Crisp 16×16 vector toolbar icons (`Resources/Icons.xaml`), explicit **Pan** / **Zoom +** / **Zoom -** school-lab buttons, and collapsible trilingual Command Line (`سطر الأوامر` + `CommandParser`) (156 passing tests).
- [x] **Phase 10 (v1.2b):** Scaled architectural PDF export (`SKDocument.CreatePdf`, A4/A3, `Fit`/`1:50`/`1:100`/`1:200`, Algerian `Cartouche` with HarfBuzz shaping) and built-in 1AS Practical Course `Logement` sample plan (160 passing tests).
- [x] **Phase 11 (Bundle 1 — Stability & Data Safety):** `IsDirty`/`MarkClean` unsaved-changes guard, atomic `.spearcad` save, defensive deserialization, 4-stage `Esc`, `DynamicInputParser`, shortcut alignment (removed `F2`, `Shift+P` Pan, `+`/`-` zoom), mouse-capture/dialog fix, hidden/locked layer guards, caret-safe numeric options, and RTL `MessageBox` (179 passing tests).
- [x] **Phase 12 (Bundle 2 — UI/UX Overhaul):** Vertical compact tool rail, full dark theme (`ComboBox`, `MenuItem` checkmarks/submenus, `ScrollBar`, `CheckBox`, `RadioButton`), resizable/collapsible sidebar, unified vector icons & app branding, improved Light Canvas mode, `TextAlignment.Right`, Arabic normalization in `CommandParser`, `AppSettingsService`, PDF live preview/warning & Cartouche RTL alignment (191 passing tests).
- [x] **Phase 13 (Bundle 3 — Core Math, BiDi & Performance):** UTM-safe 3-pt arc, ray normalization, `NaN` guards, `Mirror` dimension/rect fixes, `Trim` circle group & 360° arc, `Offset` closed-polygon orientation & collapse detection, `ArcTool` polish, `Selection`/`Snap` fixes & spatial culling, command deferred snapshotting/rollback/`MaxHistoryDepth`, Arabic decimal/bracket BiDi fixes & font caching, viewport culling, export scaling, in-place layer sync, and async exports (197 passing tests).
- [x] **Phase 14A (Bundle 4 — Wave 4A):** `Fillet/Chamfer` (`R = 0` + arc + bevel), `Scale/Stretch/Array` (rect & polar), `Explode/Join`, NF P 02-001 hatch patterns (`ReinforcedConcrete`, `PlainConcrete`, `Brick`, `Earth`, `Insulation`), auto-boundary wall-cavity `HatchBoundaryFinder`, UI/shortcuts/i18n (234 passing tests).
- [x] **Phase 14B (Bundle 4 — Wave 4B):** Pure ASCII `DXF` R12/R2000 import/export, Quantity Takeoff (`Métré` + CSV UTF-8 BOM), and built-in trilingual Help / Shortcut Cheat Sheet dialog (`F1`) (251 passing tests).
- [x] **Phase 15 (Drafting UX Fixes):** `CircleTool` numeric `R`/`Ø` input (`D`/`R` keys + contextual bar), `PolylineTool` start-vertex Endpoint snap, auto-close & `Backspace` undo, `ArcTool` numeric radius/angle input, and Arabic-Indic digit normalization (263 passing tests).

---

## 7. Handoff Maintenance Rule

At the end of every completed phase, update **Section 3 (Completed Phases & File Map)**, **Section 5 (Verified Baseline)**, and **Section 6 (Roadmap)** of this file so the next conversation always starts with exact ground truth.
