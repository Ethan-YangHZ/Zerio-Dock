namespace CedroModernDock.Infrastructure.Windows.Adapters;

using Microsoft.Win32;

/// <summary>
/// Manages Windows auto-start registration via the Registry Run key.
/// Adds/removes the app from HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Run.
/// </summary>
public static class AutoStartHelper
{
    private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string AppName = "CedroModernDock";

    /// <summary>Returns true if the app is registered for auto-start.</summary>
    public static bool IsAutoStartEnabled()
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath);
        return key?.GetValue(AppName) != null;
    }

    /// <summary>Registers the app to start on Windows login.</summary>
    public static void EnableAutoStart()
    {
        using var key = Registry.CurrentUser.CreateSubKey(RunKeyPath);
        if (key != null)
        {
            string exePath = Environment.ProcessPath ?? Application.ExecutablePath;
            string command = BuildAutoStartCommand(exePath);
            if (!string.Equals(key.GetValue(AppName) as string, command, StringComparison.Ordinal))
                key.SetValue(AppName, command);
        }
    }

    /// <summary>Local deployment must inherit the same SDK and APPDATA as a manual launch.</summary>
    public static string BuildAutoStartCommand(string executablePath)
    {
        string executable = Path.GetFullPath(executablePath);
        for (var directory = new DirectoryInfo(Path.GetDirectoryName(executable)!); directory != null; directory = directory.Parent)
        {
            string expected = Path.Combine(directory.FullName, "dotnet", "src", "CedroModernDock", "bin", "Release", "net9.0-windows", "CedroModernDock.exe");
            string localPayloadRoot = Path.Combine(directory.FullName, ".local") + Path.DirectorySeparatorChar;
            bool projectPayload = executable.StartsWith(localPayloadRoot, StringComparison.OrdinalIgnoreCase)
                && string.Equals(Path.GetFileName(executable), "CedroModernDock.exe", StringComparison.OrdinalIgnoreCase)
                && string.Equals(Path.GetFileName(Path.GetDirectoryName(executable)), "runtime", StringComparison.OrdinalIgnoreCase);
            if (!projectPayload && !string.Equals(executable, expected, StringComparison.OrdinalIgnoreCase)) continue;
            string launcher = Path.Combine(directory.FullName, "本地部署", "Start-Cedro.ps1");
            if (!File.Exists(launcher)) continue;
            string powershell = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "WindowsPowerShell", "v1.0", "powershell.exe");
            return $"\"{powershell}\" -NoProfile -NonInteractive -WindowStyle Hidden -ExecutionPolicy Bypass -File \"{launcher}\"";
        }
        return $"\"{executable}\"";
    }

    /// <summary>Removes the app from auto-start.</summary>
    public static void DisableAutoStart()
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: true);
        key?.DeleteValue(AppName, false);
    }
}
