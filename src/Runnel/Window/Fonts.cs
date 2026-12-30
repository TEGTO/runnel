using Runnel.Native;

namespace Runnel.Window;

// The fonts of Desktop Plus, for one scale.
internal sealed class Fonts(float scale) : IDisposable
{
    private const string Light = "Segoe UI Light";

    public TextPainter Text { get; } = new(scale, TextPainter.Interface, 12);

    public TextPainter Bold { get; } = new(scale, TextPainter.SemiBold, 12);

    public TextPainter Small { get; } = new(scale, TextPainter.Interface, 11);

    public TextPainter Count { get; } = new(scale, TextPainter.SemiBold, 9);

    public TextPainter Heading { get; } = new(scale, TextPainter.SemiBold, 14);

    public TextPainter Large { get; } = new(scale, Light, 32);

    public TextPainter Huge { get; } = new(scale, Light, 42);

    public TextPainter Code { get; } = new(scale, TextPainter.Code, 11);

    public void Dispose()
    {
        foreach (var font in new[] { Text, Bold, Small, Count, Heading, Large, Huge, Code })
        {
            font.Dispose();
        }
    }
}