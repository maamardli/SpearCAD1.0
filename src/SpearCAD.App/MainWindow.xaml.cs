using Microsoft.Win32;
using SpearCAD.App.Dialogs;
using SpearCAD.App.Export;
using SpearCAD.App.Services;
using SpearCAD.App.Themes;
using SpearCAD.App.Tools;
using SpearCAD.App.ViewModels;
using SpearCAD.Core.Layers;
using SpearCAD.Core.Serialization;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

namespace SpearCAD.App;

public partial class MainWindow : Window
{
    private readonly MainViewModel _viewModel;
    private readonly UserAppSettings _userSettings;
    private GridLength _savedInspectorWidth = new(276);

    public MainWindow()
    {
        InitializeComponent();
        WindowChromeHelper.ApplyDarkChromeAndIcon(this);

        _userSettings = AppSettingsService.Load();
        _viewModel = new MainViewModel();
        _viewModel.ApplyUserSettings(_userSettings);
        DataContext = _viewModel;

        _viewModel.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(MainViewModel.IsInspectorVisible))
            {
                ApplyInspectorVisibility();
            }
            else if (e.PropertyName == nameof(MainViewModel.IsLightCanvas))
            {
                _userSettings.IsLightCanvas = _viewModel.IsLightCanvas;
            }
            else if (e.PropertyName == nameof(MainViewModel.IsArabic) ||
                     e.PropertyName == nameof(MainViewModel.IsFrench) ||
                     e.PropertyName == nameof(MainViewModel.IsEnglish))
            {
                _userSettings.Language = _viewModel.Loc.CurrentLanguage;
            }
        };

        _viewModel.PromptOpenFile = ShowOpenFileDialog;
        _viewModel.PromptImportDxfFile = ShowImportDxfFileDialog;
        _viewModel.PromptSaveFile = ShowSaveFileDialog;
        _viewModel.PromptExportOptions = ShowExportOptionsDialog;
        _viewModel.PromptPdfExportOptions = ShowPdfExportDialog;
        _viewModel.PromptExportFile = ShowExportFileDialog;
        _viewModel.ShowMetreSummaryDialog = ShowMetreDialog;
        _viewModel.ShowHelpDialog = ShowHelpDialogWindow;
        _viewModel.PromptTextInput = ShowTextInputDialog;
        _viewModel.PromptLayerProperties = ShowLayerPropertiesDialog;
        _viewModel.PromptConfirmDeleteLayer = ConfirmDeleteLayerWithEntities;
        _viewModel.PromptConfirmUnsavedChanges = ConfirmUnsavedChanges;
        _viewModel.ShowErrorMessage = (title, message) =>
            MessageBox.Show(this, message, title, MessageBoxButton.OK, MessageBoxImage.Error, MessageBoxResult.OK, GetRtlMessageBoxOptions());
        _viewModel.MeasureTextWorldWidth = CanvasViewport.MeasureWorldWidth;
        _viewModel.RequestCloseWindow = Close;
        _viewModel.ClearCanvasTransientInputRequested += (_, _) => CanvasViewport.ClearDynamicInput();
        _viewModel.ZoomExtentsRequested += (_, _) => CanvasViewport.ZoomExtents();
        _viewModel.ZoomInRequested += (_, _) => CanvasViewport.ZoomIn();
        _viewModel.ZoomOutRequested += (_, _) => CanvasViewport.ZoomOut();
        _viewModel.ResetViewRequested += (_, _) => CanvasViewport.ResetView();
        Closing += OnWindowClosing;
        Deactivated += (_, _) => CanvasViewport.ReleaseHeldSpace();
        Closed += (_, _) =>
        {
            _userSettings.Language = _viewModel.Loc.CurrentLanguage;
            _userSettings.IsLightCanvas = _viewModel.IsLightCanvas;
            AppSettingsService.Save(_userSettings);
            CanvasViewport.DisposeRenderer();
        };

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

    private MessageBoxOptions GetRtlMessageBoxOptions() =>
        _viewModel.Loc.CurrentLanguage == "ar"
            ? MessageBoxOptions.RtlReading | MessageBoxOptions.RightAlign
            : MessageBoxOptions.None;

    private UnsavedChangesChoice ConfirmUnsavedChanges()
    {
        string title = _viewModel.Loc["Dialog_Unsaved_Title"];
        string message = _viewModel.Loc["Dialog_Unsaved_Message"];
        MessageBoxResult result = MessageBox.Show(
            this,
            message,
            title,
            MessageBoxButton.YesNoCancel,
            MessageBoxImage.Warning,
            MessageBoxResult.Yes,
            GetRtlMessageBoxOptions());

        return result switch
        {
            MessageBoxResult.Yes => UnsavedChangesChoice.Save,
            MessageBoxResult.No => UnsavedChangesChoice.Discard,
            _ => UnsavedChangesChoice.Cancel
        };
    }

    private void OnWindowClosing(object? sender, CancelEventArgs e)
    {
        if (!_viewModel.ConfirmDiscardUnsavedChanges())
        {
            e.Cancel = true;
        }
    }

    private void OnNumericOptionBoxLostFocus(object sender, RoutedEventArgs e)
    {
        _viewModel.CommitNumericOptionFormatting();
    }

    private void OnNumericOptionBoxPreviewKeyDown(object sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Enter:
                _viewModel.CommitNumericOptionFormatting();
                CanvasViewport.Focus();
                e.Handled = true;
                break;

            case Key.Escape:
                _viewModel.CommitNumericOptionFormatting();
                CanvasViewport.Focus();
                e.Handled = true;
                break;
        }
    }

    private bool ConfirmDeleteLayerWithEntities(string layerName, int entityCount)
    {
        string message = _viewModel.Loc.Format("Dialog_DeleteLayer_ConfirmReassign", layerName, entityCount);
        string title = _viewModel.Loc["Dialog_DeleteLayer_Title"];
        return MessageBox.Show(
            this,
            message,
            title,
            MessageBoxButton.YesNo,
            MessageBoxImage.Question,
            MessageBoxResult.No,
            GetRtlMessageBoxOptions()) == MessageBoxResult.Yes;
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

    private void ApplyInspectorVisibility()
    {
        if (_viewModel.IsInspectorVisible)
        {
            InspectorSplitter.Visibility = Visibility.Visible;
            InspectorPanel.Visibility = Visibility.Visible;
            InspectorColumn.MinWidth = 220;
            InspectorColumn.MaxWidth = 420;
            InspectorColumn.Width = _savedInspectorWidth.Value >= 220 ? _savedInspectorWidth : new GridLength(276);
        }
        else
        {
            if (InspectorColumn.ActualWidth >= 220)
            {
                _savedInspectorWidth = new GridLength(InspectorColumn.ActualWidth);
            }

            InspectorSplitter.Visibility = Visibility.Collapsed;
            InspectorPanel.Visibility = Visibility.Collapsed;
            InspectorColumn.MinWidth = 0;
            InspectorColumn.Width = new GridLength(0);
        }
    }

    private PdfExportOptions? ShowPdfExportDialog(string defaultDrawingTitle)
    {
        var dialog = new PdfExportDialog(
            _viewModel.Loc,
            defaultDrawingTitle,
            _viewModel.Document.GetExtents(),
            _userSettings)
        {
            Owner = this
        };

        if (dialog.ShowDialog() != true || dialog.ResultOptions is null)
        {
            return null;
        }

        _userSettings.PdfSchoolName = dialog.ResultOptions.SchoolName;
        _userSettings.PdfStudentName = dialog.ResultOptions.StudentName;
        _userSettings.PdfClassName = dialog.ResultOptions.ClassName;
        AppSettingsService.Save(_userSettings);
        return dialog.ResultOptions;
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

    private string? ShowImportDxfFileDialog()
    {
        var dialog = new OpenFileDialog
        {
            Filter = _viewModel.Loc["File_DxfFilter"],
            DefaultExt = DxfSerializer.FileExtension
        };

        return dialog.ShowDialog(this) == true ? dialog.FileName : null;
    }

    private void ShowMetreDialog(SpearCAD.Core.Analysis.QuantityTakeoffReport report)
    {
        var dialog = new MetreSummaryDialog(
            _viewModel.Loc,
            report,
            _viewModel.SuggestExportBaseNameForDialogs())
        {
            Owner = this
        };
        dialog.ShowDialog();
    }

    private void ShowHelpDialogWindow()
    {
        var dialog = new HelpDialog(_viewModel.Loc) { Owner = this };
        dialog.ShowDialog();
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
        bool alt = (Keyboard.Modifiers & ModifierKeys.Alt) != 0;

        if (ctrl && !alt)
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
            }

            if (Keyboard.FocusedElement is not TextBox)
            {
                switch (e.Key)
                {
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
        }

        if (!ctrl && !alt)
        {
            switch (e.Key)
            {
                case Key.F1:
                    _viewModel.ShowHelpCommand.Execute(null);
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
        }

        if (Keyboard.FocusedElement is TextBox or ComboBox)
        {
            return;
        }

        if (e.Key == Key.Space && Keyboard.FocusedElement is ButtonBase)
        {
            return;
        }

        if (CanvasViewport.HandleViewportKeyDown(e.Key, Keyboard.Modifiers))
        {
            e.Handled = true;
            return;
        }

        if (!ctrl && !alt && !CanvasViewport.IsTypingDimension)
        {
            if (e.Key == Key.X && shift)
            {
                _viewModel.ExplodeSelectedCommand.Execute(null);
                e.Handled = true;
                return;
            }

            if (e.Key == Key.J)
            {
                _viewModel.JoinSelectedCommand.Execute(null);
                e.Handled = true;
                return;
            }

            string? toolId = e.Key switch
            {
                Key.L => "Line",
                Key.R when shift => "Rotate",
                Key.R => "Rectangle",
                Key.P when shift => "Pan",
                Key.P => "Polyline",
                Key.C when shift => "Copy",
                Key.C => "Circle",
                Key.A when shift => "Array",
                Key.A => "Arc",
                Key.M when shift => "Mirror",
                Key.M => "Move",
                Key.S when shift => "Stretch",
                Key.S => "Scale",
                Key.O => "Offset",
                Key.F when shift => "Chamfer",
                Key.F => "Fillet",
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
