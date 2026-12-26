namespace GroundPilot.Core;

public readonly record struct PixelRegion(int X, int Y, int Width, int Height)
{
    public PixelRegion Scale(int sourceWidth, int sourceHeight, int width, int height)
    {
        int left = (int)Math.Floor(X * (double)width / sourceWidth);
        int top = (int)Math.Floor(Y * (double)height / sourceHeight);
        int right = (int)Math.Ceiling((X + (double)Width) * width / sourceWidth);
        int bottom = (int)Math.Ceiling((Y + (double)Height) * height / sourceHeight);
        return new(left, top, right - left, bottom - top);
    }
}

public sealed record FrameInfo(Guid Session, long Id, DateTimeOffset At, int Width, int Height,
    uint Dpi, PixelRegion? ScreenBounds)
{
    public PixelRegion? ToScreen(PixelRegion region) => ScreenBounds is { } bounds
        ? region with { X = bounds.X + region.X, Y = bounds.Y + region.Y }
        : null;
}

public sealed record RecognizedText(string Text, PixelRegion WindowRegion, double? Confidence);
public sealed record TextObservation(FrameInfo Source, IReadOnlyList<RecognizedText> Regions);
public sealed record VisualChange(string Kind, PixelRegion? Region = null, double Fraction = 0);
public sealed record PerceptionObservation(Observation Accessibility, FrameInfo Frame,
    TextObservation? Text, VisualChange Change, VisionObservation? Vision = null);
public sealed record VisionObservation(string Description, PixelRegion? WindowRegion, double? Confidence = null);

public static class OcrTsv
{
    public static IReadOnlyList<RecognizedText> Parse(string tsv, int width, int height, FrameInfo frame)
    {
        using var reader = new StringReader(tsv);
        var result = new List<RecognizedText>();
        while (reader.ReadLine() is { } line && result.Count < 500)
        {
            string[] fields = line.Split('\t', 12);
            if (fields.Length != 12 || fields[0] != "5" || string.IsNullOrWhiteSpace(fields[11]) ||
                !int.TryParse(fields[6], out int x) || !int.TryParse(fields[7], out int y) ||
                !int.TryParse(fields[8], out int w) || !int.TryParse(fields[9], out int h) ||
                x < 0 || y < 0 || w <= 0 || h <= 0 || (long)x + w > width || (long)y + h > height)
                continue;
            double? confidence = double.TryParse(fields[10], System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out double value) && value is >= 0 and <= 100
                ? value : null;
            result.Add(new(fields[11].Trim(), new PixelRegion(x, y, w, h).Scale(width, height, frame.Width, frame.Height), confidence));
        }
        return result;
    }
}
