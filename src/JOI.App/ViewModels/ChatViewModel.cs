using System.Collections.ObjectModel;
using System.Windows.Threading;
using JOI.Avatar;
using JOI.AI;
using JOI.Core.Contracts;
using AvatarState = JOI.Avatar.AvatarState;
using JOI.Core.Models;
using JOI.Infrastructure.Security;
using JOI.Voice;
using Microsoft.Extensions.Logging;

namespace JOI.App.ViewModels;

/// <summary>The conversation surface: streaming chat, voice in/out, avatar sync.</summary>
public sealed class ChatViewModel : ObservableObject
{
    private readonly IChatEngine _engine;
    private readonly IConversationStore _conversations;
    private readonly ConversationListViewModel _list;
    private readonly ISpeechToText _stt;
    private readonly ITextToSpeech _tts;
    private readonly MicrophoneLevelMeter _meter;
    private readonly AvatarViewModel _avatar;
    private readonly NimOptionsRef _nim;
    private readonly ISettingsStore _settings;
    private readonly ILogger<ChatViewModel> _log;
    private readonly Dispatcher _dispatcher;

    private string _inputText = "";
    private bool _isStreaming;
    private bool _isListening;
    private bool _isTtsEnabled;
    private string? _statusText;
    private string? _setupGuidance;
    private ChatMessageViewModel? _streamingBubble;
    private Conversation? _current;

    public ChatViewModel(
        IChatEngine engine,
        IConversationStore conversations,
        ConversationListViewModel list,
        ISpeechToText stt,
        ITextToSpeech tts,
        MicrophoneLevelMeter meter,
        AvatarViewModel avatar,
        NimOptionsRef nim,
        ISettingsStore settings,
        ILogger<ChatViewModel> log)
    {
        _engine = engine;
        _conversations = conversations;
        _list = list;
        _stt = stt;
        _tts = tts;
        _meter = meter;
        _avatar = avatar;
        _nim = nim;
        _settings = settings;
        _log = log;
        _dispatcher = System.Windows.Application.Current?.Dispatcher ?? Dispatcher.CurrentDispatcher;

        SendCommand = new AsyncRelayCommand(SendAsync, () => !string.IsNullOrWhiteSpace(InputText) || IsListening);
        StopCommand = new RelayCommand(() => _engine.Stop(), () => IsStreaming);
        ToggleMicCommand = new RelayCommand(ToggleMic);
        ClearErrorCommand = new RelayCommand(() => SetupGuidance = null);

        _list.SelectedChanged += OnConversationSelected;
        _stt.TextRecognized += OnTextRecognized;
        _stt.ListeningStarted += (_, _) => _dispatcher.BeginInvoke(() =>
        {
            IsListening = true;
            _avatar.SetState(AvatarState.Listening);
            _meter.Start();
        });
        _stt.ListeningStopped += (_, _) => _dispatcher.BeginInvoke(() =>
        {
            IsListening = false;
            _meter.Stop();
            _avatar.SetVoiceLevel(0);
            if (!IsStreaming) _avatar.SetState(AvatarState.Idle);
            (SendCommand as AsyncRelayCommand)?.RaiseCanExecuteChanged();
        });
        _stt.ErrorOccurred += (_, msg) => _dispatcher.BeginInvoke(() =>
        {
            StatusText = "Microphone: " + msg;
            IsListening = false;
            _meter.Stop();
        });
        _meter.LevelUpdated += (_, level) => _avatar.SetVoiceLevel(level);

        _ = InitAsync();
    }

    public ObservableCollection<ChatMessageViewModel> Messages { get; } = [];

    /// <summary>Raised after new messages arrive (view scrolls to bottom).</summary>
    public event Action? MessagesChanged;

    public string InputText
    {
        get => _inputText;
        set { if (SetProperty(ref _inputText, value)) (SendCommand as AsyncRelayCommand)?.RaiseCanExecuteChanged(); }
    }

    public bool IsStreaming
    {
        get => _isStreaming;
        private set
        {
            if (SetProperty(ref _isStreaming, value))
            {
                (StopCommand as RelayCommand)?.RaiseCanExecuteChanged();
                (SendCommand as AsyncRelayCommand)?.RaiseCanExecuteChanged();
            }
        }
    }

    public bool IsListening
    {
        get => _isListening;
        private set
        {
            if (SetProperty(ref _isListening, value))
            {
                (SendCommand as AsyncRelayCommand)?.RaiseCanExecuteChanged();
                OnPropertyChanged(nameof(MicLabel));
            }
        }
    }

    public bool IsTtsEnabled
    {
        get => _isTtsEnabled;
        set
        {
            if (SetProperty(ref _isTtsEnabled, value))
                _ = _settings.SetAsync("voice.tts_enabled", value ? "true" : "false");
        }
    }

    public string? StatusText
    {
        get => _statusText;
        set => SetProperty(ref _statusText, value);
    }

    /// <summary>Setup guidance shown when the API key is missing/invalid.</summary>
    public string? SetupGuidance
    {
        get => _setupGuidance;
        set => SetProperty(ref _setupGuidance, value);
    }

    public string MicLabel => IsListening ? "Stop mic" : "Mic";

    public AsyncRelayCommand SendCommand { get; }
    public RelayCommand StopCommand { get; }
    public RelayCommand ToggleMicCommand { get; }
    public RelayCommand ClearErrorCommand { get; }

    private async Task InitAsync()
    {
        try
        {
            var ttsOn = await _settings.GetAsync("voice.tts_enabled");
            IsTtsEnabled = ttsOn == "true";
            await _list.ReloadAsync();
            if (_list.Items.Count > 0) _list.Selected = _list.Items[0];
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "Chat initialization failed");
        }
    }

    private async void OnConversationSelected(Conversation? conv)
    {
        _current = conv;
        Messages.Clear();
        _streamingBubble = null;
        if (conv is null) return;
        try
        {
            var msgs = await _conversations.GetMessagesAsync(conv.Id);
            foreach (var m in msgs) Messages.Add(new ChatMessageViewModel(m));
            MessagesChanged?.Invoke();
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "Failed to load conversation {Id}", conv.Id);
            StatusText = "Could not load this conversation.";
        }
    }

    private async Task SendAsync()
    {
        var text = InputText.Trim();
        if (text.Length == 0) return;

        if (!_nim.HasApiKey)
        {
            SetupGuidance =
                "Set up your NVIDIA NIM API key to start talking.\n" +
                "Open Settings (⚙) → API key, paste your key from build.nvidia.com and press Verify.";
            _avatar.SetState(AvatarState.Disconnected);
            return;
        }

        SetupGuidance = null;
        InputText = "";
        (SendCommand as AsyncRelayCommand)?.RaiseCanExecuteChanged();

        try
        {
            if (_current is null)
            {
                _current = await _conversations.CreateAsync();
                await _list.ReloadAsync();
                _list.Selected = _list.Items.FirstOrDefault(c => c.Id == _current.Id);
            }

            if (IsListening) await StopMicAsync();

            Messages.Add(new ChatMessageViewModel(Role.User, text));
            MessagesChanged?.Invoke();

            var bubble = new ChatMessageViewModel(Role.Assistant, "");
            Messages.Add(bubble);
            _streamingBubble = bubble;
            IsStreaming = true;
            _avatar.SetState(AvatarState.Thinking);
            StatusText = null;

            var progress = new Progress<string>(delta =>
            {
                bubble.Append(delta);
                if (_avatar.State == AvatarState.Thinking)
                {
                    _avatar.SetState(AvatarState.Speaking);
                    StartSpeakingCadence();
                }
                MessagesChanged?.Invoke();
            });

            var full = new System.Text.StringBuilder();
            await foreach (var delta in _engine.StreamReplyAsync(_current.Id, text, progress))
            {
                full.Append(delta);
            }

            if (bubble.Body.Length == 0)
            {
                bubble.Body = "(no reply — check the API key and model in Settings)";
            }

            if (IsTtsEnabled && bubble.Body.Length > 0)
            {
                await SpeakReplyAsync(bubble.Body);
            }
        }
        catch (OperationCanceledException)
        {
            // Stop pressed — partial text stays in the bubble.
        }
        catch (NimApiException ex)
        {
            _log.LogWarning(ex, "Chat request failed: {Kind}", ex.Kind);
            if (ex.Kind == NimErrorKind.NotConfigured || ex.Kind == NimErrorKind.Unauthorized)
            {
                SetupGuidance = ex.UserMessage;
                _avatar.SetState(AvatarState.Disconnected);
            }
            else
            {
                StatusText = ex.UserMessage;
            }
            if (_streamingBubble is { Body.Length: 0 })
            {
                _streamingBubble.Body = "⚠ " + ex.UserMessage;
            }
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "Unexpected chat failure");
            StatusText = "Something went wrong: " + ex.Message;
        }
        finally
        {
            IsStreaming = false;
            _streamingBubble = null;
            StopSpeakingCadence();
            if (!IsListening) _avatar.SetState(AvatarState.Idle);
            _avatar.SetVoiceLevel(0);
            MessagesChanged?.Invoke();
        }
    }

    private void StartSpeakingCadence()
    {
        StopSpeakingCadence();
        _cadenceTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(80) };
        var rng = new Random();
        _cadenceTimer.Tick += (_, _) =>
        {
            // Synthetic mouth drive while TTS/audio plays (no level API in System.Speech).
            var level = 0.35 + rng.NextDouble() * 0.6;
            _avatar.SetVoiceLevel(level);
        };
        _cadenceTimer.Start();
    }

    private void StopSpeakingCadence()
    {
        _cadenceTimer?.Stop();
        _cadenceTimer = null;
        _avatar.SetVoiceLevel(0);
    }

    private DispatcherTimer? _cadenceTimer;

    private async Task SpeakReplyAsync(string text)
    {
        try
        {
            _avatar.SetState(AvatarState.Speaking);
            StartSpeakingCadence();
            await _tts.SpeakAsync(text);
        }
        catch (Exception ex)
        {
            _log.LogWarning(ex, "TTS failed");
            StatusText = "Voice output failed: " + ex.Message;
        }
        finally
        {
            StopSpeakingCadence();
            if (!IsListening && !IsStreaming) _avatar.SetState(AvatarState.Idle);
        }
    }

    private void ToggleMic()
    {
        if (IsListening) { _ = StopMicAsync(); return; }
        _ = StartMicAsync();
    }

    private async Task StartMicAsync()
    {
        try
        {
            SetupGuidance = null;
            await _stt.StartAsync();
        }
        catch (Exception ex)
        {
            StatusText = "Microphone unavailable: " + ex.Message;
            IsListening = false;
        }
    }

    private async Task StopMicAsync()
    {
        try { await _stt.StopAsync(); } catch { /* already stopped */ }
        IsListening = false;
        _meter.Stop();
        _avatar.SetVoiceLevel(0);
    }

    private void OnTextRecognized(object? sender, string text)
    {
        _dispatcher.BeginInvoke(() =>
        {
            InputText = string.IsNullOrWhiteSpace(InputText)
                ? text
                : InputText.TrimEnd() + " " + text;
            (SendCommand as AsyncRelayCommand)?.RaiseCanExecuteChanged();
        });
    }
}

/// <summary>
/// Thin indirection over the registered <c>NimOptions</c> instance so the
/// view model does not take a dependency on the AI package directly.
/// </summary>
public sealed class NimOptionsRef
{
    private readonly JOI.AI.NimOptions _options;

    public NimOptionsRef(JOI.AI.NimOptions options) => _options = options;

    public bool HasApiKey => _options.HasApiKey;
    public string ModelId => _options.ModelId;
    public string BaseUrl => _options.BaseUrl;

    public string ApiKey
    {
        get => _options.ApiKey;
        set => _options.ApiKey = value;
    }

    public void SetModel(string modelId) => _options.ModelId = modelId;
    public void SetBaseUrl(string url) => _options.BaseUrl = url;
}
