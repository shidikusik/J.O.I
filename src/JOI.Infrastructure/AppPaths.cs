using System.Runtime.InteropServices;

namespace JOI.Infrastructure;

/// <summary>
/// Well-known locations for the database, logs, backups and assets.
/// Windows: %LOCALAPPDATA%\JOI — Linux/macOS (tests): ~/.local/share/JOI.
/// </summary>
public sealed class AppPaths
{
    public AppPaths(string? rootOverride = null)
    {
        Root = rootOverride ?? DefaultRoot();
        DataDirectory = Path.Combine(Root, "data");
        LogDirectory = Path.Combine(Root, "logs");
        BackupDirectory = Path.Combine(Root, "data", "backups");
        AssetDirectory = Path.Combine(Root, "assets");
        TempDirectory = Path.Combine(Root, "temp");
    }

    public string Root { get; }
    public string DataDirectory { get; }
    public string LogDirectory { get; }
    public string BackupDirectory { get; }
    public string AssetDirectory { get; }
    public string TempDirectory { get; }

    public string DatabaseFile => Path.Combine(DataDirectory, "joi.db");
    public string AppLogFile => Path.Combine(LogDirectory, "joi.log");
    public string ErrorLogFile => Path.Combine(LogDirectory, "errors.log");

    /// <summary>Creates every directory (idempotent).</summary>
    public void EnsureCreated()
    {
        Directory.CreateDirectory(DataDirectory);
        Directory.CreateDirectory(LogDirectory);
        Directory.CreateDirectory(BackupDirectory);
        Directory.CreateDirectory(AssetDirectory);
        Directory.CreateDirectory(TempDirectory);
    }

    private static string DefaultRoot()
    {
        if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
        {
            var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            return Path.Combine(string.IsNullOrWhiteSpace(local) ? "." : local, "JOI");
        }

        var xdg = Environment.GetEnvironmentVariable("XDG_DATA_HOME");
        if (!string.IsNullOrWhiteSpace(xdg)) return Path.Combine(xdg, "JOI");
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        return Path.Combine(string.IsNullOrWhiteSpace(home) ? "." : home, ".local", "share", "JOI");
    }
}
