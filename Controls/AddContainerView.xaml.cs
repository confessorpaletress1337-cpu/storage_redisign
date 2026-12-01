using Microsoft.Win32;
using StorageClient.Redesign.ViewModels;
using System.Windows;
using System.Windows.Controls;

namespace StorageClient.Redesign.Controls;

public partial class AddContainerView : UserControl
{
    public AddContainerView() => InitializeComponent();

    private void OnPickDocumentFile(object sender, RoutedEventArgs e)
    {
        if (DataContext is not AddContainerViewModel { IsSaving: false } page ||
            Window.GetWindow(this) is not { } owner) return;

        var dialog = new OpenFileDialog { Title = "Выберите документ", CheckFileExists = true };
        if (dialog.ShowDialog(owner) == true) page.AttachmentPath = dialog.FileName;
    }
}
