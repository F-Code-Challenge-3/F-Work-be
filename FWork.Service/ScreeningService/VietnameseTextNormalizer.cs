using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace FWork.Service.ScreeningService;

internal static partial class VietnameseTextNormalizer
{
    private static readonly Dictionary<char, char> FoldMap = BuildFoldMap();

    /// <summary>
    /// Normalizes text to NFC and strips invisible characters (zero-width, soft-hyphen, text direction) used for evasion.
    /// </summary>
    public static string NormalizeClean(string text)
    {
        // EnumerateRunes turns broken surrogates into U+FFFD, which Normalize would otherwise reject with an exception.
        var sb = new StringBuilder(text.Length);
        foreach (var rune in text.EnumerateRunes())
        {
            if (Rune.GetUnicodeCategory(rune) != UnicodeCategory.Format)
            {
                sb.Append(rune.ToString());
            }
        }

        return sb.ToString().Normalize(NormalizationForm.FormC);
    }

    /// <summary>
    /// Strictly 1-to-1 lowercase + Vietnamese diacritic folding on an already NFC-normalized string,
    /// so regex match indexes map directly back to the original string.
    /// </summary>
    public static string FoldOneToOne(string nfcText)
    {
        var chars = new char[nfcText.Length];
        for (var i = 0; i < nfcText.Length; i++)
        {
            var lower = char.ToLowerInvariant(nfcText[i]);
            chars[i] = FoldMap.TryGetValue(lower, out var folded) ? folded : lower;
        }

        return new string(chars);
    }

    public static string FoldAndCollapseWhitespace(string text)
    {
        var cleaned = NormalizeClean(text);
        var folded = FoldOneToOne(cleaned);
        return MultiWhitespaceRegex().Replace(folded, " ").Trim();
    }

    private static Dictionary<char, char> BuildFoldMap()
    {
        var map = new Dictionary<char, char>();
        MapGroup(map, "àáảãạăằắẳẵặâầấẩẫậ", 'a');
        MapGroup(map, "èéẻẽẹêềếểễệ", 'e');
        MapGroup(map, "ìíỉĩị", 'i');
        MapGroup(map, "òóỏõọôồốổỗộơờớởỡợ", 'o');
        MapGroup(map, "ùúủũụưừứửữự", 'u');
        MapGroup(map, "ỳýỷỹỵ", 'y');
        map['đ'] = 'd';
        map['’'] = '\'';
        return map;
    }

    private static void MapGroup(Dictionary<char, char> map, string chars, char target)
    {
        foreach (var ch in chars)
        {
            map[ch] = target;
        }
    }

    [GeneratedRegex(@"\s+")]
    private static partial Regex MultiWhitespaceRegex();
}
