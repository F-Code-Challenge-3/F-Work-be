using System.Text;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Exceptions;

namespace FWork.Service.CvService;

internal static class PdfTextExtractor
{
    private static ReadOnlySpan<byte> PdfMagicHeader => "%PDF-"u8;

    public static bool HasPdfMagicHeader(ReadOnlySpan<byte> content)
        => content.Length >= PdfMagicHeader.Length
            && content[..PdfMagicHeader.Length].SequenceEqual(PdfMagicHeader);

    /// <summary>
    /// Validates the PDF structure and extracts text across all pages.
    /// Returns null for valid image/scanned PDFs that contain no extractable text.
    /// Throws <see cref="InvalidDataException"/> for non-PDF, corrupted, or encrypted files.
    /// </summary>
    public static string? ExtractTextOrThrow(byte[] pdfBytes)
    {
        if (!HasPdfMagicHeader(pdfBytes))
        {
            throw new InvalidDataException("File không đúng định dạng PDF.");
        }

        try
        {
            using var document = PdfDocument.Open(pdfBytes);
            var builder = new StringBuilder();

            foreach (var page in document.GetPages())
            {
                var pageText = page.Text;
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

            var extracted = builder.ToString().Trim();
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
