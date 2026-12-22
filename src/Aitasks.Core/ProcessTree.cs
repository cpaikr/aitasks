namespace Aitasks.Core;

public enum Belonging
{
    /// <summary>One of the application's own processes.</summary>
    Own,
    /// <summary>Another program that the application started.</summary>
    Started,
}

/// <summary>Works out which application each process in a snapshot belongs to.</summary>
public sealed class ProcessTree
{
    // Windows starts ordinary applications through these, so their children are not theirs.
    private static readonly HashSet<string> Launchers = new(StringComparer.OrdinalIgnoreCase)
    {
        "explorer.exe", "sihost.exe", "svchost.exe", "userinit.exe", "winlogon.exe", "RuntimeBroker.exe",
    };

    private readonly Dictionary<int, ProcessSample> _byId;
    private readonly Dictionary<ProcessKey, string> _appIds = [];
    private readonly IProgramInfo _programs;

    public ProcessTree(IReadOnlyList<ProcessSample> samples, IProgramInfo programs)
    {
        Samples = samples;
        _programs = programs;
        _byId = samples.ToDictionary(s => s.Key.Id);
    }

    public IReadOnlyList<ProcessSample> Samples { get; }

    /// <summary>The running parent, or null when it has ended or its ID was reused by a newer process.</summary>
    public ProcessSample? ParentOf(ProcessSample process) =>
        process.ParentId != process.Key.Id
        && _byId.TryGetValue(process.ParentId, out var parent)
        && parent.Key.StartFileTime <= process.Key.StartFileTime
            ? parent
            : null;

    /// <summary>
    /// The application a process is part of. A child running the same program as its parent
    /// takes the parent's identity: Claude keeps its session program outside its package.
    /// </summary>
    public string AppIdOf(ProcessSample process)
    {
        if (_appIds.TryGetValue(process.Key, out var id)) return id;
        // Reserve an answer first so that equal start times cannot cause endless recursion.
        _appIds[process.Key] = AppIdentity.For(process.ImageName, _programs.PathOf(process.Key));
        if (ParentOf(process) is { } parent
            && string.Equals(parent.ImageName, process.ImageName, StringComparison.OrdinalIgnoreCase))
            _appIds[process.Key] = AppIdOf(parent);
        return _appIds[process.Key];
    }

    /// <summary>
    /// Assigns processes to the given applications. Each process counts once, towards the
    /// nearest selected application above it.
    /// </summary>
    public ILookup<string, (ProcessSample Process, Belonging Belonging)> Assign(IReadOnlySet<string> appIds)
    {
        var assigned = new List<(string AppId, ProcessSample Process, Belonging Belonging)>();
        foreach (var process in Samples)
        {
            var visited = 0;
            for (var at = process; at is not null && visited <= Samples.Count; at = ParentOf(at), visited++)
            {
                var own = ReferenceEquals(at, process);
                if (!own && Launchers.Contains(at.ImageName)) break;
                if (!appIds.Contains(AppIdOf(at))) continue;
                assigned.Add((AppIdOf(at), process, own ? Belonging.Own : Belonging.Started));
                break;
            }
        }
        return assigned.ToLookup(a => a.AppId, a => (a.Process, a.Belonging));
    }
}
