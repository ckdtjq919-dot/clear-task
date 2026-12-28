using System.Windows;
using System.Windows.Input;
using ClearTask.App.Services;
using ClearTask.App.ViewModels;

namespace ClearTask.App.Views;

public partial class MainWindow : Window
{
    private readonly MainViewModel viewModel;

    public MainWindow(MainViewModel viewModel)
    {
        InitializeComponent();
        this.viewModel = viewModel;
        DataContext = viewModel;

        viewModel.SetConfirmationHandler(request =>
        {
            var dialog = new ActionConfirmDialog(request) { Owner = this };
            return dialog.ShowDialog() == true;
        });

        SourceInitialized += (_, _) => WindowChromeHelper.ApplyTitleBarTheme(this, viewModel.IsDarkTheme);
        Loaded += OnLoaded;
        Closed += OnClosed;
        StateChanged += OnStateChanged;
        PreviewKeyDown += OnWindowPreviewKeyDown;
        KeyDown += OnWindowKeyDown;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        _ = viewModel.StartAsync();
    }

    private void OnClosed(object? sender, EventArgs e)
    {
        viewModel.Dispose();
    }

    private void OnStateChanged(object? sender, EventArgs e)
    {
        viewModel.IsMinimized = WindowState == WindowState.Minimized;
    }

    private void OnWindowPreviewKeyDown(object sender, KeyEventArgs e)
    {
        var modifiers = Keyboard.Modifiers;
        if (modifiers == ModifierKeys.Control && e.Key == Key.F)
        {
            Workspace.FocusSearch();
            e.Handled = true;
            return;
        }

        if (modifiers == ModifierKeys.None && e.Key == Key.F5)
        {
            viewModel.TogglePauseCommand.Execute(null);
            e.Handled = true;
            return;
        }

        if (modifiers == ModifierKeys.Alt && e.SystemKey == Key.D)
        {
            viewModel.ToggleThemeCommand.Execute(null);
            e.Handled = true;
            return;
        }

        if (modifiers == ModifierKeys.Alt && e.SystemKey == Key.L)
        {
            viewModel.ToggleLanguageCommand.Execute(null);
            e.Handled = true;
        }
    }

    private void OnWindowKeyDown(object sender, KeyEventArgs e)
    {
        if (Keyboard.Modifiers == ModifierKeys.None && e.Key == Key.Escape)
        {
            if (!string.IsNullOrWhiteSpace(viewModel.SearchQuery) || viewModel.SelectedProcess is not null)
            {
                viewModel.HandleEscapeCommand.Execute(null);
                e.Handled = true;
            }
        }
    }
}
