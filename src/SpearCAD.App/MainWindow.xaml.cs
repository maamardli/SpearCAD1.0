using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Microsoft.Win32;
using SpearCAD.App.Dialogs;
using SpearCAD.App.Export;
using SpearCAD.App.Tools;
using SpearCAD.App.ViewModels;
using SpearCAD.Core.Layers;
using SpearCAD.Core.Serialization;

namespace SpearCAD.App;

public partial class MainWindow : Window
{
    private readonly MainViewModel _viewModel;

    public MainWindow()
    {
        InitializeComponent();

        _viewModel = new MainViewModel();
        DataContext = _viewModel;

        _viewModel.PromptOpenFile = ShowOpenFileDialog;
        _viewModel.PromptSaveFile = ShowSaveFileDialog;
        _viewModel.PromptExportOptions = ShowExportOptionsDialog;
        _viewModel.PromptPdfExportOptions = ShowPdfExportDialog;
        _viewModel.PromptExportFile = ShowExportFileDialog;
        _viewModel.PromptTextInput = ShowTextInputDialog;
        _viewModel.PromptLayerProperties = ShowLayerPropertiesDialog;
        _viewModel.PromptConfirmDeleteLayer = ConfirmDeleteLayerWithEntities;
        _viewModel.ShowErrorMessage = (title, message) =>
            MessageBox.Show(this, message, title, MessageBoxButton.OK, MessageBoxImage.Error);
        _viewModel.MeasureTextWorldWidth = CanvasViewport.MeasureWorldWidth;
        _viewModel.RequestCloseWindow = Close;
        _viewModel.ZoomExtentsRequested += (_, _) => CanvasViewport.ZoomExtents();
        _viewModel.ZoomInRequested += (_, _) => CanvasViewport.ZoomIn();
        _viewModel.ZoomOutRequested += (_, _) => CanvasViewport.ZoomOut();
        _viewModel.ResetViewRequested += (_, _) => CanvasViewport.ResetView();
        Closed += (_, _) => CanvasViewport.DisposeRenderer();

        CanvasViewport.ExecuteCommandHandler = action => _viewModel.ExecuteCommand(action);
        CanvasViewport.ConfirmMirrorEraseSource = ShowMirrorConfirmDialog;
        CanvasViewport.PromptTextInput = ShowTextInputDialog;

        CanvasViewport.CursorWorldMoved += (_, worldPt) => _viewModel.UpdateCursorWorldPosition(worldPt);
        CanvasViewport.ZoomChanged += (_, zoom) => _viewModel.UpdateZoomReadout(zoom);
        CanvasViewport.SelectionUpdated += (_, entities) => _viewModel.UpdateSelection(entities);
        CanvasViewport.EntityCommitted += (_, _) => _viewModel.OnEntityCommitted();
        CanvasViewport.EntityModified += (_, _) => _viewModel.OnEntityModified();
        CanvasViewport.ToolPromptChanged += (_, _) => _viewModel.OnToolPromptChanged();
        CanvasViewport.LockedLayerBlocked += (_, _) => _viewModel.OnLockedLayerBlocked();
        CanvasViewport.DeleteSelectedRequested += (_, _) => _viewModel.DeleteSelectedCommand.Execute(null);
        CanvasViewport.EscapeRequested += (_, _) => _viewModel.HandleEscape();
    }

    private TextDialogInput? ShowTextInputDialog(TextDialogInput? initial)
    {
        var dialog = new TextInputDialog(_viewModel.Loc, initial) { Owner = this };
        return dialog.ShowDialog() == true ? dialog.ResultInput : null;
    }

    private LayerDialogResult? ShowLayerPropertiesDialog(CadLayer? existingLayer, IReadOnlyCollection<string> existingNames)
    {
        var dialog = new LayerPropertiesDialog(_viewModel.Loc, existingNames, existingLayer) { Owner = this };
        return dialog.ShowDialog() == true ? dialog.Result : null;
    }

    private bool ConfirmDeleteLayerWithEntities(string layerName, int entityCount)
    {
        string message = _viewModel.Loc.Format("Dialog_DeleteLayer_ConfirmReassign", layerName, entityCount);
        string title = _viewModel.Loc["Dialog_DeleteLayer_Title"];
        return MessageBox.Show(this, message, title, MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes;
    }

    private bool? ShowMirrorConfirmDialog()
    {
        var dialog = new MirrorConfirmDialog(_viewModel.Loc) { Owner = this };
        return dialog.ShowDialog() == true ? dialog.EraseSource : null;
    }

    private ExportOptions? ShowExportOptionsDialog(bool isSvg)
    {
        var dialog = new ExportOptionsDialog(_viewModel.Loc, isSvg) { Owner = this };
        return dialog.ShowDialog() == true ? dialog.ResultOptions : null;
    }

    private PdfExportOptions? ShowPdfExportDialog(string defaultDrawingTitle)
    {
        var dialog = new PdfExportDialog(_viewModel.Loc, defaultDrawingTitle) { Owner = this };
        return dialog.ShowDialog() == true ? dialog.ResultOptions : null;
    }

    private string? ShowExportFileDialog(string filter, string defaultExt, string suggestedFileName)
    {
        var dialog = new SaveFileDialog
        {
            Filter = filter,
            DefaultExt = defaultExt,
            FileName = suggestedFileName,
            AddExtension = true
        };

        return dialog.ShowDialog(this) == true ? dialog.FileName : null;
    }

    private string? ShowOpenFileDialog()
    {
        var dialog = new OpenFileDialog
        {
            Filter = _viewModel.Loc["File_DialogFilter"],
            DefaultExt = SpearCadSerializer.FileExtension
        };

        return dialog.ShowDialog(this) == true ? dialog.FileName : null;
    }

    private string? ShowSaveFileDialog(string suggestedFileName)
    {
        var dialog = new SaveFileDialog
        {
            Filter = _viewModel.Loc["File_DialogFilter"],
            DefaultExt = SpearCadSerializer.FileExtension,
            FileName = suggestedFileName,
            AddExtension = true
        };

        return dialog.ShowDialog(this) == true ? dialog.FileName : null;
    }

    private void OnWindowPreviewKeyDown(object sender, KeyEventArgs e)
    {
        bool ctrl = (Keyboard.Modifiers & ModifierKeys.Control) != 0;
        bool shift = (Keyboard.Modifiers & ModifierKeys.Shift) != 0;

        if (ctrl && Keyboard.FocusedElement is not TextBox)
        {
            switch (e.Key)
            {
                case Key.N:
                    _viewModel.NewDocumentCommand.Execute(null);
                    e.Handled = true;
                    return;
                case Key.O:
                    _viewModel.OpenDocumentCommand.Execute(null);
                    e.Handled = true;
                    return;
                case Key.S when shift:
                    _viewModel.SaveDocumentAsCommand.Execute(null);
                    e.Handled = true;
                    return;
                case Key.S:
                    _viewModel.SaveDocumentCommand.Execute(null);
                    e.Handled = true;
                    return;
                case Key.Z when !shift:
                    if (_viewModel.UndoCommand.CanExecute(null))
                    {
                        _viewModel.UndoCommand.Execute(null);
                    }
                    e.Handled = true;
                    return;
                case Key.Y:
                case Key.Z when shift:
                    if (_viewModel.RedoCommand.CanExecute(null))
                    {
                        _viewModel.RedoCommand.Execute(null);
                    }
                    e.Handled = true;
                    return;
                case Key.G when shift:
                    if (_viewModel.UngroupSelectedCommand.CanExecute(null))
                    {
                        _viewModel.UngroupSelectedCommand.Execute(null);
                    }
                    e.Handled = true;
                    return;
                case Key.G:
                    if (_viewModel.GroupSelectedCommand.CanExecute(null))
                    {
                        _viewModel.GroupSelectedCommand.Execute(null);
                    }
                    e.Handled = true;
                    return;
            }
        }

        switch (e.Key)
        {
            case Key.F2:
                _viewModel.OpenSampleApartmentCommand.Execute(null);
                e.Handled = true;
                return;
            case Key.F3:
                _viewModel.ToggleObjectSnapCommand.Execute(null);
                e.Handled = true;
                return;
            case Key.F7:
                _viewModel.ToggleGridSnapCommand.Execute(null);
                e.Handled = true;
                return;
            case Key.F8:
                _viewModel.ToggleOrthoCommand.Execute(null);
                e.Handled = true;
                return;
        }

        if (Keyboard.FocusedElement is TextBox or ComboBox)
        {
            return;
        }

        if (CanvasViewport.HandleViewportKeyDown(e.Key))
        {
            e.Handled = true;
            return;
        }

        if (!ctrl && !CanvasViewport.IsTypingDimension)
        {
            string? toolId = e.Key switch
            {
                Key.L => "Line",
                Key.R when shift => "Rotate",
                Key.R => "Rectangle",
                Key.P => "Polyline",
                Key.C when shift => "Copy",
                Key.C => "Circle",
                Key.A => "Arc",
                Key.M when shift => "Mirror",
                Key.M => "Move",
                Key.O => "Offset",
                Key.T when shift => "Text",
                Key.T => "Trim",
                Key.X => "Extend",
                Key.D => "Dimension",
                Key.H => "Hatch",
                _ => null
            };

            if (toolId is not null)
            {
                _viewModel.SelectToolCommand.Execute(toolId);
                e.Handled = true;
            }
        }
    }

    private void OnWindowPreviewKeyUp(object sender, KeyEventArgs e)
    {
        CanvasViewport.HandleViewportKeyUp(e.Key);
    }

    private void OnCommandLinePreviewKeyDown(object sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Enter:
                _viewModel.ExecuteCommandLineCommand.Execute(null);
                CanvasViewport.Focus();
                e.Handled = true;
                break;

            case Key.Escape:
                _viewModel.CommandInputText = string.Empty;
                CanvasViewport.Focus();
                e.Handled = true;
                break;

            case Key.Up:
                if (_viewModel.LastSubmittedCommand is string last)
                {
                    _viewModel.CommandInputText = last;
                    CommandLineBox.CaretIndex = last.Length;
                    e.Handled = true;
                }
                break;
        }
    }

    private void OnWindowPreviewTextInput(object sender, TextCompositionEventArgs e)
    {
        if (Keyboard.FocusedElement is TextBox or ComboBox)
        {
            return;
        }

        if (CanvasViewport.HandleViewportTextInput(e.Text))
        {
            e.Handled = true;
        }
    }
}
