using Aitasks.Core;

namespace Aitasks.Panel;

/// <summary>Errors only. Never write session, folder or workbook names here.</summary>
internal static class Log
{
    private const long MaximumBytes = 256 << 10;

    public static void Write(Exception error)
    {
        try
        {
            Directory.CreateDirectory(SettingsStore.DefaultFolder);
            var file = Path.Combine(SettingsStore.DefaultFolder, "errors.log");
            if (File.Exists(file) && new FileInfo(file).Length > MaximumBytes) File.Delete(file);
            File.AppendAllText(file, $"{DateTimeOffset.Now:O} {error}{Environment.NewLine}");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Nowhere left to report to.
        }
    }
}
