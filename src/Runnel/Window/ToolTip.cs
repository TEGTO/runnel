using Runnel.People;
using System.Drawing;
using Windows.Win32.Graphics.Gdi;

namespace Runnel.Window;

// More about what the mouse rests on. Sizes are for 96 dpi.
internal sealed record ToolTip(string Text, Rectangle Target)
{
    private const int MaxWidth = 280;
    private const int ArrowHeight = 6;
    private const int PictureSide = 24;
    private const int MaxPeople = 5;
    private const int Gap = 10;

    // Shown with their pictures instead of the text.
    public MadeBy? By { get; init; }

    // Returns where it is.
    public Rectangle Draw(Canvas canvas, Rectangle window)
    {
        var (font, color) = (canvas.Fonts.Small, canvas.Palette.ToolTip);
        var (side, top, arrow) = (canvas.Scaled(10), canvas.Scaled(5), canvas.Scaled(ArrowHeight));
        var inner = By == null ? SizeOfText() : SizeOfPeople(canvas, By);
        var size = new Size(inner.Width + (2 * side), inner.Height + (2 * top));
        var middle = Target.X + (Target.Width / 2);
        var isAbove = Target.Bottom + arrow + size.Height > window.Bottom;
        var box = new Rectangle(new Point(Math.Max(0, Math.Min(middle - (size.Width / 2), window.Right - size.Width)), isAbove ? Target.Top - arrow - size.Height : Target.Bottom + arrow), size);
        canvas.Shadow(box, 8, 24, canvas.Palette.ToolTipShadow);
        canvas.RoundBox(box, 6, color, color);
        for (var i = 0; i < arrow; i++)
        {
            canvas.Fill(new Rectangle(middle - i, isAbove ? Target.Top - 1 - i : Target.Bottom + i, 2 * i, 1), color);
        }

        if (By == null)
        {
            font.DrawLines(canvas.Dc, Text, Rectangle.Inflate(box, -side, -top), Palette.ToolTipText, DRAW_TEXT_FORMAT.DT_LEFT);
        }
        else
        {
            DrawPeople(canvas, By, Rectangle.Inflate(box, -side, -top));
        }

        return isAbove ? box with { Height = box.Height + arrow } : Rectangle.FromLTRB(box.Left, Target.Bottom, box.Right, box.Bottom);

        Size SizeOfText()
        {
            var width = Math.Min(canvas.Scaled(MaxWidth), Text.Split('\n').Max(font.Measure) + 1);
            return new Size(width, font.HeightOf(Text, width));
        }
    }

    // The pictures stand above the word for the date.
    private static int TextLeft(Canvas canvas) => Math.Max(canvas.Scaled(PictureSide), canvas.Fonts.SmallBold.Measure("Date:") + 1) + canvas.Scaled(Gap);

    private static int PersonHeight(Canvas canvas) => (2 * canvas.Fonts.Small.LineHeight) + canvas.Scaled(Gap);

    private static string More(MadeBy by) => by.People.Count > MaxPeople ? $"and {by.People.Count - MaxPeople} more" : string.Empty;

    private static Size SizeOfPeople(Canvas canvas, MadeBy by)
    {
        var font = canvas.Fonts.Small;
        var people = by.People.Take(MaxPeople).ToList();
        var width = people.SelectMany(p => new[] { p.Name, p.Address }).Append(More(by)).Append(Ago.Exact(by.At)).Max(font.Measure) + 1;
        var height = (people.Count * PersonHeight(canvas)) + (More(by).Length > 0 ? font.LineHeight + canvas.Scaled(Gap) : 0) + font.LineHeight;
        return new Size(TextLeft(canvas) + Math.Min(canvas.Scaled(MaxWidth), width), height);
    }

    private static void DrawPeople(Canvas canvas, MadeBy by, Rectangle inner)
    {
        var (font, side) = (canvas.Fonts.Small, canvas.Scaled(PictureSide));
        var line = Rectangle.FromLTRB(inner.X + TextLeft(canvas), inner.Y, inner.Right, inner.Y + font.LineHeight);
        foreach (var person in by.People.Take(MaxPeople))
        {
            Avatars.Draw(canvas, person, new Rectangle(inner.X, line.Y + ((2 * line.Height) - side) / 2, side, side));
            Write(person.Name);
            Write(person.Address);
            line.Y += canvas.Scaled(Gap);
        }

        if (More(by) is { Length: > 0 } more)
        {
            Write(more);
            line.Y += canvas.Scaled(Gap);
        }

        canvas.Fonts.SmallBold.Draw(canvas.Dc, "Date:", line with { X = inner.X, Width = line.X - inner.X }, Palette.ToolTipText, DRAW_TEXT_FORMAT.DT_LEFT);
        Write(Ago.Exact(by.At));

        void Write(string text)
        {
            font.Draw(canvas.Dc, text, line, Palette.ToolTipText, DRAW_TEXT_FORMAT.DT_LEFT);
            line.Y += line.Height;
        }
    }
}