using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using Aitasks.Core;

namespace Aitasks.Panel;

public abstract class Observable : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    protected bool Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return false;
        field = value;
        Raise(name);
        return true;
    }

    protected void Raise(string? name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

    /// <summary>
    /// Updates rows in place. While the panel is open rows keep their order and new ones go
    /// last, so nothing moves under the pointer.
    /// </summary>
    protected static void Sync<TRow, TModel, TKey>(
        ObservableCollection<TRow> rows, IReadOnlyList<TModel> models,
        Func<TRow, TKey> rowKey, Func<TModel, TKey> modelKey,
        Func<TModel, TRow> create, Action<TRow, TModel> update, bool reorder) where TKey : notnull
    {
        var wanted = models.Select(modelKey).ToHashSet();
        for (var i = rows.Count - 1; i >= 0; i--)
            if (!wanted.Contains(rowKey(rows[i]))) rows.RemoveAt(i);
        var existing = rows.ToDictionary(rowKey);
        for (var i = 0; i < models.Count; i++)
        {
            if (!existing.TryGetValue(modelKey(models[i]), out var row))
            {
                row = create(models[i]);
                if (reorder) rows.Insert(i, row);
                else rows.Add(row);
            }
            else if (reorder && rows.IndexOf(row) is var at && at != i)
            {
                rows.Move(at, i);
            }
            update(row, models[i]);
        }
    }
}

/// <summary>A line inside an application: one item, or a group of them.</summary>
public abstract class ListRow(object rowKey) : Observable
{
    private string _name = "", _suffix = "", _amount = "";
    private string? _tip;
    private double _bar;
    private bool _isOpen;

    public object RowKey { get; } = rowKey;
    public string Name { get => _name; protected set => Set(ref _name, value); }
    /// <summary>Kept visible even if the name is trimmed: a PID, a count or the hidden status.</summary>
    public string Suffix { get => _suffix; protected set => Set(ref _suffix, value); }
    public string Amount { get => _amount; protected set => Set(ref _amount, value); }
    /// <summary>The remaining figures or an explanation, shown on pointing at the row.</summary>
    public string? Tip { get => _tip; protected set => Set(ref _tip, value); }
    /// <summary>Share of the application's memory, from 0 to 1.</summary>
    public double Bar { get => _bar; protected set => Set(ref _bar, value); }

    public bool IsOpen
    {
        get => _isOpen;
        set { if (Set(ref _isOpen, value) && value) OnOpened(); }
    }

    protected virtual void OnOpened() { }

    /// <summary>
    /// Lists items by size. Items that nothing tells apart share one line, because a column of
    /// identical names helps nobody. Named items always keep their own.
    /// </summary>
    /// <param name="own">False for started programs, whose roles are not the application's.</param>
    internal static void SyncItems(ObservableCollection<ListRow> rows, IEnumerable<ItemUsage> items, bool own,
        string appName, Strings text, long appBytes, bool reorder, Action<ItemRow> opened)
    {
        var lines = items.GroupBy(i => GroupOf(i, own) ?? (object)i.Key)
            .SelectMany(g => g.Count() > 1
                ? [(g.Key, Items: g.ToList())]
                : g.Select(i => (Key: (object)i.Key, Items: new List<ItemUsage> { i })))
            .OrderByDescending(l => l.Items.Sum(i => i.CommittedBytes))
            .ToList();
        Sync(rows, lines, r => r.RowKey, l => l.Key,
            l => l.Key is ProcessKey key ? new ItemRow(key, opened) : new GroupRow(opened, key: l.Key),
            (row, line) =>
            {
                if (row is ItemRow item) item.Update(line.Items[0], text, appBytes);
                else ((GroupRow)row).UpdateAlike(GroupName(line.Items[0], own, appName, text), line.Items, text, reorder, appBytes);
            }, reorder);
    }

    private enum Part { Pages, Windows, Extensions, App }

    private static object? GroupOf(ItemUsage item, bool own)
    {
        if (item.Kind != ItemKind.Process || item.NamesReadAt is not null) return null;
        return item.Role is { } role && own ? PartOf(role) : item.Names[0].ToLowerInvariant();
    }

    private static object? PartOf(ProcessRole role) => role switch
    {
        ProcessRole.Renderer => Part.Pages,
        ProcessRole.Window => Part.Windows,
        ProcessRole.Extension => Part.Extensions,
        // There is only one of each, and the server can be the largest process.
        ProcessRole.Server or ProcessRole.ServerHelper => null,
        _ => Part.App,
    };

    private static string GroupName(ItemUsage item, bool own, string appName, Strings text) => GroupOf(item, own) switch
    {
        Part.Pages => text.WebPages,
        Part.Windows => text.WindowsAndPages,
        Part.Extensions => text.Extensions,
        Part.App => text.AppItself(appName),
        _ => item.Names[0],
    };
}

public sealed class ItemRow(ProcessKey key, Action<ItemRow> opened) : ListRow(key)
{
    private string _detail = "";

    public ProcessKey Key { get; } = key;
    /// <summary>How long it has gone unused, and what tells it apart from items like it.</summary>
    public string Detail { get => _detail; private set => Set(ref _detail, value); }

    protected override void OnOpened() => opened(this);

    public void Update(ItemUsage item, Strings text, long appBytes)
    {
        IReadOnlyList<string> names = item switch
        {
            { Kind: ItemKind.Rest } => [text.AppItself(item.Names[0])],
            { Names.Count: > 0 } => item.Names,
            { Kind: ItemKind.Workbook } => [text.WorkbookNameUnknown],
            _ => [text.UnnamedSession],
        };
        var role = item.Role is { } known ? text.RoleName(known) : null;
        Name = item.NamesReadAt is null && role is not null ? role : names[0];
        var suffix = names.Count > 1 ? $"+{names.Count - 1}" : item.Kind == ItemKind.Process && item.NamesReadAt is null ? $"PID {Key.Id}" : "";
        Suffix = !item.HasNoWindow ? suffix : suffix.Length == 0 ? text.Hidden : $"{suffix} · {text.Hidden}";
        Amount = Strings.Bytes(item.CommittedBytes);
        Bar = appBytes > 0 ? (double)item.CommittedBytes / appBytes : 0;

        var unused = item.UnusedFor < TimeSpan.FromMinutes(1) ? text.InUse : text.UnusedFor(item.UnusedFor);
        var origin = item.Kind switch
        {
            ItemKind.Session => item.Folder is null ? null : ProjectOf(item.Folder),
            ItemKind.Workbook => item.HasNoWindow ? text.NoVisibleWindow : null,
            ItemKind.Process when item.NamesReadAt is { } readAt => text.NameReadAt(readAt),
            ItemKind.Process when role is not null => names[0],
            _ => null,
        };
        var session = item.ExcelSession is { } excel ? Environment.NewLine + text.ExcelTracking(excel) : "";
        Detail = (origin is null ? unused : $"{unused} · {origin}") + session;
        var title = string.Join(Environment.NewLine, names);
        if (role is not null)
            title = item.NamesReadAt is { } at ? $"{title}{Environment.NewLine}{role} · {text.NameReadAt(at)}" : $"{role} · {title}";
        Tip = string.Join(Environment.NewLine,
            title,
            $"{text.Committed}: {Amount}",
            $"{text.InRam}: {Strings.Bytes(item.InRamBytes)}",
            $"{text.Cpu}: {text.Percent(item.CpuShare)}",
            item.Kind == ItemKind.Session ? $"{text.Folder}: {item.Folder ?? text.Unknown}" : $"{text.ProcessId}: {Key.Id}")
            + (item.HasNoWindow ? Environment.NewLine + text.NoVisibleWindow : "") + session;
    }

    /// <summary>The folder's own name, or the project's for a Claude worktree inside it.</summary>
    private static string ProjectOf(string folder)
    {
        var worktree = folder.Replace('/', '\\').IndexOf(@"\.claude\worktrees\", StringComparison.OrdinalIgnoreCase);
        var project = Path.TrimEndingDirectorySeparator(worktree > 0 ? folder[..worktree] : folder);
        return Path.GetFileName(project) is { Length: > 0 } name ? name : project;
    }
}

/// <summary>A line that stands for several items and lists them when opened.</summary>
/// <param name="inner">A group listed after the items and counted in the amount.</param>
public sealed class GroupRow(Action<ItemRow> opened, GroupRow? inner = null, object? key = null) : ListRow(key ?? "")
{
    private bool _isVisible = true;
    private string _hint = "";

    public bool IsVisible { get => _isVisible; private set => Set(ref _isVisible, value); }
    /// <summary>How to learn more about the items, shown above them. Empty when there is no way.</summary>
    public string Hint { get => _hint; private set => Set(ref _hint, value); }
    public ObservableCollection<ListRow> Items { get; } = [];
    public GroupRow? Inner { get; } = inner;

    // With nothing else to list, opening goes straight to the inner group.
    protected override void OnOpened()
    {
        if (Items.Count == 0 && Inner is not null) Inner.IsOpen = true;
    }

    /// <summary>A section of the application's items.</summary>
    public void Update(string name, IReadOnlyList<ItemUsage> items, bool own, string appName, Strings text, bool reorder, long appBytes, long innerBytes = 0, string? tip = null)
    {
        Tip = tip;
        SetFigures(name, items.Sum(i => i.CommittedBytes) + innerBytes, appBytes);
        IsVisible = items.Count > 0 || Inner is { IsVisible: true };
        SyncItems(Items, items, own, appName, text, appBytes, reorder, opened);
    }

    /// <summary>Items that nothing but a process ID tells apart.</summary>
    internal void UpdateAlike(string name, IReadOnlyList<ItemUsage> items, Strings text, bool reorder, long appBytes)
    {
        Suffix = $"({items.Count})";
        Hint = items.Any(i => i.Role == ProcessRole.Renderer) ? text.TabNamesHint : "";
        SetFigures(name, items.Sum(i => i.CommittedBytes), appBytes);
        Sync(Items, [.. items.OrderByDescending(i => i.CommittedBytes)], r => r.RowKey, i => i.Key,
            i => new ItemRow(i.Key, opened), (r, i) => ((ItemRow)r).Update(i, text, appBytes), reorder);
    }

    private void SetFigures(string name, long bytes, long appBytes)
    {
        Name = name;
        Amount = Strings.Bytes(bytes);
        Bar = appBytes > 0 ? (double)bytes / appBytes : 0;
    }
}

public sealed class AppRow : Observable
{
    private readonly Action<AppRow> _opened;
    private string _name = "", _amount = "", _tip = "";
    private double _bar;
    private bool _isOpen, _hasUnused, _namesUnavailable;

    /// <param name="isTracked">False for an application the user has not chosen, which shows its total.</param>
    public AppRow(string id, bool isTracked, Action<AppRow> opened)
    {
        Id = id;
        IsTracked = isTracked;
        _opened = opened;
        Started = new GroupRow(CloseOtherItems);
        Rest = new GroupRow(CloseOtherItems, Started);
    }

    public string Id { get; }
    public bool IsTracked { get; }
    public string Name { get => _name; private set => Set(ref _name, value); }
    /// <summary>Unused memory, or all of it when not tracked.</summary>
    public string Amount { get => _amount; private set => Set(ref _amount, value); }
    public string Tip { get => _tip; private set => Set(ref _tip, value); }
    /// <summary>The amount from 0 to 1, where 1 is the largest in the same list.</summary>
    public double Bar { get => _bar; private set => Set(ref _bar, value); }
    public bool HasUnused { get => _hasUnused; private set => Set(ref _hasUnused, value); }
    public bool NamesUnavailable { get => _namesUnavailable; private set => Set(ref _namesUnavailable, value); }
    public ObservableCollection<ListRow> Unused { get; } = [];
    /// <summary>Everything that is not an unused item, with started programs as its inner group.</summary>
    public GroupRow Rest { get; }
    public GroupRow Started { get; }

    public bool IsOpen
    {
        get => _isOpen;
        set
        {
            if (!Set(ref _isOpen, value) || !value) return;
            if (Unused.Count == 0) Rest.IsOpen = true;
            _opened(this);
        }
    }

    /// <param name="largest">The largest amount in the same list.</param>
    public void Update(AppUsage app, long largest, Strings text, bool reorder)
    {
        Name = app.Name;
        NamesUnavailable = app.NamesUnavailable;
        var appBytes = app.CommittedBytes;
        var amount = IsTracked ? app.UnusedBytes : appBytes;
        Amount = Strings.Bytes(amount);
        Tip = app.Name + Environment.NewLine + text.UnusedOf(app.UnusedBytes, appBytes);
        HasUnused = app.Unused.Any();
        Bar = largest > 0 ? (double)amount / largest : 0;
        ListRow.SyncItems(Unused, app.Unused, own: true, app.Name, text, appBytes, reorder, CloseOtherItems);
        Started.Update(text.StartedPrograms, app.Started, own: false, app.Name, text, reorder, appBytes);
        Rest.Update(text.RecentGroup(Started.IsVisible), [.. app.RecentlyUsed], own: true, app.Name, text, reorder, appBytes,
            app.Started.Sum(i => i.CommittedBytes), text.RecentTip(Started.IsVisible));
    }

    private void CloseOtherItems(ItemRow opened)
    {
        foreach (var row in Unused.Concat(Rest.Items).Concat(Started.Items))
            foreach (var item in row is GroupRow group ? group.Items : [row])
                if (item != opened) item.IsOpen = false;
    }
}

/// <param name="committedBytes">Null when the application is not running.</param>
public sealed class ChoiceRow(string id, string name, long? committedBytes, long largest, bool isChosen, Action<ChoiceRow> changed) : Observable
{
    private bool _isChosen = isChosen;
    private string _figure = "";

    public string Id { get; } = id;
    public string Name { get; } = name;
    public double Bar { get; } = largest > 0 ? (double)(committedBytes ?? 0) / largest : 0;
    public string Figure { get => _figure; private set => Set(ref _figure, value); }
    public bool IsChosen
    {
        get => _isChosen;
        set { if (Set(ref _isChosen, value)) changed(this); }
    }

    public void Translate(Strings text) => Figure = committedBytes is { } bytes ? Strings.Bytes(bytes) : text.NotRunning;
}
