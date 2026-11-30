using MahApps.Metro.Controls;
using StorageClient.Redesign.ViewModels;

namespace StorageClient.Redesign;

public partial class EditContainerWindow : MetroWindow
{
    public EditContainerWindow(EditContainerViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
        Loaded += (_, _) => viewModel.LoadCommand.Execute(null);
        Closing += (_, args) => args.Cancel = viewModel.IsSaving;
        Closed += (_, _) => viewModel.Close();
    }
}
