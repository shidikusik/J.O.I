using System.Collections.ObjectModel;
using JOI.AI;
using JOI.Core.Contracts;
using Microsoft.Extensions.Logging;

namespace JOI.App.ViewModels;

/// <summary>First-launch wizard: welcome → API key → model → done.</summary>
public sealed class OnboardingViewModel : ObservableObject
{
    private readonly ISecretStore _secrets;
    private readonly ISettingsStore _settings;
    private readonly NimOptionsRef _nim;
    private readonly NimChatClient _client;
    private readonly ILogger<OnboardingViewModel> _log;

    private int _step;
    private string _apiKeyDraft = "";
    private string _modelDraft = NimOptions.DefaultModelId;
    private string _keyStatus = "";
    private string _modelStatus = "";
    private bool _busy;

    public OnboardingViewModel(
        ISecretStore secrets,
        ISettingsStore settings,
        NimOptionsRef nim,
        NimChatClient client,
        ILogger<OnboardingViewModel> log)
    {
        _secrets = secrets;
        _settings = settings;
        _nim = nim;
        _client = client;
        _log = log;

        SuggestedModels = new ObservableCollection<string>(ModelCatalog.SuggestedModels);

        NextCommand = new AsyncRelayCommand(NextAsync, () => !Busy && CanAdvance());
        BackCommand = new RelayCommand(() => Step = Math.Max(0, Step - 1), () => Step > 0 && Step < 3);
        VerifyKeyCommand = new AsyncRelayCommand(VerifyKeyAsync, () => !Busy && ApiKeyDraft.Length > 0);
        FinishCommand = new AsyncRelayCommand(FinishAsync, () => !Busy);
    }

    /// <summary>Raised when the wizard completes and settings are stored.</summary>
    public event EventHandler? Completed;

    public ObservableCollection<string> SuggestedModels { get; }

    /// <summary>0 welcome · 1 API key · 2 model · 3 done</summary>
    public int Step
    {
        get => _step;
        private set
        {
            if (SetProperty(ref _step, value))
            {
                OnPropertyChanged(nameof(IsWelcome));
                OnPropertyChanged(nameof(IsKeyStep));
                OnPropertyChanged(nameof(IsModelStep));
                OnPropertyChanged(nameof(IsDoneStep));
                OnPropertyChanged(nameof(NextLabel));
                (NextCommand as AsyncRelayCommand)?.RaiseCanExecuteChanged();
                (BackCommand as RelayCommand)?.RaiseCanExecuteChanged();
            }
        }
    }

    public bool IsWelcome => Step == 0;
    public bool IsKeyStep => Step == 1;
    public bool IsModelStep => Step == 2;
    public bool IsDoneStep => Step == 3;
    public string NextLabel => Step switch { 0 => "Get started", 1 => "Continue", 2 => "Continue", _ => "Start talking" };

    public string ApiKeyDraft
    {
        get => _apiKeyDraft;
        set { if (SetProperty(ref _apiKeyDraft, value)) (VerifyKeyCommand as AsyncRelayCommand)?.RaiseCanExecuteChanged(); }
    }

    public string ModelDraft
    {
        get => _modelDraft;
        set => SetProperty(ref _modelDraft, value);
    }

    public string KeyStatus
    {
        get => _keyStatus;
        set => SetProperty(ref _keyStatus, value);
    }

    public string ModelStatus
    {
        get => _modelStatus;
        set => SetProperty(ref _modelStatus, value);
    }

    public bool Busy
    {
        get => _busy;
        private set
        {
            if (SetProperty(ref _busy, value))
            {
                (NextCommand as AsyncRelayCommand)?.RaiseCanExecuteChanged();
                (VerifyKeyCommand as AsyncRelayCommand)?.RaiseCanExecuteChanged();
                (FinishCommand as AsyncRelayCommand)?.RaiseCanExecuteChanged();
            }
        }
    }

    public AsyncRelayCommand NextCommand { get; }
    public RelayCommand BackCommand { get; }
    public AsyncRelayCommand VerifyKeyCommand { get; }
    public AsyncRelayCommand FinishCommand { get; }

    private bool CanAdvance() => Step switch
    {
        0 => true,
        1 => _nim.HasApiKey || !string.IsNullOrWhiteSpace(ApiKeyDraft),
        2 => !string.IsNullOrWhiteSpace(ModelDraft),
        3 => true,
        _ => false
    };

    private async Task NextAsync()
    {
        if (Step == 3)
        {
            await FinishAsync();
            return;
        }
        if (Step == 1)
        {
            // Key must be verified before moving on (or skipped after Verify button ran).
            if (!_nim.HasApiKey)
            {
                await VerifyKeyAsync();
                if (!_nim.HasApiKey) return;
            }
        }
        if (Step == 2)
        {
            var model = ModelDraft.Trim();
            if (!ModelCatalog.IsValidModelId(model))
            {
                ModelStatus = "Enter a model id like meta/llama-3.1-70b-instruct.";
                return;
            }
            await _settings.SetAsync("model.id", model);
            _nim.SetModel(model);
        }
        Step = Math.Min(3, Step + 1);
    }

    private async Task VerifyKeyAsync()
    {
        Busy = true;
        KeyStatus = "Verifying against NVIDIA NIM…";
        try
        {
            var key = ApiKeyDraft.Trim();
            if (string.IsNullOrWhiteSpace(key)) { KeyStatus = "Paste your API key first."; return; }

            _nim.ApiKey = key;
            var (ok, message) = await _client.VerifyConnectionAsync();
            if (ok)
            {
                await _secrets.SetAsync("nim_api_key", key);
                KeyStatus = "✓ Key verified and stored securely.";
                await FetchSuggestedModelsAsync();
            }
            else
            {
                _nim.ApiKey = "";
                KeyStatus = "✗ " + message;
            }
        }
        catch (Exception ex)
        {
            _nim.ApiKey = "";
            _log.LogWarning(ex, "Key verification failed");
            KeyStatus = "✗ " + ex.Message;
        }
        finally
        {
            Busy = false;
        }
    }

    private async Task FetchSuggestedModelsAsync()
    {
        try
        {
            var models = await _client.ListModelsAsync();
            if (models.Count > 0)
            {
                var ids = models.Select(m => m.Id).ToList();
                SuggestedModels.Clear();
                foreach (var id in ids.Take(12)) SuggestedModels.Add(id);
                if (!ids.Contains(ModelDraft)) ModelDraft = ids[0];
                ModelStatus = $"{ids.Count} model(s) available for your key.";
                return;
            }
        }
        catch (Exception ex)
        {
            _log.LogInformation(ex, "Model list unavailable — keeping suggested defaults");
        }
        ModelStatus = "Using the built-in suggestions (the endpoint did not return a list).";
    }

    private async Task FinishAsync()
    {
        Busy = true;
        try
        {
            if (!_nim.HasApiKey && !string.IsNullOrWhiteSpace(ApiKeyDraft))
            {
                await VerifyKeyAsync();
                if (!_nim.HasApiKey) return;
            }
            await _settings.SetAsync("onboarding.completed", "true");
            if (!string.IsNullOrWhiteSpace(ModelDraft))
            {
                await _settings.SetAsync("model.id", ModelDraft.Trim());
                _nim.SetModel(ModelDraft.Trim());
            }
            Completed?.Invoke(this, EventArgs.Empty);
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "Finishing onboarding failed");
            KeyStatus = "Could not save settings: " + ex.Message;
        }
        finally
        {
            Busy = false;
        }
    }
}
