using System.Collections.ObjectModel;
using JOI.AI;
using JOI.Core.Contracts;
using JOI.Core.Models;
using JOI.Data;
using JOI.Infrastructure;
using JOI.Infrastructure.Security;
using Microsoft.Extensions.Logging;

namespace JOI.App.ViewModels;

/// <summary>Settings page: API key, model, voice, memory, database, about.</summary>
public sealed class SettingsViewModel : ObservableObject
{
    private readonly ISecretStore _secrets;
    private readonly ISettingsStore _settings;
    private readonly NimOptionsRef _nim;
    private readonly NimChatClient _client;
    private readonly IMemoryStore _memories;
    private readonly JoiDatabase _db;
    private readonly AppPaths _paths;
    private readonly ITextToSpeech _tts;
    private readonly ILogger<SettingsViewModel> _log;

    private string _apiKeyDraft = "";
    private string _modelDraft = "";
    private string _baseUrlDraft = "";
    private string _statusMessage = "";
    private string _keyStatusMessage = "";
    private bool _isVerifying;
    private bool _isTestingConnection;
    private int _memoryCount;
    private int _dbStatus;
    private string _dbStatusText = "";
    private bool _isBusy;

    public SettingsViewModel(
        ISecretStore secrets,
        ISettingsStore settings,
        NimOptionsRef nim,
        NimChatClient client,
        IMemoryStore memories,
        JoiDatabase db,
        AppPaths paths,
        ITextToSpeech tts,
        ILogger<SettingsViewModel> log)
    {
        _secrets = secrets;
        _settings = settings;
        _nim = nim;
        _client = client;
        _memories = memories;
        _db = db;
        _paths = paths;
        _tts = tts;
        _log = log;

        SuggestedModels = new ObservableCollection<string>(ModelCatalog.SuggestedModels);

        SaveApiKeyCommand = new AsyncRelayCommand(SaveApiKeyAsync, () => !string.IsNullOrWhiteSpace(ApiKeyDraft) && !IsBusy);
        VerifyConnectionCommand = new AsyncRelayCommand(VerifyConnectionAsync, () => !IsBusy);
        SaveModelCommand = new AsyncRelayCommand(SaveModelAsync, () => !string.IsNullOrWhiteSpace(ModelDraft) && !IsBusy);
        FetchModelsCommand = new AsyncRelayCommand(FetchModelsAsync, () => !IsBusy);
        ClearMemoriesCommand = new AsyncRelayCommand(ClearMemoriesAsync, () => !IsBusy);
        CheckDatabaseCommand = new AsyncRelayCommand(CheckDatabaseAsync, () => !IsBusy);
        LoadCommand = new AsyncRelayCommand(LoadAsync);

        _ = LoadAsync();
    }

    public ObservableCollection<string> SuggestedModels { get; }
    public ObservableCollection<string> AvailableModels { get; } = [];

    public string ApiKeyDraft
    {
        get => _apiKeyDraft;
        set { if (SetProperty(ref _apiKeyDraft, value)) (SaveApiKeyCommand as AsyncRelayCommand)?.RaiseCanExecuteChanged(); }
    }

    public string ModelDraft
    {
        get => _modelDraft;
        set { if (SetProperty(ref _modelDraft, value)) (SaveModelCommand as AsyncRelayCommand)?.RaiseCanExecuteChanged(); }
    }

    public string BaseUrlDraft
    {
        get => _baseUrlDraft;
        set => SetProperty(ref _baseUrlDraft, value);
    }

    public string StatusMessage
    {
        get => _statusMessage;
        set => SetProperty(ref _statusMessage, value);
    }

    public string KeyStatusMessage
    {
        get => _keyStatusMessage;
        set => SetProperty(ref _keyStatusMessage, value);
    }

    public bool IsVerifying
    {
        get => _isVerifying;
        set => SetProperty(ref _isVerifying, value);
    }

    public bool IsTestingConnection
    {
        get => _isTestingConnection;
        set => SetProperty(ref _isTestingConnection, value);
    }

    public bool IsBusy
    {
        get => _isBusy;
        private set => SetProperty(ref _isBusy, value);
    }

    public int MemoryCount
    {
        get => _memoryCount;
        private set => SetProperty(ref _memoryCount, value);
    }

    public int DbStatus
    {
        get => _dbStatus;
        private set => SetProperty(ref _dbStatus, value);
    }

    public string DbStatusText
    {
        get => _dbStatusText;
        private set => SetProperty(ref _dbStatusText, value);
    }

    public string VoicesText
    {
        get => _voicesText;
        private set => SetProperty(ref _voicesText, value);
    }

    private string _voicesText = "…";

    public string DatabasePath => _db.DbFilePath;
    public string LogPath => _paths.AppLogFile;
    public string BackupPath => _paths.BackupDirectory;
    public string VersionText => "J.O.I " + (typeof(SettingsViewModel).Assembly.GetName().Version?.ToString(3) ?? "1.0.0");

    public AsyncRelayCommand SaveApiKeyCommand { get; }
    public AsyncRelayCommand VerifyConnectionCommand { get; }
    public AsyncRelayCommand SaveModelCommand { get; }
    public AsyncRelayCommand FetchModelsCommand { get; }
    public AsyncRelayCommand ClearMemoriesCommand { get; }
    public AsyncRelayCommand CheckDatabaseCommand { get; }
    public AsyncRelayCommand LoadCommand { get; }

    private async Task LoadAsync()
    {
        try
        {
            ModelDraft = _nim.ModelId;
            BaseUrlDraft = _nim.BaseUrl;
            var key = await _secrets.GetAsync("nim_api_key");
            KeyStatusMessage = string.IsNullOrEmpty(key)
                ? "No API key stored yet."
                : "API key stored (protected with Windows DPAPI).";
            MemoryCount = await _memories.CountAsync();

            try
            {
                var voices = _tts.GetVoices();
                VoicesText = voices.Count == 0
                    ? "none installed — Windows Settings → Time & Language → Speech"
                    : string.Join(", ", voices.Take(6).Select(v => v.Name));
            }
            catch { VoicesText = "unavailable"; }
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "Settings load failed");
        }
    }

    private async Task SaveApiKeyAsync()
    {
        IsBusy = true;
        try
        {
            var key = ApiKeyDraft.Trim();
            await _secrets.SetAsync("nim_api_key", key);
            _nim.ApiKey = key;
            ApiKeyDraft = "";
            KeyStatusMessage = "Key saved — verifying…";

            var (ok, message) = await _client.VerifyConnectionAsync();
            KeyStatusMessage = ok ? "✓ " + message : "✗ " + message;
            if (ok)
            {
                await FetchModelsAsync();
            }
        }
        catch (Exception ex)
        {
            _log.LogWarning(ex, "API key verification failed");
            KeyStatusMessage = "Could not verify: " + ex.Message;
        }
        finally
        {
            IsBusy = false;
            (SaveApiKeyCommand as AsyncRelayCommand)?.RaiseCanExecuteChanged();
            (VerifyConnectionCommand as AsyncRelayCommand)?.RaiseCanExecuteChanged();
            (FetchModelsCommand as AsyncRelayCommand)?.RaiseCanExecuteChanged();
        }
    }

    private async Task VerifyConnectionAsync()
    {
        IsTestingConnection = true;
        IsBusy = true;
        try
        {
            var (ok, message) = await _client.VerifyConnectionAsync();
            StatusMessage = ok ? "✓ " + message : "✗ " + message;
        }
        catch (Exception ex)
        {
            StatusMessage = "✗ " + ex.Message;
        }
        finally
        {
            IsTestingConnection = false;
            IsBusy = false;
            (VerifyConnectionCommand as AsyncRelayCommand)?.RaiseCanExecuteChanged();
        }
    }

    private async Task SaveModelAsync()
    {
        IsBusy = true;
        try
        {
            var model = ModelDraft.Trim();
            if (!ModelCatalog.IsValidModelId(model))
            {
                StatusMessage = "That doesn't look like a valid model id (expected e.g. meta/llama-3.1-70b-instruct).";
                return;
            }
            await _settings.SetAsync("model.id", model);
            _nim.SetModel(model);
            if (!string.IsNullOrWhiteSpace(BaseUrlDraft))
            {
                await _settings.SetAsync("nim.base_url", BaseUrlDraft.Trim());
                _nim.SetBaseUrl(BaseUrlDraft.Trim());
            }
            StatusMessage = $"Model saved: {model}";
        }
        catch (Exception ex)
        {
            StatusMessage = "Save failed: " + ex.Message;
        }
        finally
        {
            IsBusy = false;
            (SaveModelCommand as AsyncRelayCommand)?.RaiseCanExecuteChanged();
        }
    }

    private async Task FetchModelsAsync()
    {
        try
        {
            var models = await _client.ListModelsAsync();
            AvailableModels.Clear();
            foreach (var m in models.Select(x => x.Id).OrderBy(x => x, StringComparer.Ordinal))
            {
                AvailableModels.Add(m);
            }
            if (AvailableModels.Count > 0 && string.IsNullOrWhiteSpace(ModelDraft))
            {
                ModelDraft = AvailableModels[0];
            }
            StatusMessage = AvailableModels.Count > 0
                ? $"{AvailableModels.Count} model(s) available for this key."
                : "This endpoint does not expose a model list — enter a Model ID manually.";
        }
        catch (NimApiException ex)
        {
            StatusMessage = "Could not fetch models: " + ex.UserMessage;
        }
        catch (Exception ex)
        {
            StatusMessage = "Could not fetch models: " + ex.Message;
        }
    }

    private async Task ClearMemoriesAsync()
    {
        var confirmed = System.Windows.MessageBox.Show(
            $"Erase all {MemoryCount} long-term memories?\n\n" +
            "J.O.I will create a database backup in:\n" + _paths.BackupDirectory +
            "\n\nContinue?",
            "Erase memories", System.Windows.MessageBoxButton.YesNo, System.Windows.MessageBoxImage.Warning);
        if (confirmed != System.Windows.MessageBoxResult.Yes) return;

        IsBusy = true;
        try
        {
            await using var conn = await _db.OpenConnectionAsync();
            var backup = await _db.BackupAsync(conn, JoiDatabase.CurrentSchemaVersion);
            await _memories.ClearAsync();
            MemoryCount = 0;
            StatusMessage = "Memories erased. Backup: " + System.IO.Path.GetFileName(backup);
        }
        catch (Exception ex)
        {
            StatusMessage = "Could not erase memories: " + ex.Message;
        }
        finally
        {
            IsBusy = false;
            (ClearMemoriesCommand as AsyncRelayCommand)?.RaiseCanExecuteChanged();
        }
    }

    private async Task CheckDatabaseAsync()
    {
        IsBusy = true;
        try
        {
            var ok = await _db.CheckIntegrityAsync();
            DbStatus = ok ? 1 : 0;
            DbStatusText = ok ? "✓ Database healthy" : "✗ Integrity check failed";
            var backups = System.IO.Directory.Exists(_paths.BackupDirectory)
                ? System.IO.Directory.GetFiles(_paths.BackupDirectory, "joi-*.db").Length
                : 0;
            StatusMessage = $"Integrity check {(ok ? "passed" : "FAILED")}. Backups on disk: {backups}.";
        }
        catch (Exception ex)
        {
            DbStatus = 0;
            DbStatusText = "✗ " + ex.Message;
        }
        finally
        {
            IsBusy = false;
            (CheckDatabaseCommand as AsyncRelayCommand)?.RaiseCanExecuteChanged();
        }
    }
}
