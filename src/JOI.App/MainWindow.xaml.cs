using System.ComponentModel;
using System.Windows;
using JOI.App.ViewModels;
using JOI.App.Views;

namespace JOI.App;

public partial class MainWindow : Window
{
    private readonly HotkeyManager _hotkeys = new();
    private bool _trayHintShown;

    public MainWindow()
    {
        InitializeComponent();

        Loaded += (_, _) =>
        {
            _hotkeys.Attach(this);
            _hotkeys.HotkeyPressed += OnHotkey;

            if (DataContext is MainViewModel vm)
            {
                vm.Chat.MessagesChanged += ScrollChatToEnd;
            }
            ScrollChatToEnd();
        };
    }

    private void OnHotkey(int id)
    {
        switch (id)
        {
            case HotkeyManager.HotkeyToggleWindow:
                if (Visibility == Visibility.Visible && IsActive)
                {
                    Hide();
                }
                else
                {
                    Show();
                    WindowState = WindowState.Normal;
                    Activate();
                }
                break;

            case HotkeyManager.HotkeyToggleMic:
                if (DataContext is MainViewModel vm)
                {
                    vm.Chat.ToggleMicCommand.Execute(null);
                }
                break;
        }
    }

    private void ScrollChatToEnd()
    {
        Dispatcher.BeginInvoke(() =>
        {
            ChatScroll.ScrollToEnd();
        }, System.Windows.Threading.DispatcherPriority.Background);
    }

    // ── Chrome buttons ────────────────────────────────────────────────────
    private void OnMinimize(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    private void OnMaximize(object sender, RoutedEventArgs e) =>
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

    private void OnClose(object sender, RoutedEventArgs e) => Close();

    protected override void OnClosing(CancelEventArgs e)
    {
        if (!App.IsExiting)
        {
            // Close hides to tray; Exit in the tray menu quits for real.
            e.Cancel = true;
            Hide();
            if (!_trayHintShown)
            {
                _trayHintShown = true;
                try
                {
                    System.Windows.MessageBox.Show(
                        "J.O.I keeps running in the tray.\n\n" +
                        "Right-click the tray icon to exit.\n" +
                        "Hotkeys:  Ctrl+Alt+J — show/hide   ·   Ctrl+Alt+M — microphone",
                        "J.O.I", MessageBoxButton.OK, MessageBoxImage.Information);
                }
                catch { }
            }
            return;
        }
        base.OnClosing(e);
    }

    protected override void OnClosed(EventArgs e)
    {
        if (DataContext is MainViewModel vm)
        {
            vm.Chat.MessagesChanged -= ScrollChatToEnd;
        }
        _hotkeys.Dispose();
        base.OnClosed(e);
    }
}
