using System.Windows;
using System.Windows.Controls;
using JOI.App.ViewModels;
using UserControl = System.Windows.Controls.UserControl;

namespace JOI.App.Views;

public partial class SettingsView : UserControl
{
    public SettingsView()
    {
        InitializeComponent();
    }

    private void OnApiKeyChanged(object sender, RoutedEventArgs e)
    {
        if (DataContext is SettingsViewModel vm && sender is PasswordBox box)
        {
            vm.ApiKeyDraft = box.Password;
        }
    }
}
