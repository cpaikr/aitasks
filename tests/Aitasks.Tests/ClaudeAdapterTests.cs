using Aitasks.Core;

namespace Aitasks.Tests;

public sealed class ClaudeAdapterTests : IDisposable
{
    private static readonly ProcessKey Running = new(41, 134424020119121064);
    private readonly string _folder = Directory.CreateTempSubdirectory("aitasks-test-").FullName;
    private readonly ClaudeAdapter _adapter;

    public ClaudeAdapterTests() => _adapter = new ClaudeAdapter(_folder);

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private void Write(string content, int id = 41, int minute = 0)
    {
        var file = Path.Combine(_folder, $"{id}.json");
        File.WriteAllText(file, content);
        File.SetLastWriteTimeUtc(file, new DateTime(2027, 1, 4, 9, minute, 0, DateTimeKind.Utc));
    }

    private AdapterReading Read() => _adapter.Read([Make.Process(Running.Id, 0, "claude.exe", start: Running.StartFileTime)]);

    [Fact]
    public void A_session_is_matched_to_its_process()
    {
        Write("""{"pid":41,"procStart":"134424020119121064","name":" 월말 정리 ","cwd":"C:\\work\\billing","status":"idle","statusUpdatedAt":1797928736540}""");
        var item = Assert.Single(Read().Items);
        Assert.Equal(Running, item.Key);
        Assert.Equivalent(new ItemDetails(ItemKind.Session, ["월말 정리"], @"C:\work\billing", ReportedState.Idle,
            DateTimeOffset.FromUnixTimeMilliseconds(1797928736540)), item.Value, strict: true);
    }

    [Fact]
    public void A_file_left_by_an_earlier_process_is_ignored()
    {
        Write("""{"procStart":"1","name":"Old"}""");
        Write("""{"procStart":"134424020119121064","name":"Ended"}""", id: 99);
        var reading = Read();
        Assert.Empty(reading.Items);
        Assert.True(reading.IsComplete);
    }

    [Fact]
    public void Missing_or_unfamiliar_fields_are_unknown()
    {
        Write("""{"procStart":134424020119121064,"name":7,"status":"dreaming","statusUpdatedAt":"soon"}""");
        Assert.Equivalent(new ItemDetails(ItemKind.Session, ["7"], null, ReportedState.Unknown, null), Assert.Single(Read().Items).Value, strict: true);
    }

    [Theory]
    [InlineData("{ half a fi")]
    [InlineData("[]")]
    [InlineData("""{"name":"No start time"}""")]
    public void An_unreadable_file_is_reported(string content)
    {
        Write(content);
        var reading = Read();
        Assert.Empty(reading.Items);
        Assert.False(reading.IsComplete);
    }

    [Fact]
    public void A_damaged_file_whose_id_another_program_now_has_is_ignored()
    {
        Write("{ half a fi");
        Assert.True(_adapter.Read([Make.Process(41, 0, "other.exe")]).IsComplete);
    }

    [Fact]
    public void A_half_written_file_keeps_the_last_details()
    {
        Write("""{"procStart":"134424020119121064","name":"Kept"}""");
        Read();
        Write("{ half", minute: 1);
        var reading = Read();
        Assert.Equal("Kept", Assert.Single(reading.Items).Value.Names.Single());
        Assert.True(reading.IsComplete);
        Write("""{"procStart":"134424020119121064","name":"Renamed"}""", minute: 2);
        Assert.Equal("Renamed", Assert.Single(Read().Items).Value.Names.Single());
    }

    [Fact]
    public void Key_files_are_never_opened()
    {
        // An exclusive lock makes any attempt to open the file fail.
        using var locked = new FileStream(Path.Combine(_folder, "41.key"), FileMode.Create, FileAccess.Write, FileShare.None);
        var reading = Read();
        Assert.True(reading.IsComplete);
        Assert.Empty(reading.Items);
    }

    [Fact]
    public void No_sessions_folder_means_no_sessions() =>
        Assert.True(new ClaudeAdapter(Path.Combine(_folder, "none")).Read([Make.Process(Running.Id, 0, "claude.exe", start: Running.StartFileTime)]).IsComplete);
}
