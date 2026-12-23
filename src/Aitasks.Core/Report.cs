namespace Aitasks.Core;

/// <summary>An application chosen by the user. The name is kept to show when it is not running.</summary>
public sealed record SelectedApp(string Id, string Name);

/// <summary>An application that could be chosen, with what it would report.</summary>
public sealed record RunningApp(string Id, string Name, long CommittedBytes);

public enum ItemKind
{
    Process,
    Session,
    /// <summary>One or more workbooks held by the same process.</summary>
    Workbook,
    /// <summary>What is left of an application once its described items are taken out.</summary>
    Rest,
}

public enum ProcessRole
{
    Main, Server, ServerHelper, Renderer, Extension, Gpu, Network, Audio, Storage, Utility, CrashHandler,
}

/// <param name="Names">Empty when unknown. Several when the item holds several things.</param>
/// <param name="HasNoWindow">The item is known to have nothing on screen.</param>
public sealed record ItemUsage(
    ProcessKey Key,
    ItemKind Kind,
    IReadOnlyList<string> Names,
    string? Folder,
    long CommittedBytes,
    long InRamBytes,
    double? CpuShare,
    TimeSpan UnusedFor,
    bool HasNoWindow = false,
    ProcessRole? Role = null,
    ExcelSession? ExcelSession = null);

/// <summary>Own items and started programs are both counted in the totals.</summary>
/// <param name="NamesUnavailable">An adapter could not read some of the names.</param>
public sealed record AppUsage(string Id, string Name, IReadOnlyList<ItemUsage> Items, IReadOnlyList<ItemUsage> Started, bool NamesUnavailable = false)
{
    public bool IsRunning => Items.Count > 0;
    public long CommittedBytes => Items.Sum(i => i.CommittedBytes) + Started.Sum(i => i.CommittedBytes);
    public IEnumerable<ItemUsage> Unused => Items.Where(i => i.UnusedFor >= MonitorReport.UnusedAfter);
    public IEnumerable<ItemUsage> RecentlyUsed => Items.Where(i => i.UnusedFor < MonitorReport.UnusedAfter);
    public long UnusedBytes => Unused.Sum(i => i.CommittedBytes);
}

/// <param name="Since">When collection began. Nothing can be reported as unused from before this.</param>
public sealed record MonitorReport(
    DateTimeOffset Time,
    DateTimeOffset Since,
    SystemMemory Memory,
    IReadOnlyList<AppUsage> Apps)
{
    public static readonly TimeSpan UnusedAfter = TimeSpan.FromHours(1);
    public long UnusedBytes => Apps.Sum(a => a.UnusedBytes);
    public int UnusedCount => Apps.Sum(a => a.Unused.Count());
}
