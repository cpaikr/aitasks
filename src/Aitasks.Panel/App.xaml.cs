using System.Diagnostics;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using Aitasks.Core;
using Forms = System.Windows.Forms;

namespace Aitasks.Panel;

public partial class App : Application
{
    private static readonly TimeSpan OpenInterval = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan ClosedInterval = TimeSpan.FromSeconds(15);

    private readonly UsageMonitor _monitor = UsageMonitor.ForThisComputer(Log.Write, new ChromeTaskReader(Log.Write).Latest);
    private readonly CancellationTokenSource _stop = new();
    private EventWaitHandle? _showRequest;
    private Forms.NotifyIcon? _tray;
    private readonly System.Windows.Threading.DispatcherTimer _hoverTimer = new() { Interval = TimeSpan.FromMilliseconds(30) };
    private TrayHover? _hover;
    private bool _opening;
    private PanelModel _model = null!;
    private PanelWindow _window = null!;
    private bool _failing;
    private long _lastSample;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        _showRequest = new EventWaitHandle(false, EventResetMode.AutoReset, AgentPipe.InstanceName, out var first);
        if (!first)
        {
            // Already running: ask that instance to open its panel.
            _showRequest.Set();
            Shutdown();
            return;
        }
        // A small, still panel gains nothing from the graphics card, whose driver costs memory.
        RenderOptions.ProcessRenderMode = RenderMode.SoftwareOnly;
        DispatcherUnhandledException += (_, error) => Log.Write(error.Exception);

        // Null when the saved choices could not be read, so that nothing overwrites them.
        SettingsStore? store = SettingsStore.ForThisUser();
        var settings = new Settings();
        try
        {
            settings = store.Load();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            Log.Write(error);
            store = null;
        }
        _model = new PanelModel(settings, changed => Save(store, changed), _monitor.RunningApps);
        _model.SelectionChanged += () => Refresh(reorder: false);
        _window = new PanelWindow(_model);
        CreateTrayIcon();
        if (store is null) Warn(_model.Text.SettingsNotRead);

        ThreadPool.RegisterWaitForSingleObject(_showRequest,
            (_, _) => Dispatcher.BeginInvoke(OpenPanel), null, Timeout.Infinite, executeOnlyOnce: false);
        Collect(openWhenReady: settings.Apps.Count == 0);
        ServeAgents();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _stop.Cancel();
        _hoverTimer.Stop();
        _tray?.Dispose();
        _showRequest?.Dispose();
        base.OnExit(e);
    }

    private void CreateTrayIcon()
    {
        using var icon = GetResourceStream(new Uri("aitasks.ico", UriKind.Relative)).Stream;
        var menu = new Forms.ContextMenuStrip();
        var open = menu.Items.Add("", null, (_, _) => OpenPanel());
        var exit = menu.Items.Add("", null, (_, _) => Shutdown());
        menu.Opening += (_, _) =>
        {
            DismissPreview();
            (open.Text, exit.Text) = (_model.Text.Open, _model.Text.Exit);
        };
        _tray = new Forms.NotifyIcon
        {
            Icon = new System.Drawing.Icon(icon, Forms.SystemInformation.SmallIconSize),
            ContextMenuStrip = menu,
            Visible = true,
        };
        _hoverTimer.Tick += (_, _) => CheckHover();
        _window.Activated += (_, _) => StopHover();
        _tray.MouseMove += (_, _) =>
        {
            if (menu.Visible || _opening || _window.ClosedJustNow || (_window.IsVisible && _hover is null)) return;
            var cursor = Forms.Cursor.Position;
            _hover ??= new TrayHover(cursor, Environment.TickCount64);
            _hover.IconPosition = cursor;
            _hoverTimer.Start();
        };
        _tray.MouseClick += (_, click) =>
        {
            // Clicking the icon takes focus from an open panel, which has already closed it.
            if (click.Button == Forms.MouseButtons.Left && !_window.ClosedJustNow) OpenPanel();
        };
    }

    private void StopHover()
    {
        _hoverTimer.Stop();
        _hover = null;
    }

    private void DismissPreview()
    {
        if (_hover is null) return;
        StopHover();
        _window.HidePreview();
    }

    private async void CheckHover()
    {
        switch (_hover?.Check(Environment.TickCount64, Forms.Cursor.Position, _window.IsVisible, _window.IsMouseOver))
        {
            case TrayHover.Action.Stop:
                DismissPreview();
                break;
            case TrayHover.Action.Show:
                // Show the latest report immediately. Sampling must not delay dismissal.
                if (_lastSample == 0 && !_failing) return;
                OpenWithFigures(preview: true);
                if (Stopwatch.GetElapsedTime(_lastSample) > OpenInterval)
                {
                    await SampleAsync();
                    if (_window.IsVisible) Refresh(reorder: false);
                }
                break;
        }
    }

    // Not a Task: an unexpected error must be logged and end the app, not silently stop the figures.
    private async void Collect(bool openWhenReady)
    {
        while (!_stop.IsCancellationRequested)
        {
            await SampleAsync();
            if (openWhenReady) OpenWithFigures();
            else if (_window.IsVisible) Refresh(reorder: false);
            openWhenReady = false;
            try
            {
                await Task.Delay(_window.IsVisible ? OpenInterval : ClosedInterval, _stop.Token);
            }
            catch (OperationCanceledException)
            {
            }
        }
    }

    private async void ServeAgents()
    {
        try
        {
            await AgentPipe.ServeAsync(AgentPipe.Name, AnswerAgentAsync, _stop.Token);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Another program has the name. The panel still works without the command.
            Log.Write(e);
        }
    }

    private async Task<byte[]?> AnswerAgentAsync()
    {
        // Samples close together would measure CPU over too short a time.
        if (_failing || Stopwatch.GetElapsedTime(_lastSample) > OpenInterval) await SampleAsync();
        return _failing ? null : AgentReport.ToJson(_monitor.Report(_model.Selection));
    }

    private void Warn(string message) => _tray?.ShowBalloonTip(5000, "aitasks", message, Forms.ToolTipIcon.Warning);

    private void Save(SettingsStore? store, Settings settings)
    {
        if (store is null) return;
        try
        {
            store.Save(settings);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Write(e);
            Warn(_model.Text.SettingsNotSaved);
        }
    }

    private async Task SampleAsync()
    {
        try
        {
            await Task.Run(_monitor.Sample);
            _lastSample = Stopwatch.GetTimestamp();
            _failing = false;
        }
        catch (Exception e)
        {
            // Keep trying; log a run of failures only once.
            if (!_failing) Log.Write(e);
            _failing = true;
        }
    }

    private async void OpenPanel()
    {
        StopHover();
        if (_window.IsVisible)
        {
            _window.Open();
            return;
        }
        if (_opening) return;
        _opening = true;
        await SampleAsync();
        _opening = false;
        OpenWithFigures();
    }

    private void OpenWithFigures(bool preview = false)
    {
        if (!preview) StopHover();
        Refresh(reorder: true);
        if (!_failing && _model.Selection.Count == 0) _model.Choose();
        _window.Open(preview);
    }

    private void Refresh(bool reorder)
    {
        if (_failing) _model.ShowUnavailable();
        else _model.Show(_monitor.Report(_model.Selection, _model.IsShowingOthers), reorder);
    }
}
