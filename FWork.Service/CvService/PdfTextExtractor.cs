using System.Diagnostics;
using System.Text;
using Microsoft.Extensions.Logging;
using UglyToad.PdfPig;
using UglyToad.PdfPig.DocumentLayoutAnalysis.TextExtractor;
using UglyToad.PdfPig.Exceptions;

namespace FWork.Service.CvService;

public static class PdfTextExtractor
{
    public const string Command = "read-pdf";

    private const int InvalidPdfExitCode = 65;
    private const int MaxReadSeconds = 30;
    private const int MaxTextLength = 200_000;

    // shortcut: only two files are read at a time, because a hostile PDF can take about 300 MB of RAM. Raise this when many people upload at once.
    private static readonly SemaphoreSlim Readers = new(2);

    private static ReadOnlySpan<byte> PdfMagicHeader => "%PDF-"u8;

    public static bool HasPdfMagicHeader(ReadOnlySpan<byte> content)
        => content.Length >= PdfMagicHeader.Length
            && content[..PdfMagicHeader.Length].SequenceEqual(PdfMagicHeader);

    /// <summary>
    /// Validates the PDF structure and extracts text across all pages.
    /// Returns null for valid image/scanned PDFs that contain no extractable text.
    /// Throws <see cref="InvalidDataException"/> for non-PDF, corrupted, or encrypted files,
    /// and for files that crash the reader or keep it busy for too long.
    /// </summary>
    public static async Task<string?> ExtractTextOrThrowAsync(byte[] pdfBytes, ILogger logger, CancellationToken ct)
    {
        if (!HasPdfMagicHeader(pdfBytes))
        {
            throw new InvalidDataException("File không đúng định dạng PDF.");
        }

        // A hostile PDF of 1 KB can make PdfPig overflow the stack or use all the RAM, and .NET cannot catch a stack overflow.
        // Read inside the API, such a file takes the API down for everyone, so each file is read in its own process.
        var dotnet = Path.GetFileNameWithoutExtension(Environment.ProcessPath) == "dotnet" ? Environment.ProcessPath! : "dotnet";
        var start = new ProcessStartInfo(dotnet, [Path.Combine(AppContext.BaseDirectory, "FWork.API.dll"), Command])
        {
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            CreateNoWindow = true
        };
        start.Environment["DOTNET_GCHeapHardLimit"] = "0x10000000";
        start.Environment["DOTNET_gcServer"] = "0";

        await Readers.WaitAsync(ct);
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(MaxReadSeconds));
            using var reader = Process.Start(start)!;
            try
            {
                // A stack overflow prints about 1 MB of stack trace, so only the first line is kept for the log.
                string? error = null;
                reader.ErrorDataReceived += (_, e) => error ??= e.Data;
                reader.BeginErrorReadLine();

                var output = reader.StandardOutput.ReadToEndAsync(timeout.Token);
                await reader.StandardInput.BaseStream.WriteAsync(pdfBytes, timeout.Token);
                reader.StandardInput.Close();
                var result = await output;
                await reader.WaitForExitAsync(timeout.Token);

                switch (reader.ExitCode)
                {
                    case 0:
                        return result.Length == 0 ? null : result;
                    case InvalidPdfExitCode:
                        throw new InvalidDataException(result);
                }

                logger.LogWarning("PDF reader stopped with exit code {ExitCode}: {Error}", reader.ExitCode, error);
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested)
            {
                logger.LogWarning("PDF reader took more than {Seconds} seconds and was stopped.", MaxReadSeconds);
            }
            finally
            {
                reader.Kill();
            }
        }
        finally
        {
            Readers.Release();
        }

        throw new InvalidDataException("File PDF quá phức tạp hoặc đã bị hỏng nên không đọc được.");
    }

    /// <summary>
    /// The separate process: reads the PDF from stdin and writes its text to stdout,
    /// or the error message with exit code <see cref="InvalidPdfExitCode"/>.
    /// </summary>
    public static async Task RunCommandAsync()
    {
        using var pdf = new MemoryStream();
        await Console.OpenStandardInput().CopyToAsync(pdf);

        string result;
        try
        {
            result = ExtractText(pdf.ToArray()) ?? string.Empty;
            if (result.Length > MaxTextLength)
            {
                throw new InvalidDataException("File PDF có quá nhiều chữ.");
            }
        }
        catch (InvalidDataException ex)
        {
            result = ex.Message;
            Environment.ExitCode = InvalidPdfExitCode;
        }

        await using var output = new StreamWriter(Console.OpenStandardOutput());
        await output.WriteAsync(result);
    }

    private static string? ExtractText(byte[] pdfBytes)
    {
        try
        {
            using var document = PdfDocument.Open(pdfBytes, new ParsingOptions { SkipMissingFonts = true });
            var builder = new StringBuilder();

            foreach (var page in document.GetPages())
            {
                // page.Text glues the lines together, which breaks the masking of personal data and the search for quotes.
                var pageText = ContentOrderTextExtractor.GetText(page);
                if (string.IsNullOrWhiteSpace(pageText))
                {
                    continue;
                }

                if (builder.Length > 0)
                {
                    builder.AppendLine();
                }

                builder.Append(pageText.Replace("\0", string.Empty, StringComparison.Ordinal));
            }

            var extracted = builder.ToString().ReplaceLineEndings("\n").Trim();
            return extracted.Length == 0 ? null : extracted;
        }
        catch (PdfDocumentEncryptedException ex)
        {
            throw new InvalidDataException("File PDF bị khóa mật khẩu không được hỗ trợ.", ex);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            throw new InvalidDataException("File không phải PDF hợp lệ hoặc đã bị hỏng.", ex);
        }
    }
}
