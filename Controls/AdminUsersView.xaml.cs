using StorageClient.Redesign.ViewModels;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;

namespace StorageClient.Redesign.Controls;

public partial class AdminUsersView : UserControl
{
    public AdminUsersView()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
    }

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.OldValue is AdminUsersViewModel previous) previous.PropertyChanged -= OnUserChanged;
        if (e.NewValue is AdminUsersViewModel current) current.PropertyChanged += OnUserChanged;
    }

    private void OnUserChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(AdminUsersViewModel.Password) && sender is AdminUsersViewModel { Password.Length: 0 })
            UserPasswordBox.Clear();
    }

    private void OnPasswordChanged(object sender, RoutedEventArgs e)
    {
        if (DataContext is AdminUsersViewModel users && sender is PasswordBox box)
            users.Password = box.Password;
    }
}
