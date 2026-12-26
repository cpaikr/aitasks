using System.Collections.ObjectModel;
using Aitasks.Core;

namespace Aitasks.Panel;

/// <summary>What the panel shows. Used only on the interface thread.</summary>
public sealed class PanelModel : Observable
{
    private readonly Action<Settings> _save;
    private readonly Func<IReadOnlyList<RunningApp>> _runningApps;
    private Settings _settings;
    private Strings _text;
    private MonitorReport? _report;
    private IReadOnlyList<ChoiceRow> _allChoices = [];
    private string? _headlineTip, _computerRamTip;
    private string _headline = "", _summary = "", _computerRam = "", _search = "", _selected = "";
    private bool _isChoosing, _canGoBack, _hasNoMatches, _hasFigures, _noneRunning, _isShowingOthers;
    private string _othersAmount = "";

    public PanelModel(Settings settings, Action<Settings> save, Func<IReadOnlyList<RunningApp>> runningApps)
    {
        _settings = settings;
        _save = save;
        _runningApps = runningApps;
        _text = Strings.For(settings.Language);
    }

    /// <summary>Raised when the figures shown need to be read again.</summary>
    public event Action? SelectionChanged;

    public IReadOnlyList<SelectedApp> Selection => _settings.Apps;
    public Strings Text { get => _text; private set => Set(ref _text, value); }
    public string Headline { get => _headline; private set => Set(ref _headline, value); }
    public string? HeadlineTip { get => _headlineTip; private set => Set(ref _headlineTip, value); }
    /// <summary>When counting began, while it is too early for anything to be unused.</summary>
    public string Summary { get => _summary; private set => Set(ref _summary, value); }
    private double _ramBar;
    public double RamBar { get => _ramBar; private set => Set(ref _ramBar, value); }
    public string ComputerRam { get => _computerRam; private set => Set(ref _computerRam, value); }
    public string? ComputerRamTip { get => _computerRamTip; private set => Set(ref _computerRamTip, value); }
    public bool HasFigures { get => _hasFigures; private set => Set(ref _hasFigures, value); }
    public bool NoneRunning { get => _noneRunning; private set => Set(ref _noneRunning, value); }
    /// <summary>The chosen applications that are running.</summary>
    public ObservableCollection<AppRow> Apps { get; } = [];

    /// <summary>Whether the applications that were not chosen are listed too, until the panel closes.</summary>
    public bool IsShowingOthers
    {
        get => _isShowingOthers;
        set
        {
            if (!Set(ref _isShowingOthers, value)) return;
            if (value) SelectionChanged?.Invoke();
            else Others.Clear();
        }
    }
    public ObservableCollection<AppRow> Others { get; } = [];
    public string OthersAmount { get => _othersAmount; private set => Set(ref _othersAmount, value); }

    public bool IsChoosing { get => _isChoosing; private set => Set(ref _isChoosing, value); }
    public bool CanGoBack { get => _canGoBack; private set => Set(ref _canGoBack, value); }
    public bool HasNoMatches { get => _hasNoMatches; private set => Set(ref _hasNoMatches, value); }
    public string Selected { get => _selected; private set => Set(ref _selected, value); }
    public ObservableCollection<ChoiceRow> Choices { get; } = [];
    public string Search { get => _search; set { if (Set(ref _search, value)) Filter(); } }

    public IReadOnlyList<string> Languages => [Text.SameAsWindows, "English", "한국어"];
    public int LanguageIndex
    {
        get => (int)_settings.Language;
        set
        {
            // The list clears its selection while its texts are being replaced.
            if (value < 0 || value == (int)_settings.Language) return;
            Change(_settings with { Language = (LanguageChoice)value });
            Text = Strings.For(_settings.Language);
            Raise(nameof(Languages));
            Raise(nameof(LanguageIndex));
            ShowSelected();
            foreach (var choice in _allChoices) choice.Translate(Text);
            if (_report is not null) Show(_report, reorder: false);
        }
    }

    /// <param name="reorder">True only when the panel is being opened.</param>
    public void Show(MonitorReport report, bool reorder)
    {
        _report = report;
        HasFigures = true;
        Headline = report.UnusedCount > 0 ? Text.UnusedAmount(report.UnusedBytes) : Text.NothingUnused;
        HeadlineTip = report.UnusedCount > 0 ? Text.UnusedItems(report.UnusedCount) : null;
        Summary = report.UnusedCount == 0 && report.Time - report.Since < MonitorReport.UnusedAfter
            ? Text.CountingSince(report.Since) : "";
        RamBar = (double)report.Memory.UsedBytes / report.Memory.TotalBytes;
        ComputerRam = Strings.RamShare(report.Memory);
        ComputerRamTip = Text.RamAmounts(report.Memory);
        var running = report.Apps.Where(a => a.IsRunning).ToList();
        NoneRunning = running.Count == 0;
        var mostUnused = running.Select(a => a.UnusedBytes).DefaultIfEmpty().Max();
        Sync(Apps, [.. running.OrderByDescending(a => a.UnusedBytes).ThenByDescending(a => a.CommittedBytes)],
            r => r.Id, a => a.Id, a => new AppRow(a.Id, isTracked: true, CloseOtherApps), (r, a) => r.Update(a, mostUnused, Text, reorder), reorder);

        var others = IsShowingOthers && report.Others is { } found ? found.OrderByDescending(a => a.CommittedBytes).ToList() : [];
        var largest = others.Select(a => a.CommittedBytes).FirstOrDefault();
        OthersAmount = Strings.Bytes(others.Sum(a => a.CommittedBytes));
        Sync(Others, others, r => r.Id, a => a.Id, a => new AppRow(a.Id, isTracked: false, CloseOtherApps),
            (r, a) => r.Update(a, largest, Text, reorder), reorder);
    }

    /// <summary>Old figures would mislead, so they are removed.</summary>
    public void ShowUnavailable()
    {
        _report = null;
        HasFigures = false;
        IsChoosing = false;
        NoneRunning = false;
        Apps.Clear();
        IsShowingOthers = false;
        Headline = Text.FiguresUnavailable;
        HeadlineTip = null;
        Summary = "";
        RamBar = 0;
        ComputerRam = Text.FiguresUnavailableHelp;
        ComputerRamTip = null;
    }

    public void Choose()
    {
        var running = _runningApps();
        var largest = running.Select(a => a.CommittedBytes).DefaultIfEmpty().Max();
        ChoiceRow Choice(string id, string name, long? committedBytes, bool chosen)
        {
            var row = new ChoiceRow(id, name, committedBytes, largest, chosen, OnChosen);
            row.Translate(Text);
            return row;
        }

        var chosen = _settings.Apps.Select(a => a.Id).ToHashSet();
        _allChoices =
        [
            .. running.Where(a => chosen.Contains(a.Id)).Select(a => Choice(a.Id, a.Name, a.CommittedBytes, true)),
            .. _settings.Apps.Where(a => running.All(r => r.Id != a.Id)).Select(a => Choice(a.Id, a.Name, null, true)),
            .. running.Where(a => !chosen.Contains(a.Id)).Select(a => Choice(a.Id, a.Name, a.CommittedBytes, false)),
        ];
        _search = "";
        Raise(nameof(Search));
        Filter();
        ShowSelected();
        IsChoosing = true;
    }

    /// <summary>The panel has closed. It opens again with only the chosen applications.</summary>
    public void Closed()
    {
        IsShowingOthers = false;
        FinishChoosing();
    }

    public void FinishChoosing()
    {
        if (CanGoBack) IsChoosing = false;
    }

    private void OnChosen(ChoiceRow row)
    {
        var others = _settings.Apps.Where(a => a.Id != row.Id);
        Change(_settings with { Apps = row.IsChosen ? [.. others, new SelectedApp(row.Id, row.Name)] : [.. others] });
        ShowSelected();
        SelectionChanged?.Invoke();
    }

    private void Change(Settings settings)
    {
        _settings = settings;
        _save(settings);
    }

    private void ShowSelected()
    {
        Selected = Text.Selected(_settings.Apps.Count);
        CanGoBack = _settings.Apps.Count > 0;
    }

    private void Filter()
    {
        Choices.Clear();
        foreach (var choice in _allChoices)
            if (choice.Name.Contains(Search.Trim(), StringComparison.CurrentCultureIgnoreCase)) Choices.Add(choice);
        HasNoMatches = Choices.Count == 0;
    }

    private void CloseOtherApps(AppRow opened)
    {
        foreach (var app in Apps.Concat(Others))
            if (app != opened) app.IsOpen = false;
    }
}
