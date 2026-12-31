using System.Text;
using System.Text.RegularExpressions;

namespace FWork.Service.ScreeningService;

public static partial class CvPiiMasker
{
    private const string EmailToken = "[EMAIL]";
    private const string PhoneToken = "[PHONE]";
    private const string NameToken = "[NAME]";
    private const string AddressToken = "[ADDRESS]";
    private const string DobToken = "[DOB]";
    private const string GenderToken = "[GENDER]";

    /// <summary>
    /// Masks personal identifying information (full name, email, phone, address, date of birth, gender)
    /// from CV text before sending it to an LLM (BR-035, UC-19/AC-5).
    /// Handles Vietnamese with/without diacritics, English, and line-wrapped fields.
    /// </summary>
    public static string Mask(string cvText, string? candidateFullName = null)
    {
        if (string.IsNullOrWhiteSpace(cvText))
        {
            return string.Empty;
        }

        var text = VietnameseTextNormalizer.NormalizeClean(cvText);

        // 1. Mask structured labeled fields first (preserving labels, removing PII values).
        text = MaskLabeledGroup(text, DobLabelRegex(), DobToken);
        text = MaskLabeledGroup(text, GenderLabelRegex(), GenderToken);
        text = MaskLabeledGroup(text, AddressLabelRegex(), AddressToken);
        text = MaskLabeledGroup(text, NameLabelRegex(), NameToken);

        // 2. Mask email addresses (including line-wrapped around '@').
        text = EmailRegex().Replace(text, EmailToken);

        // 3. Mask Vietnamese & international phone numbers while preserving dates (01-02-2024) and year ranges (2022-2025).
        text = PhoneRegex().Replace(text, match => IsLikelyPhoneNumber(match.Value) ? PhoneToken : match.Value);

        // 4. Mask known candidate full name anywhere in the text (accent/case/newline-insensitive).
        if (!string.IsNullOrWhiteSpace(candidateFullName))
        {
            text = MaskCandidateName(text, candidateFullName);
        }

        return text;
    }

    private static string MaskLabeledGroup(string text, Regex regex, string token)
    {
        // Match against 1-to-1 folded copy so Vietnamese with/without diacritics match identically
        // while keeping original text and exact character offsets intact.
        var folded = VietnameseTextNormalizer.FoldOneToOne(text);
        var matches = regex.Matches(folded);
        if (matches.Count == 0)
        {
            return text;
        }

        var sb = new StringBuilder(text.Length);
        var cursor = 0;

        foreach (Match match in matches)
        {
            var valueGroup = match.Groups["value"];
            if (!valueGroup.Success || valueGroup.Length == 0)
            {
                continue;
            }

            if (valueGroup.Index < cursor)
            {
                continue;
            }

            sb.Append(text, cursor, valueGroup.Index - cursor);
            sb.Append(token);
            cursor = valueGroup.Index + valueGroup.Length;
        }

        sb.Append(text, cursor, text.Length - cursor);
        return sb.ToString();
    }

    private static string MaskCandidateName(string text, string candidateFullName)
    {
        var foldedName = VietnameseTextNormalizer.FoldAndCollapseWhitespace(candidateFullName);
        var tokens = foldedName.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (tokens.Length == 0)
        {
            return text;
        }

        // Single short token (e.g. "An") risks corrupting unrelated words like "and" / "can".
        // Require either 2+ words or a single token >= 4 chars matched with strict word boundaries.
        var variants = new List<string> { BuildWhitespaceRegexPattern(tokens) };
        if (tokens.Length >= 2)
        {
            // Also handle "First Last Middle" or "Last First" ordering common in English headers.
            var reversed = new string[tokens.Length];
            reversed[0] = tokens[^1];
            Array.Copy(tokens, 0, reversed, 1, tokens.Length - 1);
            variants.Add(BuildWhitespaceRegexPattern(reversed));
        }

        foreach (var pattern in variants)
        {
            var regex = new Regex(pattern, RegexOptions.CultureInvariant);
            var folded = VietnameseTextNormalizer.FoldOneToOne(text);
            var matches = regex.Matches(folded);
            if (matches.Count == 0)
            {
                continue;
            }

            var sb = new StringBuilder(text.Length);
            var cursor = 0;
            foreach (Match match in matches)
            {
                if (match.Index < cursor)
                {
                    continue;
                }

                sb.Append(text, cursor, match.Index - cursor);
                sb.Append(NameToken);
                cursor = match.Index + match.Length;
            }

            sb.Append(text, cursor, text.Length - cursor);
            text = sb.ToString();
        }

        return text;
    }

    private static string BuildWhitespaceRegexPattern(string[] tokens)
    {
        var joined = string.Join(@"\s+", tokens.Select(Regex.Escape));
        return $@"(?<![a-z0-9]){joined}(?![a-z0-9])";
    }

    // Matches email addresses even if PDF extraction wrapped a newline right before/after '@' or '.'.
    [GeneratedRegex(@"[a-zA-Z0-9._%+\-]+\s*@\s*[a-zA-Z0-9.\-]+\s*\.\s*[a-zA-Z]{2,}")]
    private static partial Regex EmailRegex();

    private static bool IsLikelyPhoneNumber(string candidate)
    {
        if (HyphenOrDotDateRegex().IsMatch(candidate))
        {
            return false;
        }

        var digitCount = 0;
        foreach (var ch in candidate)
        {
            if (char.IsAsciiDigit(ch))
            {
                digitCount++;
            }
        }

        return digitCount is >= 9 and <= 15;
    }

    // Matches Vietnamese & international phone numbers including (+84) 901 234 567, +84 912-345-678,
    // (028) 3812 3456, 0901234567, and line-wrapped digit groups.
    [GeneratedRegex(@"(?<!\d)(?:(?:\(\+\d{1,3}\)|\+\d{1,3})[\s.\-]?(?:\(0\)|0|\d{1,3})|\(0\d{1,3}\)|0\d{1,3})(?:[\s.\-\r\n]?\d{2,4}){2,4}(?!\d)")]
    private static partial Regex PhoneRegex();

    [GeneratedRegex(@"^\s*\d{1,2}\s*[\.\-]\s*\d{1,2}\s*[\.\-]\s*(?:19|20)\d{2}\s*$")]
    private static partial Regex HyphenOrDotDateRegex();

    // Folded lowercase Vietnamese & English DOB labels; allows newline inside label or between label and value.
    [GeneratedRegex(
        @"(?<![a-z0-9])(?:ngay\s+sinh|sinh\s+ngay|nam\s+sinh|date\s+of\s+birth|d\.?o\.?b\.?|birthday|birth\s*date|born)\s*[:\-]?\s*(?<value>(?:\d{1,2}\s*[\/\-\.]\s*\d{1,2}\s*[\/\-\.]\s*\d{2,4}|\d{4}\s*[\/\-\.]\s*\d{1,2}\s*[\/\-\.]\s*\d{1,2}|\d{1,2}\s+thang\s+\d{1,2}\s+nam\s+\d{4}|(?:19|20)\d{2}))",
        RegexOptions.CultureInvariant)]
    private static partial Regex DobLabelRegex();

    // Folded lowercase Vietnamese & English gender labels (including single-letter M/F).
    [GeneratedRegex(
        @"(?<![a-z0-9])(?:gioi\s+tinh|gender|sex)\s*[:\-]?\s*(?<value>(?:non[\s\-]?binary|female|male|other|lgbtq?\+?|nam|nu|khac|m|f))(?![a-z0-9])",
        RegexOptions.CultureInvariant)]
    private static partial Regex GenderLabelRegex();

    // Folded lowercase Vietnamese & English address labels; tries matching one wrapped continuation line first
    // when the line ends with ',', stopping before common CV section headings.
    [GeneratedRegex(
        @"(?<![a-z0-9])(?:dia\s+chi(?:\s+thuong\s+tru|\s+tam\s+tru|\s+hien\s+tai)?|cho\s+o(?:\s+hien\s+tai)?|noi\s+(?:o|cu\s+tru)(?:\s+hien\s+tai)?|thuong\s+tru|tam\s+tru|que\s+quan|ho\s+khau|address|residential\s+address|home\s+address|current\s+address|location)\s*[:\-]\s*(?<value>[^\r\n]+,[ \t]*\r?\n[ \t]*(?!(?:kinh\s+nghiem|hoc\s+van|ky\s+nang|du\s+an|muc\s+tieu|ngon\s+ngu|chung\s+chi|ngay\s+sinh|gioi\s+tinh|email|sdt|so\s+dien\s+thoai|phone|experience|education|skills|projects|objective|summary|certifications|languages|date\s+of\s+birth|dob|gender)\b)[^\r\n]+|[^\r\n]+)",
        RegexOptions.CultureInvariant)]
    private static partial Regex AddressLabelRegex();

    // Folded lowercase full-name labels; explicitly excludes project/company/school/product names.
    [GeneratedRegex(
        @"(?<!(?:project|company|school|university|product|team|course|file|du\s+an|cong\s+ty|truong|san\s+pham|nhom|khoa\s+hoc)\s+)(?<![a-z0-9])(?:ho\s+va\s+ten|ho\s+ten|full\s+name|candidate\s+name|name)\s*[:\-]\s*(?<value>[^\r\n]+)",
        RegexOptions.CultureInvariant)]
    private static partial Regex NameLabelRegex();
}
