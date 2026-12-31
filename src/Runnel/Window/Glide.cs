namespace Runnel.Window;

// The way of the wheel, on the curve that browsers take: a soft start and a soft end, and more of it goes on as fast as it is.
// Seconds is how long all of it takes, and Shown how much of it has been scrolled in whole pixels.
internal readonly record struct Glide(double Way, double Seconds, double Slope, double At, double Shown)
{
    private const double Bend = 0.42;
    private const double Longest = 0.2;
    // A longer way takes less time: from the first length on, and half of it from the second.
    private const double Short = 120;
    private const double Long = 200;

    public bool IsDone => Math.Abs(Way - Shown) < 0.5;

    // The other way at once.
    public Glide With(int pixels)
    {
        if (IsDone || Way * pixels < 0)
        {
            return new Glide(pixels, SecondsFor(pixels), 0, 0, 0);
        }

        const double Moment = 0.0001;
        var (place, way) = (Place(At), Way - Place(At) + pixels);
        var speed = (Place(At + Moment) - place) / Moment;
        var seconds = SecondsFor(way);
        return new Glide(way, seconds, speed * seconds / way, 0, Shown - place);
    }

    public (Glide Next, int Pixels) After(double seconds)
    {
        var at = At + seconds;
        var pixels = (int)Math.Round(Place(at) - Shown);
        return (this with { At = at, Shown = Shown + pixels }, pixels);
    }

    private double Place(double at) => at >= Seconds ? Way : Way * DialogMotion.Bezier(at / Seconds, (Bend, Bend * Slope), (1 - Bend, 1));

    private static double SecondsFor(double way) => Longest * (1 - (Math.Clamp((Math.Abs(way) - Short) / (Long - Short), 0, 1) / 2));
}