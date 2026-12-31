using System.Drawing;
using Windows.Win32;

namespace Runnel.Window;

// Windows tells of none that belong together, because buttons that are clicked fast would miss every second one.
internal sealed class Clicks
{
    private const int Reach = 5;

    private Point _at;
    private long _when;
    private int _count;

    // How many there were at this place shortly after one another, with this one.
    public int Add(Point at)
    {
        var now = Environment.TickCount64;
        var isSame = now - _when < PInvoke.GetDoubleClickTime() && Math.Abs(at.X - _at.X) + Math.Abs(at.Y - _at.Y) < Reach;
        (_at, _when, _count) = (at, now, isSame ? _count + 1 : 1);
        return _count;
    }
}