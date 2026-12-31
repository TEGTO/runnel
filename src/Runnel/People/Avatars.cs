using Runnel.Window;
using System.Drawing;
using Windows.Win32.Graphics.Gdi;

namespace Runnel.People;

// The circles with a picture or initials. Sizes are for 96 dpi. Text comes in a pass of its own, like in the lists they stand in.
internal static class Avatars
{
    public const int Side = 16;
    private const int MaxShown = 4;
    // How much is seen of those that lie behind another one.
    private const int Step = 5;

    // With the gap to what follows.
    public static int WidthOf(int people) => Side + 4 + (Step * (people < MaxShown ? people - 1 : MaxShown));

    // One over the other, the first one in front.
    public static void DrawStack(Canvas canvas, IReadOnlyList<Person> people, Point at, bool textOnly)
    {
        var circle = new Rectangle(at.X, at.Y, canvas.Scaled(Side), canvas.Scaled(Side));
        // A grey one before the last tells that there are more.
        var shown = people.Take(MaxShown).Cast<Person?>().ToList();
        if (people.Count > MaxShown)
        {
            shown.Insert(MaxShown - 1, null);
        }

        for (var i = textOnly ? 0 : shown.Count - 1; i >= 0; i--)
        {
            var place = circle with { X = at.X + canvas.Scaled(i * Step) };
            if (!textOnly && people.Count > 1)
            {
                // Sets it apart from the one behind.
                canvas.RoundBox(place with { X = place.X + canvas.Scaled(1) }, Side / 2f, canvas.Palette.Background, canvas.Palette.Background);
            }

            if (shown[i] is { } person)
            {
                Draw(canvas, person, place, textOnly);
            }
            else
            {
                canvas.RoundBox(place, Side / 2f, canvas.Palette.SecondaryText, canvas.Palette.SecondaryText);
            }
        }
    }

    public static void Draw(Canvas canvas, Person person, Rectangle circle)
    {
        Draw(canvas, person, circle, textOnly: false);
        Draw(canvas, person, circle, textOnly: true);
    }

    public static string Names(IReadOnlyList<Person> people) => people.Count > 2 ? $"{people.Count} people" : string.Join(", ", people.Select(p => p.Name));

    private static void Draw(Canvas canvas, Person person, Rectangle circle, bool textOnly)
    {
        if (canvas.Pictures?.Of(person, circle.Width) is { } picture)
        {
            if (!textOnly)
            {
                canvas.Picture(circle, picture);
            }
        }
        else if (textOnly)
        {
            canvas.Fonts.Initials(circle.Width).Draw(canvas.Dc, person.Initials, circle, Palette.White, DRAW_TEXT_FORMAT.DT_CENTER | DRAW_TEXT_FORMAT.DT_NOCLIP);
        }
        else
        {
            var color = Palette.Lanes[person.ColorOf(Palette.Lanes.Count)];
            canvas.RoundBox(circle, canvas.Unscaled(circle.Width) / 2, color, color);
        }
    }
}