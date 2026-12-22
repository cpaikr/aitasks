using Aitasks.Core;

namespace Aitasks.Tests;

internal sealed class FakePrograms : IProgramInfo
{
    public Dictionary<int, string> Paths { get; } = [];
    public Dictionary<string, string> Descriptions { get; } = [];
    public string? PathOf(ProcessKey key) => Paths.GetValueOrDefault(key.Id);
    public string? DescriptionOf(string path) => Descriptions.GetValueOrDefault(path);
    public void Forget(IReadOnlySet<ProcessKey> running) { }
}

internal sealed class FakeAdapter : IAppAdapter
{
    public Dictionary<ProcessKey, ItemDetails> Items { get; } = [];
    public Exception? Error { get; set; }
    public Action? OnRead { get; set; }
    public bool AppliesTo(string imageName) => imageName == "a.exe";
    public AdapterReading Read(IReadOnlyList<ProcessSample> running)
    {
        OnRead?.Invoke();
        return Error is null ? new(Items, true) : throw Error;
    }
}

internal sealed class FakeClock : TimeProvider
{
    public DateTimeOffset Now { get; set; } = new(2027, 1, 4, 9, 0, 0, TimeSpan.Zero);
    /// <summary>How far someone has moved the clock, which no time passing explains.</summary>
    public TimeSpan Moved { get; set; }
    public override DateTimeOffset GetUtcNow() => Now + Moved;
    public override long TimestampFrequency => TimeSpan.TicksPerSecond;
    public override long GetTimestamp() => Now.Ticks;
}

internal static class Make
{
    public const string ClaudePackage = @"C:\Program Files\WindowsApps\Claude_1.2.3.0_x64__abc123\app\claude.exe";

    public static ProcessSample Process(int id, int parent, string name, long committed = 100, double cpuSeconds = 0, long start = 0) =>
        new(new ProcessKey(id, start == 0 ? id : start), parent, name, committed / 2, committed, TimeSpan.FromSeconds(cpuSeconds));
}
