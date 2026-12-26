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
    Main, Server, ServerHelper,
    /// <summary>One or more web pages in a browser.</summary>
    Renderer,
    /// <summary>A desktop app's own window, or a page open inside it. The two look the same from outside.</summary>
    Window,
    Extension, Gpu, Network, Audio, Storage, Utility, CrashHandler,
}

/// <param name="Names">Empty when unknown. Several when the item holds several things.</param>
/// <param name="HasNoWindow">The item is known to have nothing on screen.</param>
/// <param name="NamesReadAt">When names were read that may have changed since. Null when they are current.</param>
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
    ExcelSession? ExcelSession = null,
    DateTimeOffset? NamesReadAt = null);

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
/// <param name="Others">
/// Applications that were not chosen, when asked for. Each process counts once, under its own
/// program, and processes already counted under a chosen application are left out.
/// </param>
public sealed record MonitorReport(
    DateTimeOffset Time,
    DateTimeOffset Since,
    SystemMemory Memory,
    IReadOnlyList<AppUsage> Apps,
    IReadOnlyList<AppUsage>? Others = null)
{
    public static readonly TimeSpan UnusedAfter = TimeSpan.FromHours(1);
    public long UnusedBytes => Apps.Sum(a => a.UnusedBytes);
    public int UnusedCount => Apps.Sum(a => a.Unused.Count());
}
