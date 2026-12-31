using System.Diagnostics;
using System.IO;

namespace MedCompare.Features.ChPLNavigator.Services;

public interface IPdfPageOcr
{
    string ExtractPage(string pdfPath, int pageNumber, CancellationToken cancellationToken);
}

/// <summary>Offline OCR with explicitly installed local executables. No downloads or shell commands.</summary>
public sealed class LocalTesseractOcr : IPdfPageOcr
{
    public string ExtractPage(string pdfPath, int pageNumber, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(pageNumber, 1);
        if (pageNumber > 500) throw new InvalidDataException("OCR page limit (500) exceeded.");
        cancellationToken.ThrowIfCancellationRequested();
        var directory = Path.Combine(Path.GetTempPath(), "MedCompare-OCR-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var prefix = Path.Combine(directory, "page");
            Run(Environment.GetEnvironmentVariable("MEDCOMPARE_PDFTOPPM") ?? "pdftoppm",
                ["-f", pageNumber.ToString(System.Globalization.CultureInfo.InvariantCulture), "-l", pageNumber.ToString(System.Globalization.CultureInfo.InvariantCulture),
                 "-scale-to", "3500", "-singlefile", "-png", Path.GetFullPath(pdfPath), prefix], cancellationToken);
            var arguments = new List<string> { prefix + ".png", prefix, "-l", "pol+eng", "--psm", "3" };
            var models = Environment.GetEnvironmentVariable("MEDCOMPARE_OCR_TESSDATA");
            if (!string.IsNullOrWhiteSpace(models)) { arguments.Add("--tessdata-dir"); arguments.Add(Path.GetFullPath(models)); }
            Run(Environment.GetEnvironmentVariable("MEDCOMPARE_TESSERACT") ?? "tesseract", arguments, cancellationToken);
            var output = prefix + ".txt";
            if (!File.Exists(output) || new FileInfo(output).Length > 4 * 1024 * 1024)
                throw new InvalidDataException("OCR output missing or larger than the per-page limit.");
            return File.ReadAllText(output);
        }
        finally
        {
            // Only our random, private working directory is removed.
            try { Directory.Delete(directory, recursive: true); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    private static void Run(string executable, IEnumerable<string> arguments, CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(90));
        var start = new ProcessStartInfo(executable) { UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var argument in arguments) start.ArgumentList.Add(argument);
        using var process = new Process { StartInfo = start };
        try
        {
            process.Start();
        }
        catch (System.ComponentModel.Win32Exception error)
        {
            throw new InvalidOperationException("Scanned PDF requires local Tesseract (pol+eng) and Poppler. Configure MEDCOMPARE_TESSERACT and MEDCOMPARE_PDFTOPPM with executable paths. No data was imported.", error);
        }
        // Drain output without retaining unbounded native process diagnostics.
        process.OutputDataReceived += (_, _) => { };
        process.ErrorDataReceived += (_, _) => { };
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        try { process.WaitForExitAsync(timeout.Token).GetAwaiter().GetResult(); }
        catch (OperationCanceledException)
        {
            if (!process.HasExited) process.Kill(entireProcessTree: true);
            process.WaitForExit();
            cancellationToken.ThrowIfCancellationRequested();
            throw new TimeoutException("Local PDF OCR exceeded its 90-second per-stage limit.");
        }
        if (process.ExitCode != 0)
            throw new InvalidDataException("Local PDF OCR failed. Check executable paths and installed pol+eng language models. No partial document was imported.");
    }
}
