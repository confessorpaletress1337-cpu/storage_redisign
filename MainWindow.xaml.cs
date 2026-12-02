using MahApps.Metro.Controls;
using MaterialDesignThemes.Wpf;
using StorageClient.Redesign.DTOs;
using StorageClient.Redesign.ViewModels;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace StorageClient.Redesign;

public partial class MainWindow : MetroWindow
{
    private bool _isLoaded;

    public MainWindow(MainViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
        Loaded += OnLoaded;
        WorkspaceDialogHost.PreviewKeyDown += OnWorkspaceDialogPreviewKeyDown;
        Closing += (_, args) =>
        {
            if (viewModel.IsWorkspaceSaving || viewModel.IsWorkspaceConfirmationOpen) args.Cancel = true;
        };
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (_isLoaded)
        {
            return;
        }

        _isLoaded = true;
        await ((MainViewModel)DataContext).LoadInitialAsync();
    }

    private static void OnWorkspaceDialogPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape || sender is not DialogHost { CurrentSession: { } session }) return;

        e.Handled = true;
        session.Close(false);
    }

    private void OnDocumentListMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount != 2 || sender is not ListBox list || e.OriginalSource is not DependencyObject source
            || ItemsControl.ContainerFromElement(list, source) is not ListBoxItem { DataContext: DocumentDto document })
        {
            return;
        }

        ICommand command = ((MainViewModel)DataContext).OpenFilteredDocumentCommand;
        if (command.CanExecute(document))
        {
            e.Handled = true;
            command.Execute(document);
        }
    }
}
