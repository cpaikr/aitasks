using System.Globalization;
using System.Text.Json;

namespace Aitasks.Core;

/// <summary>
/// Reads the file Claude Code keeps for each running session. The format is internal to Claude
/// and may change, so anything missing leaves that detail unknown. The folder also holds
/// ".key" files, which must never be opened.
/// </summary>
public sealed class ClaudeAdapter(string sessionsFolder) : IAppAdapter
{
    private sealed record Cached(DateTime Written, ProcessKey Key, ItemDetails Details);

    private Dictionary<int, Cached> _cache = [];

    public static ClaudeAdapter ForThisUser()
    {
        var configured = Environment.GetEnvironmentVariable("CLAUDE_CONFIG_DIR");
        var folder = string.IsNullOrWhiteSpace(configured)
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".claude")
            : configured;
        return new ClaudeAdapter(Path.Combine(folder, "sessions"));
    }

    public bool AppliesTo(string imageName) => imageName.Equals("claude.exe", StringComparison.OrdinalIgnoreCase);

    public AdapterReading Read(IReadOnlyList<ProcessSample> running)
    {
        // Without the folder there are no sessions, only the desktop app.
        if (!Directory.Exists(sessionsFolder)) return new AdapterReading(new Dictionary<ProcessKey, ItemDetails>(), true);

        var runningById = running.Where(p => AppliesTo(p.ImageName)).ToDictionary(p => p.Key.Id, p => p.Key);
        var cache = new Dictionary<int, Cached>();
        var complete = true;
        foreach (var file in new DirectoryInfo(sessionsFolder).EnumerateFiles("*.json"))
        {
            if (file.Extension != ".json"
                || !int.TryParse(Path.GetFileNameWithoutExtension(file.Name), NumberStyles.None, CultureInfo.InvariantCulture, out var id)
                || !runningById.TryGetValue(id, out var process)) continue;

            var known = _cache.GetValueOrDefault(id) is { } cached && cached.Key == process ? cached : null;
            if (known?.Written == file.LastWriteTimeUtc)
            {
                cache[id] = known;
                continue;
            }
            try
            {
                // A file whose start time differs was left by an earlier process with this ID.
                if (Parse(file.FullName) is var (start, details) && start == process.StartFileTime)
                    cache[id] = new Cached(file.LastWriteTimeUtc, process, details);
            }
            catch (FileNotFoundException)
            {
                // The session ended while the folder was being read.
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or FormatException)
            {
                // Claude may be writing the file now, so keep what was last read and try again.
                if (known is not null) cache[id] = known;
                else complete = false;
            }
        }
        _cache = cache;
        return new AdapterReading(cache.Values.ToDictionary(c => c.Key, c => c.Details), complete);
    }

    private static (long Start, ItemDetails Details) Parse(string file)
    {
        using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var document = JsonDocument.Parse(stream);
        var root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object || !long.TryParse(Text(root, "procStart"), out var start))
            throw new FormatException("A Claude session file has no usable start time.");

        var state = Text(root, "status") switch
        {
            "idle" => ReportedState.Idle,
            "busy" => ReportedState.Busy,
            _ => ReportedState.Unknown,
        };
        DateTimeOffset? changed = root.TryGetProperty("statusUpdatedAt", out var at)
            && at.ValueKind == JsonValueKind.Number && at.TryGetInt64(out var milliseconds)
            && milliseconds is > 0 and < 253_402_300_800_000
                ? DateTimeOffset.FromUnixTimeMilliseconds(milliseconds)
                : null;
        return (start, new ItemDetails(ItemKind.Session, Text(root, "name") is { } name ? [name] : [], Text(root, "cwd"), state,
            state == ReportedState.Idle ? changed : null));
    }

    private static string? Text(JsonElement root, string name) =>
        !root.TryGetProperty(name, out var value) ? null
        : value.ValueKind == JsonValueKind.Number ? value.GetRawText()
        : value.ValueKind == JsonValueKind.String && value.GetString()?.Trim() is { Length: > 0 } text ? text
        : null;
}
