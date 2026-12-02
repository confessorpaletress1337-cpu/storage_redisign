using MaterialDesignThemes.Wpf;
using System.Windows;
using System.Windows.Controls;

namespace StorageClient.Redesign.Controls;

public partial class DiscardWorkspaceDialog : UserControl
{
    public const string HostIdentifier = "WorkspaceDialog";

    public DiscardWorkspaceDialog() => InitializeComponent();

    private void OnStayClick(object sender, RoutedEventArgs e) => DialogHost.Close(HostIdentifier, false);

    private void OnDiscardClick(object sender, RoutedEventArgs e) => DialogHost.Close(HostIdentifier, true);
}
