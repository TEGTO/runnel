namespace Runnel.Window;

// A way that is left to scroll. Starts softly and ends softly, and is not interrupted when more is added.
// Owed is the same way in whole pixels.
internal readonly record struct Glide(double Left, double Speed, int Owed)
{
    public bool IsDone => Owed == 0;

    // The other way at once.
    public Glide With(int pixels) => Owed * pixels < 0 ? new Glide(pixels, 0, pixels) : this with { Left = Left + pixels, Owed = Owed + pixels };

    // Like a spring that doesn't swing.
    public (Glide Next, int Pixels) After(double seconds, double strength)
    {
        var drive = (strength * Left) - Speed;
        var fading = Math.Exp(-strength * seconds);
        var left = (Left + (drive * seconds)) * fading;
        var owed = (int)Math.Round(left);
        return (new Glide(left, (Speed + (strength * drive * seconds)) * fading, owed), Owed - owed);
    }
}