using Microsoft.Win32;
using StorageClient.Redesign.DTOs;
using StorageClient.Redesign.ViewModels;
using System.Windows;

namespace StorageClient.Redesign.Services;

public interface IContainerDialogService
{
    bool ShowDocument(ContainerWithDetailDto container, ContainerDocumentOperation operation);
    bool ShowEdit(ContainerWithDetailDto container);
    bool ConfirmDiscardChanges();
}

public sealed class ContainerDialogService(
    IApiService apiService, ITaskExecutionService tasks, ICommandFactory commands) : IContainerDialogService
{
    public bool ConfirmDiscardChanges() =>
        MessageBox.Show(Application.Current.MainWindow,
            "В форме есть несохранённые данные. Перейти без сохранения?",
            "Несохранённые данные", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No)
        == MessageBoxResult.Yes;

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
