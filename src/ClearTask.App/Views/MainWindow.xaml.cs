using System.Windows;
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

        Loaded += OnLoaded;
        Closed += OnClosed;
        StateChanged += OnStateChanged;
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
}
