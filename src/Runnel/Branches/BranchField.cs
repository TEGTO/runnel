using Runnel.Git;
using Runnel.Window;
using System.Drawing;

namespace Runnel.Branches;

// The list of branches in a dialog.
internal sealed class BranchField(BranchList branches, string? current, bool isByName, Action selected) : DialogField
{
    private const int FieldHeight = 25;
    private const int RowsHeight = 264;
    private const int Gap = 10;

    private BranchPicker? _picker;

    public BranchPicker Picker => _picker!;

    public override InlineEdit? Edit => _picker?.Filter;

    // Enter is the answer of the dialog, so a click only selects.
    public override void Attach(PopupHost host, Func<int, bool> key) => _picker = new BranchPicker(host, branches, current, isByName, new PickerActions(_ => { }, selected), key);

    public override int Height(Canvas canvas, int width) => canvas.Scaled(FieldHeight + Gap + RowsHeight);

    public override void Draw(Canvas canvas, Rectangle bounds, bool hasFocus, Action focus)
    {
        var field = bounds with { Height = canvas.Scaled(FieldHeight) };
        _picker!.DrawFilter(canvas, field, hasFocus);
        _picker.DrawRows(canvas, Rectangle.FromLTRB(bounds.Left, field.Bottom + canvas.Scaled(Gap), bounds.Right, bounds.Bottom), 0);
    }

    public override bool Key(int key) => key != Keyboard.Enter && _picker!.Key(key);

    public override void Scroll(int pixels) => _picker!.Scroll(pixels);

    protected override void Dispose(bool disposing)
    {
        _picker?.Dispose();
        base.Dispose(disposing);
    }
}