namespace Jellyfin.Plugin.JellySignup.Services;

/// <summary>Schreibt Dateien atomar und nur für den Dienstnutzer lesbar.</summary>
public static class SafeFile
{
    public static void Write(string path, string content)
    {
        var tmp = path + ".tmp";
        File.WriteAllText(tmp, string.Empty);
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(tmp, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }

        File.WriteAllText(tmp, content);
        File.Move(tmp, path, true);
    }
}
