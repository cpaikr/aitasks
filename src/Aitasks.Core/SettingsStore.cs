using System.Text.Json;
using System.Text.Json.Serialization;

namespace Aitasks.Core;

[JsonConverter(typeof(JsonStringEnumConverter<LanguageChoice>))]
public enum LanguageChoice { SameAsWindows, English, Korean }

public sealed record Settings
{
    public IReadOnlyList<SelectedApp> Apps { get; init; } = [];
    public LanguageChoice Language { get; init; }
}

public sealed class SettingsStore(string file)
{
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    public static string DefaultFolder { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "aitasks");

    public static SettingsStore ForThisUser() => new(Path.Combine(DefaultFolder, "settings.json"));

    /// <summary>
    /// Settings that make no sense are set aside, not overwritten, and the defaults are used.
    /// A file that cannot be opened or set aside is an error: saving over it would lose it.
    /// </summary>
    public Settings Load()
    {
        if (!File.Exists(file)) return new Settings();
        try
        {
            var settings = JsonSerializer.Deserialize<Settings>(File.ReadAllText(file), Options);
            if (settings?.Apps is not null && settings.Apps.All(a => a is { Id: not null, Name: not null }))
                return settings with { Apps = [.. settings.Apps.DistinctBy(a => a.Id)] };
        }
        catch (JsonException)
        {
        }
        File.Move(file, file + ".unreadable", overwrite: true);
        return new Settings();
    }

    public void Save(Settings settings)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        // Replace in one step so that a crash cannot leave a half-written file.
        var temporary = file + ".new";
        File.WriteAllText(temporary, JsonSerializer.Serialize(settings, Options));
        File.Move(temporary, file, overwrite: true);
    }
}
