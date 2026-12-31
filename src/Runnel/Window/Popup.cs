using System.Drawing;
using Windows.Win32.Foundation;

namespace Runnel.Window;

// What a popup needs of its window. Close may be called at any time, also more than once.
internal sealed record PopupHost(HWND Window, Action Redraw, Action Close);

// A menu, a list or a dialog over the window. There is one at a time, and it gets all mouse and keyboard input.
internal abstract class Popup : IDisposable
{
    // Nothing else can be done before it is answered: shortcuts are off.
    public virtual bool IsDialog => false;

    // It belongs to what is below it, which works as if it was not there. Closed by a click there.
    public virtual bool IsPart => false;

    // The toolbar and the menu above it can be used at once, without closing it first.
    public virtual bool IsInToolbar => false;

    // Whether it is enough to draw the popup again when something at this place looks different.
    public virtual bool IsAlone(Rectangle place) => false;

    // The one edit box the user is typing in, if any.
    public virtual InlineEdit? Edit => null;

    // By its window, also without the focus.
    public virtual InlineEdit? EditOf(HWND window) => Edit;

    public virtual void EditFocused(InlineEdit edit)
    {
    }

    public abstract void Draw(Canvas canvas, Rectangle window);

    // Returns whether it took the key.
    public abstract bool Key(int key);

    // Within what it was over already, which needs no new frame. One that is drawn later would take it for a move to there.
    public virtual void MouseStays(Point? at)
    {
    }

    // What the middle button moves.
    public virtual RowList? Scrolled => null;

    public virtual void Scroll(int pixels)
    {
    }

    public virtual void TextChanged()
    {
    }

    public void Dispose()
    {
        Dispose(true);
        GC.SuppressFinalize(this);
    }

    protected virtual void Dispose(bool disposing)
    {
    }
}