namespace Aitasks.Core;

/// <summary>
/// Collects samples and reports on them. Every process is followed, not only the chosen ones,
/// so that a newly chosen application already has its unused time.
/// </summary>
public sealed class UsageMonitor(
    Func<IReadOnlyList<ProcessSample>> takeSnapshot,
    Func<SystemMemory> readMemory,
    IProgramInfo programs,
    TimeProvider clock,
    IReadOnlyList<IAppAdapter> adapters,
    Action<Exception>? adapterFailed = null)
{
    // Reading Windows and the adapters' files can be slow, so it happens outside the lock that
    // Report and RunningApps need on the interface thread.
    private readonly Lock _sampling = new();
    private readonly Lock _lock = new();
    private readonly Dictionary<ProcessKey, ProcessActivity> _activity = [];
    private readonly HashSet<IAppAdapter> _failedAdapters = [];
    private State? _state;
    private (DateTimeOffset Time, long Timestamp)? _began;

    /// <param name="Time">Unaffected by changes to the computer's clock. Every duration uses it.</param>
    /// <param name="ClockTime">What the clock said, for comparing with times from elsewhere.</param>
    /// <param name="Idle">When items became idle, for those whose application says so.</param>
    private sealed record State(DateTimeOffset Time, DateTimeOffset ClockTime, DateTimeOffset Since, SystemMemory Memory, ProcessTree Tree,
        IReadOnlyDictionary<ProcessKey, ItemDetails> Details, IReadOnlyDictionary<ProcessKey, IdleStart> Idle, IReadOnlyList<IAppAdapter> Incomplete);

    /// <param name="Reported">The application's own time, from the computer's clock.</param>
    /// <param name="Time">The same moment as in <see cref="State.Time"/>.</param>
    private readonly record struct IdleStart(DateTimeOffset Reported, DateTimeOffset Time);

    public static UsageMonitor ForThisComputer(Action<Exception>? adapterFailed = null, Func<ChromeTasks?>? readChromeTasks = null) =>
        new(ProcessSnapshot.Take, SystemMemory.Read, new ProgramInfo(), TimeProvider.System,
            [ClaudeAdapter.ForThisUser(), ExcelAdapter.ForThisComputer(), ChromiumAdapter.ForThisComputer(readChromeTasks)], adapterFailed);

    public void Sample()
    {
        lock (_sampling)
        {
            var samples = takeSnapshot();
            var clockTime = clock.GetUtcNow();
            var began = _began ??= (clockTime, clock.GetTimestamp());
            var now = began.Time + clock.GetElapsedTime(began.Timestamp);
            var memory = readMemory();
            var (details, incomplete) = ReadAdapters(samples);
            var running = samples.Select(s => s.Key).ToHashSet();
            lock (_lock)
            {
                foreach (var sample in samples)
                {
                    if (_activity.TryGetValue(sample.Key, out var activity)) activity.Observe(sample, now);
                    else _activity[sample.Key] = new ProcessActivity(sample, now, _state?.Time);
                }
                foreach (var ended in _activity.Keys.Where(k => !running.Contains(k)).ToList()) _activity.Remove(ended);
                programs.Forget(running);
                var idle = new Dictionary<ProcessKey, IdleStart>();
                foreach (var (key, item) in details)
                {
                    if (item is not { State: ReportedState.Idle, IdleSince: { } reported }) continue;
                    // Convert each reported time once. Doing it again after the clock has moved
                    // would add the change to the idle time.
                    idle[key] = _state is not null && _state.Idle.TryGetValue(key, out var known) && known.Reported == reported
                        ? known
                        : new IdleStart(reported, now - (clockTime - reported));
                }
                _state = new State(now, clockTime, began.Time, memory, new ProcessTree(samples, programs), details, idle, incomplete);
            }
        }
    }

    /// <param name="includeOthers">Also report the applications that were not chosen.</param>
    public MonitorReport Report(IReadOnlyList<SelectedApp> selection, bool includeOthers = false)
    {
        lock (_lock)
        {
            var state = Current();
            var assigned = state.Tree.Assign(selection.Select(a => a.Id).ToHashSet());
            var apps = selection.Select(app => Usage(app, assigned[app.Id].ToList(), state)).ToList();
            return new MonitorReport(state.ClockTime, state.ClockTime - (state.Time - state.Since), state.Memory, apps,
                includeOthers ? Others(assigned.SelectMany(a => a).Select(a => a.Process.Key).ToHashSet(), state) : null);
        }
    }

    private List<AppUsage> Others(HashSet<ProcessKey> counted, State state) =>
        [.. state.Tree.Samples.Where(p => !counted.Contains(p.Key)).GroupBy(state.Tree.AppIdOf)
            .Select(group => Usage(new SelectedApp(group.Key, NameOf(group, state.Tree)), [.. group.Select(p => (p, Belonging.Own))], state))];

    /// <summary>Applications running now, largest first.</summary>
    public IReadOnlyList<RunningApp> RunningApps()
    {
        lock (_lock)
        {
            var tree = Current().Tree;
            return [.. tree.Samples.GroupBy(tree.AppIdOf)
                .Select(group => new RunningApp(
                    group.Key,
                    NameOf(group, tree),
                    tree.Assign(new HashSet<string> { group.Key })[group.Key].Sum(p => p.Process.CommittedBytes)))
                .OrderByDescending(a => a.CommittedBytes)];
        }
    }

    private State Current() => _state ?? throw new InvalidOperationException("Take a sample before reading figures.");

    private string NameOf(IGrouping<string, ProcessSample> app, ProcessTree tree)
    {
        // The process that nothing else in the application started names it best.
        var main = app.Where(p => tree.ParentOf(p) is not { } parent || tree.AppIdOf(parent) != app.Key)
            .DefaultIfEmpty(app.First())
            .MaxBy(p => p.CommittedBytes)!;
        return programs.PathOf(main.Key) is { } path && programs.DescriptionOf(path) is { } description
            ? description
            : Path.GetFileNameWithoutExtension(main.ImageName);
    }

    /// <summary>An adapter must never take the basic figures down with it.</summary>
    private (Dictionary<ProcessKey, ItemDetails> Details, List<IAppAdapter> Incomplete) ReadAdapters(IReadOnlyList<ProcessSample> running)
    {
        var details = new Dictionary<ProcessKey, ItemDetails>();
        var incomplete = new List<IAppAdapter>();
        foreach (var adapter in adapters)
        {
            try
            {
                var reading = adapter.Read(running);
                foreach (var (key, item) in reading.Items) details[key] = item;
                if (!reading.IsComplete) incomplete.Add(adapter);
            }
            catch (Exception e)
            {
                incomplete.Add(adapter);
                if (_failedAdapters.Add(adapter)) adapterFailed?.Invoke(e);
            }
        }
        return (details, incomplete);
    }

    private AppUsage Usage(SelectedApp app, List<(ProcessSample Process, Belonging Belonging)> processes, State state)
    {
        var own = processes.Where(p => p.Belonging == Belonging.Own).Select(p => p.Process).ToList();
        var started = processes.Where(p => p.Belonging == Belonging.Started).Select(p => p.Process).ToList();
        var ownKeys = own.Select(p => p.Key).ToHashSet();
        var startedKeys = started.Select(p => p.Key).ToHashSet();

        // A process role labels one row. It must never absorb children or change activity.
        ProcessKey? ItemOf(ProcessSample process, HashSet<ProcessKey> among)
        {
            var steps = 0;
            for (var at = process; at is not null && steps <= state.Tree.Samples.Count; at = state.Tree.ParentOf(at), steps++)
                if (among.Contains(at.Key) && state.Details.GetValueOrDefault(at.Key)?.Kind is ItemKind.Session or ItemKind.Workbook)
                    return at.Key;
            return null;
        }

        var ownByItem = own.ToLookup(p => ItemOf(p, ownKeys));
        var startedByItem = started.ToLookup(p => ItemOf(p, ownKeys));
        var items = ownByItem.Where(g => g.Key is not null)
            .Select(g => DescribedItem(g.Key!.Value, [.. g], [.. startedByItem[g.Key]], state))
            .ToList();
        var rest = ownByItem[null].ToList();
        if (items.Count == 0) items.AddRange(rest.Select(p => ProcessItem(p, state)));
        else if (rest.Count > 0) items.Add(RestItem(app.Name, rest, state.Time));

        // A session started by another application, such as Claude in T3 Code, is one item with
        // everything it runs. All of it is already listed apart from the application's own.
        var startedItems = started.ToLookup(p => ItemOf(p, startedKeys))
            .SelectMany(g => g.Key is { } key ? [DescribedItem(key, [.. g], [], state)] : g.Select(p => ProcessItem(p, state)));

        var namesUnavailable = state.Incomplete.Any(adapter => processes.Any(p => adapter.AppliesTo(p.Process.ImageName)));
        return new AppUsage(app.Id, app.Name, Sorted(items), Sorted(startedItems), namesUnavailable);
    }

    private ItemUsage DescribedItem(ProcessKey key, List<ProcessSample> processes, List<ProcessSample> started, State state)
    {
        var details = state.Details[key];
        // An item can report itself idle while something it started is still working.
        var seen = processes.Concat(started).Max(p => _activity[p.Key].LastSeenUse);
        var lastUsed = details switch
        {
            { State: ReportedState.Busy } => state.Time,
            { State: ReportedState.Idle } when state.Idle.TryGetValue(key, out var idle) => seen > idle.Time ? seen.Value : idle.Time,
            _ => processes.Concat(started).Max(p => _activity[p.Key].LastUsed),
        };
        return Combined(key, details.Kind, details.Names, details.Folder, processes, lastUsed, state.Time) with
        {
            HasNoWindow = details.HasNoWindow,
            ExcelSession = details.ExcelSession,
        };
    }

    private ItemUsage RestItem(string name, List<ProcessSample> processes, DateTimeOffset now) =>
        Combined(processes.MinBy(p => p.Key.StartFileTime)!.Key, ItemKind.Rest, [name], null, processes,
            processes.Max(p => _activity[p.Key].LastUsed), now);

    private ItemUsage Combined(ProcessKey key, ItemKind kind, IReadOnlyList<string> names, string? folder,
        List<ProcessSample> processes, DateTimeOffset lastUsed, DateTimeOffset now)
    {
        var cpu = processes.Select(p => _activity[p.Key].CpuShare).ToList();
        return new ItemUsage(key, kind, names, folder,
            processes.Sum(p => p.CommittedBytes),
            processes.Sum(p => p.InRamBytes),
            cpu.Contains(null) ? null : cpu.Sum(),
            lastUsed < now ? now - lastUsed : TimeSpan.Zero);
    }

    private ItemUsage ProcessItem(ProcessSample process, State state)
    {
        var activity = _activity[process.Key];
        var details = state.Details.GetValueOrDefault(process.Key);
        return new ItemUsage(process.Key, ItemKind.Process, details is { Names.Count: > 0 } ? details.Names : [process.ImageName], null, process.CommittedBytes,
            process.InRamBytes, activity.CpuShare, state.Time - activity.LastUsed,
            Role: details?.Role, NamesReadAt: details?.NamesReadAt);
    }

    private static List<ItemUsage> Sorted(IEnumerable<ItemUsage> items) =>
        [.. items.OrderByDescending(i => i.UnusedFor).ThenByDescending(i => i.CommittedBytes)];
}
