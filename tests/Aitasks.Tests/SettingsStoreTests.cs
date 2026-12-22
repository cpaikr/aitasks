using Aitasks.Core;

namespace Aitasks.Tests;

public sealed class SettingsStoreTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("aitasks-test-").FullName;
    private string FilePath => Path.Combine(_folder, "settings.json");

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    [Fact]
    public void Settings_are_remembered()
    {
        new SettingsStore(FilePath).Save(new Settings { Apps = [new("program:a.exe", "가나다")], Language = LanguageChoice.Korean });
        var loaded = new SettingsStore(FilePath).Load();
        Assert.Equal(new SelectedApp("program:a.exe", "가나다"), loaded.Apps.Single());
        Assert.Equal(LanguageChoice.Korean, loaded.Language);
    }

    [Theory]
    [InlineData("{ not json")]
    [InlineData("null")]
    [InlineData("""{"Apps":[{"Id":null,"Name":"A"}]}""")]
    public void Unreadable_settings_are_set_aside(string content)
    {
        File.WriteAllText(FilePath, content);
        Assert.Empty(new SettingsStore(FilePath).Load().Apps);
        Assert.Equal(content, File.ReadAllText(FilePath + ".unreadable"));
    }
}
