using System.Drawing;

namespace Runnel.Window;

// A list with a filter and buttons. The filter keeps the keyboard of Windows, so typing always filters; Tab only moves the ring between it and the buttons.
internal abstract class ListPopup(PopupHost host) : Popup
{
    private readonly List<Action> _stops = [];
    private int _stop = -1;
    private int _top;

    // Whatever is higher belongs to the toolbar, which works while the list is open.
    public override bool IsAlone(Rectangle place) => place.Top >= _top;

    protected bool IsInFilter => _stop < 0;

    protected void ReturnToFilter() => _stop = -1;

    // At the start of every frame.
    protected void Begin(Canvas canvas)
    {
        _stops.Clear();
        _top = Toolbar.Bottom(canvas);
    }

    // Before the button itself is drawn.
    protected void AddStop(Canvas canvas, Rectangle button, Action press)
    {
        if (_stops.Count == _stop)
        {
            canvas.FocusRing(button);
        }

        _stops.Add(press);
    }

    protected bool StopKey(int key)
    {
        switch (key)
        {
            case Keyboard.Tab:
                var count = _stops.Count + 1;
                _stop = ((_stop + 1 + (Keyboard.IsDown(Keyboard.Shift) ? count - 1 : 1)) % count) - 1;
                host.Redraw();
                return true;
            case Keyboard.Enter or Keyboard.Space when _stop >= 0 && _stop < _stops.Count:
                var press = _stops[_stop];
                ReturnToFilter();
                press();
                return true;
            case Keyboard.Up or Keyboard.Down or Keyboard.PageUp or Keyboard.PageDown:
                ReturnToFilter();
                return false;
            default:
                return false;
        }
    }
}