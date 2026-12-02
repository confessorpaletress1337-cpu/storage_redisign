using MaterialDesignThemes.Wpf;
using Microsoft.Win32;
using StorageClient.Redesign.Controls;
using StorageClient.Redesign.DTOs;
using StorageClient.Redesign.ViewModels;
using System.Windows;

namespace StorageClient.Redesign.Services;

public interface IContainerDialogService
{
    bool ShowDocument(ContainerWithDetailDto container, ContainerDocumentOperation operation);
    bool ShowEdit(ContainerWithDetailDto container);
    Task<bool> ConfirmDiscardChangesAsync();
    Task<bool> ConfirmActionAsync(string title, string message, string action);
}

public sealed class ContainerDialogService(
    IApiService apiService, ITaskExecutionService tasks, ICommandFactory commands) : IContainerDialogService
{
    public async Task<bool> ConfirmDiscardChangesAsync() =>
        await DialogHost.Show(new DiscardWorkspaceDialog(), DiscardWorkspaceDialog.HostIdentifier) is true;

    public async Task<bool> ConfirmActionAsync(string title, string message, string action) =>
        await DialogHost.Show(new DiscardWorkspaceDialog(title, message, action), DiscardWorkspaceDialog.HostIdentifier) is true;

    public bool ShowDocument(ContainerWithDetailDto container, ContainerDocumentOperation operation)
    {
        AddDocumentWindow? window = null;
        var viewModel = new AddDocumentViewModel(container, operation, apiService, tasks, commands, PickFile);
        window = new AddDocumentWindow(viewModel) { Owner = Application.Current.MainWindow };
        return window.ShowDialog() == true;

        string? PickFile()
        {
            var dialog = new OpenFileDialog { Title = "Выберите документ", CheckFileExists = true };
            return window is not null && dialog.ShowDialog(window) == true ? dialog.FileName : null;
        }
    }

    public bool ShowEdit(ContainerWithDetailDto container)
    {
        var window = new EditContainerWindow(new EditContainerViewModel(container, apiService, commands))
        {
            Owner = Application.Current.MainWindow
        };
        return window.ShowDialog() == true;
    }
}
