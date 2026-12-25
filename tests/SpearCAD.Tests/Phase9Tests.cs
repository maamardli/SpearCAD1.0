using SpearCAD.App.Commands;
using SpearCAD.App.ViewModels;
using SpearCAD.Core.Commands;
using SpearCAD.Core.Entities;
using SpearCAD.Core.Geometry;
using Xunit;

namespace SpearCAD.Tests;

public class Phase9Tests
{
    [Theory]
    [InlineData("l", ParsedCommandKind.SelectTool, "Line")]
    [InlineData("LINE", ParsedCommandKind.SelectTool, "Line")]
    [InlineData("rec", ParsedCommandKind.SelectTool, "Rectangle")]
    [InlineData("RECTANGLE", ParsedCommandKind.SelectTool, "Rectangle")]
    [InlineData("pl", ParsedCommandKind.SelectTool, "Polyline")]
    [InlineData("POLYLINE", ParsedCommandKind.SelectTool, "Polyline")]
    [InlineData("c", ParsedCommandKind.SelectTool, "Circle")]
    [InlineData("circle", ParsedCommandKind.SelectTool, "Circle")]
    [InlineData("a", ParsedCommandKind.SelectTool, "Arc")]
    [InlineData("h", ParsedCommandKind.SelectTool, "Hatch")]
    [InlineData("hatch", ParsedCommandKind.SelectTool, "Hatch")]
    [InlineData("t", ParsedCommandKind.SelectTool, "Text")]
    [InlineData("dim", ParsedCommandKind.SelectTool, "Dimension")]
    [InlineData("m", ParsedCommandKind.SelectTool, "Move")]
    [InlineData("co", ParsedCommandKind.SelectTool, "Copy")]
    [InlineData("ro", ParsedCommandKind.SelectTool, "Rotate")]
    [InlineData("mi", ParsedCommandKind.SelectTool, "Mirror")]
    [InlineData("o", ParsedCommandKind.SelectTool, "Offset")]
    [InlineData("tr", ParsedCommandKind.SelectTool, "Trim")]
    [InlineData("ex", ParsedCommandKind.SelectTool, "Extend")]
    [InlineData("p", ParsedCommandKind.SelectTool, "Pan")]
    [InlineData("s", ParsedCommandKind.SelectTool, "Select")]
    [InlineData("e", ParsedCommandKind.Delete, null)]
    [InlineData("erase", ParsedCommandKind.Delete, null)]
    [InlineData("z", ParsedCommandKind.ZoomExtents, null)]
    [InlineData("ZOOM", ParsedCommandKind.ZoomExtents, null)]
    [InlineData("zi", ParsedCommandKind.ZoomIn, null)]
    [InlineData("zo", ParsedCommandKind.ZoomOut, null)]
    [InlineData("u", ParsedCommandKind.Undo, null)]
    [InlineData("redo", ParsedCommandKind.Redo, null)]
    [InlineData("g", ParsedCommandKind.Group, null)]
    [InlineData("ug", ParsedCommandKind.Ungroup, null)]
    public void CommandParser_ParsesAllEnglishAliases_CaseInsensitive(
        string input,
        ParsedCommandKind expectedKind,
        string? expectedToolId)
    {
        Assert.True(CommandParser.TryParse(input, out ParsedCommand? cmd));
        Assert.NotNull(cmd);
        Assert.Equal(expectedKind, cmd!.Kind);
        Assert.Equal(expectedToolId, cmd.ToolId);
    }

    [Theory]
    [InlineData("ligne", ParsedCommandKind.SelectTool, "Line")]
    [InlineData("POLYLIGNE", ParsedCommandKind.SelectTool, "Polyline")]
    [InlineData("cercle", ParsedCommandKind.SelectTool, "Circle")]
    [InlineData("hachures", ParsedCommandKind.SelectTool, "Hatch")]
    [InlineData("texte", ParsedCommandKind.SelectTool, "Text")]
    [InlineData("cotation", ParsedCommandKind.SelectTool, "Dimension")]
    [InlineData("deplacer", ParsedCommandKind.SelectTool, "Move")]
    [InlineData("DÉPLACER", ParsedCommandKind.SelectTool, "Move")]
    [InlineData("copier", ParsedCommandKind.SelectTool, "Copy")]
    [InlineData("rotation", ParsedCommandKind.SelectTool, "Rotate")]
    [InlineData("miroir", ParsedCommandKind.SelectTool, "Mirror")]
    [InlineData("decaler", ParsedCommandKind.SelectTool, "Offset")]
    [InlineData("décaler", ParsedCommandKind.SelectTool, "Offset")]
    [InlineData("ajuster", ParsedCommandKind.SelectTool, "Trim")]
    [InlineData("prolonger", ParsedCommandKind.SelectTool, "Extend")]
    [InlineData("effacer", ParsedCommandKind.Delete, null)]
    [InlineData("rétablir", ParsedCommandKind.Redo, null)]
    [InlineData("sélection", ParsedCommandKind.SelectTool, "Select")]
    public void CommandParser_ParsesFrenchAliases_IncludingAccentedForms(
        string input,
        ParsedCommandKind expectedKind,
        string? expectedToolId)
    {
        Assert.True(CommandParser.TryParse(input, out ParsedCommand? cmd));
        Assert.NotNull(cmd);
        Assert.Equal(expectedKind, cmd!.Kind);
        Assert.Equal(expectedToolId, cmd.ToolId);
    }

    [Theory]
    [InlineData("خط", ParsedCommandKind.SelectTool, "Line")]
    [InlineData("مستطيل", ParsedCommandKind.SelectTool, "Rectangle")]
    [InlineData("خط متعدد", ParsedCommandKind.SelectTool, "Polyline")]
    [InlineData("خط   متعدد", ParsedCommandKind.SelectTool, "Polyline")]
    [InlineData("دائرة", ParsedCommandKind.SelectTool, "Circle")]
    [InlineData("قوس", ParsedCommandKind.SelectTool, "Arc")]
    [InlineData("تهشير", ParsedCommandKind.SelectTool, "Hatch")]
    [InlineData("نص", ParsedCommandKind.SelectTool, "Text")]
    [InlineData("أبعاد", ParsedCommandKind.SelectTool, "Dimension")]
    [InlineData("ابعاد", ParsedCommandKind.SelectTool, "Dimension")]
    [InlineData("تحريك", ParsedCommandKind.SelectTool, "Move")]
    [InlineData("نسخ", ParsedCommandKind.SelectTool, "Copy")]
    [InlineData("تدوير", ParsedCommandKind.SelectTool, "Rotate")]
    [InlineData("انعكاس", ParsedCommandKind.SelectTool, "Mirror")]
    [InlineData("إزاحة", ParsedCommandKind.SelectTool, "Offset")]
    [InlineData("ازاحة", ParsedCommandKind.SelectTool, "Offset")]
    [InlineData("تقليص", ParsedCommandKind.SelectTool, "Trim")]
    [InlineData("تمديد", ParsedCommandKind.SelectTool, "Extend")]
    [InlineData("مسح", ParsedCommandKind.Delete, null)]
    [InlineData("تراجع", ParsedCommandKind.Undo, null)]
    [InlineData("إعادة", ParsedCommandKind.Redo, null)]
    [InlineData("اعادة", ParsedCommandKind.Redo, null)]
    [InlineData("تجميع", ParsedCommandKind.Group, null)]
    public void CommandParser_ParsesArabicAliases_IncludingMultiWordAndAlefVariants(
        string input,
        ParsedCommandKind expectedKind,
        string? expectedToolId)
    {
        Assert.True(CommandParser.TryParse(input, out ParsedCommand? cmd));
        Assert.NotNull(cmd);
        Assert.Equal(expectedKind, cmd!.Kind);
        Assert.Equal(expectedToolId, cmd.ToolId);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("4.20")]
    [InlineData("4.20, 3.50")]
    [InlineData("unknown_xyz")]
    public void CommandParser_RejectsEmptyWhitespaceNumbersAndUnknownCommands(string? input)
    {
        Assert.False(CommandParser.TryParse(input, out ParsedCommand? cmd));
        Assert.Null(cmd);
    }

    [Fact]
    public void MainViewModel_ExecuteCommandLine_SwitchesToolsRunsActionsAndUpdatesHistory()
    {
        var vm = new MainViewModel();
        bool zoomInFired = false;
        bool zoomOutFired = false;
        vm.ZoomInRequested += (_, _) => zoomInFired = true;
        vm.ZoomOutRequested += (_, _) => zoomOutFired = true;

        // Tool switching via Arabic alias
        Assert.True(vm.ExecuteCommandText("خط"));
        Assert.Equal("Line", vm.ActiveToolId);
        Assert.Equal("خط", vm.LastSubmittedCommand);
        Assert.Equal(string.Empty, vm.CommandInputText);

        // Zoom events
        Assert.True(vm.ExecuteCommandText("zi"));
        Assert.True(zoomInFired);
        Assert.True(vm.ExecuteCommandText("zo"));
        Assert.True(zoomOutFired);

        // 2-line rolling history
        Assert.Contains("zi", vm.CommandHistoryLine1);
        Assert.Contains("zo", vm.CommandHistoryLine2);

        // Undo & Group via command line
        var l1 = new LineEntity(Point2D.Zero, new Point2D(2, 0));
        var l2 = new LineEntity(new Point2D(2, 0), new Point2D(2, 2));
        vm.ExecuteCommand(new AddEntitiesCommand(vm.Document, [l1, l2]));
        vm.UpdateSelection([l1, l2]);

        Assert.True(vm.ExecuteCommandText("G"));
        Assert.NotNull(l1.GroupId);
        Assert.Equal(l1.GroupId, l2.GroupId);

        Assert.True(vm.ExecuteCommandText("U"));
        Assert.Null(l1.GroupId);
        Assert.Null(l2.GroupId);

        // Unknown command reports cleanly without changing active tool
        Assert.True(vm.ExecuteCommandText("EX"));
        Assert.Equal("Extend", vm.ActiveToolId);
        Assert.False(vm.ExecuteCommandText("FOOBAR"));
        Assert.Equal("Extend", vm.ActiveToolId);
        Assert.Contains("FOOBAR", vm.CommandHistoryLine2);
    }
}
