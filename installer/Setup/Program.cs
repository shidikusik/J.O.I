using System.Diagnostics;
using System.IO.Compression;
using System.Reflection;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace JoiSetup;

/// <summary>
/// J.O.I per-user installer: extracts the embedded self-contained app payload to
/// %LOCALAPPDATA%\Programs\J.O.I, creates shortcuts and the HKCU uninstall entry.
/// Run with --uninstall to remove the app (chat data in %LOCALAPPDATA%\J.O.I is kept).
/// </summary>
internal static class Program
{
    private const string AppName = "J.O.I";
    private const string AppExe = "JOI.exe";
    private const string Version = "1.0.0";
    private const string UninstallSubKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\J.O.I";

    private const uint MbOk = 0x00000000;
    private const uint MbYesNo = 0x00000004;
    private const uint MbIconQuestion = 0x00000020;
    private const uint MbIconError = 0x00000010;
    private const uint MbIconInfo = 0x00000040;
    private const int IdYes = 6;

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int MessageBoxW(IntPtr hWnd, string text, string caption, uint type);

    private static bool Ask(string text, string caption) =>
        MessageBoxW(IntPtr.Zero, text, caption, MbYesNo | MbIconQuestion) == IdYes;

    private static void Info(string text, string caption) =>
        MessageBoxW(IntPtr.Zero, text, caption, MbOk | MbIconInfo);

    private static void Fail(string text) =>
        MessageBoxW(IntPtr.Zero, text, "J.O.I Setup", MbOk | MbIconError);

    private static string InstallDir => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Programs", AppName);

    private static string DataDir => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        AppName);

    private static string StartMenuDir => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.Programs), AppName);

    private static string DesktopShortcut => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), $"{AppName}.lnk");

    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Any(a => a.Equals("--uninstall", StringComparison.OrdinalIgnoreCase)))
 return Uninstall();

        var installDir = InstallDir;
        var exePath = Path.Combine(installDir, AppExe);

        var proceed = Ask(
            $"Install {AppName}?\n\n" +
            $"Location:\n{installDir}\n\n" +
            $"Chat data is stored separately in:\n{DataDir}\n" +
            $"(it is kept if you uninstall later).",
            "J.O.I Setup");
        if (!proceed) return 0;

        try
        {
            Directory.CreateDirectory(installDir);

            using (var payload = Assembly.GetExecutingAssembly().GetManifestResourceStream("payload.zip"))
            {
                if (payload is null)
                    throw new InvalidOperationException("Installer payload is missing (payload.zip).");
                ZipFile.ExtractToDirectory(payload, installDir, overwriteFiles: true);
            }

            if (!File.Exists(exePath))
                throw new FileNotFoundException($"{AppExe} was not extracted.", exePath);

            CreateShortcuts(installDir, exePath);
            WriteUninstallInfo(installDir, exePath);

            if (Ask($"Installation complete.\n\nLaunch {AppName} now?", "J.O.I Setup"))
            {
                Process.Start(new ProcessStartInfo(exePath) { WorkingDirectory = installDir });
            }

            return 0;
        }
        catch (Exception ex)
        {
            Fail($"Installation failed:\n\n{ex.Message}");
            return 1;
        }
    }

    private static void CreateShortcuts(string installDir, string exePath)
    {
        try
        {
            var icon = Path.Combine(installDir, AppExe);
            Directory.CreateDirectory(StartMenuDir);

            dynamic shell = Activator.CreateInstance(
                Type.GetTypeFromProgID("WScript.Shell")
                ?? throw new InvalidOperationException("WScript.Shell is unavailable."))!;

            dynamic start = shell.CreateShortcut(Path.Combine(StartMenuDir, $"{AppName}.lnk"));
            start.TargetPath = exePath;
            start.WorkingDirectory = installDir;
            start.IconLocation = icon;
            start.Description = "J.O.I — personal AI companion";
            start.Save();

            dynamic desktop = shell.CreateShortcut(DesktopShortcut);
            desktop.TargetPath = exePath;
            desktop.WorkingDirectory = installDir;
            desktop.IconLocation = icon;
            desktop.Description = "J.O.I — personal AI companion";
            desktop.Save();
        }
        catch
        {
            // Shortcuts are convenience — a failure must not abort the install.
        }
    }

    private static void WriteUninstallInfo(string installDir, string exePath)
    {
        using var key = Registry.CurrentUser.CreateSubKey(UninstallSubKey, writable: true);
        if (key is null) return;

        var sizeKb = (int)Math.Min(int.MaxValue,
            Directory.EnumerateFiles(installDir, "*", SearchOption.AllDirectories)
                     .Sum(f => new FileInfo(f).Length) / 1024);

        key.SetValue("DisplayName", AppName);
        key.SetValue("DisplayVersion", Version);
        key.SetValue("Publisher", "J.O.I");
        key.SetValue("DisplayIcon", exePath);
        key.SetValue("InstallLocation", installDir);
        key.SetValue("UninstallString", $"\"{exePath}\" --uninstall");
        key.SetValue("QuietUninstallString", $"\"{exePath}\" --uninstall");
        key.SetValue("NoModify", 1, RegistryValueKind.DWord);
        key.SetValue("NoRepair", 1, RegistryValueKind.DWord);
        key.SetValue("EstimatedSize", sizeKb, RegistryValueKind.DWord);
    }

    private static int Uninstall()
    {
        var confirmed = Ask(
            $"Uninstall {AppName}?\n\n" +
            $"The program files will be removed.\n" +
            $"Your chat data in:\n{DataDir}\nwill be KEPT.",
            "J.O.I Setup");
        if (!confirmed) return 0;

        try
        {
            try { Registry.CurrentUser.DeleteSubKeyTree(UninstallSubKey, throwOnMissingSubKey: false); } catch { /* best effort */ }

            TryDelete(DesktopShortcut);
            TryDelete(Path.Combine(StartMenuDir, $"{AppName}.lnk"));
            try { Directory.Delete(StartMenuDir, recursive: true); } catch { /* may be non-empty or missing */ }

            var installDir = InstallDir;
            if (Directory.Exists(installDir))
            {
                // Files in use (app still running) → tell the user instead of failing silently.
                try
                {
                    Directory.Delete(installDir, recursive: true);
                }
                catch (IOException)
                {
                    Fail("Some files are in use. Close J.O.I and try again.");
                    return 1;
                }
            }

            Info($"{AppName} has been uninstalled.\n\nYour chat data was kept in:\n{DataDir}",
                "J.O.I Setup");
            return 0;
        }
        catch (Exception ex)
        {
            Fail($"Uninstall failed:\n\n{ex.Message}");
            return 1;
        }
    }

    private static void TryDelete(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); } catch { /* best effort */ }
    }
}
