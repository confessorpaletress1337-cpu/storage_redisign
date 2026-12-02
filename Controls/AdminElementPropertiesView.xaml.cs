using StorageClient.Redesign.ViewModels;
using System.Windows.Controls;

namespace StorageClient.Redesign.Controls;

public partial class AdminElementPropertiesView : UserControl
{
    public AdminElementPropertiesView() => InitializeComponent();

    private void OnOptionsOpened(object sender, EventArgs e)
    {
        if (sender is ComboBox { DataContext: AdminPropertyRowViewModel row })
            row.LoadOptionsCommand.Execute(null);
    }
}
