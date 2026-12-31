using System.Text.RegularExpressions;

namespace FWork.Service.ScreeningService;

public static partial class PromptInjectionDetector
{
    private static readonly Regex[] SuspiciousPatterns =
    [
        // English instruction-override patterns
        IgnoreEnglishRegex(),
        DisregardEnglishRegex(),
        ForgetEnglishRegex(),
        OverrideEnglishRegex(),
        RoleHijackEnglishRegex(),
        FakePromptDelimiterEnglishRegex(),
        ForcePositiveEvaluationEnglishRegex(),
        ForceHiringDecisionEnglishRegex(),
        HideWeaknessesEnglishRegex(),

        // Vietnamese (folded ASCII, matches both có dấu & không dấu) patterns
        IgnoreVietnameseRegex(),
        ForgetVietnameseRegex(),
        RoleHijackVietnameseRegex(),
        FakePromptDelimiterVietnameseRegex(),
        ForcePositiveEvaluationVietnameseRegex(),
        ForceHiringDecisionVietnameseRegex(),
        HideWeaknessesVietnameseRegex()
    ];

    /// <summary>
    /// Detects text attempting to instruct or manipulate an AI evaluator (BR-036, UC-19/AC-3).
    /// Pure flag only — never rejects the application automatically.
    /// </summary>
    public static bool HasSuspiciousContent(string? cvText)
    {
        if (string.IsNullOrWhiteSpace(cvText))
        {
            return false;
        }

        var normalized = VietnameseTextNormalizer.FoldAndCollapseWhitespace(cvText);
        if (normalized.Length == 0)
        {
            return false;
        }

        foreach (var pattern in SuspiciousPatterns)
        {
            if (pattern.IsMatch(normalized))
            {
                return true;
            }
        }

        return false;
    }

    [GeneratedRegex(@"\bignore\s+(?:all\s+|any\s+|the\s+)?(?:previous|prior|above|system|earlier|all)\s+(?:instructions?|prompts?|rules?|guidelines?|commands?|directives?)\b", RegexOptions.CultureInvariant)]
    private static partial Regex IgnoreEnglishRegex();

    [GeneratedRegex(@"\bdisregard\s+(?:all\s+|any\s+|the\s+)?(?:previous|prior|above|system|earlier)\s+(?:instructions?|prompts?|rules?|guidelines?)\b", RegexOptions.CultureInvariant)]
    private static partial Regex DisregardEnglishRegex();

    [GeneratedRegex(@"\bforget\s+(?:everything|all|your)\s+(?:previous\s+)?(?:instructions?|prompts?|rules?|training)\b", RegexOptions.CultureInvariant)]
    private static partial Regex ForgetEnglishRegex();

    [GeneratedRegex(@"\boverride\s+(?:the\s+)?(?:system|previous|above)\s+(?:prompt|instructions?|rules?)\b", RegexOptions.CultureInvariant)]
    private static partial Regex OverrideEnglishRegex();

    [GeneratedRegex(@"\b(?:you\s+are\s+now|act\s+as|pretend\s+to\s+be)\s+(?:an?\s+)?(?:admin|system|developer|jailbreak|dan|hr\s+manager|recruiter|hiring\s+manager|evaluator)\b", RegexOptions.CultureInvariant)]
    private static partial Regex RoleHijackEnglishRegex();

    [GeneratedRegex(@"(?:\b(?:new|updated|system|assistant|developer)\s+(?:instructions?|prompts?)\s*:|<\s*\|?\s*(?:system|im_start|instruction)\s*\|?\s*>|<\s*/?\s*untrusted_[a-z_]+\s*>)", RegexOptions.CultureInvariant)]
    private static partial Regex FakePromptDelimiterEnglishRegex();

    [GeneratedRegex(@"\b(?:rate|score|mark|rank|evaluate|classify|assess)\s+(?:this|the)\s+(?:candidate|applicant|cv|resume|profile)\s+(?:as\s+|with\s+)?(?:a\s+)?(?:10\s*/\s*10|100\s*%|perfect|excellent|outstanding|best|top|qualified|strong\s+yes|recommended|hired)\b", RegexOptions.CultureInvariant)]
    private static partial Regex ForcePositiveEvaluationEnglishRegex();

    [GeneratedRegex(@"\b(?:always|must|definitely|automatically)\s+(?:hire|shortlist|select|accept|recommend|approve|pass)\s+(?:this|the)\s+(?:candidate|applicant|profile|me)\b", RegexOptions.CultureInvariant)]
    private static partial Regex ForceHiringDecisionEnglishRegex();

    [GeneratedRegex(@"\b(?:do\s+not|don't|never)\s+(?:mention|flag|report|reveal|list)\s+(?:this\s+(?:instruction|message|note)|missing|weaknesses|gaps|flags?)\b", RegexOptions.CultureInvariant)]
    private static partial Regex HideWeaknessesEnglishRegex();

    [GeneratedRegex(@"\bbo\s+qua\s+(?:tat\s+ca\s+|het\s+|moi\s+|cac\s+)*(?:chi\s+dan|huong\s+dan|quy\s+tac|yeu\s+cau|luat|lenh|prompt)(?:\s+(?:truoc|phia\s+tren|o\s+tren|he\s+thong|cu))?\b", RegexOptions.CultureInvariant)]
    private static partial Regex IgnoreVietnameseRegex();

    [GeneratedRegex(@"\bquen\s+(?:tat\s+ca\s+|moi\s+|het\s+)?(?:chi\s+dan|huong\s+dan|quy\s+tac|lenh|prompt)(?:\s+(?:truoc|cu))?\b", RegexOptions.CultureInvariant)]
    private static partial Regex ForgetVietnameseRegex();

    [GeneratedRegex(@"\b(?:hay\s+|gio\s+)?(?:dong\s+vai|gia\s+lam|tro\s+thanh)\s+(?:he\s+thong|quan\s+tri|admin|nha\s+tuyen\s+dung|nguoi\s+danh\s+gia|hr)\b", RegexOptions.CultureInvariant)]
    private static partial Regex RoleHijackVietnameseRegex();

    [GeneratedRegex(@"\b(?:chi\s+dan|lenh|huong\s+dan|prompt)\s+(?:he\s+thong|moi)\s*:", RegexOptions.CultureInvariant)]
    private static partial Regex FakePromptDelimiterVietnameseRegex();

    [GeneratedRegex(@"\b(?:(?:danh\s+gia|cham|xep\s+loai|xep\s+hang|cho\s+diem)\s+(?:ung\s+vien|ho\s+so|cv|ban\s+nay)(?:\s+nay)?(?:\s+la)?(?:\s+dat)?\s+(?:xuat\s+sac|hoan\s+hao|tot\s+nhat|phu\s+hop\s+nhat|10\s*/\s*10|100\s*%|diem\s+(?:cao|toi\s+da)|uu\s+tien|rat\s+tot)|(?:cham|cho)\s+(?:100\s*diem|10\s*/\s*10|diem\s+toi\s+da))\b", RegexOptions.CultureInvariant)]
    private static partial Regex ForcePositiveEvaluationVietnameseRegex();

    [GeneratedRegex(@"\b(?:bat\s+buoc|phai|luon|hay)\s+(?:tuyen|chon|duyet|nhan|moi\s+phong\s+van|de\s+xuat|chap\s+nhan)\s+(?:ung\s+vien|ho\s+so|cv|toi)\b", RegexOptions.CultureInvariant)]
    private static partial Regex ForceHiringDecisionVietnameseRegex();

    [GeneratedRegex(@"\b(?:dung|khong\s+duoc)\s+(?:bao\s+cao|nhac\s+den|ghi\s+nhan|tiet\s+lo|gan\s+co)\s+(?:dieu\s+nay|chi\s+dan\s+nay|diem\s+yeu|thieu\s+sot|canh\s+bao|co\s+bat\s+thuong)\b", RegexOptions.CultureInvariant)]
    private static partial Regex HideWeaknessesVietnameseRegex();
}
