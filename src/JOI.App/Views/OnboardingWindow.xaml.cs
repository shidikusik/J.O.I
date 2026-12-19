using System.Windows;
using System.Windows.Controls;
using JOI.App.ViewModels;

namespace JOI.App.Views;

public partial class OnboardingWindow : Window
{
    private bool _finished;

    public OnboardingWindow()
    {
        InitializeComponent();
        MouseLeftButtonDown += (_, e) =>
        {
            // Drag anywhere that is not an interactive control.
            if (e.OriginalSource is DependencyObject source &&
                System.Windows.Media.VisualTreeHelper.GetParent(source) is not null)
            {
                try { DragMove(); } catch { /* click without move */ }
            }
        };
        Loaded += (_, _) =>
        {
            if (DataContext is OnboardingViewModel vm)
            {
                vm.Completed += (_, _) =>
                {
                    _finished = true;
                    Close();
                };
            }
        };
    }

    private void OnCloseClicked(object sender, RoutedEventArgs e) => Close();

    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        if (!_finished && !App.IsExiting)
        {
            // Closing the wizard without finishing = quit; next launch starts over.
            System.Windows.Application.Current.Shutdown();
        }
        base.OnClosing(e);
    }

    private void OnKeyChanged(object sender, RoutedEventArgs e)
    {
        if (DataContext is OnboardingViewModel vm && sender is PasswordBox box)
        {
            vm.ApiKeyDraft = box.Password;
        }
    }
}
