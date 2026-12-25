using System.Diagnostics;
using System.Drawing.Imaging;
using GroundPilot.Core;

namespace GroundPilot.Windows;

internal sealed record VisualSample(CapturedFrame Frame, VisualChange Change, long Revision, double DetectionMs) : IDisposable
{
    public void Dispose() => Frame.Dispose();
}

internal sealed class VisualPipeline : IDisposable
{
    private const int Columns = 16;
    private const int Rows = 9;
    private readonly object gate = new();
    private VisualSample? pending;
    private uint[]? signature;
    private FrameInfo? previous;
    private long revision;
    private bool disposed;
    private int rate = 15;
    private int currentRate = 15;
    private int stableFrames;

    public int MaxRate { set => Volatile.Write(ref rate, value); }
    public int CurrentRate => Math.Min(Volatile.Read(ref rate), Volatile.Read(ref currentRate));

    public void Accept(CapturedFrame frame)
    {
        var watch = Stopwatch.StartNew();
        uint[] next = Fingerprint(frame.Image);
        var info = frame.Info;
        VisualChange change = Compare(info, next);
        previous = info;
        signature = next;
        stableFrames = change.Kind == "Unchanged" ? Math.Min(stableFrames + 1, 12) : 0;
        Volatile.Write(ref currentRate, stableFrames >= 8 ? 5 : 30);
        if (change.Kind is not ("Unchanged" or "Moved")) revision++;
        var sample = new VisualSample(frame, change, revision, watch.Elapsed.TotalMilliseconds);
        lock (gate)
        {
            if (disposed) { sample.Dispose(); return; }
            if (pending is { } earlier)
            {
                if (change.Kind == "Unchanged" && earlier.Change.Kind != "Unchanged")
                    sample = sample with { Change = earlier.Change };
                earlier.Dispose();
            }
            pending = sample;
        }
    }

    public VisualSample? Take()
    {
        lock (gate)
        {
            var sample = pending;
            pending = null;
            return sample;
        }
    }

    public void Dispose()
    {
        lock (gate)
        {
            disposed = true;
            pending?.Dispose();
            pending = null;
        }
    }

    private VisualChange Compare(FrameInfo info, uint[] next)
    {
        if (previous is null || signature is null) return new("First frame");
        if (info.Width != previous.Width || info.Height != previous.Height || info.Dpi != previous.Dpi)
            return new("Resized / DPI changed");
        int left = Columns, top = Rows, right = -1, bottom = -1, changed = 0;
        for (int i = 0; i < next.Length; i++)
        {
            if (next[i] == signature[i]) continue;
            int x = i % Columns, y = i / Columns;
            left = Math.Min(left, x);
            right = Math.Max(right, x);
            top = Math.Min(top, y);
            bottom = Math.Max(bottom, y);
            changed++;
        }
        if (changed == 0) return new(info.ScreenBounds == previous.ScreenBounds ? "Unchanged" : "Moved");
        return new("Pixels changed", new PixelRegion(left, top, right - left + 1, bottom - top + 1)
            .Scale(Columns, Rows, info.Width, info.Height), changed / (double)next.Length);
    }

    private static unsafe uint[] Fingerprint(Bitmap image)
    {
        const int tileSize = 10;
        const int width = Columns * tileSize, height = Rows * tileSize;
        using var reduced = new Bitmap(image, width, height);
        var bits = reduced.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        var hashes = new uint[Columns * Rows];
        Array.Fill(hashes, 2166136261u);
        try
        {
            for (int y = 0; y < height; y++)
            {
                var pixels = (uint*)((byte*)bits.Scan0 + y * bits.Stride);
                for (int x = 0; x < width; x++)
                {
                    int tile = y / tileSize * Columns + x / tileSize;
                    hashes[tile] = unchecked((hashes[tile] ^ (pixels[x] & 0x00FCFCFC)) * 16777619);
                }
            }
        }
        finally { reduced.UnlockBits(bits); }
        return hashes;
    }
}
