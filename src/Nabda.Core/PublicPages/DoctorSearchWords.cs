using Nabda.Text;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Nabda.PublicPages;

/// <summary>
/// The words of a visitor's search, as they are compared with normalized names. A doctor is found if every word is part
/// of their name, their specialty or the place of a branch.
/// </summary>
public static class DoctorSearchWords
{
    public const int MaxTextLength = 100;

    /// <summary>Each word makes the query slower.</summary>
    private const int MaxWords = 6;

    // True of every doctor, or not part of a name. Written as ArabicText leaves them.
    private static readonly HashSet<string> Ignored = new()
    {
        "د", "دكتور", "دكتوره", "دكاتره", "طبيب", "طبيبه", "اطباء", "عياده", "في", "و",
        "dr", "doctor", "doctors", "clinic", "in", "and", "the"
    };

    public static List<string> From(string text)
    {
        text = ArabicText.Normalize(text);
        if (text.Length > MaxTextLength)
        {
            text = text.Substring(0, MaxTextLength);
        }

        return Regex.Split(text, @"[^\p{L}\p{N}]+")
            .Select(WithoutArticle)
            .Where(w => w.Length > 0 && !Ignored.Contains(w))
            .SelectMany(SplitAbd)
            .Distinct()
            .Take(MaxWords)
            .ToList();
    }

    // "الاسنان" also has to find "اسنان", and "والتوليد" "وتوليد". Short words can be names that only look like it,
    // such as "الاء" and "والي"
    private static string WithoutArticle(string word)
    {
        if (word.Length > 5 && word.StartsWith("وال", StringComparison.Ordinal))
        {
            return word.Substring(3);
        }

        return word.Length > 4 && word.StartsWith("ال", StringComparison.Ordinal) ? word.Substring(2) : word;
    }

    // "عبدالرحمن" is also written "عبد الرحمن"
    private static IEnumerable<string> SplitAbd(string word)
    {
        const string abd = "عبد";
        return word.Length > abd.Length + 2 && word.StartsWith(abd + "ال", StringComparison.Ordinal)
            ? new[] { abd, WithoutArticle(word.Substring(abd.Length)) }
            : new[] { word };
    }
}
