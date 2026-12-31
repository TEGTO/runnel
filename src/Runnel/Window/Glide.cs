namespace Runnel.Window;

// A way that is left to scroll: at once, and softly to its end. More of it adds up.
// Owed is the same way in whole pixels.
internal readonly record struct Glide(double Left, int Owed)
{
    // Most of it is over after three times this long.
    private const double Seconds = 0.035;

    public bool IsDone => Owed == 0;

    // The other way at once.
    public Glide With(int pixels) => Owed * pixels < 0 ? new Glide(pixels, pixels) : new Glide(Left + pixels, Owed + pixels);

    public (Glide Next, int Pixels) After(double seconds)
    {
        var left = Left * Math.Exp(-seconds / Seconds);
        var owed = (int)Math.Round(left);
        return (new Glide(left, owed), Owed - owed);
    }
}