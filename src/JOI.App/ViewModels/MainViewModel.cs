namespace JOI.App.ViewModels;

/// <summary>Top-level window state: compact/expanded, always-on-top, panels.</summary>
public sealed class MainViewModel : ObservableObject
{
    private bool _isCompact;
    private bool _isAlwaysOnTop;
    private bool _showSettings;
    private string _title = "J.O.I";

    public MainViewModel(
        ChatViewModel chat,
        ConversationListViewModel conversations,
        SettingsViewModel settings,
        AvatarViewModel avatar)
    {
        Chat = chat;
        Conversations = conversations;
        Settings = settings;
        Avatar = avatar;

        ToggleSettingsCommand = new RelayCommand(() => ShowSettings = !ShowSettings);
        ToggleCompactCommand = new RelayCommand(() => IsCompact = !IsCompact);
        ToggleAlwaysOnTopCommand = new RelayCommand(() => IsAlwaysOnTop = !IsAlwaysOnTop);
        NewChatCommand = new AsyncRelayCommand(async () =>
        {
            ShowSettings = false;
            await Conversations.NewCommand.ExecuteAsync();
        });
    }

    public ChatViewModel Chat { get; }
    public ConversationListViewModel Conversations { get; }
    public SettingsViewModel Settings { get; }
    public AvatarViewModel Avatar { get; }

    public bool IsCompact
    {
        get => _isCompact;
        set => SetProperty(ref _isCompact, value);
    }

    public bool IsAlwaysOnTop
    {
        get => _isAlwaysOnTop;
        set => SetProperty(ref _isAlwaysOnTop, value);
    }

    public bool ShowSettings
    {
        get => _showSettings;
        set => SetProperty(ref _showSettings, value);
    }

    public string Title
    {
        get => _title;
        set => SetProperty(ref _title, value);
    }

    public RelayCommand ToggleSettingsCommand { get; }
    public RelayCommand ToggleCompactCommand { get; }
    public RelayCommand ToggleAlwaysOnTopCommand { get; }
    public AsyncRelayCommand NewChatCommand { get; }
}
