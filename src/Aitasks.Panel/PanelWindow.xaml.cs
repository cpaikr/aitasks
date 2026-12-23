using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;

namespace Aitasks.Panel;

public partial class PanelWindow : Window
{
    private const int CornerPreference = 33;
    private const int RoundedCorners = 2;
    private const double EdgeGap = 12;

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(nint window, int attribute, ref int value, int size);

    private readonly PanelModel _model;
    private long _closedAt = long.MinValue / 2;
    private bool _exiting;

    public PanelWindow(PanelModel model)
    {
        _model = model;
        DataContext = model;
        InitializeComponent();
        ApplyColours();
        SystemParameters.StaticPropertyChanged += OnSystemParameterChanged;
        Application.Current.Exit += (_, _) => _exiting = true;
        SizeChanged += (_, _) => Place();
    }

    public bool ClosedJustNow => Environment.TickCount64 - _closedAt < 300;

    public void Open(bool preview = false)
    {
        MaxHeight = SystemParameters.WorkArea.Height - 2 * EdgeGap;
        Place();
        if (!IsVisible)
        {
            ShowActivated = !preview;
            Topmost = preview;
            Show();
        }
        if (preview) return;
        Activate();
        MoveFocus(new TraversalRequest(FocusNavigationDirection.First));
    }

    public void HidePreview()
    {
        if (!IsVisible || IsActive) return;
        Hide();
        _model.FinishChoosing();
    }

    protected override void OnActivated(EventArgs e)
    {
        base.OnActivated(e);
        Topmost = false;
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        // Windows draws the rounded corners. A transparent window would lose sharp text.
        var rounded = RoundedCorners;
        _ = DwmSetWindowAttribute(new WindowInteropHelper(this).Handle, CornerPreference, ref rounded, sizeof(int));
    }

    protected override void OnDeactivated(EventArgs e)
    {
        base.OnDeactivated(e);
        ClosePanel();
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        if (_exiting) return;
        e.Cancel = true;
        ClosePanel();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled || e.Key != Key.Escape) return;
        e.Handled = true;
        ClosePanel();
    }

    private void ClosePanel()
    {
        if (!IsVisible) return;
        _closedAt = Environment.TickCount64;
        Hide();
        _model.FinishChoosing();
    }

    private void Place()
    {
        var area = SystemParameters.WorkArea;
        Left = area.Right - Width - EdgeGap;
        Top = area.Bottom - ActualHeight - EdgeGap;
    }

    private void OnChoose(object sender, RoutedEventArgs e)
    {
        _model.Choose();
        SearchBox.Focus();
    }

    private void OnBack(object sender, RoutedEventArgs e) => _model.FinishChoosing();

    private void OnSystemParameterChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(SystemParameters.HighContrast)) ApplyColours();
    }

    private void ApplyColours()
    {
        var contrast = SystemParameters.HighContrast;
        void Use(string name, string colour, Color system) =>
            Resources[name] = new SolidColorBrush(contrast ? system : (Color)ColorConverter.ConvertFromString(colour));
        Use("Surface", "#FFFFFF", SystemColors.WindowColor);
        Use("Ink", "#1A1A1A", SystemColors.WindowTextColor);
        Use("Quiet", "#5C5C5C", SystemColors.WindowTextColor);
        Use("Unused", "#C75B12", SystemColors.HighlightColor);
        Use("Rule", "#E6E6E6", SystemColors.WindowTextColor);
        Use("Hover", "#F3F3F3", SystemColors.WindowColor);
        Use("Outline", "#767676", SystemColors.WindowTextColor);
    }
}
