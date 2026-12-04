using MaterialDesignThemes.Wpf;
using Microsoft.Win32;
using StorageClient.Redesign.Controls;
using StorageClient.Redesign.DTOs;
using StorageClient.Redesign.ViewModels;
using System.ComponentModel;
using System.Diagnostics;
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
    IApiService apiService, ITaskExecutionService tasks, ICommandFactory commands, IGenerateWordService word) : IContainerDialogService
{
    public async Task<bool> ConfirmDiscardChangesAsync() =>
        await DialogHost.Show(new DiscardWorkspaceDialog(), DiscardWorkspaceDialog.HostIdentifier) is true;

    public async Task<bool> ConfirmActionAsync(string title, string message, string action) =>
        await DialogHost.Show(new DiscardWorkspaceDialog(title, message, action), DiscardWorkspaceDialog.HostIdentifier) is true;

    public bool ShowDocument(ContainerWithDetailDto container, ContainerDocumentOperation operation)
    {
        AddDocumentWindow? window = null;
        var viewModel = new AddDocumentViewModel(container, operation, apiService, tasks, commands, PickFile, SaveIssueWordAsync);
        window = new AddDocumentWindow(viewModel) { Owner = Application.Current.MainWindow };
        return window.ShowDialog() == true;

        string? PickFile()
        {
            var dialog = new OpenFileDialog { Title = "Выберите документ", CheckFileExists = true };
            return window is not null && dialog.ShowDialog(window) == true ? dialog.FileName : null;
        }

        async Task<string?> SaveIssueWordAsync(int count)
        {
            DateTime now = DateTime.Now;
            var dialog = new SaveFileDialog
            {
                Title = "Сохранить заявку на выдачу",
                Filter = "Документ Word (*.docx)|*.docx",
                DefaultExt = ".docx",
                AddExtension = true,
                FileName = $"Заявка_контейнера_{container.DisplayName}_{now:yyyyMMdd_HHmmss}.docx"
            };
            if (window is null || dialog.ShowDialog(window) != true) return null;

            string path = dialog.FileName;
            await File.WriteAllBytesAsync(path, word.GenerateIssueDocument(container, count, now));
            try
            {
                using var process = Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
                return $"Заявка сохранена: {path}";
            }
            catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
            {
                return $"Заявка сохранена: {path}. Открыть файл автоматически не удалось.";
            }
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
