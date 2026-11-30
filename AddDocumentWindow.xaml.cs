using MahApps.Metro.Controls;
using StorageClient.Redesign.ViewModels;

namespace StorageClient.Redesign;

public partial class AddDocumentWindow : MetroWindow
{
    public AddDocumentWindow(AddDocumentViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
        Loaded += (_, _) => viewModel.Load();
        Closing += (_, args) => args.Cancel = viewModel.IsSaving;
        Closed += (_, _) => viewModel.Close();
    }
}
