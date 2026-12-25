using System.Diagnostics;
using System.Drawing.Imaging;
using GroundPilot.Core;

namespace GroundPilot.Windows;

internal interface ILocalOcr
{
    Task<TextObservation> ReadAsync(Bitmap image, FrameInfo info, CancellationToken ct);
}

internal sealed class TesseractOcr : ILocalOcr
{
    public static string? FindExecutable()
    {
        var configured = Environment.GetEnvironmentVariable("GROUNDPILOT_TESSERACT");
        if (!string.IsNullOrWhiteSpace(configured))
            return Path.IsPathFullyQualified(configured) && File.Exists(configured) ? configured : null;
        string installed = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            "Tesseract-OCR", "tesseract.exe");
        return File.Exists(installed) ? installed : null;
    }

    public async Task<TextObservation> ReadAsync(Bitmap image, FrameInfo info, CancellationToken ct)
    {
        string executable = FindExecutable() ?? throw new InvalidOperationException("Install Tesseract or set GROUNDPILOT_TESSERACT.");
        double scale = Math.Min(1, 1800d / Math.Max(image.Width, image.Height));
        int width = Math.Max(1, (int)Math.Round(image.Width * scale));
        int height = Math.Max(1, (int)Math.Round(image.Height * scale));
        using var input = new MemoryStream();
        using (var resized = new Bitmap(image, width, height))
            resized.Save(input, ImageFormat.Png);
        input.Position = 0;
        ct.ThrowIfCancellationRequested();
        using var process = new Process
        {
            StartInfo = new(executable)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = System.Text.Encoding.UTF8
            }
        };
        foreach (string arg in new[] { "stdin", "stdout", "-l", "eng", "--psm", "11", "tsv" })
            process.StartInfo.ArgumentList.Add(arg);
        process.StartInfo.Environment["OMP_THREAD_LIMIT"] = "2";
        process.Start();
        using var cancellation = ct.Register(() =>
        {
            try { if (!process.HasExited) process.Kill(entireProcessTree: true); }
            catch (InvalidOperationException) { }
            catch (System.ComponentModel.Win32Exception) { }
        });
        var output = process.StandardOutput.ReadToEndAsync(ct);
        var error = process.StandardError.ReadToEndAsync(ct);
        try
        {
            await input.CopyToAsync(process.StandardInput.BaseStream, ct).ConfigureAwait(false);
        }
        finally { process.StandardInput.Close(); }
        await process.WaitForExitAsync(ct).ConfigureAwait(false);
        await Task.WhenAll(output, error).ConfigureAwait(false);
        ct.ThrowIfCancellationRequested();
        if (process.ExitCode != 0) throw new InvalidOperationException("Tesseract failed. Check the English language data.");
        return new(info, OcrTsv.Parse(output.Result, width, height, info));
    }
}
