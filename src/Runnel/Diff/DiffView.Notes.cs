using Runnel.Native;
using Runnel.Window;
using System.Drawing;
using System.Globalization;
using Windows.Win32;
using Windows.Win32.Graphics.Gdi;

namespace Runnel.Diff;

// Files that have no lines: in words, or as pictures.
internal sealed partial class DiffView
{
    private const int LineHeight = 20;
    private const int CheckSide = 10;

    // Of the pictures, as large as they are shown.
    private readonly Dictionary<(Picture, Size), uint[]> _scaled = [];

    // As people write it, such as 12.34 KiB.
    public static string SizeText(long bytes)
    {
        string[] units = ["B", "KiB", "MiB", "GiB", "TiB"];
        var (size, unit) = ((double)bytes, 0);
        while (Math.Abs(size) >= 1024 && unit < units.Length - 1)
        {
            (size, unit) = (size / 1024, unit + 1);
        }

        return string.Create(CultureInfo.InvariantCulture, $"{size:0.##} {units[unit]}");
    }

    private void DrawNote(Canvas canvas, Rectangle area)
    {
        if (_contents is { } contents && (contents.OldPicture ?? contents.NewPicture) != null)
        {
            DrawPictures(canvas, contents, area);
            return;
        }

        var (line, gap) = (canvas.Scaled(LineHeight), canvas.Scaled(Padding));
        List<string> texts = [.. _diff!.Note!.Split('\n')];
        var (old, now) = (_contents?.OldSize ?? _diff.Sizes.Old, _contents?.NewSize ?? _diff.Sizes.New);
        if ((old ?? now) != null)
        {
            texts.Add(string.Join("    ", new[] { old is { } before ? $"Old size: {SizeText(before)}" : null, now is { } after ? $"New size: {SizeText(after)}" : null }.OfType<string>()));
        }

        var room = Math.Max(1, area.Width - (2 * gap));
        var heights = texts.ConvertAll(t => Math.Max(line, canvas.Fonts.Text.HeightOf(t, room)));
        var y = area.Y + ((area.Height - heights.Sum()) / 2);
        foreach (var (text, height) in texts.Zip(heights))
        {
            canvas.Fonts.Text.DrawLines(canvas.Dc, text, new Rectangle(area.X + gap, y, room, height), canvas.Palette.Text, DRAW_TEXT_FORMAT.DT_CENTER);
            y += height;
        }

        if (_diff.IsHeldBack)
        {
            var width = canvas.Scaled(90);
            canvas.Button(new Rectangle(area.X + ((area.Width - width) / 2), y + gap, width, canvas.Scaled(25)), "Show diff", canvas.Palette.Secondary, () =>
            {
                IsForced = true;
                Read?.Invoke();
            });
        }
        else if (_diff.IsBinary && Explore is { } explore)
        {
            const string Link = "Show in Explorer";
            var width = canvas.Fonts.Text.Measure(Link) + 1;
            canvas.Link(new Rectangle(area.X + ((area.Width - width) / 2), y, width, canvas.Scaled(18)), Link, explore);
        }
    }

    private void DrawPictures(Canvas canvas, FileContents contents, Rectangle area)
    {
        var (palette, line, gap) = (canvas.Palette, canvas.Scaled(LineHeight), canvas.Scaled(Padding));
        var hasBoth = contents is { OldPicture: not null, NewPicture: not null };
        var inner = Rectangle.Inflate(area, -2 * gap, -2 * gap);
        var width = hasBoth ? (inner.Width - gap) / 2 : inner.Width;
        // A header, two lines below it and the one about both.
        var room = new Size(width - 2, inner.Height - (4 * line) - (2 * gap));
        if (room.Width <= 0 || room.Height <= 0)
        {
            return;
        }

        var (oldSize, newSize) = (Fitting(contents.OldPicture), Fitting(contents.NewPicture));
        var height = Math.Max(oldSize.Height, newSize.Height);
        var top = inner.Y + Math.Max(0, (inner.Height - height - (4 * line)) / 2);
        DrawOne(contents.OldPicture, oldSize, contents.OldSize, "Deleted", palette.Removed, inner.X);
        DrawOne(contents.NewPicture, newSize, contents.NewSize, "Added", palette.New, inner.Right - width);
        if (hasBoth && contents is { OldSize: { } before, NewSize: { } after })
        {
            canvas.Fonts.Bold.Draw(canvas.Dc, Difference(before, after), new Rectangle(inner.X, top + height + (2 * line) + gap, inner.Width, line), palette.SecondaryText, DRAW_TEXT_FORMAT.DT_CENTER);
        }

        Size Fitting(Picture? picture)
        {
            if (picture == null)
            {
                return default;
            }

            // Never larger than it is.
            var share = Math.Min(1, Math.Min((double)room.Width / picture.Size.Width, (double)room.Height / picture.Size.Height));
            return new Size(Math.Max(1, (int)(picture.Size.Width * share)), Math.Max(1, (int)(picture.Size.Height * share)));
        }

        void DrawOne(Picture? picture, Size size, long? bytes, string title, uint color, int left)
        {
            if (picture == null)
            {
                return;
            }

            canvas.Fonts.Bold.Draw(canvas.Dc, title, new Rectangle(left, top, width, line), color, DRAW_TEXT_FORMAT.DT_CENTER);
            var box = new Rectangle(left + ((width - size.Width) / 2), top + line, size.Width, size.Height);
            canvas.Fill(Rectangle.Inflate(box, 1, 1), color);
            DrawPicture(canvas, picture, box);
            var about = $"*W:* {picture.Size.Width}px | *H:* {picture.Size.Height}px{(bytes is { } count ? $" | *Size:* {SizeText(count)}" : string.Empty)}";
            RichText.Draw(canvas, about, new Rectangle(left, top + line + height + (gap / 2), width, line), new RichStyle(palette.SecondaryText, palette.SecondaryText, IsCentered: true, IsOneLine: true));
        }
    }

    private static string Difference(long before, long after)
    {
        var more = after - before;
        if (more == 0)
        {
            return "Diff: No size difference";
        }

        var percent = before == 0 ? string.Empty : string.Create(CultureInfo.InvariantCulture, $" ({Math.Round(100.0 * after / before)}%)");
        return $"Diff: {(more > 0 ? "+" : string.Empty)}{SizeText(more)}{percent}";
    }

    // Squares behind it show where it lets the background through.
    private void DrawPicture(Canvas canvas, Picture picture, Rectangle box)
    {
        if (!_scaled.TryGetValue((picture, box.Size), out var front))
        {
            // Of the sizes before, while the window was being resized.
            foreach (var old in _scaled.Keys.Where(k => ReferenceEquals(k.Item1, picture)).ToList())
            {
                _ = _scaled.Remove(old);
            }

            _scaled[(picture, box.Size)] = front = picture.Scaled(box.Size);
        }

        _ = PInvoke.GdiFlush();
        var pixels = canvas.Frame.Pixels();
        var (stride, square) = (canvas.Frame.Size.Width, canvas.Scaled(CheckSide));
        var seen = Rectangle.Intersect(box, _area);
        for (var y = seen.Top; y < seen.Bottom; y++)
        {
            for (var x = seen.Left; x < seen.Right; x++)
            {
                var back = (((x - box.X) / square) + ((y - box.Y) / square)) % 2 == 0 ? 0xF9u : 0xFFu;
                var pixel = front[((y - box.Y) * box.Width) + x - box.X];
                var through = back * (255 - (pixel >> 24)) / 255;
                pixels[(y * stride) + x] = 0xFF000000 | (Math.Min(255, ((pixel >> 16) & 0xFF) + through) << 16) | (Math.Min(255, ((pixel >> 8) & 0xFF) + through) << 8) | Math.Min(255, (pixel & 0xFF) + through);
            }
        }
    }
}