using System.Windows;
using System.Windows.Threading;
using MessageBox = System.Windows.MessageBox;
using JOI.App.ViewModels;
using JOI.AI;
using JOI.Core.Contracts;
using JOI.Infrastructure;
using JOI.Infrastructure.Logging;
using JOI.Voice;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace JOI.App;

public partial class App : System.Windows.Application
{
    private ServiceProvider? _provider;
    private Mutex? _singleInstance;
    private Thread? _signalListener;
    private bool _shuttingDown;

    /// <summary>Set when the user chose Exit — lets windows skip the close-to-tray.</summary>
    public static bool IsExiting { get; set; }

    /// <summary>Provider for tests/diagnostics.</summary>
    public IServiceProvider Services => _provider
        ?? throw new InvalidOperationException("Service provider not built yet.");

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        _singleInstance = new Mutex(true, @"Local\J.O.I.SingleInstance", out var firstInstance);
        if (!firstInstance)
        {
            try { new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\J.O.I.ShowSignal").Set(); } catch { }
            Shutdown();
            return;
        }

        ShutdownMode = ShutdownMode.OnExplicitShutdown;

        DispatcherUnhandledException += OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += OnDomainUnhandledException;
        TaskScheduler.UnobservedTaskException += OnUnobservedTaskException;

        try
        {
            BuildServices();
            StartSignalListener();
            CreateTrayIcon();

            var settings = _provider!.GetRequiredService<ISettingsStore>();
            var completed = settings.GetAsync("onboarding.completed").GetAwaiter().GetResult() == "true";
            if (completed)
            {
                ShowMainWindow();
            }
            else
            {
                ShowOnboarding();
            }
        }
        catch (Exception ex)
        {
            FileLoggerProvider? flp = null;
            MessageBox.Show(
                "J.O.I failed to start:\n\n" + ex.Message,
                "J.O.I", MessageBoxButton.OK, MessageBoxImage.Error);
            try { flp?.Dispose(); } catch { }
            Shutdown(1);
        }
    }

    private void BuildServices()
    {
        var services = new ServiceCollection();
        services.AddJoiServices(o =>
        {
            o.EnableFileLogging = true;
            // API key + model are loaded from the database after the provider is built.
        });

        // UI services (Windows-only) -------------------------------------------
        services.AddSingleton<NimOptionsRef>(sp => new NimOptionsRef(sp.GetRequiredService<NimOptions>()));
        services.AddSingleton<ISpeechToText>(_ => new WindowsSpeechToText());
        services.AddSingleton<ITextToSpeech, WindowsTextToSpeech>();
        services.AddSingleton<MicrophoneLevelMeter>();

        services.AddSingleton<AvatarViewModel>();
        services.AddSingleton<ConversationListViewModel>();
        services.AddSingleton<ChatViewModel>();
        services.AddSingleton<SettingsViewModel>();
        services.AddSingleton<OnboardingViewModel>();
        services.AddSingleton<MainViewModel>();

        _provider = services.BuildServiceProvider();

        // Two-phase configuration: read stored key/model from the DB.
        var nim = _provider.GetRequiredService<NimOptions>();
        var secrets = _provider.GetRequiredService<ISecretStore>();
        var settings = _provider.GetRequiredService<ISettingsStore>();

        var key = secrets.GetAsync("nim_api_key").GetAwaiter().GetResult();
        if (!string.IsNullOrWhiteSpace(key)) nim.ApiKey = key;

        var model = settings.GetAsync("model.id").GetAwaiter().GetResult();
        if (!string.IsNullOrWhiteSpace(model)) nim.ModelId = model!;

        var baseUrl = settings.GetAsync("nim.base_url").GetAwaiter().GetResult();
        if (!string.IsNullOrWhiteSpace(baseUrl)) nim.BaseUrl = baseUrl!;
    }

    public void ShowMainWindow()
    {
        var main = _provider!.GetRequiredService<MainViewModel>();
        var window = new MainWindow { DataContext = main };
        MainWindow = window;
        window.Show();
        window.Activate();
    }

    public void ShowOnboarding()
    {
        var onboarding = _provider!.GetRequiredService<OnboardingViewModel>();
        onboarding.Completed -= OnOnboardingCompleted;
        onboarding.Completed += OnOnboardingCompleted;
        var window = new Views.OnboardingWindow { DataContext = onboarding };
        window.Show();
        window.Activate();
    }

    private void OnOnboardingCompleted(object? sender, EventArgs e)
    {
        ShowMainWindow();
    }

    // ── Tray ────────────────────────────────────────────────────────────────
    private System.Windows.Forms.NotifyIcon? _tray;

    private void CreateTrayIcon()
    {
        try
        {
            System.Drawing.Icon? icon = null;
            var exe = Environment.ProcessPath;
            if (exe is not null)
            {
                icon = System.Drawing.Icon.ExtractAssociatedIcon(exe);
            }
            icon ??= System.Drawing.SystemIcons.Application;

            _tray = new System.Windows.Forms.NotifyIcon
            {
                Icon = icon,
                Text = "J.O.I",
                Visible = true
            };

            var menu = new System.Windows.Forms.ContextMenuStrip();
            menu.Items.Add("Open J.O.I", null, (_, _) => Dispatcher.Invoke(ShowFromTray));
            menu.Items.Add("Compact mode", null, (_, _) => Dispatcher.Invoke(ToggleCompactFromTray));
            menu.Items.Add(new System.Windows.Forms.ToolStripSeparator());
            menu.Items.Add("Exit", null, (_, _) => Dispatcher.Invoke(ExitApplication));
            _tray.ContextMenuStrip = menu;
            _tray.DoubleClick += (_, _) => Dispatcher.Invoke(ShowFromTray);
        }
        catch
        {
            // Tray is a convenience — the app works without it.
        }
    }

    private void ShowFromTray()
    {
        var main = _provider?.GetRequiredService<MainViewModel>();
        if (main is null) return;
        if (MainWindow is null) ShowMainWindow();
        MainWindow?.Show();
        MainWindow?.WindowState = WindowState.Normal;
        MainWindow?.Activate();
    }

    private void ToggleCompactFromTray()
    {
        var main = _provider?.GetRequiredService<MainViewModel>();
        if (main is null) return;
        if (MainWindow is null) ShowMainWindow();
        main.IsCompact = !main.IsCompact;
        MainWindow?.Activate();
    }

    private void ExitApplication()
    {
        _shuttingDown = true;
        IsExiting = true;
        try { _provider?.GetRequiredService<ISpeechToText>().DisposeAsync().AsTask().Wait(1500); } catch { }
        try { _provider?.GetRequiredService<ITextToSpeech>().DisposeAsync().AsTask().Wait(1500); } catch { }
        try { _provider?.GetRequiredService<MicrophoneLevelMeter>().Dispose(); } catch { }
        Shutdown();
    }

    // ── Second-instance signal ──────────────────────────────────────────────
    private void StartSignalListener()
    {
        _signalListener = new Thread(() =>
        {
            try
            {
                using var handle = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\J.O.I.ShowSignal");
                while (!_shuttingDown)
                {
                    if (handle.WaitOne(500))
                    {
                        Dispatcher.BeginInvoke(ShowFromTray);
                    }
                }
            }
            catch { /* shutdown */ }
        }) { IsBackground = true };
        _signalListener.Start();
    }

    // ── Error handling: log everything, show one friendly dialog ────────────
    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        LogCrash(e.Exception);
        MessageBox.Show(
            "Something went wrong, but J.O.I is still running.\n\n" +
            e.Exception.Message +
            "\n\nDetails were written to the log.",
            "J.O.I", MessageBoxButton.OK, MessageBoxImage.Warning);
        e.Handled = true;
    }

    private void OnDomainUnhandledException(object sender, UnhandledExceptionEventArgs e)
    {
        if (e.ExceptionObject is Exception ex) LogCrash(ex);
    }

    private void OnUnobservedTaskException(object? sender, UnobservedTaskExceptionEventArgs e)
    {
        LogCrash(e.Exception);
        e.SetObserved();
    }

    private void LogCrash(Exception ex)
    {
        try
        {
            var logger = _provider?.GetService<ILoggerFactory>()?.CreateLogger("Crash");
            logger?.LogError(ex, "Unhandled application error");
        }
        catch { /* last resort */ }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _shuttingDown = true;
        try { _tray?.Dispose(); } catch { }
        try { _provider?.Dispose(); } catch { }
        try { _singleInstance?.ReleaseMutex(); } catch { }
        _singleInstance?.Dispose();
        base.OnExit(e);
    }
}
