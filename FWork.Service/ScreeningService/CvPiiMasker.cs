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

    // Building blocks for the patterns below, which run on folded text (lowercase, no diacritics).
    // Atomic groups "(?>...)" keep a hostile CV with a very long run of spaces from blocking the worker.
    private const string Space = @"[^\S\r\n]";
    private const string NewLine = Space + @"*\r?\n(?>" + Space + "*)";
    private const string LineStart = @"(?<=^|\n)" + Space + "*";

    // A dash only counts when a space follows it, so "location-based" is not read as a label.
    private const string Separator = Space + @"*(?:[:|]|[\-–—](?=\s))(?>" + Space + "*)";
    private const string OptionalSeparator = "(?:" + Space + @"*\([^()\r\n]{0,20}\))?\s*(?:[:|\-–—]\s*)?";

    private const string Heading =
        @"(?:kinh\s+nghiem|hoc\s+van|trinh\s+do|ky\s+nang|du\s+an|muc\s+tieu|ngon\s+ngu|chung\s+chi|gioi\s+thieu|ngay\s+sinh|gioi\s+tinh|email|sdt|so\s+dien\s+thoai|phone"
        + @"|(?:work\s+)?experience|education|(?:technical\s+)?skills|projects|objective|summary|certifications|languages|date\s+of\s+birth|dob|gender)\b";

    // The value can sit on the line below its label, unless that line is the next heading or field.
    private const string ValueOnNextLine = NewLine + "(?!" + Heading + @")(?=[^\r\n:]+(?:[\r\n]|$))";

    /// <summary>
    /// Masks personal identifying information (full name, email, phone, address, date of birth, gender)
    /// from CV text before sending it to an LLM (BR-035, UC-19/AC-5).
    /// Handles Vietnamese with/without diacritics, English, and line-wrapped fields.
    /// Address, date of birth and gender are only found next to their label.
    /// </summary>
    public static string Mask(string cvText, string? candidateFullName = null)
    {
        if (string.IsNullOrWhiteSpace(cvText))
        {
            return string.Empty;
        }

        var text = VietnameseTextNormalizer.NormalizeClean(cvText);

        // 1. Mask structured labeled fields first (preserving labels, removing PII values).
        text = MaskFoldedMatches(text, DobLabelRegex(), DobToken);
        text = MaskFoldedMatches(text, GenderLabelRegex(), GenderToken);
        text = MaskFoldedMatches(text, AddressLabelRegex(), AddressToken);

        // 2. Mask email addresses (including line-wrapped around '@').
        text = EmailRegex().Replace(text, EmailToken);

        // 3. Mask Vietnamese & international phone numbers while preserving dates (01-02-2024) and year ranges (2022-2025).
        text = PhoneRegex().Replace(text, PhoneToken);

        // 4. Mask profile links and the known candidate full name anywhere in the text,
        //    then a labeled name that differs from the one in the profile.
        text = MaskFoldedMatches(text, ProfileLinkRegex(), NameToken);
        text = MaskCandidateName(text, candidateFullName ?? string.Empty);
        return MaskFoldedMatches(text, NameLabelRegex(), NameToken);
    }

    private static string MaskFoldedMatches(string text, Regex regex, string token)
    {
        // Match against 1-to-1 folded copy so Vietnamese with/without diacritics match identically
        // while keeping original text and exact character offsets intact.
        var sb = new StringBuilder(text.Length);
        var cursor = 0;

        foreach (Match match in regex.Matches(VietnameseTextNormalizer.FoldOneToOne(text)))
        {
            var value = match.Groups["value"];
            sb.Append(text, cursor, value.Index - cursor).Append(token);
            cursor = value.Index + value.Length;
        }

        return sb.Append(text, cursor, text.Length - cursor).ToString();
    }

    private static string MaskCandidateName(string text, string candidateFullName)
    {
        var words = VietnameseTextNormalizer.NormalizeClean(candidateFullName)
            .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);

        // Single short token (e.g. "An") risks corrupting unrelated words like "and" / "an ninh".
        if (words.Length == 0 || (words.Length == 1 && words[0].Length < 4))
        {
            return text;
        }

        if (words.Length >= 3)
        {
            // Every order a full name is written in: "Nguyễn Văn Mẫu", "Van Mau Nguyen", "Mẫu Nguyễn Văn", "Mẫu Văn Nguyễn".
            // The last two leave out middle names: "Nguyen Minh Chau" for "Nguyễn Thị Minh Châu".
            var givenName = words[^2..];
            string[][] orders =
            [
                words, [.. words[1..], words[0]], [words[^1], .. words[..^1]], [.. Enumerable.Reverse(words)],
                [words[0], .. givenName], [.. givenName, words[0]]
            ];
            var fullName = string.Join('|', orders.Select(order => string.Join(@"[\s.,_\-]*",
                order.Select(word => SpacedOut(VietnameseTextNormalizer.FoldOneToOne(word))))));
            text = MaskFoldedMatches(text, new Regex($"(?<![a-z])(?<value>{fullName})(?![a-z])", RegexOptions.CultureInvariant), NameToken);
        }

        // One or two words are easily ordinary words, so diacritics must match when the CV has them:
        // the name "Đỗ An" must not mask "đồ án".
        var first = WithOrWithoutDiacritics(words[0]);
        var last = WithOrWithoutDiacritics(words[^1]);
        var gap = words[0].Length + words[^1].Length < 7 ? @"[\s.,_\-]+" : @"[\s.,_\-]*";
        var shortName = words.Length == 1 ? first : $"{first}{gap}{last}|{last}{gap}{first}";
        return Regex.Replace(text, $@"(?<!\p{{L}})(?:{shortName})(?!\p{{L}})", NameToken,
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    }

    // Keyboards put the tone mark in two places: "Thúy" and "Thuý", "Hòa" and "Hoà".
    private static string WithOrWithoutDiacritics(string word)
    {
        const string tone = "([\u0300\u0301\u0303\u0309\u0323])";
        var otherTonePlace = Regex.Replace(word.Normalize(NormalizationForm.FormD), $"([ou]){tone}([aey])|([ou])([aey]){tone}", "$1$3$2$4$6$5",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant).Normalize(NormalizationForm.FormC);
        return $"(?:{SpacedOut(word)}|{SpacedOut(otherTonePlace)}|{SpacedOut(VietnameseTextNormalizer.FoldOneToOne(word))})";
    }

    // CV templates often spread out the letters of the name in the title: "N G U Y Ễ N".
    private static string SpacedOut(string word)
        => string.Join(@"\s?", word.Select(c => Regex.Escape(c.ToString())));

    // Matches email addresses even if PDF extraction wrapped a newline right before/after '@' or the first '.' of the domain.
    // "Engineer @ Google. Led a team" is not an email address.
    [GeneratedRegex(@"(?<![a-zA-Z0-9._%+\-])[a-zA-Z0-9._%+\-]+(?:\s*@\s*[a-zA-Z0-9\-]+(?:\.[a-zA-Z0-9\-]+)*\.[a-zA-Z]{2,}"
        + @"|@[a-zA-Z0-9\-]+(?:\.[^\S\n]*\n\s*|[^\S\n]*\n\s*\.)[a-zA-Z]{2,}(?:\.[a-zA-Z]{2,})*)")]
    private static partial Regex EmailRegex();

    // Up to 3 separators may sit between two digits: "090 - 123 - 4567", "(+84) 901 234 567", or a line break.
    private const string NextDigit = @"[\s.()\-–]{0,3}\d";

    // Vietnamese numbers have 10-11 digits (or 84 and 9-10 digits), other countries need a '+'.
    // 9 or 12 digits in one block starting with 0 is an identity number and is masked too.
    // Never starts inside yyyy-mm-dd, 0.05 or C++17, nor at mm-yyyy or dd-mm-yyyy. "TOEIC 845" is not the country code 84.
    [GeneratedRegex(@"(?<![\d+]|\d[.,]|(?<!\d)(?:19|20)\d{2}-)(?!(?:\d{1,2}[\s.\-–]{1,3}){1,2}(?:19|20)\d{2}(?!\d))"
        + @"(?:\(?(?:\+|00)84(?:[\s.()\-–]{0,3}0)?[\s.()\-–]{0,3}[235789](?:" + NextDigit + @"){8,9}?(?!\d)"
        + @"|84[\s.\-]?[235789]\d(?:" + NextDigit + @"){7,8}?(?!\d)"
        + @"|\(?0\d(?:" + NextDigit + @"){8,9}?(?!\d)|0\d{8}(?:\d{3})?(?!\d)"
        + @"|\(?\+\d{1,3}(?:" + NextDigit + @"){7,12}?(?!\d|[\s.\-]\d{2,3}(?!\d)))")]
    private static partial Regex PhoneRegex();

    // Folded lowercase Vietnamese & English DOB labels; allows newline inside label or between label and value.
    // "Thực tập sinh năm 2024" is not a birth year.
    [GeneratedRegex(
        @"(?<![a-z0-9])(?:ngay\s+sinh|nam\s+sinh|(?<!(?:tap|hoc|tuyen|phat|cuu|thi)\s+)sinh\s+(?:ngay|nam)|(?:date|year)\s+of\s+birth|d\.?o\.?b\.?|birthday|birth\s*date|born)"
        + OptionalSeparator + @"(?:(?:ngay|on|in)\s+)?"
        + @"(?<value>\d{1,2}\s*[/\-.]\s*\d{1,2}\s*[/\-.]\s*\d{2,4}|\d{4}\s*[/\-.]\s*\d{1,2}\s*[/\-.]\s*\d{1,2}"
        + @"|\d{1,2}\s+thang\s+\d{1,2}(?:\s+nam|,)?\s+\d{4}"
        + @"|(?:\d{1,2}(?:st|nd|rd|th)?\s+)?(?:jan|feb|mar|apr|may|jun|jul|aug|sep|oct|nov|dec)[a-z]*\.?(?:\s+\d{1,2}(?:st|nd|rd|th)?)?,?\s+\d{4}"
        + @"|(?:19|20)\d{2})",
        RegexOptions.CultureInvariant)]
    private static partial Regex DobLabelRegex();

    // Folded lowercase Vietnamese & English gender labels (including single-letter M/F).
    [GeneratedRegex(
        @"(?<![a-z0-9])(?:gioi\s+tinh|gender|sex)" + OptionalSeparator
        + @"(?<value>non[\s\-]?binary|female|male|other|lgbtq?\+?|nam|nu|khac|m|f)(?![a-z0-9])",
        RegexOptions.CultureInvariant)]
    private static partial Regex GenderLabelRegex();

    private const string VietnameseAddressLabel =
        @"(?:dia\s+chi(?:\s+(?:thuong\s+tru|tam\s+tru|hien\s+tai|lien\s+he))?|cho\s+o(?:\s+hien\s+tai)?|noi\s+(?:o|cu\s+tru)(?:\s+hien\s+tai)?|thuong\s+tru|tam\s+tru|que\s+quan|ho\s+khau)";

    private const string AddressLabel = "(?:" + VietnameseAddressLabel + "|address|location)";

    private const string AddressHint =
        @"\b(?:(?:quan|phuong|district|ward|[qp]\.)\s*\d|(?:tp|thanh\s+pho|huyen|thi\s+xa|thi\s+tran|ho\s+chi\s+minh|hcm|ha\s+noi|da\s+nang|can\s+tho|hai\s+phong|viet\s*nam|city|province)\b)";

    // An address continues on the next line when this line ends with ',' or in the middle of a name like "Quận" or "Hồ Chí",
    // or when the next line names a district or city and is not about a school or a job.
    private const string AddressContinues =
        @"(?:(?<=(?:[,\-–]|\b(?:so|duong|pho|ngo|hem|xa|phuong|quan|huyen|tinh|tp\.?|district|ward|ho|chi|ha|da|can|hai|thu)))" + ValueOnNextLine
        + "|" + NewLine + "(?!" + Heading + @")(?=[^\r\n]*" + AddressHint + @")(?![^\r\n]*(?:[@:]|(?:19|20)\d{2}|\b(?:dai\s+hoc|hoc\s+vien|cao\s+dang|thpt|university|college|school|cong\s+ty|company|corp(?:oration)?|jsc|ltd|software|developer|engineer|intern|thuc\s+tap|lap\s+trinh|nhan\s+vien|ky\s+su)\b)))";

    // Text up to the end of the line or the next column, without trailing spaces.
    private const string AddressLine = @"[^\s|•]+(?:" + Space + @"+[^\s|•]+)*";

    // Folded lowercase Vietnamese & English address labels, with at most two continuation lines.
    [GeneratedRegex(
        "(?:(?<![a-z0-9])" + AddressLabel + Separator + "(?:" + ValueOnNextLine + ")?"
        + "|" + LineStart + AddressLabel + ValueOnNextLine
        + "|" + LineStart + VietnameseAddressLabel + "(?>" + Space + @"+)(?=[^\r\n]*(?:\d|" + AddressHint + ")))"
        + "(?<value>" + AddressLine + "(?:" + AddressContinues + AddressLine + "){0,2})",
        RegexOptions.CultureInvariant)]
    private static partial Regex AddressLabelRegex();

    // Folded lowercase full-name labels. Plain "name"/"tên" only counts at the start of a line,
    // so project, company, school and database names stay. Stops at "|", ";", ",", "•", "[" (already masked) or " - ".
    [GeneratedRegex(
        @"(?:(?<![a-z0-9])(?:ho\s+(?:va\s+)?ten|full\s*name|candidate\s+name|" + LineStart + "(?:name|ten))" + Separator + "(?:" + ValueOnNextLine + ")?"
        + "|" + LineStart + @"(?:ho\s+(?:va\s+)?ten|full\s*name)" + ValueOnNextLine + ")"
        + @"(?<value>[^\s|;,•\[]+(?:" + Space + @"+(?![\-–—]\s)[^\s|;,•\[]+)*)",
        RegexOptions.CultureInvariant)]
    private static partial Regex NameLabelRegex();

    // The account in a profile link is usually the candidate's name. A long link can wrap after a hyphen.
    [GeneratedRegex(@"(?:linkedin\.com/in|github\.com|gitlab\.com|facebook\.com|fb\.com)/(?<value>[^\s/|,;()]+(?:(?<=-)" + NewLine + @"[^\s/|,;()]+)?)",
        RegexOptions.CultureInvariant)]
    private static partial Regex ProfileLinkRegex();
}
