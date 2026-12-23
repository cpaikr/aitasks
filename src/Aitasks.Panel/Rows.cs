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

public sealed class ItemRow(ProcessKey key, Action<ItemRow> opened) : Observable
{
    private string _name = "", _amount = "", _detail = "", _tip = "", _suffix = "";
    private bool _isOpen;
    private double _bar;
    public double Bar { get => _bar; private set => Set(ref _bar, value); }

    public ProcessKey Key { get; } = key;
    public string Name { get => _name; private set => Set(ref _name, value); }
    /// <summary>Keep the PID, workbook count and hidden status visible even if the name is trimmed.</summary>
    public string Suffix { get => _suffix; private set => Set(ref _suffix, value); }
    public string Amount { get => _amount; private set => Set(ref _amount, value); }
    /// <summary>How long it has gone unused, and what tells it apart from items like it.</summary>
    public string Detail { get => _detail; private set => Set(ref _detail, value); }
    /// <summary>The remaining figures, shown on pointing at the row.</summary>
    public string Tip { get => _tip; private set => Set(ref _tip, value); }

    public bool IsOpen
    {
        get => _isOpen;
        set { if (Set(ref _isOpen, value) && value) opened(this); }
    }

    public void Update(ItemUsage item, Strings text, long appBytes)
    {
        IReadOnlyList<string> names = item switch
        {
            { Kind: ItemKind.Rest } => [text.AppItself(item.Names[0])],
            { Names.Count: > 0 } => item.Names,
            { Kind: ItemKind.Workbook } => [text.WorkbookNameUnknown],
            _ => [text.UnnamedSession],
        };
        Name = item.Role is { } role ? text.RoleName(role) : names[0];
        var suffix = item.Kind == ItemKind.Process ? $"PID {Key.Id}" : names.Count > 1 ? $"+{names.Count - 1}" : "";
        Suffix = !item.HasNoWindow ? suffix : suffix.Length == 0 ? text.Hidden : $"{suffix} · {text.Hidden}";
        Amount = Strings.Bytes(item.CommittedBytes);
        Bar = appBytes > 0 ? (double)item.CommittedBytes / appBytes : 0;

        var unused = item.UnusedFor < TimeSpan.FromMinutes(1) ? text.InUse : text.UnusedFor(item.UnusedFor);
        var origin = item.Kind switch
        {
            ItemKind.Session => item.Folder is null ? null : ProjectOf(item.Folder),
            ItemKind.Workbook => item.HasNoWindow ? text.NoVisibleWindow : null,
            ItemKind.Process when item.Role.HasValue => names[0],
            _ => null,
        };
        var session = item.ExcelSession is { } excel ? Environment.NewLine + text.ExcelTracking(excel) : "";
        Detail = (origin is null ? unused : $"{unused} · {origin}") + session;
        Tip = string.Join(Environment.NewLine,
            item.Role.HasValue ? $"{Name} · {names[0]}" : string.Join(Environment.NewLine, names),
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
public sealed class GroupRow(Action<ItemRow> opened, GroupRow? inner = null) : Observable
{
    private string _name = "", _amount = "";
    private string? _tip;
    public string? Tip { get => _tip; private set => Set(ref _tip, value); }
    private bool _isOpen, _isVisible;
    private double _bar;
    public double Bar { get => _bar; private set => Set(ref _bar, value); }

    public string Name { get => _name; private set => Set(ref _name, value); }
    public string Amount { get => _amount; private set => Set(ref _amount, value); }
    public bool IsVisible { get => _isVisible; private set => Set(ref _isVisible, value); }
    public ObservableCollection<ItemRow> Items { get; } = [];
    public GroupRow? Inner { get; } = inner;

    public bool IsOpen
    {
        get => _isOpen;
        set
        {
            // With nothing else to list, opening goes straight to the inner group.
            if (Set(ref _isOpen, value) && value && Items.Count == 0 && Inner is not null) Inner.IsOpen = true;
        }
    }

    /// <param name="innerBytes">What the inner group holds.</param>
    public void Update(string name, IReadOnlyList<ItemUsage> items, Strings text, bool reorder, long appBytes, long innerBytes = 0, string? tip = null)
    {
        Name = name;
        Tip = tip;
        var bytes = items.Sum(i => i.CommittedBytes) + innerBytes;
        Amount = Strings.Bytes(bytes);
        Bar = appBytes > 0 ? (double)bytes / appBytes : 0;
        IsVisible = items.Count > 0 || Inner is { IsVisible: true };
        Sync(Items, [.. items.OrderByDescending(i => i.CommittedBytes)], r => r.Key, i => i.Key,
            i => new ItemRow(i.Key, opened), (r, i) => r.Update(i, text, appBytes), reorder);
    }
}

public sealed class AppRow : Observable
{
    private readonly Action<AppRow> _opened;
    private string _name = "", _amount = "", _tip = "";
    private double _bar;
    private bool _isOpen, _hasUnused, _namesUnavailable;

    public AppRow(string id, Action<AppRow> opened)
    {
        Id = id;
        _opened = opened;
        Started = new GroupRow(CloseOtherItems);
        Rest = new GroupRow(CloseOtherItems, Started);
    }

    public string Id { get; }
    public string Name { get => _name; private set => Set(ref _name, value); }
    /// <summary>Unused memory.</summary>
    public string Amount { get => _amount; private set => Set(ref _amount, value); }
    public string Tip { get => _tip; private set => Set(ref _tip, value); }
    /// <summary>Unused memory from 0 to 1, where 1 is the application with the most.</summary>
    public double Bar { get => _bar; private set => Set(ref _bar, value); }
    public bool HasUnused { get => _hasUnused; private set => Set(ref _hasUnused, value); }
    public bool NamesUnavailable { get => _namesUnavailable; private set => Set(ref _namesUnavailable, value); }
    public ObservableCollection<ItemRow> Unused { get; } = [];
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

    /// <param name="mostUnused">The largest unused amount among the applications shown.</param>
    public void Update(AppUsage app, long mostUnused, Strings text, bool reorder)
    {
        Name = app.Name;
        NamesUnavailable = app.NamesUnavailable;
        Amount = Strings.Bytes(app.UnusedBytes);
        var appBytes = app.CommittedBytes;
        Tip = app.Name + Environment.NewLine + text.UnusedOf(app.UnusedBytes, appBytes);
        HasUnused = app.Unused.Any();
        Bar = mostUnused > 0 ? (double)app.UnusedBytes / mostUnused : 0;
        Sync(Unused, [.. app.Unused.OrderByDescending(i => i.CommittedBytes)], r => r.Key, i => i.Key,
            i => new ItemRow(i.Key, CloseOtherItems), (r, i) => r.Update(i, text, appBytes), reorder);
        Started.Update(text.StartedPrograms, app.Started, text, reorder, appBytes);
        Rest.Update(text.RecentGroup(Started.IsVisible), [.. app.RecentlyUsed], text, reorder, appBytes,
            app.Started.Sum(i => i.CommittedBytes), text.RecentTip(Started.IsVisible));
    }

    private void CloseOtherItems(ItemRow opened)
    {
        foreach (var item in Unused.Concat(Rest.Items).Concat(Started.Items))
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
