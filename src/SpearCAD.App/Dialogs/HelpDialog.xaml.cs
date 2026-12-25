using System.Windows;
using SpearCAD.App.Localization;
using SpearCAD.App.Themes;

namespace SpearCAD.App.Dialogs;

public sealed record ShortcutHelpItem(string Action, string Shortcut);
public sealed record ShortcutHelpGroup(string Title, IReadOnlyList<ShortcutHelpItem> Items);
public sealed record CommandHelpRow(string En, string Fr, string Ar, string Description);

public partial class HelpDialog : Window
{
    public LocalizationService Loc { get; }
    public IReadOnlyList<ShortcutHelpGroup> ShortcutGroups { get; }
    public IReadOnlyList<CommandHelpRow> CommandRows { get; }

    public HelpDialog(LocalizationService localization)
    {
        Loc = localization;

        ShortcutGroups =
        [
            new ShortcutHelpGroup(Loc["Help_GroupDraw"],
            [
                new(Loc["Tool_Line"], "L"),
                new(Loc["Tool_Rectangle"], "R"),
                new(Loc["Tool_Polyline"], "P"),
                new(Loc["Tool_Circle"], "C"),
                new(Loc["Tool_Arc"], "A"),
                new(Loc["Tool_Hatch"], "H"),
                new(Loc["Tool_Dimension"], "D"),
                new(Loc["Tool_Text"], "Shift+T")
            ]),
            new ShortcutHelpGroup(Loc["Help_GroupModify"],
            [
                new(Loc["Tool_Move"], "M"),
                new(Loc["Tool_Copy"], "Shift+C"),
                new(Loc["Tool_Rotate"], "Shift+R"),
                new(Loc["Tool_Mirror"], "Shift+M"),
                new(Loc["Tool_Offset"], "O"),
                new(Loc["Tool_Trim"], "T"),
                new(Loc["Tool_Extend"], "X"),
                new(Loc["Tool_Fillet"], "F"),
                new(Loc["Tool_Chamfer"], "Shift+F"),
                new(Loc["Tool_Scale"], "S"),
                new(Loc["Tool_Stretch"], "Shift+S"),
                new(Loc["Tool_Array"], "Shift+A"),
                new(Loc["Action_Explode"], "Shift+X"),
                new(Loc["Action_Join"], "J"),
                new(Loc["Action_Delete"], "Del")
            ]),
            new ShortcutHelpGroup(Loc["Help_GroupViewAids"],
            [
                new(Loc["Tool_Pan"], "Shift+P / Space"),
                new(Loc["Action_ZoomExtents"], "Z"),
                new($"{Loc["Action_ZoomIn"]} / {Loc["Action_ZoomOut"]}", "+ / -"),
                new(Loc["Aid_Osnap"], "F3"),
                new(Loc["Aid_Grid"], "F7"),
                new(Loc["Aid_Ortho"], "F8"),
                new(Loc["Tool_Select"], "Esc"),
                new(Loc["Menu_HelpGuide"], "F1")
            ]),
            new ShortcutHelpGroup(Loc["Help_GroupFileEdit"],
            [
                new(Loc["File_New"], "Ctrl+N"),
                new(Loc["File_Open"], "Ctrl+O"),
                new(Loc["File_Save"], "Ctrl+S"),
                new(Loc["File_SaveAs"], "Ctrl+Shift+S"),
                new(Loc["Action_Undo"], "Ctrl+Z"),
                new(Loc["Action_Redo"], "Ctrl+Y / Ctrl+Shift+Z"),
                new(Loc["Action_Group"], "Ctrl+G"),
                new(Loc["Action_Ungroup"], "Ctrl+Shift+G")
            ])
        ];

        CommandRows =
        [
            new("L / LINE", "LIGNE", "خط", Loc["Tool_Line"]),
            new("REC / RECT", "RECTANGLE", "مستطيل", Loc["Tool_Rectangle"]),
            new("PL / POLY", "POLYLIGNE", "خط متعدد", Loc["Tool_Polyline"]),
            new("C / CIRCLE", "CERCLE", "دائرة", Loc["Tool_Circle"]),
            new("A / ARC", "ARC", "قوس", Loc["Tool_Arc"]),
            new("H / BH", "HACHURE", "تهشير", Loc["Tool_Hatch"]),
            new("D / DIM", "COTATION", "أبعاد / ترقيم", Loc["Tool_Dimension"]),
            new("T / TEXT", "TEXTE", "نص", Loc["Tool_Text"]),
            new("M / MOVE", "DEPLACER", "تحريك", Loc["Tool_Move"]),
            new("CO / CP", "COPIER", "نسخ", Loc["Tool_Copy"]),
            new("RO / ROTATE", "ROTATION", "تدوير", Loc["Tool_Rotate"]),
            new("MI / MIRROR", "MIROIR", "انعكاس / تناظر", Loc["Tool_Mirror"]),
            new("O / OFFSET", "DECALER", "إزاحة", Loc["Tool_Offset"]),
            new("TR / TRIM", "AJUSTER", "تقليص / قص", Loc["Tool_Trim"]),
            new("EX / EXTEND", "PROLONGER", "تمديد", Loc["Tool_Extend"]),
            new("F / FILLET", "RACCORD", "توصيل / ركن", Loc["Tool_Fillet"]),
            new("CHA / CHAMFER", "CHANFREIN", "شطف", Loc["Tool_Chamfer"]),
            new("SC / SCALE", "ECHELLE", "مقياس / تحجيم", Loc["Tool_Scale"]),
            new("ST / STRETCH", "ETIRER", "مط", Loc["Tool_Stretch"]),
            new("AR / ARRAY", "RESEAU", "مصفوفة / تكرار", Loc["Tool_Array"]),
            new("EXP / EXPLODE", "DECOMPOSER", "تفكيك", Loc["Action_Explode"]),
            new("J / JOIN", "JOINDRE", "دمج / ربط", Loc["Action_Join"]),
            new("METRE / QTY", "METRE", "متري / كشف", Loc["Menu_MetreSummary"]),
            new("HELP / ?", "AIDE", "مساعدة / اختصارات", Loc["Menu_HelpGuide"])
        ];

        InitializeComponent();
        DataContext = this;
        WindowChromeHelper.ApplyDarkChromeAndIcon(this);
    }

    private void OnTabChanged(object sender, RoutedEventArgs e)
    {
        if (ShortcutsPanel is null || CommandsPanel is null || GuidePanel is null)
        {
            return;
        }

        ShortcutsPanel.Visibility = TabShortcutsRadio.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        CommandsPanel.Visibility = TabCommandsRadio.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        GuidePanel.Visibility = TabGuideRadio.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
    }
}
