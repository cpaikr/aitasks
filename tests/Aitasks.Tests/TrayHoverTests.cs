using System.Drawing;
using Aitasks.Panel;

namespace Aitasks.Tests;

public class TrayHoverTests
{
    private static readonly Point Icon = new(100, 200);
    private static readonly Point Away = new(80, 160);

    [Fact]
    public void Passing_over_the_icon_does_not_open_the_panel()
    {
        var hover = new TrayHover(Icon, 100);
        Assert.Equal(TrayHover.Action.Wait, hover.Check(249, Icon, false, false));
        Assert.Equal(TrayHover.Action.Stop, hover.Check(250, Away, false, false));
    }

    [Fact]
    public void Moving_within_the_icon_keeps_the_original_delay()
    {
        var hover = new TrayHover(Icon, 100);
        hover.IconPosition = new Point(101, 201);
        Assert.Equal(TrayHover.Action.Show, hover.Check(250, hover.IconPosition, false, false));
    }

    [Fact]
    public void Returning_to_either_surface_restarts_the_dismissal_delay()
    {
        var hover = new TrayHover(Icon, 0);
        Assert.Equal(TrayHover.Action.Wait, hover.Check(400, Away, true, false));
        Assert.Equal(TrayHover.Action.Wait, hover.Check(650, Away, true, true));
        Assert.Equal(TrayHover.Action.Wait, hover.Check(2000, Away, true, true));
        Assert.Equal(TrayHover.Action.Wait, hover.Check(2100, Away, true, false));
        Assert.Equal(TrayHover.Action.Wait, hover.Check(2350, Icon, true, false));
        Assert.Equal(TrayHover.Action.Wait, hover.Check(2500, Away, true, false));
        Assert.Equal(TrayHover.Action.Wait, hover.Check(2799, Away, true, false));
        Assert.Equal(TrayHover.Action.Stop, hover.Check(2800, Away, true, false));
    }
}
