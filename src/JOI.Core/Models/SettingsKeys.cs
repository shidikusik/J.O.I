namespace JOI.Core.Models;

/// <summary>Canonical keys for persisted application settings.</summary>
public static class SettingsKeys
{
    public const string ModelId = "ai.model_id";
    public const string FirstLaunchCompleted = "app.first_launch_completed";
    public const string AutostartEnabled = "app.autostart";
    public const string StartMinimized = "app.start_minimized";
    public const string NotificationsEnabled = "app.notifications";
    public const string AvatarImagePath = "avatar.image_path";
    public const string WindowPlacement = "ui.window_placement";
    public const string CompactPlacement = "ui.compact_placement";
    public const string UiMode = "ui.mode";
    public const string ChatFontSize = "ui.font_size";

    public const string VoiceEnabled = "voice.enabled";
    public const string VoiceName = "voice.name";
    public const string VoiceRate = "voice.rate";
    public const string VoiceVolume = "voice.volume";
    public const string VoiceOutputDevice = "voice.output_device";
    public const string InputDevice = "voice.input_device";
    public const string SttCulture = "voice.stt_culture";
    public const string AutoSpeak = "voice.auto_speak";

    public const string HotkeyToggleWindow = "hotkey.toggle_window";
    public const string HotkeyPushToTalk = "hotkey.push_to_talk";

    public const string ApiKeySecretName = "nvidia_api_key";
}
