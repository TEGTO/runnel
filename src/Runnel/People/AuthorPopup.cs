using Runnel.Window;
using System.Drawing;
using Windows.Win32.Graphics.Gdi;

namespace Runnel.People;

// Who will commit, and where that is changed. Beside the picture. Sizes are for 96 dpi.
internal sealed class AuthorPopup(PopupHost host, Person author, Rectangle picture, AuthorActions actions) : Popup
{
    private const int Width = 300;
    private const int Padding = 20;
    private const int ButtonWidth = 120;
    private const int ButtonHeight = 25;
    private const int Line = 18;
    private const int Gap = 10;
    private const string LinkText = "repository settings";

    // The settings, Cancel and the link.
    private int _stop;

    public override void Draw(Canvas canvas, Rectangle window)
    {
        var (palette, padding, gap, line) = (canvas.Palette, canvas.Scaled(Padding), canvas.Scaled(Gap), canvas.Scaled(Line));
        var inner = canvas.Scaled(Width) - (2 * padding);
        var title = $"Committing as {author.Name}";
        var where = actions.IsLocal ? "You can update your local git configuration for your repository in your repository settings." : "You can update your global git configuration in your git options.";
        const string OtherText = "You can also set an email local to this repository from the";
        var titleHeight = canvas.Fonts.Heading.Pitch;
        var whereHeight = RichText.HeightOf(canvas, where, inner);
        var otherHeight = actions.IsLocal ? 0 : RichText.HeightOf(canvas, $"{OtherText} {LinkText}.", inner) + gap;
        var height = (2 * padding) + titleHeight + gap + line + gap + whereHeight + gap + otherHeight + gap + canvas.Scaled(ButtonHeight);
        var box = new Rectangle(picture.Right + canvas.Scaled(8), Math.Max(0, picture.Bottom + canvas.Scaled(4) - height), canvas.Scaled(Width), height);
        _ = canvas.Area(window, host.Close);
        canvas.Panel(box);
        _ = canvas.Area(new HotArea(box));

        var row = new Rectangle(box.X + padding, box.Y + padding, inner, titleHeight);
        canvas.Fonts.Heading.Draw(canvas.Dc, title, row, palette.Text, DRAW_TEXT_FORMAT.DT_LEFT);
        row = new Rectangle(row.X, row.Bottom + gap, inner, line);
        canvas.Fonts.Text.Draw(canvas.Dc, $"Email: {author.Address}", row, palette.Text, DRAW_TEXT_FORMAT.DT_LEFT);
        row = new Rectangle(row.X, row.Bottom + gap, inner, whereHeight);
        RichText.Draw(canvas, where, row, new RichStyle(palette.Text, palette.Text));
        if (!actions.IsLocal)
        {
            row = new Rectangle(row.X, row.Bottom + gap, inner, otherHeight - gap);
            RichText.Draw(canvas, OtherText, row, new RichStyle(palette.SecondaryText, palette.SecondaryText));
            // It goes on where the text ends, or on the next line.
            var end = RichText.EndOf(canvas, OtherText, inner);
            var linkWidth = canvas.Fonts.Text.Measure(LinkText) + 1;
            var link = new Rectangle(row.X + end.X + canvas.Fonts.Text.Measure(" "), row.Y + end.Y, linkWidth, line);
            link = link.Right > row.Right ? link with { X = row.X, Y = link.Y + line } : link;
            if (_stop == 2)
            {
                canvas.FocusRing(link);
            }

            canvas.Link(link, LinkText, () => Go(actions.OpenRepositorySettings));
            canvas.Fonts.Text.Draw(canvas.Dc, ".", link with { X = link.Right - 1, Width = line }, palette.SecondaryText, DRAW_TEXT_FORMAT.DT_LEFT);
        }

        var cancel = new Rectangle(box.Right - padding - canvas.Scaled(ButtonWidth + 5), box.Bottom - padding - canvas.Scaled(ButtonHeight), canvas.Scaled(ButtonWidth), canvas.Scaled(ButtonHeight));
        var settings = cancel with { X = cancel.X - (gap / 2) - cancel.Width };
        if (_stop != 2)
        {
            canvas.FocusRing(_stop == 1 ? cancel : settings);
        }

        canvas.Button(settings, "Open git settings", palette.Primary, () => Go(actions.OpenGitSettings));
        canvas.Button(cancel, "Cancel", palette.Secondary, host.Close);
    }

    public override bool Key(int key)
    {
        switch (key)
        {
            case Keyboard.Escape:
            case Keyboard.Enter or Keyboard.Space when _stop == 1:
                host.Close();
                return true;
            case Keyboard.Enter or Keyboard.Space:
                Go(_stop == 0 ? actions.OpenGitSettings : actions.OpenRepositorySettings);
                return true;
            case Keyboard.Tab or Keyboard.Left or Keyboard.Right:
                var count = actions.IsLocal ? 2 : 3;
                _stop = (_stop + (key == Keyboard.Left || Keyboard.IsDown(Keyboard.Shift) ? count - 1 : 1)) % count;
                host.Redraw();
                return true;
            default:
                return false;
        }
    }

    private void Go(Action open)
    {
        host.Close();
        open();
    }
}

// IsLocal is whether the name is only for this repository.
internal sealed record AuthorActions(bool IsLocal, Action OpenGitSettings, Action OpenRepositorySettings);