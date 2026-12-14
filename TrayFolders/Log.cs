namespace TrayFolders;

/// <summary>
/// Troubleshooting log, off unless a file named TrayFolders.debug sits next to the exe.
/// Lines go to TrayFolders.log in the same folder.
/// </summary>
internal static class Log
{
    private static readonly object Gate = new();
    private static readonly string? LogPath = Find();

    /// <summary>Only the off-screen tests set this: the lines go to this file instead, with or without TrayFolders.debug.</summary>
    internal static string? PathOverride = null;

    public static bool On => (PathOverride ?? LogPath) != null;

    private static string? Find()
    {
        try
        {
            string? exe = Environment.ProcessPath;
            if (exe == null || !File.Exists(Path.ChangeExtension(exe, ".debug"))) return null;
            return Path.ChangeExtension(exe, ".log");
        }
        catch { return null; }
    }

    public static void Write(string line)
    {
        string? path = PathOverride ?? LogPath;
        if (path == null) return;
        try
        {
            lock (Gate) File.AppendAllText(path, $"{DateTime.Now:HH:mm:ss.fff} {line}{Environment.NewLine}");
        }
        catch { /* a log must never break the app */ }
    }
}
