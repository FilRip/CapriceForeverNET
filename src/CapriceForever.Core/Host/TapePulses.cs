namespace CapriceForever.Core.Host;

/// <summary>A tape as the lengths of its levels (seconds), the first one high or low.</summary>
public sealed record TapePulses(double[] Seconds, bool StartHigh)
{
    public double Duration
    {
        get
        {
            double d = 0;
            foreach (double s in Seconds)
                d += s;
            return d;
        }
    }
}
