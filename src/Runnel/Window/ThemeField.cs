using Runnel.Settings;
using System.Drawing;
using Windows.Win32.Graphics.Gdi;

namespace Runnel.Window;

// The themes with small pictures of them. Changed is called at once, so that the window can show it.
internal sealed class ThemeField(Theme theme, Action<Theme> changed) : DialogField
{
    private const int CardWidth = 112;
    private const int CardHeight = 89;
    private const int PictureHeight = 58;
    private const int Gap = 10;
    // What the pictures were drawn for.
    private const float DrawnWidth = 228;

    private static readonly (Theme Theme, string Name)[] Choices = [(Theme.Light, "Light"), (Theme.Dark, "Dark"), (Theme.Windows, "System")];

    public Theme Chosen { get; private set; } = theme;

    public override int Height(Canvas canvas, int width) => canvas.Scaled(HeadingHeight + CardHeight);

    public override void Draw(Canvas canvas, Rectangle bounds, bool hasFocus, Action focus)
    {
        DrawHeading(canvas, "Theme", bounds);
        var (palette, line) = (canvas.Palette, canvas.Scaled(1));
        var card = new Rectangle(bounds.X, bounds.Y + canvas.Scaled(HeadingHeight), canvas.Scaled(CardWidth), canvas.Scaled(CardHeight));
        foreach (var (choice, name) in Choices)
        {
            var isChosen = choice == Chosen;
            _ = canvas.Area(card, () =>
            {
                focus();
                Choose(choice);
            });
            canvas.RoundBox(card, 6, palette.Background, isChosen ? Palette.Accent : palette.Line);
            var picture = new Rectangle(card.X + line, card.Y + line, card.Width - (2 * line), canvas.Scaled(PictureHeight));
            DrawPicture(canvas, picture, choice == Theme.Dark, picture);
            if (choice == Theme.Windows)
            {
                DrawPicture(canvas, picture, isDark: true, picture with { X = picture.X + (picture.Width / 2), Width = picture.Width - (picture.Width / 2) });
            }

            canvas.Fill(new Rectangle(picture.X, picture.Bottom, picture.Width, line), palette.Line);
            var row = Rectangle.FromLTRB(card.X + canvas.Scaled(10), picture.Bottom + line, card.Right, card.Bottom - line);
            var dot = canvas.Radio(new Point(row.X, row.Y + ((row.Height - canvas.Scaled(TickSide)) / 2)), isChosen, hasFocus && isChosen);
            canvas.Fonts.Text.Draw(canvas.Dc, name, row with { X = dot.Right + canvas.Scaled(7) }, palette.Text, DRAW_TEXT_FORMAT.DT_LEFT);
            card.X = card.Right + canvas.Scaled(Gap);
        }
    }

    public override bool Key(int key)
    {
        var by = key switch
        {
            Keyboard.Left or Keyboard.Up => -1,
            Keyboard.Right or Keyboard.Down => 1,
            _ => 0,
        };
        if (by != 0)
        {
            Choose(Choices[Math.Clamp(Array.FindIndex(Choices, c => c.Theme == Chosen) + by, 0, Choices.Length - 1)].Theme);
        }

        return by != 0;
    }

    private void Choose(Theme choice)
    {
        if (choice != Chosen)
        {
            Chosen = choice;
            changed(choice);
        }
    }

    // A window with a diff, very small. Only inside of the part.
    private static void DrawPicture(Canvas canvas, Rectangle bounds, bool isDark, Rectangle part)
    {
        var scale = bounds.Width / DrawnWidth;
        var (back, added, deleted, bar, footer) = isDark
            ? (0xFF25292Eu, 0xFF28382Fu, 0xFF392529u, 0xFF4B535Du, 0xFF1E2125u)
            : (0xFFFFFFFFu, 0xFFC2F0CDu, 0xFFF3C4C8u, 0xFFD1D5DAu, 0xFFF6F8FAu);
        var (green, red, box) = isDark ? (0xFF2E5B30u, 0xFF681C1Cu, 0xFF121212u) : (0xFF34D058u, 0xFFD73A49u, 0xFFFFFFFFu);
        Fill(0, 0, 228, 120, back);
        Fill(49, 21, 179, 24, added);
        Fill(49, 45, 179, 24, deleted);
        Fill(0, 0, 228, 21, 0xFF1E2125);
        foreach (var x in new[] { 5, 55, 105 })
        {
            Fill(x, 7, 6, 6, 0xFF4B535D);
            Fill(x + 10, 6, 28, 3, 0xFF4B535D);
            Fill(x + 10, 11, 28, 3, 0xFF4B535D);
        }

        foreach (var y in new[] { 25, 31, 37 })
        {
            Fill(3, y, 42, 4, bar);
        }

        Fill(0, 88, 49, 32, footer);
        Fill(3, 90, 42, 5, box);
        Fill(3, 97, 42, 14, box);
        Fill(3, 113, 42, 5, 0xFF2B64CF);
        Fill(48, 21, 2, 99, isDark ? 0xFF1E2125 : 0xFFD9D9D9);
        Bar(54, 24, 55, green);
        Bar(53, 35, 105, green);
        Bar(53, 47, 55, red);
        Bar(53, 59, 76, red);

        void Fill(float x, float y, float width, float height, uint color) => canvas.Fill(Rectangle.Intersect(Place(x, y, width, height), part), color);

        void Bar(float x, float y, float width, uint color)
        {
            var place = Place(x, y, width, 7);
            canvas.Clip = part;
            canvas.RoundBox(place, canvas.Unscaled(place.Height) / 2, color, color);
            canvas.Clip = null;
        }

        Rectangle Place(float x, float y, float width, float height)
        {
            var (left, top) = (bounds.X + (int)MathF.Round(x * scale), bounds.Y + (int)MathF.Round(y * scale));
            return Rectangle.FromLTRB(left, top, Math.Min(bounds.Right, Math.Max(left + 1, bounds.X + (int)MathF.Round((x + width) * scale))), Math.Min(bounds.Bottom, Math.Max(top + 1, bounds.Y + (int)MathF.Round((y + height) * scale))));
        }
    }
}