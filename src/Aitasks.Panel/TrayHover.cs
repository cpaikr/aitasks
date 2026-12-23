using System.Drawing;

namespace Aitasks.Panel;

/// <summary>Tracks a visit to the tray icon, including the gap on the way to the panel.</summary>
public sealed class TrayHover(Point position, long enteredAt)
{
    private long? _leftAt;

    public Point IconPosition { get; set; } = position;

    public enum Action { Wait, Show, Stop }

    public Action Check(long now, Point cursor, bool visible, bool overPanel)
    {
        // NotifyIcon has no MouseLeave. While inside, MouseMove keeps this point current.
        bool overIcon = cursor == IconPosition;
        if (!visible)
        {
            if (!overIcon) return Action.Stop;
            return now - enteredAt >= 150 ? Action.Show : Action.Wait;
        }

        if (overIcon || overPanel) _leftAt = null;
        else _leftAt ??= now;
        return now - _leftAt >= 300 ? Action.Stop : Action.Wait;
    }
}
