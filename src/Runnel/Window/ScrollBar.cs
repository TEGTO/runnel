namespace Runnel.Window;

// One axis of an overlay scroll bar, in pixels along the track.
internal readonly record struct ScrollBar(int Track, int View, double Content, double Position, int MinThumb)
{
    public bool Needed => Content > View;

    public int ThumbLength => Math.Min(Track, Math.Max(MinThumb, (int)(Track * (View / Content))));

    public int ThumbStart => (int)Math.Round(Position / (Content - View) * (Track - ThumbLength));

    public double PositionFor(int thumbStart) =>
        Track == ThumbLength ? 0 : Math.Clamp(thumbStart / (double)(Track - ThumbLength), 0, 1) * (Content - View);
}