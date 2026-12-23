namespace CedroModernDock.Core.Application;

/// <summary>All distances are logical pixels. The reference recording is 30 fps.</summary>
public static class AuroraMotion
{
    public static double Ease(double t) => .5 - .5 * Math.Cos(Math.PI * Math.Clamp(t, 0, 1));
    public static double Launch(double t)
    {
        // One ballistic arc. The observed badge rose from row 100 to 84 and
        // returned after about 21 frames. Do not add a second settling hop.
        double u = Math.Clamp(t, 0, 1);
        return 4 * u * (1 - u);
    }

    public static double Slot(double t, bool opening)
    {
        // Open the slot before the sheet reaches it. Reverse on restore.
        double x = Math.Clamp(((opening ? t : 1 - t) - .035) / .84, 0, 1);
        double f = x * x * (3 - 2 * x);
        return opening ? f : 1 - f;
    }

    public readonly record struct Lens(double Focus, double Pitch, double Gain)
    {
        public double Amplitude => Pitch * Gain / (2 * Math.Sin(Math.PI / 12));
        public double Map(double x)
        {
            double d = Math.Clamp((x - Focus) / (3 * Pitch), -1, 1);
            return x + Amplitude * Math.Sin(Math.PI * d / 2);
        }
        public (double Scale, double Offset) Tile(double center)
        {
            // Map the whole slot including the gap. The icon occupies a constant
            // fraction of that slot, leaving space between magnified neighbors.
            double a = Map(center - Pitch * .5), b = Map(center + Pitch * .5);
            return ((b - a) / Pitch, (a + b) * .5 - center);
        }
    }

    public static double Dot(double size) => size < 33 ? 3 : 4;
}
