using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Aitasks.Core;

/// <summary>
/// A report as JSON for agents. Property names are part of the command's contract, which
/// skills/aitasks/SKILL.md explains.
/// </summary>
public static class AgentReport
{
    private sealed record Root(
        DateTimeOffset Time, DateTimeOffset CountingSince, int UnusedAfterMinutes,
        long ComputerRamUsedBytes, long ComputerRamTotalBytes, long UnusedBytes, IEnumerable<App> Applications);

    private sealed record App(
        string Name, bool Running, long UnusedBytes, long CommittedBytes, bool SomeNamesUnavailable,
        IEnumerable<Item> Items, IEnumerable<Item> StartedPrograms);

    private sealed record Item(
        ItemKind Kind, IReadOnlyList<string> Names,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DateTimeOffset? NamesReadAt,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ProcessRole? Role,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Folder,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool NoVisibleWindow,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ExcelSession? ExcelSession,
        int ProcessId, bool Unused, int UnusedMinutes, long CommittedBytes, long InRamBytes, double? CpuPercent);

    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
        // The text goes to a program, not into a web page, so Korean names can stay readable.
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public static byte[] ToJson(MonitorReport report) => JsonSerializer.SerializeToUtf8Bytes(new Root(
        report.Time.ToLocalTime(), report.Since.ToLocalTime(), (int)MonitorReport.UnusedAfter.TotalMinutes,
        report.Memory.UsedBytes, report.Memory.TotalBytes, report.UnusedBytes,
        report.Apps.OrderByDescending(a => a.UnusedBytes).ThenByDescending(a => a.CommittedBytes).Select(a => new App(
            a.Name, a.IsRunning, a.UnusedBytes, a.CommittedBytes, a.NamesUnavailable,
            Items(a.Items, canBeUnused: true), Items(a.Started, canBeUnused: false)))), Options);

    /// <param name="canBeUnused">Started programs are never counted as unused, as in the panel.</param>
    private static IEnumerable<Item> Items(IReadOnlyList<ItemUsage> items, bool canBeUnused) =>
        items.OrderByDescending(i => i.CommittedBytes).Select(i => new Item(
            i.Kind, i.Names, i.NamesReadAt?.ToLocalTime(), i.Role, i.Folder, i.HasNoWindow, i.ExcelSession, i.Key.Id,
            canBeUnused && i.UnusedFor >= MonitorReport.UnusedAfter, (int)i.UnusedFor.TotalMinutes,
            i.CommittedBytes, i.InRamBytes,
            i.CpuShare is { } share ? Math.Round(share * 100, 1) : null));
}
